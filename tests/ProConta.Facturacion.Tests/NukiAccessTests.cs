using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Ventas;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Integración con Nuki contra una copia de pruebas con datos sintéticos y un Nuki falso (integraciones/nuki): leer las cerraduras sin pisar el piso
/// elegido, crear el código (que Nuki enseña unos segundos después), enviarlo por Avaibook y ponerlo al día tras importar, sin cambiar nada al repetirlo.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class NukiAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly RelojFijo _reloj = new(new DateTime(2026, 12, 26, 10, 0, 0));
    private readonly NukiFalso _nuki = new();

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private ServicioNuki Servicio(IClienteAvaibook? avaibook = null) =>
        new(Bd, _nuki, avaibook, reloj: _reloj, esperar: (_, _) => { _nuki.Esperas++; return Task.CompletedTask; }, azar: Azar());

    private static Func<int, int, int> Azar()
    {
        var cifras = new Queue<int>([3, 4, 5, 6, 7, 8, 4, 5, 6, 7, 8, 9]);
        return (a, b) => cifras.Count > 0 ? cifras.Dequeue() : System.Security.Cryptography.RandomNumberGenerator.GetInt32(a, b);
    }

    private async Task<(int Activo, int Origen)> PrepararAsync(bool conexion = true)
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, EsDirecta, Activo) VALUES ('T01', 'AIRBNB', 'Airbnb', False, True)"));
        var origen = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta")));
        var tipo = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MIN(IdTipoActivo) FROM TiposActivo")));
        var activo = await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync(
                "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, DeterioroAcumulado, " +
                "ValorContable, EstadoCalculo, IdCentroCoste, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", tipo, "PISO1", "Piso sintético", new DateTime(2026, 1, 1), (byte)1, true, 0m, 0m, 0m, 0m, (byte)0, null, false, 0);
            return await s.UltimoIdAsync();
        });
        if (conexion)
            await Bd.EjecutarAsync(s => s.EjecutarAsync(
                "INSERT INTO ConexionesNuki (IdSociedad, Activa, TokenProtegido, HoraDesde, HoraHasta, DiasBorrado) VALUES ('T01', True, ?, '15:00', '12:00', 3)",
                SecretoProtegido.Proteger("token-sintetico-de-pruebas-0001")));
        return (activo, origen);
    }

    private async Task<int> VentaAsync(int origen, int activo, DateTime entrada, int noches, string? idApi = "998877")
    {
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, IdActivo, FechaReferencia, FechaFin, Cantidad, Importe, Anulada, FacturadaFuera, Fuente, Referencia, IdApiAvaibook, Titular, FechaAlta, Version) " +
            "VALUES ('T01', ?, ?, ?, ?, ?, 600, False, False, 'AVAIBOOK', ?, ?, 'Huésped sintético', ?, 0)",
            origen, activo, entrada, entrada.AddDays(noches), noches, $"HM{entrada:MMdd}", idApi, new DateTime(2026, 12, 1)));
        return Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdVentaPorFacturar) FROM VentasPorFacturar")));
    }

    private Task<VentaPorFacturar> LeerAsync(int id) => Bd.EjecutarAsync(async s => (await RepositorioVentas.CargarAsync(s, id))!);

    private async Task VincularAsync(int activo)
    {
        var r = await Servicio().LeerCerradurasAsync("T01");
        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CerradurasNuki SET IdActivo = ? WHERE IdSmartlock = '111'", activo));
    }

    [Fact]
    public async Task LeerLasCerradurasLasAnadeYNoPisaElPisoElegido()
    {
        var (activo, _) = await PrepararAsync();
        await VincularAsync(activo);
        _nuki.Cerraduras[0] = _nuki.Cerraduras[0] with { Nombre = "Piso uno renombrado" };
        var r = await Servicio().LeerCerradurasAsync("T01");
        Assert.True(r.EsCorrecto);
        var estado = await Servicio().EstadoAsync("T01");
        Assert.Equal(2, estado.Cerraduras.Count);
        var uno = estado.Cerraduras.Single(c => c.IdSmartlock == "111");
        Assert.Equal("Piso uno renombrado", uno.Nombre);
        Assert.Equal(activo, uno.IdActivo);
        Assert.False(estado.Cerraduras.Single(c => c.IdSmartlock == "222").Teclado);
    }

    [Fact]
    public async Task CrearElCodigoLoApuntaConSuIdCuandoNukiLoEnsena()
    {
        var (activo, origen) = await PrepararAsync();
        await VincularAsync(activo);
        _nuki.Autorizaciones["111"].Add(new AutorizacionNuki("viejo", 13, "Otro", "345678", null, null, true));
        var id = await VentaAsync(origen, activo, new DateTime(2027, 1, 10), 3);
        _nuki.LecturasHastaVer = 2;

        var r = await Servicio().CrearCodigoAsync(id);

        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        Assert.Equal("456789", r.Valor.Codigo); // el primero (345678) ya lo tenía la cerradura
        var creado = Assert.Single(_nuki.Creados);
        Assert.Equal("111", creado.Cerradura);
        Assert.Equal(new DateTime(2027, 1, 10, 14, 0, 0, DateTimeKind.Utc), creado.Codigo.DesdeUtc);
        Assert.Equal(new DateTime(2027, 1, 13, 11, 0, 0, DateTimeKind.Utc), creado.Codigo.HastaUtc);
        Assert.Equal(2, _nuki.Esperas);
        var v = await LeerAsync(id);
        Assert.Equal("456789", v.CodigoAcceso);
        Assert.Equal(_nuki.Autorizaciones["111"].Single(a => a.Codigo == "456789").Id, v.IdAutorizacionNuki);
        Assert.Equal(0, v.Version);

        // Con el código ya creado, no se crea otro.
        var otra = await Servicio().CrearCodigoAsync(id);
        Assert.False(otra.EsCorrecto);
        Assert.Single(_nuki.Creados);
    }

    [Fact]
    public async Task SiNukiNoLoEnsenaQuedaApuntadoYSeLocalizaAlPonerAlDia()
    {
        var (activo, origen) = await PrepararAsync();
        await VincularAsync(activo);
        var id = await VentaAsync(origen, activo, new DateTime(2027, 1, 10), 3);
        _nuki.LecturasHastaVer = 4; // aparece en la cuarta lectura: después de las tres que hace «Crear»

        var r = await Servicio().CrearCodigoAsync(id);
        Assert.True(r.EsCorrecto);
        Assert.NotNull(r.Valor.Aviso);
        Assert.Equal(3, _nuki.Esperas);
        Assert.Equal(ServicioNuki.SinIdTodavia, (await LeerAsync(id)).IdAutorizacionNuki);

        var m = await Servicio().MantenerAsync("T01");
        Assert.True(m.EsCorrecto);
        Assert.Equal(1, m.Valor.Encontrados);
        Assert.Equal(_nuki.Autorizaciones["111"].Single().Id, (await LeerAsync(id)).IdAutorizacionNuki);
    }

    [Fact]
    public async Task PonerAlDiaCambiaFechasBorraAnuladasYCaducadasYRepetirloNoCambiaNada()
    {
        var (activo, origen) = await PrepararAsync();
        await VincularAsync(activo);
        _nuki.LecturasHastaVer = 0;
        var cambiada = await VentaAsync(origen, activo, new DateTime(2027, 1, 10), 3);
        var anulada = await VentaAsync(origen, activo, new DateTime(2027, 2, 10), 2);
        var acabada = await VentaAsync(origen, activo, new DateTime(2026, 12, 26), 3);
        var igual = await VentaAsync(origen, activo, new DateTime(2027, 3, 1), 2);
        foreach (var id in new[] { cambiada, anulada, acabada, igual })
            Assert.True((await Servicio().CrearCodigoAsync(id)).EsCorrecto);
        var codigoAcabada = (await LeerAsync(acabada)).CodigoAcceso;

        // Lo que haría la reimportación: fechas nuevas, una anulada y el reloj pasa más allá de los 3 días tras la salida de la otra.
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE VentasPorFacturar SET FechaReferencia = ?, FechaFin = ? WHERE IdVentaPorFacturar = ?", new DateTime(2027, 1, 11), new DateTime(2027, 1, 15), cambiada);
            await s.EjecutarAsync("UPDATE VentasPorFacturar SET Anulada = True WHERE IdVentaPorFacturar = ?", anulada);
            return true;
        });
        _reloj.Ahora = new DateTime(2027, 1, 3, 9, 0, 0);

        var r = await Servicio().MantenerAsync("T01");

        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        Assert.Equal((1, 1, 1), (r.Valor.Cambiados, r.Valor.Borrados, r.Valor.Caducados));
        var c = _nuki.Autorizaciones["111"].Single(a => a.Id == (_nuki.Cambios.Single().IdAutorizacion));
        Assert.Equal(new DateTime(2027, 1, 11, 14, 0, 0, DateTimeKind.Utc), c.DesdeUtc);
        Assert.Equal(new DateTime(2027, 1, 15, 11, 0, 0, DateTimeKind.Utc), c.HastaUtc);
        var vAnulada = await LeerAsync(anulada);
        Assert.Null(vAnulada.CodigoAcceso);
        Assert.Null(vAnulada.IdAutorizacionNuki);
        var vAcabada = await LeerAsync(acabada);
        Assert.Equal(codigoAcabada, vAcabada.CodigoAcceso);
        Assert.Null(vAcabada.IdAutorizacionNuki);
        Assert.Equal(2, _nuki.Autorizaciones["111"].Count);
        Assert.Contains("1 código cambiado", r.Valor.Texto);

        var otra = await Servicio().MantenerAsync("T01");
        Assert.True(otra.EsCorrecto);
        Assert.False(otra.Valor.HayCambios);
        Assert.Single(_nuki.Cambios);
        Assert.Equal(2, _nuki.Borrados.Count);
    }

    [Fact]
    public async Task EnviarElCodigoDejaElMensajeEnAvaibookYLoMarcaComoEnviado()
    {
        var (activo, origen) = await PrepararAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO ConexionesAvaibook (IdSociedad, Activa, Direccion, SecretoProtegido) VALUES ('T01', True, 'https://api.avaibook.biz/api/owner/', ?)", SecretoProtegido.Proteger("token-avaibook-sintetico")));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ConexionesNuki SET TextoMensaje = 'Código {codigo} para {piso} desde las {horaDesde}' WHERE IdSociedad = 'T01'"));
        var id = await VentaAsync(origen, activo, new DateTime(2027, 1, 10), 3);
        await Bd.EjecutarAsync(s => RepositorioVentas.GuardarCodigoAccesoAsync(s, id, "918273").ContinueWith(_ => true));
        var avaibook = new AvaibookFalso();

        var r = await Servicio(avaibook).EnviarAsync(id);

        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        var (reserva, mensaje) = Assert.Single(avaibook.Mensajes);
        Assert.Equal("998877", reserva);
        Assert.Equal("Código 918273 para Piso sintético desde las 15:00", mensaje);
        Assert.Equal(_reloj.Ahora, (await LeerAsync(id)).CodigoAccesoEnviado);

        var sinApi = await VentaAsync(origen, activo, new DateTime(2027, 1, 20), 3, idApi: null);
        await Bd.EjecutarAsync(s => RepositorioVentas.GuardarCodigoAccesoAsync(s, sinApi, "918274").ContinueWith(_ => true));
        var fallo = await Servicio(avaibook).EnviarAsync(sinApi);
        Assert.Equal("Nuki.SinReservaAvaibook", fallo.Errores.Single().Codigo);
        Assert.Single(avaibook.Mensajes);
    }

    [Fact]
    public async Task ConWhatsAppEnLaFichaElCodigoSaleTambienPorWhatsAppYUnCanalNoParaAlOtro()
    {
        // integraciones/whatsapp E5 (1A): el código va por Avaibook y, si la reserva tiene WhatsApp, también por WhatsApp; si uno falla, sigue el otro.
        var (activo, origen) = await PrepararAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO ConexionesAvaibook (IdSociedad, Activa, Direccion, SecretoProtegido) VALUES ('T01', True, 'https://api.avaibook.biz/api/owner/', ?)", SecretoProtegido.Proteger("token-avaibook-sintetico")));
        var id = await VentaAsync(origen, activo, new DateTime(2027, 1, 10), 3);
        await Bd.EjecutarAsync(s => RepositorioVentas.GuardarCodigoAccesoAsync(s, id, "918273").ContinueWith(_ => true));
        await Bd.EjecutarAsync(s => RepositorioVentas.GuardarMovilWhatsAppAsync(s, id, "+447700900123").ContinueWith(_ => true));
        var avaibook = new AvaibookFalso();
        var whatsApp = new WhatsAppFalso();
        var servicio = Servicio(avaibook);
        servicio.WhatsApp = whatsApp;

        var r = await servicio.EnviarAsync(id, operador: "Operador sintético");

        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        Assert.Single(avaibook.Mensajes);
        // Dos mensajes seguidos (propietario 2027-01-02 11:15): cómo entrar, sin el número, y después solo los dígitos.
        Assert.Equal(2, whatsApp.Envios.Count);
        var w = whatsApp.Envios[0];
        Assert.Equal((id, "+447700900123", EnvioReservaWhatsApp.PlantillaCodigoAcceso, EnvioReservaWhatsApp.OrigenCodigoAcceso, "Operador sintético"), (w.Reserva, w.Movil, w.Plantilla, w.Origen, w.Operador));
        Assert.Equal(["Huésped sintético", "Piso sintético", "10/01/2027", "15:00", "13/01/2027", "12:00", "Sociedad sintética SL"], w.Valores);
        var d = whatsApp.Envios[1];
        Assert.Equal((id, EnvioReservaWhatsApp.PlantillaCodigoPuerta, EnvioReservaWhatsApp.OrigenCodigoAcceso), (d.Reserva, d.Plantilla, d.Origen));
        Assert.Equal(["918273"], d.Valores);
        Assert.Equal("Enviado por Avaibook y por WhatsApp a +44 7700 900123.", r.Valor.Canales);

        // Sin el id de Avaibook: solo WhatsApp, y lo dice; con WhatsApp fallando y Avaibook bien, sale por Avaibook y se avisa del fallo.
        var sinApi = await VentaAsync(origen, activo, new DateTime(2027, 1, 20), 3, idApi: null);
        await Bd.EjecutarAsync(s => RepositorioVentas.GuardarCodigoAccesoAsync(s, sinApi, "918274").ContinueWith(_ => true));
        await Bd.EjecutarAsync(s => RepositorioVentas.GuardarMovilWhatsAppAsync(s, sinApi, "+34600000001").ContinueWith(_ => true));
        var soloWhatsApp = await servicio.EnviarAsync(sinApi);
        Assert.True(soloWhatsApp.EsCorrecto);
        Assert.StartsWith("Enviado por WhatsApp a +44 7700 900123; por Avaibook no:", soloWhatsApp.Valor.Canales);
        Assert.Single(avaibook.Mensajes);

        whatsApp.Fallo = new Error("WhatsApp.SinPlantilla", "No está la plantilla «estancia_lista».", null, null, "Créala en Meta.");
        var falla = await servicio.EnviarAsync(id);
        Assert.True(falla.EsCorrecto);
        Assert.Equal("Enviado por Avaibook. Por WhatsApp no ha salido: No está la plantilla «estancia_lista». Créala en Meta.", falla.Valor.Canales);

        // Si solo falla el aviso de la estancia, los dígitos salen y se dice; si fallan los dígitos, el WhatsApp cuenta como no enviado.
        whatsApp.Fallo = null;
        whatsApp.FalloEn = (EnvioReservaWhatsApp.PlantillaCodigoAcceso, new Error("WhatsApp.SinPlantilla", "La plantilla «estancia_lista» no está aprobada por Meta."));
        var soloDigitos = await servicio.EnviarAsync(id);
        Assert.Equal("Enviado por Avaibook y por WhatsApp a +44 7700 900123 (solo los dígitos; el aviso de la estancia no ha salido: La plantilla «estancia_lista» no está aprobada por Meta.).",
            soloDigitos.Valor.Canales);
        whatsApp.FalloEn = (EnvioReservaWhatsApp.PlantillaCodigoPuerta, new Error("WhatsApp.SinPlantilla", "La plantilla «codigo_puerta» no está aprobada por Meta.", null, null, "Espera a que Meta la apruebe."));
        var sinDigitos = await servicio.EnviarAsync(id);
        Assert.Equal("Enviado por Avaibook. Por WhatsApp no ha salido: Ha salido el aviso de la estancia, pero no los dígitos. La plantilla «codigo_puerta» no está aprobada por Meta. Espera a que Meta la apruebe.",
            sinDigitos.Valor.Canales);
        whatsApp.FalloEn = null;

        // Sin WhatsApp activo en la sociedad, ni se intenta.
        whatsApp.Activo = false;
        var envios = whatsApp.Envios.Count;
        Assert.Equal("Enviado por Avaibook.", (await servicio.EnviarAsync(id)).Valor.Canales);
        Assert.Equal(envios, whatsApp.Envios.Count);
    }

    [Fact]
    public async Task SiNukiRechazaElTokenNoSeApuntaNada()
    {
        var (activo, origen) = await PrepararAsync();
        await VincularAsync(activo);
        var id = await VentaAsync(origen, activo, new DateTime(2027, 1, 10), 3);
        _nuki.Fallo = ClienteNukiHttp.ErrorHttp(System.Net.HttpStatusCode.Unauthorized, "leer los códigos de la cerradura");

        var r = await Servicio().CrearCodigoAsync(id);

        Assert.Equal("Nuki.TokenRechazado", r.Errores.Single().Codigo);
        Assert.Empty(_nuki.Creados);
        Assert.Null((await LeerAsync(id)).CodigoAcceso);
        var m = await Servicio().TrasImportarAsync("T01", new ResultadoImportacionAvaibook(0, 0, 0, 0, 0, 0, []));
        Assert.Empty(m.Informacion);
    }

    /// <summary>Nuki en memoria: el código creado aparece en la lista tras <see cref="LecturasHastaVer"/> lecturas, como la API asíncrona.</summary>
    private sealed class NukiFalso : IClienteNuki
    {
        public List<CerraduraNukiApi> Cerraduras { get; } = [new("111", "Piso uno", true), new("222", "Piso dos", false)];
        public Dictionary<string, List<AutorizacionNuki>> Autorizaciones { get; } = new() { ["111"] = [], ["222"] = [] };
        public List<(string Cerradura, CodigoNuki Codigo)> Creados { get; } = [];
        public List<(string IdAutorizacion, CodigoNuki Codigo)> Cambios { get; } = [];
        public List<string> Borrados { get; } = [];
        public int LecturasHastaVer { get; set; }
        public int Esperas { get; set; }
        public Error? Fallo { get; set; }
        private readonly List<(string Cerradura, AutorizacionNuki Autorizacion, int Faltan)> _pendientes = [];
        private int _siguiente;

        public Task<Resultado<IReadOnlyList<CerraduraNukiApi>>> CerradurasAsync(string token, CancellationToken c = default) =>
            Task.FromResult(Resultado<IReadOnlyList<CerraduraNukiApi>>.Correcto(Cerraduras.ToList()));

        public Task<Resultado<IReadOnlyList<AutorizacionNuki>>> AutorizacionesAsync(string token, string id, CancellationToken c = default)
        {
            if (Fallo is { } f) return Task.FromResult(Resultado<IReadOnlyList<AutorizacionNuki>>.Fallo(f));
            for (var i = _pendientes.Count - 1; i >= 0; i--)
            {
                var p = _pendientes[i];
                if (p.Cerradura != id) continue;
                if (p.Faltan <= 1) { Autorizaciones[id].Add(p.Autorizacion); _pendientes.RemoveAt(i); }
                else _pendientes[i] = p with { Faltan = p.Faltan - 1 };
            }
            return Task.FromResult(Resultado<IReadOnlyList<AutorizacionNuki>>.Correcto(Autorizaciones[id].ToList()));
        }

        public Task<Resultado> CrearCodigoAsync(string token, string id, CodigoNuki codigo, CancellationToken c = default)
        {
            Creados.Add((id, codigo));
            var a = new AutorizacionNuki($"auth{++_siguiente}", 13, codigo.Nombre, codigo.Codigo, codigo.DesdeUtc, codigo.HastaUtc, true);
            if (LecturasHastaVer <= 0) Autorizaciones[id].Add(a);
            else _pendientes.Add((id, a, LecturasHastaVer));
            return Task.FromResult(Resultado.Correcto());
        }

        public Task<Resultado> CambiarCodigoAsync(string token, string id, string idAuth, CodigoNuki codigo, CancellationToken c = default)
        {
            Cambios.Add((idAuth, codigo));
            var lista = Autorizaciones[id];
            var i = lista.FindIndex(a => a.Id == idAuth);
            lista[i] = lista[i] with { Nombre = codigo.Nombre, Codigo = codigo.Codigo, DesdeUtc = codigo.DesdeUtc, HastaUtc = codigo.HastaUtc };
            return Task.FromResult(Resultado.Correcto());
        }

        /// <summary>Sin registro de accesos: la puesta al día de las cerraduras tras importar (integraciones/nuki/gestion-cerraduras) no tiene nada que contar.</summary>
        public Task<Resultado<IReadOnlyList<RegistroNuki>>> RegistroAsync(string token, string id, ConsultaRegistroNuki consulta, CancellationToken c = default) =>
            Task.FromResult(Resultado<IReadOnlyList<RegistroNuki>>.Correcto([]));

        public Task<Resultado> BorrarAsync(string token, string id, string idAuth, CancellationToken c = default)
        {
            Borrados.Add(idAuth);
            Autorizaciones[id].RemoveAll(a => a.Id == idAuth);
            return Task.FromResult(Resultado.Correcto());
        }
    }

    /// <summary>WhatsApp en memoria: apunta lo que se manda; el móvil de la respuesta es siempre el mismo, para comprobar el texto.</summary>
    internal sealed class WhatsAppFalso : ProConta.Nucleo.Mensajeria.IEnvioWhatsAppReservas
    {
        public List<(int Reserva, string Movil, string Plantilla, IReadOnlyList<string> Valores, string Origen, string Operador)> Envios { get; } = [];
        public Error? Fallo { get; set; }
        public (string Plantilla, Error Error)? FalloEn { get; set; }
        public bool Activo { get; set; } = true;

        public Task<bool> DisponibleAsync(string idSociedad) => Task.FromResult(Activo);

        public Task<Resultado<string>> EnviarPlantillaAsync(string idSociedad, int idReserva, string movil, string plantilla, IReadOnlyList<string> valores, string tipoOrigen,
            string operador, CancellationToken cancelacion = default)
        {
            if (Fallo is { } f) return Task.FromResult(Resultado<string>.Fallo(f));
            if (FalloEn is { } fe && fe.Plantilla == plantilla) return Task.FromResult(Resultado<string>.Fallo(fe.Error));
            Envios.Add((idReserva, movil, plantilla, valores, tipoOrigen, operador));
            return Task.FromResult(Resultado<string>.Correcto("WhatsApp a +44 7700 900123"));
        }
    }

    private sealed class AvaibookFalso : IClienteAvaibook
    {
        public List<(string Reserva, string Mensaje)> Mensajes { get; } = [];

        public Task<Resultado<IReadOnlyList<ReservaAvaibook>>> ReservasAsync(string direccion, string token, DateTime d, DateTime h, CancellationToken c = default) =>
            throw new InvalidOperationException("La prueba no importa.");

        public Task<Resultado> EnviarMensajeAsync(string direccion, string token, string idReserva, string mensaje, CancellationToken c = default)
        {
            Mensajes.Add((idReserva, mensaje));
            return Task.FromResult(Resultado.Correcto());
        }
    }
}
