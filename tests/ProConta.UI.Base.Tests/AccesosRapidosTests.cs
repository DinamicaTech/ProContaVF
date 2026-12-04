using ProConta.Mantenimiento.AccesosRapidos;
using ProConta.Pruebas.Access;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Navegacion;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// Accesos rápidos de la cabecera (usabilidad/accesos-rapidos-personalizables 2026-12-04 14:45): la lista ordenada del operador, la fila que
/// pasa a «Más» lo que no cabe y las teclas Alt+1 … Alt+9 del catálogo.
/// </summary>
[Trait("Area", "UIBase")]
public class AccesosRapidosTests
{
    private static OpcionAcceso Opcion(string titulo, string area = "Contabilidad") =>
        new(titulo, titulo, $"{area} › {titulo}", $"Ayuda de {titulo}", null, new ComandoDelegado(() => { }));

    private static ListaAccesosRapidos Lista() =>
        new([Opcion("Mayor"), Opcion("Diario"), Opcion("Facturas", "Ventas"), Opcion("Líneas N43", "Bancos"), Opcion("Líneas N43", "Contabilidad › Fin de trimestre")]);

    [Fact]
    public void Cargar_respeta_el_orden_e_ignora_las_opciones_que_ya_no_existen_y_las_repetidas()
    {
        var l = Lista();
        var cambios = 0;
        l.Cambiado += (_, _) => cambios++;
        l.Cargar(["Diario", "Opción que ya no existe", "Mayor", "Diario"]);
        Assert.Equal(["Diario", "Mayor"], l.Ids);
        Assert.Equal([1, 2], l.Accesos.Select(a => a.Posicion));
        Assert.Equal(0, cambios);
    }

    [Fact]
    public void La_misma_opcion_en_dos_sitios_del_menu_es_un_solo_acceso_con_la_primera_ruta()
    {
        var l = Lista();
        Assert.True(l.Anadir("Líneas N43"));
        Assert.False(l.Anadir("Líneas N43"));
        Assert.Equal("Bancos › Líneas N43", Assert.Single(l.Accesos).Opcion.Ruta);
        Assert.False(l.Anadir("No está en el menú"));
    }

    [Fact]
    public void Anadir_quitar_y_mover_avisan_y_renumeran()
    {
        var l = Lista();
        var cambios = 0;
        l.Cambiado += (_, _) => cambios++;
        l.Anadir("Mayor");
        l.Anadir("Diario");
        l.Anadir("Facturas");
        Assert.Equal(["Mayor", "Diario", "Facturas"], l.Ids);
        Assert.True(l.Mover("Facturas", -1));
        Assert.Equal(["Mayor", "Facturas", "Diario"], l.Ids);
        Assert.False(l.Mover("Mayor", -1));
        Assert.False(l.Mover("Diario", 1));
        Assert.True(l.MoverA("Diario", 0));
        Assert.Equal(["Diario", "Mayor", "Facturas"], l.Ids);
        Assert.True(l.Quitar("Mayor"));
        Assert.False(l.Quitar("Mayor"));
        Assert.Equal(["Diario", "Facturas"], l.Ids);
        Assert.Equal([1, 2], l.Accesos.Select(a => a.Posicion));
        Assert.Equal(6, cambios);
        Assert.Equal("Facturas", l.EnPosicion(2)?.Id);
        Assert.Null(l.EnPosicion(3));
        Assert.Null(l.EnPosicion(0));
    }

    [Fact]
    public void Los_nueve_primeros_llevan_Alt_y_su_numero_y_el_decimo_ninguna()
    {
        CatalogoAtajos.Actual.Registrar(OperativasPlataforma.Todas);
        var opciones = Enumerable.Range(1, 10).Select(n => Opcion($"Opción {n}")).ToList();
        var l = new ListaAccesosRapidos(opciones);
        l.Cargar(opciones.Select(o => o.Id));
        Assert.Equal("Alt+1", l.Accesos[0].Tecla);
        Assert.Equal("Alt+9", l.Accesos[8].Tecla);
        Assert.Equal("", l.Accesos[9].Tecla);
        Assert.Contains("Contabilidad › Opción 1 · Alt+1", l.Accesos[0].TextoAyuda);
    }

    [Fact]
    public void Las_teclas_de_los_accesos_estan_en_el_catalogo_como_globales()
    {
        for (var n = 1; n <= OperativasPlataforma.AccesosRapidosConTecla; n++)
        {
            var o = Assert.Single(OperativasPlataforma.Todas, o => o.Id == OperativasPlataforma.AccesoRapido(n));
            Assert.Equal(AmbitoAtajo.Global, o.Ambito);
            Assert.Equal($"Alt+{n}", o.TeclaPorDefecto);
        }
    }

    [Theory]
    [InlineData(500, 3)]   // caben todos: sin «Más»
    [InlineData(330, 3)]   // 100 + 4 + 100 + 4 + 100 = 308
    [InlineData(300, 2)]   // «Más» (60) + 100 + 100 + separaciones = 268
    [InlineData(150, 0)]   // «Más» + 100 no cabe con su separación (164)
    [InlineData(170, 1)]
    public void La_fila_deja_fuera_lo_que_no_cabe_y_reserva_sitio_para_Mas(double disponible, int caben) =>
        Assert.Equal(caben, PanelDesbordable.Caben([100, 100, 100], 60, disponible, 4));
}

/// <summary>Tabla AccesosRapidos contra una copia de pruebas: los accesos de cada operador, en su orden.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "UIBase")]
public sealed class RepositorioAccesosRapidosAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    [Fact]
    public async Task Guarda_y_lee_los_accesos_de_cada_operador_en_su_orden()
    {
        var bd = _copia.Bd();
        var ana = await DatosSinteticos.OperadorSinContrasenaAsync(bd, "Anaís");
        var otro = await DatosSinteticos.OperadorSinContrasenaAsync(bd, "Bertín");
        var repo = new RepositorioAccesosRapidos(bd);
        Assert.Empty(await repo.LeerAsync(ana));
        await repo.GuardarAsync(ana, ["Líneas N43", "Mayor", "Facturas"]);
        await repo.GuardarAsync(otro, ["Diario"]);
        Assert.Equal(["Líneas N43", "Mayor", "Facturas"], await repo.LeerAsync(ana));
        // Guardar sustituye los del operador, sin tocar los de otro.
        await repo.GuardarAsync(ana, ["Facturas", "Líneas N43"]);
        Assert.Equal(["Facturas", "Líneas N43"], await repo.LeerAsync(ana));
        Assert.Equal(["Diario"], await repo.LeerAsync(otro));
        await Assert.ThrowsAsync<ArgumentException>(() => repo.GuardarAsync(ana, [new string('x', 101)]));
    }
}
