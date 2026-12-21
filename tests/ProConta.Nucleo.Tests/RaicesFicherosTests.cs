using ProConta.Nucleo.Ficheros;
using Xunit;

namespace ProConta.Nucleo.Tests;

/// <summary>Rutas de documentos relativas a dos raíces (plataforma/configuracion/raices-documentos 2026-12-21).</summary>
[Trait("Area", "Nucleo")]
public sealed class RaicesFicherosTests
{
    // Rutas completas del sistema en el que corren las pruebas (no hacen falta carpetas de verdad).
    private static readonly string Base = Path.Combine(Path.GetTempPath(), "raices-pruebas");
    private static readonly string Documentos = Path.Combine(Base, "principal", "datos");
    private static readonly string Nas = Path.Combine(Base, "principal", "nas");
    private static readonly string DocumentosRed = Path.Combine(Base, "red", "datos");
    private static readonly string NasRed = Path.Combine(Base, "red", "nas");

    private static readonly RaicesDocumentos Principal = new(Documentos, Nas);
    private static readonly RaicesDocumentos SegundoPuesto = new(Documentos, Nas, DocumentosRed, NasRed);

    [Fact]
    public void Guarda_con_la_marca_de_su_raiz_y_deja_igual_lo_de_fuera_y_lo_relativo()
    {
        Assert.Equal(@"%DOCUMENTOS%\2026\FacturasVenta\F1.pdf", RaicesFicheros.ParaGuardar(Principal, Path.Combine(Documentos, "2026", "FacturasVenta", "F1.pdf")).Replace('/', '\\'));
        Assert.Equal(@"%NAS%\2026\Proveedores\ACME\a.pdf", RaicesFicheros.ParaGuardar(Principal, Path.Combine(Nas, "2026", "Proveedores", "ACME", "a.pdf")).Replace('/', '\\'));
        Assert.Equal("%NAS%", RaicesFicheros.ParaGuardar(Principal, Nas));
        var fuera = Path.Combine(Base, "otra", "x.pdf");
        Assert.Equal(fuera, RaicesFicheros.ParaGuardar(Principal, fuera));
        Assert.Equal(@"2026\Bancos", RaicesFicheros.ParaGuardar(Principal, @"2026\Bancos"));
        Assert.Equal(@"%NAS%\a.pdf", RaicesFicheros.ParaGuardar(Principal, @"%NAS%\a.pdf"));
        Assert.Equal("", RaicesFicheros.ParaGuardar(Principal, null));
    }

    [Fact]
    public void Una_carpeta_que_empieza_igual_que_la_raiz_no_cuelga_de_ella()
    {
        var parecida = Documentos + "-viejos" + Path.DirectorySeparatorChar + "a.pdf";
        Assert.Equal(parecida, RaicesFicheros.ParaGuardar(Principal, parecida));
    }

    [Fact]
    public void Sin_distinguir_mayusculas()
    {
        var ruta = Path.Combine(Nas.ToUpperInvariant(), "2026", "x.pdf");
        Assert.StartsWith(RaicesFicheros.MarcaNas, RaicesFicheros.ParaGuardar(Principal, ruta));
    }

    [Fact]
    public void En_el_equipo_principal_las_marcas_vuelven_a_sus_carpetas()
    {
        Assert.Equal(Path.Combine(Nas, "2026", "a.pdf"), RaicesFicheros.Completa(Principal, @"%NAS%\2026\a.pdf"));
        Assert.Equal(Path.Combine(Documentos, "2026", "b.pdf"), RaicesFicheros.Completa(Principal, @"%documentos%\2026\b.pdf"));
        Assert.Equal(Documentos, RaicesFicheros.Completa(Principal, "%DOCUMENTOS%"));
    }

    [Fact]
    public void En_el_segundo_puesto_las_marcas_y_las_rutas_completas_de_las_raices_van_a_donde_las_ve_el()
    {
        Assert.Equal(Path.Combine(NasRed, "2026", "a.pdf"), RaicesFicheros.Completa(SegundoPuesto, @"%NAS%\2026\a.pdf"));
        Assert.Equal(Path.Combine(DocumentosRed, "2026", "b.pdf"), RaicesFicheros.Completa(SegundoPuesto, @"%DOCUMENTOS%\2026\b.pdf"));
        // Una ruta completa que no se convirtió también se encuentra.
        Assert.Equal(Path.Combine(NasRed, "2026", "c.pdf"), RaicesFicheros.Completa(SegundoPuesto, Path.Combine(Nas, "2026", "c.pdf")));
        Assert.Equal(DocumentosRed, RaicesFicheros.EnEsteEquipo(SegundoPuesto, Documentos));
        // Lo de fuera de las raíces no cambia.
        var fuera = Path.Combine(Base, "otra", "x.pdf");
        Assert.Equal(fuera, RaicesFicheros.Completa(SegundoPuesto, fuera));
    }

    [Fact]
    public void El_segundo_puesto_guarda_igual_que_el_principal()
    {
        Assert.Equal(@"%NAS%\2026\a.pdf", RaicesFicheros.ParaGuardar(SegundoPuesto, Path.Combine(NasRed, "2026", "a.pdf")).Replace('/', '\\'));
        Assert.Equal(@"%DOCUMENTOS%\2026\b.pdf", RaicesFicheros.ParaGuardar(SegundoPuesto, Path.Combine(DocumentosRed, "2026", "b.pdf")).Replace('/', '\\'));
    }

    [Fact]
    public void Sin_raices_las_marcas_se_quedan_y_lo_demas_no_cambia()
    {
        Assert.Equal(@"%NAS%\a.pdf", RaicesFicheros.Completa(RaicesDocumentos.Ninguna, @"%NAS%\a.pdf"));
        var ruta = Path.Combine(Nas, "a.pdf");
        Assert.Equal(ruta, RaicesFicheros.ParaGuardar(RaicesDocumentos.Ninguna, ruta));
        Assert.Equal(ruta, RaicesFicheros.Completa(RaicesDocumentos.Ninguna, ruta));
        Assert.Null(RaicesFicheros.CompletaONula(" "));
    }

    [Fact]
    public void La_raiz_mas_larga_gana_si_una_esta_dentro_de_otra()
    {
        var dentro = new RaicesDocumentos(Base, Path.Combine(Base, "nas"));
        Assert.Equal(@"%NAS%\a.pdf", RaicesFicheros.ParaGuardar(dentro, Path.Combine(Base, "nas", "a.pdf")));
        Assert.Equal(@"%DOCUMENTOS%\b.pdf", RaicesFicheros.ParaGuardar(dentro, Path.Combine(Base, "b.pdf")));
    }
}
