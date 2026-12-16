using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Dónde busca «Importar ficheros de Avaibook» los informes (facturacion/reservas/impuesto-turistico 2026-12-16): la carpeta de descargas de
/// Firefox se lee del prefs.js de la raíz de cada perfil, sin recorrer el perfil por dentro (eso tardaba más de un minuto), y se proponen los
/// informes más recientes. Carpetas temporales inventadas.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class CarpetasDescargasAvaibookTests : IDisposable
{
    private readonly string _raiz = Directory.CreateTempSubdirectory("procontavf-descargas-").FullName;

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    private string Carpeta(params string[] partes) => Directory.CreateDirectory(Path.Combine([_raiz, .. partes])).FullName;

    private static void Prefs(string carpeta, string descargas) =>
        File.WriteAllLines(Path.Combine(carpeta, "prefs.js"),
        [
            "// Mozilla User Preferences",
            "user_pref(\"browser.download.useDownloadDir\", true);",
            $"user_pref(\"browser.download.dir\", \"{descargas.Replace("\\", "\\\\")}\");",
        ]);

    [Fact]
    public void CarpetasFirefoxLeeSoloElPrefsDeLaRaizDeCadaPerfil()
    {
        var perfiles = Carpeta("Profiles");
        var descargas = Carpeta("Descargas");
        var otra = Carpeta("Otra");
        Prefs(Carpeta("Profiles", "abcd1234.default-release"), descargas);
        // Un prefs.js metido en lo hondo del perfil (caché, copias) no es el del perfil: no se mira.
        Prefs(Carpeta("Profiles", "abcd1234.default-release", "cache2", "entries", "a", "b"), otra);
        // Un perfil sin prefs.js y otro que apunta a una carpeta que ya no existe no aportan nada.
        Carpeta("Profiles", "vacio.default");
        Prefs(Carpeta("Profiles", "viejo.default"), Path.Combine(_raiz, "NoExiste"));

        Assert.Equal([descargas], FicheroAvaibook.CarpetasFirefox(perfiles));
    }

    [Fact]
    public void CarpetasFirefoxSinPerfilesNoDevuelveNada()
    {
        Assert.Empty(FicheroAvaibook.CarpetasFirefox(Path.Combine(_raiz, "SinFirefox")));
        Assert.Empty(FicheroAvaibook.CarpetasFirefox(null));
    }

    [Fact]
    public void RecientesProponeElUltimoDeCadaInformeEntreTodasLasCarpetas()
    {
        var windows = Carpeta("Downloads");
        var firefox = Carpeta("Descargas");
        void Fichero(string carpeta, string nombre, int dia) =>
            File.SetLastWriteTime(Path.Combine(carpeta, nombre), new DateTime(2026, 12, dia, 10, 0, 0));
        foreach (var (carpeta, nombre, dia) in new[]
        {
            (windows, "Reservas a fecha 2026-12-14.xlsx", 14),
            (firefox, "Reservas a fecha 2026-12-16.xlsx", 16),
            (firefox, "Viajeros por reserva a fecha 2026-12-14.xlsx", 14),
            (windows, "Viajeros por reserva a fecha 2026-12-15.xlsx", 15),
            (firefox, "~$Reservas a fecha 2026-12-17.xlsx", 17),
            (firefox, "Otro informe.xlsx", 17),
        })
        {
            File.WriteAllText(Path.Combine(carpeta, nombre), "x");
            Fichero(carpeta, nombre, dia);
        }
        // Lo que haya en subcarpetas de Descargas no se propone.
        var sub = Carpeta("Descargas", "viejos");
        File.WriteAllText(Path.Combine(sub, "Reservas a fecha 2026-12-20.xlsx"), "x");
        Fichero(sub, "Reservas a fecha 2026-12-20.xlsx", 20);

        Assert.Equal(
            [Path.Combine(firefox, "Reservas a fecha 2026-12-16.xlsx"), Path.Combine(windows, "Viajeros por reserva a fecha 2026-12-15.xlsx")],
            FicheroAvaibook.Recientes([firefox, windows, null, Path.Combine(_raiz, "NoExiste")]));
    }
}
