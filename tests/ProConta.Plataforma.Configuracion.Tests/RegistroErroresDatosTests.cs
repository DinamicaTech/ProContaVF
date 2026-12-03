using ProConta.Datos.Persistencia;
using ProConta.Datos.Persistencia.Access;
using ProConta.Plataforma.Configuracion;
using ProConta.Pruebas.Access;

namespace ProConta.Plataforma.Configuracion.Tests;

/// <summary>
/// Los errores de la BD que el traductor no sabe explicar quedan en el registro de errores con su SQL, y los traducidos no
/// (plataforma/registro-errores 2026-12-03; usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida).
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Configuracion")]
public sealed class RegistroErroresDatosTests : IDisposable
{
    private readonly string _carpeta = BdPruebas.CarpetaTemporal();

    public void Dispose()
    {
        try { Directory.Delete(_carpeta, recursive: true); }
        catch (IOException) { }
    }

    [Fact]
    public async Task El_error_de_BD_sin_traducir_se_guarda_con_su_SQL_y_el_aviso_no_cambia()
    {
        var bdRuta = Path.Combine(_carpeta, "registro.accdb");
        BdPruebas.CrearBdVacia(bdRuta);
        IBaseDatos bd = new BaseDatosAccess(bdRuta);
        await bd.EjecutarAsync(s => s.EjecutarAsync("CREATE TABLE Notas (Id COUNTER CONSTRAINT PK_Notas PRIMARY KEY, Texto TEXT(5) NOT NULL)"));
        var registro = new RegistroErrores(() => new ContextoError("ProContaVF", "prueba", Pantalla: "Facturas"), Path.Combine(_carpeta, "errores"),
            () => new DateTime(2026, 12, 3, 9, 0, 0));

        using (registro.EscucharErroresDatos())
        {
            var ex = await Assert.ThrowsAnyAsync<ExcepcionDatos>(() => bd.EjecutarAsync(s => s.EjecutarAsync("SELEC Texto FROM Notas")));
            // El operador sigue viendo el aviso del traductor, no «Algo ha fallado».
            Assert.Equal("Datos.Fallo", ex.Error.Codigo);
            Assert.Equal("La base de datos ha devuelto un error que no sé explicar.", ex.Error.Mensaje);

            var texto = File.ReadAllText(registro.RutaActual);
            Assert.Contains("==== 2026-12-03 09:00:00 · ProContaVF · " + RegistroErrores.TipoErrorDatos, texto);
            Assert.Contains("Pantalla: Facturas", texto);
            Assert.Contains("Error: ACE 3000", texto);
            Assert.Contains("SQL: SELEC Texto FROM Notas", texto);
            Assert.Single(registro.Leer(out _));

            // Un error traducido (falta un dato obligatorio) no va al registro.
            await Assert.ThrowsAsync<DatoRechazadoException>(() => bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO Notas (Texto) VALUES (?)", (object?)null)));
            Assert.Single(registro.Leer(out _));
        }

        // Al soltar la suscripción deja de escuchar.
        await Assert.ThrowsAnyAsync<ExcepcionDatos>(() => bd.EjecutarAsync(s => s.EjecutarAsync("SELEC Texto FROM Notas")));
        Assert.Single(registro.Leer(out _));
    }
}
