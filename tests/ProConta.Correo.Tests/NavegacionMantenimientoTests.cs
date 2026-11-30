using ProConta.Mantenimiento;
using ProConta.Correo.Mantenimiento;

namespace ProConta.Correo.Tests;

/// <summary>Las tres entradas de correo salen en el grupo «Correo» del menú de Parámetros y tablas (usabilidad 2026-11-29).</summary>
[Trait("Area", "Correo")]
public sealed class NavegacionMantenimientoTests
{
    [Fact]
    public void Las_entradas_de_correo_salen_en_su_grupo()
    {
        var servicio = new ServicioMantenimiento(ProveedoresCorreo.Todos(null!), () => Task.FromResult(true));
        Assert.Contains("Correo", ServicioMantenimiento.Categorias);
        var correo = Assert.Single(servicio.Navegacion());
        Assert.Equal("Correo", correo.Categoria);
        Assert.Equal(3, correo.Proveedores.Count);
    }
}
