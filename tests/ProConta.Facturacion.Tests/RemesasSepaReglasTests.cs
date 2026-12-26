using System.Globalization;
using System.Xml.Linq;
using System.Xml.Schema;
using ProConta.Facturacion.RemesasSepa;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.Tests;

/// <summary>Reglas de las remesas SEPA y su fichero pain.008.001.08 (facturacion/remesas-sepa), sin BD y con datos inventados.</summary>
[Trait("Area", "Facturacion")]
public sealed class RemesasSepaReglasTests
{
    private const string IbanA = "ES9121000418450200051332";
    private const string IbanB = "ES7921000813610123456789";

    private static MandatoSepaGuardado Mandato(int cliente, string iban = IbanA, DateTime? firma = null, DateTime? ultimo = null, string origen = ValoresMandatoSepa.Firmado) =>
        new(cliente, "T01", cliente, $"430000{cliente}", firma ?? new DateTime(2025, 1, 10), origen, iban, ValoresMandatoSepa.Periodico, ValoresMandatoSepa.Activo, ultimo);

    private static FacturaSepa Factura(int id, int cliente, decimal importe, int? dia = 5, string? iban = IbanA, int intento = 1, DateTime? fecha = null) =>
        new(id, $"S{id:0000}", fecha ?? new DateTime(2026, 12, 1), importe, dia, cliente, $"Cliente ficticio {cliente}", $"430000{cliente}", iban, intento);

    [Theory]
    [InlineData("2026-12-01", 5, "2026-12-05")]
    [InlineData("2026-12-10", 5, "2027-01-05")]
    [InlineData("2026-01-31", 31, "2026-01-31")]
    [InlineData("2026-02-15", 31, "2026-02-28")]
    [InlineData("2026-12-10", null, "2026-12-10")]
    public void El_dia_de_cargo_es_el_primero_con_su_dia_de_pago(string fecha, int? dia, string esperado) =>
        Assert.Equal(DateTime.Parse(esperado, CultureInfo.InvariantCulture), ReglasRemesasSepa.Vencimiento(DateTime.Parse(fecha, CultureInfo.InvariantCulture), dia));

    [Fact]
    public void El_deudor_es_el_titular_de_la_cuenta_si_lo_hay_y_cabe_en_70()
    {
        Assert.Equal("Cliente ficticio 1", ReglasRemesasSepa.NombreDeudor(Factura(1, 1, 10m)));
        Assert.Equal("Titular Inventada", ReglasRemesasSepa.NombreDeudor(Factura(1, 1, 10m) with { Titular = " Titular Inventada " }));
        Assert.Equal(70, ReglasRemesasSepa.NombreDeudor(Factura(1, 1, 10m) with { Titular = new string('A', 90) }).Length);
    }

    [Fact]
    public void Los_festivos_target_y_los_fines_de_semana_no_son_habiles()
    {
        Assert.Equal(new DateTime(2026, 4, 5), ReglasRemesasSepa.DomingoDePascua(2026));
        Assert.False(ReglasRemesasSepa.EsDiaHabil(new DateTime(2026, 4, 3)));   // Viernes Santo
        Assert.False(ReglasRemesasSepa.EsDiaHabil(new DateTime(2026, 4, 6)));   // Lunes de Pascua
        Assert.False(ReglasRemesasSepa.EsDiaHabil(new DateTime(2026, 12, 25)));
        Assert.False(ReglasRemesasSepa.EsDiaHabil(new DateTime(2026, 12, 12)));  // sábado
        Assert.True(ReglasRemesasSepa.EsDiaHabil(new DateTime(2026, 12, 14)));
    }

    [Fact]
    public void La_fecha_de_cargo_necesita_un_dia_habil_de_margen()
    {
        var viernes = new DateTime(2026, 12, 11, 10, 0, 0);
        Assert.Equal("Remesa.DiaNoHabil", ReglasRemesasSepa.ComprobarFechaCargo(new DateTime(2026, 12, 12), viernes).Error?.Codigo);
        Assert.Equal("Remesa.SinPlazo", ReglasRemesasSepa.ComprobarFechaCargo(new DateTime(2026, 12, 11), viernes).Error?.Codigo);
        var justo = ReglasRemesasSepa.ComprobarFechaCargo(new DateTime(2026, 12, 14), viernes);
        Assert.True(justo.Valida);
        Assert.Contains("súbela hoy", justo.Texto, StringComparison.Ordinal);
        Assert.True(ReglasRemesasSepa.ComprobarFechaCargo(new DateTime(2026, 12, 16), viernes).Valida);
        Assert.Equal(new DateTime(2026, 12, 15), ReglasRemesasSepa.FechaCargoPropuesta(viernes));
    }

    [Fact]
    public void Propone_las_pendientes_y_dice_por_que_no_se_puede_girar_una()
    {
        var hoy = new DateTime(2026, 12, 15);
        var mandatos = new Dictionary<int, MandatoSepaGuardado>
        {
            [1] = Mandato(1),
            [2] = Mandato(2, firma: new DateTime(2020, 1, 1), ultimo: new DateTime(2022, 1, 1)),   // caducado
            [3] = Mandato(3, iban: IbanB),                                                       // IBAN cambiado
            [4] = Mandato(4) with { FechaFirma = null, OrigenFechaFirma = null },               // sin firma
        };
        var facturas = new[]
        {
            Factura(1, 1, 100m), Factura(2, 2, 200m), Factura(3, 3, 300m), Factura(4, 4, 400m), Factura(5, 5, 500m),
            Factura(6, 1, 600m, dia: 28),                                                       // vence después de «hasta»
            Factura(7, 1, 700m, intento: 2, fecha: new DateTime(2026, 6, 1)),                   // devuelta: sale siempre
            Factura(8, 1, 800m) with { EnOtraRemesa = "REM-2026-001" },                          // ya en otra remesa
        };
        var c = ReglasRemesasSepa.Proponer(facturas, mandatos, hoy, new DateTime(2026, 12, 20)).ToDictionary(x => x.Factura.IdFactura);
        Assert.Equal([1, 2, 3, 4, 5, 7], c.Keys.Order());
        Assert.True(c[1].Marcada && c[1].Girable);
        Assert.Contains("caducado", c[2].Bloqueo, StringComparison.OrdinalIgnoreCase);
        Assert.True(c[3].Girable);
        Assert.True(c[3].IbanCambiado);
        Assert.Contains("marca de modificación", c[3].Aviso, StringComparison.Ordinal);
        Assert.Contains("fecha de firma", c[4].Bloqueo, StringComparison.Ordinal);
        Assert.Contains("no tiene mandato", c[5].Bloqueo, StringComparison.Ordinal);
        Assert.False(c[5].Marcada);
        Assert.Contains("Reintento: intento 2", c[7].Aviso, StringComparison.Ordinal);
    }

    [Fact]
    public void Numero_e_identificador_de_la_remesa()
    {
        Assert.Equal("REM-2026-014", ReglasRemesasSepa.Numero(2026, 14));
        Assert.Equal(14, ReglasRemesasSepa.Secuencia("REM-2026-014", 2026));
        Assert.Null(ReglasRemesasSepa.Secuencia("REM-2025-014", 2026));
        Assert.Equal("T01-REM-2026-014-0003", ReglasRemesasSepa.IdentificadorRecibo("T01", "REM-2026-014", 3));
    }

    private static RemesaFichero Remesa() => new("REM-2026-014", "REM-2026-014-20261211100000", new DateTime(2026, 12, 11, 10, 0, 0), new DateTime(2026, 12, 15),
        new AcreedorRemesa("Sociedad Ficticia, S.L.", "B12345678", "", "Calle Inventada 1", "28001", "Madrid", IbanA),
        [
            new ReciboFichero("T01-REM-2026-014-0001", 121.50m, "S0001", "Cliente Uno Ñandú, S.L.", "4300001", new DateTime(2025, 1, 10), IbanA, null),
            new ReciboFichero("T01-REM-2026-014-0002", 300.00m, "S0002", "Cliente Dos", "4300002", new DateTime(2024, 3, 1), IbanB, IbanA),
        ]);

    [Fact]
    public void El_fichero_lleva_cada_recibo_con_su_mandato_iban_y_factura_y_suma_el_total()
    {
        var doc = FicheroPain008.Documento(Remesa());
        XNamespace ns = FicheroPain008.EspacioNombres;
        Assert.Equal(ns + "Document", doc.Root!.Name);
        var cabecera = doc.Root.Element(ns + "CstmrDrctDbtInitn")!.Element(ns + "GrpHdr")!;
        Assert.Equal("2", cabecera.Element(ns + "NbOfTxs")!.Value);
        Assert.Equal("421.50", cabecera.Element(ns + "CtrlSum")!.Value);
        var pago = doc.Descendants(ns + "PmtInf").Single();
        Assert.Equal("2026-12-15", pago.Element(ns + "ReqdColltnDt")!.Value);
        Assert.Equal("RCUR", pago.Descendants(ns + "SeqTp").Single().Value);
        Assert.Equal(MandatoSepa.IdentificadorAcreedor("B12345678"), pago.Element(ns + "CdtrSchmeId")!.Descendants(ns + "Id").Last().Value);
        var recibos = pago.Elements(ns + "DrctDbtTxInf").ToList();
        Assert.Equal(421.50m, recibos.Sum(r => decimal.Parse(r.Element(ns + "InstdAmt")!.Value, CultureInfo.InvariantCulture)));
        Assert.All(recibos, r =>
        {
            Assert.NotEmpty(r.Descendants(ns + "MndtId").Single().Value);
            Assert.NotEmpty(r.Element(ns + "DbtrAcct")!.Descendants(ns + "IBAN").Single().Value);
            Assert.StartsWith("Factura S000", r.Descendants(ns + "Ustrd").Single().Value, StringComparison.Ordinal);
        });
        Assert.Equal("false", recibos[0].Descendants(ns + "AmdmntInd").Single().Value);
        Assert.Equal("true", recibos[1].Descendants(ns + "AmdmntInd").Single().Value);
        Assert.Equal(IbanA, recibos[1].Descendants(ns + "OrgnlDbtrAcct").Descendants(ns + "IBAN").Single().Value);
        Assert.Equal("Cliente Uno Ñandu, S.L.", recibos[0].Element(ns + "Dbtr")!.Element(ns + "Nm")!.Value);
    }

    /// <summary>Errores del fichero contra el esquema oficial ISO 20022 pain.008.001.08 (tests/ProConta.Facturacion.Tests/Esquemas).</summary>
    internal static IReadOnlyList<string> ErroresEsquema(byte[] fichero)
    {
        var esquemas = new XmlSchemaSet();
        esquemas.Add(FicheroPain008.EspacioNombres, Path.Combine(AppContext.BaseDirectory, "Esquemas", "pain.008.001.08.xsd"));
        var errores = new List<string>();
        using var ms = new MemoryStream(fichero);
        XDocument.Load(ms).Validate(esquemas, (_, e) => errores.Add(e.Message));
        return errores;
    }

    [Fact]
    public void El_fichero_valida_contra_el_esquema_xsd()
    {
        var errores = ErroresEsquema(FicheroPain008.Bytes(Remesa()));
        Assert.True(errores.Count == 0, string.Join(" | ", errores));
        // Y el esquema de verdad se aplica: un importe sin decimales válidos no pasa.
        var mal = FicheroPain008.Documento(Remesa());
        mal.Descendants(XName.Get("InstdAmt", FicheroPain008.EspacioNombres)).First().Value = "12,5";
        using var ms = new MemoryStream();
        mal.Save(ms);
        Assert.NotEmpty(ErroresEsquema(ms.ToArray()));
    }

    [Theory]
    [InlineData("Señora Pérez & Hijos", "Señora Perez Hijos")]
    [InlineData("Ação €uro", "Açao uro")]
    public void El_texto_queda_en_el_juego_de_caracteres_sepa(string entrada, string esperado) =>
        Assert.Equal(esperado, FicheroPain008.Texto(entrada, 70));
}
