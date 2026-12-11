using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Contabilidad.Mayor.Numeracion;
using ProConta.Norma43.Similares;

namespace ProConta.Norma43.FacturasPendientes;

/// <summary>Situación de un cargo en Compras › Facturas pendientes desde el banco.</summary>
public enum SituacionFacturaBanco
{
    FaltaFactura,
    Probable,
    FacturaEncontrada,
    NoNecesita,
}

/// <summary>Patrón de una regla aprendida: el NIF del acreedor SEPA o un texto del emisor.</summary>
public enum TipoPatronEmisor
{
    Nif,
    Texto,
}

/// <summary>Una pista de la clasificación con sus puntos (positivo = espera factura) y el trozo del texto del banco que la ha dado, para resaltarlo.</summary>
public sealed record PistaFacturaBanco(int Puntos, string Texto, string? Resaltar = null, string? Motivo = null);

/// <summary>Regla aprendida (EmisoresSinFacturaN43): lo de ese emisor no necesita factura.</summary>
public sealed record ReglaEmisorSinFactura(int Id, TipoPatronEmisor Tipo, string Patron, string Motivo, DateTime FechaHora, string? Operador)
{
    public string Descripcion => Tipo == TipoPatronEmisor.Nif ? $"NIF del acreedor {Patron}" : $"el texto contiene «{Patron}»";

    /// <summary>¿Vale para este movimiento? NIF: el del acreedor SEPA o cualquiera del texto; texto: dentro del texto del banco, sin acentos ni mayúsculas.</summary>
    public bool Encaja(LecturaBancoN43 lectura, string? texto) => Tipo == TipoPatronEmisor.Nif
        ? lectura.Nifs.Contains(Patron.Trim().ToUpperInvariant(), StringComparer.Ordinal)
        : LectorTextoBancoN43.Normalizar(Patron) is { Length: > 0 } p && $" {LectorTextoBancoN43.Normalizar(texto)} ".Contains($" {p} ", StringComparison.Ordinal);
}

/// <summary>Marca de una línea (MarcasFacturaLineaN43): «No necesita factura» para esa línea, o «Volver a esperar factura» cuando una regla la quitaba.</summary>
public sealed record MarcaFacturaLinea(int IdLinea, bool NecesitaFactura, string? Motivo, DateTime FechaHora, string? Operador);

/// <summary>Tercero con rol Proveedor o Acreedor en la sociedad, con las identidades de sus subcuentas 40/41.</summary>
public sealed record TerceroFacturaBanco(int IdTercero, int IdProveedor, string Nombre, string? NombreComercial, string? Nif, string? Email, IReadOnlySet<int> Identidades);

/// <summary>Tercero que encaja con el texto del banco y cómo: por el NIF, por el nombre entero o por su primera palabra.</summary>
public sealed record TerceroEncontrado(TerceroFacturaBanco Tercero, bool PorNif, bool NombreExacto);

/// <summary>Un movimiento parecido (norma43/movimientos-similares) con su cuenta y si tiene factura de compra enlazada.</summary>
public sealed record ParecidoFacturaBanco(int Porcentaje, string? Cuenta, string? NombreCuenta, bool ConFactura, int? IdIdentidad = null);

/// <summary>Factura de compra sin enlazar del mismo importe (norma43/busqueda-por-importe).</summary>
public sealed record FacturaCompraBanco(int IdRegistro, string Numero, DateTime Fecha, decimal Importe, string? Proveedor);

/// <summary>Todo lo que se sabe de un cargo para clasificarlo.</summary>
/// <param name="CuentaAsignada">Cuenta que ya tiene puesta la línea sin contabilizar (null si ninguna o si es la 555).</param>
/// <param name="Anulacion">Devolución con tarjeta que anula el cargo (texto para la pista); null si no la hay.</param>
/// <param name="EncontradaDelEmisor">
/// La factura encontrada es del emisor del cargo (su NIF o su proveedor están en el texto, o es del tercero que encaja): true; de otro
/// proveedor distinto del tercero que encaja: false; sin saberlo: null.
/// </param>
/// <param name="Pago">Contabilizado contra la 40/41 de un proveedor sin casar con ninguna de sus facturas; null si no.</param>
public sealed record DatosFacturaBanco(
    MovimientoBancoN43 Movimiento, LecturaBancoN43 Lectura, TerceroEncontrado? Tercero, IReadOnlyList<ParecidoFacturaBanco> Parecidos,
    FacturaCompraBanco? Encontrada = null, ReglaEmisorSinFactura? Regla = null, MarcaFacturaLinea? Marca = null, string? Anulacion = null,
    string? CuentaAsignada = null, bool? EncontradaDelEmisor = null, PagoSinCasar? Pago = null);

/// <summary>Resultado: situación, confianza (0 a 100), pistas con sus puntos y, si no necesita factura, el motivo.</summary>
public sealed record ClasificacionFacturaBanco(SituacionFacturaBanco Situacion, int Confianza, IReadOnlyList<PistaFacturaBanco> Pistas, string? Motivo)
{
    /// <summary>La pista que más pesa (en valor absoluto); a igualdad, la primera.</summary>
    public PistaFacturaBanco? Principal => Pistas.Count == 0 ? null : Pistas.OrderByDescending(p => Math.Abs(p.Puntos)).First();

    public static string Texto(SituacionFacturaBanco s) => s switch
    {
        SituacionFacturaBanco.FaltaFactura => "Falta factura",
        SituacionFacturaBanco.Probable => "Probable",
        SituacionFacturaBanco.FacturaEncontrada => "Factura encontrada sin enlazar",
        _ => "No necesita factura",
    };
}

/// <summary>
/// Clasificación por puntos de compras/facturas-pendientes-desde-banco (decisión 2026-12-04 20:30, P3 A), sin BD. Cada pista suma o resta y se
/// enseña con sus puntos; la confianza es la suma limitada a 0–100: <see cref="UmbralFalta"/> o más, «Falta factura»; de <see cref="UmbralProbable"/>
/// a <see cref="UmbralFalta"/> − 1, «Probable»; menos, «No necesita factura». La regla aprendida o la marca de la línea deciden solas (±100). Una
/// factura de compra sin enlazar del mismo importe pasa la línea a «Factura encontrada sin enlazar» si es del emisor del cargo o, sin poder
/// saberlo, si la confianza llega a «Probable» (afinado con los datos reales: con importes pequeños siempre hay alguna factura del mismo importe);
/// la regla o la marca de «no necesita factura» mandan sobre ella. Los pesos son las constantes de esta clase.
/// </summary>
public static class ClasificadorFacturasBanco
{
    public const int UmbralFalta = 60;
    public const int UmbralProbable = 20;

    public const int PuntosDecide = 100;
    public const int PuntosSepaEmpresa = 40;
    public const int PuntosSepaPublico = -40;
    public const int PuntosSepaComunidad = -10;
    public const int PuntosTerceroNif = 30;
    public const int PuntosTerceroNombreExacto = 35;
    public const int PuntosTerceroNombre = 30;
    public const int PuntosHistorialFacturaMucho = 30;
    public const int PuntosHistorialFactura = 20;
    public const int PuntosHistorialSinFacturaPoco = -20;
    public const int PuntosHistorialSinFactura = -40;
    public const int PuntosHistorialSinFacturaMucho = -60;
    public const int PuntosHistorialGastoDirecto = -10;
    public const int PuntosTextoFactura = 20;
    public const int PuntosTextoPresupuesto = 15;
    public const int PuntosTextoImpuesto = -60;
    public const int PuntosTextoComision = -40;
    public const int PuntosTextoReembolso = -40;
    public const int PuntosTipoCargo = -20;
    public const int PuntosTipoRecibo = 20;
    public const int PuntosTipoTransferencia = 20;
    public const int PuntosTipoTarjeta = 20;
    public const int PuntosReintegro = -10;
    public const int PuntosAnulada = -100;
    public const int PuntosCuentaAsignadaTercero = 20;
    public const int PuntosCuentaAsignadaSinFactura = -40;
    public const int PuntosPagoProveedor = 30;
    public const int PuntosPagoSinFacturas = 40;
    public const int PuntosPagoParcial = 20;

    /// <summary>Similitud mínima de un movimiento parecido para el historial: la del avance del detalle de Líneas N43.</summary>
    public const int MinimoParecido = ReglasSimilaresN43.MinimoAvance;

    /// <summary>Días entre un pago con tarjeta y su devolución para que la anule.</summary>
    public const int DiasDevolucion = 3;

    /// <summary>Prefijos de cuentas a las que van movimientos sin factura de compra: impuestos, Seguridad Social, nóminas, comisiones, intereses, préstamos, socios y traspasos.</summary>
    public static readonly IReadOnlyList<string> CuentasSinFactura =
        ["465", "475", "476", "4751", "4709", "631", "640", "642", "626", "662", "669", "170", "520", "551", "553", "5729999", "572"];

    /// <summary>Motivos de «No necesita factura…», en el orden del desplegable.</summary>
    public static readonly IReadOnlyList<string> Motivos =
        ["Impuesto o tasa", "Seguridad Social", "Nómina", "Préstamo", "Comisión bancaria", "Traspaso entre cuentas", "Otro"];

    private const RegexOptions Op = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly (Regex Patron, int Puntos, string Texto, string Motivo)[] TextosFijos =
    [
        (new(@"A\.E\.A\.T|\bAEAT\b|AGENCIA TRIBUTARIA|IMPOSTOS|PRES\.UN\.|\bTRIBUTS?\b|I\.B\.I|\bIBI\b|AJUNTAMENT|AYUNTAMIENTO|\bAJ\.|ECOTAXA|DIPUTACI|\bORGT\b|\bIVTM\b|OTHRTAXS|TRIBUT METROPOLITA", Op),
            PuntosTextoImpuesto, "Pago de un impuesto o una tasa: no lleva factura", "Impuesto o tasa"),
        (new(@"\bTGSS\b|TESORERIA GENERAL|COTIZACION|SEGURIDAD SOCIAL|R\.E\.AUTONOMOS", Op),
            PuntosTextoImpuesto, "Cuota de la Seguridad Social (TGSS): no lleva factura", "Seguridad Social"),
        (new(@"\bN[OÓ]MINA\b", Op), PuntosTextoImpuesto, "Pago de una nómina: no lleva factura", "Nómina"),
        (new(@"\bTRASPASO\b", Op), PuntosTextoImpuesto, "Traspaso entre cuentas: no lleva factura", "Traspaso entre cuentas"),
        (new(@"\bPR[EÉ]STAMO\b|AMORTIZACION PRESTAMO", Op), PuntosTextoImpuesto, "Cuota de un préstamo: no lleva factura", "Préstamo"),
        (new(@"LIQUIDACION DEL CONTRATO|COMISI[OÓ]N(?:ES)? (?:DE )?(?:MANTENIMIENTO|ADMINISTRACI|SERVICIO)", Op),
            PuntosTextoComision, "Liquidación o comisión del propio banco", "Comisión bancaria"),
        (new(@"\bREEMBOLSO\b|DEVOLUCI\S{1,2}N (?:PARCIAL )?(?:DE )?RESERVA|DEV\.? ?FIAN", Op),
            PuntosTextoReembolso, "Devolución de dinero a un cliente: no es una compra", "Otro"),
    ];

    private static readonly Regex Minuta = new(@"\bMINUTA\b", Op);
    private static readonly Regex PresupuestoTexto = new(@"\b(PRESUPUESTO|PROFORMA|PEDIDO|OFERTA)\b", Op);

    /// <summary>Situación que corresponde a una confianza.</summary>
    public static SituacionFacturaBanco Umbral(int confianza) =>
        confianza >= UmbralFalta ? SituacionFacturaBanco.FaltaFactura : confianza >= UmbralProbable ? SituacionFacturaBanco.Probable : SituacionFacturaBanco.NoNecesita;

    public static ClasificacionFacturaBanco Clasificar(DatosFacturaBanco d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var l = d.Lectura;
        var texto = d.Movimiento.Texto;

        // La marca de la línea y la regla aprendida deciden solas.
        if (d.Marca is { } marca)
        {
            var cuando = $"{marca.Operador ?? "operador"}, {marca.FechaHora:dd/MM/yyyy}";
            if (!marca.NecesitaFactura)
                return new(SituacionFacturaBanco.NoNecesita, 0, [new(-PuntosDecide, $"Marcada a mano: no necesita factura ({cuando})", null, marca.Motivo)], marca.Motivo ?? "Otro");
            var pista = new PistaFacturaBanco(PuntosDecide, $"Marcada a mano: espera factura ({cuando})");
            return d.Encontrada is not null
                ? new(SituacionFacturaBanco.FacturaEncontrada, 100, [pista, PistaEncontrada(d.Encontrada)], null)
                : new(SituacionFacturaBanco.FaltaFactura, 100, [pista], null);
        }
        if (d.Regla is { } regla)
            return new(SituacionFacturaBanco.NoNecesita, 0,
                [new(-PuntosDecide, $"Regla aprendida: {regla.Descripcion} no necesita factura ({regla.Operador ?? "operador"}, {regla.FechaHora:dd/MM/yyyy})",
                    regla.Tipo == TipoPatronEmisor.Texto ? regla.Patron : null, regla.Motivo)], regla.Motivo);

        var pistas = new List<PistaFacturaBanco>();
        if (d.Anulacion is { } anulacion) pistas.Add(new(PuntosAnulada, anulacion, null, "Otro"));

        // NIF del identificador de acreedor SEPA.
        if (l.NifAcreedor is { } nif)
        {
            if (LectorTextoBancoN43.EsOrganismoPublico(nif))
                pistas.Add(new(PuntosSepaPublico, $"NIF del acreedor de un organismo público ({nif}): impuesto o tasa", nif, "Impuesto o tasa"));
            else if (LectorTextoBancoN43.EsComunidad(nif))
                pistas.Add(new(PuntosSepaComunidad, $"NIF del acreedor de una comunidad ({nif}): suele pasar cuotas sin factura", nif, "Otro"));
            else
                pistas.Add(new(PuntosSepaEmpresa, $"Identificador de acreedor SEPA con NIF de empresa o profesional ({nif})", nif));
        }

        // Pagado a un proveedor sin casar: el proveedor se conoce por la subcuenta, y su saldo dice si hay facturas sin pagar que lo cubran.
        PistaFacturaBanco? saldo = null;
        if (d.Pago is { } pago)
        {
            var nombre = pago.Nombre is { Length: > 0 } n ? $" ({n})" : "";
            pistas.Add(new(PuntosPagoProveedor, $"Pagado a la {pago.Subcuenta}{nombre} sin casar con ninguna de sus facturas" +
                (pago.Numero is { } num ? $": lleva el número {num}, que no es de ninguna factura de la subcuenta" : "")));
            saldo = PistaSaldo(pago);
            pistas.Add(saldo);
        }
        // Tercero con rol Proveedor o Acreedor.
        else if (d.Tercero is { } t)
            pistas.Add(t.PorNif
                ? new(PuntosTerceroNif, $"El NIF coincide con el tercero {t.Tercero.Nombre}", t.Tercero.Nif)
                : new(t.NombreExacto ? PuntosTerceroNombreExacto : PuntosTerceroNombre,
                    $"El nombre {(t.NombreExacto ? "coincide" : "se parece al")} del tercero {t.Tercero.Nombre}", null));

        // Historial de movimientos parecidos.
        if (Historial(d.Parecidos, d.Tercero?.Tercero) is { } h) pistas.Add(h);

        // Cuenta que ya tiene puesta la línea sin contabilizar.
        if (d.Pago is null && d.CuentaAsignada is { Length: > 0 } cuenta)
        {
            if (cuenta.StartsWith("40", StringComparison.Ordinal) || cuenta.StartsWith("41", StringComparison.Ordinal))
                pistas.Add(new(PuntosCuentaAsignadaTercero, $"Ya tiene puesta la cuenta de proveedor o acreedor {cuenta}"));
            else if (SinFactura(cuenta))
                pistas.Add(new(PuntosCuentaAsignadaSinFactura, $"Ya tiene puesta la cuenta {cuenta}, de movimientos sin factura"));
        }

        // Textos.
        var fijo = TextosFijos.Select(x => (x, m: x.Patron.Match(texto))).FirstOrDefault(x => x.m.Success);
        if (fijo.m is { Success: true })
            pistas.Add(new(fijo.x.Puntos, fijo.x.Texto, fijo.m.Value, fijo.x.Motivo));
        if (l.NumeroFactura is { } numero)
            pistas.Add(new(PuntosTextoFactura, $"El texto lleva un número de factura: {numero}", numero));
        else if (Minuta.Match(texto) is { Success: true } mi)
            pistas.Add(new(PuntosTextoPresupuesto, "«Minuta»: honorarios de un profesional; la factura lleva retención", mi.Value));
        else if (PresupuestoTexto.Match(texto) is { Success: true } pr)
            pistas.Add(new(PuntosTextoPresupuesto, $"El texto menciona un {pr.Value.ToLowerInvariant()}: suele seguirle una factura", pr.Value));

        // Tipo N43.
        pistas.Add(l.Tipo switch
        {
            LectorTextoBancoN43.Cargo => new(PuntosTipoCargo, "Cargo del tipo 17: intereses, comisiones, gastos e impuestos", null, "Comisión bancaria"),
            LectorTextoBancoN43.Recibo => new(PuntosTipoRecibo, "Recibo domiciliado"),
            LectorTextoBancoN43.Transferencia => new(PuntosTipoTransferencia, "Transferencia emitida"),
            LectorTextoBancoN43.Tarjeta => new(PuntosTipoTarjeta, "Pago con tarjeta a un comercio"),
            LectorTextoBancoN43.Reintegro => new(PuntosReintegro, "Reintegro en efectivo: la factura, si existe, es un ticket"),
            LectorTextoBancoN43.Prestamo => new(PuntosTextoImpuesto, "Cuota de un préstamo", null, "Préstamo"),
            LectorTextoBancoN43.SeguridadSocial => new(PuntosTextoImpuesto, "Nómina o seguros sociales", null, "Seguridad Social"),
            _ => new(0, "Tipo de movimiento sin pista"),
        });
        if (l.PayPal) pistas.Add(new(0, "Cobro a través de PayPal: el emisor real es el que va al final del texto", "PayPal"));
        if (d.Tercero is null && d.Pago is null && pistas.Sum(p => p.Puntos) >= UmbralProbable && l.EmisorUtil)
            pistas.Add(new(0, "Ningún proveedor ni acreedor con ese nombre o NIF: se puede dar de alta"));

        pistas = pistas.Where(p => p.Puntos != 0 || p.Texto != "Tipo de movimiento sin pista").ToList();
        var confianza = Math.Clamp(pistas.Sum(p => p.Puntos), 0, 100);
        // Pago a un proveedor cubierto por facturas suyas sin pagar: la factura está registrada, solo falta casarla (o enlazar la encontrada).
        if (d.Pago is { CubiertoDelTodo: true } && saldo is not null)
        {
            pistas.Remove(saldo);
            pistas.Insert(0, saldo);
            if (d.Encontrada is { } suya && d.EncontradaDelEmisor != false) pistas.Insert(1, PistaEncontrada(suya));
            return new(SituacionFacturaBanco.FacturaEncontrada, confianza, pistas, null);
        }
        if (d.Encontrada is { } enc)
        {
            // Con importes pequeños hay facturas del mismo importe de cualquiera: cuenta si es del emisor o, sin saberlo, si el cargo ya parece una compra.
            if (d.EncontradaDelEmisor == true || d.EncontradaDelEmisor is null && confianza >= UmbralProbable)
            {
                pistas.Insert(0, PistaEncontrada(enc));
                return new(SituacionFacturaBanco.FacturaEncontrada, confianza, pistas, null);
            }
            pistas.Add(new(0, $"Hay una factura de compra del mismo importe ({enc.Numero} del {enc.Fecha:dd/MM/yyyy}{(enc.Proveedor is { } pv ? ", de " + pv : "")}), " +
                "pero no parece de este emisor: no la tomo como suya"));
        }
        var situacion = Umbral(confianza);
        string? motivo = null;
        if (situacion == SituacionFacturaBanco.NoNecesita)
            motivo = pistas.Where(p => p.Puntos < 0 && p.Motivo is not null).OrderBy(p => p.Puntos).Select(p => p.Motivo).FirstOrDefault() ?? "Sin indicios de factura";
        return new(situacion, confianza, pistas, motivo);
    }

    /// <summary>
    /// Pista del saldo de la subcuenta de un pago sin casar: sin facturas sin pagar que lo cubran, casi seguro falta la factura (+40); si cubren
    /// solo una parte, falta la del resto (+20); si lo cubren del todo, la factura está registrada y solo falta casarla (sin puntos: la línea va a
    /// «Factura encontrada sin enlazar», ver <see cref="Clasificar"/>).
    /// </summary>
    public static PistaFacturaBanco PistaSaldo(PagoSinCasar pago)
    {
        ArgumentNullException.ThrowIfNull(pago);
        var es = CultureInfo.GetCultureInfo("es-ES");
        if (pago.Facturas.Count == 0 || pago.Cubierto <= 0m)
            return new(PuntosPagoSinFacturas, $"La {pago.Subcuenta} no tiene ninguna factura sin pagar que cubra el pago: falta la factura");
        var lista = string.Join(", ", pago.Facturas.Take(4).Select(f => $"{f.Numero} del {f.Fecha:dd/MM/yyyy}")) + (pago.Facturas.Count > 4 ? $" y {pago.Facturas.Count - 4} más" : "");
        if (pago.CubiertoDelTodo)
            return new(0, $"La factura está registrada: la {pago.Subcuenta} tiene facturas sin pagar que cubren el pago ({lista}). " +
                "Pon su número al pago en el Mayor de la subcuenta (Ctrl+N)");
        return new(PuntosPagoParcial, $"Las facturas sin pagar de la {pago.Subcuenta} ({lista}) solo cubren {pago.Cubierto.ToString("N2", es)} €: " +
            $"falta factura por {(pago.Importe - pago.Cubierto).ToString("N2", es)} €");
    }

    private static PistaFacturaBanco PistaEncontrada(FacturaCompraBanco f) =>
        new(0, $"Hay una factura de compra sin enlazar del mismo importe: {f.Numero} del {f.Fecha:dd/MM/yyyy}" + (f.Proveedor is { } p ? $", de {p}" : ""));

    /// <summary>¿Es una cuenta de movimientos sin factura (impuestos, Seguridad Social, nóminas, comisiones, préstamos, traspasos)?</summary>
    public static bool SinFactura(string? cuenta) => cuenta is { Length: > 0 } && CuentasSinFactura.Any(p => cuenta.StartsWith(p, StringComparison.Ordinal));

    /// <summary>
    /// Pista del historial: de los movimientos parecidos con cuenta (sin los aparcados en una 555), la cuenta más repetida. A una 40/41 o con
    /// factura enlazada suma (+20, o +30 si son 3 o más y al menos el 80 %); a una cuenta sin factura resta (−20 con uno solo, −40, o −60 con 3 o
    /// más y el 80 %); a otra cuenta de gasto sin factura, −10. Si la cuenta más repetida no llega a la mitad, no hay pista.
    /// </summary>
    public static PistaFacturaBanco? Historial(IReadOnlyList<ParecidoFacturaBanco> parecidos, TerceroFacturaBanco? tercero = null)
    {
        var validos = parecidos.Where(p => p.Porcentaje >= MinimoParecido && p.Cuenta is { Length: > 0 } c && !c.StartsWith("555", StringComparison.Ordinal)).ToList();
        if (validos.Count == 0) return null;
        var mayor = validos.GroupBy(p => p.Cuenta!).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Count(x => x.ConFactura)).First();
        var n = validos.Count;
        var veces = mayor.Count();
        if (veces * 2 < n) return null;
        var cuenta = mayor.Key;
        var nombre = mayor.First().NombreCuenta is { Length: > 0 } nc ? $" ({nc})" : "";
        var mucho = n >= 3 && veces * 5 >= n * 4;
        var conFactura = mayor.Count(x => x.ConFactura);
        var resumen = $"{veces} de {n} movimientos parecidos fueron a la {cuenta}{nombre}";
        if (cuenta.StartsWith("40", StringComparison.Ordinal) || cuenta.StartsWith("41", StringComparison.Ordinal) || conFactura * 2 >= veces && conFactura > 0)
            return new(mucho ? PuntosHistorialFacturaMucho : PuntosHistorialFactura, $"Historial: {resumen}" + (conFactura > 0 ? $", {conFactura} con factura enlazada" : ""));
        if (SinFactura(cuenta))
        {
            var motivo = cuenta switch
            {
                _ when cuenta.StartsWith("475", StringComparison.Ordinal) || cuenta.StartsWith("476", StringComparison.Ordinal)
                       || cuenta.StartsWith("631", StringComparison.Ordinal) || cuenta.StartsWith("4709", StringComparison.Ordinal) => "Impuesto o tasa",
                _ when cuenta.StartsWith("642", StringComparison.Ordinal) => "Seguridad Social",
                _ when cuenta.StartsWith("640", StringComparison.Ordinal) || cuenta.StartsWith("465", StringComparison.Ordinal) => "Nómina",
                _ when cuenta.StartsWith("626", StringComparison.Ordinal) => "Comisión bancaria",
                _ when cuenta.StartsWith("170", StringComparison.Ordinal) || cuenta.StartsWith("520", StringComparison.Ordinal) || cuenta.StartsWith("662", StringComparison.Ordinal) => "Préstamo",
                _ when cuenta.StartsWith("57", StringComparison.Ordinal) => "Traspaso entre cuentas",
                _ => "Otro",
            };
            return new(n == 1 ? PuntosHistorialSinFacturaPoco : mucho ? PuntosHistorialSinFacturaMucho : PuntosHistorialSinFactura, $"Historial: {resumen}, sin factura", null, motivo);
        }
        if (cuenta.StartsWith('6') || cuenta.StartsWith('2'))
            return new(PuntosHistorialGastoDirecto, $"Historial: {resumen}, directos al gasto y sin factura enlazada");
        return new(0, $"Historial: {resumen}");
    }

    // ---------- tercero ----------

    /// <summary>Palabras que no distinguen a un tercero por sí solas (formas jurídicas y palabras muy comunes en los nombres).</summary>
    private static readonly HashSet<string> Comunes = new(StringComparer.Ordinal)
    {
        "sociedad", "limitada", "anonima", "unipersonal", "laboral", "cooperativa", "civil", "profesional", "comunidad", "bienes", "slu", "sau", "sll", "slp",
        "scp", "sarl", "cie", "sca", "gmbh", "ltd", "inc", "europe", "espana", "iberica", "servicios", "servicio", "comercial", "grupo", "global",
        "international", "internacional", "clientes", "suministros", "ingenieria", "instalaciones", "construcciones", "distribuciones", "consulting",
        "seguros", "banco", "caixa", "hotel", "talleres", "tienda", "online", "spain", "the", "and", "del", "las", "los", "para", "compra", "internet",
        "recibo", "transferencia", "factura", "pago", "tarjeta", "comision", "software", "systems", "solutions", "home", "tech",
        "technology", "store", "shop", "payments", "pay", "marketplace", "españa", "espanya", "catalunya", "cataluna", "barcelona", "madrid",
        "castelldefels", "gava", "reserva", "alquiler",
    };

    /// <summary>
    /// Tercero que encaja con el movimiento: primero por NIF (el del acreedor SEPA o uno del texto que no es el del deudor); si no, por el nombre
    /// (razón social o nombre comercial, ver <see cref="NombreEnTexto"/>). Con varios, el de más palabras en común.
    /// <paramref name="excluidas"/>: palabras del nombre de las sociedades.
    /// </summary>
    public static TerceroEncontrado? BuscarTercero(MovimientoBancoN43 m, LecturaBancoN43 l, IReadOnlyList<TerceroFacturaBanco> terceros, IEnumerable<string>? excluidas = null)
    {
        ArgumentNullException.ThrowIfNull(terceros);
        foreach (var nif in l.Nifs)
            if (terceros.FirstOrDefault(t => string.Equals(Nif(t.Nif), nif, StringComparison.Ordinal)) is { } porNif)
                return new(porNif, true, false);
        var fuera = (excluidas ?? []).ToHashSet(StringComparer.Ordinal);
        // Con tarjeta, solo el comercio: «COMPRA TELEFONICA EN …» es la forma de compra, y la población no es el nombre.
        var texto = l.Comercio ?? m.Texto;
        var palabras = LectorTextoBancoN43.PalabrasEmisor(texto, fuera);
        if (palabras.Count == 0) return null;
        TerceroEncontrado? mejor = null;
        var mejorPeso = 0;
        foreach (var t in terceros)
            foreach (var nombre in new[] { t.Nombre, t.NombreComercial })
            {
                var (peso, exacto) = Coincidencia(nombre, texto, palabras, fuera);
                if (peso > mejorPeso) { mejorPeso = peso; mejor = new(t, false, exacto); }
            }
        return mejor;
    }

    /// <summary>
    /// ¿Está el nombre de un tercero en el texto del banco? Se miran sus palabras distintivas (sin formas jurídicas, palabras muy comunes ni las del
    /// nombre de la sociedad): con una sola, tiene que estar y tener 5 letras o más; con varias, la primera y al menos dos tercios de ellas. Dos
    /// palabras valen como la misma si son iguales o, con 6 letras o más la corta, una empieza por la otra (el banco corta los nombres).
    /// </summary>
    public static bool NombreEnTexto(string? nombre, string? texto, IEnumerable<string>? excluidas = null)
    {
        var fuera = (excluidas ?? []).ToHashSet(StringComparer.Ordinal);
        return Coincidencia(nombre, texto, LectorTextoBancoN43.PalabrasEmisor(texto, fuera), fuera).Peso > 0;
    }

    private static (int Peso, bool Exacto) Coincidencia(string? nombre, string? texto, IReadOnlyList<string> palabras, IReadOnlySet<string> fuera)
    {
        var claves = ReglasSimilaresN43.Palabras(nombre).Where(p => !Comunes.Contains(p) && !fuera.Contains(p)).ToList();
        if (claves.Count == 0 || palabras.Count == 0) return (0, false);
        bool Esta(string c) => palabras.Any(p => Igual(c, p));
        var encontradas = claves.Count(Esta);
        // Con una sola palabra distintiva no vale empezar por: «informa» no es «información».
        var vale = claves.Count == 1 ? claves[0].Length >= 5 && palabras.Contains(claves[0])
            : Esta(claves[0]) && encontradas >= 2 && encontradas * 3 >= claves.Count * 2;
        if (!vale) return (0, false);
        var normal = " " + LectorTextoBancoN43.Normalizar(texto) + " ";
        var exacto = normal.Contains(" " + string.Join(" ", claves.Select(c => c.ToUpperInvariant())) + " ", StringComparison.Ordinal);
        return (10 * encontradas + (exacto ? 5 : 0), exacto);
    }

    /// <summary>Iguales o, con 6 letras o más la más corta, una empieza por la otra.</summary>
    private static bool Igual(string a, string b) =>
        a == b || (Math.Min(a.Length, b.Length) >= 6 && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)));

    private static string Nif(string? nif) => (nif ?? "").Trim().ToUpperInvariant().Replace("-", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal) is var n && n.StartsWith("ES", StringComparison.Ordinal) && n.Length == 11 ? n[2..] : (nif ?? "").Trim().ToUpperInvariant();

    // ---------- devoluciones con tarjeta ----------

    private static readonly Regex Devolucion = new(@"\bDEVOLUCI[OÓ]N\b", Op);

    /// <summary>
    /// Devolución que anula un pago con tarjeta: abonos con «DEVOLUCIÓN» del mismo comercio (palabras parecidas al menos al 50 %) a
    /// <see cref="DiasDevolucion"/> días o menos que suman el importe del cargo. Devuelve el texto de la pista o null.
    /// </summary>
    public static string? Anulacion(MovimientoBancoN43 cargo, LecturaBancoN43 lectura, IEnumerable<MovimientoBancoN43> abonos)
    {
        ArgumentNullException.ThrowIfNull(cargo);
        ArgumentNullException.ThrowIfNull(abonos);
        if (lectura.Tipo != LectorTextoBancoN43.Tarjeta || lectura.Comercio is not { Length: > 0 } comercio) return null;
        var palabras = ReglasSimilaresN43.Palabras(comercio);
        var candidatas = abonos.Where(a => !a.EsCargo && Devolucion.IsMatch(a.Texto) && Math.Abs((a.Fecha.Date - cargo.Fecha.Date).Days) <= DiasDevolucion
                                           && ReglasSimilaresN43.Similitud(palabras, ReglasSimilaresN43.Palabras(a.Texto)) > 0
                                           && palabras.All(p => ReglasSimilaresN43.Palabras(a.Texto).Any(w => ReglasSimilaresN43.MismaPalabra(p, w))))
            .OrderBy(a => Math.Abs((a.Fecha.Date - cargo.Fecha.Date).Days)).ToList();
        if (candidatas.Count == 0) return null;
        var una = candidatas.FirstOrDefault(a => a.Importe == cargo.Importe);
        if (una is not null) return $"Anulada: devolución de compra con tarjeta de {comercio} por el mismo importe el {una.Fecha:dd/MM/yyyy}";
        var suma = candidatas.Sum(a => a.Importe);
        return suma == cargo.Importe
            ? $"Anulada: {candidatas.Count} devoluciones de compra con tarjeta de {comercio} suman el importe del cargo"
            : null;
    }

    /// <summary>Datos para pedir la factura al proveedor, en texto para pegar en un correo.</summary>
    public static string DatosParaPedir(MovimientoBancoN43 m, LecturaBancoN43 l) =>
        string.Join(Environment.NewLine,
            $"Fecha del cargo: {m.Fecha:dd/MM/yyyy}",
            $"Importe: {m.Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €",
            $"Banco: {m.Banco ?? "—"}",
            $"Referencia: {l.Referencia ?? "—"}",
            $"Concepto del banco: {m.Texto.Trim()}");
}
