using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ProConta.UI.Base.Tablas;

/// <summary>Fila de un listado de trabajo cuya marca sigue a la selección de la tabla (<see cref="SeleccionMarcada"/>).</summary>
public interface IFilaMarcable : INotifyPropertyChanged
{
    bool Marcado { get; set; }
}

/// <summary>
/// Selección de los listados de trabajo (docs/usabilidad.md, 2026-11-29): la selección normal de Windows, sin casillas de marca.
/// Clic elige solo esa fila; Ctrl+clic añade o quita; Mayús+clic, un tramo; ↑ ↓ mueven la fila elegida; Ctrl+A, todas.
/// Las filas seleccionadas son las marcadas: la tabla copia su selección en <see cref="IFilaMarcable.Marcado"/> y, al revés, una marca
/// puesta desde el modelo (un enlace que lleva a una fila, el clic derecho, un refresco que conserva lo marcado) se ve como selección.
/// El clic derecho sobre una fila no seleccionada la deja seleccionada a ella sola antes de abrir el menú contextual.
/// </summary>
public static class SeleccionMarcada
{
    public static readonly DependencyProperty ActivaProperty =
        DependencyProperty.RegisterAttached("Activa", typeof(bool), typeof(SeleccionMarcada), new PropertyMetadata(false, AlCambiarActiva));
    public static bool GetActiva(DependencyObject o) => (bool)o.GetValue(ActivaProperty);
    public static void SetActiva(DependencyObject o, bool v) => o.SetValue(ActivaProperty, v);

    private static readonly DependencyProperty EstadoProperty =
        DependencyProperty.RegisterAttached("Estado", typeof(Enlace), typeof(SeleccionMarcada), new PropertyMetadata(null));

    private static void AlCambiarActiva(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid tabla) return;
        (tabla.GetValue(EstadoProperty) as Enlace)?.Soltar();
        tabla.ClearValue(EstadoProperty);
        if (e.NewValue is not true) return;
        tabla.SelectionMode = DataGridSelectionMode.Extended;
        tabla.SelectionUnit = DataGridSelectionUnit.FullRow;
        tabla.SetValue(EstadoProperty, new Enlace(tabla));
    }

    private sealed class Enlace
    {
        private static readonly DependencyPropertyDescriptor Origen = DependencyPropertyDescriptor.FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid));

        private readonly DataGrid _tabla;
        private INotifyCollectionChanged? _coleccion;
        private readonly HashSet<IFilaMarcable> _escuchadas = [];
        private bool _copiando;
        private bool _volcadoPendiente;

        public Enlace(DataGrid tabla)
        {
            _tabla = tabla;
            _tabla.SelectionChanged += AlCambiarSeleccion;
            _tabla.PreviewMouseRightButtonDown += AlClicDerecho;
            _tabla.Loaded += AlCargar;
            Origen.AddValueChanged(_tabla, AlCambiarOrigen);
            Enganchar();
        }

        public void Soltar()
        {
            _tabla.SelectionChanged -= AlCambiarSeleccion;
            _tabla.PreviewMouseRightButtonDown -= AlClicDerecho;
            _tabla.Loaded -= AlCargar;
            Origen.RemoveValueChanged(_tabla, AlCambiarOrigen);
            if (_coleccion is not null) _coleccion.CollectionChanged -= AlCambiarColeccion;
            _coleccion = null;
            Escuchar([]);
        }

        private IEnumerable<IFilaMarcable> Filas => (_tabla.ItemsSource as IEnumerable)?.OfType<IFilaMarcable>() ?? [];

        private void AlCargar(object sender, RoutedEventArgs e) => ProgramarVolcado();
        private void AlCambiarOrigen(object? sender, EventArgs e) => Enganchar();

        private void Enganchar()
        {
            if (_coleccion is not null) _coleccion.CollectionChanged -= AlCambiarColeccion;
            _coleccion = _tabla.ItemsSource as INotifyCollectionChanged;
            if (_coleccion is not null) _coleccion.CollectionChanged += AlCambiarColeccion;
            Escuchar(Filas);
            ProgramarVolcado();
        }

        private void AlCambiarColeccion(object? sender, NotifyCollectionChangedEventArgs e)
        {
            Escuchar(Filas);
            ProgramarVolcado();
        }

        private void Escuchar(IEnumerable<IFilaMarcable> filas)
        {
            var nuevas = filas.ToHashSet();
            foreach (var f in _escuchadas.Where(f => !nuevas.Contains(f)).ToList()) { f.PropertyChanged -= AlCambiarFila; _escuchadas.Remove(f); }
            foreach (var f in nuevas.Where(f => !_escuchadas.Contains(f))) { f.PropertyChanged += AlCambiarFila; _escuchadas.Add(f); }
        }

        private void AlCambiarFila(object? sender, PropertyChangedEventArgs e)
        {
            if (_copiando || !(string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(IFilaMarcable.Marcado))) return;
            ProgramarVolcado();
        }

        /// <summary>Las marcas puestas desde el modelo pasan a la selección cuando la tabla ya tiene sus filas (una vez por tanda).</summary>
        private void ProgramarVolcado()
        {
            if (_volcadoPendiente) return;
            _volcadoPendiente = true;
            _tabla.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Volcar);
        }

        private void Volcar()
        {
            _volcadoPendiente = false;
            var marcadas = Filas.Where(f => f.Marcado).ToList();
            var seleccionadas = _tabla.SelectedItems.OfType<IFilaMarcable>().ToHashSet();
            if (seleccionadas.SetEquals(marcadas)) return;
            _copiando = true;
            try
            {
                _tabla.SelectedItems.Clear();
                foreach (var f in marcadas) _tabla.SelectedItems.Add(f);
                if (marcadas.Count > 0 && (_tabla.CurrentItem is not IFilaMarcable actual || !marcadas.Contains(actual)))
                    _tabla.CurrentItem = marcadas[0];
            }
            finally { _copiando = false; }
        }

        private void AlCambiarSeleccion(object sender, SelectionChangedEventArgs e)
        {
            // Solo la selección de la propia tabla: no la de un desplegable que haya dentro de una celda.
            if (_copiando || !ReferenceEquals(e.OriginalSource, _tabla)) return;
            _copiando = true;
            try
            {
                // Una fila que sale de la tabla (un filtro, un refresco) no se desmarca aquí: si vuelve, sigue marcada; el modelo decide
                // qué pasa con lo que deja de verse.
                var quitadas = e.RemovedItems.OfType<IFilaMarcable>().ToList();
                if (quitadas.Count > 0)
                {
                    var presentes = Filas.ToHashSet();
                    foreach (var f in quitadas.Where(presentes.Contains)) f.Marcado = false;
                }
                foreach (var f in e.AddedItems.OfType<IFilaMarcable>()) f.Marcado = true;
            }
            finally { _copiando = false; }
        }

        private void AlClicDerecho(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is not DependencyObject o || ItemsControl.ContainerFromElement(_tabla, o) is not DataGridRow fila || fila.IsSelected) return;
            _tabla.SelectedItem = fila.Item;
            _tabla.CurrentItem = fila.Item;
        }
    }
}
