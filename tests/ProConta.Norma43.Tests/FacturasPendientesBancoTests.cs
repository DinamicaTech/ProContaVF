using ProConta.Contabilidad.Mayor.Numeracion;
using ProConta.Norma43.FacturasPendientes;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Lectura del texto del banco y clasificación por puntos de compras/facturas-pendientes-desde-banco, sin BD. Los textos imitan la forma de los
/// reales (La Caixa y Santander) con nombres y NIF inventados, salvo los de organismos públicos.
/// </summary>
[Trait("Area", "Norma43")]
public sealed class FacturasPendientesBancoTests
{
    private const string Sociedad = "EMPRESA FICTICIA DE PRUEBAS SL";
    private static readonly string[] NifPropio = ["B00000001"];

    private static MovimientoBancoN43 Cargo(string codigo, string texto, decimal importe = 100m, DateTime? fecha = null, int id = 1) =>
        new(id, fecha ?? new DateTime(2026, 5, 4), true, codigo, texto, importe, "Banco ficticio");

    private static MovimientoBancoN43 Abono(string codigo, string texto, decimal importe, DateTime fecha, int id = 2) => new(id, fecha, false, codigo, texto, importe);

    private static LecturaBancoN43 Leer(MovimientoBancoN43 m) => LectorTextoBancoN43.Leer(m, Sociedad, NifPropio);

    private static TerceroFacturaBanco Tercero(string nombre, string nif, int identidad = 41) =>
        new(7, 70, nombre, null, nif, "facturas@ficticio.es", new HashSet<int> { identidad });

    private static ClasificacionFacturaBanco Clasificar(MovimientoBancoN43 m, IReadOnlyList<TerceroFacturaBanco>? terceros = null,
        IReadOnlyList<ParecidoFacturaBanco>? parecidos = null, FacturaCompraBanco? encontrada = null, bool? delEmisor = null,
        ReglaEmisorSinFactura? regla = null, MarcaFacturaLinea? marca = null, string? anulacion = null)
    {
        var l = Leer(m);
        var t = ClasificadorFacturasBanco.BuscarTercero(m, l, terceros ?? []);
        return ClasificadorFacturasBanco.Clasificar(new DatosFacturaBanco(m, l, t, parecidos ?? [], encontrada, regla, marca, anulacion, null, delEmisor));
    }

    // ---------- organismos públicos, impuestos y Seguridad Social ----------

    [Fact]
    public void Un_recibo_de_un_organismo_publico_P_no_necesita_factura()
    {
        var m = Cargo("03", ".COR AREA METROPOLITANA DE BARCELONA ES38055P0800258F 000095044185 TRIBUT METROPOLITA NIF:B00000001");
        var l = Leer(m);
        Assert.Equal("P0800258F", l.NifAcreedor);
        var c = Clasificar(m);
        Assert.Equal(SituacionFacturaBanco.NoNecesita, c.Situacion);
        Assert.Contains(c.Pistas, p => p.Puntos == ClasificadorFacturasBanco.PuntosSepaPublico);
        Assert.Equal("Impuesto o tasa", c.Motivo);
    }

    [Theory]
    [InlineData("17", "B00000001/111/0025/4T/ Pagos A.E.A.T 01600077RAT IMPOSTOS AEAT")]
    [InlineData("03", "TGSS. COTIZACION 005 R.E.AUTONOMOS, concepto: PERIODO LIQUIDACION: 01/2026-01/2026")]
    [InlineData("17", "TRIBUTS 01600054DIS TRIBUTS")]
    public void Impuestos_y_Seguridad_Social_no_necesitan_factura(string codigo, string texto)
    {
        var c = Clasificar(Cargo(codigo, texto));
        Assert.Equal(SituacionFacturaBanco.NoNecesita, c.Situacion);
        Assert.Contains(c.Pistas, p => p.Puntos == ClasificadorFacturasBanco.PuntosTextoImpuesto);
    }

    // ---------- proveedores ----------

    [Fact]
    public void Un_recibo_SEPA_de_empresa_de_un_tercero_con_historial_a_su_410_es_falta_factura()
    {
        var m = Cargo("03", ".COR SUMINISTROS FICTICIOS SAU ES12000A00000002 FACTURA FE26000012345 NIF B00000001", 87.12m);
        var terceros = new[] { Tercero("SUMINISTROS FICTICIOS SAU", "A00000002") };
        var parecidos = Enumerable.Range(0, 6).Select(i => new ParecidoFacturaBanco(80, "4100041", "Suministros ficticios", ConFactura: i < 4, IdIdentidad: 41)).ToList();
        var l = Leer(m);
        Assert.Equal("A00000002", l.NifAcreedor);
        Assert.Equal("FE26000012345", l.NumeroFactura);
        var t = ClasificadorFacturasBanco.BuscarTercero(m, l, terceros);
        Assert.True(t is { PorNif: true });
        var c = Clasificar(m, terceros, parecidos);
        Assert.Equal(SituacionFacturaBanco.FaltaFactura, c.Situacion);
        Assert.Equal(100, c.Confianza);
    }

    [Fact]
    public void Una_transferencia_con_numero_de_factura_y_sin_tercero_es_probable_y_propone_el_alta()
    {
        var c = Clasificar(Cargo("99", "601168259381.EMPRESA FICTICIA DE PRUEBAS SL CAIX106502000029374 TALLER FICTICIO - FACTURA 2273 REPARACION TALLERES FICTICIOS S.L."));
        Assert.Equal(SituacionFacturaBanco.Probable, c.Situacion);
        Assert.Contains(c.Pistas, p => p.Puntos == ClasificadorFacturasBanco.PuntosTextoFactura);
        Assert.Contains(c.Pistas, p => p.Texto.Contains("dar de alta", StringComparison.Ordinal));
    }

    [Fact]
    public void En_PayPal_el_emisor_es_el_del_final_del_texto()
    {
        var m = Cargo("03", ".COR PayPal Europe S.a.r.l. et Cie S.C.A LU96ZZZ0000000000000000058 5VE22254269KL 1049390717049/PAYPAL 1049390717049 Programas Ficticios, S.L.");
        var l = Leer(m);
        Assert.True(l.PayPal);
        Assert.EndsWith("Programas Ficticios, S.L", l.Emisor, StringComparison.Ordinal);
        Assert.Equal(SituacionFacturaBanco.Probable, Clasificar(m).Situacion);
    }

    [Fact]
    public void En_una_compra_con_tarjeta_el_tercero_sale_del_comercio_y_no_de_la_forma_de_compra()
    {
        // «COMPRA TELEFONICA EN …» es la forma de compra: no es el tercero Telefónica.
        var m = Cargo("12", ".COMPRA TELEFONICA EN SEGUROS INVENTADOS S, MAJADAHONDA ES, TARJ. :*440445");
        var l = Leer(m);
        Assert.Equal(LectorTextoBancoN43.Tarjeta, l.Tipo);
        Assert.Null(ClasificadorFacturasBanco.BuscarTercero(m, l, [Tercero("TELEFONICA DE ESPAÑA SAU", "A00000003")]));
    }

    [Fact]
    public void Una_sola_palabra_distintiva_tiene_que_estar_entera()
    {
        // «Informa» no es «información», ni «Castelldefels» el «CASTELLDE» cortado de una gasolinera.
        Assert.False(ClasificadorFacturasBanco.NombreEnTexto("INFORMA D&B, S.A.U.", "AREA METROPOLITANA MAS INFORMACION EN WWW.EJEMPLO.ES"));
        Assert.True(ClasificadorFacturasBanco.NombreEnTexto("INFORMA D&B, S.A.U.", "RECIBO INFORMA D&B CUOTA ANUAL"));
    }

    // ---------- devoluciones, facturas encontradas, reglas y marcas ----------

    [Fact]
    public void La_devolucion_con_tarjeta_del_mismo_comercio_e_importe_anula_el_cargo()
    {
        var dia = new DateTime(2026, 9, 25);
        var cargo = Cargo("11", ".COMPRA ALQUILERES INVENTADOS MC, BARCELONA, TARJETA 4176570177978279 , COMISION 0,00", 200m, dia);
        var devolucion = Abono("11", ".DEVOLUCION COMPRA EN ALQUILERES INVENTADOS MC, BARCELONA, TARJETA 4176570177978279 , COMISION 0,00", 200m, dia.AddDays(1));
        var otra = Abono("11", ".DEVOLUCION COMPRA EN OTRA TIENDA INVENTADA, BARCELONA, TARJETA 4176570177978279", 200m, dia, 3);
        var anulacion = ClasificadorFacturasBanco.Anulacion(cargo, Leer(cargo), [otra, devolucion]);
        Assert.NotNull(anulacion);
        var c = Clasificar(cargo, anulacion: anulacion);
        Assert.Equal(SituacionFacturaBanco.NoNecesita, c.Situacion);
        Assert.Contains(c.Pistas, p => p.Puntos == ClasificadorFacturasBanco.PuntosAnulada);
        // Fuera de plazo no anula.
        Assert.Null(ClasificadorFacturasBanco.Anulacion(cargo, Leer(cargo), [devolucion with { Fecha = dia.AddDays(ClasificadorFacturasBanco.DiasDevolucion + 1) }]));
    }

    [Fact]
    public void Una_factura_del_mismo_importe_del_emisor_pasa_a_encontrada_y_de_otro_no()
    {
        var m = Cargo("04", "TRANSFERENCIA A FAVOR DE PROVEEDOR FICTICIO SL CONCEPTO Factura 2026/1030", 540m);
        var factura = new FacturaCompraBanco(9, "20261030", new DateTime(2026, 8, 1), 540m, "PROVEEDOR FICTICIO SL");
        Assert.Equal(SituacionFacturaBanco.FacturaEncontrada, Clasificar(m, encontrada: factura, delEmisor: true).Situacion);
        var otra = Clasificar(m, encontrada: factura with { Proveedor = "OTRO" }, delEmisor: false);
        Assert.NotEqual(SituacionFacturaBanco.FacturaEncontrada, otra.Situacion);
        Assert.Contains(otra.Pistas, p => p.Texto.Contains("no parece de este emisor", StringComparison.Ordinal));
        Assert.True(ServicioFacturasPendientesBanco.MismoNumero("2026/1030", "20261030"));
        Assert.False(ServicioFacturasPendientesBanco.MismoNumero("1028", "20261015"));
    }

    [Fact]
    public void La_regla_aprendida_manda_y_la_marca_de_la_linea_manda_sobre_la_regla()
    {
        var m = Cargo("03", ".COR SUMINISTROS FICTICIOS SAU ES12000A00000002 FACTURA FE26000012345");
        var regla = new ReglaEmisorSinFactura(1, TipoPatronEmisor.Nif, "A00000002", "Otro", DateTime.Now, "Pruebas");
        Assert.True(regla.Encaja(Leer(m), m.Texto));
        var conRegla = Clasificar(m, regla: regla);
        Assert.Equal(SituacionFacturaBanco.NoNecesita, conRegla.Situacion);
        Assert.Equal("Otro", conRegla.Motivo);

        var espera = new MarcaFacturaLinea(1, true, null, DateTime.Now, "Pruebas");
        var conMarca = Clasificar(m, regla: regla, marca: espera);
        Assert.Equal(SituacionFacturaBanco.FaltaFactura, conMarca.Situacion);
        Assert.Equal(100, conMarca.Confianza);

        var noNecesita = new MarcaFacturaLinea(1, false, "Préstamo", DateTime.Now, "Pruebas");
        Assert.Equal(SituacionFacturaBanco.NoNecesita, Clasificar(m, marca: noNecesita).Situacion);
    }

    [Fact]
    public void Un_regla_de_texto_encaja_por_palabras_enteras()
    {
        var regla = new ReglaEmisorSinFactura(1, TipoPatronEmisor.Texto, "COMUNIDAD INVENTADA", "Otro", DateTime.Now, null);
        var si = Cargo("03", ".RECIBO COMUNIDAD INVENTADA Nº RECIBO 0049");
        var no = Cargo("03", ".RECIBO COMUNIDADES INVENTADAS Nº RECIBO 0049");
        Assert.True(regla.Encaja(Leer(si), si.Texto));
        Assert.False(regla.Encaja(Leer(no), no.Texto));
    }

    [Fact]
    public void Los_datos_para_pedir_la_factura_llevan_fecha_importe_banco_y_texto()
    {
        var m = Cargo("04", "TRANSFERENCIA A FAVOR DE PROVEEDOR FICTICIO SL CONCEPTO Factura 2026/1030", 1234.5m);
        var datos = ClasificadorFacturasBanco.DatosParaPedir(m, Leer(m));
        Assert.Contains("04/05/2026", datos, StringComparison.Ordinal);
        Assert.Contains("1.234,50 €", datos, StringComparison.Ordinal);
        Assert.Contains("Banco ficticio", datos, StringComparison.Ordinal);
        Assert.Contains("Factura 2026/1030", datos, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100, SituacionFacturaBanco.FaltaFactura)]
    [InlineData(60, SituacionFacturaBanco.FaltaFactura)]
    [InlineData(59, SituacionFacturaBanco.Probable)]
    [InlineData(20, SituacionFacturaBanco.Probable)]
    [InlineData(19, SituacionFacturaBanco.NoNecesita)]
    public void Umbrales(int confianza, SituacionFacturaBanco esperada) => Assert.Equal(esperada, ClasificadorFacturasBanco.Umbral(confianza));

    // ---------- pagos a proveedores sin casar (2026-12-11) ----------

    private static PagoSinCasar Pago(decimal importe, decimal cubierto, params FacturaSinPagar[] facturas) =>
        new("4100001", "SUMINISTROS FICTICIOS SAU", 1, 1, new DateTime(2026, 7, 31), importe, null, cubierto, facturas);

    private static ClasificacionFacturaBanco ClasificarPago(MovimientoBancoN43 m, PagoSinCasar pago, FacturaCompraBanco? encontrada = null)
    {
        var l = Leer(m);
        var t = new TerceroEncontrado(Tercero("SUMINISTROS FICTICIOS SAU", "A00000002"), false, false);
        return ClasificadorFacturasBanco.Clasificar(new DatosFacturaBanco(m, l, t, [], encontrada, null, null, null, null, encontrada is null ? null : true, pago));
    }

    [Fact]
    public void Un_pago_a_un_proveedor_sin_facturas_sin_pagar_es_falta_factura()
    {
        var m = Cargo("03", "Recibo de SUMINISTROS FICTICIOS", 44.89m);
        var c = ClasificarPago(m, Pago(44.89m, 0m));
        Assert.Equal(SituacionFacturaBanco.FaltaFactura, c.Situacion);
        Assert.Contains(c.Pistas, p => p.Puntos == ClasificadorFacturasBanco.PuntosPagoProveedor && p.Texto.Contains("4100001", StringComparison.Ordinal));
        Assert.Contains(c.Pistas, p => p.Puntos == ClasificadorFacturasBanco.PuntosPagoSinFacturas);
        // El tercero viene de la subcuenta: no se cuenta otra vez por el nombre.
        Assert.DoesNotContain(c.Pistas, p => p.Texto.StartsWith("El nombre", StringComparison.Ordinal) || p.Texto.StartsWith("El NIF", StringComparison.Ordinal));
    }

    [Fact]
    public void Un_pago_cubierto_por_facturas_sin_pagar_de_su_subcuenta_es_factura_encontrada_aunque_tenga_muchas_pistas()
    {
        // Recibo SEPA de empresa: sin el saldo sería «Falta factura».
        var m = Cargo("03", ".COR SUMINISTROS FICTICIOS SAU ES12000A00000002 RECIBO", 124.25m);
        var c = ClasificarPago(m, Pago(124.25m, 124.25m, new FacturaSinPagar("F-9", new DateTime(2026, 7, 30), 124.25m)));
        Assert.Equal(SituacionFacturaBanco.FacturaEncontrada, c.Situacion);
        Assert.StartsWith("La factura está registrada", c.Pistas[0].Texto, StringComparison.Ordinal);
        Assert.Contains("F-9", c.Pistas[0].Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Un_pago_cubierto_solo_en_parte_dice_cuanto_falta()
    {
        var m = Cargo("12", "COMPRA EN SUMINISTROS FICTICIOS, TARJ. :*123456", 63.84m);
        var c = ClasificarPago(m, Pago(63.84m, 5.83m, new FacturaSinPagar("F-3", new DateTime(2026, 7, 1), 5.83m)));
        var saldo = Assert.Single(c.Pistas, p => p.Puntos == ClasificadorFacturasBanco.PuntosPagoParcial && p.Texto.Contains("solo cubren", StringComparison.Ordinal));
        Assert.Contains("58,01", saldo.Texto, StringComparison.Ordinal);
        Assert.Equal(SituacionFacturaBanco.FaltaFactura, c.Situacion);
    }

    [Fact]
    public void En_un_pago_a_un_proveedor_la_factura_encontrada_sin_enlazar_manda()
    {
        var m = Cargo("04", "TRANSFERENCIA A SUMINISTROS FICTICIOS", 50m);
        var c = ClasificarPago(m, Pago(50m, 0m), new FacturaCompraBanco(5, "F-50", new DateTime(2026, 7, 29), 50m, "SUMINISTROS FICTICIOS SAU"));
        Assert.Equal(SituacionFacturaBanco.FacturaEncontrada, c.Situacion);
    }
}
