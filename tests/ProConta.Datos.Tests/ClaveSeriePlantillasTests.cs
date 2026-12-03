using System.Globalization;
using ProConta.Datos.Esquema.Migraciones;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

/// <summary>Clave de serie de las plantillas de asiento (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44).</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class ClaveSeriePlantillasAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private Task<List<(string? Clave, string Nombre)>> PlantillasAsync() => _copia.Bd().EjecutarAsync(async s =>
        (await s.ConsultarAsync("SELECT ClaveSerie, Nombre FROM PlantillasAsiento ORDER BY Nombre", f => (f.Texto("ClaveSerie"), f.Texto("Nombre") ?? ""))).ToList());

    [Fact]
    public async Task LaMigracionPoneLaClaveALasOchoDeSerieYTieneElIndiceUnico()
    {
        var esquema = await _copia.Bd().EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        Assert.True(esquema.ExisteIndice("PlantillasAsiento", "UX_PlantillasAsiento_ClaveSerie"));
        var filas = await PlantillasAsync();
        Assert.Equal(SemillaPlantillasAsiento.ClavesSerie.Select(c => c.Clave).Order(), filas.Where(f => f.Clave is not null).Select(f => f.Clave!).Order());
        Assert.All(SemillaPlantillasAsiento.ClavesSerie, c => Assert.Contains((c.Clave, c.Nombre), filas.Select(f => (f.Clave ?? "", f.Nombre))));
    }

    [Fact]
    public async Task EnUnaBdAnteriorLaPoneDeNombreAnadeLasQueFaltanYNoTocaLasPropias()
    {
        var bd = _copia.Bd();
        // Como antes de la migración: sin claves, una de serie borrada, otra renombrada por el usuario y una propia.
        await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE PlantillasAsiento SET ClaveSerie = NULL");
            var id = Convert.ToInt32(await s.EscalarAsync("SELECT IdPlantillaAsiento FROM PlantillasAsiento WHERE Nombre = 'Pago por un socio'"), CultureInfo.InvariantCulture);
            await s.EjecutarAsync("DELETE FROM PlantillasAsientoDatos WHERE IdPlantillaAsiento = ?", id);
            await s.EjecutarAsync("DELETE FROM PlantillasAsientoLineas WHERE IdPlantillaAsiento = ?", id);
            await s.EjecutarAsync("DELETE FROM PlantillasAsiento WHERE IdPlantillaAsiento = ?", id);
            await s.EjecutarAsync("UPDATE PlantillasAsiento SET Nombre = 'Mi anulación' WHERE Nombre = 'Anular asiento'");
            await s.EjecutarAsync("INSERT INTO PlantillasAsiento (Nombre, Tipo, Clase, Origen, ReglaFecha, AgruparPorCuenta, Activa, Orden) VALUES ('Propia', 'USUARIO', 'GUIA', 'NINGUNO', 'TRIMESTRE_ACTIVO', False, True, 99)");
            return 0;
        });
        var paso = MigracionesContabilidad.ClaveSeriePlantillas.Pasos[1];
        Assert.False(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));

        await bd.EnTransaccionAsync(async s => { await SemillaPlantillasAsiento.AsignarClavesSerieAsync(s); return 0; });

        var filas = await PlantillasAsync();
        Assert.Contains(("pago-socio", "Pago por un socio"), filas);       // la que faltaba vuelve
        Assert.Contains((null, "Mi anulación"), filas);                    // la renombrada no se reconoce por nombre: queda como propia
        Assert.Contains(("anular-asiento", "Anular asiento"), filas);      // y la de serie se añade de nuevo
        Assert.Contains((null, "Propia"), filas);
        Assert.True(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));

        // Volver a ejecutarla no duplica nada.
        var antes = filas.Count;
        await bd.EnTransaccionAsync(async s => { await SemillaPlantillasAsiento.AsignarClavesSerieAsync(s); return 0; });
        Assert.Equal(antes, (await PlantillasAsync()).Count);
    }
}
