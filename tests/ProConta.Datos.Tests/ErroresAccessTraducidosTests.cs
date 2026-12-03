using ProConta.Datos.Persistencia;
using ProConta.Datos.Persistencia.Access;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

/// <summary>
/// El traductor de errores de Access con errores reales de ACE, provocados contra una accdb vacía con una tabla propia
/// (usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida): cada error dice qué dato falla, por qué y qué hacer.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class ErroresAccessTraducidosTests : IDisposable
{
    private readonly string _carpeta = BdPruebas.CarpetaTemporal();
    private readonly IBaseDatos _bd;

    public ErroresAccessTraducidosTests()
    {
        var ruta = Path.Combine(_carpeta, "errores.accdb");
        BdPruebas.CrearBdVacia(ruta);
        // Propiedades que solo se fijan con DAO: obligatorio, sin cadena vacía y reglas de validación de campo y de tabla.
        dynamic motor = Activator.CreateInstance(Type.GetTypeFromProgID("DAO.DBEngine.120")!)!;
        dynamic bd = motor.OpenDatabase(ruta);
        try
        {
            bd.Execute("CREATE TABLE FacturasPrueba (Id COUNTER CONSTRAINT PK_FacturasPrueba PRIMARY KEY, DescripcionGeneral TEXT(10) NOT NULL, " +
                "NotasInternas TEXT(10), Unidades SHORT, Positivo LONG, Fecha DATETIME)");
            dynamic tabla = bd.TableDefs["FacturasPrueba"];
            tabla.Fields["DescripcionGeneral"].AllowZeroLength = false;
            tabla.Fields["NotasInternas"].AllowZeroLength = false;
            tabla.Fields["Positivo"].ValidationRule = ">0";
            tabla.ValidationRule = "[Unidades] Is Null Or [Unidades]<100";
            bd.Close();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(bd);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(motor);
        }
        _bd = new BaseDatosAccess(ruta);
    }

    public void Dispose()
    {
        try { Directory.Delete(_carpeta, recursive: true); }
        catch (IOException) { }
    }

    private async Task<ExcepcionDatos> FallaAsync(string sql, params object?[] parametros) =>
        await Assert.ThrowsAnyAsync<ExcepcionDatos>(() => _bd.EjecutarAsync(s => s.EjecutarAsync(sql, parametros)));

    private static void TieneQueHacer(ExcepcionDatos ex)
    {
        Assert.False(string.IsNullOrWhiteSpace(ex.Error.Causa));
        Assert.False(string.IsNullOrWhiteSpace(ex.Error.AccionCorrectora));
        Assert.Contains("ACE ", ex.Error.DetalleTecnico);
    }

    [Fact]
    public async Task CampoObligatorioVacioNombraElCampo()
    {
        var ex = await FallaAsync("INSERT INTO FacturasPrueba (NotasInternas) VALUES (?)", "x");
        Assert.IsType<DatoRechazadoException>(ex);
        Assert.Equal("Datos.Obligatorio", ex.Error.Codigo);
        Assert.Equal("No puedo guardar porque falta un dato obligatorio: «Descripción general» (FacturasPrueba).", ex.Error.Mensaje);
        Assert.StartsWith("Rellena «Descripción general» y vuelve a guardar.", ex.Error.AccionCorrectora);
        Assert.Equal("Tabla FacturasPrueba, campo DescripcionGeneral", ex.Error.RegistroAfectado);
        Assert.Contains("ACE 3314", ex.Error.DetalleTecnico);
        TieneQueHacer(ex);
    }

    [Fact]
    public async Task CadenaVaciaNombraElCampo()
    {
        var ex = await FallaAsync("INSERT INTO FacturasPrueba (DescripcionGeneral) VALUES (?)", "");
        Assert.Equal("Datos.TextoVacio", ex.Error.Codigo);
        Assert.Contains("«Descripción general» (FacturasPrueba)", ex.Error.Mensaje);
        Assert.Contains("ACE 3315", ex.Error.DetalleTecnico);
        TieneQueHacer(ex);
    }

    [Fact]
    public async Task TextoDemasiadoLargoDiceCuantoCabe()
    {
        var ex = await FallaAsync("INSERT INTO FacturasPrueba (DescripcionGeneral, NotasInternas) VALUES (?, ?)", "corta", "una nota demasiado larga");
        Assert.Equal("Datos.DemasiadoLargo", ex.Error.Codigo);
        Assert.Equal("No puedo guardar porque el texto de «Notas internas» (FacturasPrueba) es demasiado largo: tiene 24 caracteres y caben 10.", ex.Error.Mensaje);
        Assert.Equal("Acorta «Notas internas» a 10 caracteres como mucho y vuelve a guardar.", ex.Error.AccionCorrectora);
        Assert.Contains("ACE 3163", ex.Error.DetalleTecnico);
        TieneQueHacer(ex);
    }

    [Fact]
    public async Task TextoDemasiadoLargoEnUnUpdateTambienNombraElCampo()
    {
        await _bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO FacturasPrueba (DescripcionGeneral) VALUES (?)", "a"));
        var ex = await FallaAsync("UPDATE FacturasPrueba SET Unidades = ?, DescripcionGeneral = ? WHERE Id > ?", (short)1, "demasiado larga", 0);
        Assert.Contains("«Descripción general» (FacturasPrueba)", ex.Error.Mensaje);
        Assert.Contains("tiene 15 caracteres y caben 10", ex.Error.Mensaje);
    }

    [Fact]
    public async Task ReglaDeValidacionDelCampoDiceLaRegla()
    {
        var ex = await FallaAsync("INSERT INTO FacturasPrueba (DescripcionGeneral, Positivo) VALUES (?, ?)", "a", -1);
        Assert.Equal("Datos.ReglaValidacion", ex.Error.Codigo);
        Assert.Contains("«Positivo» (FacturasPrueba)", ex.Error.Mensaje);
        Assert.Equal("La regla que debe cumplir es >0.", ex.Error.Causa);
        Assert.Contains("ACE 3316", ex.Error.DetalleTecnico);
        TieneQueHacer(ex);
    }

    [Fact]
    public async Task ReglaDeValidacionDeLaTablaNombraLaTabla()
    {
        var ex = await FallaAsync("INSERT INTO FacturasPrueba (DescripcionGeneral, Unidades) VALUES (?, ?)", "a", (short)200);
        Assert.Equal("Datos.ReglaValidacion", ex.Error.Codigo);
        Assert.Contains("de FacturasPrueba", ex.Error.Mensaje);
        Assert.Contains("[Unidades] Is Null Or [Unidades]<100", ex.Error.Causa);
        TieneQueHacer(ex);
    }

    [Fact]
    public async Task TipoNoValido()
    {
        var ex = await FallaAsync("INSERT INTO FacturasPrueba (DescripcionGeneral, Fecha) VALUES (?, ?)", "a", "no es una fecha");
        Assert.Equal("Datos.TipoNoValido", ex.Error.Codigo);
        Assert.Contains("FacturasPrueba", ex.Error.Mensaje);
        Assert.Contains("ACE 3464", ex.Error.DetalleTecnico);
        TieneQueHacer(ex);
    }

    [Fact]
    public async Task NumeroDemasiadoGrande()
    {
        var ex = await FallaAsync("INSERT INTO FacturasPrueba (DescripcionGeneral, Unidades) VALUES ('a', 70000)");
        Assert.Equal("Datos.Desbordamiento", ex.Error.Codigo);
        Assert.Contains("FacturasPrueba", ex.Error.Mensaje);
        Assert.Contains("ACE 3072", ex.Error.DetalleTecnico);
        TieneQueHacer(ex);
    }

    [Fact]
    public async Task ElErrorQueNoSeSabeTraducirEnsenaElTextoDeAccessEnLaCausaYSeAvisa()
    {
        var avisados = new List<ExcepcionDatos>();
        void Anotar(ExcepcionDatos e) => avisados.Add(e);
        ErroresDatosSinTraducir.Ocurrido += Anotar;
        try
        {
            var ex = await FallaAsync("SELEC * FROM FacturasPrueba");
            Assert.Equal(TraductorErroresAccess.CodigoSinTraducir, ex.Error.Codigo);
            Assert.StartsWith("Access ha respondido: «", ex.Error.Causa);
            Assert.Contains("registro de errores", ex.Error.AccionCorrectora);
            Assert.Contains("SQL: SELEC * FROM FacturasPrueba", ex.Error.DetalleTecnico);
            Assert.Contains(avisados, a => ReferenceEquals(a, ex));

            // Los errores traducidos no se avisan.
            avisados.Clear();
            await FallaAsync("INSERT INTO FacturasPrueba (NotasInternas) VALUES (?)", "x");
            Assert.Empty(avisados);
        }
        finally
        {
            ErroresDatosSinTraducir.Ocurrido -= Anotar;
        }
    }
}

/// <summary>Las piezas del traductor que no necesitan Access: nombres legibles, textos en inglés y lectura de la SQL.</summary>
[Trait("Area", "Datos")]
public sealed class TraductorErroresTextoTests
{
    [Theory]
    [InlineData("DescripcionGeneral", "Descripción general")]
    [InlineData("IdCliente", "Cliente")]
    [InlineData("NIFCliente", "NIF cliente")]
    [InlineData("RazonSocial", "Razón social")]
    [InlineData("Descripcion", "Descripción")]
    [InlineData("CodigoPostalCliente", "Código postal cliente")]
    [InlineData("Linea2", "Línea 2")]
    [InlineData("Id", "Id")]
    public void NombreLegibleDeUnCampo(string campo, string legible) => Assert.Equal(legible, NombresLegibles.Campo(campo));

    [Theory]
    [InlineData(3314, "You must enter a value in the 'Facturas.Descripcion' field.", "Datos.Obligatorio")]
    [InlineData(3315, "Field 'Facturas.Descripcion' cannot be a zero-length string.", "Datos.TextoVacio")]
    [InlineData(3316, "One or more values are prohibited by the validation rule '>0' set for 'Facturas.Descripcion'. Enter a value that the expression for this field can accept.", "Datos.ReglaValidacion")]
    public void TextosEnInglesTambienNombranElCampo(int codigo, string texto, string esperado)
    {
        var ex = TraductorErroresAccess.Traducir(codigo, texto, new InvalidOperationException(), "c:\\bd.accdb", "INSERT INTO Facturas (Descripcion) VALUES (?)");
        Assert.Equal(esperado, ex.Error.Codigo);
        Assert.Contains("«Descripción» (Facturas)", ex.Error.Mensaje);
    }

    [Fact]
    public void ColumnasDeLosParametrosDeUnInsertYDeUnUpdate()
    {
        var (t1, c1) = TraductorErroresAccess.ColumnasDeParametros("INSERT INTO [Facturas] (A, B, C, D) VALUES (?, Now(), IIf(? > 0, 1, 2), ?)");
        Assert.Equal("Facturas", t1);
        Assert.Equal(new string?[] { "A", null, "D" }, c1);
        var (t2, c2) = TraductorErroresAccess.ColumnasDeParametros("UPDATE Facturas SET A = ?, B = B + ?, [C] = ? WHERE Id = ? AND Version = ?");
        Assert.Equal("Facturas", t2);
        Assert.Equal(new string?[] { "A", null, "C" }, c2);
        Assert.Equal("Lineas", TraductorErroresAccess.TablaDeSql("SELECT x FROM Lineas WHERE y = ?"));
        Assert.Equal("Lineas", TraductorErroresAccess.TablaDeSql("DELETE FROM Lineas WHERE y = ?"));
    }
}
