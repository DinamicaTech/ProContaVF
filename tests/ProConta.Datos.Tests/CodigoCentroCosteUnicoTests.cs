using ProConta.Datos.Esquema.Migraciones;
using ProConta.Datos.Persistencia;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

/// <summary>Código de centro de coste único en la sociedad (contabilidad/centros-coste/mantenimiento 2026-11-30, propietario 10:22).</summary>
[Trait("Area", "Datos")]
[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class CodigoCentroCosteUnicoAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    [Fact]
    public async Task LaPlantillaTieneElIndiceUnico()
    {
        var esquema = await _copia.Bd().EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        Assert.True(esquema.ExisteIndice("CentrosCoste", "UX_CentrosCoste_Codigo"));
    }

    [Fact]
    public async Task LosHijosRepetidosDelErpSeRecodificanConElPrefijoDelPadreYDespuesSeCreaElIndice()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        await DatosSinteticos.SociedadAsync(bd, "T02", "Otra sociedad sintética", "Q1234567D");
        var ids = await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("DROP INDEX UX_CentrosCoste_Codigo ON CentrosCoste");
            async Task<int> Centro(string sociedad, string codigo, string nombre, int? padre, string ruta, int nivel)
            {
                await s.EjecutarAsync("INSERT INTO CentrosCoste (IdSociedad, IdCentroCostePadre, Codigo, Nombre, EsImputable, EstaActivo, Orden, Nivel, RutaJerarquica, RutaOrden) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    sociedad, padre, codigo, nombre, true, true, (short)1, (byte)nivel, ruta, ruta);
                return await s.UltimoIdAsync();
            }
            // Como en la BD del ERP: «1 EMPRESA» raíz con un hijo «1 EMPRESA» (1/1) y otro 11 ya ocupado; el hijo repetido tiene un nieto.
            var empresa = await Centro("T01", "1", "EMPRESA", null, "1", 1);
            var repetido = await Centro("T01", "1", "EMPRESA", empresa, "1/1", 2);
            await Centro("T01", "11", "Ocupado", empresa, "1/11", 2);
            var nieto = await Centro("T01", "X", "Nieto", repetido, "1/1/X", 3);
            var tienda = await Centro("T01", "2", "TIENDA", null, "2", 1);
            var repetidoTienda = await Centro("T01", "2", "TIENDA", tienda, "2/2", 2);
            // En otra sociedad el mismo código no es repetido.
            await Centro("T02", "1", "EMPRESA", null, "1", 1);
            return (repetido, nieto, repetidoTienda);
        });

        var cambios = await bd.EnTransaccionAsync(MigracionesCentrosCoste.RecodificarRepetidosAsync);
        Assert.Equal(["1/1 → 12", "2/2 → 21"], cambios);
        var filas = await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdCentroCoste, Codigo, RutaJerarquica FROM CentrosCoste WHERE IdSociedad = 'T01'",
            f => (Id: f.Entero("IdCentroCoste"), Codigo: f.Texto("Codigo"), Ruta: f.Texto("RutaJerarquica"))));
        Assert.Contains((ids.repetido, "12", "1/12"), filas);
        Assert.Contains((ids.nieto, "X", "1/12/X"), filas);
        Assert.Contains((ids.repetidoTienda, "21", "2/21"), filas);

        // Ya no hay repetidos: el paso queda hecho y el índice se puede crear.
        var paso = MigracionesCentrosCoste.CodigoUnico.Pasos[0];
        Assert.True(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        await bd.EjecutarAsync(async s => { await MigracionesCentrosCoste.CodigoUnico.Pasos[1].AplicarAsync(s, ContextoMigracion.Vacio); return true; });
        await Assert.ThrowsAnyAsync<Exception>(() => bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO CentrosCoste (IdSociedad, Codigo, Nombre, EsImputable, EstaActivo, Orden, Nivel, RutaJerarquica, RutaOrden) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", "12", "Otro doce", true, true, (short)1, (byte)1, "OTRA", "OTRA")));
    }
}
