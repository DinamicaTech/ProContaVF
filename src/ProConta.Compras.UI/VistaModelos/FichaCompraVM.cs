using System.Collections.ObjectModel;
using System.Globalization;
using ProConta.Compras.Facturas;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>Elemento de una lista desplegable de la ficha (valor nulo: «sin indicar»).</summary>
public sealed record OpcionFicha<T>(string Texto, T? Valor)
{
    public override string ToString() => Texto;
}

/// <summary>Confianza de un campo reconocido: porcentaje, color y motivo; «Manual» si el operador lo ha cambiado.</summary>
public sealed record MarcaConfianza(string Texto, string Nivel, string Motivo)
{
    public static MarcaConfianza Ninguna { get; } = new("", "", "");
    public static MarcaConfianza Manual { get; } = new("Manual", "manual", "Lo has escrito o corregido tú.");
    public static MarcaConfianza Confirmada(string campo) => new("100 % · confirmado", "alta", $"Has confirmado {campo} con un clic en el PDF: al guardar, la plantilla aprende de ese sitio.");
    public bool Visible => Texto.Length > 0;

    /// <summary>Alta desde 0,9 (el umbral de aceptación), media desde 0,6 y baja por debajo.</summary>
    public static MarcaConfianza De(decimal? confianza, string campo, IReadOnlyList<string> avisos, bool plantilla = false)
    {
        if (confianza is not { } c) return Ninguna;
        if (plantilla)
            return new($"{Math.Round(c * 100m):0} % plantilla", "alta",
                $"Leído con la plantilla que se aprendió al guardar otra factura de este proveedor con el mismo formato ({campo}).");
        var nivel = c >= 0.9m ? "alta" : c >= 0.6m ? "media" : "baja";
        var motivo = c == 0m ? $"No he encontrado {campo} en el PDF." : $"Confianza del reconocimiento en {campo}: {Math.Round(c * 100m):0} %.";
        var relacionados = avisos.Where(a => a.Contains(campo, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (relacionados.Count > 0) motivo += " " + string.Join(" ", relacionados);
        return new($"{Math.Round(c * 100m):0} %", nivel, motivo);
    }
}

/// <summary>
/// Un tipo de IVA de la ficha: el tipo se elige de la lista del ejercicio (compras/pantallas 2026-11-06 12:10); base y
/// cuota se ven en moneda (1.234,56 €). Con inversión del sujeto pasivo la cuota es 0 y no se escribe.
/// </summary>
public sealed class DesgloseVM : ModeloVista
{
    private string _tipo = "", _base = "", _cuota = "";
    private readonly Action _cambio;
    private readonly Func<bool> _sinCuota;

    public DesgloseVM(Action cambio, decimal? tipo = null, decimal? @base = null, decimal? cuota = null, IReadOnlyList<decimal>? tipos = null, Func<bool>? sinCuota = null)
    {
        _cambio = cambio;
        _sinCuota = sinCuota ?? (() => false);
        _tipo = tipo is { } t ? Porcentaje(t) : "";
        _base = @base is { } b ? Formatos.Importe(b) : "";
        _cuota = cuota is { } c ? Formatos.Importe(c) : "";
        var lista = (tipos is { Count: > 0 } ? tipos : [21m, 10m, 4m, 0m]).Append(0m).Distinct().OrderByDescending(x => x).ToList();
        if (tipo is { } actual && !lista.Contains(actual)) lista.Add(actual);
        Tipos = lista.Select(x => new OpcionFicha<decimal?>(Porcentaje(x), x)).ToList();
    }

    private static string Porcentaje(decimal t) => t.ToString("0.##", Formatos.Cultura) + " %";

    /// <summary>0 % y los tipos de IVA del ejercicio (y el de la factura si no es uno de ellos).</summary>
    public IReadOnlyList<OpcionFicha<decimal?>> Tipos { get; }
    public OpcionFicha<decimal?>? TipoElegido
    {
        get => Tipos.FirstOrDefault(o => o.Valor == TipoValor);
        set { if (value?.Valor is { } v) Tipo = Porcentaje(v); }
    }

    /// <summary>
    /// Cambiar el tipo conserva el total de la línea y vuelve a repartir base e IVA con el tipo nuevo (compras/pantallas
    /// 2026-12-06); sin importes todavía, solo propone la cuota.
    /// </summary>
    public string Tipo
    {
        get => _tipo;
        set
        {
            decimal? total = BaseValor is null && CuotaValor is null ? null : (BaseValor ?? 0m) + (CuotaValor ?? 0m);
            if (!Fijar(ref _tipo, value ?? "")) return;
            Avisar(nameof(TipoElegido));
            if (total is { } t && TipoValor is not null) { Repartir(t); return; }
            ProponerCuota();
            Avisar(nameof(Total));
            _cambio();
        }
    }
    /// <summary>
    /// Cambiar la base a mano recalcula el IVA con el tipo de la fila (redondeado a céntimos, alejándose de cero) y con él el total
    /// de la línea y el calculado (compras/pantallas 2026-12-11); el IVA se puede corregir después a mano.
    /// </summary>
    public string Base { get => _base; set { if (Fijar(ref _base, Importe(value))) { RecalcularCuota(); Avisar(nameof(Total)); _cambio(); } } }
    public string Cuota { get => _cuota; set { if (!_sinCuota() && Fijar(ref _cuota, Importe(value))) { Avisar(nameof(Total)); _cambio(); } } }

    /// <summary>
    /// Base + cuota del tipo. Escribir el total reparte base y cuota con el tipo de la fila (la base, redondeada a
    /// céntimos; la cuota, el resto), para poder entrar la factura por su total (compras/pantallas 2026-11-07).
    /// </summary>
    public string Total
    {
        get => BaseValor is null && CuotaValor is null ? "" : Formatos.Importe((BaseValor ?? 0m) + (CuotaValor ?? 0m));
        set
        {
            if (Texto.LeerDecimal(value) is not { } total) { Avisar(nameof(Total)); return; }
            Repartir(total);
        }
    }

    /// <summary>Reparte un total de la línea en base (redondeada a céntimos, alejándose de cero) e IVA (el resto) con el tipo de la fila.</summary>
    private void Repartir(decimal total)
    {
        var tipo = _sinCuota() ? 0m : TipoValor ?? 0m;
        var @base = Math.Round(total / (1m + tipo / 100m), 2, MidpointRounding.AwayFromZero);
        // El IVA es el resto: base + IVA dan siempre el total escrito (si no hay reparto exacto, el céntimo va al IVA).
        var cuota = total - @base;
        _base = Formatos.Importe(@base);
        _cuota = Formatos.Importe(cuota);
        Avisar(nameof(Base), nameof(Cuota), nameof(Total));
        _cambio();
    }

    /// <summary>Lo escrito se vuelve a ver en moneda; si no es un importe, se deja tal cual para que se vea el error.</summary>
    internal static string Importe(string? texto) => Texto.LeerDecimal(texto) is { } v ? Formatos.Importe(v) : (texto ?? "").Trim();

    /// <summary>Con inversión del sujeto pasivo: la cuota pasa a 0.</summary>
    /// <summary>
    /// Al pasar a intracomunitaria (compras/pantallas 2026-12-06): la factura no lleva IVA, así que lo leído como cuota es parte de la base
    /// (se conserva el total) y la línea se autoliquida a su tipo; con 0 %, al general.
    /// </summary>
    internal void PasarAAutoliquidar(decimal tipoGeneral)
    {
        if (CuotaValor is { } c && c != 0m)
        {
            _base = Formatos.Importe((BaseValor ?? 0m) + c);
            _cuota = Formatos.Importe(0m);
            Avisar(nameof(Base), nameof(Cuota), nameof(Total));
        }
        if (TipoValor is null or 0m) { _tipo = Porcentaje(tipoGeneral); Avisar(nameof(Tipo), nameof(TipoElegido)); }
    }

    internal void QuitarCuota()
    {
        if (CuotaValor is null or 0m) return;
        _cuota = Formatos.Importe(0m);
        Avisar(nameof(Cuota), nameof(Total));
    }

    public decimal? TipoValor => Texto.LeerDecimal(_tipo);
    public decimal? BaseValor => Texto.LeerDecimal(_base);
    public decimal? CuotaValor => Texto.LeerDecimal(_cuota);

    /// <summary>Con tipo y base, la cuota pasa a base × tipo redondeada a céntimos (alejándose de cero); sin base, se vacía.</summary>
    private void RecalcularCuota()
    {
        if (_sinCuota()) return;
        if (TipoValor is not { } t) { ProponerCuota(); return; }
        _cuota = BaseValor is { } b ? Formatos.Importe(Math.Round(b * t / 100m, 2, MidpointRounding.AwayFromZero)) : "";
        Avisar(nameof(Cuota), nameof(Total));
    }

    /// <summary>Con tipo y base, la cuota se propone redondeada a céntimos (alejándose de cero) si estaba vacía.</summary>
    private void ProponerCuota()
    {
        if (_sinCuota()) return;
        if (_cuota.Length == 0 && TipoValor is { } t && BaseValor is { } b)
        {
            _cuota = Formatos.Importe(Math.Round(b * t / 100m, 2, MidpointRounding.AwayFromZero));
            Avisar(nameof(Cuota), nameof(Total));
        }
    }
}

/// <summary>
/// Datos editables de la factura activa (compras/pantallas, prototipo versión 26): proveedor por NIF, factura,
/// imputación, importes por tipo de IVA (o un solo importe en importación), retención, suplido, moneda y notas, con la
/// confianza de cada campo reconocido. Los cambios se guardan al cambiar de factura, sin preguntar.
/// </summary>
public sealed class FichaCompraVM : ModeloVista, IEdicionEnCurso
{
    private IReadOnlyList<ProveedorFicha> _proveedores;
    private string? _cuentaProveedorNueva;
    private ConfianzaCampos _confianza;
    /// <summary>Lo de «Volver a reconocer», pendiente de guardar con la factura.</summary>
    private (decimal Confianza, string Fuente, string Log, bool RequiereRevision)? _lectura;
    private readonly HashSet<string> _manuales = new(StringComparer.Ordinal);
    private bool _cargando = true;
    private bool _tieneCambios;

    private string _nif = "", _numero = "", _fecha = "", _total = "", _porcentajeRetencion = "", _suplido = "", _divisa = "EUR", _totalDivisa = "";
    private string _notas = "", _importeUnico = "", _conceptoFactura = "", _conceptoAbreviado = "";
    private OpcionFicha<byte?> _formaPago;
    private bool _conRetencion;
    private ProveedorFicha? _proveedor;
    /// <summary>Tipo de factura (compras/factura-compra/tipo-de-operacion 2026-12-09): manda sobre la operación, el producto y la ISP.</summary>
    private TipoFacturaCompra _tipo;
    private bool _ivaPorError, _llevaNif = true, _verTodosTipos, _esActivo;
    private int? _idActivo;
    private string? _motivoTipo, _cuentaAntesActivo;
    private string _numeroDua = "", _baseDua = "", _cuotaDua = "", _aranceles = "";
    /// <summary>Producto de la factura tal como se leyó: el de los tipos que no lo fijan (nacional, ISP, IVA de otro país), si el proveedor no tiene uno.</summary>
    private ProductoCompra? _producto;
    private OpcionFicha<ClaseRetencion?> _claseRetencion;
    private readonly IReadOnlyList<TipoRetencionCompra> _tiposRetencionCatalogo;
    private IReadOnlyList<OpcionFicha<TipoRetencionCompra?>> _tiposRetencion;
    private OpcionFicha<TipoRetencionCompra?> _tipoRetencion;
    private OpcionFicha<string> _cuentaGasto;
    private IReadOnlyList<OpcionFicha<string>> _cuentasGasto;
    private OpcionFicha<int?> _centroCoste;
    private OpcionFicha<int?> _rectifica;
    private readonly IReadOnlyList<decimal> _tiposIva;
    /// <summary>Activos de cada subcuenta del ejercicio (activos 2026-11-17 20:35).</summary>
    private readonly IReadOnlyDictionary<string, IReadOnlyList<ActivoDeCuenta>> _activosCuentas;
    /// <summary>Las facturas del ejercicio, para los avisos V1 a V3 (<see cref="ValidacionesCompra"/>).</summary>
    private readonly IReadOnlyList<FilaFacturaCompra> _otras;
    /// <summary>Las facturas de la empresa de todos los ejercicios, para las posibles duplicadas (compras/factura-compra 2026-12-12).</summary>
    private readonly IReadOnlyList<FacturaParaDuplicados> _paraDuplicados;
    private readonly Dictionary<string, Compras.Reconocimiento.PuntoDocumento> _elegidos = new(StringComparer.Ordinal);

    internal FichaCompraVM(FacturaCompra factura, IReadOnlyList<ProveedorFicha> proveedores, IReadOnlyList<OpcionFicha<string>> cuentasGasto,
        IReadOnlyList<CentroCoste> centros, IReadOnlyList<FilaFacturaCompra> otras, bool soloLectura, ConfianzaCampos? confianza = null,
        IReadOnlyList<decimal>? tiposIva = null, IReadOnlyList<(byte Id, string Descripcion)>? formasPago = null,
        IReadOnlyList<TipoRetencionCompra>? tiposRetencion = null, IReadOnlyDictionary<string, IReadOnlyList<ActivoDeCuenta>>? activosCuentas = null,
        IReadOnlyList<FacturaParaDuplicados>? paraDuplicados = null)
    {
        Factura = factura;
        _paraDuplicados = paraDuplicados ?? otras.Select(o => FacturaParaDuplicados.De(o, factura.Ejercicio.Ejercicio)).ToList();
        _activosCuentas = activosCuentas ?? new Dictionary<string, IReadOnlyList<ActivoDeCuenta>>();
        _otras = otras;
        _tiposIva = tiposIva ?? [];
        _proveedores = proveedores;
        // Las contabilizadas (aquí o en el ERP) se pueden cambiar: lo que toca el asiento, re-exportando (compras/pantallas 2026-11-07).
        SoloLectura = soloLectura;
        _confianza = confianza ?? ConfianzaCampos.DesdeLog(factura.Log);

        ClasesRetencion = [new("Profesionales", Facturas.ClaseRetencion.Profesionales), new("Arrendamientos", Facturas.ClaseRetencion.Arrendamientos)];
        var gasto = cuentasGasto.ToList();
        if (factura.CuentaGasto is { Length: > 0 } cg && gasto.All(c => c.Valor != cg)) gasto.Add(new($"{cg} · (no está en el plan del ejercicio)", cg));
        _cuentasGasto = [new("Sin cuenta de gasto", null), .. gasto];
        BuscarCuentaGastoCommand = new ComandoDelegado(p => _ = BuscarCuentaGastoAsync(p as string, diferir: false), _ => Editable);
        CentrosCoste = [new("Sin centro de coste", null), .. centros.Where(c => c.EstaActivo && c.EsImputable).OrderBy(c => c.RutaJerarquica, StringComparer.Ordinal)
            .Select(c => new OpcionFicha<int?>($"{c.Codigo} · {c.Nombre}", c.IdCentroCoste))];
        Rectificables = [new("No rectifica a ninguna", null), .. otras
            .Where(o => o.IdRegistro != factura.IdRegistro && (o.IdRegistro == factura.IdRegistroFacturaRectificada || MismoProveedor(factura, o)))
            .OrderByDescending(o => o.Fecha).Select(o => new OpcionFicha<int?>($"{(o.NumeroFactura.Length > 0 ? o.NumeroFactura : o.NombreFichero)} · {(o.Fecha is { } f ? Formatos.Fecha(f) : "sin fecha")} · {(o.ImporteTotal is { } t ? Formatos.Importe(t) : "")}", o.IdRegistro))];

        var formas = (formasPago ?? []).Select(x => new OpcionFicha<byte?>(x.Descripcion, x.Id)).ToList();
        if (factura.IdFormaPago is byte fpa && formas.All(x => x.Valor != fpa)) formas.Add(new($"Forma de pago {fpa} (ya no existe)", fpa));
        FormasPago = [new("Sin forma de pago", null), .. formas];

        _nif = factura.NifProveedor ?? "";
        _proveedor = proveedores.FirstOrDefault(p => p.IdProveedor == factura.IdProveedor) ?? BuscarPorNif(_nif);
        _numero = factura.NumeroFactura;
        _fecha = factura.Fecha is { } fe ? Formatos.Fecha(fe) : "";
        _tipo = factura.TipoFactura;
        _producto = factura.Producto;
        _ivaPorError = factura.IvaCobradoPorError;
        _llevaNif = factura.LlevaNuestroNif;
        _esActivo = factura.EsActivo;
        _idActivo = factura.IdActivo;
        _numeroDua = factura.NumeroDua ?? "";
        _baseDua = factura.BaseImportacion is { } bd ? Formatos.Importe(bd) : "";
        _cuotaDua = factura.CuotaImportacion is { } cd ? Formatos.Importe(cd) : "";
        _aranceles = factura.Aranceles is { } ar ? Formatos.Importe(ar) : "";
        ElegirTipoCommand = new ComandoDelegado(p => { if (p is BotonTipoFactura b) Tipo = b.Tipo; }, _ => Editable);
        VerTodosTiposCommand = new ComandoDelegado(_ => { _verTodosTipos = !_verTodosTipos; Avisar(nameof(BotonesTipo), nameof(TextoVerTodosTipos)); });
        AsistenteActivoCommand = new ComandoDelegado(_ => _ = AbrirAsistenteActivo?.Invoke(this), _ => Editable && _esActivo && AbrirAsistenteActivo is not null);
        _conRetencion = (factura.PorcentajeRetencion ?? 0m) != 0m || (factura.ImporteRetencion ?? 0m) != 0m;
        _porcentajeRetencion = factura.PorcentajeRetencion is { } pr && pr != 0 ? pr.ToString("0.##", Formatos.Cultura) : _conRetencion ? "" : "15";
        _claseRetencion = ClasesRetencion.FirstOrDefault(c => c.Valor == factura.ClaseRetencion) ?? ClasesRetencion[0];
        _tiposRetencionCatalogo = tiposRetencion ?? [];
        _tiposRetencion = OpcionesRetencion();
        _tipoRetencion = OpcionRetencionActual();
        _suplido = factura.Suplido is { } su && su != 0 ? Formatos.Importe(su) : "";
        _total = factura.ImporteTotal is { } t ? Formatos.Importe(t) : "";
        _divisa = factura.Divisa;
        _totalDivisa = factura.ImporteTotalDivisa is { } td ? Formatos.Numero(td) : "";
        _cuentaGasto = CuentasGasto.FirstOrDefault(c => c.Valor == factura.CuentaGasto) ?? CuentasGasto[0];
        _centroCoste = CentrosCoste.FirstOrDefault(c => c.Valor == factura.IdCentroCoste) ?? CentrosCoste[0];
        DarDeAltaProveedorCommand = new ComandoDelegado(_ => _ = DarDeAltaProveedor?.Invoke(this), _ => DarDeAltaProveedor is not null && PuedeDarDeAltaProveedor);
        BuscarProveedorCommand = new ComandoDelegado(p => _ = BuscarProveedorAsync(p as string, diferir: false), _ => !SoloLectura && ElegirProveedor is not null);
        NombreComercialCommand = new ComandoDelegado(_ => _ = EditarNombreComercial?.Invoke(this), _ => PuedeEditarNombreComercial);
        EsProveedorCommand = new ComandoDelegado(_ => _ = ConfirmarClase?.Invoke(this, true), _ => PreguntarClase);
        EsAcreedorCommand = new ComandoDelegado(_ => _ = ConfirmarClase?.Invoke(this, false), _ => PreguntarClase);
        VerTextosClaveCommand = new ComandoDelegado(p => _ = VerTextosClave?.Invoke(this, p as string), _ => VerTextosClave is not null && _proveedor is not null);
        // Las marcas «por texto clave» dependen de lo que tiene ahora cada campo (compras/pantallas 2026-12-22).
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CuentaGasto) or nameof(CentroCoste) or nameof(ConceptoAbreviado)) AvisarTextosClave();
            else if (e.PropertyName is nameof(HayProveedor)) { Avisar(nameof(VerEnlaceTextosClave)); AvisarTextosClave(); }
        };
        AsignarTextoClaveCommand = new ComandoDelegado(p => _ = AnadirTextoClave?.Invoke(this, null, p as string),
            p => p switch { "cuenta" => VerAsignarCuenta, "centro" => VerAsignarCentro, "abreviado" => VerAsignarAbreviado, _ => false });
        AnadirTextoClaveCommand = new ComandoDelegado(_ => _ = AnadirTextoClave?.Invoke(this, null, null),
            _ => AnadirTextoClave is not null && (_cuentaGasto.Valor is not null || _centroCoste.Valor is not null || _conceptoAbreviado.Length > 0));
        _rectifica = Rectificables.FirstOrDefault(r => r.Valor == factura.IdRegistroFacturaRectificada) ?? Rectificables[0];
        _formaPago = FormasPago.FirstOrDefault(x => x.Valor == factura.IdFormaPago) ?? FormasPago[0];
        _notas = factura.Notas ?? "";
        _conceptoFactura = factura.ConceptoFactura ?? "";
        _conceptoAbreviado = factura.ConceptoAbreviado ?? "";
        _razonAeat = string.IsNullOrWhiteSpace(factura.NombreProveedorAeat) ? null : factura.NombreProveedorAeat.Trim();
        // Una factura editable sin forma de pago trae la del proveedor; se guarda con lo demás.
        if (!SoloLectura)
        {
            ProponerFormaPago();
            // Sin producto, el del proveedor o bienes (compras/pantallas 2026-11-06 13:36).
            _producto ??= _proveedor?.ProductoDefecto ?? ProductoCompra.Bienes;
        }

        if (factura.Desgloses.Count > 0)
            foreach (var d in factura.Desgloses) Desgloses.Add(NuevoDesglose(d.TipoIva, d.BaseImponible, d.CuotaIva));
        else if (factura.BaseImponible is not null || factura.CuotaIva is not null)
            Desgloses.Add(NuevoDesglose(TipoDeducido(factura), factura.BaseImponible, factura.CuotaIva));
        if (Desgloses.Count == 0) Desgloses.Add(NuevoDesglose(TipoGeneral));
        _importeUnico = factura.BaseImponible is { } bi ? Formatos.Importe(bi) : "";
        // Por qué se propuso el tipo (si es el que propondría ahora), para enseñarlo bajo los botones.
        if (!SoloLectura && !factura.Contabilizada && PropuestaTipo() is { } propuesta && propuesta.Tipo == _tipo) _motivoTipo = propuesta.Motivo;
        _cargando = false;
        // Lo que la ficha construiría sin tocar nada: los cambios del operador se miden contra esto, no contra lo grabado, que puede
        // diferir en valores por defecto (producto, número sin separadores…) que no son un cambio suyo (compras/pantallas 2026-12-12).
        _base = Construir();
        // Un despacho leído antes de que el reconocimiento pasara la parte sin IVA al DUA: se pasa al abrirla, como cambio sin guardar.
        if (!factura.Contabilizada) PasarTramosSinIvaAlDua();
    }

    /// <summary>Factura tal como se leyó (o se guardó por última vez).</summary>
    public FacturaCompra Factura { get; private set; }
    public bool SoloLectura { get; }
    public bool Editable => !SoloLectura;
    /// <summary>Hay cambios sin guardar, contando el campo que se está escribiendo (Guardar se activa con la primera tecla).</summary>
    public bool TieneCambios
    {
        get => _tieneCambios || _campoEnEdicion is not null;
        private set
        {
            if (_tieneCambios == value) return;
            _tieneCambios = value;
            Avisar();
        }
    }

    private string? _campoEnEdicion;

    /// <inheritdoc />
    public string? CampoEnEdicion
    {
        get => _campoEnEdicion;
        set
        {
            if (_campoEnEdicion == value) return;
            var antes = TieneCambios;
            _campoEnEdicion = value;
            Avisar(nameof(CampoEnEdicion));
            if (antes != TieneCambios) Avisar(nameof(TieneCambios));
        }
    }

    /// <summary>Campos de texto cuyo cambio no toca el asiento de la factura (el resto sí: NIF, número, fecha, importes, cuentas, concepto…).</summary>
    private static readonly HashSet<string> CamposSinAsiento = new(StringComparer.Ordinal) { nameof(Notas) };

    /// <summary>Campos de texto cuyo cambio toca el asiento sin efectos fiscales: se actualiza en su sitio (compras/pantallas 2026-12-12).</summary>
    private static readonly HashSet<string> CamposSinEfectoFiscal = new(StringComparer.Ordinal) { nameof(Numero), nameof(ConceptoFactura), nameof(ConceptoAbreviado) };

    /// <summary>La ficha tal como se abrió (o se guardó): referencia de los cambios del operador.</summary>
    private FacturaCompra? _base;

    /// <summary>
    /// Qué suponen los cambios sin guardar en una contabilizada (compras/pantallas 2026-12-12, propietario 11:36): sin asiento, solo se guardan;
    /// sin efecto fiscal, se actualiza el asiento en su sitio (solo en las exportadas por ProContaVF: el asiento del ERP no se rehace);
    /// fiscal, «Guardar y re-exportar». El campo que se está escribiendo cuenta desde la primera tecla.
    /// </summary>
    internal EfectoCambioCompra EfectoCambios(Func<int, string?>? actividadDe)
    {
        var efecto = FacturaCompra.Efecto(_base ?? Factura, Construir(), actividadDe);
        if (_campoEnEdicion is { } c)
        {
            var delCampo = CamposSinAsiento.Contains(c) ? EfectoCambioCompra.SinAsiento
                : CamposSinEfectoFiscal.Contains(c) ? EfectoCambioCompra.AsientoSinEfectoFiscal : EfectoCambioCompra.Fiscal;
            if (delCampo > efecto) efecto = delCampo;
        }
        if (efecto == EfectoCambioCompra.AsientoSinEfectoFiscal && !Factura.ExportadaAqui) efecto = EfectoCambioCompra.Fiscal;
        return efecto;
    }

    /// <summary>Los campos que cambian, para la ayuda del botón de guardar.</summary>
    internal string CamposCambiados(Func<int, string?>? actividadDe) =>
        string.Join(", ", FacturaCompra.Cambios(_base ?? Factura, Construir(), actividadDe).Select(x => x.Campo).Distinct());

    /// <summary>
    /// La factura guardada con solo los cambios sin efecto fiscal del operador (notas, forma de pago, factura que rectifica, número, qué se
    /// compra, abreviado, cuenta de gasto y centro de coste): así no se cuela en el asiento ningún valor por defecto de la ficha.
    /// </summary>
    internal FacturaCompra ConstruirCambiosSinEfectoFiscal()
    {
        var b = _base ?? Factura;
        var n = Construir();
        var c = Factura.Copiar();
        static bool Distinto(string? x, string? y) => !string.Equals(string.IsNullOrWhiteSpace(x) ? null : x.Trim(), string.IsNullOrWhiteSpace(y) ? null : y.Trim(), StringComparison.Ordinal);
        if (Distinto(b.Notas, n.Notas)) c.Notas = n.Notas;
        if (b.IdFormaPago != n.IdFormaPago) c.IdFormaPago = n.IdFormaPago;
        if (b.IdRegistroFacturaRectificada != n.IdRegistroFacturaRectificada) c.IdRegistroFacturaRectificada = n.IdRegistroFacturaRectificada;
        if (Distinto(b.NumeroFactura, n.NumeroFactura)) c.NumeroFactura = n.NumeroFactura;
        if (Distinto(b.Concepto, n.Concepto)) c.Concepto = n.Concepto;
        if (Distinto(b.ConceptoFactura, n.ConceptoFactura)) c.ConceptoFactura = n.ConceptoFactura;
        if (Distinto(b.ConceptoAbreviado, n.ConceptoAbreviado)) c.ConceptoAbreviado = n.ConceptoAbreviado;
        if (Distinto(b.CuentaGasto, n.CuentaGasto)) c.CuentaGasto = n.CuentaGasto;
        if (b.IdCentroCoste != n.IdCentroCoste) c.IdCentroCoste = n.IdCentroCoste;
        return c;
    }


    public IReadOnlyList<OpcionFicha<ClaseRetencion?>> ClasesRetencion { get; }
    /// <summary>Subcuentas del grupo 6 del ejercicio (y las que se eligen o crean con el buscador).</summary>
    public IReadOnlyList<OpcionFicha<string>> CuentasGasto => _cuentasGasto;
    public IReadOnlyList<OpcionFicha<int?>> CentrosCoste { get; }
    public IReadOnlyList<OpcionFicha<int?>> Rectificables { get; }
    public ObservableCollection<DesgloseVM> Desgloses { get; } = [];

    /// <summary>Monedas que se ofrecen; se puede escribir cualquier otro código ISO de tres letras.</summary>
    public IReadOnlyList<string> Monedas { get; } = ["EUR", "USD", "GBP", "CHF"];

    private DesgloseVM NuevoDesglose(decimal? tipo, decimal? @base = null, decimal? cuota = null) =>
        new(AlCambiarImportes, tipo, @base, cuota, _tiposIva, () => SinCuotaPropia);

    /// <summary>El tipo general del ejercicio para una línea nueva: el más alto de los configurados, o el 21 %.</summary>
    private decimal TipoGeneral => _tiposIva.Count > 0 ? _tiposIva.Max() : 21m;

    /// <summary>Las facturas que puede rectificar: del mismo proveedor (por su id, su NIF o, sin ninguno, su carpeta).</summary>
    private static bool MismoProveedor(FacturaCompra f, FilaFacturaCompra o)
    {
        if (f.IdProveedor is { } id && o.IdProveedor is { } otro) return id == otro;
        if (ComparadorNif.Clave(f.NifProveedor).Length > 0 && ComparadorNif.Clave(o.Nif).Length > 0) return ComparadorNif.Mismo(f.NifProveedor, o.Nif);
        return f.Carpeta.Length > 0 && string.Equals(f.Carpeta, o.Carpeta, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- proveedor ----------

    public string Nif
    {
        get => _nif;
        set
        {
            var t = (value ?? "").Trim();
            // Un nombre en vez de un NIF (sin cifras): el campo se queda como estaba y se abre el buscador con lo escrito.
            if (!SoloLectura && !_cargando && EsNombre(t)) { Avisar(nameof(Nif)); _ = BuscarProveedorAsync(t, diferir: true); return; }
            // Un DNI de 8 cifras o un NIE sin la letra de control (terceros/tercero, propietario 2026-12-15 20:12): se añade al salir del campo,
            // salvo que ya haya un proveedor con ese número tal cual (un IVA extranjero de 8 cifras, p. ej. danés, escrito sin el prefijo del país).
            if (!SoloLectura && !_cargando && Nucleo.Identificacion.Nif.CompletarLetra(t) is { } completo && BuscarPorNif(t) is null) t = completo;
            if (!Cambiar(ref _nif, t.ToUpperInvariant(), "nif")) return;
            _proveedor = BuscarPorNif(_nif);
            _cuentaProveedorNueva = null;
            Avisar(nameof(NombreProveedor), nameof(HayProveedor), nameof(AvisoProveedor), nameof(RazonSocialAeat), nameof(PuedeDarDeAltaProveedor), nameof(IdTerceroProveedor), nameof(Cuenta), nameof(PuedeEditarNombreComercial), nameof(MarcaVies), nameof(AyudaVies), nameof(PreguntarClase), nameof(ZonaProveedor), nameof(PuedeCambiarZona), nameof(SinZonaProveedor));
            ProponerFormaPago();
            ProponerProducto();
            ProponerAbreviado();
            ProponerTipo();
        }
    }

    public bool HayProveedor => _proveedor is not null;

    /// <summary>El proveedor de la ficha tiene un NIF distinto del escrito: «Volver a reconocer» lo cambia por el del NIF leído.</summary>
    internal bool ProveedorConOtroNif =>
        _proveedor is { Nif: { Length: > 0 } nif } && _nif.Length > 0 && !string.Equals(Compactar(nif), Compactar(_nif), StringComparison.OrdinalIgnoreCase);

    private static string Compactar(string nif) => new(nif.Where(char.IsAsciiLetterOrDigit).ToArray());
    public int? IdTerceroProveedor => _proveedor?.IdTercero;
    public string NombreProveedor => _proveedor?.NombreCompleto ?? (Factura.Carpeta.Length > 0 ? $"Carpeta «{Factura.Carpeta}»" : "");

    /// <summary>Botón junto al nombre del proveedor: ponerle el nombre comercial (compras/pantallas 2026-11-07 20:10).</summary>
    public System.Windows.Input.ICommand NombreComercialCommand { get; }

    /// <summary>Lo pone la pantalla: pide el nombre comercial del proveedor de la ficha y lo guarda en su tercero.</summary>
    internal Func<FichaCompraVM, Task>? EditarNombreComercial
    {
        get => _editarNombreComercial;
        // La pantalla lo pone después de crear la ficha: el botón tiene que enterarse (si no, solo salía tras un alta).
        set { _editarNombreComercial = value; Avisar(nameof(PuedeEditarNombreComercial)); }
    }
    private Func<FichaCompraVM, Task>? _editarNombreComercial;

    public bool PuedeEditarNombreComercial => !SoloLectura && _proveedor is not null && EditarNombreComercial is not null;

    /// <summary>Las cuatro zonas fiscales, para el desplegable bajo el proveedor.</summary>
    public IReadOnlyList<OpcionZonaFiscal> ZonasFiscales { get; } =
        [.. Nucleo.Identificacion.ZonasFiscales.Todas.Select(z => new OpcionZonaFiscal(z, Nucleo.Identificacion.ZonasFiscales.Texto(z)))];

    /// <summary>
    /// Zona fiscal del proveedor de la ficha (terceros/tercero/zona-fiscal): se ve bajo su nombre y cambiarla cambia la de su tercero al momento
    /// (no es un dato de la factura, así que no deja la ficha con cambios).
    /// </summary>
    public Nucleo.Identificacion.ZonaFiscal? ZonaProveedor
    {
        get => _proveedor?.ZonaFiscal;
        set
        {
            if (value is not { } zona || _proveedor is null || zona == _proveedor.ZonaFiscal || CambiarZonaProveedor is null) return;
            _ = CambiarZonaProveedor(this, zona);
        }
    }

    /// <summary>Lo pone la pantalla: guarda la zona fiscal en el tercero del proveedor de la ficha.</summary>
    internal Func<FichaCompraVM, Nucleo.Identificacion.ZonaFiscal, Task>? CambiarZonaProveedor
    {
        get => _cambiarZonaProveedor;
        set { _cambiarZonaProveedor = value; Avisar(nameof(PuedeCambiarZona)); }
    }
    private Func<FichaCompraVM, Nucleo.Identificacion.ZonaFiscal, Task>? _cambiarZonaProveedor;

    public bool PuedeCambiarZona => !SoloLectura && _proveedor is not null && CambiarZonaProveedor is not null;
    public bool SinZonaProveedor => _proveedor is not null && _proveedor.ZonaFiscal is null;

    /// <summary>Proveedor de la ficha (para el diálogo del nombre comercial).</summary>
    internal ProveedorFicha? ProveedorActual => _proveedor;

    /// <summary>Tras cambiar un dato del proveedor: la ficha toma la lista nueva sin dejar cambios.</summary>
    internal void ProveedoresRecargados(IReadOnlyList<ProveedorFicha> proveedores)
    {
        _proveedores = proveedores;
        if (_proveedor is { } p) _proveedor = proveedores.FirstOrDefault(x => x.IdProveedor == p.IdProveedor) ?? p;
        Avisar(nameof(NombreProveedor), nameof(MarcaVies), nameof(AyudaVies), nameof(PreguntarClase), nameof(ZonaProveedor), nameof(SinZonaProveedor), nameof(BotonesTipo), nameof(Avisos), nameof(HayAvisos));
        // Con la zona nueva, el tipo propuesto puede ser otro (si no se ha elegido a mano).
        ProponerTipo();
    }
    public string? AvisoProveedor => _nif.Length == 0 || _proveedor is not null ? null
        : RazonSocialAeat is { } razon ? $"Según la AEAT, este NIF es de {razon}. Ningún proveedor de la empresa lo tiene."
        : "Ningún proveedor de la empresa tiene este NIF.";

    private string? _razonAeat;

    private bool? _viesConsultado;

    /// <summary>
    /// Marca VIES junto al NIF de un proveedor comunitario (propietario 2026-11-07 20:25): «VIES», «NO VIES» o «VIES ?»
    /// (sin verificar); null con un NIF español o sin NIF. Con proveedor, la de su ficha; sin él, la de la consulta.
    /// </summary>
    public string? MarcaVies
    {
        get
        {
            if (Compras.Proveedores.ServicioAltaProveedorCompra.NifComunitario(_nif) is null) return null;
            var estado = _proveedor is not null ? _proveedor.EstadoVies switch
            {
                Compras.Proveedores.ServicioAltaProveedorCompra.EstadoViesSi => true,
                Compras.Proveedores.ServicioAltaProveedorCompra.EstadoViesNo => false,
                _ => (bool?)null
            } : MismoNifLeido ? _viesConsultado : null;
            return estado switch { true => "VIES", false => "NO VIES", null => "VIES ?" };
        }
    }

    public string AyudaVies => MarcaVies switch
    {
        "VIES" => "Operador intracomunitario: su NIF-IVA está dado de alta en el VIES.",
        "NO VIES" => "Su NIF-IVA no está dado de alta en el VIES: no es una operación intracomunitaria a efectos de IVA.",
        _ => "Sin verificar en el VIES (el servicio no ha respondido): se volverá a consultar al abrir la factura."
    };

    /// <summary>Resultado del VIES para el NIF sin proveedor de la ficha (al abrirla).</summary>
    internal void ViesConsultado(string nif, bool? vies)
    {
        if (!string.Equals(Nucleo.Identificacion.Nif.Normalizar(nif), Nucleo.Identificacion.Nif.Normalizar(_nif), StringComparison.OrdinalIgnoreCase)) return;
        _viesConsultado = vies;
        _nifLeido = nif;
        Avisar(nameof(MarcaVies), nameof(AyudaVies));
    }

    /// <summary>
    /// Razón social consultada en la AEAT al abrir la factura (compras/pantallas 2026-11-07 19:42): sale bajo el NIF si el
    /// NIF de la ficha sigue siendo ese. No deja cambios: se guarda con la factura la próxima vez que se guarde.
    /// </summary>
    internal void RazonSocialConsultada(string nif, string razon)
    {
        if (!string.Equals(Nucleo.Identificacion.Nif.Normalizar(nif), Nucleo.Identificacion.Nif.Normalizar(_nif), StringComparison.OrdinalIgnoreCase)) return;
        _razonAeat = razon.Trim();
        _nifLeido = nif;
        Avisar(nameof(AvisoProveedor), nameof(RazonSocialAeat), nameof(PuedeDarDeAltaProveedor));
    }

    /// <summary>
    /// Razón social que dio la AEAT para el NIF leído (compras/pantallas 2026-11-07), solo si el NIF de la ficha es ese:
    /// sale bajo el NIF con el botón «Dar de alta».
    /// </summary>
    public string? RazonSocialAeat => _razonAeat is not null && MismoNifLeido ? _razonAeat : null;

    private bool MismoNifLeido => string.Equals(Nucleo.Identificacion.Nif.Normalizar(Factura.NifProveedor ?? ""), Nucleo.Identificacion.Nif.Normalizar(_nif), StringComparison.OrdinalIgnoreCase)
        || string.Equals(Nucleo.Identificacion.Nif.Normalizar(_nifLeido ?? ""), Nucleo.Identificacion.Nif.Normalizar(_nif), StringComparison.OrdinalIgnoreCase);

    private string? _nifLeido;
    public string Cuenta => _cuentaProveedorNueva is not null && _proveedor is not null ? _cuentaProveedorNueva
        : _proveedor is not null && _proveedor.IdProveedor == Factura.IdProveedor ? Factura.CuentaContableProveedor ?? "" : "";

    /// <summary>
    /// «¿Proveedor (400) o acreedor (410)?» en la tarjeta del proveedor (compras/pantallas 2026-12-06): sale mientras no se sepa (sin
    /// confirmar y sin cuenta 400), para fijarlo sin esperar a la pregunta de la exportación, que bloquea la exportación de varias.
    /// </summary>
    public bool PreguntarClase => !SoloLectura && !Factura.Contabilizada && ConfirmarClase is not null && _proveedor is { ClaseConfirmada: false }
        && !Cuenta.StartsWith(ProConta.Compras.Facturas.ContabilizadorCompras.CuentaProveedores, StringComparison.Ordinal);

    public System.Windows.Input.ICommand EsProveedorCommand { get; }
    public System.Windows.Input.ICommand EsAcreedorCommand { get; }

    /// <summary>Lo pone la pantalla: guarda la respuesta (true, proveedor; false, acreedor) y, si es proveedor con una 410, la pasa a una 400.</summary>
    internal Func<FichaCompraVM, bool, Task>? ConfirmarClase
    {
        get => _confirmarClase;
        set { _confirmarClase = value; Avisar(nameof(PreguntarClase)); }
    }
    private Func<FichaCompraVM, bool, Task>? _confirmarClase;

    /// <summary>«Dar de alta el proveedor…» en el menú contextual del proveedor (compras/pantallas 2026-11-06 12:10).</summary>
    public System.Windows.Input.ICommand DarDeAltaProveedorCommand { get; }

    /// <summary>Lo pone la pantalla: confirma con la AEAT o pide los datos y da de alta el proveedor.</summary>
    internal Func<FichaCompraVM, Task>? DarDeAltaProveedor { get; set; }

    /// <summary>NIF de la factura sin proveedor en la empresa: se ofrece «Dar de alta el proveedor…».</summary>
    public bool PuedeDarDeAltaProveedor => !SoloLectura && _proveedor is null && _nif.Length > 0;

    /// <summary>Nombre del proveedor que leyó el reconocimiento en el PDF, para proponerlo en el alta.</summary>
    /// <summary>
    /// Razón social leída de la factura (la de la AEAT o la del reconocimiento), solo si el NIF de la ficha es el leído:
    /// con otro NIF, el nombre leído es de otra empresa y no se propone.
    /// </summary>
    internal string? NombreLeido
    {
        get
        {
            if (!MismoNifLeido) return null;
            if (_razonAeat is not null) return _razonAeat;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(string.IsNullOrWhiteSpace(Factura.Log) ? "{}" : Factura.Log);
                return doc.RootElement.TryGetProperty("candidato", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.Object
                    && c.TryGetProperty("ProveedorIdentificado", out var n) && n.ValueKind == System.Text.Json.JsonValueKind.String && !string.IsNullOrWhiteSpace(n.GetString())
                    ? n.GetString()!.Trim() : null;
            }
            catch (System.Text.Json.JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>Tras dar de alta el proveedor: la ficha lo toma, con su cuenta, y queda con cambios para guardarlo en la factura.</summary>
    internal void ProveedorDadoDeAlta(IReadOnlyList<ProveedorFicha> proveedores, int idProveedor, string cuenta)
    {
        _proveedores = proveedores;
        _proveedor = proveedores.FirstOrDefault(p => p.IdProveedor == idProveedor);
        _cuentaProveedorNueva = cuenta;
        Marcar("proveedor");
        Avisar(nameof(NombreProveedor), nameof(HayProveedor), nameof(AvisoProveedor), nameof(RazonSocialAeat), nameof(PuedeDarDeAltaProveedor), nameof(IdTerceroProveedor), nameof(Cuenta), nameof(PuedeEditarNombreComercial), nameof(MarcaVies), nameof(AyudaVies), nameof(PreguntarClase), nameof(ZonaProveedor), nameof(PuedeCambiarZona), nameof(SinZonaProveedor));
        ProponerFormaPago();
        ProponerProducto();
        ProponerTipo();
    }

    /// <summary>Lupa, F4 o «Buscar proveedor…» junto al NIF: abre el buscador de proveedores por nombre o NIF (compras/pantallas 2026-11-25).</summary>
    public System.Windows.Input.ICommand BuscarProveedorCommand { get; }

    /// <summary>Lo pone la pantalla: enseña los proveedores de la empresa filtrados por el texto y devuelve el elegido, o null.</summary>
    internal Func<IReadOnlyList<ProveedorFicha>, string, ProveedorFicha?>? ElegirProveedor { get; set; }

    /// <summary>Lo escrito en el NIF es un nombre: tiene letras y ninguna cifra (todo NIF, también los extranjeros, lleva cifras).</summary>
    internal static bool EsNombre(string texto) => texto.Any(char.IsLetter) && !texto.Any(char.IsDigit);

    private bool _buscandoProveedor;

    /// <summary>Abre el buscador de proveedores con el texto dado (o el nombre del proveedor actual) y toma el elegido.</summary>
    internal async Task BuscarProveedorAsync(string? texto, bool diferir)
    {
        if (SoloLectura || ElegirProveedor is null || _buscandoProveedor) return;
        // Desde el campo, después de que termine de escribirse el valor (no se abre una ventana dentro del enlace).
        if (diferir) await Task.Yield();
        if (_buscandoProveedor) return;
        _buscandoProveedor = true;
        try
        {
            var t = (texto ?? "").Trim();
            // Con el NIF del proveedor actual en el campo, el buscador se abre vacío para buscar otro por nombre.
            if (_proveedor is not null && Nucleo.Identificacion.Nif.Normalizar(t) == Nucleo.Identificacion.Nif.Normalizar(_nif)) t = "";
            if (ElegirProveedor(_proveedores, t) is { } elegido) TomarProveedor(elegido);
            // Cancelado: el campo vuelve al NIF que había (si no, el nombre escrito volvería a abrir el buscador).
            else Avisar(nameof(Nif));
        }
        finally
        {
            _buscandoProveedor = false;
        }
    }

    /// <summary>El proveedor elegido en el buscador: la ficha toma su NIF y ese proveedor (aunque otro tenga el mismo NIF).</summary>
    internal void TomarProveedor(ProveedorFicha elegido)
    {
        if (SoloLectura) return;
        var mismo = _proveedor?.IdProveedor == elegido.IdProveedor;
        Cambiar(ref _nif, elegido.Nif.Trim().ToUpperInvariant(), "nif", nameof(Nif));
        if (mismo) return;
        _proveedor = elegido;
        _cuentaProveedorNueva = null;
        Marcar("proveedor");
        Avisar(nameof(NombreProveedor), nameof(HayProveedor), nameof(AvisoProveedor), nameof(RazonSocialAeat), nameof(PuedeDarDeAltaProveedor), nameof(IdTerceroProveedor), nameof(Cuenta), nameof(PuedeEditarNombreComercial), nameof(MarcaVies), nameof(AyudaVies), nameof(PreguntarClase), nameof(ZonaProveedor), nameof(PuedeCambiarZona), nameof(SinZonaProveedor));
        ProponerFormaPago();
        ProponerProducto();
        ProponerTipo();
        ProponerAbreviado();
    }

    private ProveedorFicha? BuscarPorNif(string nif)
    {
        if (ComparadorNif.Clave(nif).Length == 0) return null;
        var candidatos = _proveedores.Where(p => ComparadorNif.Mismo(p.Nif, nif)).ToList();
        return candidatos.FirstOrDefault(p => p.IdProveedor == Factura.IdProveedor) ?? candidatos.FirstOrDefault();
    }

    // ---------- factura ----------

    public string Numero { get => _numero; set => Cambiar(ref _numero, value ?? "", "numero"); }
    public string Fecha { get => _fecha; set { if (Cambiar(ref _fecha, value ?? "", "fecha")) Avisar(nameof(ErrorFecha)); } }
    public string? ErrorFecha => _fecha.Length > 0 && Texto.LeerFechaHora(_fecha) is null ? "Escribe la fecha como día/mes/año (por ejemplo 1/3/2027)." : null;

    // ---------- tipo de factura (compras/factura-compra/tipo-de-operacion 2026-12-09) ----------

    /// <summary>Tipo de factura; elegirlo con un botón lo deja como manual (ya no se propone otro).</summary>
    public TipoFacturaCompra Tipo
    {
        get => _tipo;
        set => FijarTipo(value, manual: true);
    }

    /// <summary>Botones de tipo: los de la zona del proveedor (todos con «Ver todos los tipos» o sin zona), y siempre el elegido.</summary>
    public IReadOnlyList<BotonTipoFactura> BotonesTipo
    {
        get
        {
            var zona = _proveedor?.ZonaFiscal;
            var tipos = _verTodosTipos || zona is null ? TiposFacturaCompra.Todos : TiposFacturaCompra.DeZona(zona);
            if (!tipos.Contains(_tipo)) tipos = [.. tipos, _tipo];
            return [.. tipos.Select(t => new BotonTipoFactura(t, TiposFacturaCompra.Boton(t), TiposFacturaCompra.Ayuda(t)
                + (TiposFacturaCompra.EsDeZona(t, zona) ? "" : $" No es de los tipos de {Nucleo.Identificacion.ZonasFiscales.Texto(zona)}, la zona del proveedor."), t == _tipo))];
        }
    }

    public System.Windows.Input.ICommand ElegirTipoCommand { get; }
    public System.Windows.Input.ICommand VerTodosTiposCommand { get; }
    public string TextoVerTodosTipos => _verTodosTipos ? "Ver solo los de su zona" : "Ver todos los tipos";
    /// <summary>Hay tipos fuera de la zona que «Ver todos los tipos» enseñaría (con zona fiscal en el proveedor).</summary>
    public bool PuedeVerTodosTipos => _proveedor?.ZonaFiscal is not null;
    public string TextoTipo => TiposFacturaCompra.Texto(_tipo);

    /// <summary>Por qué se ha propuesto el tipo (vacío si lo ha elegido el operador o no se ha propuesto).</summary>
    public string? MotivoTipo => _manuales.Contains("tipo") ? null : _motivoTipo;
    public bool HayMotivoTipo => MotivoTipo is { Length: > 0 };

    private void FijarTipo(TipoFacturaCompra tipo, bool manual)
    {
        if (SoloLectura) return;
        if (manual && !_cargando) _manuales.Add("tipo");
        if (_tipo == tipo)
        {
            Avisar(nameof(MotivoTipo), nameof(HayMotivoTipo));
            // Volver a pulsar «Despacho de aduanas» (p. ej. en una ya contabilizada) también pasa los tramos al 0 % al DUA.
            if (manual && !_cargando) PasarTramosSinIvaAlDua();
            return;
        }
        _tipo = tipo;
        if (!TiposFacturaCompra.EsIntracomunitaria(tipo)) _ivaPorError = false;
        if (tipo == TipoFacturaCompra.DespachoAduanas && _aranceles.Length == 0 && _cuotaDua.Length == 0) _numeroDua = _numeroDua.Trim();
        // Sin IVA propio (ISP, intracomunitaria, servicios de fuera de la UE): lo leído como cuota es parte de la base y cada línea se
        // autoliquida a su tipo (compras/pantallas 2026-12-06).
        if (!_cargando && SinCuotaPropia && tipo != TipoFacturaCompra.ImportacionBienes) foreach (var d in Desgloses) d.PasarAAutoliquidar(TipoGeneral);
        // A importación de bienes: el importe único es la base y el IVA que hubiera.
        if (!_cargando && tipo == TipoFacturaCompra.ImportacionBienes && _importeUnico.Length == 0 && Desgloses.Sum(d => (d.BaseValor ?? 0m) + (d.CuotaValor ?? 0m)) is var suma and not 0m)
            _importeUnico = Formatos.Importe(suma);
        if (!_cargando)
        {
            TieneCambios = true;
            Avisar(nameof(Avisos), nameof(HayAvisos));
        }
        AvisarTipo();
        if (!_cargando) PasarTramosSinIvaAlDua();
        AlCambiarImportes();
    }

    private void AvisarTipo() => Avisar(nameof(Tipo), nameof(BotonesTipo), nameof(TextoTipo), nameof(MotivoTipo), nameof(HayMotivoTipo), nameof(EsImportacion), nameof(NoEsImportacion),
        nameof(EsIntracomunitaria), nameof(EsTicket), nameof(EsDespacho), nameof(Autoliquida), nameof(RotuloTipo), nameof(AyudaTipo), nameof(CuotaBloqueada),
        nameof(IvaCobradoPorError), nameof(LlevaNuestroNif), nameof(AyudaLlevaNuestroNif));

    /// <summary>El tipo que se propondría ahora con el proveedor, su zona, su última factura, la cuenta y las cuotas de la ficha.</summary>
    private PropuestaTipoFactura? PropuestaTipo()
    {
        if (_proveedor is null && _nif.Length == 0) return null;
        var ultimo = _proveedor is null ? null : _otras.Where(o => o.IdRegistro != Factura.IdRegistro && o.IdProveedor == _proveedor.IdProveedor)
            .OrderByDescending(o => o.Fecha).ThenByDescending(o => o.IdRegistro).Select(o => (TipoFacturaCompra?)o.TipoFactura).FirstOrDefault();
        var cuotas = Desgloses.Where(d => d.BaseValor is not null || d.CuotaValor is not null).Select(d => (d.TipoValor ?? 0m, d.CuotaValor ?? 0m)).ToList();
        return TiposFacturaCompra.Proponer(_proveedor?.ZonaFiscal, _proveedor?.EstadoVies, ultimo, _cuentaGasto?.Valor, cuotas, null);
    }

    /// <summary>
    /// Propone el tipo al cambiar el proveedor, su zona o la cuenta, solo si el operador no lo ha elegido a mano y la factura no está contabilizada
    /// (compras/factura-compra/tipo-de-operacion 2026-12-09).
    /// </summary>
    private void ProponerTipo()
    {
        Avisar(nameof(BotonesTipo), nameof(PuedeVerTodosTipos));
        if (SoloLectura || _cargando || _manuales.Contains("tipo") || Factura.Contabilizada || PropuestaTipo() is not { } p) return;
        _motivoTipo = p.Motivo;
        if (p.IvaCobradoPorError && TiposFacturaCompra.EsIntracomunitaria(p.Tipo)) _ivaPorError = true;
        FijarTipo(p.Tipo, manual: false);
        Avisar(nameof(MotivoTipo), nameof(HayMotivoTipo), nameof(IvaCobradoPorError));
    }

    public bool EsImportacion => _tipo == TipoFacturaCompra.ImportacionBienes;
    public bool NoEsImportacion => !EsImportacion;
    public bool EsIntracomunitaria => TiposFacturaCompra.EsIntracomunitaria(_tipo);
    public bool EsTicket => _tipo == TipoFacturaCompra.Ticket;
    public bool EsDespacho => _tipo == TipoFacturaCompra.DespachoAduanas;
    /// <summary>La factura no lleva IVA y la empresa lo autoliquida: ISP nacional, intracomunitaria o servicios de fuera de la UE.</summary>
    public bool Autoliquida => TiposFacturaCompra.Autoliquida(_tipo);
    /// <summary>La cuota escrita sobra: el tipo no lleva IVA propio (salvo el IVA cobrado por error de una intracomunitaria).</summary>
    private bool SinCuotaPropia => TiposFacturaCompra.SinCuota(_tipo, _ivaPorError);
    /// <summary>Rótulo de la columna del tipo: con autoliquidación es el porcentaje al que se autoliquida (el del bien en España).</summary>
    public string RotuloTipo => Autoliquida ? "Autoliq. %" : "IVA %";
    public string AyudaTipo => Autoliquida
        ? "% a autoliquidar: el tipo que tendría en España lo que se compra (21 % general, 10 % reducido, 4 % superreducido)." +
          (_ivaPorError ? " La cuota es la que ha cobrado el proveedor por error." : " La factura no lleva IVA.")
        : "Tipo de IVA: 0 % o uno de los tipos del ejercicio";

    /// <summary>
    /// «El proveedor ha cobrado IVA por error» (tipos 4 y 5): la cuota se escribe y va a la cuenta de IVA cobrado por error; el IVA se autoliquida
    /// igual sobre la base.
    /// </summary>
    public bool IvaCobradoPorError
    {
        get => _ivaPorError;
        set
        {
            if (!EsIntracomunitaria || !Cambiar(ref _ivaPorError, value, "ivaPorError")) return;
            // Con la marca, cada línea se reparte en base y cuota a su tipo; sin ella, la cuota vuelve a la base.
            foreach (var d in Desgloses)
                if (value) d.Total = d.Total;
                else d.PasarAAutoliquidar(TipoGeneral);
            Avisar(nameof(CuotaBloqueada), nameof(AyudaTipo));
            AlCambiarImportes();
        }
    }

    public string AyudaIvaPorError =>
        "Márcala si un proveedor de otro país de la UE te ha cobrado IVA español (21 %, 10 % o 4 %) en una compra intracomunitaria: esa cuota no se deduce, " +
        "va a la cuenta de IVA cobrado por error del ejercicio (6290900) y el IVA se autoliquida igual sobre la base. Pide al proveedor que rectifique la factura.";

    /// <summary>«Lleva nuestro NIF» (solo tickets): con él, el IVA se deduce como en una nacional; sin él, todo va al gasto y no entra en el libro de IVA.</summary>
    public bool LlevaNuestroNif { get => _llevaNif; set { if (EsTicket && Cambiar(ref _llevaNif, value, "nif")) AlCambiarImportes(); } }

    public string AyudaLlevaNuestroNif => _llevaNif
        ? "El ticket lleva el NIF de la empresa: es una factura simplificada que permite deducir el IVA (va al libro de IVA como una nacional)."
        : "Sin el NIF de la empresa el IVA no se puede deducir: base e IVA van al gasto y el ticket no entra en el libro de IVA ni en el 303.";

    // Despacho de aduanas: el DUA (IVA de importación) y los aranceles, además de los honorarios del agente.
    public string NumeroDua { get => _numeroDua; set => Cambiar(ref _numeroDua, (value ?? "").Trim(), "dua"); }
    public string BaseDua { get => _baseDua; set => Cambiar(ref _baseDua, DesgloseVM.Importe(value), "dua"); }
    public string CuotaDua { get => _cuotaDua; set { if (Cambiar(ref _cuotaDua, DesgloseVM.Importe(value), "dua")) AlCambiarImportes(); } }
    public string Aranceles { get => _aranceles; set { if (Cambiar(ref _aranceles, DesgloseVM.Importe(value), "dua")) AlCambiarImportes(); } }

    /// <summary>Lee el texto del PDF, para buscar en él el número del DUA; lo pone la pantalla (null en las pruebas sin PDF).</summary>
    internal Func<Task<string?>>? LeerTextoPdf
    {
        get => _leerTextoPdf;
        set
        {
            _leerTextoPdf = value;
            // Si el paso al DUA se hizo al abrir la ficha, el número se busca ahora que hay PDF.
            if (_duaDesdeTramos) _ = BuscarNumeroDuaAsync();
        }
    }
    private Func<Task<string?>>? _leerTextoPdf;
    private bool _duaDesdeTramos;

    /// <summary>
    /// Despacho de aduanas con el bloque DUA vacío (compras/factura-compra/tipo-de-operacion 2026-12-09 19:59): los tramos del desglose al 0 %
    /// (sin cuota) salen del desglose y su suma pasa a IVA de importación del DUA, con la base al tipo general (IVA / 0,21) y el número del DUA
    /// del PDF si lo trae. El total no cambia; con el DUA ya escrito no se toca nada. Al volver a otro tipo no se deshace.
    /// </summary>
    private void PasarTramosSinIvaAlDua(string? numeroLeido = null)
    {
        if (SoloLectura || !EsDespacho
            || ReglasDua.DuaConDatos(_numeroDua, Texto.LeerDecimal(_baseDua), Texto.LeerDecimal(_cuotaDua), Texto.LeerDecimal(_aranceles))) return;
        var sinIva = Desgloses.Where(d => d.TipoValor == 0m && (d.CuotaValor ?? 0m) == 0m && (d.BaseValor ?? 0m) != 0m).ToList();
        var suma = sinIva.Sum(d => d.BaseValor ?? 0m);
        if (sinIva.Count == 0 || suma == 0m) return;
        foreach (var d in sinIva) Desgloses.Remove(d);
        if (Desgloses.Count == 0) Desgloses.Add(NuevoDesglose(TipoGeneral));
        _cuotaDua = Formatos.Importe(suma);
        _baseDua = Formatos.Importe(ReglasDua.BaseDeCuota(suma));
        _duaDesdeTramos = true;
        if (!string.IsNullOrWhiteSpace(numeroLeido)) _numeroDua = numeroLeido.Trim();
        Marcar("dua");
        Avisar(nameof(CuotaDua), nameof(BaseDua), nameof(NumeroDua));
        AlCambiarImportes();
        _ = BuscarNumeroDuaAsync();
    }

    /// <summary>Rellena el número del DUA con el que traiga el PDF, si el operador no ha escrito otro mientras tanto.</summary>
    private async Task BuscarNumeroDuaAsync()
    {
        if (LeerTextoPdf is not { } leer || _numeroDua.Length > 0) return;
        try
        {
            if (ReglasDua.NumeroEnTexto(await leer()) is { } n && _numeroDua.Length == 0 && EsDespacho && !SoloLectura) NumeroDua = n;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sin texto del PDF, el número del DUA se escribe a mano (lo pide «Falta número del DUA»).
        }
    }

    /// <summary>
    /// Avisos del reconocimiento; en un despacho cuya parte sin IVA ya es el IVA de importación del DUA (y la ficha cuadra), los de «el desglose
    /// no suma» y «tramo al 0 %» se sustituyen por una nota (compras/factura-compra/tipo-de-operacion 2026-12-09 20:01).
    /// </summary>
    private IReadOnlyList<string> AvisosReconocimiento
    {
        get
        {
            // Los avisos de importes los escribió la lectura del PDF y se guardan con la factura: si la ficha ya cuadra y los importes los ha
            // confirmado o escrito el operador, o ya no hay tramo al 0 % con base, no se enseñan (compras/pantallas 2026-12-12 12:28).
            if (ImportesYaRevisados) return [.. _confianza.Avisos.Where(a => !ReglasDua.EsAvisoParteSinIva(a))];
            if (!EsDespacho || Texto.LeerDecimal(_cuotaDua) is not { } cuota || cuota == 0m || Descuadre is not null
                || Desgloses.Any(d => d.TipoValor == 0m && (d.BaseValor ?? 0m) != 0m)
                || !_confianza.Avisos.Any(ReglasDua.EsAvisoParteSinIva)) return _confianza.Avisos;
            return [.. _confianza.Avisos.Where(a => !ReglasDua.EsAvisoParteSinIva(a)), ReglasDua.NotaPasoAlDua(cuota)];
        }
    }

    /// <summary>La ficha cuadra con el total del PDF y los importes no dependen ya de lo leído: confirmados, escritos a mano o sin tramo al 0 % con base.</summary>
    private bool ImportesYaRevisados =>
        Texto.LeerDecimal(_total) is not null && Descuadre is null && !EsDespacho && _confianza.Avisos.Any(ReglasDua.EsAvisoParteSinIva)
        && (_manuales.Contains("importes") || _elegidos.ContainsKey("total") || !Desgloses.Any(d => (d.TipoValor ?? 0m) == 0m && (d.BaseValor ?? 0m) != 0m));

    /// <summary>IVA del DUA y aranceles que suma el despacho de aduanas al total.</summary>
    private decimal ImportesDua => EsDespacho ? (Texto.LeerDecimal(_cuotaDua) ?? 0m) + (Texto.LeerDecimal(_aranceles) ?? 0m) : 0m;

    public bool CuotaBloqueada => SoloLectura || SinCuotaPropia;

    // ---------- ¿Es activo? (activos/alta-desde-compra 2026-12-09) ----------

    /// <summary>Importe mínimo para activar de la empresa (Sociedades.ImporteMinimoActivar): lo pone la pantalla.</summary>
    internal decimal ImporteMinimoActivar { get; set; } = PropuestaTipoCompra.ImporteMinimoActivarPorDefecto;

    /// <summary>
    /// «¿Es activo?»: la compra es un activo y su cuenta es la subcuenta del activo que crea el asistente. Marcarla abre el asistente; desmarcarla
    /// con el activo ya creado pide confirmación y lo deshace (lo hace la pantalla).
    /// </summary>
    public bool EsActivo
    {
        get => _esActivo;
        set
        {
            if (SoloLectura || value == _esActivo) return;
            if (!value && _idActivo is not null)
            {
                // El activo ya existe: la pantalla pregunta y lo deshace; la casilla sigue marcada hasta que lo haga.
                Avisar(nameof(EsActivo));
                if (DesmarcarActivo is not null) _ = DesmarcarActivo(this);
                return;
            }
            _esActivo = value;
            Marcar("activo");
            AvisarActivo();
            if (value && AbrirAsistenteActivo is not null) _ = AbrirAsistenteActivo(this);
        }
    }

    public int? IdActivo => _idActivo;
    /// <summary>Marcada como activo sin terminar el asistente: la cuenta está pendiente y no se puede exportar.</summary>
    public bool CuentaPendienteActivo => _esActivo && _idActivo is null;

    public string AyudaEsActivo =>
        "Un activo (inmovilizado) es un bien que la empresa compra para usarlo más de un año en su actividad, no para revenderlo ni consumirlo: " +
        "equipos informáticos, mobiliario, maquinaria, vehículos, instalaciones o programas. No va al gasto de golpe: se registra en una subcuenta del grupo 2 " +
        "y se va llevando a gasto con la amortización durante su vida útil. Lo pequeño, por debajo del importe mínimo para activar de la empresa " +
        $"({Formatos.Importe(ImporteMinimoActivar)}), va directamente al gasto. Al marcarla se abre el asistente que da de alta el activo.";

    public System.Windows.Input.ICommand AsistenteActivoCommand { get; }

    /// <summary>Lo pone la pantalla: abre el asistente del activo de la ficha.</summary>
    internal Func<FichaCompraVM, Task>? AbrirAsistenteActivo { get; set; }

    /// <summary>Lo pone la pantalla: pregunta y deshace el activo creado desde la ficha.</summary>
    internal Func<FichaCompraVM, Task>? DesmarcarActivo { get; set; }

    /// <summary>El asistente ha dado de alta el activo (o enlazado uno existente): la factura toma su subcuenta de rol ACTIVO.</summary>
    internal void ActivoCreado(int idActivo, string cuenta, string nombreCuenta)
    {
        _cuentaAntesActivo ??= _cuentaGasto.Valor;
        _idActivo = idActivo;
        _esActivo = true;
        var op = _cuentasGasto.FirstOrDefault(c => c.Valor == cuenta);
        if (op is null)
        {
            op = new OpcionFicha<string>($"{cuenta} · {nombreCuenta}", cuenta);
            _cuentasGasto = [_cuentasGasto[0], .. _cuentasGasto.Skip(1).Append(op).OrderBy(c => c.Valor, StringComparer.Ordinal)];
            Avisar(nameof(CuentasGasto));
        }
        _cuentaGasto = op;
        Marcar("activo");
        Avisar(nameof(CuentaGasto), nameof(CodigoCuentaGasto), nameof(NombreCuentaGasto));
        AvisarActivo();
    }

    /// <summary>El operador dice en el asistente que no es un activo: la casilla se desmarca.</summary>
    internal void NoEsActivo()
    {
        if (_idActivo is not null) return;
        _esActivo = false;
        Marcar("activo");
        AvisarActivo();
    }

    /// <summary>El activo se ha deshecho: la factura vuelve a la cuenta que tenía antes (o sin cuenta).</summary>
    internal void ActivoDeshecho()
    {
        _idActivo = null;
        _esActivo = false;
        _cuentaGasto = _cuentasGasto.FirstOrDefault(c => c.Valor == _cuentaAntesActivo) ?? _cuentasGasto[0];
        _cuentaAntesActivo = null;
        Marcar("activo");
        Avisar(nameof(CuentaGasto), nameof(CodigoCuentaGasto), nameof(NombreCuentaGasto));
        AvisarActivo();
    }

    private void AvisarActivo() => Avisar(nameof(EsActivo), nameof(IdActivo), nameof(CuentaPendienteActivo), nameof(Avisos), nameof(HayAvisos));

    /// <summary>Con la cuenta o la base nuevas, «¿Es activo?» se propone (grupo 2 y base mayor que el mínimo) si el operador no la ha tocado.</summary>
    private void ProponerActivo()
    {
        if (SoloLectura || _cargando || _manuales.Contains("activo") || _idActivo is not null) return;
        var propuesto = PropuestaTipoCompra.ProponerActivo(_cuentaGasto.Valor, BaseCalculada, ImporteMinimoActivar);
        if (propuesto == _esActivo) return;
        _esActivo = propuesto;
        AvisarActivo();
    }

    /// <summary>Cuenta de gasto genérica que dejaba el ERP cuando no se sabía la buena: se trata como «sin cuenta».</summary>
    internal const string CuentaGastoGenerica = "6000000";

    public OpcionFicha<string> CuentaGasto
    {
        get => _cuentaGasto;
        set
        {
            if (value is null || !Cambiar(ref _cuentaGasto, value, "gasto")) return;
            Avisar(nameof(CodigoCuentaGasto), nameof(NombreCuentaGasto));
            // La cuenta dice si es una compra de bienes (grupo 60 o 2): bienes o servicios en las intracomunitarias e importaciones, y «¿Es activo?».
            ProponerTipo();
            ProponerActivo();
            // Subcuenta de un activo y factura sin centro: el centro del activo (activos 2026-11-17 20:35); con otro centro, el aviso de Avisos.
            if (!_cargando && PropuestaActivo().CentroPropuesto is int cc && CentrosCoste.FirstOrDefault(c => c.Valor == cc) is { } centro)
                CentroCoste = centro;
        }
    }

    /// <summary>Lo que dice el activo de la cuenta de gasto sobre el centro de coste de la factura.</summary>
    private PropuestaCentroActivo PropuestaActivo() =>
        _cuentaGasto.Valor is { } cuenta && _activosCuentas.TryGetValue(cuenta, out var activos)
            ? CentroActivoCompra.Proponer(activos, _centroCoste.Valor, cuenta, id => CentrosCoste.FirstOrDefault(c => c.Valor == id)?.Texto ?? $"el centro {id}")
            : new PropuestaCentroActivo(null, null);

    /// <summary>
    /// Código de la cuenta de gasto tal como se escribe en la ficha (contabilidad/cuenta-contable 2026-11-06): admite el
    /// punto de relleno (629.1 = 6290001); un código que no está en la lista abre el buscador con lo escrito.
    /// </summary>
    public string CodigoCuentaGasto { get => _cuentaGasto.Valor ?? ""; set => EscribirCuentaGasto(value); }

    public string NombreCuentaGasto => _cuentaGasto.Valor is null ? "Sin cuenta de gasto"
        : _cuentaGasto.Texto.IndexOf(" · ", StringComparison.Ordinal) is var i and >= 0 ? _cuentaGasto.Texto[(i + 3)..] : _cuentaGasto.Texto;

    /// <summary>Lupa o F4 junto a la cuenta de gasto: abre el buscador de cuentas con el texto del campo.</summary>
    public System.Windows.Input.ICommand BuscarCuentaGastoCommand { get; }

    /// <summary>Abre el buscador de cuentas (lo pone la pantalla): recibe el texto y devuelve la cuenta elegida o creada, o null.</summary>
    internal Func<string, Task<CuentaContable?>>? BuscarCuenta { get; set; }

    /// <summary>
    /// «Añadir texto clave…» en el menú contextual de la cuenta de gasto y del centro de coste (compras/pantallas
    /// 2026-11-06 17:02): un texto que, si aparece en el contenido o la ruta de un PDF, le asigna la cuenta y el centro
    /// que tiene ahora la ficha. No cambia la factura.
    /// </summary>
    public System.Windows.Input.ICommand AnadirTextoClaveCommand { get; }

    /// <summary>Lo pone la pantalla: pide el texto y lo guarda.</summary>
    internal Func<FichaCompraVM, string?, string?, Task>? AnadirTextoClave { get; set; }

    /// <summary>
    /// Texto seleccionado en el PDF con el foco en la cuenta de gasto, el centro de coste o el concepto abreviado (propietario 2026-11-07 19:55),
    /// o en la ruta del PDF con uno de esos campos como el último elegido (compras/pantallas 2026-12-22): abre «Añadir texto clave» con ese texto
    /// y solo la casilla de ese campo marcada.
    /// </summary>
    internal void AnadirTextoClaveDesdePdf(string texto, string? campo)
    {
        if (AnadirTextoClave is null || string.IsNullOrWhiteSpace(texto)) return;
        _ = AnadirTextoClave(this, texto, campo);
    }

    // ---------- textos clave del proveedor en la ficha (compras/pantallas 2026-12-22) ----------

    private TextosClaveFactura? _textosClave;

    /// <summary>
    /// «Textos clave (n)» de la tarjeta del proveedor y las marcas «por texto clave» (propietario 2026-12-22 11:04, «A+B»): abre la ventana con
    /// los textos clave del proveedor; con «cuenta», «centro» o «abreviado» de parámetro, abre para cambiar el texto clave que ha puesto ese campo.
    /// </summary>
    public System.Windows.Input.ICommand VerTextosClaveCommand { get; }

    /// <summary>Lo pone la pantalla: enseña los textos clave del proveedor o abre el que ha puesto un campo.</summary>
    internal Func<FichaCompraVM, string?, Task>? VerTextosClave { get; set; }

    /// <summary>Textos clave del proveedor de la ficha y lo que asignan a esta factura; null mientras no se han leído o sin proveedor.</summary>
    internal TextosClaveFactura? TextosClave => _textosClave;

    /// <summary>La pantalla los lee al abrir la ficha, al cambiar el proveedor, al volver a reconocer y al cambiar un texto clave.</summary>
    internal void PonerTextosClave(TextosClaveFactura? textos)
    {
        _textosClave = textos;
        Avisar(nameof(EnlaceTextosClave), nameof(HayTextosClave), nameof(VerEnlaceTextosClave));
        AvisarTextosClave();
    }

    private void AvisarTextosClave() =>
        Avisar(nameof(MarcaCuenta), nameof(HayMarcaCuenta), nameof(MarcaCentro), nameof(HayMarcaCentro), nameof(MarcaAbreviado), nameof(HayMarcaAbreviado),
            nameof(VerAsignarCuenta), nameof(VerAsignarCentro), nameof(VerAsignarAbreviado));

    /// <summary>El enlace se ve con proveedor y con la pantalla dispuesta a enseñarlos (no en el modo prueba ni sin permiso).</summary>
    public bool VerEnlaceTextosClave => VerTextosClave is not null && _proveedor is not null;

    public bool HayTextosClave => _textosClave is { Textos.Count: > 0 };

    /// <summary>«Textos clave (3)», o «Sin textos clave» si el proveedor no tiene ninguno.</summary>
    public string EnlaceTextosClave => _textosClave is { Textos.Count: > 0 } t ? $"Textos clave ({t.Textos.Count})" : "Sin textos clave";

    /// <summary>
    /// Bajo la cuenta de gasto, el texto clave del proveedor que la pone al leer el PDF, si la ficha tiene ahora esa cuenta; vacío si no.
    /// Lo mismo el centro de coste y el concepto abreviado.
    /// </summary>
    public string MarcaCuenta => _textosClave?.Asignacion is { TextoCuenta: { } t, Cuenta: { } c } && c == _cuentaGasto.Valor ? Marca(t) : "";
    public bool HayMarcaCuenta => MarcaCuenta.Length > 0;

    /// <inheritdoc cref="MarcaCuenta"/>
    public string MarcaCentro => _textosClave?.Asignacion is { TextoCentro: { } t, IdCentroCoste: int c } && c == _centroCoste.Valor ? Marca(t) : "";
    public bool HayMarcaCentro => MarcaCentro.Length > 0;

    /// <inheritdoc cref="MarcaCuenta"/>
    public string MarcaAbreviado => _textosClave?.Asignacion is { TextoAbreviado: { } t, ConceptoAbreviado: { } a }
        && string.Equals(a, _conceptoAbreviado, StringComparison.CurrentCultureIgnoreCase) ? Marca(t) : "";
    public bool HayMarcaAbreviado => MarcaAbreviado.Length > 0;

    private static string Marca(TextoClaveCompra t) => $"por texto clave: «{t.Texto}»";

    /// <summary>
    /// «Asignar por texto clave» bajo la cuenta de gasto, el centro de coste o el abreviado (compras/pantallas 2026-12-23 08:15): sale cuando el
    /// campo tiene valor y no lo ha puesto un texto clave, con proveedor y con la ficha editable; abre «Añadir texto clave» con solo ese campo.
    /// </summary>
    public System.Windows.Input.ICommand AsignarTextoClaveCommand { get; }

    private bool PuedeAsignarTextoClave => AnadirTextoClave is not null && VerEnlaceTextosClave && Editable;
    public bool VerAsignarCuenta => PuedeAsignarTextoClave && _cuentaGasto.Valor is not null && !HayMarcaCuenta;
    public bool VerAsignarCentro => PuedeAsignarTextoClave && _centroCoste.Valor is not null && !HayMarcaCentro;
    public bool VerAsignarAbreviado => PuedeAsignarTextoClave && _conceptoAbreviado.Length > 0 && !HayMarcaAbreviado;

    /// <summary>Texto clave que ha puesto un campo («cuenta», «centro» o «abreviado») y sigue en la ficha, o null.</summary>
    internal TextoClaveCompra? TextoClaveDe(string campo) => campo switch
    {
        "cuenta" when HayMarcaCuenta => _textosClave?.Asignacion.TextoCuenta,
        "centro" when HayMarcaCentro => _textosClave?.Asignacion.TextoCentro,
        "abreviado" when HayMarcaAbreviado => _textosClave?.Asignacion.TextoAbreviado,
        _ => null,
    };

    /// <summary>Cuenta de gasto elegida en la ficha (código y «código · nombre»), o null.</summary>
    internal (string Codigo, string Texto)? CuentaGastoActual => _cuentaGasto.Valor is { } v ? (v, _cuentaGasto.Texto) : null;

    /// <summary>Centro de coste elegido en la ficha, o null.</summary>
    internal (int Id, string Texto)? CentroCosteActual => _centroCoste.Valor is int v ? (v, _centroCoste.Texto) : null;

    /// <summary>Concepto abreviado de la ficha, o null si está vacío.</summary>
    internal string? AbreviadoActual => _conceptoAbreviado.Length > 0 ? _conceptoAbreviado : null;

    private void EscribirCuentaGasto(string? texto)
    {
        var t = (texto ?? "").Trim();
        if (SoloLectura || t == (_cuentaGasto.Valor ?? "")) return;
        if (t.Length == 0) { CuentaGasto = _cuentasGasto[0]; return; }
        if (OpcionCuentaGasto(t) is { } op) { CuentaGasto = op; return; }
        // Código desconocido: el campo vuelve a la cuenta que había y se abre el buscador con lo escrito.
        Avisar(nameof(CodigoCuentaGasto));
        _ = BuscarCuentaGastoAsync(t, diferir: true);
    }

    /// <summary>La cuenta de la lista con ese código exacto o, con punto, la única que coincide al expandirlo.</summary>
    private OpcionFicha<string>? OpcionCuentaGasto(string texto)
    {
        if (_cuentasGasto.FirstOrDefault(c => c.Valor == texto) is { } exacta) return exacta;
        if (!texto.Contains('.')) return null;
        var porPunto = _cuentasGasto.Where(c => c.Valor is { } v && BuscadorCuentas.ExpandirPunto(texto, v.Length) == v).Take(2).ToList();
        return porPunto.Count == 1 ? porPunto[0] : null;
    }

    private bool _buscandoCuenta;

    /// <summary>Abre el buscador y pone la cuenta elegida; la añade a la lista si no estaba (la recién creada, por ejemplo).</summary>
    internal async Task BuscarCuentaGastoAsync(string? texto, bool diferir)
    {
        if (SoloLectura || BuscarCuenta is null || _buscandoCuenta) return;
        // Desde el campo, después de que termine de escribirse el valor (no se abre una ventana dentro del enlace).
        if (diferir) await Task.Yield();
        if (_buscandoCuenta) return;
        _buscandoCuenta = true;
        try
        {
            var elegida = await BuscarCuenta((texto ?? _cuentaGasto.Valor ?? "").Trim());
            if (elegida is null) return;
            var op = _cuentasGasto.FirstOrDefault(c => c.Valor == elegida.Codigo);
            if (op is null)
            {
                op = new OpcionFicha<string>($"{elegida.Codigo} · {elegida.Nombre}", elegida.Codigo);
                _cuentasGasto = [_cuentasGasto[0], .. _cuentasGasto.Skip(1).Append(op).OrderBy(c => c.Valor, StringComparer.Ordinal)];
                Avisar(nameof(CuentasGasto));
            }
            CuentaGasto = op;
            // Sin centro de coste en la factura, el de la cuenta (contabilidad/cuenta-contable 2026-11-06 18:10).
            if (_centroCoste.Valor is null && elegida.IdCentroCostePredeterminado is int cc && CentrosCoste.FirstOrDefault(c => c.Valor == cc) is { } centro)
                CentroCoste = centro;
        }
        finally
        {
            _buscandoCuenta = false;
        }
    }
    public OpcionFicha<int?> CentroCoste { get => _centroCoste; set { if (value is not null) Cambiar(ref _centroCoste, value, "centro"); } }
    /// <summary>
    /// La factura a la que rectifica: la rectificativa hereda su tipo de factura (compras/factura-compra/tipo-de-operacion 2026-12-09), si el operador
    /// no ha elegido otro a mano.
    /// </summary>
    public OpcionFicha<int?> Rectifica
    {
        get => _rectifica;
        set
        {
            if (value is null || !Cambiar(ref _rectifica, value, "rectifica")) return;
            if (value.Valor is { } id && !_manuales.Contains("tipo") && _otras.FirstOrDefault(o => o.IdRegistro == id) is { } original)
            {
                _motivoTipo = "El de la factura a la que rectifica.";
                if (TiposFacturaCompra.EsIntracomunitaria(original.TipoFactura)) _ivaPorError = false;
                FijarTipo(original.TipoFactura, manual: false);
            }
        }
    }
    /// <summary>Formas de pago del catálogo (organizacion/formas-pago); la elegida pasa a ser la del proveedor al guardar.</summary>
    public IReadOnlyList<OpcionFicha<byte?>> FormasPago { get; }
    public OpcionFicha<byte?> FormaPago { get => _formaPago; set { if (value is not null) Cambiar(ref _formaPago, value, "formaPago"); } }

    /// <summary>Al cambiar de proveedor, su producto por defecto (el de los tipos que no lo fijan).</summary>
    private void ProponerProducto()
    {
        if (_proveedor?.ProductoDefecto is ProductoCompra pd) _producto = pd;
    }

    /// <summary>Sin forma de pago elegida, propone la del proveedor (compras/pantallas 2026-11-06).</summary>
    private void ProponerFormaPago()
    {
        if (_formaPago.Valor is not null || _proveedor?.IdFormaPagoDefecto is not byte fp) return;
        if (FormasPago.FirstOrDefault(x => x.Valor == fp) is { } opcion) { _formaPago = opcion; Avisar(nameof(FormaPago)); }
    }
    public string Notas { get => _notas; set => Cambiar(ref _notas, value ?? "", "notas"); }

    /// <summary>
    /// Concepto de la factura (qué se compra), leído con la plantilla o escrito; se puede tomar del PDF como los demás campos.
    /// Al cambiarlo, el abreviado se recalcula si no se había escrito a mano (compras 2026-11-07).
    /// </summary>
    public string ConceptoFactura
    {
        get => _conceptoFactura;
        set
        {
            var anterior = _conceptoFactura;
            if (!Cambiar(ref _conceptoFactura, (value ?? "").Trim(), "concepto")) return;
            if (FacturaCompra.EsAbreviadoPropuesto(_conceptoAbreviado, anterior))
                ConceptoAbreviado = AbreviadoPropuesto(_conceptoFactura);
        }
    }

    /// <summary>El abreviado por defecto del proveedor, si tiene; si no, el del concepto (propietario 2026-11-07 19:21).</summary>
    private string AbreviadoPropuesto(string? concepto) =>
        _proveedor?.ConceptoAbreviadoDefecto is { Length: > 0 } defecto ? defecto : FacturaCompra.Abreviar(concepto) ?? "";

    /// <summary>Al cambiar de proveedor, su abreviado por defecto si el operador no ha escrito otro.</summary>
    private void ProponerAbreviado()
    {
        if (_manuales.Contains("conceptoabreviado") || _proveedor?.ConceptoAbreviadoDefecto is not { Length: > 0 } defecto || _conceptoAbreviado == defecto) return;
        if (!FacturaCompra.EsAbreviadoPropuesto(_conceptoAbreviado, _conceptoFactura)) return;
        _conceptoAbreviado = defecto;
        Avisar(nameof(ConceptoAbreviado));
    }

    /// <summary>Concepto abreviado (unos 40 caracteres): va en las descripciones de los apuntes.</summary>
    public string ConceptoAbreviado { get => _conceptoAbreviado; set => Cambiar(ref _conceptoAbreviado, (value ?? "").Trim(), "conceptoabreviado"); }

    // ---------- importes ----------

    /// <summary>En importación no hay desglose por tipos: un solo importe (sin IVA deducible en la factura).</summary>
    public string ImporteUnico { get => _importeUnico; set { if (Cambiar(ref _importeUnico, DesgloseVM.Importe(value), "importes")) AlCambiarImportes(); } }

    public bool ConRetencion { get => _conRetencion; set { if (Cambiar(ref _conRetencion, value, "retencion")) { SincronizarTipoRetencion(); AlCambiarImportes(); } } }
    public string PorcentajeRetencion { get => _porcentajeRetencion; set { if (Cambiar(ref _porcentajeRetencion, value ?? "", "retencion")) { SincronizarTipoRetencion(); AlCambiarImportes(); } } }
    public OpcionFicha<ClaseRetencion?> ClaseRetencion { get => _claseRetencion; set { if (value is not null) Cambiar(ref _claseRetencion, value, "retencion"); } }

    /// <summary>
    /// «Sin retención» y los tipos vigentes del catálogo (compras/pantallas 2026-11-06 13:36); un porcentaje que no esté en él
    /// (facturas antiguas o leídas así del PDF) se muestra igualmente.
    /// </summary>
    public IReadOnlyList<OpcionFicha<TipoRetencionCompra?>> TiposRetencion => _tiposRetencion;

    /// <summary>Elegir un tipo rellena el porcentaje y la clase de la retención.</summary>
    public OpcionFicha<TipoRetencionCompra?> TipoRetencion
    {
        get => _tipoRetencion;
        set
        {
            if (value is null || !Cambiar(ref _tipoRetencion, value, "retencion")) return;
            var t = value.Valor;
            _conRetencion = t is not null;
            if (t is not null)
            {
                _porcentajeRetencion = t.Porcentaje.ToString("0.##", Formatos.Cultura);
                _claseRetencion = ClasesRetencion.First(c => c.Valor == t.Clase);
            }
            Avisar(nameof(ConRetencion), nameof(PorcentajeRetencion), nameof(ClaseRetencion));
            AlCambiarImportes();
        }
    }

    private static string TextoRetencionOpcion(TipoRetencionCompra t) => $"{t.Porcentaje.ToString("0.##", Formatos.Cultura)} % · {t.Descripcion}";

    private IReadOnlyList<OpcionFicha<TipoRetencionCompra?>> OpcionesRetencion()
    {
        var l = new List<OpcionFicha<TipoRetencionCompra?>> { new("Sin retención", null) };
        l.AddRange(_tiposRetencionCatalogo.Select(t => new OpcionFicha<TipoRetencionCompra?>(TextoRetencionOpcion(t), t)));
        if (_conRetencion && Texto.LeerDecimal(_porcentajeRetencion) is { } p && Coincidente(l, p) is null)
        {
            var clase = _claseRetencion.Valor ?? Facturas.ClaseRetencion.Profesionales;
            var otro = new TipoRetencionCompra(p, clase == Facturas.ClaseRetencion.Arrendamientos ? "Arrendamientos (no está en la tabla)" : "no está en la tabla", clase);
            l.Add(new(TextoRetencionOpcion(otro), otro));
        }
        return l;
    }

    private OpcionFicha<TipoRetencionCompra?>? Coincidente(IEnumerable<OpcionFicha<TipoRetencionCompra?>> opciones, decimal porcentaje)
    {
        var mismo = opciones.Where(o => o.Valor is { } t && t.Porcentaje == porcentaje).ToList();
        return mismo.FirstOrDefault(o => o.Valor!.Clase == _claseRetencion.Valor) ?? mismo.FirstOrDefault();
    }

    private OpcionFicha<TipoRetencionCompra?> OpcionRetencionActual() =>
        _conRetencion && Texto.LeerDecimal(_porcentajeRetencion) is { } p ? Coincidente(_tiposRetencion, p) ?? _tiposRetencion[0] : _tiposRetencion[0];

    /// <summary>Tras cambiar la retención por otra vía (volver a reconocer), el desplegable refleja el porcentaje.</summary>
    private void SincronizarTipoRetencion()
    {
        _tiposRetencion = OpcionesRetencion();
        _tipoRetencion = OpcionRetencionActual();
        Avisar(nameof(TiposRetencion), nameof(TipoRetencion));
    }
    public string Suplido { get => _suplido; set { if (Cambiar(ref _suplido, DesgloseVM.Importe(value), "suplido")) AlCambiarImportes(); } }
    public string Total { get => _total; set { if (Cambiar(ref _total, DesgloseVM.Importe(value), "importes")) AlCambiarImportes(); } }

    public string Divisa { get => _divisa; set { if (Cambiar(ref _divisa, (value ?? "").Trim().ToUpperInvariant(), "divisa")) Avisar(nameof(EsDivisa), nameof(TextoCambio)); } }
    public bool EsDivisa => !string.Equals(_divisa, "EUR", StringComparison.OrdinalIgnoreCase) && _divisa.Length > 0;
    public string TotalDivisa { get => _totalDivisa; set => Cambiar(ref _totalDivisa, value ?? "", "divisa"); }
    public string TextoCambio => !EsDivisa ? ""
        : Factura.TipoCambioAplicado is { } c && Factura.FechaTipoCambio is { } f ? $"Cambio oficial del BCE del {Formatos.Fecha(f)}: 1 {Factura.Divisa} = {c.ToString("0.######", Formatos.Cultura)} €"
        : "Sin cambio oficial para la fecha de la factura: no se podrá contabilizar sin él.";

    public decimal BaseCalculada => EsImportacion ? Texto.LeerDecimal(_importeUnico) ?? 0m : Desgloses.Sum(d => d.BaseValor ?? 0m);
    public decimal CuotaCalculada => EsImportacion ? 0m : Desgloses.Sum(d => d.CuotaValor ?? 0m);

    /// <summary>Retención = base × % redondeada a céntimos (alejándose de cero).</summary>
    public decimal RetencionCalculada => _conRetencion && Texto.LeerDecimal(_porcentajeRetencion) is { } p
        ? Math.Round(BaseCalculada * p / 100m, 2, MidpointRounding.AwayFromZero) : 0m;

    /// <summary>Total = base + IVA (+ IVA del DUA y aranceles en un despacho de aduanas) − retención + suplido.</summary>
    public decimal TotalCalculado => BaseCalculada + CuotaCalculada + ImportesDua - RetencionCalculada + (Texto.LeerDecimal(_suplido) ?? 0m);
    public string TextoBase => Formatos.Importe(BaseCalculada);
    public string TextoCuota => Formatos.Importe(CuotaCalculada);
    public string TextoRetencion => RetencionCalculada == 0 ? "" : "−" + Formatos.Importe(RetencionCalculada);
    public string TextoTotalCalculado => Formatos.Importe(TotalCalculado);

    /// <summary>Diferencia entre el total del PDF y el calculado; vacío si cuadra o falta el total.</summary>
    public string? Descuadre => Texto.LeerDecimal(_total) is { } t && t != TotalCalculado
        ? $"No cuadra: el total del PDF es {Formatos.Importe(t)} y la suma da {Formatos.Importe(TotalCalculado)} (diferencia {Formatos.Importe(t - TotalCalculado)})."
        : null;

    private void AlCambiarImportes()
    {
        Avisar(nameof(TextoBase), nameof(TextoCuota), nameof(TextoRetencion), nameof(TextoTotalCalculado), nameof(Descuadre),
            nameof(Avisos), nameof(HayAvisos));
        if (!_cargando) { Marcar("importes"); ProponerActivo(); }
    }

    // ---------- confianza ----------

    public MarcaConfianza ConfianzaNif => Marca("nif", "nif", _confianza.Nif, "el NIF", _confianza.EsPlantilla("nif"));
    public MarcaConfianza ConfianzaNumero => Marca("numero", "numero", _confianza.Numero, "el número", _confianza.EsPlantilla("numero"));
    public MarcaConfianza ConfianzaFecha => Marca("fecha", "fecha", _confianza.Fecha, "la fecha", _confianza.EsPlantilla("fecha"));
    public MarcaConfianza ConfianzaImportes => Marca("importes", "total", _confianza.Importes, "los importes", _confianza.EsPlantilla("total") && _confianza.Importes == 1m);

    /// <summary>
    /// «Manual» si el operador lo ha cambiado; «100 % · confirmado» si lo ha confirmado con un clic en el visor (compras/pantallas
    /// 2026-12-06); si no, la confianza del reconocimiento.
    /// </summary>
    private MarcaConfianza Marca(string clave, string campoVisor, decimal? confianza, string campo, bool plantilla) =>
        _manuales.Contains(clave) ? MarcaConfianza.Manual
        : _elegidos.ContainsKey(campoVisor) ? MarcaConfianza.Confirmada(campo)
        : MarcaConfianza.De(confianza, campo, AvisosReconocimiento, plantilla);

    /// <summary>Avisos del reconocimiento y lo que falta para que la factura esté lista.</summary>
    public IReadOnlyList<string> Avisos
    {
        get
        {
            var l = new List<string>(AvisosReconocimiento);
            var f = Construir();
            var falta = f.Pendiente();
            if (falta.Count > 0) l.Insert(0, "Falta " + string.Join(", ", falta) + ".");
            // Por qué sale «!» (Por revisar) en la lista aunque no falte nada (compras/pantallas 2026-12-06).
            else if (!f.Contabilizada && f.RequiereRevision) l.Insert(0, TextoPorRevisar(_confianza));
            if (Factura.Duplicada) l.Add("El ERP la marcó como duplicada de otra factura.");
            // Avisos que no bloquean (incidencias con la gestoría): operación frente al NIF, retención habitual y abono sin original.
            // Posibles duplicadas (compras/factura-compra 2026-12-12): mismo número del proveedor, o misma fecha y total; solo antes de contabilizarla.
            if (!SoloLectura && !Factura.Contabilizada) l.InsertRange(0, ValidacionesCompra.Duplicadas(f, _paraDuplicados).Select(ValidacionesCompra.TextoDuplicada));
            if (!SoloLectura) l.AddRange(ValidacionesCompra.Avisos(f, _otras, _proveedor?.ZonaFiscal));
            if (!SoloLectura) l.AddRange(AvisosCuota());
            // Cuenta de gasto de un activo con otro centro en la factura: solo al cambiar la cuenta en la ficha, sin bloquear.
            if (!SoloLectura && _manuales.Contains("gasto") && PropuestaActivo().Aviso is { } avisoActivo) l.Add(avisoActivo);
            return l;
        }
    }

    public bool HayAvisos => Avisos.Count > 0;

    /// <summary>Motivo de «Por revisar» de una factura a la que no le falta nada, y cómo se quita.</summary>
    internal static string TextoPorRevisar(ConfianzaCampos c)
    {
        var motivos = c.MotivosRevision();
        var porque = motivos.Count > 0 ? string.Join("; ", motivos)
            : c.Avisos.Count > 0 ? "el reconocimiento ha dejado los avisos de abajo"
            : "el reconocimiento la dejó pendiente de revisar";
        return $"Por revisar (la «!» de la lista): {porque}. Comprueba los campos con el PDF y pulsa Guardar o «Dar por revisada» para quitarla.";
    }

    public string Resumen => Factura.ExportadaAqui
            ? (SoloLectura ? $"Exportada (asiento {Factura.IdAsientoContable}): solo se consulta." : $"Exportada (asiento {Factura.IdAsientoContable}): «Guardar» guarda las notas, la forma de pago y la factura que rectifica, y actualiza el asiento en su sitio con el número, qué se compra, el abreviado, la cuenta del mismo grupo o el centro de la misma actividad; lo que tiene efectos fiscales pide «Guardar y re-exportar».")
        : Factura.Contabilizada ? (SoloLectura ? "Contabilizada en el ERP: solo se consulta."
            : "Contabilizada en el ERP: si cambias algo del asiento, «Guardar y re-exportar» hace un contra-asiento del suyo y un asiento nuevo.")
        : _confianza.Global is { } g ? $"Reconocida con confianza {Math.Round(g * 100m):0} %{(_confianza.Fuente == "ocr" ? " (con OCR)" : "")}." : "Sin datos del reconocimiento.";

    // ---------- cambios ----------

    private bool Cambiar<T>(ref T campo, T valor, string clave, [System.Runtime.CompilerServices.CallerMemberName] string? propiedad = null)
    {
        if (SoloLectura && !_cargando) return false;
        if (!Fijar(ref campo, valor, propiedad)) return false;
        if (!_cargando) Marcar(clave);
        return true;
    }

    private void Marcar(string clave)
    {
        _manuales.Add(clave);
        TieneCambios = true;
        Avisar(nameof(ConfianzaNif), nameof(ConfianzaNumero), nameof(ConfianzaFecha), nameof(ConfianzaImportes), nameof(Avisos), nameof(HayAvisos));
    }

    /// <summary>Añade un tipo de IVA vacío al desglose.</summary>
    internal void AnadirTipo()
    {
        if (SoloLectura) return;
        Desgloses.Add(NuevoDesglose(TipoGeneral));
        AlCambiarImportes();
    }

    internal void QuitarTipo(DesgloseVM d)
    {
        if (SoloLectura || Desgloses.Count <= 1) return;
        Desgloses.Remove(d);
        AlCambiarImportes();
    }

    /// <summary>
    /// Vuelca lo leído de nuevo del PDF («Volver a reconocer») sobre la ficha, como cambios sin guardar: el número, la
    /// fecha, el NIF, los importes y el concepto; la cuenta de gasto, el centro y el abreviado si los pone un texto clave del proveedor y, si no,
    /// la cuenta y el centro solo si la ficha no los tiene (compras/pantallas 2026-12-22). No toca las notas.
    /// </summary>
    internal void AplicarLectura(FacturaCompra leida)
    {
        if (SoloLectura) return;
        // Lo leído de nuevo no es manual: la confianza pasa a ser la de esta lectura y queda como cambio sin guardar.
        _cargando = true;
        try
        {
            _nifLeido = leida.NifProveedor;
            if (!string.IsNullOrWhiteSpace(leida.NombreProveedorAeat)) _razonAeat = leida.NombreProveedorAeat.Trim();
            Nif = leida.NifProveedor ?? "";
            // Un proveedor con otro NIF (p. ej. el de una carpeta parecida) deja paso al del NIF leído, o a ninguno para darlo de alta
            // (compras/pantallas 2026-12-12). Con el mismo NIF, el setter no cambia nada y se queda el que había.
            if (ProveedorConOtroNif)
            {
                _proveedor = BuscarPorNif(_nif);
                _cuentaProveedorNueva = null;
                Avisar(nameof(NombreProveedor), nameof(HayProveedor), nameof(PuedeDarDeAltaProveedor), nameof(IdTerceroProveedor), nameof(Cuenta), nameof(PuedeEditarNombreComercial), nameof(MarcaVies), nameof(AyudaVies), nameof(PreguntarClase), nameof(ZonaProveedor), nameof(PuedeCambiarZona), nameof(SinZonaProveedor));
                ProponerProducto();
                ProponerTipo();
            }
            Numero = leida.NumeroFactura;
            Fecha = leida.Fecha is { } f ? Formatos.Fecha(f) : "";
            Total = leida.ImporteTotal is { } t ? Formatos.Importe(t) : "";
            Desgloses.Clear();
            foreach (var d in leida.Desgloses) Desgloses.Add(NuevoDesglose(d.TipoIva, d.BaseImponible, d.CuotaIva));
            if (Desgloses.Count == 0) Desgloses.Add(NuevoDesglose(TipoDeducido(leida), leida.BaseImponible, leida.CuotaIva));
            // El reconocimiento pasa la parte sin IVA de un despacho al DUA; aquí vuelve a ser un tramo al 0 % y, al final, la ficha la pasa
            // a su DUA si es un despacho con el DUA vacío (PasarTramosSinIvaAlDua). Así no se pierde ni se cuenta dos veces.
            if (leida.TipoFactura == TipoFacturaCompra.DespachoAduanas && (leida.CuotaImportacion ?? 0m) is var cuotaLeida and not 0m)
                Desgloses.Add(NuevoDesglose(0m, cuotaLeida, 0m));
            if (SinCuotaPropia && !EsImportacion) foreach (var d in Desgloses) d.PasarAAutoliquidar(TipoGeneral);
            ImporteUnico = leida.BaseImponible is { } b ? Formatos.Importe(b) : "";
            ConRetencion = (leida.ImporteRetencion ?? 0m) != 0m;
            if (leida.PorcentajeRetencion is { } p && p != 0) PorcentajeRetencion = p.ToString("0.##", Formatos.Cultura);
            // El concepto leído sustituye al anterior; si la lectura no lo trae, se deja el que había (suele escribirse a mano).
            if (!string.IsNullOrWhiteSpace(leida.ConceptoFactura))
            {
                _conceptoFactura = leida.ConceptoFactura.Trim();
                _conceptoAbreviado = leida.ConceptoAbreviado is { Length: > 0 } ab ? ab.Trim() : AbreviadoPropuesto(_conceptoFactura);
            }
            else if (_conceptoAbreviado.Length == 0 && leida.ConceptoAbreviado is { Length: > 0 } defecto)
                _conceptoAbreviado = defecto.Trim();
            // Un texto clave del proveedor que coincide manda sobre lo que tenga la ficha (compras/pantallas 2026-12-22).
            if (leida.AbreviadoPorTextoClave && leida.ConceptoAbreviado is { Length: > 0 } porClave)
                _conceptoAbreviado = porClave.Trim();
            // La cuenta de gasto de la lectura entra si la puso un texto clave del proveedor o si la ficha no tiene (o tiene la genérica
            // 6000000); entonces, la del proveedor por defecto. Lo mismo el centro de coste. Sin texto clave, una imputación ya elegida no se toca.
            if ((leida.CuentaPorTextoClave || _cuentaGasto.Valor is null || _cuentaGasto.Valor == CuentaGastoGenerica) && leida.CuentaGasto is { Length: > 0 } cg && cg != _cuentaGasto.Valor)
            {
                var op = _cuentasGasto.FirstOrDefault(c => c.Valor == cg);
                if (op is null)
                {
                    op = new OpcionFicha<string>($"{cg} · (no está en el plan del ejercicio)", cg);
                    _cuentasGasto = [_cuentasGasto[0], .. _cuentasGasto.Skip(1).Append(op).OrderBy(c => c.Valor, StringComparer.Ordinal)];
                }
                _cuentaGasto = op;
            }
            if ((leida.CentroPorTextoClave || _centroCoste.Valor is null) && leida.IdCentroCoste is int cc && CentrosCoste.FirstOrDefault(c => c.Valor == cc) is { } centro)
                _centroCoste = centro;
        }
        finally { _cargando = false; }
        Avisar(nameof(CuentasGasto), nameof(CuentaGasto), nameof(CodigoCuentaGasto), nameof(NombreCuentaGasto), nameof(CentroCoste));
        Avisar(nameof(ConceptoFactura), nameof(ConceptoAbreviado), nameof(AvisoProveedor), nameof(RazonSocialAeat));
        SincronizarTipoRetencion();
        ProponerFormaPago();
        if (!string.IsNullOrWhiteSpace(leida.Log))
        {
            _confianza = ConfianzaCampos.DesdeLog(leida.Log);
            // Al guardar, la factura se queda con esta lectura: si no, al volver a abrirla se veía la confianza de la primera.
            _lectura = (leida.Confianza, leida.Fuente, leida.Log, leida.RequiereRevision);
        }
        _manuales.Clear();
        _elegidos.Clear();
        TieneCambios = true;
        Avisar(nameof(TextoBase), nameof(TextoCuota), nameof(TextoRetencion), nameof(TextoTotalCalculado), nameof(Descuadre));
        Avisar(nameof(ConfianzaNif), nameof(ConfianzaNumero), nameof(ConfianzaFecha), nameof(ConfianzaImportes), nameof(Avisos), nameof(HayAvisos), nameof(Resumen));
        AvisarTipo();
        PasarTramosSinIvaAlDua(leida.NumeroDua);
    }

    /// <summary>
    /// El operador ha elegido en el visor dónde está el valor de un campo (nif, numero, fecha o total): al guardar, la
    /// plantilla aprende de ese sitio y no de otro donde el valor también aparezca (compras/pantallas 2026-11-06 12:10).
    /// </summary>
    internal void Elegir(string campo, Compras.Reconocimiento.PuntoDocumento punto)
    {
        if (SoloLectura || !Compras.Reconocimiento.PlantillasReconocimiento.Campos.Contains(campo)) return;
        _elegidos[campo] = punto;
        TieneCambios = true;
        Avisar(nameof(Elegidos), nameof(ConfianzaNif), nameof(ConfianzaNumero), nameof(ConfianzaFecha), nameof(ConfianzaImportes));
    }

    /// <summary>Dónde eligió el operador cada campo en el visor (se pasa al guardar).</summary>
    public IReadOnlyDictionary<string, Compras.Reconocimiento.PuntoDocumento> Elegidos => _elegidos;

    private IReadOnlyDictionary<string, Compras.Reconocimiento.PuntoDocumento> _puntosPlantilla = new Dictionary<string, Compras.Reconocimiento.PuntoDocumento>();

    /// <summary>Dónde leen las plantillas del proveedor cada campo: el visor marca en verde esa aparición (compras/pantallas 2026-11-07).</summary>
    public IReadOnlyDictionary<string, Compras.Reconocimiento.PuntoDocumento> PuntosPlantilla
    {
        get => _puntosPlantilla;
        internal set { _puntosPlantilla = value; Avisar(nameof(PuntosPlantilla), nameof(PuntosUsados)); }
    }

    /// <summary>La aparición usada de cada campo: la elegida en el visor y, si no, la de la plantilla.</summary>
    public IReadOnlyDictionary<string, Compras.Reconocimiento.PuntoDocumento> PuntosUsados
    {
        get
        {
            var d = new Dictionary<string, Compras.Reconocimiento.PuntoDocumento>(_puntosPlantilla, StringComparer.Ordinal);
            foreach (var (k, v) in _elegidos) d[k] = v;
            return d;
        }
    }

    /// <summary>La factura con lo que hay en la ficha (sin guardar).</summary>
    internal FacturaCompra Construir()
    {
        var o = Factura;
        var f = new FacturaCompra
        {
            IdRegistro = o.IdRegistro, Ejercicio = o.Ejercicio, RutaPdf = o.RutaPdf, Md5 = o.Md5, Carpeta = o.Carpeta,
            IdProveedor = _proveedor?.IdProveedor ?? (_nif.Length == 0 ? o.IdProveedor : null),
            CuentaContableProveedor = _cuentaProveedorNueva is not null && _proveedor?.IdProveedor is not null ? _cuentaProveedorNueva
                : _proveedor is not null && _proveedor.IdProveedor == o.IdProveedor ? o.CuentaContableProveedor : null,
            NifProveedor = _nif.Length == 0 ? null : _nif,
            NombreProveedorAeat = _razonAeat ?? o.NombreProveedorAeat,
            NumeroFactura = new string(_numero.Where(char.IsAsciiLetterOrDigit).ToArray()),
            Fecha = Texto.LeerFechaHora(_fecha),
            Concepto = o.Concepto, OrigenDocumento = o.OrigenDocumento,
            ConceptoFactura = _conceptoFactura.Length == 0 ? null : _conceptoFactura,
            ConceptoAbreviado = _conceptoAbreviado.Length == 0 ? null : _conceptoAbreviado,
            TipoFactura = _tipo, Producto = _producto, IvaCobradoPorError = _ivaPorError && EsIntracomunitaria, LlevaNuestroNif = !EsTicket || _llevaNif,
            EsActivo = _esActivo, IdActivo = _idActivo,
            NumeroDua = EsDespacho && _numeroDua.Length > 0 ? _numeroDua : null,
            BaseImportacion = EsDespacho ? Texto.LeerDecimal(_baseDua) : null, CuotaImportacion = EsDespacho ? Texto.LeerDecimal(_cuotaDua) : null,
            Aranceles = EsDespacho ? Texto.LeerDecimal(_aranceles) : null,
            CuentaAranceles = EsDespacho ? o.CuentaAranceles ?? FacturaCompra.CuentaArancelesPorDefecto : null,
            BaseImponible = BaseCalculada, CuotaIva = CuotaCalculada, ImporteTotal = Texto.LeerDecimal(_total),
            PorcentajeRetencion = _conRetencion ? Texto.LeerDecimal(_porcentajeRetencion) : null,
            ImporteRetencion = _conRetencion ? RetencionCalculada : null,
            ClaseRetencion = _conRetencion ? _claseRetencion.Valor : null,
            Suplido = Texto.LeerDecimal(_suplido),
            Divisa = _divisa.Length == 0 ? "EUR" : _divisa,
            ImporteTotalDivisa = EsDivisa ? Texto.LeerDecimal(_totalDivisa) : null,
            TipoCambioAplicado = EsDivisa ? o.TipoCambioAplicado : null,
            FechaTipoCambio = EsDivisa ? o.FechaTipoCambio : null,
            IdRegistroFacturaRectificada = _rectifica.Valor,
            CuentaGasto = _cuentaGasto.Valor, IdCentroCoste = _centroCoste.Valor,
            IdFormaPago = _formaPago.Valor, CuentaFormaPago = o.CuentaFormaPago,
            Notas = _notas.Length == 0 ? null : _notas,
            Confianza = _lectura?.Confianza ?? o.Confianza, RequiereRevision = _lectura?.RequiereRevision ?? o.RequiereRevision,
            Fuente = _lectura?.Fuente ?? o.Fuente, Log = _lectura?.Log ?? o.Log,
            FechaHoraRegistro = o.FechaHoraRegistro, Version = o.Version, Contabilizada = o.Contabilizada, Duplicada = o.Duplicada
        };
        // Operación, producto e ISP salen del tipo (en un solo sitio, compras/factura-compra/tipo-de-operacion).
        f.AplicarTipo(_proveedor?.ProductoDefecto ?? _producto);
        if (f.Concepto.Length == 0 || o.NumeroFactura.Length > 0 && f.Concepto.EndsWith(o.NumeroFactura, StringComparison.Ordinal))
            f.Concepto = $"{(_proveedor?.Nombre ?? o.Carpeta)} Fact: {f.NumeroFactura}".Trim();
        if (!EsImportacion)
        {
            short orden = 1;
            foreach (var d in Desgloses.Where(d => d.BaseValor is not null || d.CuotaValor is not null).OrderBy(d => d.TipoValor ?? 0m))
                f.Desgloses.Add(new DesgloseFacturaCompra(orden++, d.TipoValor ?? 0m, d.BaseValor ?? 0m, d.CuotaValor ?? 0m));
        }
        else if (f.BaseImponible is { } b && b != 0) f.Desgloses.Add(new DesgloseFacturaCompra(1, 0m, b, 0m));
        return f;
    }

    /// <summary>Tras guardar: la ficha pasa a la versión guardada y deja de tener cambios.</summary>
    internal void Guardada(FacturaCompra guardada)
    {
        Factura = guardada;
        TieneCambios = false;
        _base = Construir();
        _elegidos.Clear();
        Avisar(nameof(Cuenta), nameof(Resumen), nameof(Avisos), nameof(HayAvisos));
    }

    /// <summary>
    /// Tipo de una factura sin desglose: el del catálogo cuya cuota (base × tipo) es la leída, con margen de
    /// <see cref="MargenCuota"/>; si no encaja ninguno, el general, y el aviso de Avisos pide revisarlo. Nunca un tipo calculado
    /// dividiendo la cuota entre la base, que puede no existir (revision-incidencias 2026-12-09: Telefónica salía al 17 %).
    /// </summary>
    private decimal? TipoDeducido(FacturaCompra f)
    {
        if (f.BaseImponible is { } b && b != 0 && f.CuotaIva is { } c)
            foreach (var t in TiposCatalogo)
                if (CuotaEncaja(b, t, c)) return t;
        return TipoGeneral;
    }

    /// <summary>Tipos de IVA que se pueden proponer: los del ejercicio (o 21, 10, 4) y el 0 %, de mayor a menor.</summary>
    private IReadOnlyList<decimal> TiposCatalogo =>
        (_tiposIva.Count > 0 ? _tiposIva : [21m, 10m, 4m]).Append(0m).Distinct().OrderByDescending(t => t).ToList();

    /// <summary>Diferencia admitida entre la cuota leída y la calculada (redondeos por línea de la factura).</summary>
    internal const decimal MargenCuota = 0.05m;

    internal static bool CuotaEncaja(decimal @base, decimal tipo, decimal cuota) =>
        Math.Abs(Math.Round(@base * tipo / 100m, 2, MidpointRounding.AwayFromZero) - cuota) <= MargenCuota;

    /// <summary>
    /// Tramos cuya cuota no sale de su base y su tipo (revision-incidencias 2026-12-09): suele ser una parte exenta o fuera de base
    /// imponible sumada a la base, que va en un tramo aparte al 0 %. Sin autoliquidación, que no lleva cuota.
    /// </summary>
    private IEnumerable<string> AvisosCuota()
    {
        if (Autoliquida) yield break;
        foreach (var d in Desgloses)
            if (d.BaseValor is { } b && d.CuotaValor is { } c && d.TipoValor is { } t && !CuotaEncaja(b, t, c))
                yield return $"El IVA de {Formatos.Importe(c)} no es el {t.ToString("0.##", Formatos.Cultura)} % de la base de {Formatos.Importe(b)}: " +
                    "revisa el tipo y la base del desglose. Si la factura tiene una parte exenta o fuera de base imponible, ponla en un tramo aparte al 0 %.";
    }
}

/// <summary>Lectura de los textos de la ficha (formato español: 1.234,56 y dd/mm/aaaa).</summary>
internal static class Texto
{
    public static decimal? LeerDecimal(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Replace("€", "").Replace("%", "").Trim();
        return Formatos.LeerImporte(t, out var v) ? v
            : decimal.TryParse(t, NumberStyles.Number, Formatos.Cultura, out v) ? v : null;
    }

    public static DateTime? LeerFechaHora(string? texto) => Formatos.FechaONula(texto);
}

/// <summary>Botón de tipo de factura de la ficha: el tipo, su texto corto, su ayuda y si es el elegido.</summary>
public sealed record BotonTipoFactura(TipoFacturaCompra Tipo, string Texto, string Ayuda, bool Elegido);

/// <summary>Opción del desplegable de zona fiscal de la ficha de compra.</summary>
public sealed record OpcionZonaFiscal(Nucleo.Identificacion.ZonaFiscal Valor, string Texto);
