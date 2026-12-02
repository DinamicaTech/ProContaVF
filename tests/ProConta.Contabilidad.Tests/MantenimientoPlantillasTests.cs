using ProConta.Contabilidad.Plantillas;

namespace ProConta.Contabilidad.Tests;

/// <summary>Mantenimiento de plantillas de asiento sin BD: comprobación al guardar, renombrar un dato, duplicar y la versión de serie (contabilidad/plantillas-asiento/mantenimiento).</summary>
[Trait("Area", "Contabilidad")]
public sealed class MantenimientoPlantillasTests
{
    private static PlantillaAsiento Serie(string clave) => CatalogoSerie.DeClave(clave) ?? throw new InvalidOperationException(clave);

    [Fact]
    public void LasOchoPlantillasDeSerieTienenClaveUnicaYLasDeUsuarioSePuedenGuardarTalCual()
    {
        var serie = CatalogoSerie.Plantillas;
        Assert.Equal(8, serie.Count);
        Assert.Equal(8, serie.Select(p => p.ClaveSerie).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(serie, p => Assert.True(p.EsDeSerie));
        foreach (var p in serie.Where(p => p.Tipo == TipoPlantilla.Usuario))
        {
            var c = ComprobadorPlantillas.Comprobar(p);
            Assert.True(c.SePuedeGuardar, $"{p.Nombre}: {string.Join(" | ", c.Errores)}");
            Assert.NotNull(c.VistaPrevia);
            Assert.All(c.VistaPrevia!.Asientos, a => Assert.True(a.Cuadrado, $"{p.Nombre}: asiento {a.NumeroAsiento} no cuadra"));
            Assert.False(CatalogoSerie.EstaCambiada(p));
        }
    }

    [Fact]
    public void ComprobarDaTodosLosErroresALaVezConSuSitioYQueHacer()
    {
        var p = Serie("pago-tesoreria");
        p = p with
        {
            Nombre = "",
            Datos = [p.Datos[0] with { Nombre = "Importe pago" }, new DatoEntrada("Cuenta", "Cuenta", TipoDato.Cuenta)],
            Lineas = [p.Lineas[0] with { Importe = "" }, p.Lineas[1] with { Cuenta = "CuentaTesorera" }],
        };
        var c = ComprobadorPlantillas.Comprobar(p);
        Assert.False(c.SePuedeGuardar);
        Assert.Contains(c.Errores, e => e.Pestana == PestanaPlantilla.General && e.Campo == "Nombre");
        Assert.Contains(c.Errores, e => e.Pestana == PestanaPlantilla.Datos && e.Indice == 0 && e.Campo == "Nombre" && e.Mensaje.Contains("sin espacios"));
        Assert.Contains(c.Errores, e => e.Pestana == PestanaPlantilla.Datos && e.Indice == 1 && e.Mensaje.Contains("campo del origen"));
        Assert.Contains(c.Errores, e => e.Pestana == PestanaPlantilla.Lineas && e.Indice == 0 && e.Campo == "Importe");
        var mal = Assert.Single(c.Errores, e => e.Pestana == PestanaPlantilla.Lineas && e.Indice == 1 && e.Campo == "Cuenta");
        Assert.Equal("CuentaTesoreria", mal.Sugerencia);
        Assert.Equal("CuentaTesoreria", mal.FormulaCorregida);
        Assert.True(c.Errores.Count >= 5);
    }

    [Fact]
    public void UnaPlantillaQueNoCuadraConElEjemploNoSeGuarda()
    {
        var p = Serie("pago-tesoreria");
        p = p with { Lineas = [p.Lineas[0], p.Lineas[1] with { Importe = "ImportePago * 2" }] };
        var c = ComprobadorPlantillas.Comprobar(p);
        Assert.False(c.SePuedeGuardar);
        Assert.Contains(c.Errores, e => e.Mensaje.Contains("cuadra", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LaGuiaNoAdmiteLadosRelativosAlOrigenYDuplicarComoGuiaLosFija()
    {
        var correccion = Serie("pago-tesoreria");
        var mal = correccion with { Clase = ClasePlantilla.Guia, Origen = OrigenPlantilla.Ninguno };
        Assert.Contains(ComprobadorPlantillas.Comprobar(mal).Errores, e => e.Campo == "Lado" && e.Mensaje.Contains("guía"));

        var guia = ServicioMantenimientoPlantillas.Duplicar(correccion, "Pago en efectivo", ClasePlantilla.Guia, OrigenPlantilla.Apunte, 50);
        Assert.Equal((0, OrigenPlantilla.Ninguno, ClasePlantilla.Guia, TipoPlantilla.Usuario), (guia.IdPlantilla, guia.Origen, guia.Clase, guia.Tipo));
        Assert.Null(guia.ClaveSerie);
        Assert.Equal(["H", "D"], guia.Lineas.Select(l => l.Lado));
        Assert.DoesNotContain(ComprobadorPlantillas.Comprobar(guia).Errores, e => e.Campo == "Lado");
    }

    [Fact]
    public void RenombrarUnDatoCambiaTodasLasFormulasYSuValorDelEjemploPeroNoLosTextos()
    {
        var p = Serie("pago-tesoreria");
        p = p with { Lineas = [p.Lineas[0] with { Concepto = "\"ImportePago: \" & ImportePago" }, p.Lineas[1]] };
        var (r, cambios) = ServicioMantenimientoPlantillas.RenombrarDato(p, "ImportePago", "Pagado");
        Assert.Equal(3, cambios);
        Assert.Equal("Pagado", r.Datos[0].Nombre);
        Assert.Equal(["Pagado", "Pagado"], r.Lineas.Select(l => l.Importe));
        Assert.Equal("\"ImportePago: \" & Pagado", r.Lineas[0].Concepto);
        Assert.True(ComprobadorPlantillas.Comprobar(r).SePuedeGuardar);

        // Un nombre no válido no cambia nada.
        Assert.Equal(0, ServicioMantenimientoPlantillas.RenombrarDato(p, "ImportePago", "Con espacio").Cambios);
    }

    [Fact]
    public void LaFormulaReconoceNombresYRenombraSinDistinguirMayusculas()
    {
        Assert.Equal(["Importe", "Origen.Concepto"], Formula.Nombres("Redondear(Importe * 0,21) & \"Importe\" & Origen.Concepto").Select(n => n.Nombre));
        Assert.Equal(("Si(Total > 0; Total; 0)", 2), Formula.Renombrar("Si(importe > 0; Importe; 0)", "Importe", "Total"));
        Assert.Equal("CuentaTesoreria", AyudaFormulas.Parecido("CuentaTesorera", AyudaFormulas.NombresConocidos(OrigenPlantilla.Apunte, [])!));
        Assert.Null(AyudaFormulas.Parecido("Xyz", AyudaFormulas.NombresConocidos(OrigenPlantilla.Apunte, [])!));
    }

    [Fact]
    public void UnaPlantillaDeSerieCambiadaSeReconoceYLaNuevaEnBlancoProponeUnEjemplo()
    {
        var p = Serie("anular-asiento");
        Assert.True(CatalogoSerie.EstaCambiada(p with { Descripcion = p.Descripcion + " Cambiada." }));
        Assert.False(CatalogoSerie.EstaCambiada(p with { IdPlantilla = 7, Activa = false }));

        var nueva = ServicioMantenimientoPlantillas.Nueva("Regularizar", ClasePlantilla.Correccion, OrigenPlantilla.Subcuenta, 10);
        var ej = EjemploEditable.Leer(nueva.Ejemplo);
        Assert.True(ej.TieneSubcuenta);
        Assert.Equal(2, nueva.Lineas.Count);
        // En blanco no se guarda: faltan cuentas e importes, y lo dice.
        Assert.Contains(ComprobadorPlantillas.Comprobar(nueva).Errores, e => e.Campo == "Cuenta");
    }
}
