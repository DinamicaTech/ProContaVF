using System.Net;
using System.Net.Http;
using System.Text.Json;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;

namespace ProConta.WhatsApp.Tests;

/// <summary>
/// WhatsApp, entrega 6 (integraciones/whatsapp): aviso de la primera entrada por Nuki, contra una copia con datos sintéticos y AWS falso. El programa
/// publica en el bucket las reservas que vigilar con quién recibe el aviso y la plantilla, y recoge lo que ha enviado el intermediario: el mensaje
/// en el historial, la fecha del aviso y la hora de llegada en la reserva.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "WhatsApp")]
public sealed class LlegadasWhatsAppAccessTests : IDisposable
{
    private const string Sociedad = "T01";
    private const string Bucket = "proconta-whatsapp-t01-almacen";
    private static readonly DateTime Hoy = new(2026, 12, 28, 16, 0, 0);
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public LlegadasWhatsAppAccessTests() => ServicioWhatsApp.OlvidarPublicado();

    public void Dispose()
    {
        ServicioWhatsApp.OlvidarPublicado();
        _copia.Dispose();
    }

    private sealed class Almacen : IAlmacenWhatsApp
    {
        public Dictionary<string, string> Ficheros { get; } = [];
        public int Escrituras { get; private set; }
        public Task<IReadOnlyList<string>> ListarAsync(string bucket, string prefijo, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(Ficheros.Keys.Where(k => k.StartsWith(prefijo, StringComparison.Ordinal)).ToList());
        public Task<string> LeerAsync(string bucket, string clave, CancellationToken ct = default) => Task.FromResult(Ficheros[clave]);
        public Task<byte[]> DescargarAsync(string bucket, string clave, CancellationToken ct = default) => Task.FromResult(System.Text.Encoding.UTF8.GetBytes(Ficheros[clave]));
        public Task BorrarAsync(string bucket, IReadOnlyList<string> claves, CancellationToken ct = default)
        {
            foreach (var k in claves) Ficheros.Remove(k);
            return Task.CompletedTask;
        }
        public Task GuardarAsync(string bucket, string clave, string contenido, CancellationToken ct = default)
        {
            Escrituras++;
            Ficheros[clave] = contenido;
            return Task.CompletedTask;
        }
    }

    private const string PlantillaCerradura = """
        {"name":"aviso_cerradura","language":"es","status":"APPROVED","category":"UTILITY","id":"402","components":[
          {"type":"BODY","text":"Hola, {{1}}. Aviso de la cerradura de {{2}}: {{3}}. Revísala cuando puedas."}]}
        """;

    private const string PlantillaAviso = """
        {"name":"aviso_llegada","language":"es","status":"APPROVED","category":"UTILITY","id":"401","components":[
          {"type":"BODY","text":"Hola, {{1}}. {{2}} acaba de entrar por primera vez en {{3}} a las {{4}}. Reserva {{5}}, del {{6}} al {{7}}."}]}
        """;

    private async Task<(Datos.Persistencia.IBaseDatos Bd, ServicioWhatsApp Servicio, Almacen Almacen, int Marta, int Activo, int Origen)> PrepararAsync(bool aprobada = true)
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, Sociedad, "Sociedad sintética");
        var marta = await DatosSinteticos.TerceroPersonaAsync(bd, "Marta", "Operadora");
        var otro = await DatosSinteticos.TerceroPersonaAsync(bd, "Pedro", "Sinaviso");
        var tipo = Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT MIN(IdTipoActivo) FROM TiposActivo")));
        var (activo, origen) = await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO ConexionesWhatsApp (IdSociedad, Activa, IdNumeroTelefono, IdCuentaWhatsApp, TokenProtegido, RegionAws, BucketAws) VALUES (?, ?, ?, ?, ?, ?, ?)",
                Sociedad, true, "1000001", "2000002", SecretoProtegido.Proteger("EAAprueba"), "eu-west-1", Bucket);
            await RepositorioWhatsApp.GuardarPlantillasAsync(s, Sociedad,
                PlantillaWhatsApp.DeRespuesta($"{{\"data\":[{(aprobada ? PlantillaAviso : PlantillaAviso.Replace("APPROVED", "PENDING"))},{PlantillaCerradura}]}}"), Hoy);
            foreach (var (id, whatsApp) in new[] { (marta, true), (otro, true) })
                await s.EjecutarAsync("INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos, WhatsApp) VALUES (?, 'TELEFONO', 'Móvil', ?, True, False, False, ?)",
                    id, id == marta ? "630 000 001" : "630 000 002", whatsApp);
            await s.EjecutarAsync("INSERT INTO NukiTercerosWhatsApp (IdSociedad, IdTercero, Funcion, Activo) VALUES (?, ?, 'AVISO_LLEGADA', True)", Sociedad, marta);
            await s.EjecutarAsync("INSERT INTO NukiTercerosWhatsApp (IdSociedad, IdTercero, Funcion, Activo) VALUES (?, ?, 'AVISO_LLEGADA', False)", Sociedad, otro);
            await s.EjecutarAsync("INSERT INTO NukiTercerosWhatsApp (IdSociedad, IdTercero, Funcion, Activo) VALUES (?, ?, 'AVISO_CERRADURA', True)", Sociedad, otro);
            await s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, EsDirecta, Activo) VALUES (?, 'AIRBNB', 'Airbnb', False, True)", Sociedad);
            var o = Convert.ToInt32(await s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta"));
            await s.EjecutarAsync(
                "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, DeterioroAcumulado, " +
                "ValorContable, EstadoCalculo, IdCentroCoste, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                Sociedad, tipo, "PISO1", "Piso sintético", new DateTime(2026, 1, 1), (byte)1, true, 0m, 0m, 0m, 0m, (byte)0, null, false, 0);
            var a = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO CerradurasNuki (IdSociedad, IdSmartlock, NombreNuki, IdActivo, Teclado, FechaLectura) VALUES (?, '111', 'Piso uno', ?, True, ?)", Sociedad, a, Hoy);
            return (a, o);
        });
        var almacen = new Almacen();
        var meta = new MetaFalsa((_, _) => (HttpStatusCode.OK, "{}"));
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)),
            _ => Task.FromResult<CredencialesAwsWhatsApp?>(new CredencialesAwsWhatsApp("eu-west-1", "clave-de-prueba", "secreto-de-prueba")), (_, _) => almacen, () => Hoy);
        return (bd, servicio, almacen, marta, activo, origen);
    }

    private static async Task<int> VentaAsync(Datos.Persistencia.IBaseDatos bd, int origen, int? activo, DateTime entrada, int noches, string? idNuki, bool anulada = false)
    {
        await bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, IdActivo, FechaReferencia, FechaFin, Cantidad, Importe, Anulada, FacturadaFuera, Fuente, Referencia, " +
            "Titular, FechaAlta, Version, CodigoAcceso, IdAutorizacionNuki) VALUES (?, ?, ?, ?, ?, ?, 600, ?, False, 'AVAIBOOK', ?, 'Eda Muñoz', ?, 0, '345678', ?)",
            Sociedad, origen, activo, entrada, entrada.AddDays(noches), noches, anulada, $"HM{entrada:MMdd}", new DateTime(2026, 12, 1), idNuki));
        return Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdVentaPorFacturar) FROM VentasPorFacturar")));
    }

    private static JsonElement Publicado(Almacen almacen) => JsonDocument.Parse(almacen.Ficheros[LlegadasWhatsApp.ClaveReservas]).RootElement;

    [Fact]
    public async Task Publica_las_reservas_con_codigo_a_quien_avisar_y_la_plantilla()
    {
        var (bd, servicio, almacen, marta, activo, origen) = await PrepararAsync();
        var hoy = await VentaAsync(bd, origen, activo, new DateTime(2026, 12, 28), 4, "aut-hoy");
        var pronto = await VentaAsync(bd, origen, activo, new DateTime(2027, 1, 8), 2, "aut-pronto");
        await VentaAsync(bd, origen, activo, new DateTime(2027, 2, 1), 2, "aut-lejos");           // entra dentro de más de 14 días
        await VentaAsync(bd, origen, activo, new DateTime(2026, 12, 20), 3, "aut-pasada");        // ya ha salido
        await VentaAsync(bd, origen, activo, new DateTime(2026, 12, 28), 2, "?");                 // el código aún no tiene id en Nuki
        await VentaAsync(bd, origen, activo, new DateTime(2026, 12, 28), 2, "aut-anulada", anulada: true);
        await VentaAsync(bd, origen, null, new DateTime(2026, 12, 28), 2, "aut-sin-piso");        // sin piso no hay cerradura

        var r = await servicio.RecogerAsync(Sociedad);
        Assert.True(r.EsCorrecto, r.EsCorrecto ? "" : r.Errores[0].Mensaje);

        var p = Publicado(almacen);
        Assert.Equal("1000001", p.GetProperty("idNumero").GetString());
        Assert.Equal(("aviso_llegada", "es"), (p.GetProperty("plantilla").GetProperty("nombre").GetString(), p.GetProperty("plantilla").GetProperty("idioma").GetString()));
        var d = Assert.Single(p.GetProperty("destinatarios").EnumerateArray());
        Assert.Equal((marta, "Marta", "34630000001"), (d.GetProperty("idTercero").GetInt32(), d.GetProperty("nombre").GetString(), d.GetProperty("movil").GetString()));
        var reservas = p.GetProperty("reservas").EnumerateArray().ToList();
        Assert.Equal([hoy, pronto], reservas.Select(x => x.GetProperty("id").GetInt32()));
        var primera = reservas[0];
        Assert.Equal(("Eda Muñoz", "Piso sintético", "HM1228 (Airbnb)", "28/12/2026", "01/01/2027", "111", "aut-hoy"),
            (primera.GetProperty("huesped").GetString(), primera.GetProperty("piso").GetString(), primera.GetProperty("referencia").GetString(),
             primera.GetProperty("entrada").GetString(), primera.GetProperty("salida").GetString(), primera.GetProperty("cerradura").GetString(),
             primera.GetProperty("autorizacion").GetString()));
        // La estancia en UTC: del principio del día de entrada al final del de salida, en hora de Madrid (invierno, +1).
        Assert.Equal(("2026-12-27T23:00:00.000Z", "2027-01-01T22:59:59.999Z"), (primera.GetProperty("desdeUtc").GetString(), primera.GetProperty("hastaUtc").GetString()));

        // Avisos de cerradura: la cerradura con el nombre del piso, a quien tiene AVISO_CERRADURA y la plantilla aprobada.
        Assert.Equal(("111", "Piso sintético"), (p.GetProperty("cerraduras")[0].GetProperty("id").GetString(), p.GetProperty("cerraduras")[0].GetProperty("nombre").GetString()));
        Assert.Equal("Pedro", Assert.Single(p.GetProperty("destinatariosCerradura").EnumerateArray()).GetProperty("nombre").GetString());
        Assert.Equal("aviso_cerradura", Assert.Single(p.GetProperty("plantillasCerradura").EnumerateArray()).GetProperty("nombre").GetString());

        // Sin cambios no se vuelve a escribir.
        var escrituras = almacen.Escrituras;
        await servicio.RecogerAsync(Sociedad);
        Assert.Equal(escrituras, almacen.Escrituras);
    }

    [Fact]
    public async Task Sin_plantilla_aprobada_se_publica_sin_plantilla_y_el_intermediario_no_avisa()
    {
        var (bd, servicio, almacen, _, activo, origen) = await PrepararAsync(aprobada: false);
        await VentaAsync(bd, origen, activo, new DateTime(2026, 12, 28), 4, "aut-hoy");
        Assert.True((await servicio.RecogerAsync(Sociedad)).EsCorrecto);
        Assert.Equal(JsonValueKind.Null, Publicado(almacen).GetProperty("plantilla").ValueKind);
    }

    [Fact]
    public async Task Recoge_el_aviso_enviado_lo_apunta_y_la_reserva_deja_de_vigilarse()
    {
        var (bd, servicio, almacen, marta, activo, origen) = await PrepararAsync();
        var id = await VentaAsync(bd, origen, activo, new DateTime(2026, 12, 28), 4, "aut-hoy");
        almacen.Ficheros[$"llegadas/avisos/{id}-34630000001.json"] = $$"""
            {"reserva":{{id}},"movil":"34630000001","idTercero":{{marta}},"nombre":"Marta","plantilla":"aviso_llegada","idioma":"es",
             "parametros":["Marta","Eda Muñoz","Piso sintético","15:05","HM1228 (Airbnb)","28/12/2026","01/01/2027"],"wamid":"wamid.LLEGADA","error":null,
             "fecha":"2026-12-28T14:06:10.123456+00:00","llegadaUtc":"2026-12-28T14:05:00.000Z","hora":"15:05"}
            """;
        almacen.Ficheros["llegadas/avisos/99999-34630000001.json"] = """{"reserva":99999,"movil":"34630000001","parametros":[],"wamid":"wamid.OTRA","fecha":"2026-12-28T14:06:10Z"}""";

        var r = await servicio.RecogerAsync(Sociedad);
        Assert.True(r.EsCorrecto, r.EsCorrecto ? "" : r.Errores[0].Mensaje);
        Assert.Equal(1, r.Valor.AvisosLlegada);

        var m = Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, marta));
        Assert.Equal(("wamid.LLEGADA", EstadoMensajeWhatsApp.Enviado, "aviso_llegada", LlegadasWhatsApp.TipoOrigen, id),
            (m.IdMeta, m.Estado, m.Plantilla, m.TipoOrigen, m.IdOrigen));
        Assert.Equal("Hola, Marta. Eda Muñoz acaba de entrar por primera vez en Piso sintético a las 15:05. Reserva HM1228 (Airbnb), del 28/12/2026 al 01/01/2027.", m.Texto);
        Assert.Equal(new DateTime(2026, 12, 28, 15, 6, 10), m.Fecha.AddTicks(-(m.Fecha.Ticks % TimeSpan.TicksPerSecond)));
        var (aviso, hora) = await bd.EjecutarAsync(async s => await s.ConsultarPrimeroAsync("SELECT AvisoLlegada, HoraLlegada FROM VentasPorFacturar WHERE IdVentaPorFacturar = ?",
            f => (f.FechaNula("AvisoLlegada"), f.Texto("HoraLlegada")), id));
        Assert.NotNull(aviso);
        Assert.Equal("15:05", hora);
        // El suyo se borra del bucket; el de otra BD se deja.
        Assert.DoesNotContain($"llegadas/avisos/{id}-34630000001.json", almacen.Ficheros.Keys);
        Assert.Contains("llegadas/avisos/99999-34630000001.json", almacen.Ficheros.Keys);
        // Ya avisada, la reserva sale de la lista.
        Assert.Empty(Publicado(almacen).GetProperty("reservas").EnumerateArray());

        // Si el intermediario lo vuelve a dejar (por ejemplo, otra copia lo había leído antes), no se repite el mensaje.
        almacen.Ficheros[$"llegadas/avisos/{id}-34630000001.json"] = $$"""{"reserva":{{id}},"movil":"34630000001","parametros":[],"wamid":"wamid.LLEGADA","fecha":"2026-12-28T14:06:10Z"}""";
        await servicio.RecogerAsync(Sociedad);
        Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, marta));
    }

    [Fact]
    public async Task Un_aviso_fallido_queda_en_el_historial_como_fallido_con_el_motivo()
    {
        var (bd, servicio, almacen, marta, activo, origen) = await PrepararAsync();
        var id = await VentaAsync(bd, origen, activo, new DateTime(2026, 12, 28), 4, "aut-hoy");
        almacen.Ficheros[$"llegadas/avisos/{id}-34630000001.json"] = $$"""
            {"reserva":{{id}},"movil":"34630000001","idTercero":{{marta}},"plantilla":"aviso_llegada","idioma":"es","parametros":["Marta","Eda","Piso","15:05","HM","28/12/2026","01/01/2027"],
             "wamid":null,"error":"Template name does not exist (HTTP 400)","fecha":"2026-12-28T14:06:10Z","llegadaUtc":"2026-12-28T14:05:00.000Z","hora":"15:05"}
            """;
        Assert.True((await servicio.RecogerAsync(Sociedad)).EsCorrecto);
        var m = Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, marta));
        Assert.Equal((EstadoMensajeWhatsApp.Fallido, "Template name does not exist (HTTP 400)"), (m.Estado, m.Error));
    }

    [Fact]
    public async Task Recoge_el_aviso_de_cerradura_al_historial_de_quien_lo_recibe()
    {
        var (bd, servicio, almacen, _, _, _) = await PrepararAsync();
        var pedro = Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT IdTercero FROM NukiTercerosWhatsApp WHERE Funcion = 'AVISO_CERRADURA'")));
        almacen.Ficheros["llegadas/avisos-cerradura/111-bateria-20261228150000-34630000002.json"] = $$"""
            {"cerradura":"111","nombreCerradura":"Piso sintético","incidencia":"bateria","movil":"34630000002","idTercero":{{pedro}},"nombre":"Pedro",
             "plantilla":"aviso_cerradura","idioma":"es","parametros":["Pedro","Piso sintético","batería baja de la cerradura (18 %)"],"wamid":"wamid.CERR",
             "error":null,"fecha":"2026-12-28T15:00:05+00:00","desdeUtc":"2026-12-28T15:00:00.000Z"}
            """;
        Assert.True((await servicio.RecogerAsync(Sociedad)).EsCorrecto);
        var m = Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, pedro));
        Assert.Equal(("wamid.CERR", LlegadasWhatsApp.TipoOrigenCerradura), (m.IdMeta, m.TipoOrigen));
        Assert.NotNull(m.IdOrigen);
        Assert.Equal("Hola, Pedro. Aviso de la cerradura de Piso sintético: batería baja de la cerradura (18 %). Revísala cuando puedas.", m.Texto);
        Assert.DoesNotContain(almacen.Ficheros.Keys, k => k.StartsWith(LlegadasWhatsApp.PrefijoAvisosCerradura, StringComparison.Ordinal));
    }
}
