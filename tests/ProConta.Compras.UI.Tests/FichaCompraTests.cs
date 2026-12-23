using ProConta.UI.Base.Formato;
using ProConta.Compras.Facturas;
using ProConta.Compras.UI.VistaModelos;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Nucleo.Contexto;

namespace ProConta.Compras.UI.Tests;

/// <summary>Ficha de la factura de compra sin ventanas: cálculos, confianza «Manual», importación y lo que se guarda.</summary>
[Trait("Area", "Compras")]
public sealed class FichaCompraTests
{
    private static readonly ContextoSociedadEjercicio Ctx = new("T01", 9001, 2026);
    private static readonly ProveedorFicha Proveedor = new(7, 70, "B61465332", "Ficticio S.L.");
    private const string Log = """{"version":1,"confianza":0.95,"candidato":{"ConfianzaNif":1.0,"ConfianzaNumero":0.7,"ConfianzaFecha":0.4,"ConfianzaImportes":0.95},"advertencias":[]}""";

    private static FacturaCompra Factura()
    {
        var f = new FacturaCompra
        {
            IdRegistro = 5, Ejercicio = Ctx, RutaPdf = @"X:\D\2026\Proveedores\Ficticio\f.pdf", Md5 = "0123456789abcdef0123456789abcdef", Carpeta = "Ficticio",
            IdProveedor = 7, CuentaContableProveedor = "4000007", NifProveedor = "B61465332", NumeroFactura = "FV1", Fecha = new DateTime(2026, 2, 10),
            Concepto = "Ficticio S.L. Fact: FV1", BaseImponible = 150m, CuotaIva = 26m, ImporteTotal = 176m, Log = Log, Version = 3
        };
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 10m, 50m, 5m));
        f.Desgloses.Add(new DesgloseFacturaCompra(2, 21m, 100m, 21m));
        return f;
    }

    private static readonly ProveedorFicha ConFormaPago = new(8, 80, "B12345674", "Otro S.L.", 4, ProductoCompra.Servicios);
    private static readonly TipoRetencionCompra[] Retenciones =
        [new(19m, "Alquiler de locales comerciales", ClaseRetencion.Arrendamientos), new(15m, "Tipo general", ClaseRetencion.Profesionales), new(7m, "Tipo reducido por inicio de actividad", ClaseRetencion.Profesionales)];

    private static FichaCompraVM Ficha(FacturaCompra? f = null, bool soloLectura = false, IReadOnlyList<FilaFacturaCompra>? otras = null) =>
        new(f ?? Factura(), [Proveedor, ConFormaPago], [new("6000000 · Compras", "6000000")], [new CentroCoste(3, "T01", null, "3", "COCHES", true, true, 0, "3")], otras ?? [], soloLectura,
            tiposIva: [21m, 10m, 4m], formasPago: [(3, "Transferencia"), (4, "Recibo domiciliado")], tiposRetencion: Retenciones);

    [Fact]
    public void La_retencion_se_elige_de_los_tipos_y_rellena_porcentaje_y_clase()
    {
        var f = Ficha();
        Assert.Equal(["Sin retención", "19 % · Alquiler de locales comerciales", "15 % · Tipo general", "7 % · Tipo reducido por inicio de actividad"], f.TiposRetencion.Select(t => t.Texto));
        Assert.Equal("Sin retención", f.TipoRetencion.Texto);
        f.TipoRetencion = f.TiposRetencion[1];
        Assert.True(f.TieneCambios);
        Assert.Equal(28.5m, f.RetencionCalculada);
        var g = f.Construir();
        Assert.Equal((19m, ClaseRetencion.Arrendamientos, 28.5m), (g.PorcentajeRetencion!.Value, g.ClaseRetencion!.Value, g.ImporteRetencion!.Value));
        f.TipoRetencion = f.TiposRetencion[0];
        Assert.Null(f.Construir().ImporteRetencion);

        // Un porcentaje que no está en la tabla se sigue viendo.
        var vieja = Factura();
        vieja.PorcentajeRetencion = 12m;
        vieja.ImporteRetencion = 18m;
        vieja.ClaseRetencion = ClaseRetencion.Profesionales;
        Assert.Equal("12 % · no está en la tabla", Ficha(vieja).TipoRetencion.Texto);
    }

    [Fact]
    public void El_producto_sale_del_tipo_o_del_proveedor()
    {
        // compras/factura-compra/tipo-de-operacion 2026-12-09: ya no hay selector de producto; lo fija el tipo y, en los que no lo fijan, el proveedor.
        var f = Ficha();
        Assert.Equal(ProductoCompra.Bienes, f.Construir().Producto);
        Assert.False(f.TieneCambios);
        f.Nif = "B12345674";
        Assert.Equal(ProductoCompra.Servicios, f.Construir().Producto);
        f.Tipo = TipoFacturaCompra.IntraBienes;
        Assert.Equal((OperacionCompra.Intracomunitaria, ProductoCompra.Bienes), (f.Construir().Operacion, f.Construir().Producto));
        f.Tipo = TipoFacturaCompra.ServiciosFueraUe;
        Assert.Equal((OperacionCompra.Importacion, ProductoCompra.Servicios, true), (f.Construir().Operacion, f.Construir().Producto, f.Construir().InversionSujetoPasivo));
    }

    [Fact]
    public void La_forma_de_pago_se_elige_del_catalogo_y_se_propone_la_del_proveedor()
    {
        var f = Ficha();
        Assert.Equal(["Sin forma de pago", "Transferencia", "Recibo domiciliado"], f.FormasPago.Select(x => x.Texto));
        Assert.Null(f.FormaPago.Valor);
        f.FormaPago = f.FormasPago[1];
        Assert.True(f.TieneCambios);
        Assert.Equal((byte)3, f.Construir().IdFormaPago);

        var otra = Ficha();
        otra.Nif = "B12345674";
        Assert.Equal("Recibo domiciliado", otra.FormaPago.Texto);
        Assert.Equal((byte)4, otra.Construir().IdFormaPago);

        // Ya elegida, cambiar de proveedor no la pisa.
        f.Nif = "B12345674";
        Assert.Equal("Transferencia", f.FormaPago.Texto);

        // Al abrir una factura del proveedor sin forma de pago, se propone la suya sin dejar cambios.
        var suya = Factura();
        suya.IdProveedor = 8;
        suya.NifProveedor = "B12345674";
        var abierta = Ficha(suya);
        Assert.Equal("Recibo domiciliado", abierta.FormaPago.Texto);
        Assert.False(abierta.TieneCambios);
        Assert.Equal("Sin forma de pago", Ficha(suya, soloLectura: true).FormaPago.Texto);

        var vieja = Factura();
        vieja.IdFormaPago = 9;
        Assert.Equal("Forma de pago 9 (ya no existe)", Ficha(vieja).FormaPago.Texto);
    }

    [Fact]
    public void Al_abrir_no_hay_cambios_y_la_confianza_sale_del_log()
    {
        var f = Ficha();
        Assert.False(f.TieneCambios);
        Assert.Equal(("100 %", "alta"), (f.ConfianzaNif.Texto, f.ConfianzaNif.Nivel));
        Assert.Equal("media", f.ConfianzaNumero.Nivel);
        Assert.Equal("baja", f.ConfianzaFecha.Nivel);
        Assert.Equal("Ficticio S.L.", f.NombreProveedor);
        Assert.Null(f.Descuadre);
    }

    [Fact]
    public void Cambiar_un_campo_lo_marca_como_manual_y_deja_cambios()
    {
        var f = Ficha();
        f.Numero = "FV-2";
        Assert.True(f.TieneCambios);
        Assert.Equal("Manual", f.ConfianzaNumero.Texto);
        Assert.Equal("FV2", f.Construir().NumeroFactura);
    }

    [Fact]
    public void Volver_a_reconocer_cambia_el_proveedor_que_tiene_otro_nif()
    {
        // La factura quedó con el proveedor 7 (B61465332) por la carpeta, pero el PDF trae otro NIF (compras/pantallas 2026-12-12).
        var factura = Factura();
        factura.NifProveedor = "B12345674";
        var f = Ficha(factura);
        Assert.True(f.ProveedorConOtroNif);
        var leida = Factura();
        leida.NifProveedor = "B12345674";
        leida.IdProveedor = null;
        f.AplicarLectura(leida);
        Assert.False(f.ProveedorConOtroNif);
        Assert.Equal(8, f.Construir().IdProveedor);

        // Un NIF sin proveedor deja la ficha sin él, para darlo de alta.
        var otra = Factura();
        otra.NifProveedor = "B99999999";
        var g = Ficha(otra);
        var sinFicha = Factura();
        sinFicha.NifProveedor = "B99999999";
        g.AplicarLectura(sinFicha);
        Assert.False(g.HayProveedor);

        // Con el mismo NIF se queda el que tenía.
        var h = Ficha();
        Assert.False(h.ProveedorConOtroNif);
        h.AplicarLectura(Factura());
        Assert.Equal(7, h.Construir().IdProveedor);
    }

    [Fact]
    public void Volver_a_reconocer_deja_cambios_con_la_confianza_de_la_nueva_lectura_no_manual()
    {
        var f = Ficha();
        f.Numero = "FV-2";
        var leida = Factura();
        leida.Log = """{"version":1,"confianza":1.0,"candidato":{"ConfianzaNif":1.0,"ConfianzaNumero":1.0,"ConfianzaFecha":1.0,"ConfianzaImportes":0.97,"CamposPlantilla":["fecha"]},"advertencias":[]}""";
        f.AplicarLectura(leida);
        Assert.True(f.TieneCambios);
        Assert.Equal("100 % plantilla", f.ConfianzaFecha.Texto);
        Assert.Equal("100 %", f.ConfianzaNumero.Texto);
        Assert.Equal("97 %", f.ConfianzaImportes.Texto);
        // Lo que se guarda es la nueva lectura: al volver a abrirla se ve la misma confianza.
        Assert.Equal(leida.Log, f.Construir().Log);
    }

    [Fact]
    public void La_cuenta_de_gasto_de_un_activo_pone_su_centro_si_no_hay_y_avisa_si_hay_otro()
    {
        // activos 2026-11-17 20:35: 6250001 es del Piso A (centro 300); 6280001, del Piso A y del Piso B; 6290001, de ninguno.
        var activos = new Dictionary<string, IReadOnlyList<ActivoDeCuenta>>
        {
            ["6250001"] = [new(1, "Piso A", 300)],
            ["6280001"] = [new(1, "Piso A", 300), new(2, "Piso B", 301)],
        };
        FichaCompraVM Nueva()
        {
            var sin = Factura();
            sin.CuentaGasto = null;
            sin.IdCentroCoste = null;
            return new(sin, [Proveedor], [new("6250001 · Seguro Piso A", "6250001"), new("6280001 · Luz edificio", "6280001"), new("6290001 · Otros", "6290001")],
                [new CentroCoste(300, "T01", null, "300", "Piso A", true, true, 0, "300"), new CentroCoste(301, "T01", null, "301", "Piso B", true, true, 0, "301")],
                [], false, tiposIva: [21m], activosCuentas: activos);
        }

        var f = Nueva();
        f.CodigoCuentaGasto = "6250001";
        Assert.Equal(300, f.Construir().IdCentroCoste);
        Assert.DoesNotContain(f.Avisos, a => a.Contains("activo", StringComparison.Ordinal));
        // Se puede cambiar; al volver a elegir la cuenta, el centro elegido se queda y sale el aviso, que no bloquea.
        f.CentroCoste = f.CentrosCoste.First(c => c.Valor == 301);
        f.CodigoCuentaGasto = "6290001";
        f.CodigoCuentaGasto = "6250001";
        Assert.Equal(301, f.Construir().IdCentroCoste);
        Assert.Contains(f.Avisos, a => a.Contains("«Piso A»", StringComparison.Ordinal));

        // Subcuenta de dos activos o de ninguno: nada.
        var g = Nueva();
        g.CodigoCuentaGasto = "6280001";
        Assert.Null(g.Construir().IdCentroCoste);
        g.CodigoCuentaGasto = "6290001";
        Assert.Null(g.Construir().IdCentroCoste);
        Assert.DoesNotContain(g.Avisos, a => a.Contains("activo", StringComparison.Ordinal));
    }

    [Fact]
    public void Volver_a_reconocer_pone_la_cuenta_de_gasto_del_proveedor_si_no_habia_y_no_cambia_la_elegida()
    {
        var sin = Factura();
        sin.CuentaGasto = null;
        sin.IdCentroCoste = null;
        var f = Ficha(sin);
        var leida = Factura();
        leida.CuentaGasto = "6230000";
        leida.IdCentroCoste = 3;
        f.AplicarLectura(leida);
        Assert.Equal(("6230000", 3), (f.Construir().CuentaGasto, f.Construir().IdCentroCoste));

        var con = Factura();
        con.CuentaGasto = "6290001";
        var g = Ficha(con);
        g.AplicarLectura(leida);
        Assert.Equal("6290001", g.Construir().CuentaGasto);
    }

    [Fact]
    public void Asignar_por_texto_clave_sale_en_los_campos_con_valor_que_no_puso_un_texto_clave()
    {
        // compras/pantallas 2026-12-23 08:15 (2): el enlace abre «Añadir texto clave» con solo la casilla de ese campo.
        var con = Factura();
        con.CuentaGasto = "6000000";
        con.IdCentroCoste = 3;
        con.ConceptoAbreviado = "Compras";
        var f = Ficha(con);
        (string? Texto, string? Campo)? pedido = null;
        f.AnadirTextoClave = (_, texto, campo) => { pedido = (texto, campo); return Task.CompletedTask; };
        f.VerTextosClave = (_, _) => Task.CompletedTask;
        f.PonerTextosClave(new TextosClaveFactura([], new AsignacionTextosClave(null, null, false, false, [])));
        Assert.Equal((true, true, true), (f.VerAsignarCuenta, f.VerAsignarCentro, f.VerAsignarAbreviado));
        f.AsignarTextoClaveCommand.Execute("centro");
        Assert.Equal((null, "centro"), pedido);

        // La cuenta la ha puesto un texto clave: sale su marca y no el enlace.
        var clave = new TextoClaveCompra(1, "Carrer de Càdiz", null, "6000000", "Compras", true, null, null, 7);
        f.PonerTextosClave(new TextosClaveFactura([clave], new AsignacionTextosClave("6000000", null, false, false, []) { TextoCuenta = clave }));
        Assert.Equal((true, false, true), (f.HayMarcaCuenta, f.VerAsignarCuenta, f.VerAsignarCentro));
        Assert.False(f.AsignarTextoClaveCommand.CanExecute("cuenta"));

        // Campo vacío: no hay qué asignar.
        f.ConceptoAbreviado = "";
        Assert.False(f.VerAsignarAbreviado);

        // Solo lectura: no sale.
        var lectura = Ficha(con, soloLectura: true);
        lectura.AnadirTextoClave = f.AnadirTextoClave;
        lectura.VerTextosClave = f.VerTextosClave;
        lectura.PonerTextosClave(new TextosClaveFactura([], new AsignacionTextosClave(null, null, false, false, [])));
        Assert.False(lectura.VerAsignarCuenta || lectura.VerAsignarCentro || lectura.VerAsignarAbreviado);
    }

    [Fact]
    public void El_abreviado_propuesto_sigue_al_concepto_tambien_con_el_formato_antiguo()
    {
        // compras/pantallas 2026-12-23 08:15 (4): sin espacios y con la inicial de cada palabra en mayúscula; un abreviado guardado con el
        // formato de antes (con espacios) sigue contando como propuesto y se recalcula al cambiar el concepto.
        var f = Ficha();
        f.ConceptoFactura = "Tarifa de servicio de anfitrión";
        Assert.Equal("TarifaDeServicioDeAnfitrión", f.ConceptoAbreviado);
        var vieja = Factura();
        vieja.ConceptoFactura = "Reparación caldera";
        vieja.ConceptoAbreviado = "Reparación caldera";
        var g = Ficha(vieja);
        g.ConceptoFactura = "Revisión anual caldera";
        Assert.Equal("RevisiónAnualCaldera", g.ConceptoAbreviado);
        // Uno escrito a mano no se toca.
        g.ConceptoAbreviado = "Mantenimiento";
        g.ConceptoFactura = "Otra cosa";
        Assert.Equal("Mantenimiento", g.ConceptoAbreviado);
    }

    [Fact]
    public void El_abreviado_por_defecto_del_proveedor_gana_al_del_concepto_leido()
    {
        var conDefecto = Proveedor with { ConceptoAbreviadoDefecto = "Asesoría mensual" };
        var f = new FichaCompraVM(Factura(), [conDefecto, ConFormaPago], [new("6000000 · Compras", "6000000")], [], [], false,
            tiposIva: [21m, 10m, 4m], formasPago: [(3, "Transferencia")], tiposRetencion: Retenciones);
        var leida = Factura();
        leida.ConceptoFactura = "Asesoramiento contable del mes de agosto";
        leida.ConceptoAbreviado = "Asesoría mensual"; // lo pone el servicio al leer
        f.AplicarLectura(leida);
        Assert.Equal(("Asesoramiento contable del mes de agosto", "Asesoría mensual"), (f.ConceptoFactura, f.ConceptoAbreviado));
        // Cambiar el concepto no le quita el abreviado del proveedor.
        f.ConceptoFactura = "Otra cosa";
        Assert.Equal("Asesoría mensual", f.ConceptoAbreviado);
    }

    [Fact]
    public void La_razon_social_consultada_al_abrir_sale_bajo_el_nif_si_no_ha_cambiado()
    {
        var sin = Factura();
        sin.IdProveedor = null;
        sin.NifProveedor = "ESN2763708A";
        var f = Ficha(sin);
        Assert.Equal("Ningún proveedor de la empresa tiene este NIF.", f.AvisoProveedor);
        f.RazonSocialConsultada("ESN2763708A", "VENDEDOR FICTICIO SARL");
        Assert.Equal("VENDEDOR FICTICIO SARL", f.RazonSocialAeat);
        Assert.False(f.TieneCambios);
        f.RazonSocialConsultada("B00000000", "OTRA");
        Assert.Equal("VENDEDOR FICTICIO SARL", f.RazonSocialAeat);
    }

    [Theory]
    [InlineData("HANNA INSTRUMENTS SL", "Hanna", "HANNA INSTRUMENTS SL (Hanna)")]
    [InlineData("HANNA INSTRUMENTS SL", null, "HANNA INSTRUMENTS SL")]
    [InlineData("HANNA INSTRUMENTS SL", "hanna instruments sl", "HANNA INSTRUMENTS SL")]
    public void El_proveedor_se_ve_con_su_razon_social_y_su_nombre_comercial(string razon, string? comercial, string esperado) =>
        Assert.Equal(esperado, (Proveedor with { RazonSocial = razon, NombreComercial = comercial }).NombreCompleto);

    [Fact]
    public void El_boton_del_nombre_comercial_sale_cuando_la_pantalla_pone_la_accion()
    {
        var f = Ficha();
        var avisos = new List<string?>();
        f.PropertyChanged += (_, e) => avisos.Add(e.PropertyName);
        Assert.False(f.PuedeEditarNombreComercial);
        f.EditarNombreComercial = _ => Task.CompletedTask;
        Assert.True(f.PuedeEditarNombreComercial);
        Assert.Contains(nameof(FichaCompraVM.PuedeEditarNombreComercial), avisos);
    }

    [Fact]
    public void La_marca_vies_sale_solo_con_un_nif_comunitario()
    {
        var de = Factura();
        de.IdProveedor = null;
        de.NifProveedor = "DE123456789";
        var f = Ficha(de);
        Assert.Equal("VIES ?", f.MarcaVies);
        f.ViesConsultado("DE123456789", true);
        Assert.Equal("VIES", f.MarcaVies);
        f.ViesConsultado("DE123456789", false);
        Assert.Equal("NO VIES", f.MarcaVies);
        Assert.Null(Ficha().MarcaVies);
    }

    [Fact]
    public void Escribir_el_total_de_un_tipo_reparte_base_e_iva()
    {
        var f = Ficha();
        var d = f.Desgloses.Single(x => x.TipoValor == 21m);
        Assert.Equal(Formatos.Importe(121m), d.Total);
        d.Total = "242";
        Assert.Equal((200m, 42m), (d.BaseValor, d.CuotaValor));
        d.Total = "100";
        Assert.Equal((82.64m, 17.36m), (d.BaseValor, d.CuotaValor));
    }

    [Fact]
    public void Los_importes_se_suman_por_tipo_con_retencion_y_suplido_y_se_avisa_si_no_cuadran()
    {
        var f = Ficha();
        f.ConRetencion = true;
        f.PorcentajeRetencion = "15";
        f.Suplido = "10";
        Assert.Equal(150m, f.BaseCalculada);
        Assert.Equal(26m, f.CuotaCalculada);
        Assert.Equal(22.5m, f.RetencionCalculada);
        Assert.Equal("15 % · Tipo general", f.TipoRetencion.Texto);
        Assert.Equal(163.5m, f.TotalCalculado);
        Assert.NotNull(f.Descuadre);
        f.Total = "163,50";
        Assert.Null(f.Descuadre);
        var g = f.Construir();
        Assert.Equal((150m, 26m, 22.5m, 10m, 163.5m), (g.BaseImponible!.Value, g.CuotaIva!.Value, g.ImporteRetencion!.Value, g.Suplido!.Value, g.ImporteTotal!.Value));
        Assert.Equal(ClaseRetencion.Profesionales, g.ClaseRetencion);
        Assert.True(g.Cuadra);
    }

    [Fact]
    public void En_importacion_de_bienes_hay_un_solo_importe_sin_iva()
    {
        var f = Ficha();
        f.Tipo = TipoFacturaCompra.ImportacionBienes;
        Assert.True(f.EsImportacion);
        f.ImporteUnico = "300";
        f.Total = "300";
        var g = f.Construir();
        Assert.Equal((300m, 0m), (g.BaseImponible!.Value, g.CuotaIva!.Value));
        Assert.Equal([(0m, 300m, 0m)], g.Desgloses.Select(d => (d.TipoIva, d.BaseImponible, d.CuotaIva)));
        Assert.True(g.ImportacionSinIva);
        Assert.Equal(TipoFacturaCompra.ImportacionBienes, g.TipoFactura);
    }

    [Fact]
    public void El_despacho_de_aduanas_suma_el_iva_del_dua_y_los_aranceles_al_total()
    {
        var f = Ficha();
        f.Tipo = TipoFacturaCompra.DespachoAduanas;
        Assert.True(f.EsDespacho);
        f.NumeroDua = "26ES00281110123456";
        f.BaseDua = "1000";
        f.CuotaDua = "210";
        f.Aranceles = "35";
        Assert.Equal(176m + 245m, f.TotalCalculado);
        var g = f.Construir();
        Assert.Equal(("26ES00281110123456", 1000m, 210m, 35m, FacturaCompra.CuentaArancelesPorDefecto),
            (g.NumeroDua, g.BaseImportacion!.Value, g.CuotaImportacion!.Value, g.Aranceles!.Value, g.CuentaAranceles));
        // Otro tipo no guarda el DUA.
        f.Tipo = TipoFacturaCompra.Nacional;
        Assert.Null(f.Construir().NumeroDua);
    }

    /// <summary>Despacho de Correos K00290626000366: 22,22 de IVA de importación leídos como tramo al 0 % y los honorarios al 21 %.</summary>
    private static FacturaCompra DespachoCorreos()
    {
        const string log = """{"version":1,"confianza":0.7,"candidato":{"ConfianzaNif":1.0,"ConfianzaNumero":1.0,"ConfianzaFecha":1.0,"ConfianzaImportes":0.7},"advertencias":["El desglose suma 12,85, pero el total etiquetado es 35,07.","22,22 del total no llevan IVA (exentos o fuera de base imponible): se ponen en un tramo al 0 %; compruébalo en el PDF."]}""";
        var f = Factura();
        f.NumeroFactura = "K00290626000366";
        (f.BaseImponible, f.CuotaIva, f.ImporteTotal, f.Log, f.CuentaGasto) = (32.84m, 2.23m, 35.07m, log, "6299005");
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, 10.62m, 2.23m));
        f.Desgloses.Add(new DesgloseFacturaCompra(2, 0m, 22.22m, 0m));
        return f;
    }

    [Fact]
    public void Al_pasar_a_despacho_de_aduanas_el_tramo_al_0_pasa_al_dua_y_no_sale_el_aviso_del_desglose()
    {
        var f = Ficha(DespachoCorreos());
        // Como nacional, el aviso del reconocimiento se queda tal cual.
        Assert.Contains(f.Avisos, a => a.StartsWith("El desglose suma 12,85", StringComparison.Ordinal));
        f.LeerTextoPdf = () => Task.FromResult<string?>("Despacho de aduanas · DUA 26ES 0028 1110 123456 · IVA importación 22,22");
        f.Tipo = TipoFacturaCompra.DespachoAduanas;
        // El tramo al 0 % sale del desglose; su importe es el IVA del DUA y la base, IVA / 0,21.
        Assert.Equal([(21m, 10.62m, 2.23m)], f.Desgloses.Select(d => (d.TipoValor!.Value, d.BaseValor!.Value, d.CuotaValor!.Value)));
        Assert.Equal((Formatos.Importe(22.22m), Formatos.Importe(105.81m), "26ES00281110123456"), (f.CuotaDua, f.BaseDua, f.NumeroDua));
        Assert.Equal(35.07m, f.TotalCalculado);
        Assert.Null(f.Descuadre);
        // Ni «el desglose suma…» ni «tramo al 0 %»: una nota de lo que ha pasado al DUA.
        Assert.DoesNotContain(f.Avisos, ReglasDua.EsAvisoParteSinIva);
        Assert.Contains("22,22 € pasan a IVA de importación del DUA.", f.Avisos);
        var g = f.Construir();
        Assert.Equal((10.62m, 2.23m, 35.07m, 105.81m, 22.22m), (g.BaseImponible!.Value, g.CuotaIva!.Value, g.ImporteTotal!.Value, g.BaseImportacion!.Value, g.CuotaImportacion!.Value));
        Assert.True(g.Cuadra);
        Assert.Empty(g.Pendiente());
        // La base del DUA se puede cambiar; volver a otro tipo no lo deshace.
        f.BaseDua = "110";
        Assert.Equal(110m, f.Construir().BaseImportacion);
        f.Tipo = TipoFacturaCompra.Nacional;
        Assert.Single(f.Desgloses);
    }

    /// <summary>
    /// Reparación de Miele en garantía: la lectura tomó «Importe total 146,58» (antes de «Cubierto por garantía») y dejó 31,22 en un tramo al 0 %;
    /// el operador lo corrige a 95,34 + 20,02 = 115,36 (compras/pantallas 2026-12-12 12:28).
    /// </summary>
    [Fact]
    public void Con_los_importes_corregidos_y_la_ficha_cuadrada_no_salen_los_avisos_de_importes_de_la_lectura()
    {
        const string log = """{"version":1,"confianza":0.82,"candidato":{"ConfianzaNif":1.0,"ConfianzaNumero":1.0,"ConfianzaFecha":1.0,"ConfianzaImportes":0.7},"advertencias":["El desglose suma 115,36, pero el total etiquetado es 146,58.","31,22 del total no llevan IVA (exentos o fuera de base imponible): se ponen en un tramo al 0 %; compruébalo en el PDF."]}""";
        var leida = Factura();
        (leida.BaseImponible, leida.CuotaIva, leida.ImporteTotal, leida.Log) = (126.56m, 20.02m, 146.58m, log);
        leida.Desgloses.Clear();
        leida.Desgloses.Add(new DesgloseFacturaCompra(1, 0m, 31.22m, 0m));
        leida.Desgloses.Add(new DesgloseFacturaCompra(2, 21m, 95.34m, 20.02m));

        // Tal como se leyó (cuadra con el tramo al 0 %), los avisos se ven.
        var f = Ficha(leida);
        Assert.Null(f.Descuadre);
        Assert.Equal(2, f.Avisos.Count(ReglasDua.EsAvisoParteSinIva));

        // El operador quita el tramo al 0 % y escribe el total: la ficha cuadra y los avisos desaparecen.
        f.QuitarTipo(f.Desgloses.First(d => d.TipoValor == 0m));
        f.Total = "115,36";
        Assert.Null(f.Descuadre);
        Assert.DoesNotContain(f.Avisos, ReglasDua.EsAvisoParteSinIva);

        // Guardada así y vuelta a abrir (sin marcas de esta sesión), siguen sin salir.
        var guardada = f.Construir();
        Assert.DoesNotContain(Ficha(guardada).Avisos, ReglasDua.EsAvisoParteSinIva);

        // Si no cuadra, vuelven: entonces sí ayudan.
        f.Total = "146,58";
        Assert.NotNull(f.Descuadre);
        Assert.Contains(f.Avisos, ReglasDua.EsAvisoParteSinIva);
    }

    [Fact]
    public void Con_el_dua_ya_escrito_el_despacho_no_toca_el_desglose()
    {
        var factura = DespachoCorreos();
        factura.NumeroDua = "26ES00281110999999";
        var f = Ficha(factura);
        f.Tipo = TipoFacturaCompra.DespachoAduanas;
        Assert.Equal(2, f.Desgloses.Count);
        Assert.Equal(("", ""), (f.CuotaDua, f.BaseDua));
        Assert.Contains(f.Avisos, ReglasDua.EsAvisoParteSinIva);
    }

    [Fact]
    public void Un_despacho_leido_con_el_tramo_al_0_lo_pasa_al_dua_al_abrirlo_y_suma_varios_tramos()
    {
        var factura = DespachoCorreos();
        factura.TipoFactura = TipoFacturaCompra.DespachoAduanas;
        factura.Desgloses[1] = new DesgloseFacturaCompra(2, 0m, 20m, 0m);
        factura.Desgloses.Add(new DesgloseFacturaCompra(3, 0m, 2.22m, 0m));
        var f = Ficha(factura);
        Assert.Equal((Formatos.Importe(22.22m), Formatos.Importe(105.81m)), (f.CuotaDua, f.BaseDua));
        Assert.Single(f.Desgloses);
        Assert.True(f.TieneCambios);
        Assert.Null(f.Descuadre);
    }

    [Fact]
    public void Los_botones_de_tipo_son_los_de_la_zona_y_ver_todos_los_ensena_todos()
    {
        var ue = new ProveedorFicha(9, 90, "DE123456789", "Lieferant GmbH") { ZonaFiscal = Nucleo.Identificacion.ZonaFiscal.UnionEuropea };
        var f = new FichaCompraVM(Factura(), [Proveedor, ue], [new("6000000 · Compras", "6000000")], [], [], false, tiposIva: [21m, 10m, 4m]);
        f.Nif = "DE123456789";
        Assert.Equal([TipoFacturaCompra.IntraBienes, TipoFacturaCompra.IntraServicios, TipoFacturaCompra.IvaOtroPais],
            f.BotonesTipo.Select(b => b.Tipo).Where(t => t != TipoFacturaCompra.Nacional).Take(3));
        // Con IVA español en una intracomunitaria se propone «IVA cobrado por error» (compras/factura-compra/tipo-de-operacion).
        Assert.True(TiposFacturaCompra.EsIntracomunitaria(f.Tipo));
        Assert.True(f.IvaCobradoPorError);
        Assert.True(f.HayMotivoTipo);
        f.VerTodosTiposCommand.Execute(null);
        Assert.Equal(9, f.BotonesTipo.Count);
        Assert.Single(f.BotonesTipo, b => b.Elegido);
        // Elegido a mano, cambiar la cuenta ya no lo cambia.
        f.ElegirTipoCommand.Execute(f.BotonesTipo.Single(b => b.Tipo == TipoFacturaCompra.IvaOtroPais));
        Assert.Equal(TipoFacturaCompra.IvaOtroPais, f.Tipo);
        Assert.False(f.HayMotivoTipo);
        Assert.False(f.IvaCobradoPorError);
    }

    [Fact]
    public void Lleva_nuestro_nif_solo_cuenta_en_los_tickets()
    {
        var f = Ficha();
        f.LlevaNuestroNif = false;
        Assert.True(f.Construir().LlevaNuestroNif);
        f.Tipo = TipoFacturaCompra.Ticket;
        f.LlevaNuestroNif = false;
        Assert.False(f.Construir().LlevaNuestroNif);
        Assert.True(f.Construir().SinLibro);
    }

    [Fact]
    public void La_rectificativa_hereda_el_tipo_de_la_factura_que_rectifica()
    {
        var original = new FilaFacturaCompra { IdRegistro = 40, IdProveedor = 7, NumeroFactura = "FV0", Fecha = new DateTime(2026, 1, 10), TipoFactura = TipoFacturaCompra.NacionalIsp };
        var f = Ficha(otras: [original]);
        f.Rectifica = f.Rectificables.Single(r => r.Valor == 40);
        Assert.Equal(TipoFacturaCompra.NacionalIsp, f.Tipo);
    }

    [Fact]
    public void Es_activo_se_propone_con_cuenta_del_grupo_2_y_base_mayor_que_el_minimo()
    {
        var f = new FichaCompraVM(Factura(), [Proveedor], [new("6000000 · Compras", "6000000"), new("2170000 · Equipos", "2170000")], [], [], false, tiposIva: [21m, 10m, 4m]);
        Assert.False(f.EsActivo);
        f.CuentaGasto = f.CuentasGasto.Single(c => c.Valor == "2170000");
        // 150 € de base no llega al mínimo para activar (300 €).
        Assert.False(f.EsActivo);
        f.Desgloses[1].Base = "1000";
        Assert.True(f.EsActivo);
        Assert.True(f.CuentaPendienteActivo);
        Assert.Contains(f.Construir().Pendiente(), p => p.Contains("asistente del activo", StringComparison.Ordinal));
        // Al crear el activo la factura toma su subcuenta y deja de estar pendiente.
        f.ActivoCreado(12, "2170001", "Equipos · Portátil");
        Assert.Equal((12, "2170001", false), (f.IdActivo!.Value, f.CodigoCuentaGasto, f.CuentaPendienteActivo));
        f.ActivoDeshecho();
        Assert.Equal(("2170000", false, (int?)null), (f.CodigoCuentaGasto, f.EsActivo, f.IdActivo));
    }

    [Fact]
    public void Sin_desglose_el_tipo_es_el_del_catalogo_que_encaja_con_la_cuota_y_nunca_uno_inventado()
    {
        // Telefónica (revision-incidencias 2026-12-09): base 93,73 con IVA 15,62 daba 16,66 % y se proponía un 17 % que no existe.
        var rara = Factura();
        rara.Desgloses.Clear();
        (rara.BaseImponible, rara.CuotaIva, rara.ImporteTotal) = (93.73m, 15.62m, 109.35m);
        var f = Ficha(rara);
        var d = Assert.Single(f.Desgloses);
        Assert.Equal(21m, d.TipoValor);
        Assert.DoesNotContain(d.Tipos, o => o.Valor == 17m);
        Assert.Contains(f.Avisos, a => a.Contains("15,62", StringComparison.Ordinal) && a.Contains("no es el 21 %", StringComparison.Ordinal));

        // Con la cuota de un tipo del catálogo, ese tipo y sin aviso de cuota.
        var buena = Factura();
        buena.Desgloses.Clear();
        (buena.BaseImponible, buena.CuotaIva, buena.ImporteTotal) = (200m, 20m, 220m);
        var g = Ficha(buena);
        Assert.Equal(10m, Assert.Single(g.Desgloses).TipoValor);
        Assert.DoesNotContain(g.Avisos, a => a.StartsWith("El IVA de", StringComparison.Ordinal));

        // Corregir el desglose (parte al 21 % y parte fuera de base al 0 %) quita el aviso.
        d.Base = "74,38";
        d.Cuota = "15,62";
        Assert.DoesNotContain(f.Avisos, a => a.StartsWith("El IVA de", StringComparison.Ordinal));
    }

    [Fact]
    public void La_cuota_se_propone_al_escribir_tipo_y_base()
    {
        var f = Ficha();
        f.AnadirTipo();
        var d = f.Desgloses[^1];
        d.Base = "33,33";
        Assert.Equal("7,00 €", d.Cuota);
    }

    [Fact]
    public void Cambiar_la_base_a_mano_recalcula_el_iva_el_total_de_la_linea_y_el_calculado()
    {
        // compras/pantallas 2026-12-11: antes la cuota solo se proponía si estaba vacía.
        var f = Ficha();
        f.AnadirTipo();
        var d = f.Desgloses[^1];
        d.TipoElegido = d.Tipos.Single(o => o.Valor == 21m);
        d.Base = "100";
        Assert.Equal("21,00 €", d.Cuota);
        var antes = f.TotalCalculado;
        d.Base = "200";
        Assert.Equal(("42,00 €", "242,00 €"), (d.Cuota, d.Total));
        Assert.Equal(antes + 121m, f.TotalCalculado);
        // El IVA se puede corregir a mano después; vaciar la base vacía el IVA.
        d.Cuota = "41,99";
        Assert.Equal("41,99 €", d.Cuota);
        d.Base = "";
        Assert.Equal(("", ""), (d.Cuota, d.Total));
    }

    [Fact]
    public void El_total_del_pdf_se_puede_rellenar_con_el_total_calculado()
    {
        var f = Ficha();
        f.Total = f.TextoTotalCalculado;
        Assert.Null(f.Descuadre);
    }

    [Theory]
    [InlineData(@"D:\Datos\2026\Proveedores\AMAZON\Factura 1.pdf", @"D:\Datos\2026\Proveedores", @"\AMAZON\Factura 1.pdf")]
    [InlineData(@"D:\Datos\2026\Proveedores\AMAZON\Factura 1.pdf", @"d:\datos\2026\proveedores\", @"\AMAZON\Factura 1.pdf")]
    [InlineData(@"E:\Otra\Factura 1.pdf", @"D:\Datos\2026\Proveedores", @"E:\Otra\Factura 1.pdf")]
    [InlineData(@"D:\Datos\2026\Proveedores\Factura 1.pdf", null, @"D:\Datos\2026\Proveedores\Factura 1.pdf")]
    public void La_cabecera_del_visor_ensena_la_ruta_relativa_a_la_carpeta_de_compras(string ruta, string? carpeta, string esperada) =>
        Assert.Equal(esperada, FacturasRecibidasVM.RutaRelativa(ruta, carpeta));

    [Fact]
    public void Una_factura_por_revisar_dice_por_que_aunque_no_le_falte_nada()
    {
        var factura = Factura();
        factura.CuentaGasto = "6000000";
        factura.RequiereRevision = true;
        var f = Ficha(factura);
        var primero = f.Avisos[0];
        Assert.StartsWith("Por revisar", primero);
        Assert.Contains("el número (70 %)", primero);
        Assert.Contains("la fecha (40 %)", primero);
        Assert.Contains("Dar por revisada", primero);
        // Sin la marca, no sale.
        Assert.DoesNotContain(Ficha().Avisos, a => a.StartsWith("Por revisar", StringComparison.Ordinal));
    }

    [Fact]
    public void La_confianza_global_baja_y_las_marcas_del_candidato_son_motivos_de_revision()
    {
        var c = ProConta.Compras.Facturas.ConfianzaCampos.DesdeLog(
            """{"confianza":0.72,"candidato":{"ConfianzaNif":1.0,"ConfianzaNumero":1.0,"ConfianzaFecha":1.0,"ConfianzaImportes":0.5,"PosiblesMultiplesFacturas":true,"RequiereConversionDivisa":true,"ImporteTotalEuros":null},"advertencias":[]}""");
        var m = c.MotivosRevision();
        Assert.Equal(3, m.Count);
        Assert.Contains(m, x => x.Contains("más de una factura", StringComparison.Ordinal));
        Assert.Contains(m, x => x.Contains("otra moneda", StringComparison.Ordinal));
        Assert.Contains(m, x => x.Contains("72 %", StringComparison.Ordinal) && x.Contains("los importes (50 %)", StringComparison.Ordinal));
    }

    [Fact]
    public void La_fila_dice_lo_que_falta_con_las_palabras_de_la_ficha()
    {
        var fila = new FilaFacturaCompra { Nif = "B61465332", NumeroFactura = "", Fecha = null, BaseImponible = 10m, CuotaIva = 2.1m, ImporteTotal = 12m };
        Assert.Equal(["número", "fecha", "importes que cuadren (base 10,00 + IVA 2,10 = 12,10 €, y el total es 12,00 € (sobran 0,10 €))", "cuenta de gasto"], fila.Pendiente());
        Assert.False(fila.Lista);
    }

    /// <summary>compras/pantallas 2026-12-12 13:26: sin cuenta de gasto sale «!»; columnas de cuenta, centro y abreviado.</summary>
    [Fact]
    public void Sin_cuenta_de_gasto_la_fila_sale_por_revisar_y_enseña_cuenta_centro_y_abreviado()
    {
        var datos = new FilaFacturaCompra { Nif = "B61465332", NumeroFactura = "FV1", Fecha = new DateTime(2026, 1, 1), BaseImponible = 100m, CuotaIva = 21m, ImporteTotal = 121m, RutaPdf = @"X:\no-existe.pdf" };
        // (sin PDF en disco el estado sería «PDF no encontrado»: se mira lo que falta, que es lo que da «Por revisar» y la «!»)
        Assert.Equal(["cuenta de gasto"], datos.Pendiente());
        Assert.False(datos.Lista);
        var con = new FilaCompraVM(new FilaFacturaCompra
        {
            Nif = "B61465332", NumeroFactura = "FV1", Fecha = new DateTime(2026, 1, 1), BaseImponible = 100m, CuotaIva = 21m, ImporteTotal = 121m,
            CuentaGasto = "6220003", IdCentroCoste = 3, ConceptoAbreviado = "Reparación"
        })
        { NombreCuenta = c => c == "6220003" ? "Reparaciones" : null, TextoCentro = id => id == 3 ? "3 · COCHES" : null };
        Assert.Equal(("6220003", "Reparaciones", "3 · COCHES", "Reparación"), (con.CuentaGasto, con.NombreCuentaGasto, con.CentroCoste, con.Abreviado));
        Assert.True(con.Datos.Lista);
    }

    [Fact]
    public void La_fila_cuadra_con_la_misma_regla_que_la_ficha_DUA_y_redondeo()
    {
        // compras/pantallas 2026-12-12: un despacho de aduanas suma el IVA del DUA y los aranceles, y se admiten 3 céntimos de redondeo.
        var despacho = new FilaFacturaCompra
        {
            Nif = "B61465332", NumeroFactura = "K1", Fecha = new DateTime(2026, 6, 1), TipoFactura = TipoFacturaCompra.DespachoAduanas,
            BaseImponible = 10.62m, CuotaIva = 2.23m, CuotaImportacion = 22.22m, ImporteTotal = 35.07m, CuentaGasto = "6299005"
        };
        Assert.True(despacho.Cuadra);
        Assert.Empty(despacho.Pendiente());
        var conAranceles = new FilaFacturaCompra { BaseImponible = 10m, CuotaIva = 2.1m, CuotaImportacion = 5m, Aranceles = 3m, ImporteTotal = 20.1m, TipoFactura = TipoFacturaCompra.DespachoAduanas };
        Assert.True(conAranceles.Cuadra);
        // Fuera de un despacho, el DUA no cuenta.
        var nacional = new FilaFacturaCompra { BaseImponible = 10.62m, CuotaIva = 2.23m, CuotaImportacion = 22.22m, ImporteTotal = 35.07m };
        Assert.False(nacional.Cuadra);
        Assert.Contains("base 10,62 + IVA 2,23 = 12,85 €, y el total es 35,07 € (faltan 22,22 €)", nacional.Pendiente().Single(p => p.StartsWith("importes", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.True(new FilaFacturaCompra { BaseImponible = 100m, CuotaIva = 21m, ImporteTotal = 121.03m }.Cuadra);
        Assert.False(new FilaFacturaCompra { BaseImponible = 100m, CuotaIva = 21m, ImporteTotal = 121.04m }.Cuadra);
    }

    [Fact]
    public void La_ficha_y_la_fila_dicen_lo_mismo_de_los_importes()
    {
        var factura = new FacturaCompra
        {
            Ejercicio = Ctx, RutaPdf = @"X:\f.pdf", Md5 = new string('a', 32),
            TipoFactura = TipoFacturaCompra.DespachoAduanas, BaseImponible = 10.62m, CuotaIva = 2.23m, CuotaImportacion = 22.22m, Aranceles = 1m, ImporteTotal = 35.07m
        };
        var fila = new FilaFacturaCompra { TipoFactura = TipoFacturaCompra.DespachoAduanas, BaseImponible = 10.62m, CuotaIva = 2.23m, CuotaImportacion = 22.22m, Aranceles = 1m, ImporteTotal = 35.07m };
        Assert.Equal(factura.ImportesCuadre, fila.ImportesCuadre);
        Assert.Equal(factura.Pendiente().Single(p => p.StartsWith("importes", StringComparison.Ordinal)), fila.Pendiente().Single(p => p.StartsWith("importes", StringComparison.Ordinal)));
    }

    [Fact]
    public void La_pregunta_proveedor_o_acreedor_sale_solo_sin_confirmar_y_con_cuenta_410()
    {
        var factura = Factura();
        factura.CuentaContableProveedor = "4100007";
        var f = Ficha(factura);
        Assert.False(f.PreguntarClase); // sin la acción de la pantalla
        f.ConfirmarClase = (_, _) => Task.CompletedTask;
        Assert.True(f.PreguntarClase);
        // Con una 400 ya es proveedor.
        var conCuatrocientos = Ficha();
        conCuatrocientos.ConfirmarClase = (_, _) => Task.CompletedTask;
        Assert.False(conCuatrocientos.PreguntarClase);
        // Confirmado, no se pregunta.
        var confirmada = new FichaCompraVM(factura, [Proveedor with { ClaseConfirmada = true }], [new("6000000 · Compras", "6000000")], [], [], false) { ConfirmarClase = (_, _) => Task.CompletedTask };
        Assert.False(confirmada.PreguntarClase);
    }

    [Fact]
    public void Confirmar_un_campo_en_el_visor_lo_pone_al_100()
    {
        var f = Ficha();
        Assert.Equal("40 %", f.ConfianzaFecha.Texto);
        f.Elegir("fecha", new ProConta.Compras.Reconocimiento.PuntoDocumento(1, 10, 10));
        Assert.Equal(("100 % · confirmado", "alta"), (f.ConfianzaFecha.Texto, f.ConfianzaFecha.Nivel));
        f.Elegir("total", new ProConta.Compras.Reconocimiento.PuntoDocumento(1, 20, 20));
        Assert.Equal("100 % · confirmado", f.ConfianzaImportes.Texto);
        // Si después lo cambia a mano, manda «Manual».
        f.Fecha = "11/02/2026";
        Assert.Equal("Manual", f.ConfianzaFecha.Texto);
    }

    [Fact]
    public void Cambiar_el_tipo_conserva_el_total_y_recalcula_base_e_iva()
    {
        var f = Ficha();
        var d = f.Desgloses.Single(x => x.TipoValor == 21m);
        d.TipoElegido = d.Tipos.Single(o => o.Valor == 10m);
        Assert.Equal((110m, 11m), (d.BaseValor, d.CuotaValor));
        Assert.Equal(Formatos.Importe(121m), d.Total);
        Assert.True(f.TieneCambios);
        // Sin importes, cambiar el tipo no inventa nada.
        f.AnadirTipo();
        var nueva = f.Desgloses[^1];
        nueva.TipoElegido = nueva.Tipos.Single(o => o.Valor == 4m);
        Assert.Null(nueva.BaseValor);
    }

    [Fact]
    public void En_intracomunitaria_la_linea_no_lleva_iva_se_autoliquida_a_su_tipo_y_no_sale_la_casilla_isp()
    {
        // compras/pantallas 2026-12-06: la cuota leída pasa a la base (se conserva el total) y el tipo es el «% a autoliquidar».
        var f = Ficha();
        f.Tipo = TipoFacturaCompra.IntraBienes;
        Assert.True(f.Autoliquida);
        Assert.Equal("Autoliq. %", f.RotuloTipo);
        var d = f.Desgloses.Single(x => x.TipoValor == 21m);
        Assert.Equal((121m, 0m), (d.BaseValor, d.CuotaValor));
        // Cambiar el % a autoliquidar no toca los importes: la factura sigue sin IVA.
        d.TipoElegido = d.Tipos.Single(o => o.Valor == 4m);
        Assert.Equal((121m, 0m, 4m), (d.BaseValor, d.CuotaValor, d.TipoValor));
        d.Cuota = "5";
        Assert.Equal(0m, d.CuotaValor);
    }

    [Fact]
    public void Un_nif_que_no_es_de_ningun_proveedor_lo_avisa_y_quita_el_proveedor()
    {
        var f = Ficha();
        f.Nif = "a58818501";
        Assert.Equal("A58818501", f.Nif);
        Assert.False(f.HayProveedor);
        Assert.NotNull(f.AvisoProveedor);
        Assert.Null(f.Construir().IdProveedor);
    }

    [Fact]
    public void Al_cambiar_a_un_nif_desconocido_la_tarjeta_deja_de_mostrar_la_cuenta_del_proveedor_anterior()
    {
        var f = Ficha();
        Assert.Equal("4000007", f.Cuenta);
        var avisadas = new List<string?>();
        f.PropertyChanged += (_, e) => avisadas.Add(e.PropertyName);
        f.Nif = "B76543214";
        Assert.Equal("", f.Cuenta);
        Assert.Contains(nameof(FichaCompraVM.Cuenta), avisadas);
    }

    [Fact]
    public void Una_exportada_por_ProContaVF_o_por_el_ERP_se_puede_cambiar()
    {
        var aqui = Factura();
        aqui.Contabilizada = true;
        aqui.IdAsientoContable = 1127;
        Assert.True(Ficha(aqui).Editable);
        Assert.Contains("re-exportar", Ficha(aqui).Resumen);
        var erp = Factura();
        erp.Contabilizada = true;
        Assert.True(Ficha(erp).Editable);
        Assert.Contains("ERP", Ficha(erp).Resumen);
        Assert.False(Ficha(aqui, soloLectura: true).Editable);
    }

    [Fact]
    public void El_nombre_leido_no_se_propone_para_un_nif_distinto_del_leido()
    {
        var factura = Factura();
        factura.NombreProveedorAeat = "Ficticio Sociedad Limitada";
        var f = Ficha(factura);
        Assert.Equal("Ficticio Sociedad Limitada", f.NombreLeido);
        f.Nif = "B76543214";
        Assert.Null(f.NombreLeido);
    }

    [Fact]
    public void Lo_construido_conserva_la_version_y_la_imputacion_elegida()
    {
        var f = Ficha();
        f.CuentaGasto = f.CuentasGasto.Single(c => c.Valor == "6000000");
        f.CentroCoste = f.CentrosCoste.Single(c => c.Valor == 3);
        var g = f.Construir();
        Assert.Equal((3, "6000000", 3, "4000007"), (g.Version, g.CuentaGasto!, g.IdCentroCoste!.Value, g.CuentaContableProveedor!));
        Assert.Equal([10m, 21m], g.Desgloses.Select(x => x.TipoIva));
    }

    [Fact]
    public void Una_ficha_de_solo_lectura_no_cambia()
    {
        var f = Ficha(soloLectura: true);
        f.Numero = "OTRO";
        Assert.Equal("FV1", f.Numero);
        Assert.False(f.TieneCambios);
    }
    [Fact]
    public void Los_importes_se_ven_en_moneda_y_el_tipo_se_elige_de_los_del_ejercicio()
    {
        var f = Ficha();
        var d = f.Desgloses[^1];
        Assert.Equal(("100,00 €", "21,00 €"), (d.Base, d.Cuota));
        Assert.Equal(["21 %", "10 %", "4 %", "0 %"], d.Tipos.Select(t => t.Texto));
        Assert.Equal("21 %", d.TipoElegido!.Texto);
        d.Base = "200";
        Assert.Equal("200,00 €", d.Base);
        Assert.NotNull(f.Descuadre);
        Assert.Equal("176,00 €", f.Total);
    }

    [Fact]
    public void Con_inversion_del_sujeto_pasivo_la_cuota_es_cero()
    {
        var f = Ficha();
        f.Tipo = TipoFacturaCompra.NacionalIsp;
        Assert.True(f.CuotaBloqueada);
        Assert.Equal(0m, f.CuotaCalculada);
        f.Desgloses[0].Cuota = "5";
        Assert.Equal(0m, f.CuotaCalculada);
        f.Desgloses[0].Base = "60";
        Assert.Equal(0m, f.Desgloses[0].CuotaValor);
        Assert.True(f.Construir().InversionSujetoPasivo);
    }

    [Fact]
    public void Una_factura_con_inversion_y_cuota_no_esta_lista()
    {
        var f = Factura();
        f.TipoFactura = TipoFacturaCompra.NacionalIsp;
        Assert.Contains(f.Pendiente(), p => p.Contains("cuota", StringComparison.Ordinal));
    }

    [Fact]
    public void Solo_se_puede_rectificar_una_factura_del_mismo_proveedor()
    {
        var f = Factura();
        f.IdProveedor = null;
        var otras = new List<FilaFacturaCompra>
        {
            new() { IdRegistro = 1, Nif = "B-61465332", NumeroFactura = "A1" },
            new() { IdRegistro = 2, Nif = "A58818501", NumeroFactura = "B1" },
            new() { IdRegistro = 3, IdProveedor = 9, NumeroFactura = "C1" },
        };
        var ficha = Ficha(f, otras: otras);
        Assert.Equal([null, 1], ficha.Rectificables.Select(r => r.Valor));
    }

    [Fact]
    public void Elegir_en_el_visor_deja_cambios_para_guardar_y_se_olvida_al_guardar()
    {
        var f = Ficha();
        f.Elegir("fecha", new ProConta.Compras.Reconocimiento.PuntoDocumento(1, 100, 700));
        f.Elegir("otro", new ProConta.Compras.Reconocimiento.PuntoDocumento(1, 100, 700));
        Assert.True(f.TieneCambios);
        Assert.Equal(["fecha"], f.Elegidos.Keys);
        f.Guardada(f.Construir());
        Assert.Empty(f.Elegidos);
    }

    [Fact]
    public void El_nif_leido_con_prefijo_ES_encuentra_al_proveedor_sin_prefijo()
    {
        // compras/pantallas 2026-12-12: la factura de Amazon trae «ESW0184081H» y el tercero tiene «W0184081H» (aquí, inventado).
        var f = Ficha(new FacturaCompra { IdRegistro = 6, Ejercicio = Ctx, RutaPdf = @"X:\D\2026\Proveedores\Otra\g.pdf", Md5 = "0123456789abcdef0123456789abcdef", Version = 1, NifProveedor = "ESB61465332" });
        Assert.Equal("Ficticio S.L.", f.NombreProveedor);
        Assert.Null(f.AvisoProveedor);
        f.Nif = "es-b61465332";
        Assert.Equal("Ficticio S.L.", f.NombreProveedor);
    }

    /// <summary>compras/factura-compra 2026-12-16: una contabilizada con posibles duplicadas lleva la «!», el motivo y entra en el filtro.</summary>
    [Fact]
    public void Contabilizada_con_posibles_duplicadas_lleva_la_marca_y_entra_en_el_filtro()
    {
        var pdf = System.IO.Path.GetTempFileName();
        try
        {
            var fila = new FilaCompraVM(new FilaFacturaCompra
            {
                IdRegistro = 7, Nif = "B61465332", NumeroFactura = "FA-1", Fecha = new DateTime(2026, 3, 1), ImporteTotal = 121m, Contabilizada = true, RutaPdf = pdf
            });
            Assert.Equal(("Contabilizada", "✓", false), (fila.Estado, fila.Marca, fila.EsPosibleDuplicada));
            var otra = new FacturaParaDuplicados(9, null, "B61465332", "FA1", new DateTime(2025, 3, 1), 121m, 2025, Contabilizada: true);
            fila.Duplicadas = [new PosibleDuplicada(TipoDuplicada.MismoNumeroOtroEjercicio, otra)];
            Assert.Equal(("Contabilizada", "!", true), (fila.Estado, fila.Marca, fila.EsPosibleDuplicada));
            Assert.StartsWith("Contabilizada, pero puede estar duplicada.", fila.MotivoEstado);
            Assert.Contains("registro 9", fila.MotivoEstado);
        }
        finally { System.IO.File.Delete(pdf); }
    }

    /// <summary>compras/factura-compra 2026-12-23: la marcada como duplicada se enseña como «Eliminada», con su ayuda.</summary>
    [Fact]
    public void La_marcada_como_duplicada_sale_como_eliminada()
    {
        var pdf = System.IO.Path.GetTempFileName();
        try
        {
            var fila = new FilaCompraVM(new FilaFacturaCompra { IdRegistro = 7, Nif = "B61465332", NumeroFactura = "FA-1", ImporteTotal = 121m, Duplicada = true, RutaPdf = pdf });
            Assert.Equal("Eliminada", fila.Estado);
            Assert.StartsWith("Eliminada: no se contabiliza", fila.MotivoEstado);
            Assert.DoesNotContain("ERP", fila.MotivoEstado);
        }
        finally { System.IO.File.Delete(pdf); }
    }

    /// <summary>compras/factura-compra 2026-12-16: la posible duplicada de otro ejercicio se enseña en solo lectura con lo que sirve para comparar.</summary>
    [Fact]
    public void Factura_de_otro_ejercicio_en_solo_lectura_con_sus_datos_y_su_pdf()
    {
        var f = new FacturaCompra
        {
            IdRegistro = 9, Md5 = "", Ejercicio = new ContextoSociedadEjercicio("0001", 7, 2025), NifProveedor = "B61465332", NumeroFactura = "5001003129",
            Fecha = new DateTime(2025, 3, 1), BaseImponible = 100m, CuotaIva = 21m, ImporteTotal = 121m, Contabilizada = true, IdAsientoContable = 44,
            RutaPdf = @"X:\no-existe\5001003129.pdf"
        };
        var otra = new FacturaParaDuplicados(9, null, "B61465332", "5001003129", new DateTime(2025, 3, 1), 121m, 2025, Contabilizada: true);
        var vm = FacturaSoloLecturaVM.De(f, "Proveedor Ficticio", new PosibleDuplicada(TipoDuplicada.MismoNumeroOtroEjercicio, otra));
        Assert.Equal("Factura 5001003129 de 2025 (registro 9)", vm.Titulo);
        var datos = vm.Datos.ToDictionary(d => d.Etiqueta, d => d.Valor);
        Assert.Equal(("Proveedor Ficticio", "01/03/2025", "Contabilizada (asiento 44)", "mismo proveedor y mismo número"),
            (datos["Proveedor"], datos["Fecha"], datos["Estado"], datos["Por qué se parece"]));
        Assert.False(datos.ContainsKey("Retención"));
        Assert.Equal(@"X:\no-existe\5001003129.pdf", vm.RutaPdf);
        Assert.Contains("ejercicio 2025", vm.Nota, StringComparison.Ordinal);
    }
}
