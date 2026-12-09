using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Iva;
using ProConta.Contabilidad.Modelos;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Compras en los modelos 303 y 347 (contabilidad/modelos-tributarios/compras-en-modelos), sin BD y con datos sintéticos: los abonos de
/// compras van en las casillas 40/41 del 303 (la base entera y solo la cuota por el porcentaje deducible) y no restan en las 28 a 39; lo
/// autorrepercutido de un abono intracomunitario o con inversión del sujeto pasivo va en las 14/15; el 390 los lleva a la 639/62; y los
/// proveedores de servicios de fuera de la UE salen en el 347 con provincia 99 y el código ISO de su país.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class ComprasEnModelosTests
{
    private const SentidoIva R = SentidoIva.Repercutido, S = SentidoIva.Soportado;
    private const OperacionIva Nac = OperacionIva.Nacional, Intra = OperacionIva.Intracomunitaria, Imp = OperacionIva.Importacion;
    private const DeduccionIva D100 = DeduccionIva.Deducible100, Pro = DeduccionIva.Prorrata, NoD = DeduccionIva.NoDeducible;
    private static readonly Declarante303 Sociedad = new("B00000000", "Sociedad sintética, SL", "ES9121000418450200051332");
    private static readonly ContactoInformativa Contacto = new("93 000 00 00", "Apellido Apellido Nombre");

    private static LineaIva L(int trim, SentidoIva sentido, DeduccionIva ded, OperacionIva op, bool isp, decimal b, decimal cuota, bool rect = false,
        string nif = "B12345674", string tercero = "Proveedor sintético", int asiento = 0, decimal tipo = 21m) =>
        new(new DateTime(2026, trim * 3, 1), trim, asiento == 0 ? 7000 + trim : asiento, sentido, op, isp, tipo, "Raíz", "Centro", "Actividad", ded, tercero, nif, $"F{trim}",
            b, cuota, sentido == SentidoIva.Soportado && (op != OperacionIva.Nacional || isp) ? cuota : 0m, null, null)
        { Rectificativa = rect };

    [Fact]
    public void ElAbonoDeUnaCompraVaEnLas40Y41YNoRestaEnLas28Y29()
    {
        var lineas = new[]
        {
            L(1, R, D100, Nac, false, 10000m, 2100m),
            L(1, S, D100, Nac, false, 1000m, 210m),
            L(1, S, D100, Nac, false, -200m, -42m, rect: true),
        };
        var d = Modelo303.Calcular(Calculo303.Calcular(lineas, 1m), 2026, 1, Sociedad, 0m);
        Assert.Equal((1000m, 210m), (d.Casilla(28), d.Casilla(29)));
        Assert.Equal((-200m, -42m), (d.Casilla(40), d.Casilla(41)));
        Assert.Equal(168m, d.Casilla(45));
        Assert.Equal(2100m - 168m, d.Casilla(46));
    }

    [Fact]
    public void EnProrrataSoloLaCuotaSeMultiplicaPorElPorcentajeYLoNoDeducibleNoEntra()
    {
        var lineas = new[]
        {
            L(2, S, Pro, Nac, false, -1000m, -210m, rect: true),
            L(2, S, D100, Nac, false, -100m, -21m, rect: true),
            L(2, S, NoD, Nac, false, -500m, -105m, rect: true),
        };
        var r = Calculo303.Calcular(lineas, 0.2m);
        var d = Modelo303.Calcular(r, 2026, 2, Sociedad, 0m);
        // Base: la entera de lo deducible (100 % y prorrata); cuota: 21 entera + 210 × 20 %.
        Assert.Equal((-1100m, -63m), (d.Casilla(40), d.Casilla(41)));
        Assert.Equal(0m, d.Casilla(28) + d.Casilla(29));
        // La parte de prorrata cuenta como deducida con la provisional, para que la regularización anual la tenga en cuenta.
        Assert.Equal(-42m, r.DeducidoProrrata(2));
        // Lo no deducible sigue en el informativo, con su signo.
        Assert.Equal(-105m, r.Linea(Calculo303.ClaveNoDeducible).En(2).Cuota);
    }

    [Fact]
    public void ElAbonoIntracomunitarioOConIspDevengaEnLas14Y15YDeduceEnLas40Y41()
    {
        var lineas = new[]
        {
            L(3, S, D100, Intra, false, 1000m, 210m),
            L(3, S, D100, Intra, false, -300m, -63m, rect: true),
            L(3, S, D100, Nac, true, 500m, 105m),
            L(3, S, D100, Nac, true, -100m, -21m, rect: true),
        };
        var d = Modelo303.Calcular(Calculo303.Calcular(lineas, 1m), 2026, 3, Sociedad, 0m);
        // Las casillas 10 a 13 no admiten negativos: solo las facturas.
        Assert.Equal((1000m, 210m, 500m, 105m), (d.Casilla(10), d.Casilla(11), d.Casilla(12), d.Casilla(13)));
        Assert.Equal((-400m, -84m), (d.Casilla(14), d.Casilla(15)));
        Assert.Equal((1000m, 210m, 500m, 105m), (d.Casilla(36), d.Casilla(37), d.Casilla(28), d.Casilla(29)));
        Assert.Equal((-400m, -84m), (d.Casilla(40), d.Casilla(41)));
        // Al 100 % deducible, la autorrepercusión no deja nada a ingresar.
        Assert.Equal(0m, d.Casilla(46));
        Assert.Empty(d.Errores);
    }

    [Fact]
    public void El390LlevaLaRectificacionDeDeduccionesALas639Y62()
    {
        var lineas = new List<LineaIva>();
        for (var t = 1; t <= 4; t++)
            lineas.AddRange([L(t, R, D100, Nac, false, 5000m, 1050m), L(t, S, D100, Nac, false, 1000m, 210m), L(t, S, D100, Nac, false, -100m * t, -21m * t, rect: true),
                L(t, S, D100, Intra, false, -10m, -2.10m, rect: true)]);
        var iva = CalculoIvaEjercicio.Calcular(lineas, 1m, null);
        var t303 = Enumerable.Range(1, 4).Select(q => Modelo303.Calcular(iva.Modelo303, 2026, q, Sociedad, 0m)).ToList();
        var d = Modelo390.Calcular(lineas, iva, t303, 2026, Sociedad, null, _ => false);
        Assert.Equal((t303.Sum(x => x.Casilla(40)), t303.Sum(x => x.Casilla(41))), (d.Casilla(639), d.Casilla(62)));
        Assert.Equal((-1040m, -218.40m), (d.Casilla(639), d.Casilla(62)));
        Assert.Equal(t303.Sum(x => x.Casilla(45)), d.Casilla(64));
        Assert.Equal(t303.Sum(x => x.Casilla(27)), d.Casilla(34));
        Assert.Equal(4000m, d.Casilla(48));
    }

    private static RegistroIvaLeido Registro(decimal base_, bool anulacion = false, bool enlazada = false) =>
        new(S, 1, new DateTime(2026, 5, 10), ClasificadorLineasIva.CodigoInterior, false, "Proveedor sintético", "B12345674", "F1",
            [new DesgloseIvaLeido(base_, 21m, base_ * 0.21m, 0m)], [new ApunteIvaLeido("4720021", base_ > 0 ? base_ * 0.21m : 0m, base_ < 0 ? -base_ * 0.21m : 0m, null)])
        { Anulacion = anulacion, Rectificativa = enlazada };

    [Theory]
    [InlineData(-100, false, false, true)]   // abono con total negativo
    [InlineData(100, false, true, true)]     // rectificativa enlazada a la factura que corrige
    [InlineData(100, false, false, false)]   // factura normal
    [InlineData(100, true, false, true)]     // anulación (contra-asiento) de un abono: va con el signo cambiado
    [InlineData(-100, true, false, false)]   // anulación de una factura normal
    public void ElClasificadorReconoceLosAbonosDeCompras(int base_, bool anulacion, bool enlazada, bool esperado)
    {
        var l = ClasificadorLineasIva.Clasificar([Registro(base_, anulacion, enlazada)], 2026, new Dictionary<int, ActividadIva>(), new Dictionary<int, CentroIva>()).Single();
        Assert.Equal(esperado, l.Rectificativa);
    }

    [Fact]
    public void LosServiciosDeFueraDeLaUeVanAl347ConProvincia99YSuPais()
    {
        const string us = "US123456789", gb = "GB987654321", ch = "CHE123", sinPais = "XX000";
        var lineas = new[]
        {
            // Servicios de fuera de la UE: con inversión del sujeto pasivo (tipo nuevo) o grabados antes como exterior con 477.
            L(1, S, D100, Nac, true, 2000m, 420m, nif: us, tercero: "Proveedor USA"),
            L(2, S, D100, Intra, false, 1500m, 315m, nif: us, tercero: "Proveedor USA"),
            L(3, S, D100, Nac, true, -200m, -42m, rect: true, nif: us, tercero: "Proveedor USA"),
            // Por debajo del umbral.
            L(1, S, D100, Nac, true, 3000m, 630m, nif: gb, tercero: "Proveedor pequeño"),
            // Importación de bienes: no va.
            L(1, S, D100, Imp, false, 9000m, 0m, nif: ch, tercero: "Importación"),
            // Con retención: no va.
            L(2, S, D100, Nac, true, 8000m, 1680m, nif: gb, tercero: "Proveedor pequeño", asiento: 9999),
            // Sin país conocido: error.
            L(4, S, D100, Nac, true, 4000m, 840m, nif: sinPais, tercero: "Sin país"),
        };
        string? Pais(string? nif) => nif switch { us => "US", gb => "GB", ch => "CH", sinPais => "", _ => null };
        var d = Modelo347.Calcular(lineas, 2026, Sociedad, l => true, _ => "08001", null, Pais, l => l.IdAsiento == 9999);
        Assert.Equal(new[] { us, sinPais }, d.Declarados.Select(x => x.Nif).Order(StringComparer.Ordinal));
        var u = d.Declarados.Single(x => x.Nif == us);
        Assert.Equal(('A', "99", "US", true, 3300m), (u.Clave, u.Provincia, u.Pais, u.InversionSujetoPasivo, u.Total));
        Assert.Equal(new[] { 2000m, 1500m, -200m, 0m }, u.Trimestres);
        Assert.Contains(d.Errores, e => e.Contains("Sin país") && e.Contains("país"));
        Assert.DoesNotContain(d.Avisos, a => a.Contains("Proveedor USA"));

        var ok = d with { Errores = [], Declarados = [.. d.Declarados.Where(x => x.Nif == us)] };
        var (_, t2) = Modelo347.Registros(ok, Contacto, "3472600000001");
        var r = t2.Single();
        Assert.Equal(new string(' ', 9), r.Substring(17, 9));                 // 18-26: sin NIF español
        Assert.Equal("PROVEEDOR USA", r.Substring(35, 40).TrimEnd());
        Assert.Equal(("99", "US", "A"), (r.Substring(76, 2), r.Substring(78, 2), r.Substring(81, 1)));
        Assert.Equal(" 000000000330000", r.Substring(82, 16));
        Assert.Equal("X", r.Substring(281, 1));                               // inversión del sujeto pasivo
    }

    [Theory]
    [InlineData("840", null, "US")]
    [InlineData("20", null, "AD")]
    [InlineData("CHE", null, "CH")]
    [InlineData("GB", null, "GB")]
    [InlineData(null, "US-12.345", "US")]
    [InlineData("999", null, "")]
    [InlineData(null, "123456", "")]
    public void ElPaisDelNoResidenteSaleDeSuFichaODeSuNif(string? pais, string? nif, string esperado) =>
        Assert.Equal(esperado, Modelo347.PaisIso(pais, nif));
}
