using ProConta.Datos.Esquema.Migraciones;
using ProConta.Nucleo.Ficheros;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

/// <summary>Carpeta del NAS deducida de las carpetas de compras (plataforma/configuracion/raices-documentos 2026-12-21).</summary>
[Trait("Area", "Datos")]
public sealed class DeducirNasTests
{
    private static readonly string Base = Path.Combine(Path.GetTempPath(), "nas-pruebas");

    [Fact]
    public void Una_ruta_antigua_se_recoloca_en_el_nas_solo_si_el_fichero_existe_alli()
    {
        var nas = Path.Combine(Base, "SynologyDrive");
        var existente = Path.Combine(nas, "2025", "Proveedores", "Varios", "a.pdf");
        bool Existe(string r) => string.Equals(r, existente, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(@"%NAS%\2025\Proveedores\Varios\a.pdf",
            ConversionRutasDocumentos.RecolocarEnNas(nas, @"D:\SynologyBox\2025\Proveedores\Varios\a.pdf", Existe));
        Assert.Null(ConversionRutasDocumentos.RecolocarEnNas(nas, @"D:\SynologyBox\2025\Proveedores\Varios\b.pdf", Existe));
        Assert.Null(ConversionRutasDocumentos.RecolocarEnNas(nas, @"D:\Otra\Varios\a.pdf", Existe));
        Assert.Null(ConversionRutasDocumentos.RecolocarEnNas(null, @"D:\SynologyBox\2025\Proveedores\Varios\a.pdf", Existe));
    }

    [Fact]
    public void Es_lo_que_va_delante_de_anio_proveedores_la_mas_repetida()
    {
        var nas = Path.Combine(Base, "SynologyDrive");
        var otra = Path.Combine(Base, "Otra");
        var carpetas = new[]
        {
            Path.Combine(nas, "2025", "Proveedores"), Path.Combine(nas, "2026", "proveedores") + Path.DirectorySeparatorChar,
            Path.Combine(otra, "2024", "Proveedores"), @"2023\Proveedores", null, "",
        };
        Assert.Equal(nas, ConversionRutasDocumentos.DeducirNas(carpetas, null));
    }

    [Fact]
    public void Ninguna_si_las_carpetas_son_relativas_o_caen_dentro_de_la_de_documentos()
    {
        Assert.Null(ConversionRutasDocumentos.DeducirNas([@"2026\Proveedores", null], null));
        var documentos = Path.Combine(Base, "datos");
        Assert.Null(ConversionRutasDocumentos.DeducirNas([Path.Combine(documentos, "2026", "Proveedores")], documentos));
    }
}

/// <summary>
/// Migración de las rutas de documentos (plataforma/configuracion/raices-documentos 2026-12-21): deduce la carpeta del NAS, convierte las rutas
/// completas que cuelgan de una raíz y avisa de las demás, sin tocar las relativas.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class RaicesDocumentosMigracionAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly string _carpeta = BdPruebas.CarpetaTemporal();

    public void Dispose()
    {
        _copia.Dispose();
        if (Directory.Exists(_carpeta)) Directory.Delete(_carpeta, recursive: true);
    }

    [Fact]
    public async Task Convierte_las_rutas_de_las_raices_y_avisa_de_las_de_fuera()
    {
        var bd = _copia.Bd();
        var documentos = Path.Combine(_carpeta, "datos");
        var nas = Path.Combine(_carpeta, "SynologyDrive");
        var fuera = Path.Combine(_carpeta, "Escritorio", "suelto.pdf");
        await DatosSinteticos.SociedadAsync(bd, "901", "Sociedad inventada");
        await DatosSinteticos.EjercicioAsync(bd, 9901, "901", 2026);
        var ids = await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE Sociedades SET RutaDocumentos = ?, Logo = ? WHERE IdSociedad = '901'", documentos, Path.Combine(documentos, "Logos", "logo.png"));
            await s.EjecutarAsync("UPDATE SociedadesEjercicios SET CarpetaFacturasCompra = ?, CarpetaBancos = ? WHERE IdSociedadEjercicio = 9901",
                Path.Combine(nas, "2026", "Proveedores"), @"2026\Bancos");
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Configuracion")) == 0)
                await s.EjecutarAsync("INSERT INTO Configuracion (IdConfiguracion, OcultarListaOperadoresAcceso) VALUES (?, ?)", (byte)1, false);
            await s.EjecutarAsync("UPDATE Configuracion SET RutaNas = Null");
            async Task<int> Compra(string? original, string? archivo)
            {
                await s.EjecutarAsync("INSERT INTO FacturasCompra (Pagada, Exportada, Duplicada, InversionSujetoPasivo, ArchivoOriginal, Archivo) VALUES (False, False, False, False, ?, ?)",
                    original, archivo);
                return await s.UltimoIdAsync();
            }
            return (EnNas: await Compra(Path.Combine(nas, "2026", "Proveedores", "ACME", "f1.pdf"), null),
                Relativa: await Compra(null, @"ACME\f2.pdf"),
                Fuera: await Compra(fuera, null));
        });

        var migracion = MigracionesPlataforma.RaicesDocumentos;
        var contexto = ContextoMigracion.Vacio with { RutaBd = bd.Ruta, Avisos = new List<string>() };
        foreach (var paso in migracion.Pasos.Skip(1))
        {
            Assert.False(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
            await bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, contexto); return true; });
            Assert.True(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        }

        await bd.EjecutarAsync(async s =>
        {
            Assert.Equal(nas, await s.EscalarAsync("SELECT RutaNas FROM Configuracion") as string);
            Assert.Equal(@"%DOCUMENTOS%\Logos\logo.png", Barras(await s.EscalarAsync("SELECT Logo FROM Sociedades WHERE IdSociedad = '901'")));
            Assert.Equal(@"%NAS%\2026\Proveedores", Barras(await s.EscalarAsync("SELECT CarpetaFacturasCompra FROM SociedadesEjercicios WHERE IdSociedadEjercicio = 9901")));
            Assert.Equal(@"2026\Bancos", await s.EscalarAsync("SELECT CarpetaBancos FROM SociedadesEjercicios WHERE IdSociedadEjercicio = 9901") as string);
            Assert.Equal(@"%NAS%\2026\Proveedores\ACME\f1.pdf", Barras(await s.EscalarAsync("SELECT ArchivoOriginal FROM FacturasCompra WHERE IdRegistro = ?", ids.EnNas)));
            Assert.Equal(@"ACME\f2.pdf", await s.EscalarAsync("SELECT Archivo FROM FacturasCompra WHERE IdRegistro = ?", ids.Relativa) as string);
            Assert.Equal(fuera, await s.EscalarAsync("SELECT ArchivoOriginal FROM FacturasCompra WHERE IdRegistro = ?", ids.Fuera) as string);
            return true;
        });

        // La de fuera se avisa, con la lista en un fichero junto a la BD.
        Assert.Contains(contexto.Avisos, a => a.Contains("1 ruta de documento no cuelga", StringComparison.Ordinal));
        Assert.Contains(contexto.Avisos, a => a.Contains(fuera, StringComparison.Ordinal));
        // El fichero es el que nombra el aviso (en la carpeta de la BD de pruebas pueden quedar los de otras pasadas).
        var resumen = contexto.Avisos.Single(a => a.Contains("La lista completa está en ", StringComparison.Ordinal));
        var desde = resumen.IndexOf("La lista completa está en ", StringComparison.Ordinal) + "La lista completa está en ".Length;
        var lista = resumen[desde..(resumen.IndexOf(".txt", desde, StringComparison.Ordinal) + 4)];
        Assert.Equal(Path.GetDirectoryName(bd.Ruta), Path.GetDirectoryName(lista));
        try { Assert.Contains(fuera, await File.ReadAllTextAsync(lista)); }
        finally { File.Delete(lista); }

        // Y vuelven a sus carpetas tal como las ve otro equipo.
        var segundo = new RaicesDocumentos(documentos, nas, @"\\EQUIPO\datos", @"\\NAS\drive");
        Assert.Equal(@"\\NAS\drive\2026\Proveedores\ACME\f1.pdf", Barras(RaicesFicheros.Completa(segundo, @"%NAS%\2026\Proveedores\ACME\f1.pdf")));
    }

    private static string? Barras(object? ruta) => (ruta as string)?.Replace('/', '\\');
}
