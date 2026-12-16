using ProConta.Compras.Facturas;
using ProConta.Nucleo.Contexto;

namespace ProConta.Compras.Tests;

/// <summary>Validaciones V1 a V3 de la factura de compra (avisan sin bloquear; incidencias con la gestoría), sin BD.</summary>
[Trait("Area", "Compras")]
public sealed class ValidacionesCompraTests
{
    private static readonly ContextoSociedadEjercicio Ctx = new("T01", 9001, 2026);

    private static FacturaCompra F(OperacionCompra op = OperacionCompra.Nacional, string? nif = "B00000000", decimal total = 121m, decimal? retencion = null,
        int? rectifica = null, int proveedor = 7) => new()
    {
        Ejercicio = Ctx, IdRegistro = 100, IdProveedor = proveedor, NifProveedor = nif, Operacion = op, ImporteTotal = total, BaseImponible = total / 1.21m,
        ImporteRetencion = retencion, Fecha = new DateTime(2026, 6, 1), IdRegistroFacturaRectificada = rectifica, RutaPdf = @"X:\f.pdf", Md5 = "0123456789abcdef0123456789abcdef",
    };

    private static FilaFacturaCompra Anterior(int id, bool retencion, int proveedor = 7) =>
        new() { IdRegistro = id, IdProveedor = proveedor, NumeroFactura = $"A{id}", Fecha = new DateTime(2026, 1, id), ImporteTotal = 100m, TieneRetencion = retencion };

    [Theory]
    [InlineData("12345678Z", "ES")]
    [InlineData("ES12345678Z", "ES")]
    [InlineData("IE6388047V", "IE")]
    [InlineData("US123456", "US")]
    [InlineData("", null)]
    [InlineData("12345", null)]
    public void PaisDelNif(string nif, string? pais) => Assert.Equal(pais, ValidacionesCompra.PaisNif(nif));

    [Theory]
    [InlineData(OperacionCompra.Nacional, "12345678Z", false)]
    [InlineData(OperacionCompra.Nacional, "IE6388047V", true)]        // proveedor de la UE como nacional
    [InlineData(OperacionCompra.Nacional, "US123456", true)]
    [InlineData(OperacionCompra.Intracomunitaria, "IE6388047V", false)]
    [InlineData(OperacionCompra.Intracomunitaria, "12345678Z", true)] // intracomunitaria con NIF español
    [InlineData(OperacionCompra.Intracomunitaria, "US123456", true)]
    [InlineData(OperacionCompra.Importacion, "US123456", false)]
    [InlineData(OperacionCompra.Importacion, "DE123456789", true)]
    [InlineData(OperacionCompra.Intracomunitaria, "", false)]         // sin NIF no se sabe
    public void V1_OperacionFrenteAlPaisDelNif(OperacionCompra op, string nif, bool avisa) =>
        Assert.Equal(avisa, ValidacionesCompra.AvisoOperacion(op, nif) is not null);

    [Theory]
    [InlineData(TipoFacturaCompra.Nacional, Nucleo.Identificacion.ZonaFiscal.Peninsula, false)]
    [InlineData(TipoFacturaCompra.DespachoAduanas, Nucleo.Identificacion.ZonaFiscal.Peninsula, false)]
    [InlineData(TipoFacturaCompra.IntraBienes, Nucleo.Identificacion.ZonaFiscal.Peninsula, true)]
    [InlineData(TipoFacturaCompra.IntraServicios, Nucleo.Identificacion.ZonaFiscal.UnionEuropea, false)]
    [InlineData(TipoFacturaCompra.Nacional, Nucleo.Identificacion.ZonaFiscal.UnionEuropea, true)]
    [InlineData(TipoFacturaCompra.ServiciosFueraUe, Nucleo.Identificacion.ZonaFiscal.Canarias, false)]
    [InlineData(TipoFacturaCompra.IntraServicios, Nucleo.Identificacion.ZonaFiscal.FueraUe, true)]
    public void V1_TipoDeFacturaFrenteALaZonaFiscalDelProveedor(TipoFacturaCompra tipo, Nucleo.Identificacion.ZonaFiscal zona, bool avisa)
    {
        // compras/factura-compra/tipo-de-operacion 2026-12-09: con zona fiscal, V1 compara el tipo con los de la zona.
        Assert.Equal(avisa, ValidacionesCompra.AvisoTipo(tipo, zona) is not null);
        var f = F();
        f.TipoFactura = tipo;
        Assert.Equal(avisa, ValidacionesCompra.Avisos(f, [], zona).Any(a => a.Contains("no es de su zona", StringComparison.Ordinal)));
    }

    [Fact]
    public void V2_AvisaSiElProveedorSueleLlevarRetencionYEstaNo()
    {
        var otras = new[] { Anterior(1, true), Anterior(2, true), Anterior(3, false), Anterior(4, true, proveedor: 8) };
        Assert.Contains(ValidacionesCompra.Avisos(F(), otras), a => a.Contains("retención", StringComparison.Ordinal));
        // Con retención, o con pocas facturas anteriores, no avisa.
        Assert.DoesNotContain(ValidacionesCompra.Avisos(F(retencion: 15m), otras), a => a.Contains("retención", StringComparison.Ordinal));
        Assert.DoesNotContain(ValidacionesCompra.Avisos(F(), otras.Take(2)), a => a.Contains("retención", StringComparison.Ordinal));
        // Si la mayoría no la llevaban, tampoco.
        Assert.DoesNotContain(ValidacionesCompra.Avisos(F(), [Anterior(1, true), Anterior(2, false), Anterior(3, false)]), a => a.Contains("retención", StringComparison.Ordinal));
    }

    [Fact]
    public void V3_AvisaDeUnAbonoSinFacturaRectificada()
    {
        Assert.NotNull(ValidacionesCompra.AvisoAbono(F(total: -50m)));
        Assert.Null(ValidacionesCompra.AvisoAbono(F(total: -50m, rectifica: 3)));
        Assert.Null(ValidacionesCompra.AvisoAbono(F()));
    }

    [Fact]
    public void LosAvisosNoImpidenGuardar()
    {
        var f = F(op: OperacionCompra.Intracomunitaria, nif: "12345678Z", total: -50m);
        Assert.NotEmpty(ValidacionesCompra.Avisos(f, []));
        Assert.True(f.Validar().EsCorrecto);
    }

    // ---------- posibles duplicadas (compras/factura-compra 2026-12-12) ----------

    private static FacturaParaDuplicados D(int id, string numero, DateTime fecha, decimal total, int? proveedor = 7, string? nif = "B00000000",
        int ejercicio = 2026, bool duplicada = false) => new(id, proveedor, nif, numero, fecha, total, ejercicio, Duplicada: duplicada);

    [Fact]
    public void Duplicadas_mismo_numero_del_mismo_proveedor_sin_mirar_importe_ni_fecha()
    {
        var f = D(100, "FA-003 070", new(2026, 5, 22), 1490m);
        var d = ValidacionesCompra.Duplicadas(f, [D(1, "fa003070", new(2026, 1, 3), 50m), D(2, "FA003070", new(2026, 5, 22), 1490m, proveedor: 8)]);
        var unica = Assert.Single(d);
        Assert.Equal(1, unica.Otra.IdRegistro);
        Assert.Equal(TipoDuplicada.MismoNumero, unica.Tipo);
        Assert.Contains("con el mismo número en este ejercicio", ValidacionesCompra.TextoDuplicada(unica), StringComparison.Ordinal);
    }

    [Fact]
    public void Duplicadas_mismo_numero_de_otro_ejercicio_solo_pide_confirmacion()
    {
        var d = Assert.Single(ValidacionesCompra.Duplicadas(D(100, "1", new(2026, 2, 1), 10m), [D(1, "1", new(2025, 2, 1), 10m, ejercicio: 2025)]));
        Assert.Equal(TipoDuplicada.MismoNumeroOtroEjercicio, d.Tipo);
        Assert.Contains("ejercicio 2025", ValidacionesCompra.TextoDuplicada(d), StringComparison.Ordinal);
    }

    [Fact]
    public void Duplicadas_misma_fecha_y_total_con_dos_centimos_de_margen_y_otro_numero()
    {
        var f = D(100, "FA003070", new(2026, 5, 22), 1490m);
        var d = ValidacionesCompra.Duplicadas(f,
        [
            D(1, "630101125", new(2026, 5, 22), 1490.02m),   // sí
            D(2, "630101126", new(2026, 5, 22), 1490.03m),   // más de 2 céntimos
            D(3, "630101127", new(2026, 5, 23), 1490m),      // otro día
            D(4, "630101128", new(2026, 5, 22), 1490m, duplicada: true), // ya marcada
            D(100, "X", new(2026, 5, 22), 1490m),            // ella misma
        ]);
        var unica = Assert.Single(d);
        Assert.Equal((1, TipoDuplicada.MismaFechaYTotal), (unica.Otra.IdRegistro, unica.Tipo));
    }

    [Fact]
    public void Duplicadas_sin_proveedor_compara_por_nif_y_sin_nif_ni_proveedor_no_compara()
    {
        Assert.Single(ValidacionesCompra.Duplicadas(D(100, "7", new(2026, 3, 1), 5m, proveedor: null, nif: "B-00000000"), [D(1, "7", new(2026, 3, 9), 9m, proveedor: null, nif: "b00000000")]));
        Assert.Empty(ValidacionesCompra.Duplicadas(D(100, "7", new(2026, 3, 1), 5m, proveedor: null, nif: null), [D(1, "7", new(2026, 3, 1), 5m, proveedor: null, nif: null)]));
    }

    [Fact]
    public void Duplicadas_de_cada_marca_las_dos_y_el_mismo_numero_va_primero()
    {
        var lista = new[] { D(1, "A", new(2026, 5, 22), 100m), D(2, "A", new(2026, 5, 22), 100m), D(3, "B", new(2026, 5, 22), 100m), D(4, "C", new(2026, 6, 1), 7m) };
        var r = ValidacionesCompra.DuplicadasDeCada(lista, lista);
        Assert.Equal([1, 2, 3], r.Keys.Order());
        Assert.Equal([TipoDuplicada.MismoNumero, TipoDuplicada.MismaFechaYTotal], r[1].Select(x => x.Tipo));
    }

    /// <summary>compras/factura-compra 2026-12-16: dos revisadas como correctas ya no se avisan; con una nueva que se les parece, sí.</summary>
    [Fact]
    public void Duplicadas_revisadas_como_correctas_no_se_avisan_entre_ellas()
    {
        var a = D(1, "A", new(2026, 5, 22), 100m) with { Revisada = true };
        var b = D(2, "A", new(2026, 6, 1), 100m) with { Revisada = true };
        var nueva = D(3, "A", new(2026, 7, 1), 100m);
        Assert.Empty(ValidacionesCompra.Duplicadas(a, [b]));
        Assert.Equal([3], ValidacionesCompra.Duplicadas(a, [b, nueva]).Select(d => d.Otra.IdRegistro));
        Assert.Equal([1, 2], ValidacionesCompra.Duplicadas(nueva, [a, b]).Select(d => d.Otra.IdRegistro));
    }
}
