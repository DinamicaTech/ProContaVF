using ProConta.Implantacion.ContaSol;

namespace ProConta.Implantacion.Tests;

/// <summary>Pantalla «Importar ContaSol» sin BD: ubicación de ContaSol, BD de ejercicio de Datos\CS, empresas y situación de cada ejercicio.</summary>
[Trait("Area", "Implantacion")]
public sealed class ExploradorContaSolTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ProContaVF-explorador-" + Guid.NewGuid().ToString("N"));

    public ExploradorContaSolTests() => Directory.CreateDirectory(_carpeta);

    public void Dispose()
    {
        try { Directory.Delete(_carpeta, true); } catch (IOException) { }
    }

    /// <summary>Una instalación de ContaSol de mentira: contasol.exe, Datos\Datos generales\General.accdb y Datos\CS con las BD indicadas.</summary>
    private string Instalacion(bool conGeneral = true, bool conCs = true, params string[] bd)
    {
        var exe = Path.Combine(_carpeta, "CONTASOL", "contasol.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllText(exe, "");
        if (conGeneral)
        {
            Directory.CreateDirectory(Path.Combine(_carpeta, "CONTASOL", "Datos", "Datos generales"));
            File.WriteAllText(Path.Combine(_carpeta, "CONTASOL", "Datos", "Datos generales", "General.accdb"), "");
        }
        if (conCs)
        {
            Directory.CreateDirectory(Path.Combine(_carpeta, "CONTASOL", "Datos", "CS"));
            foreach (var n in bd) File.WriteAllText(Path.Combine(_carpeta, "CONTASOL", "Datos", "CS", n), n);
        }
        return exe;
    }

    [Theory]
    [InlineData("0022026.accdb", "002", 2026)]
    [InlineData("XD12021.ACCDB", "XD1", 2021)]
    [InlineData("xd12020.accdb", "XD1", 2020)]
    public void InterpretaElNombreDeLasBdDeEjercicio(string nombre, string empresa, int ejercicio) =>
        Assert.Equal((empresa, ejercicio), FicheroEjercicioContaSol.Interpretar(nombre));

    [Theory]
    [InlineData("CONTASOL.accdb")]
    [InlineData("CopyFich.accdb")]
    [InlineData("0022026.laccdb")]
    [InlineData("00220261.accdb")]
    [InlineData("0021850.accdb")]
    public void IgnoraLosFicherosQueNoSonDeUnEjercicio(string nombre) => Assert.Null(FicheroEjercicioContaSol.Interpretar(nombre));

    [Fact]
    public void LaUbicacionSaleDeContasolExeYGuardaLasCarpetas()
    {
        var exe = Instalacion(bd: "0022025.accdb");
        var r = UbicacionContaSol.Comprobar(exe);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.EndsWith(Path.Combine("Datos", "Datos generales", "General.accdb"), r.Valor.General);
        Assert.EndsWith(Path.Combine("Datos", "CS"), r.Valor.CarpetaEjercicios);
        // También vale la carpeta del exe.
        Assert.True(UbicacionContaSol.Comprobar(Path.GetDirectoryName(exe)).EsCorrecto);
    }

    [Fact]
    public void UnaUbicacionSinDatosExplicaQueFaltaYComoArreglarlo()
    {
        Assert.Equal("ContaSol.UbicacionVacia", UbicacionContaSol.Comprobar(" ").Error!.Codigo);
        Assert.Equal("ContaSol.UbicacionNoExiste", UbicacionContaSol.Comprobar(Path.Combine(_carpeta, "no", "contasol.exe")).Error!.Codigo);
        var sinGeneral = UbicacionContaSol.Comprobar(Instalacion(conGeneral: false));
        Assert.Equal("ContaSol.SinGeneral", sinGeneral.Error!.Codigo);
        Assert.False(string.IsNullOrWhiteSpace(sinGeneral.Error.AccionCorrectora));
    }

    [Fact]
    public void SinCarpetaCsTambienAvisa()
    {
        Assert.Equal("ContaSol.SinCarpetaCS", UbicacionContaSol.Comprobar(Instalacion(conCs: false)).Error!.Codigo);
    }

    [Fact]
    public void JuntaLasEmpresasDeFEmpConSusBdYDejaAlFinalLasQueNoTienen()
    {
        Instalacion(true, true, "0022025.accdb", "0022026.accdb", "0012024.accdb", "9992021.accdb", "CONTASOL.accdb", "0022026.laccdb");
        var ficheros = ExploradorContaSol.ListarFicheros(Path.Combine(_carpeta, "CONTASOL", "Datos", "CS"));
        Assert.Equal(4, ficheros.Count);

        var empresas = ExploradorContaSol.Agrupar([("002", "Sociedad principal", "B00000002"), ("001", "Antigua", ""), ("004", "Sin BD", "B4")], ficheros);
        Assert.Equal(["001", "002", "999", "004"], empresas.Select(e => e.Codigo));
        Assert.Equal([2025, 2026], empresas[1].Ejercicios.Select(e => e.Ejercicio));
        Assert.False(empresas[2].EnGeneral);
        Assert.False(empresas[3].Importable);
    }

    private static FicheroEjercicioContaSol Fichero(DateTime modificado) => new("002", 2026, @"C:\x\0022026.accdb", modificado, 1);

    private static ImportacionRegistrada Importacion(string estado, DateTime inicio, string huella = "AAA", string version = ImportadorContaSol.VersionImportador) =>
        new(1, "002", 2026, version, estado, inicio, inicio.AddMinutes(1), huella, 10, 0, 0, 0);

    [Fact]
    public void LaSituacionSaleDeLaUltimaImportacion()
    {
        var antes = new DateTime(2026, 11, 1);
        var despues = new DateTime(2026, 11, 20);
        string Nunca(string _) => throw new InvalidOperationException("No hacía falta la huella.");

        Assert.Equal(SituacionEjercicioContaSol.SinImportar, ExploradorContaSol.Situacion(Fichero(antes), null, Nunca));
        Assert.Equal(SituacionEjercicioContaSol.Importado, ExploradorContaSol.Situacion(Fichero(antes), Importacion(EstadosImportacion.Completada, despues), Nunca));
        Assert.Equal(SituacionEjercicioContaSol.ImportadoConIncidencias, ExploradorContaSol.Situacion(Fichero(antes), Importacion(EstadosImportacion.ConIncidencias, despues), Nunca));
        Assert.Equal(SituacionEjercicioContaSol.Fallida, ExploradorContaSol.Situacion(Fichero(antes), Importacion(EstadosImportacion.Fallida, despues), Nunca));
        Assert.Equal(SituacionEjercicioContaSol.Interrumpida, ExploradorContaSol.Situacion(Fichero(antes), Importacion(EstadosImportacion.Cancelada, despues), Nunca));
        Assert.Equal(SituacionEjercicioContaSol.OtraVersion, ExploradorContaSol.Situacion(Fichero(antes), Importacion(EstadosImportacion.Completada, despues, version: "1"), Nunca));
    }

    [Fact]
    public void CambiadoEnContaSolSoloSiLaBdEsPosteriorYSuHuellaYaNoEsLaImportada()
    {
        var importacion = Importacion(EstadosImportacion.Completada, new DateTime(2026, 11, 1));
        var posterior = Fichero(new DateTime(2026, 11, 20));
        // ContaSol abrió la BD sin cambiar nada: misma huella, sigue importado.
        Assert.Equal(SituacionEjercicioContaSol.Importado, ExploradorContaSol.Situacion(posterior, importacion, _ => "aaa"));
        Assert.Equal(SituacionEjercicioContaSol.CambiadoEnContaSol, ExploradorContaSol.Situacion(posterior, importacion, _ => "BBB"));
    }

    [Fact]
    public void ElCifDistintoBloqueaYElVacioNo()
    {
        Assert.True(new DestinoEmpresa("002", "Sociedad", "B00000002").Choca("B99999999"));
        Assert.False(new DestinoEmpresa("002", "Sociedad", "B00000002").Choca("b-0000000 2"));
        Assert.False(new DestinoEmpresa("002", "Sociedad", null).Choca("B99999999"));
        Assert.False(new DestinoEmpresa("002", null, null).Choca("B99999999"));
    }
}
