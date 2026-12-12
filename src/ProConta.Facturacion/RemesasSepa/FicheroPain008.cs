using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.RemesasSepa;

/// <summary>Acreedor de la remesa: la empresa, su identificador SEPA y la cuenta en que cobra.</summary>
public sealed record AcreedorRemesa(string Nombre, string Nif, string Sufijo, string Direccion, string CodigoPostal, string Poblacion, string IbanCobro)
{
    /// <summary>Identificador de acreedor SEPA (AT-02): ES + control + sufijo + NIF.</summary>
    public string Identificador => MandatoSepa.IdentificadorAcreedor(Nif, string.IsNullOrWhiteSpace(Sufijo) ? "000" : Sufijo.Trim());
}

/// <summary>Un recibo del fichero: la factura, el deudor, su mandato y su cuenta.</summary>
/// <param name="IbanAnterior">IBAN del mandato antes del cambio, si cambió: el recibo lleva la marca de modificación.</param>
public sealed record ReciboFichero(string Identificador, decimal Importe, string NumeroFactura, string Deudor, string ReferenciaMandato, DateTime FechaFirma,
    string Iban, string? IbanAnterior);

/// <summary>Remesa lista para escribir: un solo bloque de pago, con una fecha de cargo (propietario 2026-12-12, P2).</summary>
public sealed record RemesaFichero(string Numero, string IdMensaje, DateTime Creacion, DateTime FechaCargo, AcreedorRemesa Acreedor, IReadOnlyList<ReciboFichero> Recibos)
{
    public decimal Total => Recibos.Sum(r => r.Importe);
}

/// <summary>
/// Fichero de adeudos directos SEPA Core en XML ISO 20022 pain.008.001.08 (cuaderno 19, guía de la AEB), para subirlo a la banca
/// electrónica. Un bloque de pago por remesa (una fecha de cargo), secuencia RCUR (desde 2016 el primer adeudo puede ir como
/// recurrente), sin BIC (NOTPROVIDED), dirección del acreedor estructurada (población y país) y el número de factura como concepto.
/// </summary>
public static class FicheroPain008
{
    public const string EspacioNombres = "urn:iso:std:iso:20022:tech:xsd:pain.008.001.08";

    private static readonly XNamespace Ns = EspacioNombres;

    /// <summary>Documento XML de la remesa.</summary>
    public static XDocument Documento(RemesaFichero r)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Recibos.Count == 0) throw new ArgumentException("La remesa no tiene recibos.", nameof(r));
        var a = r.Acreedor;
        var total = Importe(r.Total);
        var n = r.Recibos.Count.ToString(CultureInfo.InvariantCulture);
        var pmtInf = new XElement(Ns + "PmtInf",
            new XElement(Ns + "PmtInfId", Id(r.Numero)),
            new XElement(Ns + "PmtMtd", "DD"),
            new XElement(Ns + "BtchBookg", "true"),
            new XElement(Ns + "NbOfTxs", n),
            new XElement(Ns + "CtrlSum", total),
            new XElement(Ns + "PmtTpInf",
                new XElement(Ns + "SvcLvl", new XElement(Ns + "Cd", "SEPA")),
                new XElement(Ns + "LclInstrm", new XElement(Ns + "Cd", "CORE")),
                new XElement(Ns + "SeqTp", "RCUR")),
            new XElement(Ns + "ReqdColltnDt", new XElement(Ns + "Dt", Fecha(r.FechaCargo))),
            new XElement(Ns + "Cdtr",
                new XElement(Ns + "Nm", Texto(a.Nombre, 70)),
                Direccion(a)),
            new XElement(Ns + "CdtrAcct", new XElement(Ns + "Id", new XElement(Ns + "IBAN", Iban(a.IbanCobro)))),
            SinBic("CdtrAgt"),
            new XElement(Ns + "ChrgBr", "SLEV"),
            new XElement(Ns + "CdtrSchmeId", new XElement(Ns + "Id", new XElement(Ns + "PrvtId", new XElement(Ns + "Othr",
                new XElement(Ns + "Id", a.Identificador),
                new XElement(Ns + "SchmeNm", new XElement(Ns + "Prtry", "SEPA")))))));
        foreach (var rec in r.Recibos) pmtInf.Add(Recibo(rec));
        return new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XElement(Ns + "Document",
                new XElement(Ns + "CstmrDrctDbtInitn",
                    new XElement(Ns + "GrpHdr",
                        new XElement(Ns + "MsgId", Id(r.IdMensaje)),
                        new XElement(Ns + "CreDtTm", r.Creacion.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)),
                        new XElement(Ns + "NbOfTxs", n),
                        new XElement(Ns + "CtrlSum", total),
                        new XElement(Ns + "InitgPty",
                            new XElement(Ns + "Nm", Texto(a.Nombre, 140)),
                            new XElement(Ns + "Id", new XElement(Ns + "OrgId", new XElement(Ns + "Othr", new XElement(Ns + "Id", a.Identificador)))))),
                    pmtInf)));
    }

    /// <summary>Bytes del fichero en UTF-8 sin BOM, sangrado.</summary>
    public static byte[] Bytes(RemesaFichero r)
    {
        var doc = Documento(r);
        var ajustes = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true };
        using var ms = new MemoryStream();
        using (var w = XmlWriter.Create(ms, ajustes)) doc.Save(w);
        return ms.ToArray();
    }

    /// <summary>Nombre del fichero que se propone guardar.</summary>
    public static string NombreFichero(string numeroRemesa) => $"{numeroRemesa}_pain008.xml";

    private static XElement Recibo(ReciboFichero r)
    {
        var mandato = new XElement(Ns + "MndtRltdInf",
            new XElement(Ns + "MndtId", Texto(r.ReferenciaMandato, 35)),
            new XElement(Ns + "DtOfSgntr", Fecha(r.FechaFirma)));
        if (r.IbanAnterior is { Length: > 0 } anterior)
            mandato.Add(new XElement(Ns + "AmdmntInd", "true"),
                new XElement(Ns + "AmdmntInfDtls", new XElement(Ns + "OrgnlDbtrAcct", new XElement(Ns + "Id", new XElement(Ns + "IBAN", Iban(anterior))))));
        else
            mandato.Add(new XElement(Ns + "AmdmntInd", "false"));
        return new XElement(Ns + "DrctDbtTxInf",
            new XElement(Ns + "PmtId", new XElement(Ns + "EndToEndId", Id(r.Identificador))),
            new XElement(Ns + "InstdAmt", new XAttribute("Ccy", "EUR"), Importe(r.Importe)),
            new XElement(Ns + "DrctDbtTx", mandato),
            SinBic("DbtrAgt"),
            new XElement(Ns + "Dbtr", new XElement(Ns + "Nm", Texto(r.Deudor, 70))),
            new XElement(Ns + "DbtrAcct", new XElement(Ns + "Id", new XElement(Ns + "IBAN", Iban(r.Iban)))),
            new XElement(Ns + "RmtInf", new XElement(Ns + "Ustrd", Texto($"Factura {r.NumeroFactura}", 140))));
    }

    private static XElement SinBic(string nombre) =>
        new(Ns + nombre, new XElement(Ns + "FinInstnId", new XElement(Ns + "Othr", new XElement(Ns + "Id", "NOTPROVIDED"))));

    /// <summary>Dirección del acreedor estructurada o híbrida (obligatoria desde noviembre de 2026): código postal, población, país y la calle como línea.</summary>
    private static XElement Direccion(AcreedorRemesa a)
    {
        var d = new XElement(Ns + "PstlAdr");
        if (Texto(a.CodigoPostal, 16) is { Length: > 0 } cp) d.Add(new XElement(Ns + "PstCd", cp));
        d.Add(new XElement(Ns + "TwnNm", Texto(a.Poblacion, 35)));
        d.Add(new XElement(Ns + "Ctry", "ES"));
        if (Texto(a.Direccion, 70) is { Length: > 0 } calle) d.Add(new XElement(Ns + "AdrLine", calle));
        return d;
    }

    private static string Fecha(DateTime f) => f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Importe(decimal i) => decimal.Round(i, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    private static string Iban(string iban) => new string(iban.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    /// <summary>Identificador del fichero: solo los caracteres que admite el esquema SEPA, sin «/» al principio ni al final, hasta 35.</summary>
    private static string Id(string s)
    {
        var t = Texto(s, ReglasRemesasSepa.LongitudIdentificador).Replace(' ', '-').Trim('/');
        return t.Length == 0 ? "-" : t;
    }

    /// <summary>
    /// Texto con el juego de caracteres SEPA (latín básico de la guía de la AEB, con ñ y ç): quita acentos y diéresis, cambia lo
    /// demás por espacio y corta a <paramref name="maximo"/>.
    /// </summary>
    public static string Texto(string? s, int maximo)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var res = new StringBuilder(s.Length);
        foreach (var o in s.Trim())
        {
            if (o is 'ñ' or 'Ñ' or 'ç' or 'Ç') { res.Append(o); continue; }
            var c = o.ToString().Normalize(NormalizationForm.FormD)[0];
            res.Append(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' || "/-?:().,'+ ".Contains(c, StringComparison.Ordinal) ? c : ' ');
        }
        var t = string.Join(' ', res.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return t.Length <= maximo ? t : t[..maximo].TrimEnd();
    }
}
