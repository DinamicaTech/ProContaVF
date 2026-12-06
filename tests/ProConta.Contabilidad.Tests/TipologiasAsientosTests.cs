using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.TipologiasAsientos;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Análisis por tipología sin BD (contabilidad/asientos/analisis-por-tipologia-de-asientos): tipología por documento, firma por lado y
/// cuenta, formas, contraste con ContaSol y estado de revisión. Los criterios de aceptación del nodo, con datos inventados.
/// </summary>
[Trait("Area", "Contabilidad")]
public class TipologiasAsientosTests
{
    private static readonly EjercicioDiario E2026 = new(9001, 2026, false, 4);
    private static readonly IReadOnlySet<string> Redondeo = new HashSet<string>(["6590001", "7590001"]);
    private const string ContaSol = OpcionesLote.MotorImportadorContaSol;
    private static int _id;

    private static AsientoDiario Asiento(int id, string? motor, string? codigo, params (string Cuenta, decimal Debe, decimal Haber)[] apuntes) =>
        AsientoEl(id, new DateTime(2026, 11, 1).AddDays(id % 20), motor, codigo, apuntes);

    private static AsientoDiario AsientoEl(int id, DateTime fecha, string? motor, string? codigo, params (string Cuenta, decimal Debe, decimal Haber)[] apuntes)
    {
        var a = new AsientoDiario
        {
            IdAsiento = id, Ejercicio = E2026, Fecha = fecha, Descripcion = $"Asiento {id}", EsAutomatico = motor is not null, MotorPropietario = motor,
            CodigoProceso = codigo, ClaveEjecucion = motor is null ? null : $"{id}", GrabadoEl = fecha.AddHours(10), Version = 1,
        };
        var orden = 0;
        return a.Con(apuntes.Select(x => new ApunteDiario { IdApunte = ++_id, Orden = ++orden, Cuenta = x.Cuenta, Debe = x.Debe, Haber = x.Haber }).ToArray());
    }

    private static AsientoDiario CompraNacional(int id, string gasto = "6290001", string? motor = "compras/factura-compra", params (string, decimal, decimal)[] mas) =>
        Asiento(id, motor, motor == ContaSol ? "CONTASOL" : "COMPRA", [(gasto, 100m, 0m), ("4720021", 21m, 0m), ("4100031", 0m, 121m), .. mas]);

    private static CompraTipologia Compra(int tipoOperacion = 0, byte? retencion = null, decimal suplido = 0m, bool anulacion = false) =>
        new(1, tipoOperacion, 1, false, retencion is null ? 0m : 15m, retencion, retencion is null ? 0m : 15m, suplido, "6290001", false, anulacion, null, null);

    private static LibroIvaTipologia Soportado(params decimal[] tipos) => new(true, tipos, false, false, false, false, 0, 100m);

    private static DocumentosTipologia DocCompra(params decimal[] tipos) => new(Compra(), Libro: Soportado(tipos.Length == 0 ? [21m] : tipos));

    private static void CuadraYTieneApuntes(AsientoDiario a)
    {
        Assert.Equal(a.TotalDebe, a.TotalHaber);
        Assert.True(a.Apuntes.Count >= 2);
    }

    private static IReadOnlyList<FormaAsiento> Formas(IEnumerable<(AsientoDiario A, DocumentosTipologia? D)> datos, NivelComparacion nivel = NivelComparacion.CuatroCifrasConGrupos,
        IReadOnlyList<RevisionForma>? revisiones = null)
    {
        var lista = datos.ToList();
        foreach (var (a, _) in lista) CuadraYTieneApuntes(a);
        var docs = lista.Where(x => x.D is not null).ToDictionary(x => x.A.IdAsiento, x => x.D!);
        return CalculadoraFormas.Agrupar(CalculadoraFormas.Clasificar(lista.Select(x => x.A), docs), nivel, Redondeo, revisiones ?? []);
    }

    // ---------- firma ----------

    [Fact]
    public void La_firma_compara_la_cuenta_de_4_cifras_y_los_grupos_2_6_y_7_por_grupo()
    {
        Assert.Equal("6···", FirmaAsiento.Cuenta("6290001", NivelComparacion.CuatroCifrasConGrupos));
        Assert.Equal("2···", FirmaAsiento.Cuenta("2170001", NivelComparacion.CuatroCifrasConGrupos));
        Assert.Equal("4720", FirmaAsiento.Cuenta("4720021", NivelComparacion.CuatroCifrasConGrupos));
        Assert.Equal("6290", FirmaAsiento.Cuenta("6290001", NivelComparacion.CuatroCifras));
        Assert.Equal("629", FirmaAsiento.Cuenta("6290001", NivelComparacion.TresCifras));
        var a = CompraNacional(1, "6280001");
        Assert.Equal("D 4720 · D 6··· · H 4100", FirmaAsiento.Texto(FirmaAsiento.De(a, NivelComparacion.CuatroCifrasConGrupos, Redondeo)));
    }

    // ---------- nivel «Efecto fiscal» (2026-12-05 11:30) ----------

    [Fact]
    public void Efecto_fiscal_compara_las_cuentas_fiscales_por_subcuenta_y_el_resto_por_grupo()
    {
        Assert.Equal("4720121", FirmaAsiento.Cuenta("4720121", NivelComparacion.EfectoFiscal));
        Assert.Equal("477·121", FirmaAsiento.Cuenta("4770121", NivelComparacion.EfectoFiscal));
        Assert.Equal("4751001", FirmaAsiento.Cuenta("4751001", NivelComparacion.EfectoFiscal));
        Assert.Equal("6400001", FirmaAsiento.Cuenta("6400001", NivelComparacion.EfectoFiscal));   // la 640 es fiscal (111)
        Assert.Equal("6···", FirmaAsiento.Cuenta("6220003", NivelComparacion.EfectoFiscal));
        Assert.Equal("4···", FirmaAsiento.Cuenta("4100315", NivelComparacion.EfectoFiscal));
        Assert.Equal("5···", FirmaAsiento.Cuenta("5720001", NivelComparacion.EfectoFiscal));
        Assert.Equal("2···", FirmaAsiento.Cuenta("2170001", NivelComparacion.EfectoFiscal));
        Assert.Equal("F", TextoTipologias.CodigoNivel(NivelComparacion.EfectoFiscal));
        Assert.Equal(NivelComparacion.EfectoFiscal, TextoTipologias.NivelDeCodigo("F"));
    }

    [Fact]
    public void Efecto_fiscal_mismo_IVA_y_distinto_gasto_es_la_misma_forma_tambien_frente_a_ContaSol()
    {
        // Compra intracomunitaria con inversión del sujeto pasivo: en ContaSol a la 622, en ProConta a la 629; mismo IVA.
        var doc = new DocumentosTipologia(Compra(tipoOperacion: 1), Libro: Soportado(21m));
        var contaSol = Asiento(1, ContaSol, "CONTASOL", ("6220003", 100m, 0m), ("4720121", 21m, 0m), ("4770121", 0m, 21m), ("4100315", 0m, 100m));
        var proConta = Asiento(2, "compras/factura-compra", "COMPRA", ("6299001", 100m, 0m), ("4720121", 21m, 0m), ("4770121", 0m, 21m), ("4103261", 0m, 100m));
        Assert.Equal(FirmaAsiento.Texto(FirmaAsiento.De(contaSol, NivelComparacion.EfectoFiscal, Redondeo)),
            FirmaAsiento.Texto(FirmaAsiento.De(proConta, NivelComparacion.EfectoFiscal, Redondeo)));

        var fiscal = Formas([(contaSol, doc), (proConta, doc)], NivelComparacion.EfectoFiscal);
        Assert.Equal(2, fiscal.Count);
        Assert.All(fiscal, f => Assert.False(f.DistintaDeContraste));
        var tres = Formas([(contaSol, doc), (proConta, doc)], NivelComparacion.TresCifras);
        Assert.Contains(tres, f => f.DistintaDeContraste);   // con 3 cifras la 622 y la 629 sí se separan

        // Dos compras de ProConta a gastos distintos con el mismo IVA: una sola forma.
        Assert.Single(Formas([(CompraNacional(3, "6220001"), DocCompra()), (CompraNacional(4, "6290001"), DocCompra())], NivelComparacion.EfectoFiscal));
    }

    [Fact]
    public void Efecto_fiscal_separa_el_IVA_nacional_del_intracomunitario_y_la_retencion()
    {
        var nacional = CompraNacional(1);
        var intra = Asiento(2, "compras/factura-compra", "COMPRA", ("6290001", 100m, 0m), ("4720121", 21m, 0m), ("4100031", 0m, 121m));
        Assert.Equal(2, Formas([(nacional, DocCompra()), (intra, DocCompra())], NivelComparacion.EfectoFiscal).Count);
        Assert.Single(Formas([(CompraNacional(3), DocCompra()), (Asiento(4, "compras/factura-compra", "COMPRA", ("6290001", 100m, 0m), ("4720121", 21m, 0m), ("4100031", 0m, 121m)), DocCompra())]));   // 4 cifras: 4720 las dos

        var sinRetencion = Asiento(5, "compras/factura-compra", "COMPRA", ("6230001", 100m, 0m), ("4720021", 21m, 0m), ("4100031", 0m, 121m));
        var conRetencion = Asiento(6, "compras/factura-compra", "COMPRA", ("6230001", 100m, 0m), ("4720021", 21m, 0m), ("4751001", 0m, 15m), ("4100031", 0m, 106m));
        Assert.Equal(2, Formas([(sinRetencion, DocCompra()), (conRetencion, DocCompra())], NivelComparacion.EfectoFiscal).Count);
    }

    [Fact]
    public void Efecto_fiscal_iguala_las_subcuentas_de_IVA_equivalentes_de_ContaSol_y_ProConta()
    {
        // Inversión del sujeto pasivo: ContaSol 4721021/4771021, ProConta 4720321/4770321 → misma forma.
        var doc = new DocumentosTipologia(Compra(), Libro: Soportado(21m) with { InversionSujetoPasivo = true });
        var ispCs = Asiento(1, ContaSol, "CONTASOL", ("6290001", 100m, 0m), ("4721021", 21m, 0m), ("4771021", 0m, 21m), ("4100315", 0m, 100m));
        var ispPc = Asiento(2, "compras/factura-compra", "COMPRA", ("6299001", 100m, 0m), ("4720321", 21m, 0m), ("4770321", 0m, 21m), ("4103263", 0m, 100m));
        Assert.Equal(FirmaAsiento.Texto(FirmaAsiento.De(ispCs, NivelComparacion.EfectoFiscal, Redondeo)),
            FirmaAsiento.Texto(FirmaAsiento.De(ispPc, NivelComparacion.EfectoFiscal, Redondeo)));
        var formas = Formas([(ispCs, doc), (ispPc, doc)], NivelComparacion.EfectoFiscal);
        Assert.All(formas, f => Assert.False(f.DistintaDeContraste));
        Assert.Contains(Formas([(ispCs, doc), (ispPc, doc)]), f => f.DistintaDeContraste);   // con 4 cifras siguen siendo distintas

        // Importación: 4724001 de ContaSol, 4724021 de los Parámetros antiguos y 4720421 de ProConta.
        var impCs = Asiento(3, ContaSol, "CONTASOL", ("6000001", 100m, 0m), ("4724001", 21m, 0m), ("4100001", 0m, 121m));
        var impAntigua = Asiento(4, "compras/factura-compra", "COMPRA", ("6000001", 100m, 0m), ("4724021", 21m, 0m), ("4100001", 0m, 121m));
        var impPc = Asiento(5, "compras/factura-compra", "COMPRA", ("6000001", 100m, 0m), ("4720421", 21m, 0m), ("4100001", 0m, 121m));
        var texto = FirmaAsiento.Texto(FirmaAsiento.De(impPc, NivelComparacion.EfectoFiscal, Redondeo));
        Assert.Equal(texto, FirmaAsiento.Texto(FirmaAsiento.De(impCs, NivelComparacion.EfectoFiscal, Redondeo)));
        Assert.Equal(texto, FirmaAsiento.Texto(FirmaAsiento.De(impAntigua, NivelComparacion.EfectoFiscal, Redondeo)));

        // Nacional frente a inversión del sujeto pasivo: siguen siendo distintas.
        var nacional = Asiento(6, "compras/factura-compra", "COMPRA", ("6290001", 100m, 0m), ("4720021", 21m, 0m), ("4100031", 0m, 121m));
        var isp = Asiento(7, "compras/factura-compra", "COMPRA", ("6290001", 100m, 0m), ("4720321", 21m, 0m), ("4100031", 0m, 121m));
        Assert.NotEqual(FirmaAsiento.Texto(FirmaAsiento.De(nacional, NivelComparacion.EfectoFiscal, Redondeo)),
            FirmaAsiento.Texto(FirmaAsiento.De(isp, NivelComparacion.EfectoFiscal, Redondeo)));
        Assert.Equal("4720321", FirmaAsiento.Cuenta("4721021", NivelComparacion.EfectoFiscal));
        Assert.Equal("4721", FirmaAsiento.Cuenta("4721021", NivelComparacion.CuatroCifras));   // solo en «Efecto fiscal»
    }

    // ---------- reglas de «Efecto fiscal» del 2026-12-05 17:15 ----------

    private static string FirmaF(AsientoDiario a, IReadOnlySet<string>? socios = null, string? origen = null) =>
        FirmaAsiento.Texto(FirmaAsiento.De(a, NivelComparacion.EfectoFiscal, Redondeo, socios, origen));

    [Fact]
    public void R1_los_apuntes_repetidos_cuentan_una_vez_pero_dos_tipos_de_IVA_siguen_separando()
    {
        var una = CompraNacional(1);
        var dos = Asiento(2, "compras/factura-compra", "COMPRA", ("6290001", 50m, 0m), ("6280001", 50m, 0m), ("4720021", 21m, 0m), ("4100031", 0m, 121m));
        Assert.Equal(FirmaF(una), FirmaF(dos));
        Assert.Single(Formas([(una, DocCompra()), (dos, DocCompra())], NivelComparacion.EfectoFiscal));
        Assert.Equal(2, Formas([(una, DocCompra()), (dos, DocCompra())]).Count);   // con 4 cifras y grupos, cada apunte cuenta
        var dosTipos = Asiento(3, "compras/factura-compra", "COMPRA", ("6290001", 100m, 0m), ("4720021", 10.5m, 0m), ("4720010", 5m, 0m), ("4100031", 0m, 115.5m));
        Assert.NotEqual(FirmaF(una), FirmaF(dosTipos));
    }

    [Fact]
    public void R2_en_Bancos_sin_cuentas_fiscales_el_Debe_y_el_Haber_no_cuentan()
    {
        var cobro = Asiento(1, null, null, ("5720001", 50m, 0m), ("4100031", 0m, 50m));
        var vuelta = Asiento(2, null, null, ("4100031", 50m, 0m), ("5720001", 0m, 50m));
        Assert.Equal(FirmaF(cobro, origen: OrigenesTipologia.Bancos), FirmaF(vuelta, origen: OrigenesTipologia.Bancos));
        Assert.NotEqual(FirmaF(cobro, origen: OrigenesTipologia.Compras), FirmaF(vuelta, origen: OrigenesTipologia.Compras));
        // Con una cuenta fiscal (pago de retenciones y su devolución) el sentido sí cuenta.
        var pago = Asiento(3, null, null, ("4751000", 50m, 0m), ("5720001", 0m, 50m));
        var devolucion = Asiento(4, null, null, ("5720001", 50m, 0m), ("4751000", 0m, 50m));
        Assert.NotEqual(FirmaF(pago, origen: OrigenesTipologia.Bancos), FirmaF(devolucion, origen: OrigenesTipologia.Bancos));
        // En la pantalla: las dos líneas de banco al revés son la misma forma de su tipología.
        var linea = new DocumentosTipologia(Linea: new LineaN43Tipologia(1, 'H', null, false));
        var formas = Formas([(cobro, linea), (Asiento(5, null, null, ("5720001", 30m, 0m), ("4100031", 0m, 30m)), linea)], NivelComparacion.EfectoFiscal);
        Assert.Single(formas);
    }

    [Fact]
    public void R3_las_retenciones_de_dividendos_de_cada_socio_son_una_sola_cuenta()
    {
        var socios = new HashSet<string>(["4751011", "4751012"]);
        var a = Asiento(1, null, null, ("1130000", 100m, 0m), ("5260001", 0m, 81m), ("4751011", 0m, 19m));
        var b = Asiento(2, null, null, ("1130000", 100m, 0m), ("5260002", 0m, 81m), ("4751012", 0m, 19m));
        Assert.Equal(FirmaF(a, socios), FirmaF(b, socios));
        Assert.NotEqual(FirmaF(a), FirmaF(b));
        Assert.Equal("4751000", FirmaAsiento.Cuenta("4751000", NivelComparacion.EfectoFiscal, socios));   // la de trabajo no es de socio
    }

    [Fact]
    public void En_el_IVA_repercutido_la_actividad_no_cuenta_y_en_el_soportado_si()
    {
        Assert.Equal(FirmaAsiento.Cuenta("4770021", NivelComparacion.EfectoFiscal), FirmaAsiento.Cuenta("4777021", NivelComparacion.EfectoFiscal));
        Assert.Equal("477·321", FirmaAsiento.Cuenta("4771021", NivelComparacion.EfectoFiscal));   // ISP antigua → 4770321
        Assert.NotEqual(FirmaAsiento.Cuenta("4720021", NivelComparacion.EfectoFiscal), FirmaAsiento.Cuenta("4727021", NivelComparacion.EfectoFiscal));
        Assert.Equal("4777", FirmaAsiento.Cuenta("4777021", NivelComparacion.CuatroCifras));   // solo en «Efecto fiscal»
    }

    [Fact]
    public void Un_abono_sin_marca_de_rectificativa_es_una_factura_rectificativa_abono()
    {
        var abono = Asiento(1, ContaSol, "CONTASOL", ("4100031", 121m, 0m), ("4720021", 0m, 21m), ("6290001", 0m, 100m));
        Assert.Equal("Factura de compra rectificativa (abono) nacional con IVA", ClasificadorTipologias.Clasificar(abono, DocCompra()).Nombre);
        Assert.Equal("Factura de compra nacional con IVA", ClasificadorTipologias.Clasificar(CompraNacional(2), DocCompra()).Nombre);
        var libro = new LibroIvaTipologia(false, [], true, false, false, false, null, null);
        var venta = new DocumentosTipologia(Venta: new VentaTipologia(3, "F1", false, false, 0m, false, null), Libro: libro);
        var ventaAbono = Asiento(3, ContaSol, "CONTASOL", ("7520001", 300m, 0m), ("4300001", 0m, 300m));
        Assert.Equal("Factura rectificativa de venta (abono) exenta", ClasificadorTipologias.Clasificar(ventaAbono, venta).Nombre);
        Assert.Equal("Factura de venta exenta", ClasificadorTipologias.Clasificar(Asiento(4, ContaSol, "CONTASOL", ("4300001", 300m, 0m), ("7520001", 0m, 300m)), venta).Nombre);
    }

    [Fact]
    public void La_regularizacion_de_IVA_de_ContaSol_es_una_sola_forma()
    {
        var soportado = Asiento(1, ContaSol, "CONTASOL", ("6341000", 15m, 0m), ("4720010", 0m, 15m));
        var repercutido = Asiento(2, ContaSol, "CONTASOL", ("4770021", 300m, 0m), ("6341000", 0m, 300m));
        var compensacion = Asiento(3, ContaSol, "CONTASOL", ("4750000", 60m, 0m), ("4700000", 0m, 60m));
        var otra = Asiento(4, ContaSol, "CONTASOL", ("6940014", 60m, 0m), ("4900014", 0m, 60m));
        Assert.Equal("Regularización de IVA (ContaSol)", ClasificadorTipologias.Clasificar(soportado, null).Nombre);
        Assert.NotEqual("Regularización de IVA (ContaSol)", ClasificadorTipologias.Clasificar(otra, null).Nombre);
        Assert.NotEqual("Regularización de IVA (ContaSol)", ClasificadorTipologias.Clasificar(Asiento(5, null, null, ("6341000", 15m, 0m), ("4720010", 0m, 15m)), null).Nombre);
        foreach (var nivel in new[] { NivelComparacion.EfectoFiscal, NivelComparacion.CuatroCifras })
            Assert.Single(Formas([(soportado, null), (repercutido, null), (compensacion, null)], nivel));
    }

    [Fact]
    public void Una_linea_de_remesa_sin_cliente_se_nombra_por_su_contrapartida()
    {
        var linea = new DocumentosTipologia(Linea: new LineaN43Tipologia(1, 'D', null, true));
        var dividendos = Asiento(1, "norma43/conciliacion", "LINEA_N43", ("5260002", 1000m, 0m), ("5550025", 0m, 1000m));
        Assert.Equal("Pago de dividendos", ClasificadorTipologias.Clasificar(dividendos, linea).Nombre);
        var devolucion = Asiento(2, "norma43/conciliacion", "LINEA_N43", ("4300001", 50m, 0m), ("5720001", 0m, 50m));
        Assert.Equal("Devolución de un recibo de remesa", ClasificadorTipologias.Clasificar(devolucion, linea).Nombre);
    }

    [Fact]
    public void Cada_apunte_cuenta_y_el_orden_de_grabacion_no_cambia_la_firma()
    {
        var a = Asiento(1, null, null, ("4300001", 110m, 0m), ("7520001", 0m, 50m), ("7520001", 0m, 50m), ("4778010", 0m, 10m));
        var b = Asiento(2, null, null, ("7520001", 0m, 50m), ("4778010", 0m, 10m), ("4300001", 110m, 0m), ("7520001", 0m, 50m));
        var fa = FirmaAsiento.De(a, NivelComparacion.CuatroCifrasConGrupos, Redondeo);
        Assert.Equal(4, fa.Count);
        Assert.Equal(FirmaAsiento.Texto(fa), FirmaAsiento.Texto(FirmaAsiento.De(b, NivelComparacion.CuatroCifrasConGrupos, Redondeo)));
    }

    [Fact]
    public void Los_ajustes_de_redondeo_no_cuentan_salvo_en_los_asientos_de_centimos_residuales()
    {
        var conAjuste = Asiento(1, "compras/factura-compra", "COMPRA", ("6290001", 100m, 0m), ("4720021", 21m, 0m), ("6590001", 0.01m, 0m), ("4100031", 0m, 121.01m));
        var conTipo = Asiento(2, "compras/factura-compra", "COMPRA", ("6290001", 100m, 0m), ("4720021", 21m, 0m), ("4100031", 0m, 120.98m), ("7690000", 0m, 0.02m));
        conTipo.Apuntes.RemoveAt(3);
        conTipo.Con(new ApunteDiario { IdApunte = ++_id, Orden = 4, Cuenta = "7690000", Haber = 0.02m, TipoApunte = (byte)TipoApunte.AjusteRedondeo });
        var grande = Asiento(3, null, null, ("6590001", 5m, 0m), ("5720001", 0m, 5m));
        var centimos = Asiento(4, "contabilidad/procesos/centimos-residuales", "CENTIMOS", ("6590001", 0.03m, 0m), ("4300001", 0m, 0.03m));
        var sinAjuste = CompraNacional(5);
        var normal = FirmaAsiento.Texto(FirmaAsiento.De(sinAjuste, NivelComparacion.CuatroCifrasConGrupos, Redondeo));
        Assert.Equal(normal, FirmaAsiento.Texto(FirmaAsiento.De(conAjuste, NivelComparacion.CuatroCifrasConGrupos, Redondeo)));
        Assert.Equal(normal, FirmaAsiento.Texto(FirmaAsiento.De(conTipo, NivelComparacion.CuatroCifrasConGrupos, Redondeo)));
        Assert.Equal(2, FirmaAsiento.De(grande, NivelComparacion.CuatroCifras, Redondeo).Count);       // más de 1,00 €: no es ajuste
        Assert.Equal("D 6590 · H 4300", FirmaAsiento.Texto(FirmaAsiento.De(centimos, NivelComparacion.CuatroCifras, Redondeo)));
    }

    // ---------- tipologías ----------

    [Fact]
    public void La_factura_de_compra_da_su_tipologia_con_sus_rasgos()
    {
        var t = ClasificadorTipologias.Clasificar(CompraNacional(1), DocCompra());
        Assert.Equal("Factura de compra nacional con IVA", t.Nombre);
        Assert.Equal(OrigenesTipologia.Compras, t.Origen);
        Assert.Contains("Origen: factura de compra", t.Rasgos);
        Assert.Contains("Operación: nacional", t.Rasgos);

        Assert.Equal("Factura de compra nacional con IVA y retención de profesionales",
            ClasificadorTipologias.Clasificar(CompraNacional(2), new DocumentosTipologia(Compra(retencion: 1), Libro: Soportado(21m))).Nombre);
        Assert.Equal("Factura de compra nacional con 2 tipos de IVA",
            ClasificadorTipologias.Clasificar(CompraNacional(3), DocCompra(21m, 4m)).Nombre);
        Assert.Equal("Factura de compra intracomunitaria de servicios con IVA",
            ClasificadorTipologias.Clasificar(CompraNacional(4), new DocumentosTipologia(Compra(tipoOperacion: 1), Libro: Soportado(21m))).Nombre);
        var noDeducible = new DocumentosTipologia(Compra() with { Actividad = "Alquiler turístico", Deducible = 0 }, Libro: Soportado(21m) with { PorcentajeDeducible = 0m });
        Assert.Equal("Factura de compra nacional con IVA no deducible (Alquiler turístico)", ClasificadorTipologias.Clasificar(CompraNacional(5), noDeducible).Nombre);
        Assert.StartsWith("Anulación: factura de compra nacional",
            ClasificadorTipologias.Clasificar(CompraNacional(6), new DocumentosTipologia(Compra(anulacion: true), Libro: Soportado(21m))).Nombre);
    }

    [Fact]
    public void La_factura_de_venta_la_linea_N43_los_procesos_y_los_manuales_tienen_su_tipologia()
    {
        var venta = Asiento(1, "facturacion/factura-venta", "VENTA", ("4300001", 650m, 0m), ("7520002", 0m, 650m));
        var exenta = new DocumentosTipologia(Venta: new VentaTipologia(1, "F1", false, false, 0m, false, "Viviendas"),
            Libro: new LibroIvaTipologia(false, [], true, false, false, false, null, null));
        Assert.Equal("Factura de venta (Viviendas) exenta", ClasificadorTipologias.Clasificar(venta, exenta).Nombre);

        var cobro = Asiento(2, "norma43/conciliacion", "LINEA_N43", ("5720001", 650m, 0m), ("4300015", 0m, 650m));
        Assert.Equal("Cobro de cliente", ClasificadorTipologias.Clasificar(cobro, new DocumentosTipologia(Linea: new LineaN43Tipologia(7, 'H', "02", false))).Nombre);
        Assert.Equal("Cobro de un recibo de remesa explotada",
            ClasificadorTipologias.Clasificar(cobro, new DocumentosTipologia(Linea: new LineaN43Tipologia(8, 'H', "02", true))).Nombre);

        var liquidacion = Asiento(3, "contabilidad/procesos/liquidacion-iva", "LIQUIDACION_IVA", ("4770021", 300m, 0m), ("4720021", 0m, 100m), ("4750001", 0m, 200m));
        Assert.Equal("Liquidación de IVA a ingresar", ClasificadorTipologias.Clasificar(liquidacion, null).Nombre);
        Assert.Equal(OrigenesTipologia.Procesos, ClasificadorTipologias.Clasificar(liquidacion, null).Origen);

        var manual = Asiento(4, null, null, ("5720002", 3000m, 0m), ("5720001", 0m, 3000m));
        Assert.Equal("Manual sin plantilla", ClasificadorTipologias.Clasificar(manual, null).Nombre);
        var conPlantilla = new AsientoDiario
        {
            IdAsiento = 5, Ejercicio = E2026, Fecha = new DateTime(2026, 11, 15), Descripcion = "Traspaso", Plantilla = "Traspaso entre bancos",
        }.Con(new ApunteDiario { IdApunte = ++_id, Orden = 1, Cuenta = "5720002", Debe = 10m }, new ApunteDiario { IdApunte = ++_id, Orden = 2, Cuenta = "5720001", Haber = 10m });
        Assert.Equal("Manual con plantilla «Traspaso entre bancos»", ClasificadorTipologias.Clasificar(conPlantilla, null).Nombre);
    }

    [Fact]
    public void Lo_importado_de_ContaSol_sin_documento_se_deduce_de_las_cuentas_y_lo_dice()
    {
        var nomina = Asiento(1, ContaSol, "CONTASOL", ("6400001", 1800m, 0m), ("6420001", 576m, 0m), ("4751003", 0m, 216m), ("4760001", 0m, 690.3m), ("4650001", 0m, 1469.7m));
        var t = ClasificadorTipologias.Clasificar(nomina, null);
        Assert.Equal("Nómina", t.Nombre);
        Assert.True(t.DeducidaDeCuentas);
        Assert.Contains(t.Rasgos, r => r.StartsWith("Sin documento enlazado: tipología deducida de las cuentas", StringComparison.Ordinal));
        Assert.Equal(ProgramaAsiento.ContaSol, ClasificadorTipologias.Programa(nomina));
        var gasto = Asiento(2, ContaSol, "CONTASOL", ("6290009", 96m, 0m), ("5720001", 0m, 96m));
        Assert.Equal("Gasto pagado por banco sin factura", ClasificadorTipologias.Clasificar(gasto, null).Nombre);
    }

    // ---------- formas: criterios de aceptación ----------

    [Fact]
    public void Dos_compras_iguales_van_a_la_misma_forma_y_una_con_un_apunte_mas_a_otra_de_la_misma_tipologia()
    {
        var formas = Formas([
            (CompraNacional(1, "6280001"), DocCompra()),
            (CompraNacional(2, "6290002"), DocCompra()),
            (CompraNacional(3, "6290001", "compras/factura-compra", ("4100031", 10m, 0m), ("6290001", 0m, 10m)), DocCompra()),
        ]);
        var tipologia = "Factura de compra nacional con IVA";
        var deTipologia = formas.Where(f => f.Tipologia == tipologia).ToList();
        Assert.Equal(2, deTipologia.Count);
        var a = deTipologia.Single(f => f.Letra == "A");
        Assert.Equal(2, a.NumeroAsientos);
        Assert.Equal(3, a.NumeroApuntes);
        Assert.True(a.VariasFormas);
        Assert.Equal(5, deTipologia.Single(f => f.Letra == "B").NumeroApuntes);
        Assert.Equal(1, CalculadoraFormas.Recuentos(formas, GeneradoPor.Ambos).TipologiasConVariasFormas);
        // Con la cuenta de 4 cifras, la 6280 y la 6290 ya no son la misma forma.
        Assert.Equal(3, Formas([(CompraNacional(1, "6280001"), DocCompra()), (CompraNacional(2, "6290002"), DocCompra()),
            (CompraNacional(3, "6290001", "compras/factura-compra", ("4100031", 10m, 0m), ("6290001", 0m, 10m)), DocCompra())], NivelComparacion.CuatroCifras).Count);
    }

    [Fact]
    public void Dos_tipos_de_IVA_dan_otra_forma_y_una_remesa_de_5_o_de_15_recibos_la_misma()
    {
        var dosTipos = Asiento(4, "compras/factura-compra", "COMPRA", ("6290001", 180m, 0m), ("4720021", 29.4m, 0m), ("4720004", 1.6m, 0m), ("4100052", 0m, 211m));
        var formas = Formas([(CompraNacional(1), DocCompra()), (dosTipos, DocCompra(21m, 4m))]);
        Assert.Equal(2, formas.Count);
        Assert.All(formas, f => Assert.False(f.VariasFormas));

        var recibos = new List<(AsientoDiario, DocumentosTipologia?)>();
        for (var i = 0; i < 20; i++)   // remesa de 5 y remesa de 15 recibos: un asiento por recibo
            recibos.Add((Asiento(100 + i, "norma43/conciliacion", "LINEA_N43", ("5720001", 50m + i, 0m), ($"43000{i + 10}", 0m, 50m + i)),
                new DocumentosTipologia(Linea: new LineaN43Tipologia(1000 + i, 'H', "02", true))));
        var remesas = Formas(recibos);
        Assert.Single(remesas);
        Assert.Equal(20, remesas[0].NumeroAsientos);
        Assert.Equal(2, remesas[0].NumeroApuntes);
    }

    [Fact]
    public void ContaSol_enlazado_con_su_factura_cae_en_la_misma_tipologia_y_se_ve_si_su_forma_coincide()
    {
        var formas = Formas([
            (CompraNacional(1), DocCompra()),
            (CompraNacional(2, motor: ContaSol), DocCompra()),
            (Asiento(3, "facturacion/factura-venta", "VENTA", ("4300099", 440m, 0m), ("7520004", 0m, 400m), ("4778010", 0m, 40m)),
                new DocumentosTipologia(Venta: new VentaTipologia(3, "F1", false, false, 0m, false, null), Libro: new LibroIvaTipologia(false, [10m], false, false, false, false, null, null))),
            (Asiento(4, ContaSol, "CONTASOL", ("4300099", 330m, 0m), ("7520004", 0m, 300m), ("4770010", 0m, 30m)),
                new DocumentosTipologia(Venta: new VentaTipologia(4, "F1", false, false, 0m, false, null), Libro: new LibroIvaTipologia(false, [10m], false, false, false, false, null, null))),
        ]);
        var compraPc = formas.Single(f => f.Tipologia == "Factura de compra nacional con IVA" && f.Programa == ProgramaAsiento.ProConta);
        var compraCs = formas.Single(f => f.Tipologia == "Factura de compra nacional con IVA" && f.Programa == ProgramaAsiento.ContaSol);
        Assert.False(compraPc.DistintaDeContraste);
        Assert.Same(compraCs, compraPc.IgualEnContraste);
        Assert.Contains("Tipología tomada de la factura de compra del ERP enlazada con el asiento", compraCs.TipologiaMuestra.Rasgos);

        var ventaPc = formas.Single(f => f.Origen == OrigenesTipologia.Ventas && f.Programa == ProgramaAsiento.ProConta);
        Assert.True(ventaPc.DistintaDeContraste);
        Assert.Null(ventaPc.IgualEnContraste);
        Assert.Equal([false, true, false], FirmaAsiento.Diferentes(ventaPc.Firma, ventaPc.Contraste[0].Firma));   // H 4778 frente a H 4770
        var r = CalculadoraFormas.Recuentos(formas, GeneradoPor.Ambos);
        Assert.Equal(1, r.TipologiasDistintas);
        Assert.Equal(2, CalculadoraFormas.Recuentos(formas, GeneradoPor.SoloProConta).Formas);
    }

    [Fact]
    public void Una_forma_revisada_sigue_revisada_al_recalcular_y_una_forma_nueva_sale_como_nueva()
    {
        var datos = new List<(AsientoDiario, DocumentosTipologia?)> { (CompraNacional(1), DocCompra()), (CompraNacional(2), DocCompra()) };
        var antes = Formas(datos).Single();
        var revision = new RevisionForma(antes.Clave, antes.Programa, antes.Tipologia, antes.Nivel, antes.TextoFirma, true, "ronald", new DateTime(2026, 11, 25), null);

        // Llega una compra con la misma forma y otra con un apunte más, grabadas después de la revisión.
        var tarde = AsientoEl(3, new DateTime(2026, 12, 2), "compras/factura-compra", "COMPRA", ("6290001", 100m, 0m), ("4720021", 21m, 0m), ("4100031", 0m, 121m));
        var distinta = AsientoEl(4, new DateTime(2026, 12, 3), "compras/factura-compra", "COMPRA",
            ("6290001", 100m, 0m), ("4720021", 21m, 0m), ("4100031", 0m, 121m), ("4100031", 121m, 0m), ("5720001", 0m, 121m));
        datos.Add((tarde, DocCompra()));
        datos.Add((distinta, DocCompra()));
        var despues = Formas(datos, revisiones: [revision]);
        var revisada = despues.Single(f => f.Clave == antes.Clave);
        Assert.Equal(EstadoForma.Revisada, revisada.Estado);
        Assert.Equal(3, revisada.NumeroAsientos);
        var nueva = despues.Single(f => f.Clave != antes.Clave);
        Assert.Equal(EstadoForma.Nueva, nueva.Estado);
        Assert.Equal(1, CalculadoraFormas.Recuentos(despues, GeneradoPor.Ambos).FormasNuevas);

        // Con otro nivel de comparación la marca no vale (se guarda con su nivel).
        Assert.All(Formas(datos, NivelComparacion.TresCifras, [revision]), f => Assert.NotEqual(EstadoForma.Revisada, f.Estado));
        // Una forma que ya existía al revisar otra de su tipología no es nueva: sigue sin revisar.
        var vieja = AsientoEl(5, new DateTime(2026, 11, 2), "compras/factura-compra", "COMPRA",
            ("6290001", 100m, 0m), ("4720021", 21m, 0m), ("4100031", 0m, 121m), ("4100031", 10m, 0m), ("5720001", 0m, 10m));
        Assert.Equal(EstadoForma.SinRevisar, Formas([(CompraNacional(1), DocCompra()), (vieja, DocCompra())], revisiones: [revision])
            .Single(f => f.Clave != antes.Clave).Estado);
    }

    [Fact]
    public void Vistas_y_busqueda_por_tipologia_o_cuenta()
    {
        var formas = Formas([
            (CompraNacional(1), DocCompra()),
            (Asiento(2, "compras/factura-compra", "COMPRA", ("6230001", 300m, 0m), ("4720021", 63m, 0m), ("4751001", 0m, 45m), ("4100012", 0m, 318m)),
                new DocumentosTipologia(Compra(retencion: 1), Libro: Soportado(21m))),
        ]);
        Assert.Single(CalculadoraFormas.Filtrar(formas, GeneradoPor.Ambos, VistaTipologias.Todas, null, "4751"));
        Assert.Equal(2, CalculadoraFormas.Filtrar(formas, GeneradoPor.Ambos, VistaTipologias.Todas, null, "6230").Count);   // «6···» cubre la 6230
        Assert.Single(CalculadoraFormas.Filtrar(formas, GeneradoPor.Ambos, VistaTipologias.Todas, null, "retencion profesionales"));
        Assert.Equal(2, CalculadoraFormas.Filtrar(formas, GeneradoPor.Ambos, VistaTipologias.SinRevisar, OrigenesTipologia.Compras, null).Count);
        Assert.Empty(CalculadoraFormas.Filtrar(formas, GeneradoPor.Ambos, VistaTipologias.Revisadas, null, null));
        Assert.Empty(CalculadoraFormas.Filtrar(formas, GeneradoPor.SoloContaSol, VistaTipologias.Todas, null, null));
    }
}
