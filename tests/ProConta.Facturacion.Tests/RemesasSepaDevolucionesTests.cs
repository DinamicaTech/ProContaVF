using System.Text;
using ProConta.Facturacion.RemesasSepa;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.Tests;

/// <summary>Recibos devueltos de las remesas SEPA (facturacion/remesas-sepa): lectura del fichero del banco y qué se propone en la remesa siguiente. Datos inventados.</summary>
[Trait("Area", "Facturacion")]
public sealed class RemesasSepaDevolucionesTests
{
    private const string IbanA = "ES9121000418450200051332";
    private const string IbanB = "ES7921000813610123456789";

    /// <summary>Informe de estado pain.002 inventado, con la forma de la guía AEB: un bloque por remesa y una operación por recibo devuelto.</summary>
    internal static byte[] Pain002(string version, params (string Id, decimal Importe, string? Motivo)[] devoluciones)
    {
        var ops = string.Concat(devoluciones.Select(d => $"""
            <TxInfAndSts>
              <OrgnlEndToEndId>{d.Id}</OrgnlEndToEndId>
              <TxSts>RJCT</TxSts>
              {(d.Motivo is null ? "" : $"<StsRsnInf><Orgtr><Id><OrgId><AnyBIC>CAIXESBBXXX</AnyBIC></OrgId></Id></Orgtr><Rsn><Cd>{d.Motivo}</Cd></Rsn></StsRsnInf>")}
              <OrgnlTxRef>
                <Amt><InstdAmt Ccy="EUR">{d.Importe.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}</InstdAmt></Amt>
                <ReqdColltnDt>2026-12-04</ReqdColltnDt>
              </OrgnlTxRef>
            </TxInfAndSts>
            """));
        var xml = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <Document xmlns="urn:iso:std:iso:20022:tech:xsd:pain.002.001.{version}">
              <CstmrPmtStsRpt>
                <GrpHdr><MsgId>DEVOL-20261210</MsgId><CreDtTm>2026-12-10T08:00:00</CreDtTm></GrpHdr>
                <OrgnlGrpInfAndSts><OrgnlMsgId>REM-2026-001-20261201100000</OrgnlMsgId><OrgnlMsgNmId>pain.008.001.08</OrgnlMsgNmId><GrpSts>PART</GrpSts></OrgnlGrpInfAndSts>
                <OrgnlPmtInfAndSts>
                  <OrgnlPmtInfId>REM-2026-001-1</OrgnlPmtInfId>
                  {ops}
                </OrgnlPmtInfAndSts>
              </CstmrPmtStsRpt>
            </Document>
            """;
        return Encoding.UTF8.GetBytes(xml);
    }

    [Theory]
    [InlineData("03")]
    [InlineData("10")]
    public void Lee_las_devoluciones_del_fichero_del_banco(string version)
    {
        var f = FicheroDevolucionesSepa.Leer(Pain002(version, ("T01-REM-2026-001-0002", 300m, "AM04"), ("OTRO-BANCO-77", 45m, null)));
        Assert.True(f.Leido, f.Error);
        Assert.Contains("pain.002", f.Descripcion, StringComparison.Ordinal);
        Assert.Equal(2, f.Devoluciones.Count);
        var d = f.Devoluciones[0];
        Assert.Equal(("T01-REM-2026-001-0002", 300m, "AM04"), (d.Identificador, d.Importe, d.Motivo));
        Assert.Equal(new DateTime(2026, 12, 4), d.Fecha);
        Assert.Null(f.Devoluciones[1].Motivo);
    }

    [Fact]
    public void Un_fichero_sin_devoluciones_o_que_no_es_xml_lo_dice()
    {
        Assert.False(FicheroDevolucionesSepa.Leer(Encoding.UTF8.GetBytes("no es xml")).Leido);
        var vacio = FicheroDevolucionesSepa.Leer(Pain002("10"));
        Assert.False(vacio.Leido);
        Assert.Contains("ninguna devolución", vacio.Error, StringComparison.Ordinal);
        // Las operaciones aceptadas no son devoluciones.
        var aceptada = Encoding.UTF8.GetString(Pain002("10", ("X-1", 10m, null))).Replace("RJCT", "ACCP", StringComparison.Ordinal);
        Assert.False(FicheroDevolucionesSepa.Leer(Encoding.UTF8.GetBytes(aceptada)).Leido);
    }

    [Fact]
    public void Los_motivos_dicen_si_conviene_reintentar()
    {
        Assert.True(MotivosDevolucionSepa.Buscar("AM04")!.Reintentable);
        Assert.False(MotivosDevolucionSepa.Buscar("ms02")!.Reintentable);
        Assert.True(MotivosDevolucionSepa.Buscar("AC04")!.CuentaNueva);
        Assert.Equal("Motivo sin descripción", MotivosDevolucionSepa.Buscar("ZZ99")!.Texto);
        Assert.Null(MotivosDevolucionSepa.Buscar(" "));
        Assert.All(MotivosDevolucionSepa.Todos, m => Assert.InRange(m.Codigo.Length, 4, 4));
    }

    private static MandatoSepaGuardado Mandato(int cliente) =>
        new(cliente, "T01", cliente, $"430000{cliente}", new DateTime(2025, 1, 10), ValoresMandatoSepa.Firmado, IbanA, ValoresMandatoSepa.Periodico, ValoresMandatoSepa.Activo, null);

    private static FacturaSepa Devuelta(int id, string? motivo, string? decision = null, string iban = IbanA) =>
        new(id, $"S{id:0000}", new DateTime(2026, 11, 1), 100m, 5, id, $"Cliente ficticio {id}", $"430000{id}", iban, 2,
            Devolucion: new DevolucionAnterior(motivo, IbanA, decision));

    [Fact]
    public void Las_devueltas_vienen_marcadas_segun_su_motivo_y_la_decision()
    {
        var mandatos = Enumerable.Range(1, 6).ToDictionary(i => i, Mandato);
        var facturas = new[]
        {
            Devuelta(1, "AM04"),                                          // fondos insuficientes: marcada
            Devuelta(2, "MS02"),                                          // rechazada por el cliente: sale sin marcar
            Devuelta(3, "MS02", DecisionesDevolucionSepa.Reintentar),     // decidido reintentar: marcada
            Devuelta(4, "AC04"),                                          // cuenta cancelada y mismo IBAN: no se puede girar
            Devuelta(5, "AC04", iban: IbanB),                             // con el IBAN nuevo: se puede girar
            Devuelta(6, null),                                            // solo llegó por N43: marcada, como antes
        };
        var c = ReglasRemesasSepa.Proponer(facturas, mandatos, new DateTime(2026, 12, 15), new DateTime(2026, 12, 31)).ToDictionary(x => x.Factura.IdFactura);
        Assert.True(c[1].Marcada);
        Assert.Contains("AM04", c[1].Aviso, StringComparison.Ordinal);
        Assert.True(c[2].Girable);
        Assert.False(c[2].Marcada);
        Assert.Contains("Habla con el cliente", c[2].Aviso, StringComparison.Ordinal);
        Assert.True(c[3].Marcada);
        Assert.False(c[4].Girable);
        Assert.Contains("cuenta nueva", c[4].Bloqueo, StringComparison.Ordinal);
        Assert.True(c[5].Girable && c[5].Marcada);
        Assert.True(c[6].Marcada);
    }
}
