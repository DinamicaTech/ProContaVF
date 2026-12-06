using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Centimos;
using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.ListaAsientos;
using ProConta.Contabilidad.Mayor;

namespace ProConta.Contabilidad.TipologiasAsientos;

/// <summary>
/// Tipología de un asiento (contabilidad/asientos/analisis-por-tipologia-de-asientos 2026-12-04 18:05): sale de su documento de origen
/// (factura de compra o de venta y su libro de IVA, línea N43), del proceso que lo grabó (motor y código del lote) o, en un manual, de su
/// plantilla. Los asientos importados de ContaSol enlazados con una factura o una línea N43 del ERP reciben la misma tipología; sin
/// documento, se deduce de las cuentas y se dice. Cada tipología lleva los rasgos que la deciden («Por qué es de esta tipología»).
/// </summary>
public static class ClasificadorTipologias
{
    public static ProgramaAsiento Programa(AsientoDiario a) =>
        string.Equals(a.MotorPropietario?.Trim(), OpcionesLote.MotorImportadorContaSol, StringComparison.Ordinal) ? ProgramaAsiento.ContaSol : ProgramaAsiento.ProConta;

    public static Tipologia Clasificar(AsientoDiario a, DocumentosTipologia? documentos)
    {
        var d = documentos ?? DocumentosTipologia.Ninguno;
        var contaSol = Programa(a) == ProgramaAsiento.ContaSol;
        var rasgos = new List<string>();
        if (contaSol) rasgos.Add("Generado por: ContaSol (importado)");
        var motor = (a.MotorPropietario ?? "").Trim();
        var codigo = (a.CodigoProceso ?? "").Trim();

        // Procesos de ProConta que no son de un documento.
        if (!contaSol && a.EsAutomatico)
        {
            switch (motor)
            {
                case "compras/factura-compra" when codigo == "COMPENSACION":
                    rasgos.Add("Origen: compensación de la comisión de una plataforma (410 contra 430)");
                    return new Tipologia("Compensación de comisión de plataforma", OrigenesTipologia.Compras, rasgos);
                case "nominas":
                    rasgos.Add("Origen: importación de nóminas");
                    if (codigo == "NOMINA_ANULACION") rasgos.Add("Anula la nómina de una importación deshecha");
                    rasgos.AddRange(Cuentas3("Cuentas", a));
                    return new Tipologia(codigo == "NOMINA_ANULACION" ? "Anulación de nómina" : "Nómina", OrigenesTipologia.Nominas, rasgos);
                case "norma43/conciliacion" when codigo == "LINEA_N43_555":
                    rasgos.Add("Origen: línea Norma 43 que pasa de la 555 a su cuenta definitiva");
                    return new Tipologia("Reclasificación de una partida pendiente de aplicación (555)", OrigenesTipologia.Bancos, rasgos);
                case "norma43/conciliacion":
                case "compras/factura-compra":
                case "facturacion/factura-venta":
                    break;
                default:
                    return Proceso(a, motor, codigo, rasgos);
            }
        }

        if (d.Compra is { } c) return Compra(a, c, d.Libro, rasgos, contaSol);
        if (d.Venta is { } v) return Venta(a, v, d.Libro, rasgos, contaSol);
        if (d.Linea is { } l)
        {
            rasgos.Add($"Origen: línea Norma 43 ({(l.Sentido == 'D' ? "cargo" : "abono")})" + (contaSol ? " del ERP enlazada con el asiento" : ""));
            return Banco(a, l.Sentido, l.ReciboRemesa, rasgos, false);
        }
        if (d.Libro is { } libro)
        {
            rasgos.Add(contaSol ? "Sin factura enlazada: tipología tomada del libro de IVA del asiento" : "Origen: libro de IVA del asiento");
            return libro.Soportado
                ? Compra(a, new CompraTipologia(0, libro.TipoOperacion ?? 0, null, libro.InversionSujetoPasivo, 0m, null, 0m, 0m, null, false, false, null, null), libro, rasgos, contaSol, conFactura: false)
                : Venta(a, new VentaTipologia(0, "F1", false, false, 0m, false, null), libro, rasgos, contaSol, conFactura: false);
        }
        if (!contaSol && !a.EsAutomatico)
        {
            rasgos.Add("Origen: asiento manual");
            if (a.Plantilla is { } p)
            {
                rasgos.Add($"Plantilla: {p}");
                return new Tipologia($"Manual con plantilla «{p}»", OrigenesTipologia.Manuales, rasgos);
            }
            rasgos.Add("Sin plantilla: la tipología no se puede deducir más");
            return new Tipologia("Manual sin plantilla", OrigenesTipologia.Manuales, rasgos);
        }
        if (!contaSol && motor == "facturacion/factura-venta")
        {
            rasgos.Add("Origen: factura de venta (no se ha encontrado la factura enlazada)");
            return new Tipologia("Factura de venta sin la factura enlazada", OrigenesTipologia.Ventas, rasgos);
        }
        if (!contaSol && motor == "compras/factura-compra")
        {
            rasgos.Add("Origen: factura de compra (no se ha encontrado la factura enlazada)");
            return new Tipologia("Factura de compra sin la factura enlazada", OrigenesTipologia.Compras, rasgos);
        }
        return DeducirDeCuentas(a, rasgos);
    }

    // ---------- compras ----------

    private static Tipologia Compra(AsientoDiario a, CompraTipologia c, LibroIvaTipologia? libro, List<string> rasgos, bool contaSol, bool conFactura = true)
    {
        if (conFactura) rasgos.Add(contaSol ? "Tipología tomada de la factura de compra del ERP enlazada con el asiento" : "Origen: factura de compra");
        var operacion = libro?.TipoOperacion is int lo && !conFactura ? lo : c.TipoOperacion;
        var op = operacion switch { 1 => "intracomunitaria", 2 => "de importación", _ => "nacional" };
        rasgos.Add("Operación: " + (operacion switch { 1 => "intracomunitaria", 2 => "importación", _ => "nacional" }));
        var producto = operacion == 1 ? c.TipoProducto switch { 1 => " de servicios", 2 => " de bienes", _ => "" } : "";
        if (producto.Length > 0) rasgos.Add("Producto:" + producto[3..]);
        var bien = libro?.BienInversion == true || (c.ConceptoGasto?.Trim() is { Length: > 0 } g && g[0] == '2');
        // Abono sin marca de rectificativa (decisión 2026-12-05 17:15): el proveedor queda al Debe.
        var abono = !c.Rectificativa && !c.Anulacion && SaldoDeudor(a, "40", "41") > 0m;
        var nombre = (c.Rectificativa ? "Factura de compra rectificativa " : abono ? "Factura de compra rectificativa (abono) " : "Factura de compra ") + op + producto + (bien ? " de bien de inversión" : "");
        if (c.Rectificativa) rasgos.Add("Rectificativa o abono de otra factura del proveedor");
        if (abono) rasgos.Add("Abono: el proveedor queda al Debe, aunque la factura no está marcada como rectificativa");
        if (bien) rasgos.Add("Bien de inversión (grupo 2): va al libro de bienes de inversión");

        var con = new List<string>();
        var isp = c.InversionSujetoPasivo || libro?.InversionSujetoPasivo == true;
        if (isp) { con.Add("inversión del sujeto pasivo"); rasgos.Add("Inversión del sujeto pasivo: el IVA se autorrepercute"); }
        // Sin libro de IVA, cada subcuenta 472 distinta cuenta como un tipo.
        var nTipos = libro?.Tipos.Count ?? a.Apuntes.Where(l => l.Cuenta.StartsWith("472", StringComparison.Ordinal)).Select(l => l.Cuenta.Trim()).Distinct().Count();
        var textoTipos = libro is null ? $"{nTipos} subcuenta{(nTipos == 1 ? "" : "s")} 472 (sin libro de IVA)" : TextoTipologias.Enumerar(libro.Tipos.Select(TextoTipologias.Porcentaje).ToList());
        // Deducción: la aplicada en el libro y, si no, la de la actividad en la fecha (1, prorrata, cuenta como «entre 0 y 100»).
        decimal? deducible = libro?.PorcentajeDeducible ?? c.Deducible switch { 0 => 0m, 1 => 50m, 2 => 100m, _ => null };
        string? actividad = null;
        if (nTipos == 0)
        {
            con.Add(libro?.NoSujeta == true ? "operación no sujeta" : "sin IVA");
            rasgos.Add(libro?.NoSujeta == true ? "IVA: operación no sujeta" : libro?.Exenta == true ? "IVA: exenta" : "Sin cuota de IVA");
        }
        else
        {
            var iva = nTipos == 1 ? "IVA" : $"{nTipos} tipos de IVA";
            rasgos.Add("IVA: " + textoTipos);
            if (deducible == 0m) { con.Add(iva + " no deducible"); actividad = c.Actividad; rasgos.Add("Deducción: no deducible" + (c.Actividad is { } act ? $" (actividad {act} en la fecha de la factura)" : "") + ": el IVA va al gasto"); }
            else if (deducible is > 0m and < 100m) { con.Add(iva + " en prorrata"); actividad = c.Actividad; rasgos.Add("Deducción: por prorrata" + (c.Actividad is { } act ? $" (actividad {act})" : "")); }
            else { con.Add(iva); rasgos.Add("Deducción: 100 %" + (c.Actividad is { } act ? $" (actividad {act})" : "")); }
        }
        if (c.TipoRetencion is 1 or 2 || c.ImporteRetencion != 0m || c.PorcentajeRetencion != 0m)
        {
            var clase = c.TipoRetencion switch { 1 => "profesionales", 2 => "arrendamientos", _ => null };
            con.Add(clase is null ? "retención" : "retención de " + clase);
            rasgos.Add("Retención: " + (clase ?? "sin clase") + (c.PorcentajeRetencion != 0m ? " " + TextoTipologias.Porcentaje(c.PorcentajeRetencion) : ""));
        }
        else rasgos.Add("Sin retención");
        if (c.Suplido != 0m) { con.Add("suplidos"); rasgos.Add("Suplidos: gasto pagado por cuenta nuestra, sin IVA"); }
        nombre += con.Count > 0 ? " con " + TextoTipologias.Enumerar(con) : "";
        if (actividad is not null) nombre += $" ({actividad})";
        if (c.Anulacion) { rasgos.Insert(contaSol ? 1 : 0, "Es el contra-asiento que anula la contabilización de la factura"); nombre = "Anulación: " + Minuscula(nombre); }
        return new Tipologia(nombre, OrigenesTipologia.Compras, rasgos);
    }

    // ---------- ventas ----------

    private static Tipologia Venta(AsientoDiario a, VentaTipologia v, LibroIvaTipologia? libro, List<string> rasgos, bool contaSol, bool conFactura = true)
    {
        if (conFactura) rasgos.Add(contaSol ? "Tipología tomada de la factura de venta del ERP enlazada con el asiento" : "Origen: factura de venta");
        var tipo = v.TipoFactura.Trim().ToUpperInvariant();
        var rectificativa = v.Rectificativa || tipo.StartsWith('R');
        // Abono sin marca de rectificativa (decisión 2026-12-05 17:15): el cliente queda al Haber.
        var abono = !rectificativa && !v.Anulacion && SaldoDeudor(a, "43", "44") < 0m;
        var nombre = rectificativa ? "Factura rectificativa de venta" : abono ? "Factura rectificativa de venta (abono)" : tipo == "F2" ? "Factura simplificada de venta" : "Factura de venta";
        if (abono) rasgos.Add("Abono: el cliente queda al Haber, aunque la factura no está marcada como rectificativa");
        if (tipo.Length > 0 && conFactura) rasgos.Add($"Tipo de factura: {tipo}");
        if (v.Actividad is { } act) { nombre += $" ({act})"; rasgos.Add($"Actividad: {act}"); }
        string? adjetivo = null;
        var con = new List<string>();
        var tipos = libro?.Tipos ?? [];
        if (libro is null)
            rasgos.Add("Sin libro de IVA en el asiento");
        if (tipos.Count == 0 && libro is not null)
        {
            adjetivo = libro.Exenta ? "exenta" : libro.NoSujeta ? "no sujeta" : "sin IVA";
            rasgos.Add("IVA: " + adjetivo);
        }
        else if (tipos.Count > 0)
        {
            con.Add(tipos.Count == 1 ? "IVA" : $"{tipos.Count} tipos de IVA");
            rasgos.Add("IVA: " + TextoTipologias.Enumerar(tipos.Select(TextoTipologias.Porcentaje).ToList()));
            if (libro!.Exenta) { con.Add("parte exenta"); rasgos.Add("Con alguna línea exenta"); }
        }
        if (v.Retencion != 0m) { con.Add("retención"); rasgos.Add("Retención practicada por el cliente"); }
        else if (conFactura) rasgos.Add("Sin retención");
        if (v.Suplidos) { con.Add("suplidos"); rasgos.Add("Suplidos: líneas sin IVA por cuenta del cliente"); }
        if (adjetivo is not null) nombre += " " + adjetivo;
        if (con.Count > 0) nombre += (adjetivo is null ? " con " : " y con ") + TextoTipologias.Enumerar(con);
        if (v.Anulacion) { rasgos.Insert(contaSol ? 1 : 0, "Es el contra-asiento que anula la contabilización de la factura"); nombre = "Anulación: " + Minuscula(nombre); }
        return new Tipologia(nombre, OrigenesTipologia.Ventas, rasgos);
    }

    // ---------- bancos ----------

    private static Tipologia Banco(AsientoDiario a, char sentido, bool reciboRemesa, List<string> rasgos, bool deducida)
    {
        // Un recibo de remesa es de un cliente; otra línea de una remesa explotada (p. ej. transferencias de dividendos a la 526) se nombra
        // por su contrapartida como cualquier movimiento (decisión 2026-12-05 17:15).
        if (reciboRemesa && a.Apuntes.Any(l => l.Cuenta.StartsWith("43", StringComparison.Ordinal) || l.Cuenta.StartsWith("44", StringComparison.Ordinal)))
        {
            rasgos.Add("Recibo de una remesa explotada (extracto ficticio): un asiento por recibo, así que una remesa de 5 o de 15 recibos da la misma forma");
            return new Tipologia(sentido == 'D' ? "Devolución de un recibo de remesa" : "Cobro de un recibo de remesa explotada", OrigenesTipologia.Bancos, rasgos, deducida);
        }
        if (reciboRemesa) rasgos.Add("Línea de una remesa explotada (extracto ficticio) sin cliente: se nombra por su contrapartida");
        var otras = a.Apuntes.Where(l => !l.Cuenta.StartsWith("572", StringComparison.Ordinal)).Select(l => l.Cuenta.Trim()).ToList();
        string nombre;
        if (otras.Count == 0) nombre = "Traspaso entre bancos";
        else
        {
            bool Hay(params string[] p) => otras.Any(c => p.Any(x => c.StartsWith(x, StringComparison.Ordinal)));
            var abono = sentido == 'H';
            nombre =
                Hay("526") ? "Pago de dividendos"
                : Hay("465", "640") ? "Pago de nóminas"
                : Hay("476") ? "Pago a la Seguridad Social"
                : Hay("4751") ? "Pago de retenciones a Hacienda"
                : Hay("4750") ? "Pago del IVA a Hacienda"
                : Hay("4752") ? "Pago del Impuesto sobre Sociedades"
                : Hay("470", "471", "473") ? (abono ? "Cobro de una devolución de Hacienda" : "Pago a cuenta a Hacienda")
                : Hay("47") ? "Movimiento con Hacienda"
                : Hay("430", "431", "432", "433", "434", "435", "436", "438", "440", "441", "449") ? (abono ? "Cobro de cliente" : "Pago o devolución a cliente")
                : Hay("410", "411", "419") ? (abono ? "Cobro de acreedor (devolución o abono)" : "Pago a acreedor")
                : Hay("400", "401", "403", "404", "405", "406", "407") ? (abono ? "Cobro de proveedor (devolución o abono)" : "Pago a proveedor")
                : Hay("555") ? "Movimiento a partidas pendientes de aplicación (555)"
                : Hay("170", "171", "520", "521") ? "Préstamo o crédito (cuota o disposición)"
                : Hay("551", "552", "553") ? "Cuenta corriente con socios o del grupo"
                : Hay("626") ? "Comisión bancaria"
                : Hay("662", "663", "665", "669") ? "Gastos financieros"
                : Hay("76") ? "Ingresos financieros"
                : Hay("25", "54") ? "Inversión financiera"
                : Hay("6") ? "Gasto pagado por banco sin factura"
                : Hay("7") ? "Ingreso cobrado por banco sin factura"
                : $"Movimiento bancario con la {Cuenta3(otras[0])}";
            rasgos.Add("Contrapartida: " + TextoTipologias.Enumerar(otras.Select(Cuenta3).Distinct().ToList()));
        }
        if (deducida) rasgos.Add("Sin documento enlazado: tipología deducida de las cuentas (572 y su contrapartida)");
        return new Tipologia(nombre, OrigenesTipologia.Bancos, rasgos, deducida);
    }

    // ---------- procesos ----------

    private static Tipologia Proceso(AsientoDiario a, string motor, string codigo, List<string> rasgos)
    {
        var nombre = (motor, codigo) switch
        {
            ("contabilidad/procesos/cierre-ejercicio", "REGULARIZACION") => "Regularización del resultado",
            ("contabilidad/procesos/cierre-ejercicio", "CIERRE") => "Cierre del ejercicio",
            ("contabilidad/procesos/cierre-ejercicio", "APERTURA") => "Apertura del ejercicio",
            ("contabilidad/procesos/facturas-pendientes-recibir", "PROVISION") => "Facturas pendientes de recibir: provisión",
            ("contabilidad/procesos/facturas-pendientes-recibir", "REVERSION") => "Facturas pendientes de recibir: reversión",
            ("contabilidad/procesos/liquidacion-iva", "REGULARIZACION_BIENES_INVERSION") => "Regularización de bienes de inversión",
            ("contabilidad/procesos/liquidacion-iva", "VENTA_BIEN_INVERSION") => "Venta de un bien de inversión (regularización única)",
            ("contabilidad/procesos/liquidacion-iva", "LIQUIDACION_IVA") => LiquidacionIva(a),
            _ when motor == ServicioCentimos.Motor => "Céntimos residuales",
            _ => CalculadoraAsientos.NombreProceso(motor, codigo),
        };
        rasgos.Add($"Origen: proceso {CalculadoraAsientos.NombreProceso(motor, codigo)}");
        if (codigo.Length > 0) rasgos.Add($"Código del lote: {codigo}");
        if (a.CorregidoAMano) rasgos.Add("Corregido a mano después de generarse");
        return new Tipologia(nombre, OrigenesTipologia.Procesos, rasgos);
    }

    private static string LiquidacionIva(AsientoDiario a) =>
        a.Apuntes.Any(l => l.Cuenta.StartsWith("4750", StringComparison.Ordinal) && l.Haber != 0m) ? "Liquidación de IVA a ingresar"
        : a.Apuntes.Any(l => l.Cuenta.StartsWith("4700", StringComparison.Ordinal) && l.Debe != 0m) ? "Liquidación de IVA a devolver o compensar"
        : "Liquidación de IVA";

    // ---------- sin documento: de las cuentas ----------

    /// <summary>Tipología de un asiento sin documento, por sus cuentas (sobre todo, lo importado de ContaSol).</summary>
    public static Tipologia DeducirDeCuentas(AsientoDiario a, List<string>? rasgos = null)
    {
        rasgos ??= [];
        bool Hay(params string[] p) => a.Apuntes.Any(l => p.Any(x => l.Cuenta.StartsWith(x, StringComparison.Ordinal)));
        bool HayD(string p) => a.Apuntes.Any(l => l.Debe != 0m && l.Cuenta.StartsWith(p, StringComparison.Ordinal));
        bool HayH(string p) => a.Apuntes.Any(l => l.Haber != 0m && l.Cuenta.StartsWith(p, StringComparison.Ordinal));
        Tipologia T(string nombre, string origen)
        {
            rasgos.Add("Sin documento enlazado: tipología deducida de las cuentas (" + TextoTipologias.Enumerar(a.Apuntes.Select(l => Cuenta3(l.Cuenta)).Distinct().ToList()) + ")");
            return new Tipologia(nombre, origen, rasgos, true);
        }

        if (a.TipoAsiento == TiposAsientoMayor.Apertura) return T("Apertura del ejercicio", OrigenesTipologia.Procesos);
        if (a.TipoAsiento == TiposAsientoMayor.Cierre) return T("Cierre del ejercicio", OrigenesTipologia.Procesos);
        if (Hay("129") && Hay("6", "7")) return T("Regularización del resultado", OrigenesTipologia.Procesos);
        if (Hay("572"))
        {
            var cargo = a.Apuntes.Where(l => l.Cuenta.StartsWith("572", StringComparison.Ordinal)).Sum(l => l.Haber - l.Debe) > 0m;
            return Banco(a, cargo ? 'D' : 'H', false, rasgos, true);
        }
        if (Hay("640", "641")) return T("Nómina", OrigenesTipologia.Nominas);
        if (Hay("68") && Hay("28")) return T("Amortización de activos", OrigenesTipologia.Procesos);
        if (HayD("477") && HayH("472")) return T(LiquidacionIva(a), OrigenesTipologia.Procesos);
        if (Programa(a) == ProgramaAsiento.ContaSol && EsRegularizacionIvaContaSol(a))
        {
            // Decisión 2026-12-05 17:15: ContaSol liquidaba el IVA con un asiento por cuenta contra la 6341/6391 o entre la 4750, la 4700 y la 4729.
            rasgos.Add("Regularización de IVA de ContaSol: solo cuentas de IVA (472, 477, 4700, 4750) y de ajustes de la imposición indirecta (634, 639); todos sus asientos son una sola forma");
            rasgos.Add("Sin documento enlazado: tipología deducida de las cuentas (" + TextoTipologias.Enumerar(a.Apuntes.Select(l => Cuenta3(l.Cuenta)).Distinct().ToList()) + ")");
            return new Tipologia("Regularización de IVA (ContaSol)", OrigenesTipologia.Procesos, rasgos, true, UnaForma: true);
        }
        if (Hay("630") && Hay("4752", "473")) return T("Impuesto sobre Sociedades", OrigenesTipologia.Procesos);
        if (Hay("526") && Hay("129", "113")) return T("Reparto de dividendos", OrigenesTipologia.Procesos);
        if (Hay("129") && Hay("11", "12")) return T("Aplicación del resultado", OrigenesTipologia.Procesos);
        if (Hay("472") && Hay("40", "41")) return T("Factura de compra sin factura enlazada", OrigenesTipologia.Compras);
        if (Hay("477") && Hay("43", "44")) return T("Factura de venta sin factura enlazada", OrigenesTipologia.Ventas);
        if (Hay("40", "41") && Hay("6", "2")) return T("Gasto o compra con proveedor sin factura enlazada", OrigenesTipologia.Compras);
        if (Hay("43", "44") && Hay("7")) return T("Ingreso con cliente sin factura enlazada", OrigenesTipologia.Ventas);
        var grupos = a.Apuntes.Select(l => l.Cuenta.Trim()).Where(c => c.Length > 0).Select(c => c[..1]).Distinct().Order(StringComparer.Ordinal).ToList();
        return T(grupos.Count <= 1 ? $"Asiento sin documento dentro del grupo {grupos.FirstOrDefault() ?? "?"}" : $"Asiento sin documento entre los grupos {TextoTipologias.Enumerar(grupos)}",
            OrigenesTipologia.Manuales);
    }

    // ---------- ayudas ----------

    /// <summary>Saldo Debe menos Haber de los apuntes a cuentas que empiezan por alguno de los prefijos.</summary>
    private static decimal SaldoDeudor(AsientoDiario a, params string[] prefijos) =>
        a.Apuntes.Where(l => prefijos.Any(p => l.Cuenta.Trim().StartsWith(p, StringComparison.Ordinal))).Sum(l => l.Debe - l.Haber);

    private static readonly string[] CuentasIva = ["472", "477", "4700", "4750"];

    /// <summary>Solo cuentas de IVA (472, 477, 4700, 4750) y de ajustes de la imposición indirecta (634, 639), con alguna de IVA.</summary>
    private static bool EsRegularizacionIvaContaSol(AsientoDiario a)
    {
        bool Iva(string c) => CuentasIva.Any(p => c.StartsWith(p, StringComparison.Ordinal));
        var cuentas = a.Apuntes.Select(l => l.Cuenta.Trim()).ToList();
        return cuentas.Count > 0 && cuentas.Any(Iva) && cuentas.All(c => Iva(c) || c.StartsWith("634", StringComparison.Ordinal) || c.StartsWith("639", StringComparison.Ordinal));
    }

    private static IEnumerable<string> Cuentas3(string titulo, AsientoDiario a) =>
        [$"{titulo}: {TextoTipologias.Enumerar(a.Apuntes.Select(l => Cuenta3(l.Cuenta)).Distinct().ToList())}"];

    private static string Cuenta3(string c) => c.Trim().Length <= 3 ? c.Trim() : c.Trim()[..3];

    private static string Minuscula(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];
}
