using ProConta.Automatizaciones;
using ProConta.Datos.Esquema.Migraciones;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Ventas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Mensajeria;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Cierre de las reservas del día (integraciones/avaibook) contra una copia con datos sintéticos y un Avaibook falso: se bloquea solo la noche de hoy en los
/// pisos libres, los ocupados no se tocan, repetirlo no duplica, se liberan solo los bloqueos del programa de noches pasadas y, si la acción se ejecuta al
/// día siguiente de su hora, no cierra nada.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class CierreReservasAccessTests : IDisposable
{
    private static readonly DateTime Hoy = new(2027, 2, 23);
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly RelojFijo _reloj = new(Hoy.AddHours(20).AddMinutes(5));
    private readonly AvaibookFalso _avaibook = new();

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private ServicioCierreReservas Servicio() => new(Bd, _avaibook, _reloj);

    private async Task PrepararAsync(bool conexion = true)
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        if (conexion)
            await Bd.EjecutarAsync(s => s.EjecutarAsync(
                "INSERT INTO ConexionesAvaibook (IdSociedad, Activa, Direccion, SecretoProtegido) VALUES ('T01', True, 'https://api.avaibook.biz/api/owner/', ?)",
                SecretoProtegido.Proteger("token-avaibook-sintetico")));
        foreach (var (id, nombre, activo) in new[] { ("101", "Piso Uno", true), ("102", "Piso Dos", true), ("103", "Piso Tres", true), ("104", "Piso de baja", false) })
            await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO AlojamientosAvaibook (IdSociedad, IdExterno, Nombre, Activo) VALUES ('T01', ?, ?, ?)", id, nombre, activo));
    }

    private Task<IReadOnlyList<(string Piso, DateTime Noche, string Origen, DateTime? Liberado)>> BloqueosAsync() =>
        Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT a.Nombre, b.Noche, b.Origen, b.FechaLiberado FROM BloqueosAvaibook AS b INNER JOIN AlojamientosAvaibook AS a ON a.IdAlojamientoAvaibook = b.IdAlojamientoAvaibook ORDER BY a.Nombre, b.Noche",
            f => (f.Texto("Nombre")!, f.Fecha("Noche"), f.Texto("Origen")!, f.FechaNula("FechaLiberado"))));

    [Fact]
    public void LaMigracionEstaEnElCatalogoConSusDescripciones()
    {
        var m = MigracionesVentas.BloqueosAvaibook;
        Assert.Same(m, CatalogoMigraciones.Todas.Single(x => x.Id == m.Id));
        foreach (var c in new[] { "IdBloqueoAvaibook", "IdSociedad", "IdAlojamientoAvaibook", "Noche", "Origen", "FechaBloqueo", "Operador", "FechaLiberado", "Nota" })
            Assert.Contains(m.Descripciones, d => d.Tabla == "BloqueosAvaibook" && d.Columna == c);
    }

    [Fact]
    public async Task CierraSoloLaNocheDeHoyEnLosPisosLibresYRepetirNoDuplica()
    {
        await PrepararAsync();
        _avaibook.Ocupadas.Add(("102", Hoy));

        var r = await Servicio().CerrarNocheAsync("T01", Hoy, ServicioCierreReservas.OrigenAutomatico, "Agente");
        Assert.True(r.EsCorrecto);
        Assert.Equal(["Piso Tres", "Piso Uno"], r.Valor.Cerrados);
        Assert.Equal(["Piso Dos"], r.Valor.Ocupados);
        Assert.Empty(r.Valor.Fallidos);
        // Una noche: inicio y fin el mismo día. El piso de baja no se toca.
        Assert.Equal([("103", Hoy), ("101", Hoy)], _avaibook.Bloqueadas);
        Assert.DoesNotContain(_avaibook.Consultas, x => x.Id == "104");
        Assert.Equal(2, (await BloqueosAsync()).Count);
        Assert.Contains("cerrados: Piso Tres, Piso Uno", r.Valor.Resumen);
        Assert.DoesNotContain("\n", r.Valor.Resumen);

        // Repetir (el comando «bloquea» después de la acción): no se vuelve a pedir a Avaibook ni se duplica.
        var otra = await Servicio().CerrarNocheAsync("T01", Hoy, ServicioCierreReservas.OrigenComando, "Ronald");
        Assert.Empty(otra.Valor.Cerrados);
        Assert.Equal(["Piso Tres", "Piso Uno"], otra.Valor.YaCerrados);
        Assert.Equal(2, _avaibook.Bloqueadas.Count);
        Assert.Equal(2, (await BloqueosAsync()).Count);
    }

    [Fact]
    public async Task UnPisoQueFallaSaleConSuMotivoYLosDemasSeCierran()
    {
        await PrepararAsync();
        _avaibook.FallaAlBloquear.Add("101");

        var r = await Servicio().CerrarNocheAsync("T01", Hoy, ServicioCierreReservas.OrigenAutomatico, "Agente");
        Assert.Equal(["Piso Dos", "Piso Tres"], r.Valor.Cerrados);
        var (piso, error) = Assert.Single(r.Valor.Fallidos);
        Assert.Equal("Piso Uno", piso);
        Assert.Equal("Avaibook.Error", error.Codigo);
        Assert.Contains("SIN CERRAR (ciérralos a mano en Avaibook): Piso Uno", r.Valor.Resumen);
        Assert.Equal(2, (await BloqueosAsync()).Count);
    }

    [Fact]
    public async Task SinConexionNoHaceNadaYDiceQueHacer()
    {
        await PrepararAsync(conexion: false);
        var r = await Servicio().CerrarNocheAsync("T01", Hoy, ServicioCierreReservas.OrigenAutomatico, "Agente");
        Assert.False(r.EsCorrecto);
        Assert.Contains("Avaibook · Conexión", r.Errores[0].AccionCorrectora);
        Assert.Empty(_avaibook.Consultas);
    }

    [Fact]
    public async Task SeLiberanSoloLosBloqueosDelProgramaDeNochesPasadas()
    {
        await PrepararAsync();
        await Servicio().CerrarNocheAsync("T01", Hoy.AddDays(-1), ServicioCierreReservas.OrigenAutomatico, "Agente");
        await Servicio().CerrarNocheAsync("T01", Hoy, ServicioCierreReservas.OrigenAutomatico, "Agente");

        var l = await Servicio().LiberarPasadosAsync("T01", Hoy);
        Assert.Equal(3, l.Liberados.Count);
        Assert.Empty(l.Pendientes);
        // Solo las de ayer; la de hoy sigue bloqueada. Los cierres del propietario no están en la tabla, así que nunca se piden.
        Assert.All(_avaibook.Liberadas, x => Assert.Equal(Hoy.AddDays(-1), x.Noche));
        var b = await BloqueosAsync();
        Assert.All(b.Where(x => x.Noche == Hoy), x => Assert.Null(x.Liberado));
        Assert.All(b.Where(x => x.Noche < Hoy), x => Assert.NotNull(x.Liberado));
        Assert.Equal(0, await Servicio().PorLiberarAsync("T01", Hoy));
        Assert.Same(ResultadoLiberacionBloqueos.Nada, await Servicio().LiberarPasadosAsync("T01", Hoy));
    }

    [Fact]
    public async Task UnaLiberacionQueFallaSeReintentaYALosSieteDiasSeDaPorTerminada()
    {
        await PrepararAsync();
        await Servicio().CerrarNocheAsync("T01", Hoy, ServicioCierreReservas.OrigenAutomatico, "Agente");
        _avaibook.FallaAlLiberar = true;

        var l = await Servicio().LiberarPasadosAsync("T01", Hoy.AddDays(1));
        Assert.Empty(l.Liberados);
        Assert.Equal(3, l.Pendientes.Count);
        Assert.Equal(3, await Servicio().PorLiberarAsync("T01", Hoy.AddDays(1)));

        await Servicio().LiberarPasadosAsync("T01", Hoy.AddDays(ServicioCierreReservas.DiasReintentoLiberar));
        Assert.Equal(0, await Servicio().PorLiberarAsync("T01", Hoy.AddDays(ServicioCierreReservas.DiasReintentoLiberar)));
    }

    private static ContextoAccion Contexto(IBaseDatos bd, DateTime ahora, DateTime? ultimo = null)
    {
        var cfg = new ConfiguracionAccion(NivelAutomatizacion.Automatica, new Horario(TipoHorario.CadaDia, new TimeSpan(20, 0, 0)), false);
        return new ContextoAccion(bd, "T01", new Actor("Agente", EsProceso: true), ahora, cfg, ultimo, cfg.Horario.InicioPeriodo(ahora));
    }

    [Fact]
    public async Task LaAccionCierraALaHoraAvisaYAlDiaSiguienteLibera()
    {
        await PrepararAsync();
        var aviso = new AvisoFalso();
        var accion = new AccionCierreReservas(Servicio(), aviso);

        // Antes de las 20:00: el periodo en curso empezó ayer a las 20:00 y ya se hizo; nada pendiente.
        Assert.Null(await accion.PendienteAsync(Contexto(Bd, Hoy.AddHours(19), Hoy.AddDays(-1).AddHours(20).AddMinutes(1)), default));

        var c = Contexto(Bd, Hoy.AddHours(20).AddMinutes(5), Hoy.AddDays(-1).AddHours(20).AddMinutes(1));
        var p = await accion.PendienteAsync(c, default);
        Assert.NotNull(p);
        var r = await accion.EjecutarAsync(c, p, null, default);
        Assert.True(r.Correcto);
        Assert.Equal("Noche del 23/02: 3 pisos cerrados", r.Texto);
        Assert.Contains("Avisado", r.Detalle.Last());
        Assert.Single(aviso.Cierres);

        // Al día siguiente a las 20:05: primero libera lo de ayer y luego cierra la noche nueva.
        var manana = Contexto(Bd, Hoy.AddDays(1).AddHours(20).AddMinutes(5), Hoy.AddHours(20).AddMinutes(5));
        r = await accion.EjecutarAsync(manana, await accion.PendienteAsync(manana, default), null, default);
        Assert.Equal("Noche del 24/02: 3 pisos cerrados; 3 bloqueos pasados liberados", r.Texto);
        Assert.Equal(3, _avaibook.Liberadas.Count);
    }

    [Fact]
    public async Task SiSeEjecutaConRetrasoAlDiaSiguienteNoCierraNada()
    {
        await PrepararAsync();
        var accion = new AccionCierreReservas(Servicio(), null);
        await Servicio().CerrarNocheAsync("T01", Hoy, ServicioCierreReservas.OrigenAutomatico, "Agente");
        _avaibook.Bloqueadas.Clear();

        // Equipo apagado a las 20:00 del 24: el agente despierta el 25 a las 09:00. Libera lo del 23 y no cierra la del 25 (aún no es su hora).
        var c = Contexto(Bd, Hoy.AddDays(2).AddHours(9), Hoy.AddHours(20).AddMinutes(5));
        var p = await accion.PendienteAsync(c, default);
        Assert.NotNull(p);
        var r = await accion.EjecutarAsync(c, p, null, default);
        Assert.Equal("3 bloqueos pasados liberados", r.Texto);
        Assert.Empty(_avaibook.Bloqueadas);
        Assert.Null(await accion.PendienteAsync(c, default));
    }

    [Fact]
    public async Task SiNoSePuedeCerrarNingunPisoFallaYAvisaUnaVez()
    {
        await PrepararAsync();
        var aviso = new AvisoFalso();
        _avaibook.FallaAlBloquear.UnionWith(["101", "102", "103"]);
        var accion = new AccionCierreReservas(Servicio(), aviso);
        var c = Contexto(Bd, Hoy.AddHours(20).AddMinutes(5), Hoy.AddDays(-1).AddHours(20).AddMinutes(1));

        var r = await accion.EjecutarAsync(c, await accion.PendienteAsync(c, default), null, default);
        Assert.False(r.Correcto);
        Assert.Contains("bloquea", r.Fallo!.QueHacer);
        Assert.Single(aviso.Fallos);
        Assert.Empty(aviso.Cierres);
    }

    // ---------- aviso por WhatsApp y comando «bloquea» ----------

    private async Task<(int Ronald, int Marta, int Otro)> TercerosCasaAsync(CasaFalsa casa)
    {
        var ronald = await DatosSinteticos.TerceroPersonaAsync(Bd, "Ronald", "Sintetico");
        var marta = await DatosSinteticos.TerceroPersonaAsync(Bd, "Marta", "Operadora");
        var otro = await DatosSinteticos.TerceroPersonaAsync(Bd, "Pedro", "Sinpermiso");
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO NukiTercerosWhatsApp (IdSociedad, IdTercero, Funcion, Activo) VALUES ('T01', ?, 'AVISO_CIERRE', True)", ronald);
            await s.EjecutarAsync("INSERT INTO NukiTercerosWhatsApp (IdSociedad, IdTercero, Funcion, Activo) VALUES ('T01', ?, 'AVISO_CIERRE', True)", marta);
            await s.EjecutarAsync("INSERT INTO NukiTercerosWhatsApp (IdSociedad, IdTercero, Funcion, Activo) VALUES ('T01', ?, 'COMANDOS', True)", ronald);
            await s.EjecutarAsync("INSERT INTO NukiTercerosWhatsApp (IdSociedad, IdTercero, Funcion, Activo) VALUES ('T01', ?, 'AVISO_LLEGADA', True)", otro);
            return true;
        });
        casa.Moviles[ronald] = "34600000001";
        casa.Moviles[marta] = "34600000002";
        casa.Moviles[otro] = "34600000003";
        return (ronald, marta, otro);
    }

    private Task RecibidoAsync(string movil, string texto, DateTime fecha) =>
        Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO MensajesWhatsApp (IdSociedad, Movil, Sentido, Tipo, Texto, Estado, FechaMensaje, Visto) VALUES ('T01', ?, 'Recibido', 'Texto', ?, 'Recibido', ?, False)",
            movil, texto, fecha));

    [Fact]
    public async Task ElAvisoVaALosTercerosDelCierreConLaFechaYLosPisosEnUnaLinea()
    {
        await PrepararAsync();
        var casa = new CasaFalsa();
        var (ronald, marta, otro) = await TercerosCasaAsync(casa);
        var aviso = new AvisoCierreWhatsApp(Bd, casa);
        var cierre = (await Servicio().CerrarNocheAsync("T01", Hoy, ServicioCierreReservas.OrigenAutomatico, "Agente")).Valor;

        var lineas = await aviso.AvisarAsync("T01", cierre);
        Assert.Equal([ronald, marta], casa.Avisos.Select(a => a.Tercero));
        Assert.DoesNotContain(casa.Avisos, a => a.Tercero == otro);
        Assert.All(casa.Avisos, a => Assert.Equal(AvisoCierreWhatsApp.Plantilla, a.Plantilla));
        Assert.Equal(["23/02", "cerrados: Piso Dos, Piso Tres, Piso Uno"], casa.Avisos[0].Valores);
        Assert.Equal(["Avisado Ronald: WhatsApp a +34 600 000 001", "Avisado Marta: WhatsApp a +34 600 000 001"], lineas);

        await aviso.AvisarFalloAsync("T01", Hoy, new Error("X", "Avaibook no contesta.\nReinténtalo.", null, null, null));
        Assert.Equal(AvisoCierreWhatsApp.PlantillaFallo, casa.Avisos[^1].Plantilla);
        Assert.Equal("Avaibook no contesta. Reinténtalo.", casa.Avisos[^1].Valores[1]);
    }

    [Fact]
    public async Task SinDestinatariosNoSeAvisaYSeDiceDondePonerlos()
    {
        await PrepararAsync();
        var casa = new CasaFalsa();
        var cierre = (await Servicio().CerrarNocheAsync("T01", Hoy, ServicioCierreReservas.OrigenAutomatico, "Agente")).Valor;
        var lineas = await new AvisoCierreWhatsApp(Bd, casa).AvisarAsync("T01", cierre);
        Assert.Contains("Nuki › «Avisos por WhatsApp»", Assert.Single(lineas));
        Assert.Empty(casa.Avisos);
    }

    [Theory]
    [InlineData("bloquea", true)]
    [InlineData("  Bloquea. ", true)]
    [InlineData("BLOQUÉA!", true)]
    [InlineData("«bloquea»", true)]
    [InlineData("bloquear", false)]
    [InlineData("no bloquea", false)]
    [InlineData("", false)]
    public void ReconoceElComandoBloquea(string texto, bool esperado) => Assert.Equal(esperado, ComandosWhatsAppReservas.EsBloquea(texto));

    [Fact]
    public async Task BloqueaDeUnAutorizadoCierraLaNocheYContestaUnaSolaVez()
    {
        await PrepararAsync();
        var casa = new CasaFalsa();
        await TercerosCasaAsync(casa);
        _avaibook.Ocupadas.Add(("102", Hoy));
        await RecibidoAsync("34600000001", "Bloquea", Hoy.AddHours(20).AddMinutes(1));
        await RecibidoAsync("34600000002", "bloquea", Hoy.AddHours(20).AddMinutes(2)); // Marta: recibe el aviso, pero no manda comandos
        await RecibidoAsync("34600000001", "Hola", Hoy.AddHours(20).AddMinutes(3));     // no es un comando
        var comandos = new ComandosWhatsAppReservas(Bd, casa, Servicio(), _reloj);

        Assert.Equal(1, await comandos.PorAtenderAsync("T01"));
        var lineas = await comandos.AtenderAsync("T01");
        Assert.Contains("cerrados: Piso Tres, Piso Uno", Assert.Single(lineas));
        var (movil, texto) = Assert.Single(casa.Respuestas);
        Assert.Equal("34600000001", movil);
        Assert.Equal("Hecho. Noche del 23/02: cerrados: Piso Tres, Piso Uno; ya ocupados o cerrados en Avaibook: Piso Dos.", texto);
        Assert.All(await BloqueosAsync(), b => Assert.Equal(ServicioCierreReservas.OrigenComando, b.Origen));

        // Ya atendido: ni el programa ni el agente lo vuelven a atender.
        Assert.Equal(0, await comandos.PorAtenderAsync("T01"));
        Assert.Empty(await comandos.AtenderAsync("T01"));
        Assert.Single(casa.Respuestas);
    }

    [Fact]
    public async Task UnBloqueaVistoTardeNoCierraNadaYLoDice()
    {
        await PrepararAsync();
        var casa = new CasaFalsa();
        await TercerosCasaAsync(casa);
        await RecibidoAsync("34600000001", "bloquea", Hoy.AddHours(18));
        var lineas = await new ComandosWhatsAppReservas(Bd, casa, Servicio(), _reloj).AtenderAsync("T01");
        Assert.Contains("visto tarde", Assert.Single(lineas));
        Assert.StartsWith("He visto tarde tu «bloquea» de las 18:00", Assert.Single(casa.Respuestas).Texto);
        Assert.Empty(await BloqueosAsync());
        Assert.Empty(_avaibook.Bloqueadas);
    }

    [Fact]
    public async Task LaAccionDeComandosRecogeYAtiendeSoloSiHayAutorizados()
    {
        await PrepararAsync();
        var casa = new CasaFalsa();
        var accion = new AccionComandosWhatsApp(new ComandosWhatsAppReservas(Bd, casa, Servicio(), _reloj), casa);
        var c = Contexto(Bd, _reloj.Ahora);
        Assert.Null(await accion.PendienteAsync(c, default));
        Assert.Equal(0, casa.Recogidas);

        await TercerosCasaAsync(casa);
        await RecibidoAsync("34600000001", "bloquea", Hoy.AddHours(20));
        var p = await accion.PendienteAsync(c, default);
        Assert.Equal(1, casa.Recogidas);
        Assert.Equal(1, p!.Cantidad);
        var r = await accion.EjecutarAsync(c, p, null, default);
        Assert.Equal("1 comando atendido", r.Texto);
        Assert.Null(await accion.PendienteAsync(c, default));
    }

    private sealed class CasaFalsa : IWhatsAppCasa
    {
        public List<(int Tercero, string Plantilla, IReadOnlyList<string> Valores)> Avisos { get; } = [];
        public List<(string Movil, string Texto)> Respuestas { get; } = [];
        public int Recogidas { get; private set; }

        public Task<bool> DisponibleAsync(string idSociedad) => Task.FromResult(true);

        public Task<Resultado<string>> EnviarAvisoAsync(string idSociedad, int idTercero, string plantilla, IReadOnlyList<string> valores, string tipoOrigen, string operador,
            CancellationToken cancelacion = default)
        {
            Avisos.Add((idTercero, plantilla, valores));
            return Task.FromResult(Resultado<string>.Correcto("WhatsApp a +34 600 000 001"));
        }

        public Task<Resultado<string>> ResponderAsync(string idSociedad, string movil, string texto, string operador, CancellationToken cancelacion = default)
        {
            Respuestas.Add((movil, texto));
            return Task.FromResult(Resultado<string>.Correcto("WhatsApp a " + movil));
        }

        public Dictionary<int, string> Moviles { get; } = [];

        public Task<IReadOnlyList<string>> MovilesAsync(int idTercero) =>
            Task.FromResult<IReadOnlyList<string>>(Moviles.TryGetValue(idTercero, out var m) ? [m] : []);

        public Task<Resultado> RecogerAsync(string idSociedad, CancellationToken cancelacion = default)
        {
            Recogidas++;
            return Task.FromResult(Resultado.Correcto());
        }
    }

    private sealed class AvisoFalso : IAvisoCierreReservas
    {
        public List<ResultadoCierreReservas> Cierres { get; } = [];
        public List<Error> Fallos { get; } = [];

        public Task<IReadOnlyList<string>> AvisarAsync(string idSociedad, ResultadoCierreReservas cierre, CancellationToken cancelacion = default)
        {
            Cierres.Add(cierre);
            return Task.FromResult<IReadOnlyList<string>>(["Avisado Tercero sintético: WhatsApp a +34600000001"]);
        }

        public Task<IReadOnlyList<string>> AvisarFalloAsync(string idSociedad, DateTime noche, Error error, CancellationToken cancelacion = default)
        {
            Fallos.Add(error);
            return Task.FromResult<IReadOnlyList<string>>([]);
        }
    }

    private sealed class AvaibookFalso : IClienteAvaibook
    {
        public HashSet<(string Id, DateTime Noche)> Ocupadas { get; } = [];
        public HashSet<string> FallaAlBloquear { get; } = [];
        public bool FallaAlLiberar { get; set; }
        public List<(string Id, DateTime Noche)> Consultas { get; } = [];
        public List<(string Id, DateTime Noche)> Bloqueadas { get; } = [];
        public List<(string Id, DateTime Noche)> Liberadas { get; } = [];

        public Task<Resultado<IReadOnlyList<ReservaAvaibook>>> ReservasAsync(string direccion, string token, DateTime d, DateTime h, CancellationToken c = default) =>
            throw new InvalidOperationException("La prueba no importa.");

        public Task<Resultado<int>> DisponibilidadAsync(string direccion, string token, string id, DateTime noche, CancellationToken c = default)
        {
            Assert.Equal("token-avaibook-sintetico", token);
            Consultas.Add((id, noche));
            return Task.FromResult(Resultado<int>.Correcto(Ocupadas.Contains((id, noche)) || Bloqueadas.Contains((id, noche)) ? 0 : 1));
        }

        public Task<Resultado> BloquearNocheAsync(string direccion, string token, string id, DateTime noche, CancellationToken c = default)
        {
            if (FallaAlBloquear.Contains(id))
                return Task.FromResult(Resultado.Fallo(new Error("Avaibook.Error", "Avaibook no ha dejado bloquear la noche: ha respondido 500.", null, null, "Ciérrala a mano.")));
            Bloqueadas.Add((id, noche));
            return Task.FromResult(Resultado.Correcto());
        }

        public Task<Resultado> LiberarNocheAsync(string direccion, string token, string id, DateTime noche, CancellationToken c = default)
        {
            if (FallaAlLiberar)
                return Task.FromResult(Resultado.Fallo(new Error("Avaibook.Error", "Avaibook no ha dejado liberar la noche: ha respondido 400.", null, null, "Libérala a mano.")));
            Liberadas.Add((id, noche));
            return Task.FromResult(Resultado.Correcto());
        }
    }
}
