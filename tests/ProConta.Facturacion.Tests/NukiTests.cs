using System.Net;
using System.Text.Json;
using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Reglas sin red ni base de datos de la integración con Nuki (integraciones/nuki): el código al azar, la ventana de validez en UTC desde la hora de Madrid,
/// el nombre de la autorización, el mensaje al huésped, cuándo se puede crear el código y lo que se envía y se lee de la API.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class NukiTests
{
    private static VentaPorFacturar Venta(DateTime entrada, int noches, bool anulada = false, int? activo = 7, string? codigo = null, string? idNuki = null) => new()
    {
        IdVentaPorFacturar = 12, IdSociedad = "T01", IdOrigenVenta = 1, FechaReferencia = entrada, FechaFin = entrada.AddDays(noches), Cantidad = noches,
        Anulada = anulada, IdActivo = activo, CodigoAcceso = codigo, IdAutorizacionNuki = idNuki, Referencia = "HMABCDEFGHIJKLMNOPQRSTUV",
    };

    private static readonly ConexionNuki Conexion = new("T01", true, "token", null, ServicioNuki.HoraDesdePorDefecto, ServicioNuki.HoraHastaPorDefecto, 3, null);
    private static readonly IReadOnlyList<CerraduraNuki> Cerraduras = [new(1, "111", "Piso uno", 7, true), new(2, "222", "Piso dos", null, true)];

    [Fact]
    public void ElCodigoTieneSeisCifrasDelUnoAlNueveNoEmpiezaPorDoceYNoSeRepite()
    {
        // Un azar que da primero «12…» y luego un código ya usado: el programa sigue hasta uno válido.
        var cifras = new Queue<int>([1, 2, 3, 4, 5, 6, 4, 4, 4, 4, 4, 4, 5, 5, 5, 5, 5, 5]);
        var codigo = ServicioNuki.GenerarCodigo((_, _) => cifras.Dequeue(), ["444444", null]);
        Assert.Equal("555555", codigo);
        for (var i = 0; i < 300; i++)
            Assert.True(ServicioNuki.EsCodigoNuki(ServicioNuki.GenerarCodigo(System.Security.Cryptography.RandomNumberGenerator.GetInt32, [])));
        Assert.False(ServicioNuki.EsCodigoNuki("123456"));
        Assert.False(ServicioNuki.EsCodigoNuki("103456"));
        Assert.False(ServicioNuki.EsCodigoNuki("34567"));
        Assert.True(ServicioNuki.EsCodigoNuki("213456"));
    }

    [Fact]
    public void LaVentanaVaDeLaHoraDeLlegadaALaDeSalidaEnHoraDeMadridYSePideEnUtc()
    {
        var invierno = ServicioNuki.Ventana(Venta(new DateTime(2027, 3, 10), 3), ServicioNuki.HoraDesdePorDefecto, ServicioNuki.HoraHastaPorDefecto);
        Assert.Equal(new DateTime(2027, 3, 10, 15, 0, 0), invierno.Desde);
        Assert.Equal(new DateTime(2027, 3, 13, 12, 0, 0), invierno.Hasta);
        Assert.Equal(new DateTime(2027, 3, 10, 14, 0, 0, DateTimeKind.Utc), invierno.DesdeUtc);
        Assert.Equal(new DateTime(2027, 3, 13, 11, 0, 0, DateTimeKind.Utc), invierno.HastaUtc);
        // En verano Madrid va a UTC+2; la estancia cruza el cambio de hora de octubre.
        var cambio = ServicioNuki.Ventana(Venta(new DateTime(2027, 10, 30), 2), new TimeSpan(16, 30, 0), new TimeSpan(11, 0, 0));
        Assert.Equal(new DateTime(2027, 10, 30, 14, 30, 0, DateTimeKind.Utc), cambio.DesdeUtc);
        Assert.Equal(new DateTime(2027, 11, 1, 10, 0, 0, DateTimeKind.Utc), cambio.HastaUtc);
        Assert.Equal("2027-03-10T14:00:00.000Z", ClienteNukiHttp.FechaApi(invierno.DesdeUtc));
    }

    [Fact]
    public void ElNombreEsLaReferenciaHastaVeinteCaracteres()
    {
        Assert.Equal("HMABCDEFGHIJKLMNOPQR", ServicioNuki.NombreAutorizacion(Venta(new DateTime(2027, 1, 1), 1)));
        Assert.Equal("Venta 12", ServicioNuki.NombreAutorizacion(new VentaPorFacturar { IdVentaPorFacturar = 12, IdSociedad = "T01" }));
    }

    [Fact]
    public void ElMensajeRellenaLasMarcasYLlevaSiempreElCodigo()
    {
        var m = ServicioNuki.Mensaje("Piso {piso}: {entrada} {horaDesde} – {salida} {horaHasta}", "345678", "Cádiz 3", new DateTime(2027, 1, 10), new DateTime(2027, 1, 13),
            new TimeSpan(15, 0, 0), new TimeSpan(12, 0, 0));
        Assert.Equal("Piso Cádiz 3: 10/01/2027 15:00 – 13/01/2027 12:00\n345678", m);
        var porDefecto = ServicioNuki.Mensaje(null, "345678", "Cádiz 3", new DateTime(2027, 1, 10), new DateTime(2027, 1, 13), new TimeSpan(15, 0, 0), new TimeSpan(12, 0, 0));
        Assert.Contains("345678", porDefecto);
        Assert.Contains("¡Hola!", porDefecto);
        Assert.DoesNotContain("{", porDefecto);
    }

    [Fact]
    public void SoloSeCreaParaReservasVivasConPisoConCerraduraYSinCodigo()
    {
        var hoy = new DateTime(2026, 12, 26);
        Assert.Null(ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3), hoy, Conexion, Cerraduras));
        Assert.Null(ServicioNuki.MotivoNoCrear(Venta(new DateTime(2026, 12, 24), 3), hoy, Conexion, Cerraduras));
        Assert.Contains("ha acabado", ServicioNuki.MotivoNoCrear(Venta(new DateTime(2026, 12, 20), 3), hoy, Conexion, Cerraduras)!.Mensaje);
        Assert.Contains("anulada", ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3, anulada: true), hoy, Conexion, Cerraduras)!.Mensaje);
        Assert.Contains("a mano", ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3, codigo: "998877"), hoy, Conexion, Cerraduras)!.Mensaje);
        Assert.Contains("ya tiene su código", ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3, codigo: "998877", idNuki: "abc"), hoy, Conexion, Cerraduras)!.Mensaje);
        Assert.Contains("no tiene piso", ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3, activo: null), hoy, Conexion, Cerraduras)!.Mensaje);
        Assert.Contains("cerradura de Nuki vinculada", ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3, activo: 9), hoy, Conexion, Cerraduras)!.Mensaje);
        Assert.Contains("Keypad", ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3), hoy, Conexion, [new(1, "111", "Piso uno", 7, false)])!.Mensaje);
        Assert.Contains("desactivada", ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3), hoy, Conexion with { Activa = false }, Cerraduras)!.Mensaje);
        Assert.Contains("configurada", ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3), hoy, null, Cerraduras)!.Mensaje);
        var sinToken = ServicioNuki.MotivoNoCrear(Venta(new DateTime(2027, 1, 10), 3), hoy, Conexion with { Token = null, MotivoToken = "no hay token de Nuki guardado" }, Cerraduras)!;
        Assert.Contains("no hay token", sinToken.Mensaje);
        Assert.NotNull(sinToken.AccionCorrectora);
    }

    [Fact]
    public void ElCuerpoDeAltaEsUnCodigoDeTecladoTodosLosDiasConLaVentanaEnUtc()
    {
        var cuerpo = ClienteNukiHttp.Cuerpo(new CodigoNuki("HM123", "345678", new DateTime(2027, 3, 10, 14, 0, 0), new DateTime(2027, 3, 13, 11, 0, 0)), alta: true);
        using var json = JsonDocument.Parse(cuerpo);
        var r = json.RootElement;
        Assert.Equal("HM123", r.GetProperty("name").GetString());
        Assert.Equal(13, r.GetProperty("type").GetInt32());
        Assert.Equal(345678, r.GetProperty("code").GetInt32());
        Assert.Equal("2027-03-10T14:00:00.000Z", r.GetProperty("allowedFromDate").GetString());
        Assert.Equal("2027-03-13T11:00:00.000Z", r.GetProperty("allowedUntilDate").GetString());
        Assert.Equal(127, r.GetProperty("allowedWeekDays").GetInt32());
        Assert.False(r.GetProperty("remoteAllowed").GetBoolean());
        using var cambio = JsonDocument.Parse(ClienteNukiHttp.Cuerpo(new CodigoNuki("HM123", "345678", DateTime.UtcNow, DateTime.UtcNow), alta: false));
        Assert.False(cambio.RootElement.TryGetProperty("type", out _));
        Assert.True(cambio.RootElement.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public void LeeLasCerradurasConSuTecladoYLasAutorizacionesConSuCodigo()
    {
        var cerraduras = ClienteNukiHttp.LeerCerraduras(
            """[{"smartlockId":17930000001,"name":"Piso uno","config":{"keypadPaired":true,"keypad2Paired":false}},{"smartlockId":17930000002,"name":"Piso dos","config":{"keypadPaired":false}}]""");
        Assert.Equal([new CerraduraNukiApi("17930000001", "Piso uno", true), new CerraduraNukiApi("17930000002", "Piso dos", false)], cerraduras);
        var auths = ClienteNukiHttp.LeerAutorizaciones(
            """[{"id":"6123abc","type":13,"name":"HM1","code":345678,"enabled":true,"allowedFromDate":"2027-03-10T14:00:00.000Z","allowedWeekDays":127},{"id":"x2","type":0,"name":"App"}]""");
        Assert.Equal(2, auths.Count);
        Assert.Equal("345678", auths[0].Codigo);
        Assert.Equal(new DateTime(2027, 3, 10, 14, 0, 0, DateTimeKind.Utc), auths[0].DesdeUtc);
        Assert.Null(auths[0].HastaUtc);
        Assert.Null(auths[1].Codigo);
    }

    [Fact]
    public void LosErroresDeNukiDicenPorQueYQueHacer()
    {
        var token = ClienteNukiHttp.ErrorHttp(HttpStatusCode.Unauthorized, "leer las cerraduras");
        Assert.Equal("Nuki.TokenRechazado", token.Codigo);
        Assert.Contains("401", token.Mensaje);
        Assert.Contains("Generar token", token.AccionCorrectora);
        Assert.Equal(ClienteNukiHttp.NoEncontrado, ClienteNukiHttp.ErrorHttp(HttpStatusCode.NotFound, "borrar el código").Codigo);
        foreach (var estado in new[] { HttpStatusCode.Forbidden, HttpStatusCode.Conflict, HttpStatusCode.TooManyRequests, HttpStatusCode.BadGateway, HttpStatusCode.BadRequest })
        {
            var e = ClienteNukiHttp.ErrorHttp(estado, "crear el código");
            Assert.False(string.IsNullOrWhiteSpace(e.AccionCorrectora));
        }
    }
}
