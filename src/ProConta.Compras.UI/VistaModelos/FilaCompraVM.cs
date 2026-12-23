using System.IO;
using ProConta.Compras.Facturas;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>Fila de la lista de facturas recibidas.</summary>
public sealed class FilaCompraVM(FilaFacturaCompra datos) : ModeloVista
{
    private FilaFacturaCompra _datos = datos;
    private bool _pdfExiste = File.Exists(datos.RutaPdf);

    public FilaFacturaCompra Datos
    {
        get => _datos;
        set
        {
            _datos = value;
            _pdfExiste = File.Exists(value.RutaPdf);
            Avisar(string.Empty);
        }
    }

    public int IdRegistro => _datos.IdRegistro;
    public string Fichero => _datos.NombreFichero;
    public string Carpeta => _datos.Carpeta;
    public string Proveedor => _datos.Proveedor.Length > 0 ? _datos.Proveedor : _datos.Carpeta;
    public string Nif => _datos.Nif ?? "";
    public string Numero => _datos.NumeroFactura;
    public string Fecha => _datos.Fecha is { } f ? Formatos.Fecha(f) : "";
    public DateTime? FechaOrden => _datos.Fecha;
    public decimal BaseOrden => _datos.BaseImponible ?? 0m;
    public decimal TotalOrden => _datos.ImporteTotal ?? 0m;
    public string Base => _datos.BaseImponible is { } b ? Formatos.Importe(b) : "";
    public string Total => _datos.ImporteTotal is { } t ? Formatos.Importe(t) : "";
    public string Asiento => _datos.Asiento is { } a ? a.ToString(Formatos.Cultura) : _datos.Contabilizada ? "Sí" : "";
    public bool PdfExiste => _pdfExiste;

    // Columnas «Cuenta de gasto», «Centro de coste» y «Abreviado» (compras/pantallas 2026-12-12 13:26): los nombres los pone la lista.
    /// <summary>Nombre de una subcuenta del ejercicio, para la ayuda de la columna «Cuenta de gasto».</summary>
    internal Func<string, string?>? NombreCuenta { get; set; }
    /// <summary>«Código · Nombre» de un centro de coste, para la columna «Centro de coste».</summary>
    internal Func<int, string?>? TextoCentro { get; set; }
    public string CuentaGasto => _datos.CuentaGasto ?? "";
    public string NombreCuentaGasto => _datos.CuentaGasto is { Length: > 0 } c ? NombreCuenta?.Invoke(c) ?? "" : "";
    public string CentroCoste => _datos.IdCentroCoste is { } id ? TextoCentro?.Invoke(id) ?? id.ToString(Formatos.Cultura) : "";
    public string Abreviado => _datos.ConceptoAbreviado ?? "";

    private IReadOnlyList<PosibleDuplicada> _duplicadas = [];

    /// <summary>Sus posibles duplicadas con lo grabado (compras/factura-compra 2026-12-12): las pone la lista al cargar o guardar.</summary>
    public IReadOnlyList<PosibleDuplicada> Duplicadas
    {
        get => _duplicadas;
        set
        {
            _duplicadas = value;
            Avisar(nameof(Duplicadas), nameof(Estado), nameof(Marca), nameof(MotivoEstado));
        }
    }

    /// <summary>
    /// Tiene posibles duplicadas, también si ya está contabilizada: lo usa el filtro «Posibles duplicadas» de las contabilizadas
    /// (compras/factura-compra 2026-12-16).
    /// </summary>
    public bool EsPosibleDuplicada => _duplicadas.Count > 0;

    private string TextoDuplicadas => string.Join(" ", _duplicadas.Select(ValidacionesCompra.TextoDuplicada)) +
        " Clic derecho › «Ver posibles duplicadas» las pone juntas; «Es una factura duplicada, anular asiento» o «Es correcta. Suprimir aviso» lo resuelven.";

    /// <summary>Situación de la factura para la columna de estado y los filtros rápidos.</summary>
    public string Estado => !_pdfExiste ? "PDF no encontrado"
        : _datos.Contabilizada ? "Contabilizada"
        : _datos.Duplicada ? "Eliminada"
        : _duplicadas.Count > 0 ? "Posible duplicada"
        : _datos.Vacia ? "Sin rellenar"
        : _datos.Lista && !_datos.RequiereRevision ? "Lista"
        : "Por revisar";

    /// <summary>
    /// Ayuda de la marca y de la columna Estado (compras/pantallas 2026-12-06): en «Por revisar», qué falta o por qué el
    /// reconocimiento la dejó para revisar; el detalle está en los avisos de la ficha.
    /// </summary>
    public string MotivoEstado => Estado switch
    {
        "Por revisar" when _datos.Pendiente() is { Count: > 0 } falta => $"Por revisar: falta {string.Join(", ", falta)}. Ábrela y complétala.",
        "Por revisar" => "Por revisar: el reconocimiento no está seguro de lo leído" +
            (_datos.Confianza is { } c ? $" (confianza {Math.Round(c * 100m):0} %{(_datos.ConfianzaMinima is { } m ? $", campo más bajo {Math.Round(m * 100m):0} %" : "")})" : "") +
            ". Ábrela: el primer aviso de la ficha dice el motivo. Se quita al guardarla o con «Dar por revisada».",
        "Lista" => "Lista para exportar: tiene proveedor, número, fecha e importes que cuadran.",
        "Contabilizada" when _duplicadas.Count > 0 => "Contabilizada, pero puede estar duplicada. " + TextoDuplicadas,
        "Contabilizada" => "Contabilizada: tiene su asiento.",
        "Posible duplicada" => TextoDuplicadas,
        "Sin rellenar" => "Sin rellenar: no se ha leído nada del PDF todavía.",
        "PDF no encontrado" => "No encuentro el PDF en la ruta guardada.",
        "Eliminada" => "Eliminada: no se contabiliza ni cuenta en avisos. Si tenía asiento, se anuló (con contra-asiento si era de un trimestre cerrado) y se queda como constancia en el libro de recibidas.",
        _ => Estado
    };

    /// <summary>Marca corta de la columna de estado (✓ lista, ! por revisar o posible duplicada, ○ sin rellenar, × sin PDF).</summary>
    public string Marca => Estado switch
    {
        // Una contabilizada con posibles duplicadas lleva la «!» con su motivo (compras/factura-compra 2026-12-16).
        "Contabilizada" when _duplicadas.Count > 0 => "!",
        "Lista" or "Contabilizada" => "✓",
        "Por revisar" or "Posible duplicada" => "!",
        "Sin rellenar" => "○",
        "PDF no encontrado" => "×",
        _ => "·"
    };

    public string Confianza => _datos.Confianza is { } c ? $"{Math.Round(c * 100m):0} %" : "";

    /// <summary>
    /// Columna «Mín. %»: la confianza más baja de NIF, número, fecha e importes, para revisar primero las peores. Una
    /// factura ya guardada desde la pantalla sale «Revisada» (salvo que una lectura nueva, al separarla, la deje pendiente); sin reconocimiento (del ERP o a mano), vacía.
    /// </summary>
    public string Minimo => Revisada ? "Revisada" : _datos.ConfianzaMinima is { } c ? $"{Math.Round(c * 100m):0} %" : "";

    private bool Revisada => _datos.Version > 0 && !_datos.RequiereRevision;

    /// <summary>Orden de «Mín. %»: de la más baja a la más alta, luego las revisadas y al final las que no tienen reconocimiento.</summary>
    public decimal MinimoOrden => Revisada ? 2m : _datos.ConfianzaMinima ?? 3m;

    /// <summary>Búsqueda libre; con «f+» solo en la ruta del fichero.</summary>
    public bool Contiene(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return true;
        var t = texto.Trim();
        if (t.StartsWith("f+", StringComparison.OrdinalIgnoreCase))
        {
            var resto = t[2..].Trim();
            return resto.Length > 0 && _datos.RutaPdf.Contains(resto, StringComparison.OrdinalIgnoreCase);
        }
        // El número de registro, entero (lo citan los avisos de posibles duplicadas).
        if (t == _datos.IdRegistro.ToString(System.Globalization.CultureInfo.InvariantCulture)) return true;
        return new[] { _datos.NombreFichero, _datos.NumeroFactura, _datos.Nif, Proveedor, _datos.Carpeta }
            .Any(x => x is not null && x.Contains(t, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Refresca la existencia del PDF (al buscar PDF nuevos o actualizar).</summary>
    internal void ComprobarPdf()
    {
        _pdfExiste = File.Exists(_datos.RutaPdf);
        Avisar(nameof(PdfExiste), nameof(Estado), nameof(Marca), nameof(MotivoEstado));
    }
}

/// <summary>Opción de un filtro rápido o de la lista desplegable.</summary>
public sealed record OpcionCompra(string Texto, string Clave, string Ayuda)
{
    public override string ToString() => Texto;
}

/// <summary>Pastilla del asiento de la factura: cabecera y apuntes ya formateados.</summary>
public sealed record AsientoFacturaVM(string Titulo, string? Mensaje, IReadOnlyList<ApunteFacturaVM> Apuntes)
{
    public bool HayApuntes => Apuntes.Count > 0;
    public string TotalDebe => Formatos.Importe(Apuntes.Sum(a => a.DebeValor));
    public string TotalHaber => Formatos.Importe(Apuntes.Sum(a => a.HaberValor));

    public static AsientoFacturaVM De(AsientoFactura a) => new(
        $"Asiento {a.IdAsiento.ToString(Formatos.Cultura)}{(a.Fecha is { } f ? $" · {Formatos.Fecha(f)}" : "")}{(a.Descripcion.Length > 0 ? $" · {a.Descripcion}" : "")}",
        null,
        a.Apuntes.Select(x => new ApunteFacturaVM(x.Cuenta, x.NombreCuenta ?? "", x.Debe, x.Haber, x.Descripcion ?? "")).ToList());

    /// <summary>El asiento que generaría exportar (sin grabar), con lo que habrá que responder o lo que se creará.</summary>
    public static AsientoFacturaVM Propuesta(AsientoFactura? a, string? mensaje) => a is null
        ? new("Propuesta de asiento", mensaje ?? "No hay propuesta.", [])
        : new($"Propuesta de asiento (sin grabar){(a.Fecha is { } f ? $" · {Formatos.Fecha(f)}" : "")}{(a.Descripcion.Length > 0 ? $" · {a.Descripcion}" : "")}",
            mensaje, a.Apuntes.Select(x => new ApunteFacturaVM(x.Cuenta, x.NombreCuenta ?? "", x.Debe, x.Haber, x.Descripcion ?? "")).ToList());
}

/// <summary>Un apunte en la pastilla del asiento.</summary>
public sealed record ApunteFacturaVM(string Cuenta, string NombreCuenta, decimal DebeValor, decimal HaberValor, string Descripcion)
{
    public string Debe => DebeValor == 0m ? "" : Formatos.Importe(DebeValor);
    public string Haber => HaberValor == 0m ? "" : Formatos.Importe(HaberValor);
}
