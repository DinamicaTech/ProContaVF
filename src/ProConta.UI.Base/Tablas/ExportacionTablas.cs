using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.UI.Base.Contenedor;

namespace ProConta.UI.Base.Tablas;

/// <summary>
/// Exportar a Excel cualquier tabla del programa (usabilidad 2026-11-29): la tabla común y los DataGrid simples de procesos y diálogos.
/// <list type="bullet">
/// <item>La tecla de la operativa <see cref="IdOperativa"/> en el catálogo de atajos (F11 por defecto) exporta la tabla con el foco o, si el foco está fuera de una tabla, la única tabla visible
/// de la ventana; con varias, la barra de estado pide hacer clic en la que se quiere exportar.</item>
/// <item>Todas las filas de la vista (lo filtrado, aunque haya filas seleccionadas) con las columnas visibles en su orden.</item>
/// <item>Se guarda en Documentos\ProContaVF\Exportaciones con el título de la pantalla y la fecha y hora, y se abre en Excel.</item>
/// <item>Importes, fechas y porcentajes van como valor (ver <see cref="ExportadorExcel"/>), no como texto.</item>
/// </list>
/// </summary>
public static class ExportacionTablas
{
    /// <summary>Id de la operativa en el catálogo de atajos (plataforma/atajos-de-teclado).</summary>
    public const string IdOperativa = Atajos.OperativasPlataforma.ExportarExcel;

    /// <summary>Texto de la tecla actual del catálogo (F11 por defecto), para menús y tooltips; vacío si el operador le quitó la tecla.</summary>
    public static string TextoTecla => Atajos.CatalogoAtajos.Actual.Tecla(IdOperativa);

    /// <summary>Avisos de exportación para la barra de estado del contenedor (exportada, sin filas, varias tablas…).</summary>
    public static event EventHandler<string>? Aviso;

    /// <summary>Carpeta donde se guardan las exportaciones.</summary>
    public static string Carpeta => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ProContaVF", "Exportaciones");

    private static bool _registrado;

    /// <summary>Engancha la tecla de exportar (F11 por defecto, del catálogo de atajos) en todas las ventanas del programa. Se llama una vez al arrancar.</summary>
    public static void Registrar()
    {
        if (_registrado) return;
        _registrado = true;
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, new KeyEventHandler(TeclaPulsada));
    }

    private static void TeclaPulsada(object sender, KeyEventArgs e)
    {
        if (e.Handled || sender is not Window ventana || !Atajos.CatalogoAtajos.Actual.Coincide(IdOperativa, e)) return;
        if (Atajos.EscuchaAtajos.Capturando(Keyboard.FocusedElement as DependencyObject)) return;
        e.Handled = true;
        var tabla = TablaDestino(ventana, Keyboard.FocusedElement as DependencyObject, out var motivo);
        if (tabla is null) { Avisar(null, motivo!); return; }
        Exportar(tabla);
    }

    /// <summary>
    /// La tabla que exporta F11: la que contiene el foco; si no, la única tabla visible de la ventana. Null con el motivo para el operador.
    /// </summary>
    public static DataGrid? TablaDestino(Window ventana, DependencyObject? foco, out string? motivo)
    {
        motivo = null;
        if (Ascendiente<DataGrid>(foco) is { } conFoco && conFoco.IsVisible) return conFoco;
        var visibles = Descendientes<DataGrid>(ventana).Where(t => t.IsVisible && t.ActualHeight > 0 && Ascendiente<DataGrid>(VisualTreeHelper.GetParent(t)) is null).ToList();
        if (visibles.Count == 1) return visibles[0];
        motivo = visibles.Count == 0
            ? "En esta pantalla no hay ninguna tabla que exportar a Excel."
            : "Hay " + visibles.Count + " tablas en esta pantalla: haz clic en la que quieres exportar y vuelve a pulsar " + (TextoTecla is { Length: > 0 } t ? t : "«Exportar a Excel»") + ".";
        return null;
    }

    /// <summary>
    /// Exporta todas las filas de la vista de <paramref name="tabla"/>. Sin <paramref name="ruta"/>, la guarda en <see cref="Carpeta"/> y la abre en Excel.
    /// Devuelve la ruta del libro o null si no se ha exportado.
    /// </summary>
    public static string? Exportar(DataGrid tabla, string? ruta = null)
    {
        ArgumentNullException.ThrowIfNull(tabla);
        var titulo = Titulo(tabla);
        var filas = tabla.Items.Cast<object>().Where(o => o != CollectionView.NewItemPlaceholder).ToList();
        if (filas.Count == 0) { Avisar(tabla, "«" + titulo + "» no tiene filas que exportar: revisa los filtros."); return null; }
        var columnas = Columnas(tabla);
        if (columnas.Count == 0) { Avisar(tabla, "«" + titulo + "» no tiene columnas visibles que exportar."); return null; }
        var abrir = ruta is null;
        ruta ??= RutaNueva(titulo, DateTime.Now);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(ruta))!);
            var n = ExportadorExcel.Exportar(ruta, columnas, filas, titulo, titulo);
            if (abrir) Abrir(ruta);
            Avisar(tabla, "Exportadas " + Formato.Formatos.Plural(n, "fila", "filas") + " a " + Path.GetFileName(ruta) + (abrir ? " (Documentos › ProContaVF › Exportaciones)." : "."));
            return ruta;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var causa = ex is UnauthorizedAccessException
                ? "Windows no deja escribir en esa carpeta o el fichero es de solo lectura."
                : "el libro está abierto en Excel u otro programa, o la carpeta no está disponible.";
            Avisar(tabla, "No se ha podido guardar " + Path.GetFileName(ruta) + ": " + causa + " Cierra el libro si está abierto en Excel, comprueba que la carpeta " +
                          Path.GetDirectoryName(ruta) + " existe y se puede escribir en ella, y vuelve a exportar.");
            return null;
        }
    }

    /// <summary>Ruta del libro: carpeta de exportaciones, título sin caracteres no válidos y fecha y hora.</summary>
    public static string RutaNueva(string titulo, DateTime momento, string? carpeta = null)
    {
        var limpio = string.Concat(titulo.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
        if (limpio.Length == 0) limpio = "Tabla";
        if (limpio.Length > 80) limpio = limpio[..80].Trim();
        return Path.Combine(carpeta ?? Carpeta, limpio + "_" + momento.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".xlsx");
    }

    /// <summary>
    /// Título de la exportación: el de la tabla común (<see cref="TablaProConta.TituloExportacion"/>), su nombre de accesibilidad,
    /// el título de la pestaña donde está o el de su ventana.
    /// </summary>
    public static string Titulo(DataGrid tabla)
    {
        if (tabla is TablaProConta { TituloExportacion: { Length: > 0 } t }) return t;
        var nombre = AutomationProperties.GetName(tabla);
        if (!string.IsNullOrWhiteSpace(nombre)) return nombre;
        for (DependencyObject? o = tabla; o is not null; o = Padre(o))
        {
            if (o is IPestanaTrabajo p && !string.IsNullOrWhiteSpace(p.Titulo)) return p.Titulo;
            if (o is FrameworkElement { DataContext: IPestanaTrabajo pd } && !string.IsNullOrWhiteSpace(pd.Titulo)) return pd.Titulo;
        }
        var w = Window.GetWindow(tabla);
        return string.IsNullOrWhiteSpace(w?.Title) ? "Tabla" : w!.Title;
    }

    // ---------- columnas ----------

    /// <summary>Columnas visibles con título, en el orden en que se ven.</summary>
    public static IReadOnlyList<ColumnaExportable> Columnas(DataGrid tabla) =>
        tabla.Columns.Where(c => c.Visibility == Visibility.Visible && c.Header is not null && !string.IsNullOrWhiteSpace(TituloDe(c)))
                     .OrderBy(c => c.DisplayIndex)
                     .Select(c => new ColumnaExportable(TituloDe(c), LectorDe(c)))
                     .ToList();

    internal static string TituloDe(DataGridColumn c) => c.Header switch
    {
        string s => s,
        TextBlock tb => tb.Text,
        ContentControl { Content: string s } => s,
        DependencyObject => "",
        var h => h?.ToString() ?? ""
    };

    /// <summary>
    /// Cómo leer el valor de la columna. Con <see cref="TablaProConta.GetRutaExportar"/>, esa ruta. Si no, la del Binding; y si en una fila
    /// esa da un texto (un importe ya formateado, «1.234,56 €») y la de ordenar (SortMemberPath) da un número o una fecha, se exporta esta,
    /// que es el valor de verdad.
    /// </summary>
    internal static Func<object, object?> LectorDe(DataGridColumn c)
    {
        var explicita = TablaProConta.GetRutaExportar(c);
        if (!string.IsNullOrEmpty(explicita)) return Lector(explicita);
        var mostrada = ((c as DataGridBoundColumn)?.Binding as Binding)?.Path?.Path;
        var orden = c.SortMemberPath;
        if (string.IsNullOrEmpty(mostrada) || mostrada == ".") return string.IsNullOrEmpty(orden) ? _ => null : Lector(orden);
        var leerMostrada = Lector(mostrada);
        if (string.IsNullOrEmpty(orden) || orden == mostrada) return leerMostrada;
        var leerOrden = Lector(orden);
        return fila =>
        {
            var v = leerMostrada(fila);
            if (v is not string) return v;
            var o = leerOrden(fila);
            return o is decimal or int or long or double or float or DateOnly or DateTime ? o : v;
        };
    }

    internal static Func<object, object?> Lector(string ruta)
    {
        var partes = ruta.Split('.');
        return fila =>
        {
            object? v = fila;
            foreach (var p in partes)
            {
                if (v is null) return null;
                v = v.GetType().GetProperty(p, BindingFlags.Public | BindingFlags.Instance)?.GetValue(v);
            }
            return v;
        };
    }

    // ---------- utilidades ----------

    private static void Avisar(DataGrid? tabla, string texto)
    {
        if (tabla is TablaProConta tc) tc.Avisar(texto);
        Aviso?.Invoke(tabla, texto);
    }

    private static void Abrir(string ruta)
    {
        try { Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Sin Excel o sin programa asociado: el libro queda guardado y el aviso dice dónde.
        }
    }

    private static DependencyObject? Padre(DependencyObject o) =>
        o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) ?? LogicalTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);

    private static T? Ascendiente<T>(DependencyObject? o) where T : DependencyObject
    {
        while (o is not null && o is not T) o = Padre(o);
        return o as T;
    }

    private static IEnumerable<T> Descendientes<T>(DependencyObject raiz) where T : DependencyObject
    {
        var n = VisualTreeHelper.GetChildrenCount(raiz);
        for (var i = 0; i < n; i++)
        {
            var hijo = VisualTreeHelper.GetChild(raiz, i);
            if (hijo is T t) yield return t;
            foreach (var d in Descendientes<T>(hijo)) yield return d;
        }
    }
}
