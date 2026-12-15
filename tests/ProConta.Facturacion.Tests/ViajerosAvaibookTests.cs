using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Parte de viajeros de Avaibook sin BD (facturacion/reservas 2026-12-14 09:38): lectura del Excel, identificación del titular,
/// cruce por nombre, menores y tipo de la factura al huésped. Datos inventados.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class ViajerosAvaibookTests
{
    private static readonly string[] Cabecera =
        ["Id", "Entrada", "Salida", "Nombre", "1º apellido", "2º apellido", "Fecha nacimiento", "Documento", "Documento español", "Soporte documento",
         "Documento extranjero", "Parentesco", "Teléfono", "Provincia", "Código municipio", "Municipio", "País", "Código postal"];

    private static string?[] Fila(string id, string entrada, string salida, string nombre, string ap1, string? ap2, string? nacimiento, string? esp, string? ext, string? pais,
        string? municipio = null, string? cp = null) =>
        [id, entrada, salida, nombre, ap1, ap2, nacimiento, null, esp, null, ext, null, null, null, null, municipio, pais, cp];

    private static IReadOnlyList<IReadOnlyList<string?>> Filas() =>
    [
        Cabecera,
        Fila("A1B2C3D4E5", "05/01/2026", "09/01/2026", "Ana", "Inventada", "Pérez", "19800312", "12345678Z", null, "ESP", "Castelldefels", "08860"),
        Fila("A1B2C3D4E5", "05/01/2026", "09/01/2026", "Leo", "Inventado", null, "20120110", null, null, null),
        Fila("A1B2C3D4E5", "05/01/2026", "09/01/2026", "Mia", "Inventada", null, "20090106", null, null, null),
        Fila("F6F6F6F6F6", "10/02/2026", "12/02/2026", "John", "Fictitious", null, "19750101", null, "X1234567", "GBR"),
        Fila("0000000000", "", "12/02/2026", "Sin", "Fecha", null, null, null, null, null),
    ];

    [Fact]
    public void LeeElParteYAgrupaLosViajerosPorReserva()
    {
        var parte = ParteViajerosAvaibook.Leer(Filas());
        Assert.Equal(2, parte.Count);
        var r = parte[0];
        Assert.Equal("A1B2C3D4E5", r.IdAvaibook);
        Assert.Equal(new DateTime(2026, 1, 5), r.Entrada);
        Assert.Equal(new DateTime(2026, 1, 9), r.Salida);
        Assert.Equal(3, r.Viajeros.Count);
        Assert.Equal("Ana Inventada Pérez", r.Viajeros[0].NombreCompleto);
        Assert.Equal(new DateTime(1980, 3, 12), r.Viajeros[0].Nacimiento);
        Assert.Equal("Castelldefels", r.Viajeros[0].Municipio);
        // Menores de 17 el día de entrada: Leo (13) y Mia, que cumple 17 el 06/01, todavía no.
        Assert.Equal(2, r.Menores());
        Assert.Single(parte[1].Viajeros);
    }

    [Fact]
    public void UnFicheroSinLasColumnasDelParteSeRechazaDiciendoCualesFaltan()
    {
        var ex = Assert.Throws<FormatException>(() => ParteViajerosAvaibook.Leer([["Id", "Entrada", "Salida", "Adultos", "Niños"]]));
        Assert.Contains("Documento extranjero", ex.Message);
        Assert.False(ParteViajerosAvaibook.EsParte(["Id", "Entrada", "Salida", "Adultos"]));
        Assert.True(ParteViajerosAvaibook.EsParte(Cabecera));
    }

    [Fact]
    public void LeeElExcelComoLoDescargaAvaibook()
    {
        using var flujo = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(flujo, SpreadsheetDocumentType.Workbook))
        {
            var libro = doc.AddWorkbookPart();
            libro.Workbook = new Workbook();
            var hoja = libro.AddNewPart<WorksheetPart>();
            var datos = new SheetData();
            uint n = 0;
            foreach (var fila in Filas())
            {
                var row = new Row { RowIndex = ++n };
                for (var i = 0; i < fila.Count; i++)
                {
                    if (fila[i] is null) continue;
                    var referencia = $"{(char)('A' + i)}{n}";
                    // Como el fichero real: la fecha de nacimiento es un número y los textos van en línea.
                    row.Append(i == 6 && n > 1
                        ? new Cell { CellReference = referencia, CellValue = new CellValue(fila[i]!), DataType = CellValues.Number }
                        : new Cell { CellReference = referencia, InlineString = new InlineString(new Text(fila[i]!)), DataType = CellValues.InlineString });
                }
                datos.Append(row);
            }
            hoja.Worksheet = new Worksheet(datos);
            libro.Workbook.AppendChild(new Sheets(new Sheet { Id = libro.GetIdOfPart(hoja), SheetId = 1, Name = "Mossos" }));
        }
        flujo.Position = 0;
        var parte = ParteViajerosAvaibook.LeerExcel(flujo);
        Assert.Equal(2, parte.Count);
        Assert.Equal(3, parte[0].Viajeros.Count);
        Assert.Null(parte[0].Viajeros[1].DocumentoEspanol);
        Assert.Equal(new DateTime(2012, 1, 10), parte[0].Viajeros[1].Nacimiento);
    }

    [Theory]
    [InlineData("12345678Z", null, "ESP", "12345678Z", "NIF", "ESP")]
    [InlineData("x1234567l", null, null, "X1234567L", "NIE", "ESP")]
    [InlineData(null, "AB 123456", "FRA", "AB123456", "PASAPORTE", "FRA")]
    [InlineData("12345678A", "P998877", "DEU", "P998877", "PASAPORTE", "DEU")]
    [InlineData("A1234567", null, "AND", "A1234567", "PASAPORTE", "AND")]
    public void IdentificaElDocumentoDelViajero(string? esp, string? ext, string? pais, string documento, string tipo, string? paisEsperado)
    {
        var id = new ViajeroAvaibook("Ana", "Inventada", null, null, esp, ext, pais, null, null).Identificacion();
        Assert.NotNull(id);
        Assert.Equal((documento, tipo, paisEsperado), (id!.Documento, id.Tipo, id.Pais));
    }

    [Theory]
    [InlineData("12345678A", "ESP")]
    [InlineData("12345678A", null)]
    [InlineData(null, "FRA")]
    public void UnDniMalEscritoOUnViajeroSinDocumentoNoSeUsa(string? esp, string? pais) =>
        Assert.Null(new ViajeroAvaibook("Ana", "Inventada", null, null, esp, null, pais, null, null).Identificacion());

    [Fact]
    public void ElTitularEsElViajeroQueCompartePorLoMenosDosPalabrasDeSuNombre()
    {
        var viajeros = ParteViajerosAvaibook.Leer(Filas())[0].Viajeros;
        Assert.Equal("Ana", ServicioVentas.TitularEnParte("ANA INVENTADA", viajeros)?.Nombre);
        Assert.Equal("Ana", ServicioVentas.TitularEnParte("Ána  Pérez", viajeros)?.Nombre);
        // Solo el apellido casa con dos viajeros, y con una sola palabra no se identifica a nadie.
        Assert.Null(ServicioVentas.TitularEnParte("Inventada", viajeros));
        Assert.Null(ServicioVentas.TitularEnParte("Otra Persona", viajeros));
        // Con la reserva ya identificada por su código basta una palabra, si solo la comparte un viajero.
        Assert.Equal("Ana", ServicioVentas.TitularEnParte("Ana Gómez", viajeros, 1)?.Nombre);
        Assert.Null(ServicioVentas.TitularEnParte("Inventada", viajeros, 1));
    }

    [Theory]
    [InlineData(false, 900, "F2")]
    [InlineData(true, 900, "F1")]
    [InlineData(true, 400, "F2")]
    [InlineData(true, 400.01, "F1")]
    [InlineData(false, 100, "F2")]
    public void LaFacturaAlHuespedEsCompletaSoloConDocumentoYMasDe400Euros(bool conDocumento, double total, string tipo) =>
        Assert.Equal(tipo, ServicioVentas.TipoFacturaHuesped(conDocumento, (decimal)total));
}
