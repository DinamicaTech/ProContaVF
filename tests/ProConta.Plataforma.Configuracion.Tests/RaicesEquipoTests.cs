using ProConta.Nucleo.Ficheros;

namespace ProConta.Plataforma.Configuracion.Tests;

/// <summary>«Carpetas en este equipo» (plataforma/configuracion/raices-documentos 2026-12-21): dónde ve cada equipo las dos raíces.</summary>
[Trait("Area", "Configuracion")]
public sealed class RaicesEquipoTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "raices-equipo-" + Guid.NewGuid().ToString("N"));
    private readonly AlmacenConfiguracionLocalJson _almacen;
    private readonly string _documentosBd;
    private readonly string _nasBd;

    public RaicesEquipoTests()
    {
        Directory.CreateDirectory(_carpeta);
        _almacen = new AlmacenConfiguracionLocalJson(Path.Combine(_carpeta, "perfil"));
        _documentosBd = Path.Combine(_carpeta, "principal", "datos");
        _nasBd = Path.Combine(_carpeta, "principal", "nas");
    }

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    [Fact]
    public void Guarda_las_dos_carpetas_conservando_el_resto_y_vuelven_al_combinar()
    {
        _almacen.Guardar(new ConfiguracionLocal { RutaBaseDatos = @"\\EQUIPO\ProConta\ProConta.accdb", UltimoOperador = "Ronald" });
        var bd = new RaicesDocumentos(_documentosBd, _nasBd);
        var red = Path.Combine(_carpeta, "red");

        var r = RaicesEquipo.Guardar(_almacen, bd, Path.Combine(red, "datos"), Path.Combine(red, "nas"));

        Assert.True(r.EsCorrecto);
        var leida = _almacen.Leer()!;
        Assert.Equal(@"\\EQUIPO\ProConta\ProConta.accdb", leida.RutaBaseDatos);
        Assert.Equal("Ronald", leida.UltimoOperador);
        var combinadas = RaicesEquipo.Combinar(bd, leida);
        Assert.Equal(Path.Combine(red, "datos"), combinadas.Documentos);
        Assert.Equal(Path.Combine(red, "nas"), combinadas.Nas);
    }

    [Fact]
    public void Vacias_se_usan_las_de_la_bd()
    {
        var bd = new RaicesDocumentos(_documentosBd, _nasBd);
        var r = RaicesEquipo.Guardar(_almacen, bd, " ", null);
        Assert.True(r.EsCorrecto);
        Assert.Null(r.Valor.RaizDocumentos);
        var combinadas = RaicesEquipo.Combinar(bd, r.Valor);
        Assert.Equal(_documentosBd, combinadas.Documentos);
        Assert.Equal(_nasBd, combinadas.Nas);
    }

    [Fact]
    public void Si_la_bd_guarda_otra_carpeta_la_del_equipo_no_se_aplica()
    {
        // Como en la copia de pruebas, cuya carpeta de documentos es otra: no se desvía a la de producción.
        var local = new ConfiguracionLocal
        {
            RaizDocumentos = new RaizEnEsteEquipo(_documentosBd, Path.Combine(_carpeta, "red", "datos")),
            RaizNas = new RaizEnEsteEquipo(_nasBd + Path.DirectorySeparatorChar, Path.Combine(_carpeta, "red", "nas")),
        };
        var pruebas = new RaicesDocumentos(Path.Combine(_carpeta, "datospruebas"), _nasBd);
        var combinadas = RaicesEquipo.Combinar(pruebas, local);
        Assert.Null(combinadas.DocumentosLocal);
        Assert.Equal(Path.Combine(_carpeta, "red", "nas"), combinadas.NasLocal);
    }

    [Fact]
    public void Solo_admite_carpetas_completas_que_existan_desde_este_equipo()
    {
        Assert.Empty(RaicesEquipo.Comprobar(null, ""));
        Assert.Empty(RaicesEquipo.Comprobar(_carpeta, null));
        var problemas = RaicesEquipo.Comprobar("datos", Path.Combine(_carpeta, "no-existe"));
        Assert.Equal(2, problemas.Count);
        Assert.Contains("ruta completa", problemas[0]);
        Assert.Contains("no existe", problemas[1]);
    }
}
