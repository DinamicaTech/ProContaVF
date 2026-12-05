using ProConta.Contabilidad.Plantillas;
using ProConta.Contabilidad.UI.Plantillas;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>
/// Ficha de una plantilla de sistema en el mantenimiento (contabilidad/plantillas-asiento/mantenimiento 2026-12-04 19:31): solo la cambia el
/// administrador; su clase, origen y empresa no; y lo que el editor no toca del ejemplo (los registros del proceso) se conserva. Sin BD.
/// </summary>
[Trait("Area", "Contabilidad")]
public class FichaPlantillaSistemaTests
{
    private const string EjemploProceso =
        """{"ejercicio":2026,"registros":[{"clave":"Ana","fecha":"2026-01-31","campos":{"CuentaContable":"4650001","Bruto":2000.0,"Neto":1573.0}}]}""";

    private static PlantillaAsiento Nomina() => new(7, "Nómina", "Contabiliza las nóminas", TipoPlantilla.Sistema, OrigenPlantilla.Proceso, [],
        [new LineaPlantilla(1, 1, "CuentaContable", "H", "Neto", "\"Nómina\""), new LineaPlantilla(1, 2, "\"6400000\"", "D", "Bruto", "\"Sueldos\"")],
        "T01", "nominas", ReglaFecha.FechaOrigen, Ejemplo: EjemploProceso, Orden: 100, Clase: ClasePlantilla.Proceso);

    [Fact]
    public void Sin_ser_administrador_se_ve_pero_no_se_cambia_y_el_aviso_lo_dice()
    {
        var f = new FichaPlantillaVM(Nomina(), TimeSpan.Zero, puedeEditar: true, "T01", "Sociedad sintética", puedeEditarSistema: false);
        Assert.True(f.SoloLectura);
        Assert.False(f.EsSistemaEditable);
        Assert.Contains("Solo un administrador", f.TextoSoloLectura);
        Assert.False(f.MuestraVistaPrevia);
    }

    [Fact]
    public void El_administrador_la_cambia_pero_no_su_clase_ni_su_origen_ni_su_empresa()
    {
        var f = new FichaPlantillaVM(Nomina(), TimeSpan.Zero, puedeEditar: true, "T01", "Sociedad sintética", puedeEditarSistema: true);
        Assert.False(f.SoloLectura);
        Assert.True(f.EsSistemaEditable);
        Assert.Contains("eres administrador", f.AvisoSistemaEditable);
        Assert.False(f.PuedeElegirClase);
        Assert.False(f.PuedeElegirOrigen);
        Assert.False(f.PuedeElegirEmpresa);
        Assert.True(f.MuestraVistaPrevia);

        f.Lineas[0].Centro = "3";
        var p = f.Construir();
        Assert.Equal("3", p.Lineas[0].Centro);
        Assert.Equal((OrigenPlantilla.Proceso, ClasePlantilla.Proceso), (p.Origen, p.Clase));
        // Los registros del proceso del ejemplo, que el editor no toca, se conservan.
        Assert.Contains("\"registros\"", p.Ejemplo);
        Assert.Contains("4650001", p.Ejemplo);
    }

    [Fact]
    public void Sin_el_permiso_de_Parametros_ni_el_administrador_la_cambia()
    {
        var f = new FichaPlantillaVM(Nomina(), TimeSpan.Zero, puedeEditar: false, "T01", "Sociedad sintética", puedeEditarSistema: true);
        Assert.True(f.SoloLectura);
    }

    [Fact]
    public void El_comprobador_dice_que_campo_no_da_el_proceso()
    {
        CamposProcesos.Registrar("proceso-de-prueba", ["CuentaContable", "Bruto", "Neto"]);
        var p = Nomina() with { ClaveProceso = "proceso-de-prueba", Lineas = [.. Nomina().Lineas, new LineaPlantilla(1, 3, "\"4751000\"", "H", "IRPF999", "\"IRPF\"")] };
        var c = ComprobadorPlantillas.Comprobar(p);
        var e = Assert.Single(c.Errores);
        Assert.Contains("«IRPF999»", e.Mensaje);
        Assert.Contains("proceso-de-prueba", e.Mensaje);
        // De un proceso que no ha registrado sus campos no se comprueban los nombres.
        Assert.Empty(ComprobadorPlantillas.Comprobar(p with { ClaveProceso = "sin-registrar" }).Errores);
    }
}
