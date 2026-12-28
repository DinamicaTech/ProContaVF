using ProConta.Nucleo.Resultados;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Ventas;
using ProConta.Pruebas.Access;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Enlace para el huésped contra una copia de pruebas con datos sintéticos (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped, entrega 2):
/// los cobros de la web descargados de PayPal se apuntan en su venta (también facturada), con las personas que declaró el huésped, sin tocar lo
/// apuntado a mano ni la versión de la venta; una segunda recogida no cambia nada.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class WebHuespedesAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private async Task<int> VentaAsync(int idOrigen, string? idAvaibook, int? personas, string? origenPersonas)
    {
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, FechaReferencia, FechaFin, Cantidad, Importe, Anulada, FacturadaFuera, Fuente, IdAvaibook, Personas, OrigenPersonas, FechaAlta, Version) " +
            "VALUES ('T01', ?, ?, ?, 6, 600, False, False, 'AVAIBOOK', ?, ?, ?, ?, 0)",
            idOrigen, new DateTime(2026, 12, 28), new DateTime(2027, 1, 3), idAvaibook, personas, origenPersonas, new DateTime(2026, 12, 1)));
        return Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdVentaPorFacturar) FROM VentasPorFacturar")));
    }

    private Task MovimientoAsync(string id, string estado, decimal importe, string invoice, string? custom) =>
        Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO MovimientosPayPal (IdSociedad, IdTransaccion, Fecha, Evento, Estado, Importe, Moneda, NumeroFactura, JsonBruto, FechaDescarga) VALUES ('T01', ?, ?, 'T0006', ?, ?, 'EUR', ?, ?, ?)",
            id, new DateTime(2026, 12, 23, 12, 0, 0), estado, importe, invoice,
            "{\"transaction_info\":{\"transaction_id\":\"" + id + "\",\"invoice_id\":\"" + invoice + "\"" + (custom is null ? "" : ",\"custom_field\":\"" + custom + "\"") + "}}",
            new DateTime(2026, 12, 23, 15, 0, 0)));

    [Fact]
    public async Task LosCobrosDeLaWebSeApuntanEnSuVentaSinTocarLoApuntadoAMano()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, EsDirecta, Activo) VALUES ('T01', 'AIRBNB', 'Airbnb', False, True)"));
        var origen = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta")));
        var conCodigo = await VentaAsync(origen, "1A2B3C4D5E", 2, OrigenOcupacion.Avaibook);
        var aMano = await VentaAsync(origen, null, 5, OrigenOcupacion.Mano);
        await MovimientoAsync("PP1", "S", 23.10m, "TT-1A2B3C4D5E", "r=1A2B3C4D5E;a=3;m=1");
        await MovimientoAsync("PP2", "S", 15.40m, $"TT-V{aMano}", $"r=V{aMano};a=2;m=0");
        await MovimientoAsync("PP3", "P", 7.70m, "TT-V999999", "r=V999999;a=1;m=0");
        await MovimientoAsync("PP4", "S", 7.70m, "TT-NOEXISTE", "r=NOEXISTE;a=1;m=0");
        await MovimientoAsync("PP5", "S", 50m, "F-2026-1", null);

        var servicio = new ServicioWebHuespedes(Bd);
        var r = await servicio.RecogerCobrosAsync("T01");
        Assert.Equal(2, r.Apuntados);
        Assert.Equal(38.50m, r.Importe);
        Assert.Equal(["TT-NOEXISTE"], r.SinVenta);
        Assert.Single(r.Avisos);
        Assert.Contains("a mano", r.Avisos[0]);

        var v1 = (await Bd.EjecutarAsync(s => RepositorioVentas.CargarAsync(s, conCodigo)))!;
        Assert.Equal(23.10m, v1.TasaCobrada);
        Assert.Equal("PP1", v1.TasaTransaccion);
        Assert.Equal(new DateTime(2026, 12, 23, 12, 0, 0), v1.TasaFechaCobro);
        Assert.Equal(4, v1.Personas);
        Assert.Equal(1, v1.Menores);
        Assert.Equal(OrigenOcupacion.Web, v1.OrigenPersonas);
        Assert.Equal(0, v1.Version);

        var v2 = (await Bd.EjecutarAsync(s => RepositorioVentas.CargarAsync(s, aMano)))!;
        Assert.Equal(15.40m, v2.TasaCobrada);
        Assert.Equal(5, v2.Personas);
        Assert.Equal(OrigenOcupacion.Mano, v2.OrigenPersonas);

        var otra = await servicio.RecogerCobrosAsync("T01");
        Assert.Equal(0, otra.Apuntados);
        Assert.Equal(2, otra.SinCambios);
    }

    [Fact]
    public async Task ElIdDelApiYElEnvioDelEnlaceSeGuardanSinCambiarLaVersion()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, EsDirecta, Activo) VALUES ('T01', 'AIRBNB', 'Airbnb', False, True)"));
        var origen = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta")));
        var id = await VentaAsync(origen, null, 2, OrigenOcupacion.Avaibook);
        var cuando = new DateTime(2026, 12, 23, 13, 5, 0);
        await Bd.EjecutarAsync(async s =>
        {
            await RepositorioVentas.GuardarIdApiAvaibookAsync(s, id, "123456789");
            await RepositorioVentas.GuardarEnvioEnlaceTasaAsync(s, id, cuando);
            return true;
        });
        var v = (await Bd.EjecutarAsync(s => RepositorioVentas.CargarAsync(s, id)))!;
        Assert.Equal("123456789", v.IdApiAvaibook);
        Assert.Equal(cuando, v.EnlaceTasaEnviado);
        Assert.Equal(0, v.Version);
    }

    private sealed class WebFalsa(RespuestaWebHuespedes respuesta) : IConsultaPagosWeb
    {
        public Task<Resultado<RespuestaWebHuespedes>> PagadasAsync(string direccion, string token, CancellationToken cancelacion = default) =>
            Task.FromResult(Resultado<RespuestaWebHuespedes>.Correcto(respuesta));
    }

    private sealed class Reloj(DateTime ahora) : ProConta.Nucleo.Auditoria.IReloj
    {
        public DateTime Ahora => ahora;
    }

    [Fact]
    public async Task LoConfirmadoEnLaWebSeGuardaEnLaReservaSinCambiarLaVersion()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, EsDirecta, Activo) VALUES ('T01', 'AIRBNB', 'Airbnb', False, True)"));
        var origen = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta")));
        var id = await VentaAsync(origen, "1A2B3C4D5E", 2, OrigenOcupacion.Avaibook);
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO ConexionesWebHuespedes (IdSociedad, Activa, Direccion, ClaveProtegida, DiasAntes, TipoIva, Plazas, Cunas, SinMascotas) VALUES ('T01', True, 'https://tasa.example/', ?, 0, 10, 4, 1, False)",
            ProConta.Nucleo.Seguridad.SecretoProtegido.Proteger("clave-de-prueba-123456")));
        var web = new WebFalsa(new RespuestaWebHuespedes([], [new PersonasWeb("1A2B3C4D5E", 2, 1, 1, 1, true, new DateTime(2026, 12, 28, 19, 30, 0, DateTimeKind.Utc))]));
        var servicio = new ServicioWebHuespedes(Bd, reloj: new Reloj(new DateTime(2026, 12, 28, 21, 0, 0)), consulta: web);

        var r = await servicio.ConsultarPagadasAsync("T01");
        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        Assert.Equal(1, r.Valor.Confirmadas);
        var v = (await Bd.EjecutarAsync(s => RepositorioVentas.CargarAsync(s, id)))!;
        Assert.Equal((3, 1, 1, 1, true), (v.Personas, v.Menores, v.Bebes, v.Mascotas, v.Cuna));
        Assert.Equal(new DateTime(2026, 12, 28, 20, 30, 0), v.PersonasConfirmadas);
        Assert.Equal(0, v.Version);
        Assert.Equal(0, (await servicio.ConsultarPagadasAsync("T01")).Valor.Confirmadas);

        var cuando = new DateTime(2026, 12, 28, 21, 5, 0);
        await Bd.EjecutarAsync(async s => { await RepositorioVentas.GuardarEnvioEnlacePersonasAsync(s, id, cuando); return true; });
        Assert.Equal(cuando, (await Bd.EjecutarAsync(s => RepositorioVentas.CargarAsync(s, id)))!.EnlacePersonasEnviado);
    }
}
