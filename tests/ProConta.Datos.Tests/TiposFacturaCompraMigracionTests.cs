using ProConta.Datos.Esquema.Migraciones;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

/// <summary>
/// Migración 113 (compras/factura-compra/tipo-de-operacion y activos/alta-desde-compra 2026-12-09): rellena el tipo de factura de las compras
/// existentes con la tabla inversa sin tocar nada más, y da de alta los tipos de activo Mobiliario y Equipos para procesos de información.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class TiposFacturaCompraMigracionAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    [Fact]
    public async Task RellenaElTipoDeLasFacturasExistentesPorOperacionProductoEIspSinTocarLoDemas()
    {
        var bd = _copia.Bd();
        var ids = await bd.EjecutarAsync(async s =>
        {
            async Task<int> Factura(string numero, byte operacion, byte? producto, bool isp, bool exportada)
            {
                await s.EjecutarAsync(
                    "INSERT INTO FacturasCompra (Sociedad, Ejercicio, CuentaContableProveedor, NumeroFactura, Fecha, ImporteTotal, Carpeta, NIF, MD5, Pagada, Exportada, Duplicada, " +
                    "InversionSujetoPasivo, TipoOperacion, TipoProducto) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    "T01", "2026", "4000001", numero, new DateTime(2026, 3, 1), 121m, "Ficticio", "B12345674", numero.PadRight(32, '0'), false, exportada, false, isp, operacion, producto);
                var id = await s.UltimoIdAsync();
                // Como antes de la migración: sin tipo.
                await s.EjecutarAsync("UPDATE FacturasCompra SET TipoFactura = NULL WHERE IdRegistro = ?", id);
                return id;
            }
            return new Dictionary<string, int>
            {
                ["nacional"] = await Factura("N1", 0, 2, false, true),
                ["isp"] = await Factura("N2", 0, 2, true, false),
                ["intraServicios"] = await Factura("I1", 1, 1, false, true),
                ["intraBienes"] = await Factura("I2", 1, 2, true, false),
                ["fueraServicios"] = await Factura("F1", 2, 1, true, false),
                ["importacion"] = await Factura("F2", 2, 2, false, true),
            };
        });

        var paso = MigracionesCompras.TiposFacturaCompra.Pasos[1];
        Assert.False(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        await bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ContextoMigracion.Vacio); return true; });

        var filas = (await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdRegistro, TipoFactura, Exportada, ImporteTotal, InversionSujetoPasivo FROM FacturasCompra",
                f => (Id: f.Entero("IdRegistro"), Tipo: f.EnteroNulo("TipoFactura"), Exportada: f.Logico("Exportada"), Total: f.Decimal("ImporteTotal"), Isp: f.Logico("InversionSujetoPasivo")))))
            .ToDictionary(x => x.Id);
        Assert.Equal(1, filas[ids["nacional"]].Tipo);
        Assert.Equal(3, filas[ids["isp"]].Tipo);
        Assert.Equal(5, filas[ids["intraServicios"]].Tipo);
        Assert.Equal(4, filas[ids["intraBienes"]].Tipo);
        Assert.Equal(7, filas[ids["fueraServicios"]].Tipo);
        Assert.Equal(8, filas[ids["importacion"]].Tipo);
        // Lo contabilizado no cambia: solo se rellena el tipo.
        Assert.All(ids.Values, id => Assert.Equal(121m, filas[id].Total));
        Assert.True(filas[ids["intraBienes"]].Isp);
        Assert.True(filas[ids["nacional"]].Exportada);
        Assert.True(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
    }

    [Fact]
    public async Task LosTiposDeActivoMobiliarioEInformaticaQuedanConSuPlantillaYNoSeDuplican()
    {
        var bd = _copia.Bd();
        var paso = MigracionesCompras.TiposFacturaCompra.Pasos[^1];
        // La base de pruebas ya tiene el esquema actual: el paso está hecho y repetirlo no añade nada.
        Assert.True(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        await bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ContextoMigracion.Vacio); return true; });
        var plantilla = await bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT t.Codigo, p.Prefijo FROM PlantillasSubcuentasActivo AS p INNER JOIN TiposActivo AS t ON p.IdTipoActivo = t.IdTipoActivo " +
            "WHERE t.Codigo IN ('MOBILIARIO', 'INFORMATICA') ORDER BY t.Codigo, p.Prefijo", f => ((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Prefijo") ?? "").Trim())));
        Assert.Equal([("INFORMATICA", "2170"), ("INFORMATICA", "2817"), ("INFORMATICA", "6817"), ("MOBILIARIO", "2160"), ("MOBILIARIO", "2816"), ("MOBILIARIO", "6816")], plantilla);
    }
}
