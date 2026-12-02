using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;

namespace ProConta.Contabilidad.UI.CentrosCoste;

/// <summary>Vista de Parámetros y tablas › Contabilidad e IVA › Centros de coste; toda la lógica está en <see cref="CentrosCosteVM"/>.</summary>
public partial class PantallaCentrosCoste : UserControl
{
    public PantallaCentrosCoste() => InitializeComponent();
}

/// <summary>Para los segmentos: marcado si el valor es igual al parámetro; al marcarlo, el valor pasa a ser el parámetro.</summary>
public sealed class IgualConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Equals(value?.ToString(), parameter?.ToString());

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? parameter?.ToString() ?? "" : Binding.DoNothing;
}
