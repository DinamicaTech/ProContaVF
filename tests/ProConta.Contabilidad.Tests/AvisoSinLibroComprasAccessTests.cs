using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Modelos;
using ProConta.Contabilidad.Presentacion;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Aviso del 303 «compra con asiento y sin libro de IVA» (compras/factura-compra/tipo-de-operacion 2026-12-09): no salta con las facturas con IVA
/// de otro país (tipo 6) ni con los tickets sin nuestro NIF, que no van al libro; sí con una nacional sin registro.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class AvisoSinLibroComprasAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    [Fact]
    public async Task Excluye_el_tipo_6_y_el_ticket_sin_nuestro_nif()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre, imputable) in new[] { ("629", "Otros servicios", false), ("6290000", "Otros servicios", true), ("410", "Acreedores", false), ("4100001", "Acreedor sintético", true) })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre, EsImputable: imputable))).EsCorrecto);
        async Task FacturaAsync(string numero, byte tipo, bool nif)
        {
            var a = new Asiento(_ctx, new DateTime(2026, 2, 10), "Compra " + numero);
            a.Apuntes.AddRange([Apunte.AlDebe("6290000", 50m), Apunte.AlHaber("4100001", 50m)]);
            var r = await new MotorAsientosAccess(Bd).GuardarManualesAsync([a], new Actor("pruebas"), "Datos sintéticos");
            Assert.True(r.EsCorrecto, r.Error?.ToString());
            await Bd.EjecutarAsync(s => s.EjecutarAsync(
                "INSERT INTO FacturasCompra (Sociedad, Ejercicio, IdSociedadEjercicio, CuentaContableProveedor, NumeroFactura, Fecha, ImporteTotal, Carpeta, NIF, MD5, Pagada, Exportada, Duplicada, " +
                "InversionSujetoPasivo, IdAsientoContable, TipoFactura, LlevaNuestroNif) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", "2026", 9001, "4100001", numero, new DateTime(2026, 2, 10), 50m, "Sintetica", "B12345674", numero.PadRight(32, '0'), false, true, false, false,
                r.Valor[0], tipo, nif));
        }
        await FacturaAsync("OTRO", 6, true);
        await FacturaAsync("TICK", 2, false);
        var servicio = new Servicio303(Bd, new ServicioPresentacionAeat(Bd, new ClienteAeatHttp()));
        Assert.Empty(await servicio.SinRegistroAsync(_ctx, 1));
        await FacturaAsync("NACI", 1, true);
        var aviso = Assert.Single(await servicio.SinRegistroAsync(_ctx, 1));
        Assert.Contains("NACI", aviso);
        Assert.DoesNotContain("TICK", aviso);

        // Una factura de 0 € lleva un asiento de importe cero sin libro (compras/factura-compra/contabilizacion 2026-12-16): no avisa.
        var cero = new Asiento(_ctx, new DateTime(2026, 2, 11), "Compra CERO");
        cero.Apuntes.AddRange([Apunte.AlHaber("4100001", 0m), Apunte.AlDebe("6290000", 0m)]);
        var rc = await new MotorAsientosAccess(Bd).GuardarManualesAsync([cero], new Actor("pruebas"), "Datos sintéticos");
        Assert.True(rc.EsCorrecto, rc.Error?.ToString());
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO FacturasCompra (Sociedad, Ejercicio, IdSociedadEjercicio, CuentaContableProveedor, NumeroFactura, Fecha, ImporteTotal, Carpeta, NIF, MD5, Pagada, Exportada, Duplicada, " +
            "InversionSujetoPasivo, IdAsientoContable, TipoFactura, LlevaNuestroNif) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", "2026", 9001, "4100001", "CERO", new DateTime(2026, 2, 11), 0m, "Sintetica", "B12345674", "CERO".PadRight(32, '0'), false, true, false, false,
            rc.Valor[0], (byte)1, true));
        Assert.DoesNotContain("CERO", Assert.Single(await servicio.SinRegistroAsync(_ctx, 1)));
    }
}
