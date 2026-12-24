using ProConta.Contabilidad.Dividendos;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Acta de la junta general ordinaria sin BD (contabilidad/procesos/aplicacion-resultado/acta-junta-ordinaria): base de reparto y distribución de la
/// aplicación grabada (la distribución suma la base), texto del acta con las cuentas formuladas, avisos de fechas y nombre del fichero. Datos sintéticos.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class ActaJuntaOrdinariaTests
{
    private static AplicacionGuardada Aplicacion(decimal resultado, decimal compensacion = 0m, decimal legal = 0m, decimal dividendos = 0m, decimal? voluntarias = null) =>
        new(1, 2025, new DateTime(2026, 6, 30), resultado, compensacion, legal, dividendos, voluntarias ?? resultado - compensacion - legal - dividendos, null, 10, null, "op", new DateTime(2026, 6, 30));

    private static DatosActaJunta Datos(AplicacionGuardada a, CuentasFormuladas? cuentas, IReadOnlyList<string>? avisos = null) =>
        new("Sociedad Sintética, SL", "B00000000", "Villasintética", "Provincia", new DateTime(2026, 6, 30), "11:00", 2025, new DateTime(2026, 3, 31), cuentas, a,
            [new("Socia Uno", "00000000T", 50m, "SECRETARIO"), new("Socio Dos", "X0000000T", 50m, "PRESIDENTE")],
            new AdministradorActa("Socio Dos", "Administrador único", null, null, null, null, null, "X0000000T"), "Socio Dos", "Socia Uno", avisos ?? []);

    [Fact]
    public void Con_beneficio_la_distribucion_suma_la_base_y_omite_las_lineas_a_cero()
    {
        var (base_, distribucion) = ActaJuntaOrdinaria.Reparto(Aplicacion(30000m, compensacion: 1000m, legal: 2900m, dividendos: 10000m));
        Assert.Equal([("Pérdidas y ganancias", 30000m)], base_.Select(l => (l.Concepto, l.Importe)));
        Assert.Equal([1000m, 2900m, 10000m, 16100m], distribucion.Select(l => l.Importe));
        Assert.Equal(base_.Sum(l => l.Importe), distribucion.Sum(l => l.Importe));

        var (_, todo) = ActaJuntaOrdinaria.Reparto(Aplicacion(104844.48m));
        var linea = Assert.Single(todo);
        Assert.Equal(("A reservas voluntarias", 104844.48m), (linea.Concepto, linea.Importe));
    }

    [Fact]
    public void Con_perdida_todo_va_a_resultados_negativos()
    {
        var (base_, distribucion) = ActaJuntaOrdinaria.Reparto(Aplicacion(-1234.56m, voluntarias: 0m));
        Assert.Equal(-1234.56m, Assert.Single(base_).Importe);
        var d = Assert.Single(distribucion);
        Assert.Equal(("A resultados negativos de ejercicios anteriores", -1234.56m), (d.Concepto, d.Importe));
    }

    [Fact]
    public void El_texto_lleva_las_cuentas_formuladas_la_aplicacion_y_los_asistentes()
    {
        var cuentas = new CuentasFormuladas(@"C:\x\Cuentas.pdf", "Cuentas anuales 2025", 26, "AbCdEf0123456789AbCdEf0123456789AbCdEf01234=", new DateTime(2026, 3, 31));
        var html = ActaJuntaOrdinaria.Html(Datos(Aplicacion(104844.48m), cuentas));
        Assert.Contains("ACTA DE JUNTA GENERAL ORDINARIA Y UNIVERSAL DE SOCIOS", html);
        Assert.Contains("En VILLASINTÉTICA (Provincia), a las 11,00 horas del día 30 de junio de 2026", html);
        Assert.Contains("ejercicio social cerrado el 31 de diciembre de 2025, formuladas por el administrador único de la compañía en fecha 31 de marzo de 2026", html);
        Assert.Contains("extendidas en 26 hojas", html);
        Assert.Contains("AbCdEf0123456789AbCdEf0123456789AbCdEf01234=", html);
        Assert.Contains("A reservas voluntarias</td><td class=\"n\">104.844,48", html);
        Assert.Contains("Total distribuido</td><td class=\"n\">104.844,48", html);
        Assert.Contains("<td>X0000000T</td><td>SOCIO DOS</td><td class=\"n\">50,000</td>", html);
        Assert.Contains("Actúan como Presidente SOCIO DOS y como Secretario SOCIA UNO", html);
        Assert.Contains("Aprobación de la gestión realizada por el administrador único", html);
        Assert.Contains("(CIF.: B-00000000)", html);
    }

    [Fact]
    public void Sin_cuentas_el_texto_no_inventa_hojas_ni_huella()
    {
        var html = ActaJuntaOrdinaria.Html(Datos(Aplicacion(1000m), null));
        Assert.DoesNotContain("hojas", html);
        Assert.DoesNotContain("SHA-256", html);
        Assert.Contains("cuyos ejemplares se adjuntan en soporte digital.", html);
    }

    [Fact]
    public void Avisa_de_una_junta_anterior_a_la_formulacion_y_de_la_formulacion_fuera_de_plazo()
    {
        var a = Aplicacion(1000m);
        // El caso del acta real de 2025: fechada antes de formular las cuentas.
        var mal = ActaJuntaOrdinaria.AvisosFechas(new PeticionActaJunta(new DateTime(2025, 7, 30), "11:00", new DateTime(2026, 3, 31), null), a, 2025);
        Assert.Contains(mal, x => x.Contains("anterior a la formulación"));
        Assert.Contains(mal, x => x.Contains("No hay PDF de las cuentas anuales de 2025"));
        Assert.Contains(mal, x => x.Contains("está grabada con fecha 30/06/2026"));
        var tarde = ActaJuntaOrdinaria.AvisosFechas(new PeticionActaJunta(new DateTime(2026, 6, 30), "11:00", new DateTime(2026, 4, 15), null), a, 2025);
        Assert.Contains(tarde, x => x.Contains("art. 253"));
        var bien = ActaJuntaOrdinaria.AvisosFechas(new PeticionActaJunta(new DateTime(2026, 6, 30), "11:00", new DateTime(2026, 3, 31),
            new CuentasFormuladas("c.pdf", "Cuentas anuales 2025", 12, "h", null)), a, 2025);
        Assert.Empty(bien);
    }

    [Fact]
    public void Formulacion_propuesta_la_del_pdf_o_el_31_de_marzo()
    {
        Assert.Equal(new DateTime(2026, 3, 31), ActaJuntaOrdinaria.FormulacionPropuesta(null, 2026));
        Assert.Equal(new DateTime(2026, 3, 20), ActaJuntaOrdinaria.FormulacionPropuesta(new CuentasFormuladas("c.pdf", "t", 1, "h", new DateTime(2026, 3, 20)), 2026));
        // Un PDF generado en el mismo año de las cuentas (antes del cierre) no sirve como fecha de formulación.
        Assert.Equal(new DateTime(2026, 3, 31), ActaJuntaOrdinaria.FormulacionPropuesta(new CuentasFormuladas("c.pdf", "t", 1, "h", new DateTime(2025, 12, 1)), 2026));
    }

    [Fact]
    public void Nombre_del_fichero_titulo_y_huella_en_base64()
    {
        Assert.Equal("ActaJuntaOrdinariaSociedad20260630.pdf", ActaJuntaOrdinaria.NombreFichero("SOCIEDAD SINTÉTICA, SL", new DateTime(2026, 6, 30)));
        Assert.Equal("Acta de la junta general ordinaria 30-06-2026 · cuentas 2025", ActaJuntaOrdinaria.Titulo(new DateTime(2026, 6, 30), 2025));
        // SHA-256 de «abc», en base64.
        Assert.Equal("ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=", ActaJuntaOrdinaria.HuellaBase64("abc"u8.ToArray()));
    }
}
