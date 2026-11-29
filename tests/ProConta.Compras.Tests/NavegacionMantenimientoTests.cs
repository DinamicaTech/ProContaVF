using ProConta.Compras.Mantenimiento;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Tests;

/// <summary>
/// Menú de Configuración › Parámetros y tablas (usabilidad 2026-11-29): el reconocimiento de compras sale en «Compras», el
/// certificado justo debajo de «Empresas» y ningún mantenimiento se queda fuera por tener una categoría que no está en la lista.
/// </summary>
public sealed class NavegacionMantenimientoTests
{
    private sealed class ProveedorFalso(string clave, string categoria) : ProveedorBase
    {
        public override string Clave => clave;
        public override string Titulo => clave;
        public override string Categoria => categoria;
        public override string Finalidad => "";
        public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Compartido;
        public override string NombreRegistro => clave;
        public override IReadOnlyList<CampoMantenimiento> Campos => [];
        public override IReadOnlyList<ColumnaLista> Columnas => [];
        public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);
        public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) => throw new NotSupportedException();
    }

    private static ServicioMantenimiento Servicio(params IProveedorMantenimiento[] extra) =>
        new([new ProveedorFalso("sociedades", "Empresas y ejercicios"), new ProveedorFalso("ejercicios", "Empresas y ejercicios"), .. ProveedoresCompras.Todos(null!), .. extra],
            () => Task.FromResult(true));

    private static List<string> Claves(ServicioMantenimiento s, string categoria) =>
        s.Navegacion().Single(n => n.Categoria == categoria).Proveedores.Select(p => p.Clave).ToList();

    [Fact]
    public void Los_mantenimientos_de_compras_tienen_categoria_conocida() =>
        Assert.All(ProveedoresCompras.Todos(null!), p => Assert.Contains(p.Categoria, ServicioMantenimiento.Categorias));

    [Fact]
    public void El_certificado_sale_justo_debajo_de_empresas() =>
        Assert.Equal(new[] { "sociedades", "certificadoempresa", "ejercicios" }, Claves(Servicio(), "Empresas y ejercicios"));

    [Fact]
    public void El_reconocimiento_sale_en_compras() =>
        Assert.Equal(new[] { "reconocimientocompra" }, Claves(Servicio(), "Compras"));

    [Fact]
    public void Las_categorias_salen_en_el_orden_de_la_lista()
    {
        var categorias = Servicio().Navegacion().Select(n => n.Categoria).ToList();
        Assert.Equal(categorias.OrderBy(c => ServicioMantenimiento.Categorias.ToList().IndexOf(c)), categorias);
    }

    [Fact]
    public void Una_categoria_desconocida_sale_al_final_en_vez_de_esconderse()
    {
        var navegacion = Servicio(new ProveedorFalso("nuevo", "Otra")).Navegacion();
        Assert.Equal("Otra", navegacion[^1].Categoria);
        Assert.Equal(new[] { "nuevo" }, navegacion[^1].Proveedores.Select(p => p.Clave));
        Assert.Equal(Servicio(new ProveedorFalso("nuevo", "Otra")).Proveedores.Count, navegacion.Sum(n => n.Proveedores.Count));
    }
}
