using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Ventas;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Pestaña «Cerraduras» contra una copia de pruebas con datos sintéticos y un Nuki falso (integraciones/nuki/gestion-cerraduras): guarda el estado de cada
/// cerradura, apunta la hora de llegada desde el primer uso del código sin pisar la escrita a mano, borra los caducados dejando el código en su reserva,
/// avisa en Inicio sin llamar a Nuki y, tras importar, no rompe nada si Nuki falla.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class CerradurasNukiAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly RelojFijo _reloj = new(new DateTime(2026, 12, 26, 17, 0, 0));
    private readonly NukiFalso _nuki = new();

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private ServicioCerradurasNuki Servicio() => new(Bd, _nuki, reloj: _reloj, esperar: (_, _) => { _nuki.Esperas++; return Task.CompletedTask; });

    private async Task<(int Activo, int Origen)> PrepararAsync()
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
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO ConexionesNuki (IdSociedad, Activa, TokenProtegido, HoraDesde, HoraHasta, DiasBorrado) VALUES ('T01', True, ?, '15:00', '12:00', 3)",
            SecretoProtegido.Proteger("token-sintetico-de-pruebas-0001")));
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO CerradurasNuki (IdSociedad, IdSmartlock, NombreNuki, IdActivo, Teclado, FechaLectura) VALUES ('T01', '111', 'Piso uno', ?, True, ?)", activo, _reloj.Ahora));
        return (activo, origen);
    }

    private async Task<int> VentaAsync(int origen, int activo, DateTime entrada, int noches, string? idNuki, string? codigo = "345678", string? hora = null)
    {
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, IdActivo, FechaReferencia, FechaFin, Cantidad, Importe, Anulada, FacturadaFuera, Fuente, Referencia, IdApiAvaibook, " +
            "Titular, FechaAlta, Version, CodigoAcceso, IdAutorizacionNuki, HoraLlegada) VALUES ('T01', ?, ?, ?, ?, ?, 600, False, False, 'AVAIBOOK', ?, '998877', 'Huésped sintético', ?, 0, ?, ?, ?)",
            origen, activo, entrada, entrada.AddDays(noches), noches, $"HM{entrada:MMdd}", new DateTime(2026, 12, 1), codigo, idNuki, hora));
        return Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdVentaPorFacturar) FROM VentasPorFacturar")));
    }

    private Task<VentaPorFacturar> LeerAsync(int id) => Bd.EjecutarAsync(async s => (await RepositorioVentas.CargarAsync(s, id))!);

    private static string Texto(Resultado r) => string.Join(" ", r.Errores.Select(e => e.Mensaje));

    [Fact]
    public async Task PonerAlDiaGuardaElEstadoYApuntaLaLlegadaSinPisarLaEscritaAMano()
    {
        var (activo, origen) = await PrepararAsync();
        var hoy = new DateTime(2026, 12, 26);
        var sinHora = await VentaAsync(origen, activo, hoy, 2, "a1");
        var aMano = await VentaAsync(origen, activo, hoy.AddDays(-1), 3, "a2", "456789", hora: "20:30");
        var futura = await VentaAsync(origen, activo, hoy.AddDays(5), 2, "a3", "567891");
        _nuki.Registro["111"] =
        [
            new("l3", "a1", "HM1226", 2, 255, 0, new DateTime(2026, 12, 26, 15, 50, 0, DateTimeKind.Utc)),
            new("l2", "a1", "HM1226", 1, 255, 0, new DateTime(2026, 12, 26, 15, 37, 0, DateTimeKind.Utc)),
            new("l1", "a2", "HM1225", 1, 255, 0, new DateTime(2026, 12, 25, 18, 0, 0, DateTimeKind.Utc)),
        ];

        var r = await Servicio().PonerAlDiaAsync("T01", conRegistro: true);

        Assert.True(r.EsCorrecto, Texto(r));
        var llegada = Assert.Single(r.Valor.Llegadas);
        Assert.Equal((sinHora, "16:37"), (llegada.IdVentaPorFacturar, llegada.Hora));
        Assert.Equal("16:37", (await LeerAsync(sinHora)).HoraLlegada);
        Assert.Equal("20:30", (await LeerAsync(aMano)).HoraLlegada);
        Assert.Null((await LeerAsync(futura)).HoraLlegada);
        Assert.Equal(0, (await LeerAsync(sinHora)).Version); // la hora propuesta no cuenta como cambio de la venta

        var c = Assert.Single(await Servicio().GuardadasAsync("T01"), x => x.IdSmartlock == "111");
        Assert.Equal((1, 2, true, 18, false, true, "4.3.8"), (c.Estado, c.Puerta, c.EnLinea, c.Bateria, c.BateriaCritica, c.TecladoBateriaCritica, c.Firmware));
        Assert.Equal(_reloj.Ahora, c.FechaEstado);
        Assert.StartsWith("26/12 16:50 · ", c.UltimaActividad);
        Assert.Contains("hora de llegada", r.Valor.Texto, StringComparison.Ordinal);

        // Repetirlo no apunta nada más.
        var otra = await Servicio().PonerAlDiaAsync("T01", conRegistro: true);
        Assert.Empty(otra.Valor.Llegadas);
    }

    [Fact]
    public async Task SinElRegistroBastanteAntiguoBuscaElPrimerUsoDeEseCodigoDesdeLaEntrada()
    {
        var (activo, origen) = await PrepararAsync();
        var id = await VentaAsync(origen, activo, new DateTime(2026, 12, 24), 4, "a1");
        // Lo último cargado son 50 entradas de hoy de otro código: hay que preguntar por a1 desde el 24.
        _nuki.Registro["111"] = Enumerable.Range(0, 50).Select(i => new RegistroNuki($"x{i}", "otro", "Otro", 1, 255, 0, new DateTime(2026, 12, 26, 15, 0, 0, DateTimeKind.Utc).AddMinutes(-i))).ToList();
        _nuki.RegistroDe["a1"] = [new("p1", "a1", "HM1224", 1, 255, 0, new DateTime(2026, 12, 24, 19, 5, 0, DateTimeKind.Utc))];

        var r = await Servicio().PonerAlDiaAsync("T01", conRegistro: true);

        Assert.True(r.EsCorrecto, Texto(r));
        Assert.Equal("20:05", (await LeerAsync(id)).HoraLlegada);
        var consulta = Assert.Single(_nuki.Consultas, q => q.IdAutorizacion == "a1");
        Assert.Equal(new DateTime(2026, 12, 23, 23, 0, 0, DateTimeKind.Utc), consulta.DesdeUtc);
    }

    [Fact]
    public async Task SinConexionGuardaDesdeCuandoEInicioAvisaConElEstadoGuardadoSinLlamarANuki()
    {
        var (activo, origen) = await PrepararAsync();
        _nuki.Cerraduras[0] = _nuki.Cerraduras[0] with { Estado = new EstadoCerraduraNukiApi(1, 2, false, 12, true, false, null, null) };
        Assert.True((await Servicio().PonerAlDiaAsync("T01", conRegistro: false)).EsCorrecto);
        var primera = _reloj.Ahora;
        _reloj.Ahora = _reloj.Ahora.AddMinutes(90);
        Assert.True((await Servicio().PonerAlDiaAsync("T01", conRegistro: false)).EsCorrecto);
        var c = (await Servicio().GuardadasAsync("T01")).Single(x => x.IdSmartlock == "111");
        Assert.Equal(primera, c.SinConexionDesde); // la primera lectura sin conexión, no la última
        Assert.False(c.EnLinea);

        // Mañana entran dos reservas en el piso: una sin código.
        await VentaAsync(origen, activo, _reloj.Ahora.Date.AddDays(1), 2, null, codigo: null);
        await VentaAsync(origen, activo, _reloj.Ahora.Date.AddDays(1), 2, "a9", codigo: "678912");
        var llamadas = _nuki.Llamadas;
        var salud = await ServicioCerradurasNuki.SaludAsync(Bd, "T01", _reloj.Ahora);
        Assert.Equal(llamadas, _nuki.Llamadas);
        Assert.NotNull(salud);
        Assert.Equal(12, Assert.Single(salud.Cerraduras).Bateria);
        Assert.Equal(["HM1227 · Huésped sintético"], salud.MananaSinCodigo);

        // Al volver la conexión se quita «sin conexión desde».
        _nuki.Cerraduras[0] = _nuki.Cerraduras[0] with { Estado = new EstadoCerraduraNukiApi(1, 2, true, 90, false, false, null, null) };
        Assert.True((await Servicio().PonerAlDiaAsync("T01", conRegistro: false)).EsCorrecto);
        Assert.Null((await Servicio().GuardadasAsync("T01")).Single(x => x.IdSmartlock == "111").SinConexionDesde);
    }

    [Fact]
    public async Task BorrarCaducadosDejaElCodigoEnSuReservaYNoTocaLosVigentes()
    {
        var (activo, origen) = await PrepararAsync();
        var vieja = await VentaAsync(origen, activo, new DateTime(2026, 12, 10), 2, "a1", "345678");
        var actual = await VentaAsync(origen, activo, new DateTime(2026, 12, 26), 2, "a2", "456789");
        _nuki.Autorizaciones["111"].AddRange(
        [
            new AutorizacionNuki("a1", 13, "HM1210", "345678", new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 12, 11, 0, 0, DateTimeKind.Utc), true),
            new AutorizacionNuki("a2", 13, "HM1226", "456789", new DateTime(2026, 12, 26, 14, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 28, 11, 0, 0, DateTimeKind.Utc), true),
            new AutorizacionNuki("a3", 13, "Limpieza", "567891", new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 30, 22, 59, 0, DateTimeKind.Utc), true),
            new AutorizacionNuki("a4", 0, "Operador", null, null, null, true),
        ]);
        var panel = await Servicio().LeerPanelAsync("T01");
        Assert.True(panel.EsCorrecto, Texto(panel));
        var caducados = ServicioCerradurasNuki.Caducados(panel.Valor);
        Assert.Equal(["a1", "a3"], caducados.Select(c => c.Autorizacion.Id).Order());

        var (borrados, fallos) = await Servicio().BorrarCaducadosAsync("T01", caducados);

        Assert.Equal((2, 0), (borrados, fallos.Count));
        Assert.Equal(["a2", "a4"], _nuki.Autorizaciones["111"].Select(a => a.Id));
        var v = await LeerAsync(vieja);
        Assert.Equal("345678", v.CodigoAcceso); // se queda anotado
        Assert.Null(v.IdAutorizacionNuki);
        Assert.Equal("a2", (await LeerAsync(actual)).IdAutorizacionNuki);
    }

    [Fact]
    public async Task ElCodigoLibreSeCreaSinFinYSeCambiaSeDesactivaYSeBorraSoloEseCodigo()
    {
        await PrepararAsync();
        var c = new CodigoLibreNuki(["111"], "Limpieza", new DateTime(2026, 12, 27), null, ServicioCerradurasNuki.LunesAViernes, TimeSpan.FromHours(10), TimeSpan.FromHours(14), "583947");
        var r = await Servicio().CrearCodigoLibreAsync("T01", c);
        Assert.True(r.EsCorrecto, Texto(r));
        var (cerradura, codigo) = Assert.Single(_nuki.Creados);
        Assert.Equal(("111", "Limpieza", "583947", true, 124, 600, 840), (cerradura, codigo.Nombre, codigo.Codigo, codigo.SinFin, codigo.DiasSemana, codigo.DesdeMinutos, codigo.HastaMinutos));
        Assert.Equal(new DateTime(2026, 12, 26, 23, 0, 0, DateTimeKind.Utc), codigo.DesdeUtc);

        // El mismo código otra vez en la misma cerradura no.
        var repetido = await Servicio().CrearCodigoLibreAsync("T01", c with { Nombre = "Otro" });
        Assert.Equal("Nuki.CodigoRepetido", Assert.Single(repetido.Errores).Codigo);

        var id = _nuki.Autorizaciones["111"].Single().Id;
        Assert.True((await Servicio().CambiarFechasAsync("T01", "111", id, new DateTime(2027, 3, 15, 15, 0, 0), new DateTime(2027, 3, 16, 12, 0, 0))).EsCorrecto);
        Assert.True((await Servicio().ActivarAsync("T01", "111", id, false)).EsCorrecto);
        var (fechas, desactivar) = (_nuki.Actualizados[0].Cambio, _nuki.Actualizados[1].Cambio);
        Assert.Equal((new DateTime(2027, 3, 15, 14, 0, 0), new DateTime(2027, 3, 16, 11, 0, 0), false), (fechas.DesdeUtc!.Value, fechas.HastaUtc!.Value, fechas.SinFin));
        Assert.Equal(("Limpieza", "583947"), (fechas.Actual?.Nombre, fechas.Actual?.Codigo)); // las fechas van con la autorización entera
        Assert.Equal((false, "Limpieza"), (desactivar.Activa, desactivar.Actual?.Nombre)); // también va con la autorización entera
        Assert.Equal("Nuki.CodigoDesaparecido", Assert.Single((await Servicio().CambiarFechasAsync("T01", "111", "no-existe", new DateTime(2027, 3, 15), null)).Errores).Codigo);
        Assert.True((await Servicio().BorrarAsync("T01", "111", id, null)).EsCorrecto);
        Assert.Empty(_nuki.Autorizaciones["111"]);
    }

    [Fact]
    public async Task TrasImportarNuncaFallaAunqueNukiNoResponda()
    {
        await PrepararAsync();
        _nuki.FalloCerraduras = new Error("Nuki.SinRed", "No hay conexión con Nuki.", null, null, "Comprueba internet.");
        var texto = await Servicio().TrasImportarAsync("T01");
        Assert.NotNull(texto);
        Assert.StartsWith("No he podido leer el estado de las cerraduras de Nuki: No hay conexión con Nuki.", texto);

        // Sin cerraduras vinculadas no dice nada ni llama a Nuki.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CerradurasNuki SET IdActivo = Null"));
        var llamadas = _nuki.Llamadas;
        Assert.Null(await Servicio().TrasImportarAsync("T01"));
        Assert.Equal(llamadas, _nuki.Llamadas);
    }

    private sealed class NukiFalso : IClienteNuki
    {
        public List<CerraduraNukiApi> Cerraduras { get; } =
            [new("111", "Piso uno", true) { Estado = new EstadoCerraduraNukiApi(1, 2, true, 18, false, true, "4.3.8", "Cierre automático a los 3 min") }];
        public Dictionary<string, List<AutorizacionNuki>> Autorizaciones { get; } = new() { ["111"] = [] };
        public Dictionary<string, IReadOnlyList<RegistroNuki>> Registro { get; } = new() { ["111"] = [] };
        public Dictionary<string, IReadOnlyList<RegistroNuki>> RegistroDe { get; } = new();
        public List<ConsultaRegistroNuki> Consultas { get; } = [];
        public List<(string Cerradura, CodigoNuki Codigo)> Creados { get; } = [];
        public List<(string IdAutorizacion, CambioAutorizacionNuki Cambio)> Actualizados { get; } = [];
        public Error? FalloCerraduras { get; set; }
        public int Esperas { get; set; }
        public int Llamadas { get; private set; }
        private int _siguiente;

        public Task<Resultado<IReadOnlyList<CerraduraNukiApi>>> CerradurasAsync(string token, CancellationToken c = default)
        {
            Llamadas++;
            return Task.FromResult(FalloCerraduras is { } f ? Resultado<IReadOnlyList<CerraduraNukiApi>>.Fallo(f) : Resultado<IReadOnlyList<CerraduraNukiApi>>.Correcto(Cerraduras.ToList()));
        }

        public Task<Resultado<IReadOnlyList<AutorizacionNuki>>> AutorizacionesAsync(string token, string id, CancellationToken c = default)
        {
            Llamadas++;
            return Task.FromResult(Resultado<IReadOnlyList<AutorizacionNuki>>.Correcto(Autorizaciones[id].ToList()));
        }

        public Task<Resultado> CrearCodigoAsync(string token, string id, CodigoNuki codigo, CancellationToken c = default)
        {
            Llamadas++;
            Creados.Add((id, codigo));
            Autorizaciones[id].Add(new AutorizacionNuki($"nuevo{++_siguiente}", 13, codigo.Nombre, codigo.Codigo, codigo.DesdeUtc, codigo.SinFin ? null : codigo.HastaUtc, true));
            return Task.FromResult(Resultado.Correcto());
        }

        public Task<Resultado> CambiarCodigoAsync(string token, string id, string idAuth, CodigoNuki codigo, CancellationToken c = default) =>
            throw new InvalidOperationException("La pestaña cambia los códigos con ActualizarAsync.");

        public Task<Resultado> BorrarAsync(string token, string id, string idAuth, CancellationToken c = default)
        {
            Llamadas++;
            Autorizaciones[id].RemoveAll(a => a.Id == idAuth);
            return Task.FromResult(Resultado.Correcto());
        }

        public Task<Resultado<IReadOnlyList<RegistroNuki>>> RegistroAsync(string token, string id, ConsultaRegistroNuki consulta, CancellationToken c = default)
        {
            Llamadas++;
            Consultas.Add(consulta);
            IReadOnlyList<RegistroNuki> lista = consulta.IdAutorizacion is { } a
                ? RegistroDe.TryGetValue(a, out var de) ? de : []
                : Registro.TryGetValue(id, out var todo) ? todo.Take(consulta.Limite).ToList() : [];
            return Task.FromResult(Resultado<IReadOnlyList<RegistroNuki>>.Correcto(lista));
        }

        public Task<Resultado> ActualizarAsync(string token, string id, string idAuth, CambioAutorizacionNuki cambio, CancellationToken c = default)
        {
            Llamadas++;
            Actualizados.Add((idAuth, cambio));
            return Task.FromResult(Resultado.Correcto());
        }
    }
}
