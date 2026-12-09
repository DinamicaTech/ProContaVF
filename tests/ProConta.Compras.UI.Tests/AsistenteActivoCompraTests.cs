using ProConta.Activos;
using ProConta.Activos.Gestion;
using ProConta.Compras.UI.VistaModelos;

namespace ProConta.Compras.UI.Tests;

/// <summary>Asistente de «¿Es activo?» sin ventanas (activos/alta-desde-compra 2026-12-09): pasos, propuesta y validación.</summary>
[Trait("Area", "Compras")]
public sealed class AsistenteActivoCompraTests
{
    private static readonly TipoActivo[] Tipos =
        [new(1, TiposActivoPgc.Vivienda, "Vivienda", true), new(2, TiposActivoPgc.Mobiliario, "Mobiliario", true), new(3, TiposActivoPgc.Informatica, "Equipos para procesos de información", true)];
    private static readonly CentroParaActivo[] Centros = [new(7, "100", "Oficina", null, 1, true, true), new(8, "1", "Padre", null, 1, false, true)];
    private static readonly ActivoParaMejora[] Activos = [new(30, "Servidor", "Servidor de ficheros", "Equipos para procesos de información")];

    private static AsistenteActivoCompraVM Nuevo(string? cuenta = "2160000") =>
        new("FV-77", Tipos, Centros, Activos, "Mesa de reuniones", new DateTime(2026, 12, 9), 850m, 7, cuenta);

    [Fact]
    public void Propone_el_tipo_por_la_cuenta_su_porcentaje_y_los_datos_de_la_factura()
    {
        var a = Nuevo();
        // Los inmuebles tienen su propia alta: no salen.
        Assert.DoesNotContain(a.Tipos, t => t.Codigo == TiposActivoPgc.Vivienda);
        Assert.Single(a.Centros);
        Assert.Equal((TiposActivoPgc.Mobiliario, "10 %", "Mesadereuniones", 7), (a.Tipo!.Codigo, a.PorcentajeAnual, a.Codigo, a.Centro!.IdCentroCoste));
        Assert.Equal(TiposActivoPgc.Informatica, Nuevo("2170000").Tipo!.Codigo);
        Assert.True(a.SubcuentasComunes);
    }

    [Fact]
    public void Los_tres_pasos_validan_el_de_datos_y_el_resumen_dice_que_se_hara()
    {
        var a = Nuevo();
        Assert.True(a.EsPaso1);
        a.SiguienteCommand.Execute(null);
        Assert.True(a.EsPaso2Nuevo);
        a.Codigo = "";
        a.SiguienteCommand.Execute(null);
        Assert.True(a.EsPaso2);
        Assert.True(a.HayError);
        a.Codigo = "MesaReuniones";
        a.SiguienteCommand.Execute(null);
        Assert.True(a.EsPaso3);
        Assert.Contains("10 %", a.Resumen);
        Assert.Equal("Crear el activo", a.TextoBotonFinal);
        var d = a.Datos(55);
        Assert.Equal((2, 850m, 0.10m, false, 55), (d.IdTipoActivo, d.Coste, d.PorcentajeAnual, d.SubcuentasPropias, d.IdRegistroCompra));
    }

    [Fact]
    public void No_es_un_activo_salta_a_la_revision_y_la_mejora_pide_el_activo()
    {
        var a = Nuevo();
        a.EsNoActivo = true;
        a.SiguienteCommand.Execute(null);
        Assert.True(a.EsPaso3);
        Assert.Equal("No es un activo", a.TextoBotonFinal);

        var m = Nuevo();
        m.EsMejora = true;
        m.SiguienteCommand.Execute(null);
        Assert.True(m.EsPaso2Mejora);
        m.SiguienteCommand.Execute(null);
        Assert.True(m.HayError);
        m.ActivoMejora = Activos[0];
        m.SiguienteCommand.Execute(null);
        Assert.True(m.EsPaso3);
        Assert.Contains("Servidor", m.Resumen);
    }

    [Fact]
    public async Task Si_confirmar_falla_el_error_se_ve_y_el_asistente_sigue_abierto()
    {
        var a = Nuevo();
        a.Confirmar = _ => Task.FromResult<string?>("Ya hay otro activo con ese código.");
        Assert.False(await a.TerminarAsync());
        Assert.Equal("Ya hay otro activo con ese código.", a.Error);
        a.Confirmar = _ => Task.FromResult<string?>(null);
        Assert.True(await a.TerminarAsync());
    }
}
