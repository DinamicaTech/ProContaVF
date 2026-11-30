using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ProConta.UI.Base.Tablas;

namespace ProConta.Contabilidad.UI.BienesInversion;

/// <summary>Vista de Contabilidad › Bienes de inversión: la selección de la tabla va al VM (selección normal de Windows).</summary>
public partial class PantallaBienesInversion : UserControl
{
    private bool _restaurando;

    public PantallaBienesInversion()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is BienesInversionVM viejo) viejo.SeleccionCambiada -= Restaurar;
            if (e.NewValue is BienesInversionVM nuevo) nuevo.SeleccionCambiada += Restaurar;
        };
    }

    private BienesInversionVM? Vm => DataContext as BienesInversionVM;

    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_restaurando || Vm is not { } vm || !ReferenceEquals(e.OriginalSource, Tabla)) return;
        vm.Seleccion = Tabla.SelectedItems.OfType<FilaBienInversionVM>().ToList();
    }

    /// <summary>Vuelve a marcar en la tabla lo que el VM tiene elegido (después de recargar o filtrar).</summary>
    private void Restaurar()
    {
        if (Vm is not { } vm) return;
        _restaurando = true;
        try
        {
            Tabla.SelectedItems.Clear();
            foreach (var f in vm.Seleccion) Tabla.SelectedItems.Add(f);
        }
        finally { _restaurando = false; }
    }

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Tabla, d) is DataGridRow && Vm?.VerCompraCommand is { } c && c.CanExecute(null))
            c.Execute(null);
    }

    private void Exportar_Click(object sender, RoutedEventArgs e) => ExportacionTablas.Exportar(Tabla);
}
