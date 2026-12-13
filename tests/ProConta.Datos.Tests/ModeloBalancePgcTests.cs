using ProConta.Datos.Esquema.Migraciones;

namespace ProConta.Datos.Tests;

/// <summary>
/// El modelo de balance (semilla de la maestra más las reglas que añaden las migraciones) clasifica todas las cuentas de 3 dígitos
/// del PGC Pymes (contabilidad/balances 2026-12-13): las de los grupos 1 a 5 en el balance de situación y las de los grupos 6 y
/// 7 en pérdidas y ganancias. Así, una cuenta del plan que se empiece a usar no se queda fuera de los balances.
/// </summary>
[Trait("Area", "Datos")]
public sealed class ModeloBalancePgcTests
{
    private const string Situacion = "PGC_PYMES_2008_SITUACION";
    private const string PyG = "PGC_PYMES_2008_PYG";

    /// <summary>Cuentas de 3 dígitos del cuadro de cuentas del PGC Pymes (Real Decreto 1515/2007), grupos 1 a 7.</summary>
    public static readonly string[] CuentasPgcPymes =
    [
        "100", "101", "102", "103", "104", "108", "109", "110", "112", "113", "114", "118", "119", "120", "121", "129",
        "130", "131", "132", "137", "141", "142", "143", "145", "146", "150", "153", "154", "160", "161", "162", "163",
        "170", "171", "172", "173", "174", "175", "176", "177", "179", "180", "181", "185", "189", "190", "192", "194", "195", "197", "198", "199",
        "200", "201", "202", "203", "204", "205", "206", "209", "210", "211", "212", "213", "214", "215", "216", "217", "218", "219",
        "220", "221", "230", "231", "232", "233", "237", "239", "240", "241", "242", "249", "250", "251", "252", "253", "254", "255", "257", "258", "259",
        "260", "265", "280", "281", "282", "290", "291", "292", "293", "294", "295", "297", "298",
        "300", "310", "320", "321", "322", "325", "326", "327", "328", "330", "340", "350", "360", "365", "390", "391", "392", "393", "394", "395", "396",
        "400", "401", "403", "404", "405", "406", "407", "410", "411", "419", "430", "431", "432", "433", "434", "435", "436", "437", "438",
        "440", "441", "446", "449", "460", "465", "466", "470", "471", "472", "473", "474", "475", "476", "477", "479", "480", "485", "490", "493", "499",
        "500", "501", "502", "505", "506", "507", "509", "510", "511", "512", "513", "514", "520", "521", "522", "523", "524", "525", "526", "527", "528", "529",
        "530", "531", "532", "533", "534", "535", "539", "540", "541", "542", "543", "544", "545", "546", "547", "548", "549",
        "550", "551", "552", "553", "554", "555", "556", "557", "558", "559", "560", "561", "565", "566", "567", "568", "569",
        "570", "571", "572", "573", "574", "575", "576", "580", "581", "582", "583", "584", "585", "586", "587", "588", "589",
        "593", "594", "595", "596", "597", "598", "599",
        "600", "601", "602", "606", "607", "608", "609", "610", "611", "612", "620", "621", "622", "623", "624", "625", "626", "627", "628", "629",
        "630", "631", "633", "634", "636", "638", "639", "640", "641", "642", "643", "649", "650", "651", "659",
        "660", "661", "662", "663", "664", "665", "666", "667", "668", "669", "670", "671", "672", "673", "675", "678", "680", "681", "682",
        "690", "691", "692", "694", "695", "696", "697", "698", "699",
        "700", "701", "702", "703", "704", "705", "706", "708", "709", "710", "711", "712", "713", "730", "731", "732", "733",
        "740", "746", "747", "751", "752", "753", "754", "755", "759", "760", "761", "762", "763", "765", "766", "767", "768", "769",
        "771", "772", "773", "775", "778", "790", "791", "792", "794", "796", "797", "798", "799",
    ];

    private static IReadOnlyList<(string Modelo, string Prefijo)> Reglas() =>
        SemillaBalances.PrefijosPorModelo()
            .Concat(MigracionesContabilidad.ReglasBalancesContaSol.Select(r => (r.Modelo, r.Prefijo)))
            .Concat(MigracionesContabilidad.ReglasBalancesPgcPymes.Select(r => (r.Modelo, r.Prefijo)))
            .ToList();

    private static bool Clasifica(IReadOnlyList<(string Modelo, string Prefijo)> reglas, string modelo, string cuenta) =>
        reglas.Any(r => r.Modelo == modelo && cuenta.StartsWith(r.Prefijo, StringComparison.Ordinal));

    [Fact]
    public void ElModeloClasificaTodasLasCuentasDelPgcPymes()
    {
        var reglas = Reglas();
        var sinSitio = CuentasPgcPymes
            .Where(c => !Clasifica(reglas, c[0] <= '5' ? Situacion : PyG, c))
            .ToList();
        Assert.True(sinSitio.Count == 0, "Cuentas del PGC Pymes sin regla en el modelo de balance: " + string.Join(", ", sinSitio));
    }

    [Theory]
    [InlineData("2501001", Situacion)]   // inversiones financieras a largo plazo
    [InlineData("7590000", PyG)]         // ingresos por servicios diversos
    [InlineData("7590000", Situacion)]   // y su resultado, en el patrimonio neto
    public void LasCuentasQueOriginaronElCambioTienenSitio(string cuenta, string modelo) => Assert.True(Clasifica(Reglas(), modelo, cuenta));

    [Fact]
    public void LasReglasNuevasNoRepitenPrefijosNiSalenDeSuGrupo()
    {
        var nuevas = MigracionesContabilidad.ReglasBalancesPgcPymes;
        Assert.Equal(nuevas.Length, nuevas.Select(r => (r.Modelo, r.Prefijo)).Distinct().Count());
        var anteriores = SemillaBalances.PrefijosPorModelo().Concat(MigracionesContabilidad.ReglasBalancesContaSol.Select(r => (r.Modelo, r.Prefijo))).ToHashSet();
        Assert.DoesNotContain(nuevas, r => anteriores.Contains((r.Modelo, r.Prefijo)));
        Assert.All(nuevas, r => Assert.Equal(r.Modelo == Situacion, r.Prefijo[0] <= '5'));
        // Activo en positivo; patrimonio neto y pasivo, y pérdidas y ganancias, en negativo (Debe − Haber, como el resto del modelo).
        Assert.All(nuevas.Where(r => r.Modelo == PyG), r => Assert.Equal(-1, r.Multiplicador));
        Assert.All(nuevas.Where(r => r.Modelo == Situacion), r => Assert.Equal(r.Nodo.StartsWith("ACT", StringComparison.Ordinal) ? 1 : -1, r.Multiplicador));
    }
}
