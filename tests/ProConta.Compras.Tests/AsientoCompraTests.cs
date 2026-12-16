using ProConta.Compras.Facturas;
using ProConta.Contabilidad.Asientos;
using ProConta.Nucleo.Contexto;

namespace ProConta.Compras.Tests;

/// <summary>Asiento de una factura de compra sin BD (compras/factura-compra/contabilizacion).</summary>
[Trait("Area", "Compras")]
public sealed class AsientoCompraTests
{
    private static readonly ContextoSociedadEjercicio Ctx = new("T01", 9001, 2026);
    private static readonly DateTime Hoy = new(2026, 11, 7);

    private static readonly CuentasCompra Cuentas = new("4100001", "6290000", 3,
        new Dictionary<decimal, string> { [21m] = "4720021", [10m] = "4720010", [0m] = "4720001" },
        Retencion: null, AutoSoportado: null, AutoRepercutido: null, Importacion: "4724001", Suplido: "5550010",
        RedondeoGastos: "6590000", RedondeoIngresos: "7590000", TipoGeneral: 21m);

    private static FacturaCompra Factura(decimal total, params (decimal Tipo, decimal Base, decimal Cuota)[] desgloses)
    {
        var f = new FacturaCompra
        {
            IdRegistro = 5, Ejercicio = Ctx, RutaPdf = @"X:\f.pdf", Md5 = new string('a', 32), IdProveedor = 7, CuentaContableProveedor = "4100001",
            NumeroFactura = "FV1", Fecha = new DateTime(2026, 10, 2), Concepto = "Ficticio S.L. Fact: FV1", ImporteTotal = total,
            BaseImponible = desgloses.Sum(d => d.Base), CuotaIva = desgloses.Sum(d => d.Cuota), CuentaGasto = "6290000", IdCentroCoste = 3
        };
        short orden = 1;
        foreach (var d in desgloses) f.Desgloses.Add(new DesgloseFacturaCompra(orden++, d.Tipo, d.Base, d.Cuota));
        return f;
    }

    private static IEnumerable<(string Cuenta, decimal Debe, decimal Haber)> Lineas(Asiento a) =>
        a.Apuntes.Select(x => (x.CodigoCuenta, x.Debe.Valor, x.Haber.Valor));

    [Fact]
    public void Factura_de_cero_euros_lleva_asiento_de_importe_cero_al_proveedor_y_al_gasto_y_no_va_al_libro()
    {
        // La factura final de Obramat que descuenta el pago a cuenta (propietario 2026-12-16): se ve en el Mayor, sin importes.
        var f = Factura(0m, (21m, 0m, 0m));
        Assert.True(AsientoCompra.EsDeImporteCero(f));
        var p = AsientoCompra.Construir(f, Ctx, Cuentas, Hoy)!;
        Assert.Equal([("4100001", 0m, 0m), ("6290000", 0m, 0m)], Lineas(p.Asiento));
        Assert.Equal(7, p.Asiento.Apuntes[0].IdProveedor);
        Assert.All(p.Asiento.Apuntes, a => Assert.Equal("FV1", a.NumeroDocumento));
        Assert.True(p.Libro.Vacio);
        Assert.Equal(0m, p.Descuadre);
        Assert.True(ReglasAsiento.ValidarYCuadrar(p.Asiento, PoliticaCuadre.Estricta).EsCorrecto);
        Assert.True(AsientoCompra.EsDeImporteCero(Factura(0m)));

        // Con el total a 0 pero el material y el pago a cuenta como bases, es una factura normal con sus apuntes.
        var conBases = Factura(0m, (21m, 100m, 21m), (21m, -100m, -21m));
        Assert.False(AsientoCompra.EsDeImporteCero(conBases));
        Assert.Equal(4, AsientoCompra.Construir(conBases, Ctx, Cuentas, Hoy)!.Asiento.Apuntes.Count);
    }

    [Fact]
    public void Nacional_con_dos_tipos_y_retencion_de_alquiler()
    {
        var f = Factura(157m, (21m, 100m, 21m), (10m, 50m, 5m));
        f.PorcentajeRetencion = 19m;
        f.ImporteRetencion = 19m;
        f.ClaseRetencion = ClaseRetencion.Arrendamientos;
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { Retencion = "4751000" }, Hoy)!;
        Assert.Equal(Hoy, p.Asiento.FechaContable);
        Assert.Equal(
            [("4100001", 0m, 157m), ("4751000", 0m, 19m), ("6290000", 100m, 0m), ("4720021", 21m, 0m), ("6290000", 50m, 0m), ("4720010", 5m, 0m)],
            Lineas(p.Asiento));
        Assert.All(p.Asiento.Apuntes.Where(a => a.CodigoCuenta == "6290000"), a => Assert.Equal(3, a.IdCentroCoste));
        Assert.Equal(7, p.Asiento.Apuntes[0].IdProveedor);
        // El proveedor lleva el centro de la factura; el IVA y la retención, no (compras/factura-compra/contabilizacion 2026-12-12).
        Assert.Equal(3, p.Asiento.Apuntes[0].IdCentroCoste);
        Assert.All(p.Asiento.Apuntes.Where(a => a.CodigoCuenta.StartsWith("47", StringComparison.Ordinal)), a => Assert.Null(a.IdCentroCoste));
        Assert.Equal((150m, 26m, 0m), (p.Libro.Base, p.Libro.CuotaSoportada, p.Libro.CuotaAutorrepercutida));
        Assert.True(ReglasAsiento.ValidarYCuadrar(p.Asiento, PoliticaCuadre.Estricta).EsCorrecto);
    }

    [Fact]
    public void Inversion_del_sujeto_pasivo_autorrepercute_el_tipo_general_en_soportado_y_repercutido()
    {
        var f = Factura(1000m, (0m, 1000m, 0m));
        f.TipoFactura = TipoFacturaCompra.NacionalIsp;
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { AutoSoportado = "4721021", AutoRepercutido = "4771021" }, Hoy)!;
        Assert.Equal([("4100001", 0m, 1000m), ("6290000", 1000m, 0m), ("4721021", 210m, 0m), ("4771021", 0m, 210m)], Lineas(p.Asiento));
        // La cuota va al libro como soportada y como autorrepercutida, y se deduce una sola vez (revision-incidencias 2026-12-04).
        Assert.Equal((1000m, 210m, 210m, 210m), (p.Libro.Base, p.Libro.CuotaSoportada, p.Libro.CuotaAutorrepercutida, p.Libro.CuotaDeducible));
    }

    [Fact]
    public void Actividad_sin_IVA_deducible_lleva_la_cuota_a_la_472_y_al_libro_sin_deducir()
    {
        // Propietario 2026-11-24 18:27: el IVA se contabiliza siempre en su 472; la liquidación lleva lo no deducible a la 6341.
        var f = Factura(121m, (21m, 100m, 21m));
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { IvaNoDeducible = true }, Hoy)!;
        Assert.Equal([("4100001", 0m, 121m), ("6290000", 100m, 0m), ("4720021", 21m, 0m)], Lineas(p.Asiento));
        Assert.Equal((100m, 21m, 0m), (p.Libro.Base, p.Libro.CuotaSoportada, p.Libro.CuotaDeducible));
        Assert.Equal(0m, Assert.Single(p.Libro.Tramos).PorcentajeDeducible);
        Assert.True(ReglasAsiento.ValidarYCuadrar(p.Asiento, PoliticaCuadre.Estricta).EsCorrecto);
    }

    [Fact]
    public void Inversion_del_sujeto_pasivo_sin_IVA_deducible_autorrepercute_contra_la_472()
    {
        var f = Factura(1000m, (0m, 1000m, 0m));
        f.TipoFactura = TipoFacturaCompra.NacionalIsp;
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { AutoSoportado = "4721021", AutoRepercutido = "4771021", IvaNoDeducible = true }, Hoy)!;
        Assert.Equal([("4100001", 0m, 1000m), ("6290000", 1000m, 0m), ("4721021", 210m, 0m), ("4771021", 0m, 210m)], Lineas(p.Asiento));
        Assert.Equal((210m, 0m), (p.Libro.CuotaAutorrepercutida, p.Libro.CuotaDeducible));
    }

    [Fact]
    public void Intracomunitaria_va_a_472_y_477_al_tipo_general()
    {
        var f = Factura(200m, (0m, 200m, 0m));
        f.TipoFactura = TipoFacturaCompra.IntraBienes;
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { AutoSoportado = "4720221", AutoRepercutido = "4770221" }, Hoy)!;
        Assert.Equal([("4100001", 0m, 200m), ("6290000", 200m, 0m), ("4720221", 42m, 0m), ("4770221", 0m, 42m)], Lineas(p.Asiento));
        Assert.Equal((42m, 42m, 42m), (p.Libro.CuotaSoportada, p.Libro.CuotaAutorrepercutida, p.Libro.CuotaDeducible));
    }

    [Fact]
    public void Intracomunitaria_marcada_sin_IVA_sigue_siendo_intracomunitaria()
    {
        // La marca de ISP de la ficha solo dice que la factura no lleva IVA (revision-incidencias 2026-12-04, asiento 12914).
        var f = Factura(200m, (0m, 200m, 0m));
        f.TipoFactura = TipoFacturaCompra.IntraBienes;
        Assert.False(f.IspNacional);
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { AutoSoportado = "4720121", AutoRepercutido = "4770121" }, Hoy)!;
        Assert.Equal([("4100001", 0m, 200m), ("6290000", 200m, 0m), ("4720121", 42m, 0m), ("4770121", 0m, 42m)], Lineas(p.Asiento));
        Assert.Contains("intracomunitario", p.Asiento.Apuntes[2].Descripcion);
    }

    [Fact]
    public void Intracomunitaria_autoliquida_cada_linea_a_su_porcentaje_y_el_0_al_general()
    {
        // compras/pantallas 2026-12-06: «% a autoliquidar» por línea (libros al 4 %), 21 % por defecto.
        var f = Factura(300m, (21m, 100m, 0m), (4m, 150m, 0m), (0m, 50m, 0m));
        f.TipoFactura = TipoFacturaCompra.IntraBienes;
        var porTipo = new Dictionary<decimal, (string, string)> { [21m] = ("4720121", "4770121"), [4m] = ("4720104", "4770104") };
        var p = AsientoCompra.Construir(f, Ctx, Cuentas with { AutoSoportado = "4720121", AutoRepercutido = "4770121", AutoPorTipo = porTipo }, Hoy)!;
        Assert.Equal(
            [("4100001", 0m, 300m), ("6290000", 100m, 0m), ("6290000", 150m, 0m), ("6290000", 50m, 0m),
             ("4720121", 31.5m, 0m), ("4770121", 0m, 31.5m), ("4720104", 6m, 0m), ("4770104", 0m, 6m)],
            Lineas(p.Asiento));
        Assert.Equal([(21m, 150m, 31.5m), (4m, 150m, 6m)], p.Libro.Tramos.Select(t => (t.TipoIva, t.Base, t.CuotaAutorrepercutida)));
        Assert.True(ReglasAsiento.ValidarYCuadrar(p.Asiento, PoliticaCuadre.Estricta).EsCorrecto);
    }

    [Fact]
    public void Un_tramo_antiguo_con_la_soportada_a_cero_deduce_la_autorrepercutida()
    {
        // Libros grabados por Compras antes del 2026-12-04: al leerlos para un contra-asiento, la cuota deducible no cambia.
        var antiguo = new TramoLibroCompra(21m, 1000m, 0m, 210m, "4720121", "4770121");
        Assert.Equal(210m, antiguo.CuotaDeducible);
        Assert.Equal(-210m, antiguo.Negado().CuotaDeducible);
        Assert.Equal(0m, (antiguo with { Deducible = false }).CuotaDeducible);
    }

    [Fact]
    public void Importacion_sin_IVA_lleva_todo_al_gasto()
    {
        // revision-incidencias 2026-12-04 (propietario 14:50): la importación va por defecto sin IVA (marca «la factura no lleva IVA»).
        var f = Factura(51.98m, (0m, 51.98m, 0m));
        f.TipoFactura = TipoFacturaCompra.ImportacionBienes;
        Assert.True(f.ImportacionSinIva);
        var p = AsientoCompra.Construir(f, Ctx, Cuentas, Hoy)!;
        Assert.Equal([("4100001", 0m, 51.98m), ("6290000", 51.98m, 0m)], Lineas(p.Asiento));
        var t = Assert.Single(p.Libro.Tramos);
        Assert.Equal((0m, 51.98m, 0m, 0m), (t.TipoIva, t.Base, t.CuotaSoportada, t.CuotaDeducible));
    }

    [Fact]
    public void Un_descuadre_de_hasta_tres_centimos_se_ajusta_a_la_cuenta_de_redondeo()
    {
        // 100 + 21,02 = 121,02 frente a un total de 121: sobra Debe → ingresos por redondeo.
        var p = AsientoCompra.Construir(Factura(121m, (21m, 100m, 21.02m)), Ctx, Cuentas, Hoy)!;
        Assert.Equal(0.02m, p.Descuadre);
        Assert.Equal(("7590000", 0m, 0.02m), Lineas(p.Asiento).Last());
        Assert.Equal(p.Asiento.TotalDebe, p.Asiento.TotalHaber);
        var falta = AsientoCompra.Construir(Factura(121.03m, (21m, 100m, 21m)), Ctx, Cuentas, Hoy)!;
        Assert.Equal(("6590000", 0.03m, 0m), Lineas(falta.Asiento).Last());
    }

    [Fact]
    public void Un_descuadre_mayor_solo_se_ajusta_con_motivo_y_se_explica()
    {
        var f = Factura(125m, (21m, 100m, 21m));
        Assert.Null(AsientoCompra.Construir(f, Ctx, Cuentas, Hoy));
        Assert.False(f.Cuadra);
        Assert.Contains("base 100,00 + IVA 21,00 = 121,00 €, y el total es 125,00 € (faltan 4,00 €)", AsientoCompra.ExplicarDescuadre(f));
        var p = AsientoCompra.Construir(f, Ctx, Cuentas, Hoy, "Portes sin IVA no desglosados")!;
        var ajuste = p.Asiento.Apuntes.Last();
        Assert.Equal(("6590000", 4m), (ajuste.CodigoCuenta, ajuste.Debe.Valor));
        Assert.Equal("Ajuste manual: Portes sin IVA no desglosados · Fra. FV1", ajuste.Descripcion);
        var cuota = Factura(121m, (21m, 100m, 25m));
        Assert.Contains("le corresponden 21", AsientoCompra.ExplicarDescuadre(cuota));
    }

    [Fact]
    public void Las_descripciones_llevan_el_nombre_del_proveedor_y_el_numero_y_el_concepto_abreviado()
    {
        var f = Factura(157m, (21m, 100m, 21m), (10m, 50m, 5m));
        f.NumeroFactura = "F2026125";
        f.PorcentajeRetencion = 19m;
        f.ImporteRetencion = 19m;
        f.ClaseRetencion = ClaseRetencion.Arrendamientos;
        var cuentas = Cuentas with { Retencion = "4751000", NombreProveedor = "Instalaciones García", NombreGasto = "Trabajos realizados por otras empresas" };
        var a = AsientoCompra.Construir(f, Ctx, cuentas, Hoy)!.Asiento;
        string D(string cuenta, int n = 0) => a.Apuntes.Where(x => x.CodigoCuenta == cuenta).ElementAt(n).Descripcion!;
        Assert.Equal("Fra. F2026125 · Instalaciones García", D("4100001"));
        Assert.Equal("Trabajos realizados por otras empresas 21% · Instalaciones García · Fra. F2026125", D("6290000"));
        Assert.Equal("IVA soportado 21% · Instalaciones García · Fra. F2026125", D("4720021"));
        Assert.Equal("Retención 19% · Instalaciones García · Fra. F2026125", D("4751000"));

        // Con concepto abreviado: sustituye al nombre de la cuenta de gasto y va al final en el resto.
        f.ConceptoAbreviado = "Reparación caldera";
        a = AsientoCompra.Construir(f, Ctx, cuentas, Hoy)!.Asiento;
        Assert.Equal("Fra. F2026125 · Instalaciones García · Reparación caldera", D("4100001"));
        Assert.Equal("Reparación caldera 10% · Instalaciones García · Fra. F2026125", D("6290000", 1));
        Assert.Equal("IVA soportado 10% · Instalaciones García · Fra. F2026125 · Reparación caldera", D("4720010"));

        // Si no cabe, se recorta el concepto y no el nombre ni el número.
        f.ConceptoAbreviado = new string('x', 300);
        var largo = AsientoCompra.Construir(f, Ctx, cuentas, Hoy)!.Asiento.Apuntes.First().Descripcion!;
        Assert.Equal(ReglasAsiento.LongitudDescripcion, largo.Length);
        Assert.StartsWith("Fra. F2026125 · Instalaciones García · xxx", largo);
    }

    [Fact]
    public void Un_abono_pasa_los_importes_al_lado_contrario()
    {
        var p = AsientoCompra.Construir(Factura(-121m, (21m, -100m, -21m)), Ctx, Cuentas, Hoy)!;
        Assert.Equal([("4100001", 121m, 0m), ("6290000", 0m, 100m), ("4720021", 0m, 21m)], Lineas(p.Asiento));
    }

    [Fact]
    public void El_contra_asiento_cambia_debe_y_haber_y_el_libro_se_niega()
    {
        var p = AsientoCompra.Construir(Factura(121m, (21m, 100m, 21m)), Ctx, Cuentas, Hoy)!;
        var contra = AsientoCompra.Contra(p.Asiento, Ctx, Hoy, "Factura de compra FV1");
        Assert.Equal([("4100001", 121m, 0m), ("6290000", 0m, 100m), ("4720021", 0m, 21m)], Lineas(contra));
        Assert.Equal(TipoAsiento.Rectificacion, contra.Tipo);
        Assert.Equal((-121m, -100m, -21m), (p.Libro.Negado().Total, p.Libro.Negado().Base, p.Libro.Negado().CuotaSoportada));
    }

    [Fact]
    public void Cada_contra_asiento_de_un_trimestre_cerrado_abre_otro_lote()
    {
        Assert.Equal("5", AsientoCompra.Lote(5, 0).ClaveEjecucion);
        Assert.Equal("5.2", AsientoCompra.Lote(5, 2).ClaveEjecucion);
        Assert.Equal("compras/factura-compra", AsientoCompra.Lote(5, 0).MotorPropietario);
    }

    [Fact]
    public void El_trimestre_cerrado_se_compara_con_el_trimestre_activo_del_ejercicio_de_la_factura()
    {
        var config = new ConfiguracionCompras(null, [4m, 10m, 21m, 5m], 3, null, null, null, null, null, null, null, null, null, null, null, null);
        Assert.Equal(21m, config.TipoGeneralEfectivo);
        Assert.True(ContabilizadorCompras.LoteCerrado(new EstadoExportacionCompra(0, 1, null, 2, 2026), config, 2026, Hoy));
        Assert.False(ContabilizadorCompras.LoteCerrado(new EstadoExportacionCompra(0, 1, null, 3, 2026), config, 2026, Hoy));
        Assert.False(ContabilizadorCompras.LoteCerrado(new EstadoExportacionCompra(0, 1, null, 4, 2026), config, 2026, Hoy));
        Assert.True(ContabilizadorCompras.LoteCerrado(new EstadoExportacionCompra(0, 1, null, 4, 2025), config, 2026, Hoy));
        Assert.False(ContabilizadorCompras.LoteCerrado(new EstadoExportacionCompra(0, null, null, null, null), config, 2026, Hoy));
        // En enero se puede seguir con el ejercicio anterior: cuenta su trimestre activo, no el año de hoy.
        Assert.False(ContabilizadorCompras.LoteCerrado(new EstadoExportacionCompra(0, 1, null, 3, 2025), config, 2025, new DateTime(2026, 1, 8)));
        Assert.Equal(19m, (config with { TipoGeneral = 19m }).TipoGeneralEfectivo);
    }

    [Fact]
    public void Solo_existen_los_tipos_del_catalogo_activos_o_no_y_el_cero()
    {
        var config = new ConfiguracionCompras(21m, [21m, 10m, 4m], 4, null, null, null, null, null, null, null, null, null, null, null, null,
            TodosLosTipos: [21m, 18m, 16m, 10m, 4m]);
        Assert.True(config.TipoExiste(21m));
        Assert.True(config.TipoExiste(18m));
        Assert.True(config.TipoExiste(0m));
        Assert.False(config.TipoExiste(17m));
        // Sin la lista completa, los activos.
        Assert.False((config with { TodosLosTipos = null }).TipoExiste(18m));
    }

    [Fact]
    public void Las_notas_y_la_forma_de_pago_no_afectan_al_asiento_y_el_centro_de_coste_si()
    {
        var a = Factura(121m, (21m, 100m, 21m));
        var b = Factura(121m, (21m, 100m, 21m));
        b.Notas = "Revisada";
        b.IdFormaPago = 4;
        Assert.False(FacturaCompra.AfectaAlAsiento(a, b));
        b.IdCentroCoste = 9;
        Assert.True(FacturaCompra.AfectaAlAsiento(a, b));
        var c = Factura(121m, (21m, 100m, 21m));
        c.Fecha = c.Fecha!.Value.AddDays(1);
        Assert.True(FacturaCompra.AfectaAlAsiento(a, c));
        Assert.True(FacturaCompra.AfectaAlAsiento(a, Factura(242m, (21m, 200m, 42m))));
    }

    [Fact]
    public void El_asiento_lleva_la_fecha_de_la_factura_o_el_dia_1_del_trimestre_activo()
    {
        // Trimestre 3 activo, a 5 de octubre.
        Assert.Equal(new DateTime(2026, 9, 20), TrimestreContable.FechaAsiento(new DateTime(2026, 9, 20), 2026, 3));
        Assert.Equal(new DateTime(2026, 10, 3), TrimestreContable.FechaAsiento(new DateTime(2026, 10, 3), 2026, 3));
        Assert.Equal(new DateTime(2026, 7, 1), TrimestreContable.FechaAsiento(new DateTime(2026, 6, 10), 2026, 3));
        // Una factura del año anterior, con el primer trimestre activo, va al 1 de enero.
        Assert.Equal(new DateTime(2026, 1, 1), TrimestreContable.FechaAsiento(new DateTime(2025, 12, 28), 2026, 1));
        Assert.Equal(4, TrimestreContable.Activo(null, 2025, new DateTime(2026, 1, 8)));
        Assert.Equal(3, TrimestreContable.Activo(3, 2026, Hoy));
        Assert.Equal(4, TrimestreContable.Activo(null, 2026, Hoy));
    }
}
