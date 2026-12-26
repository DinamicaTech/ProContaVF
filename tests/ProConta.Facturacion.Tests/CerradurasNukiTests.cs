using System.Text.Json;
using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Reglas sin red ni base de datos de la pestaña «Cerraduras» (integraciones/nuki/gestion-cerraduras): lo que se lee de la API (estado, batería, registro),
/// lo que se le manda (filtros del registro, cambios parciales, códigos sin fin), el estado de cada código, el primer uso como hora de llegada, el código
/// nuevo sin reserva y los caducados que se borran. Datos inventados.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class CerradurasNukiTests
{
    private static readonly DateTime Ahora = new(2026, 12, 26, 16, 40, 0);

    private static CerraduraGuardada Cerradura(string id = "111", int? activo = 7) =>
        new(1, id, "Piso " + id, activo, true, 1, 3, true, null, 80, false, false, null, null, null, Ahora);

    private static VentaPorFacturar Venta(int id, DateTime entrada, int noches, string? idNuki, string? codigo = "345678") => new()
    {
        IdVentaPorFacturar = id, IdSociedad = "T01", IdOrigenVenta = 1, FechaReferencia = entrada, FechaFin = entrada.AddDays(noches), Cantidad = noches,
        IdActivo = 7, CodigoAcceso = codigo, IdAutorizacionNuki = idNuki, Referencia = $"HM{id}", Titular = "Huésped inventado",
    };

    private static RegistroNuki Uso(string id, string? auth, DateTime utc, int accion = 1, int resultado = 0, int disparador = 255) =>
        new(id, auth, "HM1", accion, disparador, resultado, utc);

    [Fact]
    public void LeeElEstadoLaBateriaElFirmwareYElCierreAutomaticoDeCadaCerradura()
    {
        var c = ClienteNukiHttp.LeerCerraduras(
            """
            [{"smartlockId":111,"name":"Piso uno","serverState":0,"firmwareVersion":263944,"config":{"keypadPaired":true},
              "advancedConfig":{"autoLock":true,"autoLockTimeout":180},
              "state":{"state":1,"doorState":2,"batteryCharge":78,"batteryCritical":false,"keypadBatteryCritical":true}},
             {"smartlockId":222,"name":"Piso dos","serverState":4,"advancedConfig":{"autoLockEnabled":false}},
             {"smartlockId":333,"name":"Sin nada"}]
            """);
        Assert.Equal(new EstadoCerraduraNukiApi(1, 2, true, 78, false, true, "4.7.8", "Cierre automático a los 3 min"), c[0].Estado);
        Assert.Equal(new EstadoCerraduraNukiApi(null, null, false, null, false, false, null, "Sin cierre automático"), c[1].Estado);
        Assert.Null(c[2].Estado);
        Assert.Equal("Cerrada", ServicioCerradurasNuki.TextoEstado(1));
        Assert.False(ServicioCerradurasNuki.EstaAbierta(1));
        Assert.True(ServicioCerradurasNuki.EstaAbierta(3));
    }

    [Fact]
    public void LeeElRegistroConSuAutorizacionYPideSoloLoPermitido()
    {
        var r = ClienteNukiHttp.LeerRegistro(
            """[{"id":"l1","authId":"a1","name":"HM1","action":1,"trigger":255,"state":0,"date":"2026-12-26T11:05:00.000Z"},{"id":"l2","action":3,"trigger":255,"state":224,"date":"2026-12-25T17:42:00Z"},{"id":"sin fecha"}]""");
        Assert.Equal(2, r.Count);
        Assert.Equal(new RegistroNuki("l1", "a1", "HM1", 1, 255, 0, new DateTime(2026, 12, 26, 11, 5, 0, DateTimeKind.Utc)), r[0]);
        Assert.Null(r[1].IdAutorizacion);
        Assert.False(ServicioCerradurasNuki.EsUso(r[1])); // código incorrecto
        Assert.True(ServicioCerradurasNuki.EsUso(r[0] with { Accion = 3, Resultado = 1 })); // pestillo con «motor bloqueado»: el huésped ha entrado
        Assert.Equal("código incorrecto", ServicioCerradurasNuki.TextoResultado(224));

        Assert.Equal("smartlock/111/log?limit=50", ClienteNukiHttp.RutaRegistro("111", new ConsultaRegistroNuki(500)));
        Assert.Equal("smartlock/111/log?limit=1", ClienteNukiHttp.RutaRegistro("111", new ConsultaRegistroNuki(0)));
        Assert.Equal("smartlock/111/log?limit=50&fromDate=2027-03-15T14%3A00%3A00.000Z&authId=a1",
            ClienteNukiHttp.RutaRegistro("111", new ConsultaRegistroNuki(DesdeUtc: new DateTime(2027, 3, 15, 14, 0, 0), IdAutorizacion: "a1")));
    }

    [Fact]
    public void LosCambiosVanConLaAutorizacionEnteraYSinFinEnNull()
    {
        Assert.Equal("""{"enabled":false}""", ClienteNukiHttp.CuerpoCambio(new CambioAutorizacionNuki(Activa: false)));
        // Nuki borra las fechas que no llegan en el cuerpo, también al desactivar (prueba real del 26/12/2026): va la autorización entera con el cambio encima.
        var conFechas = new AutorizacionNuki("a2", 13, "HM1", "345678", new DateTime(2027, 3, 15, 14, 0, 0), new DateTime(2027, 3, 16, 11, 0, 0), true);
        Assert.Equal("""{"name":"HM1","code":345678,"allowedWeekDays":127,"allowedFromTime":0,"allowedUntilTime":0,"enabled":false,"allowedFromDate":"2027-03-15T14:00:00.000Z","allowedUntilDate":"2027-03-16T11:00:00.000Z"}""",
            ClienteNukiHttp.CuerpoCambio(new CambioAutorizacionNuki(Activa: false) { Actual = conFechas }));
        Assert.EndsWith("\"enabled\":true,\"allowedFromDate\":\"2027-03-15T14:00:00.000Z\",\"allowedUntilDate\":null}",
            ClienteNukiHttp.CuerpoCambio(new CambioAutorizacionNuki(Activa: true) { Actual = conFechas with { HastaUtc = null } }));
        var actual = new AutorizacionNuki("a1", 13, "Limpieza ", "583947", null, null, false) { DiasSemana = 124, DesdeMinutos = 600, HastaMinutos = 840 };
        Assert.Equal("""{"name":"Limpieza","code":583947,"allowedWeekDays":124,"allowedFromTime":600,"allowedUntilTime":840,"enabled":false,"allowedFromDate":"2027-03-15T14:00:00.000Z","allowedUntilDate":"2027-03-16T11:00:00.000Z"}""",
            ClienteNukiHttp.CuerpoCambio(new CambioAutorizacionNuki(DesdeUtc: new DateTime(2027, 3, 15, 14, 0, 0), HastaUtc: new DateTime(2027, 3, 16, 11, 0, 0)) { Actual = actual }));
        var app = new AutorizacionNuki("u1", 0, "Operador", null, null, null, true);
        Assert.Equal("""{"name":"Operador","allowedWeekDays":127,"allowedFromTime":0,"allowedUntilTime":0,"enabled":true,"allowedFromDate":"2027-03-15T14:00:00.000Z","allowedUntilDate":null}""",
            ClienteNukiHttp.CuerpoCambio(new CambioAutorizacionNuki(DesdeUtc: new DateTime(2027, 3, 15, 14, 0, 0), SinFin: true) { Actual = app }));

        var cuerpo = ClienteNukiHttp.Cuerpo(new CodigoNuki("Limpieza", "583947", new DateTime(2026, 12, 26, 23, 0, 0), new DateTime(2026, 12, 26, 23, 0, 0))
        { SinFin = true, DiasSemana = ServicioCerradurasNuki.LunesAViernes, DesdeMinutos = 600, HastaMinutos = 840 }, alta: true);
        using var json = JsonDocument.Parse(cuerpo);
        var r = json.RootElement;
        Assert.False(r.TryGetProperty("allowedUntilDate", out _));
        Assert.Equal(124, r.GetProperty("allowedWeekDays").GetInt32());
        Assert.Equal((600, 840), (r.GetProperty("allowedFromTime").GetInt32(), r.GetProperty("allowedUntilTime").GetInt32()));
        Assert.False(r.GetProperty("remoteAllowed").GetBoolean());
    }

    [Fact]
    public void CadaCodigoEstaEnCursoFuturoPermanenteOCaducado()
    {
        var ahora = new DateTime(2026, 12, 26, 15, 0, 0, DateTimeKind.Utc);
        AutorizacionNuki A(DateTime? d, DateTime? h) => new("x", 13, "X", "345678", d, h, true);
        Assert.Equal(EstadoCodigoNuki.EnCurso, ServicioCerradurasNuki.EstadoCodigo(A(ahora.AddDays(-1), ahora.AddDays(1)), ahora));
        Assert.Equal(EstadoCodigoNuki.Futuro, ServicioCerradurasNuki.EstadoCodigo(A(ahora.AddDays(1), ahora.AddDays(2)), ahora));
        Assert.Equal(EstadoCodigoNuki.Permanente, ServicioCerradurasNuki.EstadoCodigo(A(ahora.AddDays(-1), null), ahora));
        Assert.Equal(EstadoCodigoNuki.Caducado, ServicioCerradurasNuki.EstadoCodigo(A(ahora.AddDays(-3), ahora.AddMinutes(-1)), ahora));
    }

    [Fact]
    public void ElPrimerUsoEsElUsoBuenoMasAntiguoDeEseCodigoDesdeLaEntradaEnHoraDeMadrid()
    {
        var desde = new DateTime(2026, 12, 25, 23, 0, 0, DateTimeKind.Utc); // 26/12 00:00 en Madrid
        List<RegistroNuki> registro =
        [
            Uso("1", "a1", new DateTime(2026, 12, 26, 18, 0, 0, DateTimeKind.Utc)),
            Uso("2", "a1", new DateTime(2026, 12, 26, 15, 37, 0, DateTimeKind.Utc)),
            Uso("3", "a1", new DateTime(2026, 12, 26, 15, 30, 0, DateTimeKind.Utc), resultado: 224),     // código incorrecto
            Uso("4", "a2", new DateTime(2026, 12, 26, 14, 0, 0, DateTimeKind.Utc)),                      // otro código
            Uso("5", "a1", new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)),                      // antes de la entrada
            Uso("6", "a1", new DateTime(2026, 12, 26, 15, 0, 0, DateTimeKind.Utc), accion: 240),         // no es abrir ni cerrar
        ];
        var p = ServicioCerradurasNuki.PrimerUso(registro, "a1", null, desde);
        Assert.Equal("2", p?.Id);
        Assert.Equal("16:37", ServicioCerradurasNuki.HoraLlegada(p!));
        Assert.Null(ServicioCerradurasNuki.PrimerUso(registro, "a9", null, desde));
        // También vale el id de la autorización dentro de la cerradura.
        Assert.Equal("4", ServicioCerradurasNuki.PrimerUso(registro, "web-a2", "a2", desde)?.Id);
    }

    [Fact]
    public void ElCodigoNuevoSinReservaSeValidaCampoACampo()
    {
        var hoy = Ahora.Date;
        var bueno = new CodigoLibreNuki(["111"], "Limpieza", hoy.AddDays(1), null, ClienteNukiHttp.TodosLosDias, null, null, "583947");
        Assert.Empty(ServicioCerradurasNuki.ValidarCodigoLibre(bueno, hoy));
        var malo = bueno with { Cerraduras = [], Nombre = new string('x', 21), Codigo = "120345", Hasta = hoy.AddDays(-1), DesdeHora = TimeSpan.FromHours(10) };
        var campos = ServicioCerradurasNuki.ValidarCodigoLibre(malo, hoy).Select(e => e.Codigo[ServicioCerradurasNuki.CodigoCampo.Length..]).ToList();
        Assert.Equal(["Cerradura", "Nombre", "Codigo", "Hasta", "Hasta", "Horas"], campos);
        Assert.All(ServicioCerradurasNuki.ValidarCodigoLibre(malo, hoy), e => Assert.False(string.IsNullOrWhiteSpace(e.AccionCorrectora)));

        Assert.True(ServicioCerradurasNuki.LeerHoras("10:00–14:00", out var d, out var h));
        Assert.Equal((TimeSpan.FromHours(10), TimeSpan.FromHours(14)), (d!.Value, h!.Value));
        Assert.True(ServicioCerradurasNuki.LeerHoras("", out d, out h));
        Assert.Null(d);
        Assert.False(ServicioCerradurasNuki.LeerHoras("14:00-10:00", out _, out _));
    }

    [Fact]
    public void ElPanelJuntaCadaCodigoConSuReservaMarcaLaLlegadaYSoloBorraLosCaducadosDelTeclado()
    {
        var c = Cerradura();
        var entrada = new DateTime(2026, 12, 26);
        var reserva = Venta(5, entrada, 3, "a1");
        var vieja = Venta(6, new DateTime(2026, 12, 10), 2, "a3", "456789");
        var autorizaciones = new Dictionary<string, IReadOnlyList<AutorizacionNuki>>
        {
            ["111"] =
            [
                new("a1", 13, "HM5", "345678", new DateTime(2026, 12, 26, 14, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 29, 11, 0, 0, DateTimeKind.Utc), true),
                new("a2", 13, "Limpieza", "583947", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), null, true),
                new("a3", 13, "HM6", "456789", new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 12, 11, 0, 0, DateTimeKind.Utc), true),
                new("a4", 0, "Operador", null, null, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), true), // la aplicación, caducada: no se borra
            ],
        };
        var registro = new Dictionary<string, IReadOnlyList<RegistroNuki>>
        {
            ["111"] = [Uso("r2", "a1", new DateTime(2026, 12, 26, 15, 40, 0, DateTimeKind.Utc)), Uso("r1", "a1", new DateTime(2026, 12, 26, 15, 37, 0, DateTimeKind.Utc)),
                       Uso("r0", "a2", new DateTime(2026, 12, 26, 9, 0, 0, DateTimeKind.Utc))],
        };
        var panel = ServicioCerradurasNuki.Componer(Ahora, [c], autorizaciones, registro, [reserva, vieja], [], []);

        Assert.Equal(["a1", "a2", "a4", "a3"], panel.Codigos.Select(x => x.Autorizacion.Id));
        Assert.Equal(5, panel.Codigos[0].Reserva?.IdVentaPorFacturar);
        Assert.Null(panel.Codigos[1].Reserva);
        Assert.Equal(EstadoCodigoNuki.Permanente, panel.Codigos[1].Estado);
        Assert.Equal(4, panel.Autorizaciones(c));
        Assert.Equal(["r2", "r1", "r0"], panel.Registro.Select(x => x.Registro.Id));
        Assert.Equal([false, true, false], panel.Registro.Select(x => x.Llegada));
        Assert.Equal(5, panel.Registro[0].Reserva?.IdVentaPorFacturar);

        var caducados = ServicioCerradurasNuki.Caducados(panel);
        Assert.Equal("a3", Assert.Single(caducados).Autorizacion.Id);
        Assert.Equal(6, caducados[0].Reserva?.IdVentaPorFacturar);
    }
}
