using ProConta.Contabilidad.Cuentas;
using ProConta.Inicio.Salud;

namespace ProConta.Inicio.Tests;

/// <summary>
/// Aviso de subcuentas de terceros sin descripción (contabilidad/cuenta-contable/buscar-por-nombre-comercial 2026-12-17), sin BD: sustituye
/// al bloqueo de la BD al arrancar. Datos inventados.
/// </summary>
[Trait("Area", "Inicio")]
public sealed class SaludSubcuentasTests
{
    [Fact]
    public void Sin_subcuentas_vacias_sale_como_correcta()
    {
        var h = RevisionSubcuentasSinDescripcion.Evaluar([]);
        Assert.Empty(h.Elementos);
        Assert.Single(h.Correctas);
        Assert.Contains("subcuentas-sin-descripcion", ServicioSalud.Todas.Select(r => r.Clave));
    }

    [Fact]
    public void Las_subcuentas_vacias_salen_como_aviso_con_el_boton_que_las_rellena()
    {
        var e = Assert.Single(RevisionSubcuentasSinDescripcion.Evaluar(
            [new SubcuentaSinDescripcion(1, "4100448", "Marca inventada"), new SubcuentaSinDescripcion(2, "4300001", "Otra marca")]).Elementos);
        Assert.Equal("subcuentas-sin-descripcion", e.Clave);
        Assert.Equal(GravedadSalud.Aviso, e.Gravedad);
        Assert.Equal(TipoSalud.Aviso, e.Tipo);
        Assert.Equal(2, e.Cantidad);
        Assert.Equal("2 subcuentas sin descripción", e.Titulo);
        Assert.StartsWith("4100448 (Marca inventada), 4300001 (Otra marca).", e.Explicacion);
        Assert.Equal(PantallaSalud.CompletarDescripcionSubcuentas, e.Destino.Pantalla);
        Assert.Equal("Poner el nombre comercial", e.Destino.Nombre);
    }

    [Fact]
    public void Con_muchas_dice_cuantas_mas_hay()
    {
        var lista = Enumerable.Range(1, 9).Select(i => new SubcuentaSinDescripcion(i, $"410000{i}", $"Marca {i}")).ToList();
        var e = Assert.Single(RevisionSubcuentasSinDescripcion.Evaluar(lista).Elementos);
        Assert.Contains("y 3 más", e.Explicacion);
    }

    [Fact]
    public async Task El_aviso_sale_en_la_revision_completa_de_Inicio()
    {
        var fuente = new FuenteSaludFija { SinDescripcion = [new SubcuentaSinDescripcion(7, "4100448", "Marca inventada")] };
        var informe = await new ServicioSalud(fuente, hoy: () => new DateTime(2026, 12, 17)).RevisarAsync("T01", 2026);
        var e = Assert.Single(informe.Elementos, x => x.Clave == "subcuentas-sin-descripcion");
        Assert.Equal("1 subcuenta sin descripción", e.Titulo);
    }
}
