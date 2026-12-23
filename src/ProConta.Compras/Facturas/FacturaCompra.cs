using ProConta.Compras.Reconocimiento;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Facturas;

/// <summary>Un tipo de IVA de la factura de compra (DesglosesFacturaCompra). <c>TipoIva</c> es un porcentaje (21 = 21 %).</summary>
public sealed record DesgloseFacturaCompra(short Orden, decimal TipoIva, decimal BaseImponible, decimal CuotaIva, decimal? Confianza = null, string? Evidencia = null);

/// <summary>Tipo de operación de la compra (FacturasCompra.TipoOperacion, con los códigos del ERP).</summary>
public enum OperacionCompra { Nacional = 0, Intracomunitaria = 1, Importacion = 2 }

/// <summary>Tipo de producto (FacturasCompra.TipoProducto, con los códigos del ERP).</summary>
public enum ProductoCompra { Servicios = 1, Bienes = 2 }

/// <summary>Clase de la retención (FacturasCompra.TipoRetencion): profesionales (servicios remunerados) o arrendamientos.</summary>
public enum ClaseRetencion { Profesionales = 1, Arrendamientos = 2 }

/// <summary>Tipo de retención que se ofrece en la ficha (catálogo TiposRetencion de organizacion/sociedades-ejercicios).</summary>
public sealed record TipoRetencionCompra(decimal Porcentaje, string Descripcion, ClaseRetencion Clase);

/// <summary>Proveedor al que pertenece la carpeta de un PDF, tal como lo resuelve el contexto de la empresa.</summary>
public sealed record ProveedorCarpeta(int? IdProveedor, string? CuentaContable, string? Nif, string Carpeta);

/// <summary>
/// Ente factura de compra (FacturasCompra con sus DesglosesFacturaCompra), según la estructura nueva de
/// compras/factura-compra (2026-11-05 11:24). Los importes se guardan en euros; si la factura viene en otra moneda,
/// <see cref="ImporteTotalDivisa"/> conserva el original con el cambio aplicado y su fecha.
/// </summary>
public sealed class FacturaCompra
{
    public int IdRegistro { get; set; }
    public required ContextoSociedadEjercicio Ejercicio { get; init; }
    public int? IdProveedor { get; set; }
    public string? CuentaContableProveedor { get; set; }
    public string? NifProveedor { get; set; }
    public string? NombreProveedorAeat { get; set; }

    /// <summary>Número limpio: solo letras ASCII y dígitos.</summary>
    public string NumeroFactura { get; set; } = string.Empty;
    public DateTime? Fecha { get; set; }
    public string Concepto { get; set; } = string.Empty;
    /// <summary>Concepto leído de la factura (qué se compra), entero (FacturasCompra.ConceptoFactura).</summary>
    public string? ConceptoFactura { get; set; }
    /// <summary>
    /// Concepto abreviado (unos 40 caracteres, cortado por palabras), el que va en las descripciones de los apuntes
    /// (FacturasCompra.ConceptoAbreviado).
    /// </summary>
    public string? ConceptoAbreviado { get; set; }

    /// <summary>
    /// La cuenta de gasto, el centro de coste o el concepto abreviado los ha puesto un texto clave del proveedor al leer el PDF (no se
    /// guardan): con ellos, «Reconocer de nuevo» sustituye lo que tenga la ficha (compras/pantallas 2026-12-22).
    /// </summary>
    public bool CuentaPorTextoClave { get; set; }

    /// <inheritdoc cref="CuentaPorTextoClave"/>
    public bool CentroPorTextoClave { get; set; }

    /// <inheritdoc cref="CuentaPorTextoClave"/>
    public bool AbreviadoPorTextoClave { get; set; }
    /// <summary>De dónde llegó el PDF: «carpeta» (la del proveedor), «raiz» (la carpeta raíz) o «email» (FacturasCompra.OrigenDocumento).</summary>
    public string? OrigenDocumento { get; set; }

    public decimal? BaseImponible { get; set; }
    public decimal? CuotaIva { get; set; }
    public decimal? ImporteTotal { get; set; }
    public decimal? PorcentajeRetencion { get; set; }
    public decimal? ImporteRetencion { get; set; }
    public bool InversionSujetoPasivo { get; set; }
    /// <summary>Inversión del sujeto pasivo nacional: el tipo «Nacional con ISP» (compras/factura-compra/tipo-de-operacion 2026-12-09).</summary>
    public bool IspNacional => TipoFactura == TipoFacturaCompra.NacionalIsp;
    /// <summary>Importación de bienes: la factura del proveedor extranjero, sin IVA; el de importación llega en el DUA.</summary>
    public bool ImportacionSinIva => TipoFactura == TipoFacturaCompra.ImportacionBienes;

    /// <summary>
    /// Tipo de factura (FacturasCompra.TipoFactura, compras/factura-compra/tipo-de-operacion 2026-12-09): manda sobre la operación, el producto
    /// y la ISP, que se calculan de él al guardar (<see cref="AplicarTipo"/>).
    /// </summary>
    public TipoFacturaCompra TipoFactura { get; set; } = TipoFacturaCompra.Nacional;
    /// <summary>Intracomunitaria en la que el proveedor ha cobrado IVA español por error: la cuota va a la cuenta de IVA cobrado por error.</summary>
    public bool IvaCobradoPorError { get; set; }
    /// <summary>Ticket con el NIF de la sociedad: deduce el IVA como una nacional; sin él, todo al gasto y sin libro de IVA.</summary>
    public bool LlevaNuestroNif { get; set; } = true;
    /// <summary>La compra es un activo (activos/alta-desde-compra): su cuenta es la subcuenta con rol ACTIVO del activo <see cref="IdActivo"/>.</summary>
    public bool EsActivo { get; set; }
    /// <summary>Activo dado de alta desde la factura con el asistente (null: marcada como activo sin terminar el asistente).</summary>
    public int? IdActivo { get; set; }
    /// <summary>Despacho de aduanas: número del DUA (documento del registro de importación del libro de IVA).</summary>
    public string? NumeroDua { get; set; }
    /// <summary>Despacho de aduanas: base del IVA de importación del DUA (valor en aduana más aranceles).</summary>
    public decimal? BaseImportacion { get; set; }
    /// <summary>Despacho de aduanas: IVA de importación del DUA, que paga el agente y factura (cuenta de IVA de importación).</summary>
    public decimal? CuotaImportacion { get; set; }
    /// <summary>Despacho de aduanas: aranceles, sin IVA (van a <see cref="CuentaAranceles"/>).</summary>
    public decimal? Aranceles { get; set; }
    /// <summary>Despacho de aduanas: cuenta de los aranceles (compras; 6020000 por defecto).</summary>
    public string? CuentaAranceles { get; set; }
    public const string CuentaArancelesPorDefecto = "6020000";

    /// <summary>No va al libro de IVA: Con IVA de otro país o ticket sin nuestro NIF (todo al gasto).</summary>
    public bool SinLibro => TiposFacturaCompra.SinLibro(TipoFactura, LlevaNuestroNif);

    /// <summary>
    /// Calcula la operación, el producto y la ISP del tipo (la tabla del nodo, en un solo sitio: <see cref="TiposFacturaCompra.Campos"/>), con el
    /// producto del proveedor en los tipos que no lo fijan. Quita lo que el tipo no admite: el IVA por error fuera de las intracomunitarias, la marca
    /// del NIF fuera de los tickets y los importes del DUA fuera del despacho de aduanas.
    /// </summary>
    public void AplicarTipo(ProductoCompra? productoProveedor = null)
    {
        var (operacion, producto, isp) = TiposFacturaCompra.Campos(TipoFactura, productoProveedor ?? Producto);
        Operacion = operacion;
        Producto = producto;
        InversionSujetoPasivo = isp;
        if (!TiposFacturaCompra.EsIntracomunitaria(TipoFactura)) IvaCobradoPorError = false;
        if (TipoFactura != TipoFacturaCompra.Ticket) LlevaNuestroNif = true;
        if (TipoFactura != TipoFacturaCompra.DespachoAduanas)
            (NumeroDua, BaseImportacion, CuotaImportacion, Aranceles, CuentaAranceles) = (null, null, null, null, null);
    }

    public List<DesgloseFacturaCompra> Desgloses { get; } = [];

    public OperacionCompra Operacion { get; set; }
    public ProductoCompra? Producto { get; set; }
    public ClaseRetencion? ClaseRetencion { get; set; }
    /// <summary>Gasto que el proveedor paga por cuenta nuestra, sin IVA (suma al total).</summary>
    public decimal? Suplido { get; set; }
    /// <summary>Cuenta de gasto (FacturasCompra.ConceptoGasto).</summary>
    public string? CuentaGasto { get; set; }

    /// <summary>Grupo de la cuenta de gasto que se ofrece por defecto.</summary>
    public static readonly IReadOnlyList<string> GruposCuentaGasto = ["6"];

    /// <summary>
    /// Otras cuentas que se pueden poner en «Cuenta de gasto» quitando el filtro (propietario 2026-11-07 19:55): inmovilizado
    /// (grupo 2), envases a devolver (406), anticipos (407) y gastos anticipados (480).
    /// </summary>
    public static readonly IReadOnlyList<string> OtrasCuentasGasto = ["2", "406", "407", "480"];

    /// <summary>¿La cuenta se puede usar como cuenta de gasto (grupo 6 o las otras permitidas)?</summary>
    public static bool EsCuentaGastoPermitida(string? cuenta) =>
        cuenta is { Length: > 0 } c && GruposCuentaGasto.Concat(OtrasCuentasGasto).Any(g => c.StartsWith(g, StringComparison.Ordinal));

    /// <summary>Una cuenta de inmovilizado (grupo 2) hace de la compra un bien de inversión en el libro de IVA.</summary>
    public static bool EsBienInversion(string? cuenta) => cuenta is { Length: > 0 } c && c.StartsWith('2');
    public int? IdCentroCoste { get; set; }
    /// <summary>Cuenta de la forma de pago grabada por el ERP (dato heredado; la de ProContaVF es <see cref="IdFormaPago"/>).</summary>
    public string? CuentaFormaPago { get; set; }
    /// <summary>
    /// Forma de pago (FormasPago); su subcuenta en la empresa sale de FormasPagoSociedad. Al guardar pasa a ser la forma de
    /// pago por defecto del proveedor, que se propone en sus facturas nuevas (compras/pantallas 2026-11-06).
    /// </summary>
    public byte? IdFormaPago { get; set; }
    public string? Notas { get; set; }

    /// <summary>
    /// Contabilizada (FacturasCompra.Exportada), aquí o en el ERP. Se edita: si el cambio afecta al asiento
    /// (<see cref="AfectaAlAsiento"/>), con «Guardar y re-exportar»; si no, con «Guardar» (compras/pantallas 2026-11-07).
    /// </summary>
    public bool Contabilizada { get; set; }

    /// <summary>Asiento vigente si la exportó ProContaVF (null: sin exportar o exportada en el ERP).</summary>
    public int? IdAsientoContable { get; set; }

    /// <summary>Exportada por ProContaVF (las del ERP están contabilizadas sin asiento de ProContaVF).</summary>
    public bool ExportadaAqui => Contabilizada && IdAsientoContable is not null;

    /// <summary>Contabilizada en el ERP: su asiento no es de ProContaVF y nunca se toca (se anula con un contra-asiento).</summary>
    public bool ExportadaEnErp => Contabilizada && IdAsientoContable is null;

    /// <summary>
    /// Copia de la factura para guardar unos campos sobre lo guardado (compras/pantallas 2026-12-12). Los desgloses son los mismos: no se
    /// cambian en la copia.
    /// </summary>
    public FacturaCompra Copiar() => (FacturaCompra)MemberwiseClone();

    /// <summary>
    /// El cambio de <paramref name="antes"/> a <paramref name="despues"/> cambia el asiento o el libro de IVA (<see cref="Efecto"/> desde
    /// <see cref="EfectoCambioCompra.AsientoSinEfectoFiscal"/>). Las notas, la forma de pago y la factura que rectifica, no.
    /// </summary>
    public static bool AfectaAlAsiento(FacturaCompra antes, FacturaCompra despues) => Efecto(antes, despues) >= EfectoCambioCompra.AsientoSinEfectoFiscal;

    /// <summary>
    /// Qué supone el cambio de <paramref name="antes"/> a <paramref name="despues"/> en una contabilizada (compras/pantallas 2026-12-12): el
    /// mayor de <see cref="Cambios"/>, o <see cref="EfectoCambioCompra.Ninguno"/> si no cambia nada que se guarde.
    /// </summary>
    public static EfectoCambioCompra Efecto(FacturaCompra antes, FacturaCompra despues, Func<int, string?>? actividadDe = null)
    {
        var cambios = Cambios(antes, despues, actividadDe);
        return cambios.Count == 0 ? EfectoCambioCompra.Ninguno : cambios.Max(c => c.Efecto);
    }

    /// <summary>
    /// Los campos que cambian y su efecto (compras/pantallas 2026-12-12, propietario 11:36):
    /// <list type="bullet">
    /// <item>sin asiento: notas, forma de pago y la factura que rectifica (el 303 trata como rectificación todo abono de compra);</item>
    /// <item>asiento sin efecto fiscal: número, qué se compra, abreviado y concepto (textos del asiento y número del libro de IVA), la cuenta
    /// de gasto dentro del mismo grupo (sin el grupo 2, de bienes de inversión) y el centro de coste de la misma actividad de IVA
    /// (<paramref name="actividadDe"/>, código de la actividad de un centro; sin él, cambiar de centro es fiscal);</item>
    /// <item>fiscal: todo lo demás que lleva el asiento o el libro de IVA (proveedor, fecha, importes, tipos, retención, cuenta de otro grupo…).</item>
    /// </list>
    /// </summary>
    public static IReadOnlyList<(string Campo, EfectoCambioCompra Efecto)> Cambios(FacturaCompra antes, FacturaCompra despues, Func<int, string?>? actividadDe = null)
    {
        static string? T(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var l = new List<(string, EfectoCambioCompra)>();
        void Si(bool cambia, string campo, EfectoCambioCompra efecto) { if (cambia) l.Add((campo, efecto)); }
        const EfectoCambioCompra F = EfectoCambioCompra.Fiscal, A = EfectoCambioCompra.AsientoSinEfectoFiscal, S = EfectoCambioCompra.SinAsiento;

        Si(antes.IdProveedor != despues.IdProveedor || T(antes.CuentaContableProveedor) != T(despues.CuentaContableProveedor), "proveedor", F);
        Si(antes.Fecha?.Date != despues.Fecha?.Date, "fecha", F);
        Si(antes.BaseImponible != despues.BaseImponible || antes.CuotaIva != despues.CuotaIva || antes.ImporteTotal != despues.ImporteTotal
           || !antes.Desgloses.Select(d => (d.TipoIva, d.BaseImponible, d.CuotaIva)).SequenceEqual(despues.Desgloses.Select(d => (d.TipoIva, d.BaseImponible, d.CuotaIva))), "importes", F);
        Si(antes.Operacion != despues.Operacion || antes.Producto != despues.Producto || antes.InversionSujetoPasivo != despues.InversionSujetoPasivo
           || antes.TipoFactura != despues.TipoFactura || antes.IvaCobradoPorError != despues.IvaCobradoPorError || antes.LlevaNuestroNif != despues.LlevaNuestroNif, "tipo de factura", F);
        Si(antes.PorcentajeRetencion != despues.PorcentajeRetencion || antes.ImporteRetencion != despues.ImporteRetencion || antes.ClaseRetencion != despues.ClaseRetencion, "retención", F);
        Si(antes.Suplido != despues.Suplido, "suplido", F);
        Si(!string.Equals(antes.Divisa, despues.Divisa, StringComparison.OrdinalIgnoreCase) || antes.ImporteTotalDivisa != despues.ImporteTotalDivisa, "divisa", F);
        Si(antes.EsActivo != despues.EsActivo || antes.IdActivo != despues.IdActivo, "activo", F);
        Si(T(antes.NumeroDua) != T(despues.NumeroDua) || antes.BaseImportacion != despues.BaseImportacion || antes.CuotaImportacion != despues.CuotaImportacion
           || antes.Aranceles != despues.Aranceles || T(antes.CuentaAranceles) != T(despues.CuentaAranceles), "DUA", F);
        if (T(antes.CuentaGasto) != T(despues.CuentaGasto))
            l.Add(("cuenta de gasto", MismoGrupo(T(antes.CuentaGasto), T(despues.CuentaGasto)) ? A : F));
        if (antes.IdCentroCoste != despues.IdCentroCoste)
            l.Add(("centro de coste", actividadDe is not null && Actividad(antes.IdCentroCoste) == Actividad(despues.IdCentroCoste) ? A : F));
        Si(T(antes.NumeroFactura) != T(despues.NumeroFactura), "número", A);
        Si(T(antes.Concepto) != T(despues.Concepto) || T(antes.ConceptoFactura) != T(despues.ConceptoFactura), "qué se compra", A);
        Si(T(antes.ConceptoAbreviado) != T(despues.ConceptoAbreviado), "abreviado", A);
        Si(T(antes.Notas) != T(despues.Notas), "notas", S);
        Si(antes.IdFormaPago != despues.IdFormaPago, "forma de pago", S);
        Si(antes.IdRegistroFacturaRectificada != despues.IdRegistroFacturaRectificada, "factura que rectifica", S);
        return l;

        string? Actividad(int? centro) => centro is int c ? actividadDe!(c) : null;
        static bool MismoGrupo(string? a, string? b) => a is { Length: > 0 } && b is { Length: > 0 } && a[0] == b[0] && a[0] != '2';
    }

    /// <summary>Marcada como duplicada (en el ERP, o con «Es una factura duplicada, anular asiento»).</summary>
    public bool Duplicada { get; set; }

    /// <summary>Revisada como correcta frente a sus posibles duplicadas: «Es correcta. Suprimir aviso» (compras/factura-compra 2026-12-16).</summary>
    public bool DuplicadaRevisada { get; set; }

    /// <summary>Código ISO de la moneda de la factura (EUR si es nacional).</summary>
    public string Divisa { get; set; } = "EUR";
    public decimal? ImporteTotalDivisa { get; set; }
    public decimal? TipoCambioAplicado { get; set; }
    public DateTime? FechaTipoCambio { get; set; }

    /// <summary>Factura del mismo proveedor a la que rectifica (rectificativa o abono).</summary>
    public int? IdRegistroFacturaRectificada { get; set; }

    /// <summary>Ruta completa del PDF: la grabada al registrarlo o, si ya no existe, la reubicada en la carpeta de la empresa al cargarla.</summary>
    public required string RutaPdf { get; set; }
    /// <summary>Rutas grabadas en la BD (ArchivoOriginal y Archivo) al cargar la factura; vacía en una factura nueva.</summary>
    public IReadOnlyList<string> RutasGuardadas { get; init; } = [];
    /// <summary>Carpeta del proveedor (primer nivel bajo «Proveedores»).</summary>
    public string Carpeta { get; set; } = string.Empty;
    public string NombreFichero => Path.GetFileName(RutaPdf);
    /// <summary>MD5 de los bytes del PDF en hexadecimal minúsculo: identifica el PDF para los duplicados.</summary>
    public required string Md5 { get; init; }

    public decimal Confianza { get; set; }
    public bool RequiereRevision { get; set; }
    /// <summary>pdf-local u ocr.</summary>
    public string Fuente { get; set; } = "pdf-local";
    /// <summary>JSON versionado del reconocimiento.</summary>
    public string Log { get; set; } = string.Empty;
    public DateTime FechaHoraRegistro { get; set; }
    public int Version { get; set; }

    public bool EsDivisaExtranjera => !string.Equals(Divisa, "EUR", StringComparison.OrdinalIgnoreCase);

    /// <summary>Texto para mensajes: «Proveedor Fact: número» o el fichero si aún no tiene número.</summary>
    public string Rotulo => string.IsNullOrWhiteSpace(NumeroFactura) ? $"PDF {NombreFichero}" : $"Factura de compra {NumeroFactura}";

    /// <summary>
    /// Factura lista para registrar a partir de lo reconocido. En moneda extranjera, los euros salen del cambio oficial del
    /// día de la factura: total = total en divisa × cambio, cuota = cuota × cambio y base = total − cuota, todo redondeado a
    /// céntimos (alejándose de cero), para que base + cuota = total también en euros. Sin cambio, los euros quedan vacíos.
    /// </summary>
    public static FacturaCompra DesdeReconocimiento(FacturaReconocida reconocida, ContextoSociedadEjercicio ejercicio, ProveedorCarpeta? proveedor)
    {
        ArgumentNullException.ThrowIfNull(reconocida);
        ArgumentNullException.ThrowIfNull(ejercicio);
        var r = reconocida.Lectura;
        // Si el NIF leído no es el del proveedor de la carpeta, manda el del PDF (compras/reconocimiento 2026-11-05 19:55): el PDF puede estar en
        // otra carpeta, y la factura queda sin proveedor para buscarlo por su NIF o darlo de alta (compras/pantallas 2026-12-12).
        if (proveedor is { Nif: { Length: > 0 } nifCarpeta } && !string.IsNullOrWhiteSpace(r.NifProveedor) && !MismoNif(nifCarpeta, r.NifProveedor)) proveedor = null;
        var carpetaPdf = CarpetaDe(reconocida.RutaPdf);
        var f = new FacturaCompra
        {
            Ejercicio = ejercicio,
            RutaPdf = reconocida.RutaPdf,
            Md5 = reconocida.Md5,
            IdProveedor = proveedor?.IdProveedor,
            CuentaContableProveedor = proveedor?.CuentaContable,
            // La carpeta real del PDF, no la del proveedor de la carpeta (compras/pantallas 2026-12-12).
            Carpeta = carpetaPdf.Length > 0 ? carpetaPdf : proveedor?.Carpeta ?? string.Empty,
            NifProveedor = Vacio(r.NifProveedor),
            NumeroFactura = reconocida.NumeroFactura,
            Fecha = r.FechaFactura,
            Concepto = reconocida.Concepto,
            ConceptoFactura = Vacio(r.ConceptoFactura),
            ConceptoAbreviado = Abreviar(r.ConceptoFactura),
            PorcentajeRetencion = r.TipoRetencion,
            ImporteRetencion = r.ImporteRetencion,
            InversionSujetoPasivo = r.InversionSujetoPasivo,
            Divisa = string.IsNullOrWhiteSpace(r.Divisa) ? "EUR" : r.Divisa.Trim().ToUpperInvariant(),
            Confianza = reconocida.Confianza,
            RequiereRevision = reconocida.RequiereRevision,
            Fuente = reconocida.Fuente,
            Log = reconocida.Log
        };

        if (!f.EsDivisaExtranjera)
        {
            f.BaseImponible = r.BaseImponible;
            f.CuotaIva = r.CuotaIva;
            f.ImporteTotal = r.ImporteTotal;
            short orden = 1;
            foreach (var d in r.DesglosesIva.OrderBy(d => d.Tipo))
                f.Desgloses.Add(new DesgloseFacturaCompra(orden++, d.Tipo, d.Base, d.Cuota, d.Confianza, Vacio(d.Evidencia)));
            return f;
        }

        f.ImporteTotalDivisa = r.ImporteTotalDivisa ?? r.ImporteTotal;
        f.TipoCambioAplicado = r.TipoCambioAplicado;
        f.FechaTipoCambio = r.FechaTipoCambio;
        if (r.ImporteTotalEuros is { } total && r.TipoCambioAplicado is { } cambio)
        {
            var cuota = Redondear((r.CuotaIva ?? 0m) * cambio);
            f.ImporteTotal = total;
            f.CuotaIva = cuota;
            f.BaseImponible = total - cuota;
            if (r.DesglosesIva.Count == 1)
            {
                var d = r.DesglosesIva[0];
                f.Desgloses.Add(new DesgloseFacturaCompra(1, d.Tipo, total - cuota, cuota, d.Confianza, Vacio(d.Evidencia)));
            }
        }
        return f;
    }

    /// <summary>La base y el total tienen signos distintos (en un abono, los dos van en negativo).</summary>
    public bool SignosDistintos => BaseImponible is { } bi && ImporteTotal is { } it && bi != 0 && it != 0 && bi < 0 != it < 0;

    /// <summary>Reglas que impiden guardar: lo que falte o no cuadre por el reconocimiento se marca para revisión, no se rechaza.</summary>
    /// <param name="deLectura">
    /// Lo que se graba es lo leído del PDF, sin revisar (registrar un PDF nuevo o volver a reconocerlo): la base y el total con signos distintos
    /// no lo rechazan, porque es un error de lectura que el operador corrige en la ficha (compras/pantallas 2026-12-12 13:22); la factura queda
    /// por revisar y no se puede exportar hasta corregirlo.
    /// </param>
    public Resultado Validar(bool deLectura = false)
    {
        var errores = new List<Error>();
        if (Md5.Length != 32 || !Md5.All(Uri.IsHexDigit))
            errores.Add(new Error("Compras.SinMd5", "No puedo registrar el PDF sin su huella MD5.", Rotulo, "Falta calcularla al leer el PDF.", "Vuelve a buscar los PDF nuevos."));
        if (Ejercicio.IdSociedadEjercicio <= 0)
            errores.Add(new Error("Compras.SinEjercicio", "No sé en qué ejercicio registrar la factura de compra.", Rotulo, null, "Elige la empresa y el ejercicio."));
        if (Desgloses.Select(d => d.Orden).Distinct().Count() != Desgloses.Count)
            errores.Add(new Error("Compras.DesgloseRepetido", "La factura tiene dos líneas de desglose de IVA repetidas.", Rotulo,
                "Dos líneas del desglose de IVA tienen el mismo número de orden.", "Quita una de las líneas repetidas del desglose de IVA en la ficha y vuelve a guardar."));
        if (Divisa.Length != 3 || !Divisa.All(char.IsAsciiLetterUpper))
            errores.Add(new Error("Compras.Divisa", $"La moneda «{Divisa}» no es un código ISO de tres letras.", Rotulo, null, "Escribe el código, por ejemplo USD."));
        if (IdRegistroFacturaRectificada is { } rect && rect == IdRegistro && IdRegistro != 0)
            errores.Add(new Error("Compras.RectificaASiMisma", "Una factura no puede rectificarse a sí misma.", Rotulo, null, "Elige la factura original."));
        if (Fecha is { } fecha && Ejercicio.Ejercicio > 0 && Math.Abs(fecha.Year - Ejercicio.Ejercicio) > 1)
            errores.Add(new Error("Compras.FechaFuera", $"La fecha {fecha:dd/MM/yyyy} está muy lejos del ejercicio {Ejercicio.Ejercicio}.", Rotulo, null, "Comprueba el año de la fecha."));
        if (!deLectura && SignosDistintos)
            errores.Add(new Error("Compras.Signos", "La base y el total tienen signos distintos.", Rotulo, "En un abono, los dos van en negativo.", "Corrige el signo."));
        if (CuentaGasto is { Length: > 10 })
            errores.Add(new Error("Compras.CuentaGasto", $"La cuenta de gasto «{CuentaGasto}» es demasiado larga.", Rotulo, null, "Elige una cuenta del plan."));
        if (PorcentajeRetencion is < 0 or > 100)
            errores.Add(new Error("Compras.Retencion", "El porcentaje de retención debe estar entre 0 y 100.", Rotulo, null, "Corrige el porcentaje de retención en la ficha (por ejemplo 15 o 19)."));
        if (RutaPdf.Length > 255)
            errores.Add(new Error("Compras.RutaLarga", "La ruta del PDF pasa de 255 caracteres y no cabe en la ficha.", Rotulo, null, "Acorta el nombre del fichero o de la carpeta."));
        return errores.Count == 0 ? Resultado.Correcto() : Resultado.Fallo(errores);
    }

    /// <summary>
    /// Base + cuota − retención + suplido = total, cuando los tres importes están, con hasta 0,03 € de diferencia, que el
    /// asiento ajusta con un apunte de redondeo (compras/pantallas 2026-11-05 20:29).
    /// </summary>
    public bool Cuadra => CuadreImportesCompra.Cuadra(ImportesCuadre);

    /// <summary>Importes que entran en el cuadre (<see cref="CuadreImportesCompra"/>), los mismos que en la lista.</summary>
    public CuadreImportesCompra.Importes ImportesCuadre => new(BaseImponible, CuotaIva,
        TipoFactura == TipoFacturaCompra.DespachoAduanas ? CuotaImportacion ?? 0m : 0m, TipoFactura == TipoFacturaCompra.DespachoAduanas ? Aranceles ?? 0m : 0m,
        ImporteRetencion, Suplido, ImporteTotal);

    /// <summary>Lo que el despacho de aduanas suma al total además de sus honorarios: el IVA de importación del DUA y los aranceles.</summary>
    public decimal ImportesDua => TipoFactura == TipoFacturaCompra.DespachoAduanas ? (CuotaImportacion ?? 0m) + (Aranceles ?? 0m) : 0m;

    /// <summary>Lo que falta para que la factura esté lista para contabilizar (proveedor, número, fecha e importes que cuadren).</summary>
    public IReadOnlyList<string> Pendiente()
    {
        var l = new List<string>();
        if (IdProveedor is null && string.IsNullOrWhiteSpace(NifProveedor)) l.Add("proveedor");
        if (string.IsNullOrWhiteSpace(NumeroFactura)) l.Add("número");
        if (Fecha is null) l.Add("fecha");
        if (ImporteTotal is null) l.Add("total");
        else if (!Cuadra) l.Add(CuadreImportesCompra.TextoPendiente(ImportesCuadre));
        if (SignosDistintos) l.Add("el mismo signo en la base y el total (en un abono, los dos en negativo)");
        // Sin cuenta de gasto no hay asiento: la factura sale «Por revisar» con la «!» (compras/pantallas 2026-12-12 13:26).
        if (string.IsNullOrWhiteSpace(CuentaGasto)) l.Add("cuenta de gasto");
        // Sin cuota propia (ISP, servicios de fuera de la UE, importación, intracomunitaria sin IVA por error) la cuota sobra: el IVA lo
        // autoliquida la empresa o llega en el DUA (compras/pantallas 2026-11-06 12:10; tipo-de-operacion 2026-12-09).
        if (TiposFacturaCompra.SinCuota(TipoFactura, IvaCobradoPorError) && ((CuotaIva ?? 0m) != 0m || Desgloses.Any(d => d.CuotaIva != 0m)))
            l.Add(TiposFacturaCompra.EsIntracomunitaria(TipoFactura)
                ? "quitar la cuota de IVA o marcar «El proveedor ha cobrado IVA por error»"
                : $"quitar la cuota de IVA (una factura «{TiposFacturaCompra.Texto(TipoFactura)}» no lleva IVA)");
        if (TipoFactura == TipoFacturaCompra.DespachoAduanas && (CuotaImportacion ?? 0m) != 0m && string.IsNullOrWhiteSpace(NumeroDua)) l.Add("número del DUA");
        if (EsActivo && IdActivo is null) l.Add("terminar el asistente del activo");
        return l;
    }

    /// <summary>Con proveedor, número, fecha e importes que cuadran.</summary>
    public bool Lista => Pendiente().Count == 0;

    /// <summary>
    /// Añade avisos al log del reconocimiento (los ve la ficha) y marca la factura para revisión. Un log que no es el
    /// JSON del reconocimiento se sustituye por uno con solo los avisos.
    /// </summary>
    public void AnadirAvisos(IReadOnlyList<string> avisos)
    {
        if (avisos.Count == 0) return;
        System.Text.Json.Nodes.JsonObject raiz;
        try
        {
            raiz = System.Text.Json.Nodes.JsonNode.Parse(string.IsNullOrWhiteSpace(Log) ? "{}" : Log) as System.Text.Json.Nodes.JsonObject ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            raiz = [];
        }
        if (raiz["advertencias"] is not System.Text.Json.Nodes.JsonArray lista)
            raiz["advertencias"] = lista = [];
        foreach (var a in avisos) lista.Add(a);
        Log = raiz.ToJsonString();
        RequiereRevision = true;
    }

    /// <summary>Primer nivel bajo la carpeta «Proveedores» (o la carpeta del PDF, si no está dentro de una).</summary>
    /// <summary>Largo aproximado del concepto abreviado (compras 2026-11-07).</summary>
    public const int LongitudConceptoAbreviado = 40;

    /// <summary>
    /// Concepto abreviado propuesto a partir de «qué se compra» (compras/pantallas 2026-12-23 08:15): sin espacios y con la inicial
    /// de cada palabra en mayúscula (el resto de la palabra queda como está), «Tarifa de servicio de anfitrión» → «TarifaDeServicioDeAnfitrión»,
    /// cortado por palabras completas hasta <paramref name="maximo"/> caracteres (si la primera palabra ya es más larga, se corta ella).
    /// Los signos , ; : - . del final de cada palabra se quitan, para que no queden pegados a la siguiente. Null si no hay concepto.
    /// </summary>
    public static string? Abreviar(string? concepto, int maximo = LongitudConceptoAbreviado)
    {
        var palabras = (concepto ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.TrimEnd(',', ';', ':', '-', '.'))
            .Where(p => p.Length > 0)
            .Select(p => char.ToUpper(p[0], System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + p[1..])
            .ToList();
        if (palabras.Count == 0) return null;
        var texto = palabras[0].Length > maximo ? palabras[0][..maximo] : palabras[0];
        foreach (var p in palabras.Skip(1))
        {
            if (texto.Length + p.Length > maximo) break;
            texto += p;
        }
        return texto.TrimEnd(',', ';', ':', '-', '.');
    }

    /// <summary>
    /// El abreviado es el que se propone para ese concepto, no uno escrito a mano: el de <see cref="Abreviar"/> o el del formato de antes
    /// del 2026-12-23 (las palabras con sus espacios), que siguen en las facturas ya guardadas. Vacío cuenta como propuesto.
    /// </summary>
    public static bool EsAbreviadoPropuesto(string? abreviado, string? concepto)
    {
        if (string.IsNullOrEmpty(abreviado)) return true;
        if (abreviado == (Abreviar(concepto) ?? "")) return true;
        var palabras = (concepto ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (palabras.Length == 0) return false;
        var antiguo = palabras[0].Length > LongitudConceptoAbreviado ? palabras[0][..LongitudConceptoAbreviado] : palabras[0];
        foreach (var p in palabras.Skip(1))
        {
            if (antiguo.Length + 1 + p.Length > LongitudConceptoAbreviado) break;
            antiguo += " " + p;
        }
        return abreviado == antiguo.TrimEnd(',', ';', ':', '-', '.');
    }

    /// <summary>Mismo NIF sin separadores, sin distinguir mayúsculas y sin el prefijo ES (ver <see cref="ComparadorNif"/>).</summary>
    internal static bool MismoNif(string a, string b) => ComparadorNif.Mismo(a, b);

    public static string CarpetaDe(string rutaPdf)
    {
        var partes = rutaPdf.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        var i = Array.FindLastIndex(partes, p => p.Equals("Proveedores", StringComparison.OrdinalIgnoreCase));
        if (i >= 0 && i + 1 < partes.Length - 1) return partes[i + 1];
        if (i >= 0 && i == partes.Length - 2) return string.Empty; // en la carpeta raíz, sin carpeta de proveedor
        return partes.Length >= 2 ? partes[^2] : string.Empty;
    }

    private static decimal Redondear(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>Valores de FacturasCompra.OrigenDocumento.</summary>
public static class OrigenesDocumento
{
    /// <summary>Encontrado en la carpeta de un proveedor.</summary>
    public const string Carpeta = "carpeta";
    /// <summary>Encontrado en la carpeta raíz (y movido a la del proveedor al reconocerlo).</summary>
    public const string Raiz = "raiz";
    /// <summary>Recibido por la cuenta de correo de ProContaVF (lo rellenará el módulo de correo).</summary>
    public const string Email = "email";
}

/// <summary>Qué supone un cambio en una factura de compra contabilizada (compras/pantallas 2026-12-12), de menos a más.</summary>
public enum EfectoCambioCompra
{
    /// <summary>No cambia nada que se guarde.</summary>
    Ninguno,
    /// <summary>Solo se guarda: el asiento no lo lleva (notas, forma de pago, factura que rectifica).</summary>
    SinAsiento,
    /// <summary>Cambia textos o cuentas del asiento sin efectos fiscales: se actualiza el asiento en su sitio.</summary>
    AsientoSinEfectoFiscal,
    /// <summary>Cambia algo con efectos fiscales: hay que re-exportar.</summary>
    Fiscal,
}
