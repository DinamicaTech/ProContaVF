using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Importes;

namespace ProConta.Compras.Facturas;

/// <summary>Cuentas ya resueltas en el ejercicio para el asiento de una factura de compra.</summary>
/// <param name="Proveedor">Cuenta del proveedor o acreedor (Haber, por el total).</param>
/// <param name="Gasto">Cuenta de gasto de la factura (Debe, por las bases).</param>
/// <param name="IvaSoportado">Cuenta de IVA soportado por porcentaje (Debe), en las nacionales sin inversión del sujeto pasivo.</param>
/// <param name="Retencion">Cuenta de retención de servicios o de alquileres (Haber), si la factura retiene.</param>
/// <param name="AutoSoportado">IVA autorrepercutido, lado soportado (Debe): inversión del sujeto pasivo o intracomunitario.</param>
/// <param name="AutoRepercutido">IVA autorrepercutido, lado repercutido (Haber).</param>
/// <param name="Importacion">IVA de importación (4724001 en el prototipo).</param>
/// <param name="Suplido">Cuenta de suplidos (Debe).</param>
/// <param name="RedondeoGastos">Diferencias de redondeo cuando falta Debe.</param>
/// <param name="RedondeoIngresos">Diferencias de redondeo cuando sobra Debe.</param>
/// <param name="TipoGeneral">Tipo general del ejercicio, el de la autorrepercusión y la importación.</param>
/// <param name="NombreProveedor">Nombre del proveedor en las descripciones: el comercial si lo tiene, si no la razón social.</param>
/// <param name="NombreGasto">Nombre de la cuenta de gasto, para la descripción de su apunte.</param>
/// <param name="IvaNoDeducible">
/// La actividad del centro de coste no deduce el IVA (Actividades.Deducible = 0, contabilidad/procesos 2026-11-08): el
/// IVA soportado va al gasto y en el libro consta sin cuota deducible.
/// </param>
/// <param name="IvaCobradoPorError">Cuenta del IVA que un proveedor de la UE ha cobrado por error (SociedadesEjercicios.CuentaIVACobradoPorError).</param>
/// <param name="Aranceles">Cuenta de los aranceles del despacho de aduanas (FacturasCompra.CuentaAranceles).</param>
/// <param name="AutoPorTipo">
/// Cuentas de la autorrepercusión por porcentaje a autoliquidar (compras/pantallas 2026-12-06): en intracomunitarias e inversión del
/// sujeto pasivo, cada línea se autoliquida a su tipo (el del bien en España; 0 % = el general). Sin ellas, todo al tipo general.
/// </param>
public sealed record CuentasCompra(
    string Proveedor, string Gasto, int? IdCentroCoste, IReadOnlyDictionary<decimal, string> IvaSoportado,
    string? Retencion, string? AutoSoportado, string? AutoRepercutido, string? Importacion, string? Suplido,
    string RedondeoGastos, string RedondeoIngresos, decimal TipoGeneral, string? NombreProveedor = null, string? NombreGasto = null,
    bool IvaNoDeducible = false, IReadOnlyDictionary<decimal, (string Soportado, string Repercutido)>? AutoPorTipo = null,
    string? IvaCobradoPorError = null, string? Aranceles = null);

/// <summary>Un tramo del libro de IVA soportado (DesglosesIVASoportado).</summary>
/// <param name="Deducible">False en una actividad sin IVA deducible: el tramo va al libro con el 0 % deducible.</param>
/// <param name="Importacion">Tramo del DUA de un despacho de aduanas: va en un registro de importación aparte, con el número del DUA.</param>
public sealed record TramoLibroCompra(decimal TipoIva, decimal Base, decimal CuotaSoportada, decimal CuotaAutorrepercutida, string? CuentaSoportado, string? CuentaRepercutido,
    bool Deducible = true, bool Importacion = false)
{
    /// <summary>
    /// Cuota que se deduce. Un tramo autorrepercutido lleva la misma cuota como soportada y como autorrepercutida (como el libro
    /// importado de ContaSol; revision-incidencias 2026-12-04), así que se cuenta una vez; los grabados antes, con la soportada a 0,
    /// deducen la autorrepercutida.
    /// </summary>
    public decimal CuotaDeducible => Deducible ? (CuotaSoportada != 0m ? CuotaSoportada : CuotaAutorrepercutida) : 0m;
    public decimal PorcentajeDeducible => Deducible ? 100m : 0m;
    public TramoLibroCompra Negado() => this with { Base = -Base, CuotaSoportada = -CuotaSoportada, CuotaAutorrepercutida = -CuotaAutorrepercutida };
}

/// <summary>Registro del libro de IVA soportado de un asiento (IVASoportado y sus desgloses), en euros.</summary>
/// <param name="BienInversion">Compra de un bien de inversión (cuenta del grupo 2): en el 303 va en sus casillas y se regulariza.</param>
/// <param name="PagadoDua">Parte del total que es del DUA (su IVA y los aranceles): el registro interior del despacho de aduanas va sin ella.</param>
public sealed record LibroCompra(decimal Total, IReadOnlyList<TramoLibroCompra> Tramos, bool BienInversion = false, decimal PagadoDua = 0m)
{
    public decimal Base => Tramos.Sum(t => t.Base);
    public decimal CuotaSoportada => Tramos.Sum(t => t.CuotaSoportada);
    public decimal CuotaAutorrepercutida => Tramos.Sum(t => t.CuotaAutorrepercutida);
    public decimal CuotaDeducible => Tramos.Sum(t => t.CuotaDeducible);
    public LibroCompra Negado() => new(-Total, [.. Tramos.Select(t => t.Negado())], BienInversion, -PagadoDua);
    /// <summary>Sin registro en el libro (un asiento del ERP sin IVA soportado grabado).</summary>
    public bool Vacio => Total == 0m && Tramos.Count == 0;
}

/// <summary>Asiento propuesto con su registro del libro de IVA y el descuadre que hubo que ajustar.</summary>
public sealed record PropuestaAsientoCompra(Asiento Asiento, LibroCompra Libro, decimal Descuadre);

/// <summary>
/// Asiento de una factura de compra (compras/factura-compra/contabilizacion), sin BD:
/// Haber proveedor por el total y retención; Debe gasto por cada base (con su centro de coste), IVA soportado por tipo y
/// suplido. Con inversión del sujeto pasivo o intracomunitaria, IVA autorrepercutido al tipo general en soportado (Debe)
/// y repercutido (Haber). En la importación, el gasto es el importe / (1 + tipo general) y el resto, IVA de importación.
/// Un descuadre de hasta 0,03 € se ajusta con un apunte a la cuenta de redondeo; uno mayor, solo con un motivo escrito.
/// Los importes negativos (abonos) van en positivo al lado contrario.
/// </summary>
public static class AsientoCompra
{
    public const string MotorPropietario = "compras/factura-compra";
    public const string CodigoProceso = "COMPRA";
    public const decimal ToleranciaRedondeo = 0.03m;

    /// <summary>
    /// Lote de la factura en cada exportación: la primera es «IdRegistro»; cada contra-asiento de un trimestre cerrado
    /// abre otro, «IdRegistro.n», para que regenerar el lote nuevo no toque el asiento del trimestre cerrado.
    /// </summary>
    public static IdentidadLote Lote(int idRegistro, int generacion) => new(MotorPropietario, CodigoProceso,
        generacion <= 0 ? idRegistro.ToString(CultureInfo.InvariantCulture) : $"{idRegistro.ToString(CultureInfo.InvariantCulture)}.{generacion.ToString(CultureInfo.InvariantCulture)}");

    /// <summary>
    /// Base + cuota + IVA del DUA y aranceles − retención + suplido − total: lo que el asiento tendría de más al Debe. La importación de bienes
    /// sale del total y no descuadra.
    /// </summary>
    public static decimal Descuadre(FacturaCompra f) => f.TipoFactura == TipoFacturaCompra.ImportacionBienes ? 0m
        : Bases(f).Sum(b => b.Base) + Bases(f).Sum(b => b.Cuota) + f.ImportesDua - (f.ImporteRetencion ?? 0m) + (f.Suplido ?? 0m) - (f.ImporteTotal ?? 0m);

    /// <summary>
    /// Factura de 0 €: total, bases, cuotas, retención, suplido y DUA a 0 (compras/factura-compra/contabilizacion 2026-12-16). Se contabiliza con
    /// un asiento de importe cero y sin libro de IVA. Con el total a 0 pero alguna base con importe, se contabiliza como cualquier otra.
    /// </summary>
    public static bool EsDeImporteCero(FacturaCompra f) =>
        (f.ImporteTotal ?? 0m) == 0m && (f.ImporteRetencion ?? 0m) == 0m && (f.Suplido ?? 0m) == 0m && f.ImportesDua == 0m
        && (f.BaseImponible ?? 0m) == 0m && (f.CuotaIva ?? 0m) == 0m && f.Desgloses.All(d => d.BaseImponible == 0m && d.CuotaIva == 0m);

    /// <summary>Tipo al que se autoliquida una línea intracomunitaria o con inversión del sujeto pasivo: el suyo; con 0 %, el general.</summary>
    public static decimal TipoAutoliquidar(decimal tipoLinea, decimal tipoGeneral) => tipoLinea > 0m ? tipoLinea : tipoGeneral;

    internal static IReadOnlyList<(decimal Tipo, decimal Base, decimal Cuota)> Bases(FacturaCompra f)
    {
        if (f.Desgloses.Count > 0)
            return [.. f.Desgloses.OrderBy(d => d.Orden).Select(d => (d.TipoIva, d.BaseImponible, d.CuotaIva))];
        var b = f.BaseImponible ?? 0m;
        var c = f.CuotaIva ?? 0m;
        return [(b == 0m || c == 0m ? 0m : Math.Round(c * 100m / b, 0), b, c)];
    }

    /// <summary>
    /// Construye el asiento. <paramref name="motivoAjuste"/> permite cuadrar un descuadre mayor de 0,03 € con un apunte
    /// a la cuenta de redondeo (compras/factura-compra/contabilizacion 2026-10-29 21:05); sin motivo, devuelve null.
    /// </summary>
    public static PropuestaAsientoCompra? Construir(FacturaCompra f, ContextoSociedadEjercicio contexto, CuentasCompra cuentas, DateTime fecha, string? motivoAjuste = null)
    {
        var numero = string.IsNullOrWhiteSpace(f.NumeroFactura) ? f.Rotulo : f.NumeroFactura.Trim();
        var descripcion = Recortar(string.IsNullOrWhiteSpace(f.Concepto) ? $"Factura de compra {numero}" : f.Concepto.Trim());
        var asiento = new Asiento(contexto, fecha, descripcion);
        var motivo = $"Contabilización de la factura de compra {numero}";
        // Descripciones legibles desde cualquier mayor (compras/factura-compra/contabilizacion 2026-11-07):
        // «Fra. F-2026/125 · Instalaciones García» en el proveedor y «<qué> · Instalaciones García · Fra. F-2026/125» en el resto.
        var nombre = string.IsNullOrWhiteSpace(cuentas.NombreProveedor) ? null : cuentas.NombreProveedor.Trim();
        var abreviado = string.IsNullOrWhiteSpace(f.ConceptoAbreviado) ? null : f.ConceptoAbreviado.Trim();
        var fra = $"Fra. {numero}";
        string Linea(string que, bool conConcepto = true) => Componer([que, nombre, fra], conConcepto ? abreviado : null);
        var varios = Bases(f).Select(b => b.Tipo).Distinct().Count() > 1;
        string Gasto(decimal tipo) => Componer([$"{abreviado ?? (string.IsNullOrWhiteSpace(cuentas.NombreGasto) ? "Gasto" : cuentas.NombreGasto.Trim())}{(varios ? $" {Pct(tipo)}" : "")}", nombre, fra], null);

        void Anadir(string? cuenta, decimal valor, bool alDebe, string texto, bool conProveedor = false, int? centro = null, string? motivoApunte = null)
        {
            var importe = Importe.Redondear(valor);
            if (importe.EsCero) return;
            var debe = importe.EsNegativo ? !alDebe : alDebe;
            var absoluto = importe.Absoluto();
            asiento.Apuntes.Add(new Apunte
            {
                CodigoCuenta = (cuenta ?? "").Trim(),
                Debe = debe ? absoluto : Importe.Cero,
                Haber = debe ? Importe.Cero : absoluto,
                Descripcion = Recortar(texto),
                NumeroDocumento = numero,
                IdProveedor = conProveedor ? f.IdProveedor : null,
                IdCentroCoste = centro,
                GeneradoAutomaticamente = true,
                MotivoGeneracion = motivoApunte ?? motivo
            });
        }

        // Factura de 0 € (p. ej. la final que descuenta un pago a cuenta; propietario 2026-12-16): asiento de importe cero al proveedor y al
        // gasto, para verla en su Mayor, y sin registro en el libro de IVA (no tiene base ni cuota).
        if (EsDeImporteCero(f))
        {
            foreach (var (cuenta, texto, conProveedor) in new[] { (cuentas.Proveedor, Componer([fra, nombre], abreviado), true), (cuentas.Gasto, Gasto(0m), false) })
                asiento.Apuntes.Add(new Apunte
                {
                    CodigoCuenta = cuenta.Trim(), Debe = Importe.Cero, Haber = Importe.Cero, Descripcion = Recortar(texto), NumeroDocumento = numero,
                    IdProveedor = conProveedor ? f.IdProveedor : null, IdCentroCoste = cuentas.IdCentroCoste, GeneradoAutomaticamente = true,
                    MotivoGeneracion = $"{motivo}: todos sus importes son 0 €"
                });
            return new PropuestaAsientoCompra(asiento, new LibroCompra(0m, []), 0m);
        }

        var tramos = new List<TramoLibroCompra>();
        var total = f.ImporteTotal ?? 0m;
        // El apunte del proveedor lleva el centro de la factura, como el gasto: así el Mayor del proveedor lo muestra
        // (compras/factura-compra/contabilizacion 2026-12-12). El IVA y la retención siguen sin centro.
        Anadir(cuentas.Proveedor, total, false, Componer([fra, nombre], abreviado), conProveedor: true, centro: cuentas.IdCentroCoste);
        if ((f.ImporteRetencion ?? 0m) != 0m)
            Anadir(cuentas.Retencion, f.ImporteRetencion!.Value, false, Linea($"Retención {Pct(f.PorcentajeRetencion ?? 0m)}"));

        // Cada tipo de factura tiene su asiento (compras/factura-compra/tipo-de-operacion 2026-12-09, ejemplos por tipo).
        var tipoFactura = f.TipoFactura;
        if (tipoFactura == TipoFacturaCompra.ImportacionBienes)
        {
            // Sin IVA: todo al gasto y al libro de importación con base y sin cuota; el IVA de importación llega en el DUA (tipo 9).
            var sujeto = total + (f.ImporteRetencion ?? 0m) - (f.Suplido ?? 0m);
            var textoGasto = Componer([abreviado ?? (string.IsNullOrWhiteSpace(cuentas.NombreGasto) ? "Gasto" : cuentas.NombreGasto.Trim()), nombre, fra], null);
            Anadir(cuentas.Gasto, sujeto, true, textoGasto, centro: cuentas.IdCentroCoste);
            tramos.Add(new TramoLibroCompra(0m, sujeto, 0m, 0m, null, null, Deducible: !cuentas.IvaNoDeducible));
        }
        else if (f.SinLibro)
        {
            // Con IVA de otro país o ticket sin nuestro NIF: el IVA no se deduce, va con la base al gasto y no hay registro en el libro.
            foreach (var (tipo, b, c) in Bases(f))
                Anadir(cuentas.Gasto, b + c, true, Gasto(tipo), centro: cuentas.IdCentroCoste);
        }
        else
        {
            var autorrepercute = TiposFacturaCompra.Autoliquida(tipoFactura);
            foreach (var (tipo, b, c) in Bases(f))
            {
                Anadir(cuentas.Gasto, b, true, Gasto(tipo), centro: cuentas.IdCentroCoste);
                if (autorrepercute) continue;
                // Deducible o no, la cuota va a la 472 de su tipo (propietario 2026-11-24 18:27); el libro dice si se deduce.
                Anadir(cuentas.IvaSoportado.TryGetValue(tipo, out var cuentaIva) ? cuentaIva : "", c, true, Linea($"IVA soportado {Pct(tipo)}"));
                tramos.Add(new TramoLibroCompra(tipo, b, c, 0m, cuentaIva, null, Deducible: !cuentas.IvaNoDeducible));
            }
            if (autorrepercute)
            {
                // IVA español cobrado por error por un proveedor de la UE: no se deduce, va a su cuenta de gasto (6290900 «Auto»).
                if (f.IvaCobradoPorError && TiposFacturaCompra.EsIntracomunitaria(tipoFactura))
                    Anadir(cuentas.IvaCobradoPorError, Bases(f).Sum(x => x.Cuota), true, Linea("IVA cobrado por error"));
                var texto = tipoFactura switch
                {
                    TipoFacturaCompra.IntraBienes or TipoFacturaCompra.IntraServicios => "intracomunitario",
                    TipoFacturaCompra.ServiciosFueraUe => "servicios de fuera de la UE",
                    _ => "ISP",
                };
                // Cada línea se autoliquida a su «% a autoliquidar» (compras/pantallas 2026-12-06); sin cuentas por tipo, al general.
                List<(decimal Tipo, decimal Base)> grupos = cuentas.AutoPorTipo is null
                    ? [(Tipo: cuentas.TipoGeneral, Base: Bases(f).Sum(x => x.Base))]
                    : Bases(f).GroupBy(x => TipoAutoliquidar(x.Tipo, cuentas.TipoGeneral)).Select(g => (Tipo: g.Key, Base: g.Sum(x => x.Base))).ToList();
                foreach (var (tipo, b) in grupos)
                {
                    var (cuentaS, cuentaR) = cuentas.AutoPorTipo?.GetValueOrDefault(tipo) is { Soportado: not null } c ? c : (cuentas.AutoSoportado, cuentas.AutoRepercutido);
                    var cuota = Importe.RedondearValor(b * tipo / 100m);
                    // El lado soportado va a su 472 aunque la actividad no lo deduzca (propietario 2026-11-24 18:27); el repercutido se declara igual.
                    Anadir(cuentaS, cuota, true, Linea($"IVA soportado {Pct(tipo)} ({texto})"));
                    Anadir(cuentaR, cuota, false, Linea($"IVA autorrepercutido {Pct(tipo)} ({texto})"));
                    // La cuota va al libro como soportada y como autorrepercutida (revision-incidencias 2026-12-04): con la soportada a 0, el
                    // 303 la dejaba fuera y el cuadre de Inicio no casaba el libro con la 472.
                    tramos.Add(new TramoLibroCompra(tipo, b, cuota, cuota, cuentaS, cuentaR, Deducible: !cuentas.IvaNoDeducible));
                }
            }
            if (tipoFactura == TipoFacturaCompra.DespachoAduanas)
            {
                // El IVA del DUA a la cuenta de IVA de importación y los aranceles a compras; el DUA va al libro como importación con su número.
                var cuotaDua = f.CuotaImportacion ?? 0m;
                var baseDua = f.BaseImportacion ?? 0m;
                Anadir(cuentas.Importacion, cuotaDua, true, Linea($"IVA importación DUA {f.NumeroDua?.Trim()}".TrimEnd()));
                Anadir(cuentas.Aranceles, f.Aranceles ?? 0m, true, Linea("Aranceles"), centro: cuentas.IdCentroCoste);
                if (cuotaDua != 0m || baseDua != 0m)
                {
                    var tipoDua = baseDua == 0m ? cuentas.TipoGeneral : Math.Round(cuotaDua * 100m / baseDua, 0);
                    tramos.Add(new TramoLibroCompra(tipoDua, baseDua, cuotaDua, 0m, cuentas.Importacion, null, Deducible: !cuentas.IvaNoDeducible, Importacion: true));
                }
            }
        }
        if ((f.Suplido ?? 0m) != 0m)
            Anadir(cuentas.Suplido, f.Suplido!.Value, true, Linea("Suplidos"));

        var descuadre = asiento.TotalDebe.Valor - asiento.TotalHaber.Valor;
        if (descuadre != 0m)
        {
            var manual = Math.Abs(descuadre) > ToleranciaRedondeo;
            if (manual && string.IsNullOrWhiteSpace(motivoAjuste)) return null;
            var texto = Linea(manual ? $"Ajuste manual: {motivoAjuste!.Trim()}" : "Ajuste de redondeo", conConcepto: false);
            var explicacion = manual
                ? $"Ajuste manual de {Math.Abs(descuadre):0.00} € con motivo: {motivoAjuste!.Trim()}"
                : $"Ajuste de redondeo de {Math.Abs(descuadre):0.00} € (hasta {ToleranciaRedondeo:0.00} € se ajusta solo).";
            if (descuadre > 0m) Anadir(cuentas.RedondeoIngresos, descuadre, false, texto, motivoApunte: explicacion);
            else Anadir(cuentas.RedondeoGastos, -descuadre, true, texto, motivoApunte: explicacion);
        }
        var libro = f.SinLibro ? new LibroCompra(0m, []) : new LibroCompra(total, tramos, FacturaCompra.EsBienInversion(f.CuentaGasto), f.ImportesDua);
        return new PropuestaAsientoCompra(asiento, libro, descuadre);
    }

    /// <summary>Contra-asiento de otro: los mismos apuntes con Debe y Haber cambiados, con la fecha que se le pase (la del original o el día 1 del trimestre activo).</summary>
    public static Asiento Contra(Asiento original, ContextoSociedadEjercicio contexto, DateTime fecha, string rotulo)
    {
        var contra = new Asiento(contexto, fecha, Recortar($"Anulación de {original.Descripcion}")) { Tipo = TipoAsiento.Rectificacion };
        foreach (var a in original.Apuntes)
            contra.Apuntes.Add(new Apunte
            {
                CodigoCuenta = a.CodigoCuenta, Debe = a.Haber, Haber = a.Debe, Descripcion = a.Descripcion, NumeroDocumento = a.NumeroDocumento,
                IdProveedor = a.IdProveedor, IdCentroCoste = a.IdCentroCoste, GeneradoAutomaticamente = true,
                MotivoGeneracion = Recortar($"Contra-asiento del asiento {original.IdAsiento} de la {rotulo.ToLowerInvariant()}")
            });
        return contra;
    }

    /// <summary>Explica un descuadre: cuánto falta y qué cuotas no corresponden a su base.</summary>
    public static string ExplicarDescuadre(FacturaCompra f)
    {
        var d = Descuadre(f);
        // Con las cifras (compras/pantallas 2026-12-12): qué suma cada importe y cuánto sobra o falta.
        var partes = new List<string>
        {
            f.BaseImponible is not null && f.CuotaIva is not null && f.ImporteTotal is not null
                ? $"Los importes no cuadran: {CuadreImportesCompra.Detalle(f.ImportesCuadre)}."
                : d > 0m ? $"Las bases y cuotas suman {d:0.00} € más que el total." : $"Faltan {-d:0.00} € en las bases y cuotas para llegar al total."
        };
        if (f.TipoFactura is TipoFacturaCompra.Nacional or TipoFacturaCompra.Ticket or TipoFacturaCompra.DespachoAduanas)
            foreach (var (tipo, b, c) in Bases(f))
            {
                var esperada = Importe.RedondearValor(b * tipo / 100m);
                if (Math.Abs(esperada - c) > 0.01m)
                    partes.Add($"La cuota del {tipo:0.##} % es {c:0.00} € y a su base de {b:0.00} € le corresponden {esperada:0.00} €.");
            }
        return string.Join(" ", partes);
    }

    private static string Pct(decimal tipo) => $"{tipo:0.##}%";

    /// <summary>
    /// Une las partes con « · » y el concepto abreviado al final. Si no cabe en la descripción, se recorta primero el
    /// concepto y luego el resto por el final.
    /// </summary>
    internal static string Componer(IEnumerable<string?> partes, string? concepto)
    {
        var fijo = string.Join(" · ", partes.Where(p => !string.IsNullOrWhiteSpace(p)));
        if (string.IsNullOrWhiteSpace(concepto)) return Recortar(fijo);
        var completo = $"{fijo} · {concepto.Trim()}";
        if (completo.Length <= ReglasAsiento.LongitudDescripcion) return completo;
        var libre = ReglasAsiento.LongitudDescripcion - fijo.Length - 3;
        return libre >= 4 ? $"{fijo} · {concepto.Trim()[..libre].TrimEnd()}" : Recortar(fijo);
    }

    private static string Recortar(string texto) => texto.Length <= ReglasAsiento.LongitudDescripcion ? texto : texto[..ReglasAsiento.LongitudDescripcion];
}
