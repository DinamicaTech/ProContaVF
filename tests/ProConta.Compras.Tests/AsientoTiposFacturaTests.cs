using ProConta.Compras.Facturas;
using ProConta.Contabilidad.Asientos;
using ProConta.Nucleo.Contexto;

namespace ProConta.Compras.Tests;

/// <summary>
/// Un ejemplo por tipo de factura de compra, con los importes del documento de ejemplos validado con la gestoría el 2026-12-08
/// (compras/factura-compra/tipo-de-operacion): asiento cuadrado, importes exactos y registro del libro de IVA.
/// </summary>
[Trait("Area", "Compras")]
public sealed class AsientoTiposFacturaTests
{
    private static readonly ContextoSociedadEjercicio Ctx = new("T01", 9001, 2026);
    private static readonly DateTime Fecha = new(2026, 12, 9);

    private static readonly CuentasCompra Cuentas = new("4100123", "6220000", 3,
        new Dictionary<decimal, string> { [21m] = "4720021", [10m] = "4720010", [4m] = "4720004" },
        Retencion: "4751000", AutoSoportado: null, AutoRepercutido: null, Importacion: "4724021", Suplido: "5550010",
        RedondeoGastos: "6590000", RedondeoIngresos: "7590000", TipoGeneral: 21m, IvaCobradoPorError: "6290900", Aranceles: "6020000");

    private static readonly CuentasCompra Isp = Cuentas with { AutoSoportado = "4720321", AutoRepercutido = "4770321" };
    private static readonly CuentasCompra IntraBienes = Cuentas with { Proveedor = "4000123", Gasto = "6020000", AutoSoportado = "4720121", AutoRepercutido = "4770121" };
    private static readonly CuentasCompra IntraServicios = Cuentas with { AutoSoportado = "4720221", AutoRepercutido = "4770221" };

    private static FacturaCompra Factura(TipoFacturaCompra tipo, decimal total, string cuenta, params (decimal Tipo, decimal Base, decimal Cuota)[] lineas)
    {
        var f = new FacturaCompra
        {
            IdRegistro = 5, Ejercicio = Ctx, RutaPdf = @"X:\f.pdf", Md5 = new string('a', 32), IdProveedor = 7, CuentaContableProveedor = "4100123",
            NumeroFactura = "E1", Fecha = Fecha, Concepto = "Ejemplo", ImporteTotal = total, TipoFactura = tipo,
            BaseImponible = lineas.Sum(d => d.Base), CuotaIva = lineas.Sum(d => d.Cuota), CuentaGasto = cuenta, IdCentroCoste = 3
        };
        short orden = 1;
        foreach (var d in lineas) f.Desgloses.Add(new DesgloseFacturaCompra(orden++, d.Tipo, d.Base, d.Cuota));
        f.AplicarTipo(null);
        return f;
    }

    /// <summary>Los apuntes (cuenta, Debe, Haber) ordenados, para comparar con el ejemplo sin depender del orden.</summary>
    private static List<(string Cuenta, decimal Debe, decimal Haber)> Apuntes(PropuestaAsientoCompra p)
    {
        Assert.True(ReglasAsiento.ValidarYCuadrar(p.Asiento, PoliticaCuadre.Estricta).EsCorrecto);
        Assert.Equal(0m, p.Descuadre);
        return [.. p.Asiento.Apuntes.Select(a => (Cuenta: a.CodigoCuenta, Debe: a.Debe.Valor, Haber: a.Haber.Valor)).OrderBy(x => x.Cuenta, StringComparer.Ordinal).ThenBy(x => x.Debe)];
    }

    private static List<(string, decimal, decimal)> Esperado(params (string Cuenta, decimal Debe, decimal Haber)[] l) =>
        [.. l.OrderBy(x => x.Cuenta, StringComparer.Ordinal).ThenBy(x => x.Debe)];

    [Fact]
    public void Tipo_1_nacional_con_dos_tipos_de_iva()
    {
        var f = Factura(TipoFacturaCompra.Nacional, 178.20m, "6220000", (21m, 120m, 25.20m), (10m, 30m, 3m));
        var p = AsientoCompra.Construir(f, Ctx, Cuentas, Fecha)!;
        Assert.Equal(Esperado(("6220000", 120m, 0m), ("6220000", 30m, 0m), ("4720021", 25.20m, 0m), ("4720010", 3m, 0m), ("4100123", 0m, 178.20m)), Apuntes(p));
        Assert.Equal([(21m, 120m, 25.20m), (10m, 30m, 3m)], p.Libro.Tramos.Select(t => (t.TipoIva, t.Base, t.CuotaSoportada)));
        Assert.Equal((150m, 28.20m), (p.Libro.Base, p.Libro.CuotaDeducible));
    }

    [Fact]
    public void Tipo_1_nacional_con_retencion_de_profesional()
    {
        var f = Factura(TipoFacturaCompra.Nacional, 530m, "6230000", (21m, 500m, 105m));
        f.PorcentajeRetencion = 15m;
        f.ImporteRetencion = 75m;
        f.ClaseRetencion = ClaseRetencion.Profesionales;
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { Gasto = "6230000" }, Fecha)!;
        Assert.Equal(Esperado(("6230000", 500m, 0m), ("4720021", 105m, 0m), ("4751000", 0m, 75m), ("4100123", 0m, 530m)), Apuntes(p));
    }

    [Fact]
    public void Tipo_2_ticket_con_nuestro_nif_es_como_una_nacional()
    {
        var f = Factura(TipoFacturaCompra.Ticket, 50m, "6290000", (21m, 41.32m, 8.68m));
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { Gasto = "6290000" }, Fecha)!;
        Assert.Equal(Esperado(("6290000", 41.32m, 0m), ("4720021", 8.68m, 0m), ("4100123", 0m, 50m)), Apuntes(p));
        Assert.Equal((41.32m, 8.68m), (p.Libro.Base, p.Libro.CuotaSoportada));
    }

    [Fact]
    public void Tipo_2_ticket_sin_nuestro_nif_va_todo_al_gasto_y_sin_libro()
    {
        var f = Factura(TipoFacturaCompra.Ticket, 50m, "6290000", (21m, 41.32m, 8.68m));
        f.LlevaNuestroNif = false;
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { Gasto = "6290000" }, Fecha)!;
        Assert.Equal(Esperado(("6290000", 50m, 0m), ("4100123", 0m, 50m)), Apuntes(p));
        Assert.Empty(p.Libro.Tramos);
    }

    [Fact]
    public void Tipo_3_nacional_con_isp_autoliquida_en_la_472_y_477_de_isp()
    {
        var f = Factura(TipoFacturaCompra.NacionalIsp, 2500m, "6220000", (21m, 2500m, 0m));
        Assert.True(f.InversionSujetoPasivo);
        var p = AsientoCompra.Construir(f, Ctx, Isp, Fecha)!;
        Assert.Equal(Esperado(("6220000", 2500m, 0m), ("4720321", 525m, 0m), ("4770321", 0m, 525m), ("4100123", 0m, 2500m)), Apuntes(p));
        Assert.Equal((2500m, 525m, 525m, 525m), (p.Libro.Base, p.Libro.CuotaSoportada, p.Libro.CuotaAutorrepercutida, p.Libro.CuotaDeducible));
    }

    [Fact]
    public void Tipo_4_intracomunitaria_de_bienes()
    {
        var f = Factura(TipoFacturaCompra.IntraBienes, 860m, "6020000", (21m, 860m, 0m));
        Assert.Equal((OperacionCompra.Intracomunitaria, ProductoCompra.Bienes), (f.Operacion, f.Producto));
        var p = AsientoCompra.Construir(f, Ctx, IntraBienes, Fecha)!;
        Assert.Equal(Esperado(("6020000", 860m, 0m), ("4720121", 180.60m, 0m), ("4770121", 0m, 180.60m), ("4000123", 0m, 860m)), Apuntes(p));
        Assert.Contains("intracomunitario", p.Asiento.Apuntes.Single(a => a.CodigoCuenta == "4720121").Descripcion);
    }

    [Fact]
    public void Tipo_5_intracomunitaria_de_servicios()
    {
        var f = Factura(TipoFacturaCompra.IntraServicios, 340m, "6230000", (21m, 340m, 0m));
        Assert.Equal((OperacionCompra.Intracomunitaria, ProductoCompra.Servicios), (f.Operacion, f.Producto));
        var p = AsientoCompra.Construir(f, Ctx, IntraServicios with { Gasto = "6230000" }, Fecha)!;
        Assert.Equal(Esperado(("6230000", 340m, 0m), ("4720221", 71.40m, 0m), ("4770221", 0m, 71.40m), ("4100123", 0m, 340m)), Apuntes(p));
    }

    [Fact]
    public void Tipo_5_con_iva_cobrado_por_error_lo_lleva_a_la_6290900_y_autoliquida_sobre_la_base()
    {
        var f = Factura(TipoFacturaCompra.IntraServicios, 121m, "6290000", (21m, 100m, 21m));
        f.IvaCobradoPorError = true;
        Assert.True(f.Cuadra);
        Assert.DoesNotContain(f.Pendiente(), p => p.Contains("cuota", StringComparison.Ordinal));
        var p = AsientoCompra.Construir(f, Ctx, IntraServicios with { Gasto = "6290000" }, Fecha)!;
        Assert.Equal(Esperado(("6290000", 100m, 0m), ("6290900", 21m, 0m), ("4720221", 21m, 0m), ("4770221", 0m, 21m), ("4100123", 0m, 121m)), Apuntes(p));
        Assert.Equal((100m, 21m), (p.Libro.Base, p.Libro.CuotaAutorrepercutida));
    }

    [Fact]
    public void Tipo_5_sin_la_marca_no_admite_cuota()
    {
        var f = Factura(TipoFacturaCompra.IntraServicios, 121m, "6290000", (21m, 100m, 21m));
        Assert.Contains(f.Pendiente(), p => p.Contains("cuota", StringComparison.Ordinal));
    }

    [Fact]
    public void Tipo_6_con_iva_de_otro_pais_va_todo_al_gasto_y_sin_libro()
    {
        var f = Factura(TipoFacturaCompra.IvaOtroPais, 123m, "6020000", (23m, 100m, 23m));
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { Proveedor = "4000123", Gasto = "6020000" }, Fecha)!;
        Assert.Equal(Esperado(("6020000", 123m, 0m), ("4000123", 0m, 123m)), Apuntes(p));
        Assert.Empty(p.Libro.Tramos);
    }

    [Fact]
    public void Tipo_7_servicios_de_fuera_de_la_ue_autoliquida_como_isp()
    {
        var f = Factura(TipoFacturaCompra.ServiciosFueraUe, 47.62m, "6290000", (21m, 47.62m, 0m));
        Assert.Equal((OperacionCompra.Importacion, ProductoCompra.Servicios, true), (f.Operacion, f.Producto, f.InversionSujetoPasivo));
        var p = AsientoCompra.Construir(f, Ctx, Isp with { Gasto = "6290000" }, Fecha)!;
        Assert.Equal(Esperado(("6290000", 47.62m, 0m), ("4720321", 10m, 0m), ("4770321", 0m, 10m), ("4100123", 0m, 47.62m)), Apuntes(p));
        Assert.Contains("fuera de la UE", p.Asiento.Apuntes.Single(a => a.CodigoCuenta == "4720321").Descripcion);
    }

    [Fact]
    public void Tipo_8_importacion_de_bienes_solo_la_base_y_libro_sin_cuota()
    {
        var f = Factura(TipoFacturaCompra.ImportacionBienes, 1142.88m, "6020000", (0m, 1142.88m, 0m));
        Assert.True(f.ImportacionSinIva);
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { Proveedor = "4000123", Gasto = "6020000" }, Fecha)!;
        Assert.Equal(Esperado(("6020000", 1142.88m, 0m), ("4000123", 0m, 1142.88m)), Apuntes(p));
        var t = Assert.Single(p.Libro.Tramos);
        Assert.Equal((1142.88m, 0m, 0m), (t.Base, t.CuotaSoportada, t.CuotaDeducible));
    }

    [Fact]
    public void Tipo_9_despacho_de_aduanas_iva_del_dua_a_la_4724021_aranceles_a_compras_y_honorarios_nacionales()
    {
        var f = Factura(TipoFacturaCompra.DespachoAduanas, 464.96m, "6230000", (21m, 80m, 16.80m));
        f.NumeroDua = "26ES00281110123456";
        f.BaseImportacion = 1296m;
        f.CuotaImportacion = 272.16m;
        f.Aranceles = 96m;
        f.CuentaAranceles = "6020000";
        Assert.True(f.Cuadra);
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { Gasto = "6230000" }, Fecha)!;
        Assert.Equal(Esperado(("4724021", 272.16m, 0m), ("6020000", 96m, 0m), ("6230000", 80m, 0m), ("4720021", 16.80m, 0m), ("4100123", 0m, 464.96m)), Apuntes(p));
        // Dos registros: los honorarios como interior y el DUA como importación (base = valor en aduana + aranceles).
        Assert.Equal([(21m, 80m, 16.80m, false), (21m, 1296m, 272.16m, true)], p.Libro.Tramos.Select(t => (t.TipoIva, t.Base, t.CuotaSoportada, t.Importacion)));
        Assert.Equal(368.16m, p.Libro.PagadoDua);
    }

    [Fact]
    public void Tipo_9_el_tramo_al_0_pasa_al_dua_y_su_iva_va_a_la_4724021_no_al_gasto()
    {
        // Correos K00290626000366: 22,22 de IVA de importación leídos al 0 % + honorarios 10,62 con 2,23 de IVA (tipo-de-operacion 2026-12-09 19:59).
        var f = Factura(TipoFacturaCompra.DespachoAduanas, 35.07m, "6299005", (21m, 10.62m, 2.23m), (0m, 22.22m, 0m));
        Assert.Equal(22.22m, ReglasDua.PasarTramosSinIva(f, "Nº DUA: 26ES00281110123456"));
        Assert.Equal((105.81m, 22.22m, "26ES00281110123456", 10.62m), (f.BaseImportacion!.Value, f.CuotaImportacion!.Value, f.NumeroDua, f.BaseImponible!.Value));
        Assert.True(f.Cuadra);
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { Gasto = "6299005" }, Fecha)!;
        Assert.Equal(Esperado(("4724021", 22.22m, 0m), ("6299005", 10.62m, 0m), ("4720021", 2.23m, 0m), ("4100123", 0m, 35.07m)), Apuntes(p));
        // Una segunda vez no hace nada: el DUA ya tiene datos.
        Assert.Equal(0m, ReglasDua.PasarTramosSinIva(f, null));
    }

    [Theory]
    [InlineData("DUA 26ES00281110123456", "26ES00281110123456")]
    [InlineData("MRN: 26 ES 0028 1110 123456 fecha", "26ES00281110123456")]
    // Correos K00290626000366: el número lleva letras.
    [InlineData("Factura: K00290626000366 DUA: 26ESH7A129481729R5 29/06/2026", "26ESH7A129481729R5")]
    [InlineData("Factura K00290626000366 sin DUA", null)]
    [InlineData("26ES00281110123456 y 26ES00281110999999", null)]
    public void Numero_del_dua_en_el_texto_del_pdf(string texto, string? esperado) =>
        Assert.Equal(esperado, ReglasDua.NumeroEnTexto(texto));

    [Fact]
    public void Tipo_9_sin_numero_de_dua_no_esta_lista()
    {
        var f = Factura(TipoFacturaCompra.DespachoAduanas, 368.16m, "6230000");
        f.CuotaImportacion = 272.16m;
        f.Aranceles = 96m;
        Assert.Contains(f.Pendiente(), p => p.Contains("número del DUA", StringComparison.Ordinal));
    }

    [Fact]
    public void Activo_servidor_va_a_su_subcuenta_217_con_el_iva_nacional_y_como_bien_de_inversion()
    {
        var f = Factura(TipoFacturaCompra.Nacional, 4114m, "2170003", (21m, 3400m, 714m));
        f.EsActivo = true;
        f.IdActivo = 3;
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { Proveedor = "4000123", Gasto = "2170003" }, Fecha)!;
        Assert.Equal(Esperado(("2170003", 3400m, 0m), ("4720021", 714m, 0m), ("4000123", 0m, 4114m)), Apuntes(p));
        Assert.True(p.Libro.BienInversion);
    }

    [Fact]
    public void Activo_sin_terminar_el_asistente_no_esta_lista()
    {
        var f = Factura(TipoFacturaCompra.Nacional, 726m, "6290000", (21m, 600m, 126m));
        f.EsActivo = true;
        Assert.Contains(f.Pendiente(), p => p.Contains("asistente del activo", StringComparison.Ordinal));
    }

    [Fact]
    public void Rectificativa_de_la_nacional_invierte_debe_y_haber()
    {
        var f = Factura(TipoFacturaCompra.Nacional, -24.20m, "6220000", (21m, -20m, -4.20m));
        var p = AsientoCompra.Construir(f, Ctx, Cuentas, Fecha)!;
        Assert.Equal(Esperado(("4100123", 24.20m, 0m), ("6220000", 0m, 20m), ("4720021", 0m, 4.20m)), Apuntes(p));
    }
}
