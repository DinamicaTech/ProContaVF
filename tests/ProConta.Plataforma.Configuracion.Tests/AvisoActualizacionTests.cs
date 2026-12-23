using System.Text;
using ProConta.Plataforma.Configuracion;

namespace ProConta.Plataforma.Configuracion.Tests;

/// <summary>Fichero de aviso y lectura del bloqueo de Access (plataforma/entrega/cierre-para-actualizar).</summary>
[Trait("Area", "Configuracion")]
public sealed class AvisoActualizacionTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ProContaVF-pruebas", $"aviso-{Guid.NewGuid():N}");
    private readonly string _programa;

    public AvisoActualizacionTests()
    {
        Directory.CreateDirectory(_carpeta);
        _programa = Directory.CreateDirectory(Path.Combine(_carpeta, "programa")).FullName;
    }

    public void Dispose()
    {
        try { Directory.Delete(_carpeta, recursive: true); } catch (IOException) { }
    }

    private string Bd => Path.Combine(_carpeta, "ProConta.accdb");

    [Fact]
    public void SinFicheroNoHayAviso() =>
        Assert.Null(AvisoActualizacion.Buscar(AvisoActualizacion.Carpetas(Bd, _programa)));

    [Fact]
    public void ElAvisoCreadoJuntoALaBdSeEncuentraYEsDeEsteProceso()
    {
        var ruta = AvisoActualizacion.Crear(_carpeta, "actualizar la base de datos");
        var hallado = AvisoActualizacion.Buscar(AvisoActualizacion.Carpetas(Bd, _programa));
        Assert.NotNull(hallado);
        Assert.Equal(ruta, hallado.Value.Ruta);
        Assert.True(hallado.Value.Aviso.EsDeEsteProceso);
        Assert.Equal("actualizar la base de datos", hallado.Value.Aviso.Motivo);
        Assert.False(hallado.Value.Aviso.EstaCaducado(DateTime.Now));
        AvisoActualizacion.Borrar(ruta);
        Assert.Null(AvisoActualizacion.Buscar(AvisoActualizacion.Carpetas(Bd, _programa)));
    }

    [Fact]
    public void ElAvisoDeInstalarJuntoAlProgramaTambienCuenta()
    {
        // Lo que escribe instalar.ps1: otro equipo, otro proceso.
        File.WriteAllText(Path.Combine(_programa, AvisoActualizacion.NombreFichero),
            "equipo=OTRO-PC\r\nusuario=Marta\r\ninicio=2026-12-21T11:40:05\r\nproceso=4321\r\nmotivo=instalar una versión nueva\r\n", new UTF8Encoding(false));
        var aviso = AvisoActualizacion.Buscar(AvisoActualizacion.Carpetas(Bd, _programa))!.Value.Aviso;
        Assert.False(aviso.EsDeEsteProceso);
        Assert.Equal(new DateTime(2026, 12, 21, 11, 40, 5), aviso.Inicio);
        Assert.Equal("desde OTRO-PC (Marta) a las 11:40", aviso.Origen);
        Assert.True(aviso.EstaCaducado(new DateTime(2026, 12, 21, 12, 10, 6)));
        Assert.False(aviso.EstaCaducado(new DateTime(2026, 12, 21, 12, 10, 0)));
    }

    [Fact]
    public void UnFicheroVacioOIlegibleSigueSiendoAviso()
    {
        var fecha = new DateTime(2026, 12, 21, 9, 0, 0);
        var aviso = AvisoActualizacion.Leer("basura sin formato", fecha);
        Assert.Equal(fecha, aviso.Inicio);
        Assert.False(aviso.EsDeEsteProceso);
        Assert.Equal("desde otro equipo a las 09:00", aviso.Origen);
    }

    [Fact]
    public void EscribirYLeerDevuelvenLoMismo()
    {
        var aviso = new AvisoActualizacion("PC", "Ronald", new DateTime(2026, 12, 21, 11, 0, 0), 77, "instalar una versión nueva");
        Assert.Equal(aviso, AvisoActualizacion.Leer(aviso.Escribir(), DateTime.MinValue));
    }

    [Fact]
    public void LasCarpetasNoSeRepitenSiElProgramaEstaJuntoALaBd()
    {
        Assert.Single(AvisoActualizacion.Carpetas(Bd, _carpeta + Path.DirectorySeparatorChar));
        Assert.Equal(2, AvisoActualizacion.Carpetas(Bd, _programa).Count);
    }

    [Fact]
    public void LosEquiposSalenDelBloqueoDeAccessSinRepetir()
    {
        static byte[] Entrada(string equipo, string usuario)
        {
            var b = new byte[64];
            Encoding.ASCII.GetBytes(equipo).CopyTo(b, 0);
            Encoding.ASCII.GetBytes(usuario).CopyTo(b, 32);
            return b;
        }
        var contenido = Entrada("PC-RONALD", "Admin").Concat(Entrada("PORTATIL", "Admin")).Concat(Entrada("pc-ronald", "Admin")).ToArray();
        Assert.Equal(["PC-RONALD", "PORTATIL"], BloqueoAccess.EquiposDe(contenido));

        File.WriteAllBytes(Path.ChangeExtension(Bd, ".laccdb"), contenido);
        Assert.Equal(2, BloqueoAccess.Equipos(Bd).Count);
    }

    [Fact]
    public void LaBdAbiertaPorOtroEstaEnUso()
    {
        File.WriteAllBytes(Bd, [1, 2, 3]);
        Assert.False(BloqueoAccess.EnUso(Bd));
        using (new FileStream(Bd, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            Assert.True(BloqueoAccess.EnUso(Bd));
        Assert.False(BloqueoAccess.EnUso(Path.Combine(_carpeta, "no-existe.accdb")));
    }

    [Fact]
    public void DiceQueProgramaDeEsteEquipoTieneLaBdSinContarseASiMismo()
    {
        var procesos = new[]
        {
            new ProcesoLocal("MSACCESS", 10, @"Access - ProConta : Base de datos- C:\docs\proconta\datos\ProConta.accdb"),
            new ProcesoLocal("ProContaVF", 20, "ProContaVF"),
            new ProcesoLocal("ProContaConector", 30, ""),
        };
        var textos = ProgramasEnEsteEquipo.Describir(procesos, @"C:\Docs\ProConta\datos\ProConta.accdb", procesoPropio: 20);
        Assert.Equal(2, textos.Count);
        Assert.StartsWith("Microsoft Access, con esta base de datos abierta", textos[0]);
        Assert.Contains("Claude Desktop", textos[1]);

        var otraBd = ProgramasEnEsteEquipo.Describir([new ProcesoLocal("MSACCESS", 10, "Access - Otra")], @"C:\x\ProConta.accdb", 1);
        Assert.Equal(["Microsoft Access (puede que con esta base de datos)"], otraBd);
    }
}
