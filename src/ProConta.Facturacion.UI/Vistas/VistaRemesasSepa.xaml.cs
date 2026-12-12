using System.Windows.Controls;
using System.Windows.Input;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>Vista de «Remesas SEPA»: «Nueva remesa» (facturas a girar) y «Remesas» (emitidas, con sus recibos).</summary>
public partial class VistaRemesasSepa : UserControl
{
    public VistaRemesasSepa()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is VistaModelos.RemesasSepaVM a) a.SeleccionCambiada -= SincronizarSeleccion;
            if (e.NewValue is VistaModelos.RemesasSepaVM b) b.SeleccionCambiada += SincronizarSeleccion;
        };
    }

    private bool _sincronizando;

    /// <summary>Pone en la tabla la selección de las filas (al proponer, al filtrar o al seleccionar las que se pueden girar).</summary>
    private void SincronizarSeleccion()
    {
        if (DataContext is not VistaModelos.RemesasSepaVM vm) return;
        _sincronizando = true;
        try
        {
            TablaCandidatas.SelectedItems.Clear();
            foreach (var f in vm.Candidatas.Where(c => c.Seleccionada)) TablaCandidatas.SelectedItems.Add(f);
        }
        finally
        {
            _sincronizando = false;
        }
    }

    /// <summary>La selección de filas (clic, Ctrl, Shift, Ctrl+A) decide qué facturas entran en la remesa.</summary>
    private void Candidatas_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_sincronizando || !ReferenceEquals(e.OriginalSource, TablaCandidatas) || DataContext is not VistaModelos.RemesasSepaVM { Sincronizando: false }) return;
        foreach (var f in e.RemovedItems.OfType<VistaModelos.FilaCandidataSepaVM>()) f.Seleccionada = false;
        foreach (var f in e.AddedItems.OfType<VistaModelos.FilaCandidataSepaVM>()) f.Seleccionada = true;
    }

    /// <summary>El clic derecho sobre una fila no seleccionada la selecciona a ella sola; sobre una ya seleccionada conserva la selección.</summary>
    private void Tabla_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid tabla) return;
        for (var x = e.OriginalSource as System.Windows.DependencyObject; x is not null; x = System.Windows.Media.VisualTreeHelper.GetParent(x))
        {
            if (x is not DataGridRow fila) continue;
            if (!fila.IsSelected) tabla.SelectedItem = fila.Item;
            return;
        }
    }
}
