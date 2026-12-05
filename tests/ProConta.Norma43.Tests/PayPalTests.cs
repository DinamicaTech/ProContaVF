using System.Net;
using System.Net.Http;
using System.Text;
using ProConta.Mantenimiento;
using ProConta.Norma43.PayPal;
using ProConta.Norma43.UI.VistaModelos;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Integración con PayPal, entrega 1 (norma43/integracion-con-paypal): troceo de fechas, lectura del JSON del API (inventado, sin datos
/// reales), descarga por tramos y páginas, errores del cliente HTTP, la ficha de la conexión y la vista previa.
/// </summary>
[Trait("Area", "Norma43")]
public sealed class PayPalTests
{
    /// <summary>JSON con la forma del API de transacciones, con datos inventados.</summary>
    internal static string Transaccion(string id, string fecha, string evento, string importe, string moneda = "EUR", string? referencia = null,
        string? banco = null, string? nombre = "Comercio Ficticio SL", string estado = "S", string? fee = null, string? articulo = "Suscripción mensual")
    {
        var pagador = nombre is null ? "{}" : "{\"alternate_full_name\":\"" + nombre + "\"}";
        var refe = referencia is null ? "" : "\"paypal_reference_id\":\"" + referencia + "\",\"paypal_reference_id_type\":\"TXN\",";
        var comision = fee is null ? "" : "\"fee_amount\":{\"currency_code\":\"" + moneda + "\",\"value\":\"" + fee + "\"},";
        var bancoJson = banco is null ? "" : "\"bank_reference_id\":\"" + banco + "\",";
        var item = articulo is null ? "" : "{\"item_name\":\"" + articulo + "\"}";
        return "{\"transaction_info\":{\"paypal_account_id\":\"CUENTAFICTICIA\",\"transaction_id\":\"" + id + "\"," + refe +
            "\"transaction_event_code\":\"" + evento + "\",\"transaction_initiation_date\":\"" + fecha + "\",\"transaction_updated_date\":\"" + fecha + "\"," +
            "\"transaction_amount\":{\"currency_code\":\"" + moneda + "\",\"value\":\"" + importe + "\"}," + comision + bancoJson +
            "\"transaction_status\":\"" + estado + "\",\"invoice_id\":\"FAC-0001\",\"instrument_type\":\"PayPal\",\"instrument_sub_type\":\"PayPal Wallet\"}," +
            "\"payer_info\":{\"email_address\":\"ventas@comercio-ficticio.example\",\"payer_name\":" + pagador + "}," +
            "\"shipping_info\":{},\"cart_info\":{\"item_details\":[" + item + "]},\"store_info\":{},\"auction_info\":{},\"incentive_info\":{}}";
    }

    internal static string Pagina(int totalPaginas, params string[] transacciones) =>
        "{\"transaction_details\":[" + string.Join(",", transacciones) + "],\"account_number\":\"X\",\"page\":1,\"total_items\":" + transacciones.Length +
        ",\"total_pages\":" + totalPaginas + "}";

    [Fact]
    public void El_periodo_se_trocea_en_tramos_de_31_dias_como_mucho_sin_huecos()
    {
        var desde = new DateTime(2026, 1, 1);
        var hasta = new DateTime(2026, 12, 5, 10, 0, 0);
        var tramos = TramosPayPal.Trocear(desde, hasta);
        Assert.Equal(desde, tramos[0].Desde);
        Assert.Equal(hasta, tramos[^1].Hasta);
        Assert.All(tramos, t => Assert.True(t.Hasta - t.Desde <= TimeSpan.FromDays(31) && t.Hasta > t.Desde));
        for (var i = 1; i < tramos.Count; i++) Assert.Equal(tramos[i - 1].Hasta, tramos[i].Desde);
        Assert.Equal(11, tramos.Count);
        Assert.Empty(TramosPayPal.Trocear(hasta, hasta));
        Assert.Single(TramosPayPal.Trocear(desde, desde.AddDays(31)));
    }

    [Fact]
    public void El_JSON_del_API_se_lee_con_la_fecha_en_hora_de_Madrid_y_el_importe_en_euros()
    {
        var (movimientos, total) = LectorTransaccionesPayPal.LeerPagina(Pagina(3,
            Transaccion("1AA00000000000001", "2026-07-15T22:30:00+0000", "T0003", "-24.19", fee: "-0.50"),
            Transaccion("1AA00000000000002", "2026-01-02T10:00:00+0000", "T0300", "24.19", referencia: "1AA00000000000001", banco: "1000000000001", nombre: null, articulo: null),
            Transaccion("1AA00000000000003", "2026-03-11T09:00:00+0000", "T1000", "-42.50", "AUD"),
            """{"transaction_info":{"transaction_id":"SINFECHA"}}"""));
        Assert.Equal(3, total);
        Assert.Equal(3, movimientos.Count);
        var pago = movimientos[0];
        // 22:30 UTC de julio son las 00:30 del día siguiente en Madrid (verano, +2).
        Assert.Equal(new DateTime(2026, 7, 16, 0, 30, 0), pago.Fecha);
        Assert.Equal((-24.19m, "EUR", -0.50m, -24.19m), (pago.Importe, pago.Moneda, pago.Comision, pago.ImporteEur));
        Assert.Equal(("Comercio Ficticio SL", "ventas@comercio-ficticio.example", "Suscripción mensual", "FAC-0001"), (pago.NombreContraparte, pago.CorreoContraparte, pago.Articulo, pago.NumeroFactura));
        Assert.Equal(("PayPal", "PayPal Wallet", "S", "T0003"), (pago.TipoInstrumento, pago.SubtipoInstrumento, pago.Estado, pago.Evento));
        Assert.Contains("\"1AA00000000000001\"", pago.JsonBruto);
        var recarga = movimientos[1];
        Assert.Equal(new DateTime(2026, 1, 2, 11, 0, 0), recarga.Fecha); // invierno, +1
        Assert.Equal(("1AA00000000000001", "TXN", "1000000000001"), (recarga.IdReferencia, recarga.TipoReferencia, recarga.ReferenciaBanco));
        Assert.Null(recarga.NombreContraparte);
        Assert.Null(movimientos[2].ImporteEur); // en AUD: el importe en euros sale de la conversión, al guardar
    }

    [Theory]
    [InlineData("2026-12-01T08:00:00+0000", 2026, 12, 1, 9, 0)]
    [InlineData("2026-12-01T08:00:00Z", 2026, 12, 1, 9, 0)]
    [InlineData("2026-12-01T08:00:00+01:00", 2026, 12, 1, 8, 0)]
    public void Las_fechas_del_API_se_pasan_a_hora_de_Madrid(string texto, int a, int m, int d, int h, int min) =>
        Assert.Equal(new DateTime(a, m, d, h, min, 0), LectorTransaccionesPayPal.Fecha(texto));

    [Fact]
    public void Los_eventos_tienen_nombre_legible_y_grupo()
    {
        Assert.Equal("Recarga desde la cuenta bancaria (T0300)", EventosPayPal.Nombre("T0300"));
        Assert.Equal("Comisión (T0199)", EventosPayPal.Nombre("T0199"));
        Assert.Equal("X1", EventosPayPal.Nombre("X1"));
        Assert.Equal(GrupoEventoPayPal.PagosYCobros, EventosPayPal.Grupo("T0006"));
        Assert.Equal(GrupoEventoPayPal.BancoYTarjetas, EventosPayPal.Grupo("T0700"));
        Assert.Equal(GrupoEventoPayPal.Conversiones, EventosPayPal.Grupo("T0200"));
        Assert.True(EventosPayPal.EsRecarga("T0300") && EventosPayPal.EsRecarga("T0700") && !EventosPayPal.EsRecarga("T0003"));
    }

    /// <summary>Cliente de PayPal falso: devuelve páginas por tramo y apunta lo que se pide.</summary>
    internal sealed class ClienteFalso : IClientePayPal
    {
        public List<(DateTime Desde, DateTime Hasta, int Pagina)> Peticiones { get; } = [];
        public Func<DateTime, int, PaginaPayPal> Responder { get; set; } = (_, _) => new([], 1);
        public Error? ErrorToken { get; set; }
        public Error? ErrorBusqueda { get; set; }
        public (string Cliente, string Secreto)? Credenciales { get; private set; }

        public Task<Resultado<string>> TokenAsync(string clienteId, string secreto, CancellationToken cancelacion = default)
        {
            Credenciales = (clienteId, secreto);
            return Task.FromResult(ErrorToken is { } e ? Resultado<string>.Fallo(e) : Resultado<string>.Correcto("token-falso"));
        }

        public Task<Resultado<PaginaPayPal>> PaginaAsync(string token, DateTime desdeUtc, DateTime hastaUtc, int pagina, CancellationToken cancelacion = default)
        {
            Peticiones.Add((desdeUtc, hastaUtc, pagina));
            return Task.FromResult(ErrorBusqueda is { } e ? Resultado<PaginaPayPal>.Fallo(e) : Resultado<PaginaPayPal>.Correcto(Responder(desdeUtc, pagina)));
        }
    }

    private static MovimientoPayPal Mov(string id, string fecha = "2026-02-01T10:00:00+0000", string importe = "-10.00", string estado = "S") =>
        LectorTransaccionesPayPal.LeerPagina(Pagina(1, Transaccion(id, fecha, "T0003", importe, estado: estado))).Movimientos[0];

    [Fact]
    public async Task La_descarga_recorre_todos_los_tramos_y_paginas_y_no_repite_transacciones()
    {
        var cliente = new ClienteFalso
        {
            // El primer tramo tiene dos páginas; la misma transacción vuelve en el segundo tramo (cambió de estado): vale la última.
            Responder = (desde, pagina) => desde.Month == 1
                ? pagina == 1 ? new([Mov("A1"), Mov("A2", estado: "P")], 2) : new([Mov("A3")], 2)
                : new([Mov("A2", estado: "S"), Mov("B1")], 1),
        };
        var r = await DescargadorPayPal.DescargarAsync(cliente, "t", new DateTime(2026, 1, 1), new DateTime(2026, 2, 15));
        Assert.True(r.EsCorrecto);
        Assert.Equal([(new DateTime(2026, 1, 1), 1), (new DateTime(2026, 1, 1), 2), (new DateTime(2026, 2, 1), 1)], cliente.Peticiones.Select(p => (p.Desde, p.Pagina)));
        Assert.Equal(["A1", "A2", "A3", "B1"], r.Valor.Select(m => m.IdTransaccion).OrderBy(x => x));
        Assert.Equal("S", r.Valor.Single(m => m.IdTransaccion == "A2").Estado);

        cliente.ErrorBusqueda = new Error("PayPal.SinPermisoBusqueda", "sin permiso");
        Assert.Equal("PayPal.SinPermisoBusqueda", (await DescargadorPayPal.DescargarAsync(cliente, "t", new DateTime(2026, 1, 1), new DateTime(2026, 2, 15))).Error!.Codigo);
    }

    /// <summary>Respuestas HTTP fijas, en orden.</summary>
    private sealed class ManejadorFalso(params (HttpStatusCode Estado, string Cuerpo)[] respuestas) : HttpMessageHandler
    {
        private int _i;
        public List<HttpRequestMessage> Peticiones { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Peticiones.Add(request);
            var (estado, cuerpo) = respuestas[Math.Min(_i++, respuestas.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(estado) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task El_cliente_HTTP_reintenta_ante_429_y_explica_las_claves_y_el_permiso_que_faltan()
    {
        var esperas = new List<TimeSpan>();
        Task Esperar(TimeSpan t, CancellationToken _) { esperas.Add(t); return Task.CompletedTask; }

        var manejador = new ManejadorFalso((HttpStatusCode.TooManyRequests, "{}"), (HttpStatusCode.TooManyRequests, "{}"),
            (HttpStatusCode.OK, Pagina(1, Transaccion("Z1", "2026-02-01T10:00:00+0000", "T0006", "-5.00"))));
        var cliente = new ClientePayPalHttp(new HttpClient(manejador), Esperar);
        var r = await cliente.PaginaAsync("tok", new DateTime(2026, 2, 1), new DateTime(2026, 2, 2), 1);
        Assert.True(r.EsCorrecto);
        Assert.Equal("Z1", Assert.Single(r.Valor.Movimientos).IdTransaccion);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], esperas);
        var url = manejador.Peticiones[^1].RequestUri!.ToString();
        Assert.Contains("start_date=2026-02-01T00:00:00-0000", url);
        Assert.Contains("fields=all", url);
        Assert.Equal("Bearer", manejador.Peticiones[^1].Headers.Authorization!.Scheme);

        var siempre429 = new ClientePayPalHttp(new HttpClient(new ManejadorFalso((HttpStatusCode.TooManyRequests, "{}"))), Esperar);
        Assert.Equal("PayPal.DemasiadasPeticiones", (await siempre429.PaginaAsync("tok", new DateTime(2026, 2, 1), new DateTime(2026, 2, 2), 1)).Error!.Codigo);

        var sinPermiso = new ClientePayPalHttp(new HttpClient(new ManejadorFalso((HttpStatusCode.Forbidden, """{"name":"NOT_AUTHORIZED"}"""))), Esperar);
        var e = (await sinPermiso.PaginaAsync("tok", new DateTime(2026, 2, 1), new DateTime(2026, 2, 2), 1)).Error!;
        Assert.Equal("PayPal.SinPermisoBusqueda", e.Codigo);
        Assert.Contains("Transaction search", e.AccionCorrectora);

        var claves = new ManejadorFalso((HttpStatusCode.Unauthorized, """{"error":"invalid_client"}"""));
        var mal = await new ClientePayPalHttp(new HttpClient(claves), Esperar).TokenAsync("ID-FICTICIO", "SECRETO-FICTICIO");
        Assert.Equal("PayPal.ClavesNoValidas", mal.Error!.Codigo);
        Assert.Equal("Basic", claves.Peticiones[0].Headers.Authorization!.Scheme);
        Assert.DoesNotContain("SECRETO-FICTICIO", mal.Error.TextoOperador() + mal.Error.DetalleTecnico);

        var bien = await new ClientePayPalHttp(new HttpClient(new ManejadorFalso((HttpStatusCode.OK, """{"access_token":"abc","token_type":"Bearer"}""")))).TokenAsync("a", "b");
        Assert.Equal("abc", bien.Valor);
        var roto = await new ClientePayPalHttp(new HttpClient(new ManejadorFalso((HttpStatusCode.OK, "<html>")))).PaginaAsync("t", DateTime.Today, DateTime.Today.AddDays(1), 1);
        Assert.Equal("PayPal.RespuestaNoValida", roto.Error!.Codigo);
    }

    private static RegistroMantenimiento Registro(params (string Clave, object? Valor)[] campos) =>
        new(null, campos.ToDictionary(c => c.Clave, c => c.Valor));

    [Fact]
    public void La_conexion_esta_en_Integraciones_dice_su_estado_y_pide_las_dos_claves()
    {
        var p = new ProveedorConexionPayPal(null!, null);
        IConEstadoConexion estado = p;
        Assert.Equal(("Integraciones", "PayPal · Conexión", "probar"), (p.Categoria, p.Titulo, estado.AccionProbar));
        Assert.Equal("Probar la conexión", p.Acciones.Single(a => a.Clave == estado.AccionProbar).Texto);
        Assert.Contains(p.Campos, c => c.Clave == "FormasPagoEmpresa" && c.Pendiente);
        Assert.Equal(NivelConexion.Neutro, estado.EstadoGuardado(Registro(("ClienteId", null), ("EstadoSecreto", "No"), ("UltimaDescarga", "Nunca"))).Nivel);
        var guardadas = estado.EstadoGuardado(Registro(("ClienteId", "AbCdEFGHIJKLMN12wxyz"), ("EstadoSecreto", "Sí"), ("UltimaDescarga", "05/12/2026 09:00 · Pruebas · 3 movimientos")));
        Assert.Equal(NivelConexion.SinProbar, guardadas.Nivel);
        Assert.Contains("AbCd…wxyz", guardadas.Detalle);
        Assert.Contains("Última descarga: 05/12/2026 09:00", guardadas.Detalle);
        Assert.DoesNotContain("EFGHIJ", guardadas.Detalle);
        Assert.Equal(NivelConexion.Fallida, estado.EstadoGuardado(Registro(("ClienteId", "ABC"), ("EstadoSecreto", "No se puede leer: escríbelo de nuevo"))).Nivel);

        var falta = p.Validar(Registro(("ClienteId", "ABC"), ("Secreto", null), ("EstadoSecreto", "No"), ("DescargarDesde", new DateTime(2026, 1, 1)), ("FormasPagoEmpresa", null)));
        Assert.Contains(falta, e => e.Campo == "Secreto");
        Assert.Contains(p.Validar(Registro(("ClienteId", null), ("Secreto", "x"), ("EstadoSecreto", "No"), ("DescargarDesde", new DateTime(2026, 1, 1)))), e => e.Campo == "ClienteId");
        Assert.Contains(p.Validar(Registro(("ClienteId", "A B"), ("Secreto", "x"), ("EstadoSecreto", "No"), ("DescargarDesde", new DateTime(2026, 1, 1)))), e => e.Campo == "ClienteId");
        Assert.Contains(p.Validar(Registro(("ClienteId", null), ("Secreto", null), ("EstadoSecreto", "No"), ("DescargarDesde", DateTime.Today.AddDays(2)))), e => e.Campo == "DescargarDesde");
        Assert.Empty(p.Validar(Registro(("ClienteId", "ABC"), ("Secreto", "x"), ("EstadoSecreto", "No"), ("DescargarDesde", new DateTime(2026, 1, 1)))));
    }

    [Fact]
    public void La_vista_previa_filtra_y_dice_como_se_financio_cada_pago()
    {
        var (movimientos, _) = LectorTransaccionesPayPal.LeerPagina(Pagina(1,
            Transaccion("P1", "2026-02-01T10:00:00+0000", "T0003", "-24.19", nombre: "Hosting Ficticio"),
            Transaccion("R1", "2026-02-01T10:00:00+0000", "T0300", "24.19", referencia: "P1", banco: "1000000000001", nombre: null),
            Transaccion("P2", "2026-02-02T10:00:00+0000", "T0006", "-9.99", nombre: "Tienda Ficticia"),
            Transaccion("R2", "2026-02-02T10:00:00+0000", "T0700", "9.99", referencia: "P2", nombre: null),
            Transaccion("P3", "2026-02-03T10:00:00+0000", "T0003", "-5.00", nombre: "Suscripción Ficticia"),
            Transaccion("C1", "2026-02-04T10:00:00+0000", "T0200", "-3.98", "USD", referencia: "P3", nombre: null)));
        var vm = new MovimientosPayPalVM(movimientos, null);
        Assert.Equal(6, vm.Filas.Count);
        Assert.Equal("Cuenta bancaria · ref. 1000000000001", vm.Todas.Single(f => f.Referencia == "P1").FinanciadoCon);
        Assert.Equal("Tarjeta", vm.Todas.Single(f => f.Referencia == "P2").FinanciadoCon);
        Assert.Equal("Saldo de PayPal", vm.Todas.Single(f => f.Referencia == "P3").FinanciadoCon);
        Assert.Equal("", vm.Todas.Single(f => f.Referencia == "R1").FinanciadoCon);

        vm.TextoFiltro = "ficticia tienda";
        Assert.Equal("P2", Assert.Single(vm.Filas).Referencia);
        vm.TextoFiltro = "1000000000001";
        Assert.Equal(["P1", "R1"], vm.Filas.Select(f => f.Referencia).Order());
        vm.TextoFiltro = "";
        vm.Grupo = vm.Grupos.Single(g => g.Grupo == GrupoEventoPayPal.BancoYTarjetas);
        Assert.Equal(["R1", "R2"], vm.Filas.Select(f => f.Referencia).Order());
        Assert.Equal("2 movimientos de 6", vm.Resumen);
        Assert.True(new MovimientosPayPalVM([], null).SinMovimientos);
    }
}
