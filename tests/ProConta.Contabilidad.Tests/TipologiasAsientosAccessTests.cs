using ProConta.Contabilidad.TipologiasAsientos;
using ProConta.Datos.Persistencia;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Análisis por tipología contra Access (contabilidad/asientos/analisis-por-tipologia-de-asientos 2026-12-04 18:05): las consultas de los
/// documentos de origen corren sobre el esquema real (sin documentos, no fallan y dan las cuentas de redondeo), y la marca de una
/// forma se guarda, se cambia y se quita en FormasAsientoRevisadas. Datos sintéticos.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class TipologiasAsientosAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
    }

    [Fact]
    public async Task Los_documentos_de_origen_se_leen_sin_fallar_en_un_ejercicio_vacio()
    {
        await PrepararAsync();
        var datos = await new FuenteTipologiasAccess(Bd).DocumentosAsync("T01", [9001]);
        Assert.Empty(datos.Documentos);
        Assert.NotEmpty(datos.CuentasRedondeo);
    }

    [Fact]
    public async Task La_marca_de_una_forma_se_guarda_se_cambia_y_se_quita()
    {
        await PrepararAsync();
        var fuente = new FuenteTipologiasAccess(Bd);
        var firma = "D 6··· · D 4720 · H 4100";
        var forma = new FormaMarcable(ClaveForma.De(ProgramaAsiento.ProConta, "Factura de compra nacional con IVA", NivelComparacion.CuatroCifrasConGrupos, firma),
            ProgramaAsiento.ProConta, "Factura de compra nacional con IVA", NivelComparacion.CuatroCifrasConGrupos, firma);
        var cuando = new DateTime(2026, 12, 4, 18, 30, 0);

        await fuente.MarcarAsync("T01", [forma], MarcaForma.Revisada, "operador.prueba", cuando, null);
        var r = Assert.Single(await fuente.RevisionesAsync("T01"));
        Assert.True(r.Revisada);
        Assert.Equal(forma.Clave, r.Clave);
        Assert.Equal(firma, r.Firma);
        Assert.Equal(NivelComparacion.CuatroCifrasConGrupos, r.Nivel);
        Assert.Equal("operador.prueba", r.Operador);
        Assert.Equal(cuando, r.Cuando);

        await fuente.MarcarAsync("T01", [forma], MarcaForma.ParaRevisar, "operador.prueba", cuando.AddMinutes(5), "comprobar la cuenta del tercero");
        r = Assert.Single(await fuente.RevisionesAsync("T01"));
        Assert.False(r.Revisada);
        Assert.Equal("comprobar la cuenta del tercero", r.Nota);

        await fuente.MarcarAsync("T01", [forma], MarcaForma.Ninguna, "operador.prueba", cuando.AddMinutes(10), null);
        Assert.Empty(await fuente.RevisionesAsync("T01"));
    }
}
