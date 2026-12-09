using ProConta.Compras.Facturas;
using ProConta.Nucleo.Identificacion;

namespace ProConta.Compras.Tests;

/// <summary>
/// Propuesta del tipo de factura de compra (compras/factura-compra/tipo-de-operacion 2026-12-09): zona fiscal del proveedor, VIES, su última
/// factura, la cuenta y el IVA del PDF; y la tabla de un solo sitio que da operación, producto e ISP de cada tipo.
/// </summary>
[Trait("Area", "Compras")]
public sealed class PropuestaTipoFacturaTests
{
    private static readonly (decimal, decimal)[] Con21 = [(21m, 21m)];
    private static readonly (decimal, decimal)[] SinCuota = [(21m, 0m)];

    private static TipoFacturaCompra Tipo(ZonaFiscal? zona, (decimal, decimal)[] cuotas, string? cuenta = null, TipoFacturaCompra? ultima = null, string? vies = null, string? pdf = null) =>
        TiposFacturaCompra.Proponer(zona, vies, ultima, cuenta, cuotas, pdf).Tipo;

    [Fact]
    public void Proveedor_espanol_con_iva_es_nacional_y_sin_iva_isp()
    {
        Assert.Equal(TipoFacturaCompra.Nacional, Tipo(ZonaFiscal.Peninsula, Con21));
        Assert.Equal(TipoFacturaCompra.NacionalIsp, Tipo(ZonaFiscal.Peninsula, SinCuota));
        // Sin zona no se adivina la ISP.
        Assert.Equal(TipoFacturaCompra.Nacional, Tipo(null, SinCuota));
    }

    [Fact]
    public void La_ultima_factura_del_proveedor_manda_en_espana_salvo_una_isp_que_ahora_trae_cuota()
    {
        Assert.Equal(TipoFacturaCompra.Ticket, Tipo(ZonaFiscal.Peninsula, Con21, ultima: TipoFacturaCompra.Ticket));
        Assert.Equal(TipoFacturaCompra.DespachoAduanas, Tipo(ZonaFiscal.Peninsula, Con21, ultima: TipoFacturaCompra.DespachoAduanas));
        Assert.Equal(TipoFacturaCompra.Nacional, Tipo(ZonaFiscal.Peninsula, Con21, ultima: TipoFacturaCompra.NacionalIsp));
    }

    [Fact]
    public void El_pdf_que_habla_de_dua_o_de_ticket_lo_propone()
    {
        Assert.Equal(TipoFacturaCompra.DespachoAduanas, Tipo(ZonaFiscal.Peninsula, Con21, pdf: "Despacho de importación DUA 26ES0028"));
        Assert.Equal(TipoFacturaCompra.Ticket, Tipo(ZonaFiscal.Peninsula, Con21, pdf: "FACTURA SIMPLIFICADA nº 123"));
    }

    [Fact]
    public void Proveedor_de_la_ue_sin_iva_es_intracomunitaria_de_bienes_o_servicios_por_la_cuenta()
    {
        Assert.Equal(TipoFacturaCompra.IntraBienes, Tipo(ZonaFiscal.UnionEuropea, SinCuota, cuenta: "6020000"));
        Assert.Equal(TipoFacturaCompra.IntraServicios, Tipo(ZonaFiscal.UnionEuropea, SinCuota, cuenta: "6230000"));
        // Sin cuenta: la de su última factura; sin ella, servicios.
        Assert.Equal(TipoFacturaCompra.IntraBienes, Tipo(ZonaFiscal.UnionEuropea, SinCuota, ultima: TipoFacturaCompra.IntraBienes));
        Assert.Equal(TipoFacturaCompra.IntraServicios, Tipo(ZonaFiscal.UnionEuropea, SinCuota));
    }

    [Fact]
    public void Proveedor_de_la_ue_con_iva_espanol_lo_ha_cobrado_por_error_y_con_otro_tipo_es_iva_de_su_pais()
    {
        var p = TiposFacturaCompra.Proponer(ZonaFiscal.UnionEuropea, "VALIDO", null, "6290000", Con21, null);
        Assert.Equal((TipoFacturaCompra.IntraServicios, true), (p.Tipo, p.IvaCobradoPorError));
        Assert.Equal(TipoFacturaCompra.IvaOtroPais, Tipo(ZonaFiscal.UnionEuropea, [(23m, 23m)]));
        Assert.Equal(TipoFacturaCompra.IvaOtroPais, Tipo(ZonaFiscal.UnionEuropea, SinCuota, vies: "NO VIES"));
    }

    [Fact]
    public void Proveedor_de_fuera_de_la_ue_o_canarias_es_importacion_de_bienes_o_servicios()
    {
        Assert.Equal(TipoFacturaCompra.ImportacionBienes, Tipo(ZonaFiscal.FueraUe, SinCuota, cuenta: "6000000"));
        Assert.Equal(TipoFacturaCompra.ServiciosFueraUe, Tipo(ZonaFiscal.FueraUe, SinCuota, cuenta: "6290000"));
        Assert.Equal(TipoFacturaCompra.ServiciosFueraUe, Tipo(ZonaFiscal.Canarias, SinCuota));
    }

    [Fact]
    public void Los_botones_de_cada_zona()
    {
        Assert.Equal([TipoFacturaCompra.Nacional, TipoFacturaCompra.Ticket, TipoFacturaCompra.NacionalIsp, TipoFacturaCompra.DespachoAduanas], TiposFacturaCompra.DeZona(ZonaFiscal.Peninsula));
        Assert.Equal([TipoFacturaCompra.IntraBienes, TipoFacturaCompra.IntraServicios, TipoFacturaCompra.IvaOtroPais], TiposFacturaCompra.DeZona(ZonaFiscal.UnionEuropea));
        Assert.Equal([TipoFacturaCompra.ImportacionBienes, TipoFacturaCompra.ServiciosFueraUe], TiposFacturaCompra.DeZona(ZonaFiscal.FueraUe));
        Assert.Equal(9, TiposFacturaCompra.DeZona(null).Count);
    }

    [Theory]
    [InlineData(TipoFacturaCompra.Nacional, OperacionCompra.Nacional, false)]
    [InlineData(TipoFacturaCompra.Ticket, OperacionCompra.Nacional, false)]
    [InlineData(TipoFacturaCompra.NacionalIsp, OperacionCompra.Nacional, true)]
    [InlineData(TipoFacturaCompra.IntraBienes, OperacionCompra.Intracomunitaria, false)]
    [InlineData(TipoFacturaCompra.IntraServicios, OperacionCompra.Intracomunitaria, false)]
    [InlineData(TipoFacturaCompra.ServiciosFueraUe, OperacionCompra.Importacion, true)]
    [InlineData(TipoFacturaCompra.ImportacionBienes, OperacionCompra.Importacion, true)]
    public void Operacion_e_isp_salen_del_tipo_y_la_tabla_inversa_devuelve_el_tipo(TipoFacturaCompra tipo, OperacionCompra operacion, bool isp)
    {
        var (op, producto, i) = TiposFacturaCompra.Campos(tipo, ProductoCompra.Bienes);
        Assert.Equal((operacion, isp), (op, i));
        // La tabla inversa (la de la migración) da el mismo tipo salvo el ticket, que no se distinguía.
        var esperado = tipo == TipoFacturaCompra.Ticket ? TipoFacturaCompra.Nacional : tipo;
        Assert.Equal(esperado, TiposFacturaCompra.DesdeCampos(op, producto, i));
    }

    [Fact]
    public void El_ticket_lleva_nuestro_nif_si_el_pdf_trae_el_de_la_empresa()
    {
        Assert.True(PropuestaTipoCompra.ContieneNif("CLIENTE: B-61.465.332 Total 50,00", "ESB61465332"));
        Assert.False(PropuestaTipoCompra.ContieneNif("Total 50,00", "B61465332"));
        var f = new FacturaCompra { Ejercicio = new("T01", 9001, 2026), RutaPdf = @"X:\f.pdf", Md5 = new string('a', 32), CuentaGasto = "6290000" };
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, 41.32m, 8.68m));
        var datos = new DatosPropuestaCompra(ZonaFiscal.Peninsula, null, TipoFacturaCompra.Ticket, null, "B61465332", 300m);
        PropuestaTipoCompra.Aplicar(f, datos, "TICKET sin cliente");
        Assert.Equal((TipoFacturaCompra.Ticket, false), (f.TipoFactura, f.LlevaNuestroNif));
        PropuestaTipoCompra.Aplicar(f, datos, "TICKET cliente B61465332");
        Assert.True(f.LlevaNuestroNif);
    }

    [Fact]
    public void Es_activo_con_cuenta_del_grupo_2_y_base_por_encima_del_minimo()
    {
        Assert.True(PropuestaTipoCompra.ProponerActivo("2170000", 600m, 300m));
        Assert.False(PropuestaTipoCompra.ProponerActivo("2170000", 85m, 300m));
        Assert.False(PropuestaTipoCompra.ProponerActivo("6290000", 3400m, 300m));
    }
}
