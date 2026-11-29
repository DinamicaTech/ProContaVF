using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace ProConta.UI.Base.Atajos;

/// <summary>
/// Muestra la tecla de una operativa del catálogo y se actualiza cuando cambia (plataforma/atajos-de-teclado: los menús, botones y tooltips
/// no escriben la tecla a mano).
/// <list type="bullet">
/// <item><c>InputGestureText="{pc:Tecla Diario.Puntear}"</c> → «F4».</item>
/// <item><c>ToolTip="{pc:Tecla Pantalla.Actualizar, Texto='Vuelve a leer las facturas'}"</c> → «Vuelve a leer las facturas · F5» (sin tecla, solo el texto).</item>
/// </list>
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TeclaExtension : MarkupExtension
{
    public TeclaExtension() { }

    public TeclaExtension(string id) { Id = id; }

    /// <summary>Id de la operativa.</summary>
    [ConstructorArgument("id")]
    public string Id { get; set; } = "";

    /// <summary>Texto al que se añade « · tecla» (tooltips). Sin él, solo la tecla.</summary>
    public string? Texto { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) => Enlace(Id, Texto).ProvideValue(serviceProvider);

    /// <summary>
    /// Enlace con la tecla de la operativa, para usarlo desde código:
    /// <c>boton.SetBinding(ToolTipProperty, TeclaExtension.Enlace("Pantalla.Buscar", "Busca un ajuste"))</c>.
    /// </summary>
    public static Binding Enlace(string id, string? texto = null)
    {
        var b = new Binding(nameof(TeclaObservable.Tecla)) { Source = CatalogoAtajos.Actual.Observable(id), Mode = BindingMode.OneWay };
        if (texto is not null) b.Converter = new ConTeclaConverter(texto);
        return b;
    }

    private sealed class ConTeclaConverter(string texto) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is string { Length: > 0 } t ? texto + " · " + t : texto;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
