using System.Windows.Controls;

namespace ProConta.Contabilidad.UI.Legalizacion;

/// <summary>Vista de la pantalla Legalización de libros; toda la lógica está en <see cref="LegalizacionVM"/>. Solo pasa al VM la selección de la tabla de actas.</summary>
public partial class PantallaLegalizacion : UserControl
{
    public PantallaLegalizacion() => InitializeComponent();

    private void TablaActas_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is LegalizacionVM vm && ReferenceEquals(e.OriginalSource, TablaActas))
            vm.ActasSeleccionadas = TablaActas.SelectedItems.OfType<FilaActaVM>().ToList();
    }
}
