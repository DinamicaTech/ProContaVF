using System.Reflection;
using System.Runtime.InteropServices;
using ProConta.Datos.Persistencia.Access;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

/// <summary>
/// Una BD con una tabla vinculada a un fichero que este equipo no alcanza (el segundo puesto no ve C:\ del primero) se sigue pudiendo abrir:
/// la estructura se lee sin la tabla rota (plataforma/configuracion/raices-documentos 2026-12-21).
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class VinculosRotosTests : IDisposable
{
    private readonly string _carpeta = BdPruebas.CarpetaTemporal();

    [Fact]
    public async Task La_estructura_se_lee_aunque_una_tabla_vinculada_apunte_a_un_fichero_que_no_existe()
    {
        // Solo falla si falta la carpeta del origen (como C:\docs\VeriFactu en otro equipo); si solo falta el fichero, ACE omite el vínculo.
        var carpetaOrigen = Directory.CreateDirectory(Path.Combine(_carpeta, "origen")).FullName;
        var origen = Path.Combine(carpetaOrigen, "origen.accdb");
        var bd = Path.Combine(_carpeta, "con-vinculo.accdb");
        BdPruebas.CrearBdVacia(origen);
        BdPruebas.CrearBdVacia(bd);
        await new BaseDatosAccess(origen).EjecutarAsync(async s => { await s.EjecutarAsync("CREATE TABLE T (Id LONG CONSTRAINT PK_T PRIMARY KEY)"); return true; });
        await new BaseDatosAccess(bd).EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("CREATE TABLE Propia (Id COUNTER CONSTRAINT PK_Propia PRIMARY KEY, Nombre TEXT(20))");
            return true;
        });
        Vincular(bd, "Rota", origen, "T");
        Directory.Delete(carpetaOrigen, recursive: true);

        var esquema = await new BaseDatosAccess(bd).EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));

        var propia = esquema.Tabla("Propia");
        Assert.NotNull(propia);
        Assert.Contains(propia!.Columnas, c => c.Nombre == "Nombre");
        Assert.Contains(propia.Indices, i => i.EsClavePrimaria);
    }

    private static void Vincular(string bd, string nombre, string origen, string tablaOrigen)
    {
        const BindingFlags Llamar = BindingFlags.InvokeMethod, Poner = BindingFlags.SetProperty, Leer = BindingFlags.GetProperty;
        var tipo = Type.GetTypeFromProgID("DAO.DBEngine.120")!;
        var motor = Activator.CreateInstance(tipo)!;
        object? db = null, definicion = null, definiciones = null;
        try
        {
            db = tipo.InvokeMember("OpenDatabase", Llamar, null, motor, [bd])!;
            definicion = db.GetType().InvokeMember("CreateTableDef", Llamar, null, db, [nombre])!;
            definicion.GetType().InvokeMember("Connect", Poner, null, definicion, [";DATABASE=" + origen]);
            definicion.GetType().InvokeMember("SourceTableName", Poner, null, definicion, [tablaOrigen]);
            definiciones = db.GetType().InvokeMember("TableDefs", Leer, null, db, null)!;
            definiciones.GetType().InvokeMember("Append", Llamar, null, definiciones, [definicion]);
            db.GetType().InvokeMember("Close", Llamar, null, db, null);
        }
        finally
        {
            foreach (var o in new[] { definiciones, definicion, db, motor }) if (o is not null) Marshal.FinalReleaseComObject(o);
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(_carpeta, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
