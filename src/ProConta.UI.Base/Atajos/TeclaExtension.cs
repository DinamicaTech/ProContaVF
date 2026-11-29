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

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var b = new Binding(nameof(TeclaObservable.Tecla)) { Source = CatalogoAtajos.Actual.Observable(Id), Mode = BindingMode.OneWay };
        if (Texto is not null) b.Converter = new ConTeclaConverter(Texto);
        return b.ProvideValue(serviceProvider);
    }

    private sealed class ConTeclaConverter(string texto) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is string { Length: > 0 } t ? texto + " · " + t : texto;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
