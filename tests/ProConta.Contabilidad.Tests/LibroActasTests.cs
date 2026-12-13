using ProConta.Contabilidad.Legalizacion;
using ProConta.Documentos;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Libro de actas sin BD (contabilidad/procesos/libro-de-actas): qué actas entran (archivadas, con fecha de junta del ejercicio, por fecha),
/// qué fichero de cada una (la versión «Firmada»; la subida a mano cuenta como firmada) y las comprobaciones que enseña la legalización.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class LibroActasTests
{
    private static VersionDocumento V(int numero, string ruta, string? motivo = null) =>
        new(numero * 10, numero, ruta, @"C:\Docs\" + ruta, null, 1000, "huella", new DateTime(2026, 1, 1), "Ronald", motivo);

    private static DocumentoListado D(int id, string origen, DateTime? fecha, VersionDocumento vigente, string estado = EstadosDocumento.Archivado) =>
        new(id, "S1", "ACTA", "Acta", $"Acta {id}", fecha, fecha?.Year, estado, origen, null, Confianza.Alta, "", new DateTime(2026, 1, 1), vigente, 1, []);

    private static ActaDocumento A(int id, DateTime? fecha, bool porClasificar = false, bool firmada = true, bool existe = true) =>
        new(id, $"Acta {id}", fecha, porClasificar, $@"C:\Docs\acta{id}.pdf", firmada, existe);

    [Fact]
    public void Del_acta_generada_por_el_programa_se_usa_la_version_firmada()
    {
        var v1 = V(1, "acta.pdf");
        var v2 = V(2, "acta (2).pdf", ServicioDocumentos.MotivoFirmada);
        var v3 = V(3, "acta (3).pdf", "Regenerada");
        var acta = LibroActasReglas.Acta(D(1, "DIVIDENDOS", new DateTime(2026, 4, 30), v3), [v3, v2, v1], _ => true);

        Assert.True(acta.Firmada);
        Assert.Equal(@"C:\Docs\acta (2).pdf", acta.Ruta);
        Assert.Equal(new DateTime(2026, 4, 30), acta.Fecha);
    }

    [Fact]
    public void El_acta_generada_sin_version_firmada_va_sin_firmar_y_la_subida_a_mano_cuenta_como_firmada()
    {
        var v = V(1, "acta.pdf");
        var generada = LibroActasReglas.Acta(D(1, "DIVIDENDOS", new DateTime(2026, 4, 30), v), [v], _ => true);
        var aMano = LibroActasReglas.Acta(D(2, OrigenesDocumento.Manual, new DateTime(2026, 7, 30), v), [v], _ => false);

        Assert.False(generada.Firmada);
        Assert.Equal(@"C:\Docs\acta.pdf", generada.Ruta);
        Assert.True(aMano.Firmada);
        Assert.False(aMano.Existe);
    }

    [Fact]
    public void Entran_las_actas_archivadas_con_fecha_del_ejercicio_por_orden_de_fecha()
    {
        var libro = LibroActasReglas.Libro(2026,
        [
            A(5, new DateTime(2026, 7, 30)),
            A(3, new DateTime(2026, 4, 30)),
            A(1, new DateTime(2025, 12, 31)),        // otro ejercicio
            A(2, new DateTime(2027, 1, 1)),          // otro ejercicio
            A(4, null),                              // sin fecha
            A(6, new DateTime(2026, 9, 1), porClasificar: true),
            A(7, new DateTime(2025, 6, 1), porClasificar: true),  // por clasificar de otro año: no se avisa
        ]);

        Assert.Equal([3, 5], libro.Actas.Select(a => a.IdDocumento));
        Assert.Equal([4], libro.SinFecha.Select(a => a.IdDocumento));
        Assert.Equal([6], libro.PorClasificar.Select(a => a.IdDocumento));
        Assert.True(libro.SePuedeGenerar);
    }

    [Fact]
    public void Sin_actas_avisa_y_no_se_genera()
    {
        var libro = LibroActasReglas.Libro(2026, [A(1, new DateTime(2025, 7, 30))]);
        var c = LibroActasReglas.Comprobar(libro);

        Assert.False(libro.SePuedeGenerar);
        var aviso = Assert.Single(c);
        Assert.Equal(GravedadLegalizacion.Aviso, aviso.Gravedad);
        Assert.Contains("No hay actas", aviso.Titulo);
        Assert.Contains("fecha de la junta", aviso.QueHacer);
    }

    [Fact]
    public void Avisa_de_las_actas_sin_firmar_y_da_error_si_falta_un_fichero()
    {
        var libro = LibroActasReglas.Libro(2026,
        [
            A(1, new DateTime(2026, 4, 30), firmada: false),
            A(2, new DateTime(2026, 7, 30), existe: false),
        ]);
        var c = LibroActasReglas.Comprobar(libro);

        Assert.False(libro.SePuedeGenerar);
        Assert.Contains(c, x => x.Gravedad == GravedadLegalizacion.Correcta && x.Titulo == "2 actas para el libro de actas");
        Assert.Contains(c, x => x.Gravedad == GravedadLegalizacion.Aviso && x.Titulo == "Un acta va sin la copia firmada" && x.Detalle.Contains("Acta 1"));
        Assert.Contains(c, x => x.Gravedad == GravedadLegalizacion.Error && x.Titulo == "No encuentro el fichero de un acta" && x.Detalle.Contains(@"C:\Docs\acta2.pdf"));
        Assert.All(c, x => Assert.False(string.IsNullOrWhiteSpace(x.Gravedad == GravedadLegalizacion.Correcta ? "ok" : x.QueHacer)));
    }
}
