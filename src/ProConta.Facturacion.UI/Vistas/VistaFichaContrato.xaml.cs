using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ProConta.Facturacion.Contratos;
using ProConta.Facturacion.UI.VistaModelos;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>
/// Ficha de un contrato: datos, cláusulas y faltan a la izquierda y el documento en vivo a la derecha (un FlowDocument hecho con el documento
/// compuesto; los datos que faltan son enlaces que llevan a completarlos).
/// </summary>
public partial class VistaFichaContrato : UserControl
{
    private static readonly Brush FondoDato = new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7));
    private static readonly Brush FondoFalta = new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A));
    private static readonly Brush BordePropia = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
    private FichaContratoVM? _vm;

    public VistaFichaContrato()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Enlazar(DataContext as FichaContratoVM);
    }

    private void Enlazar(FichaContratoVM? vm)
    {
        if (_vm is not null)
        {
            _vm.DocumentoCambiado -= Repintar;
            _vm.EnfocarCampo -= Enfocar;
        }
        _vm = vm;
        if (vm is null) return;
        vm.DocumentoCambiado += Repintar;
        vm.EnfocarCampo += Enfocar;
        Repintar();
    }

    private void Enfocar(string campo)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (FindName("C_" + campo) is Control c)
            {
                c.BringIntoView();
                c.Focus();
            }
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void Repintar()
    {
        if (_vm?.Documento is not { } doc) { Previa.Document = null; return; }
        var resaltar = _vm.Resaltar;
        var fd = new FlowDocument
        {
            FontFamily = new FontFamily("Times New Roman"),
            FontSize = 14,
            PagePadding = new Thickness(36, 28, 36, 28),
            ColumnWidth = 2000,
            TextAlignment = TextAlignment.Justify,
            Background = Brushes.White,
        };
        var enClausulas = false;
        foreach (var p in doc.Parrafos)
        {
            var par = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
            switch (p.Tipo)
            {
                case TipoParrafo.Titulo:
                    par.TextAlignment = TextAlignment.Center;
                    par.FontWeight = FontWeights.Bold;
                    par.FontSize = 18;
                    par.Typography.Capitals = FontCapitals.AllSmallCaps;
                    break;
                case TipoParrafo.Subtitulo:
                    par.TextAlignment = TextAlignment.Center;
                    par.Margin = new Thickness(0, 0, 0, 16);
                    break;
                case TipoParrafo.Seccion:
                    var principal = !enClausulas;
                    if (p.TextoPlano == "Cláusulas") enClausulas = true;
                    par.FontWeight = FontWeights.Bold;
                    par.TextAlignment = TextAlignment.Left;
                    par.Margin = new Thickness(0, 12, 0, 6);
                    if (principal) par.Typography.Capitals = FontCapitals.AllSmallCaps;
                    break;
                case TipoParrafo.Clausula:
                    par.Inlines.Add(new Run((p.Numero ?? "") + " ") { FontWeight = FontWeights.Bold });
                    if (p.Propia && resaltar)
                    {
                        par.BorderBrush = BordePropia;
                        par.BorderThickness = new Thickness(3, 0, 0, 0);
                        par.Padding = new Thickness(6, 0, 0, 0);
                    }
                    break;
            }
            foreach (var s in p.Segmentos) par.Inlines.Add(Segmento(s, resaltar));
            fd.Blocks.Add(par);
        }

        // Firmas, en dos columnas.
        var tabla = new Table { CellSpacing = 12, Margin = new Thickness(0, 24, 0, 0) };
        tabla.Columns.Add(new TableColumn());
        tabla.Columns.Add(new TableColumn());
        var grupo = new TableRowGroup();
        for (var i = 0; i < doc.Firmas.Count; i += 2)
        {
            var fila = new TableRow();
            for (var j = i; j < i + 2; j++)
            {
                var celda = new TableCell();
                if (j < doc.Firmas.Count)
                {
                    var f = doc.Firmas[j];
                    var par = new Paragraph { TextAlignment = TextAlignment.Left, Margin = new Thickness(0, 0, 0, 0) };
                    par.Inlines.Add(new Run(f.Papel) { FontWeight = FontWeights.Bold });
                    par.Inlines.Add(new LineBreak());
                    par.Inlines.Add(new LineBreak());
                    par.Inlines.Add(new LineBreak());
                    foreach (var l in f.Lineas.Where(l => l.Length > 0)) { par.Inlines.Add(new Run(l)); par.Inlines.Add(new LineBreak()); }
                    celda.Blocks.Add(par);
                }
                fila.Cells.Add(celda);
            }
            grupo.Rows.Add(fila);
        }
        tabla.RowGroups.Add(grupo);
        fd.Blocks.Add(tabla);

        var desplazamiento = Desplazamiento();
        Previa.Document = fd;
        if (desplazamiento > 0) Dispatcher.BeginInvoke(() => BuscarScroll(Previa)?.ScrollToVerticalOffset(desplazamiento), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private Inline Segmento(SegmentoContrato s, bool resaltar)
    {
        if (s.Falta is { } falta)
        {
            var h = new Hyperlink(new Run("falta: " + falta.Etiqueta)) { Background = FondoFalta, Foreground = Brushes.DarkRed, ToolTip = "Falta este dato. Clic para ir a completarlo" };
            h.Click += (_, _) => _vm?.IrAFalta(falta);
            return h;
        }
        var r = new Run(s.Texto);
        if (s.Negrita) r.FontWeight = FontWeights.Bold;
        if (s.EsDato && resaltar) r.Background = FondoDato;
        return r;
    }

    private double Desplazamiento() => BuscarScroll(Previa)?.VerticalOffset ?? 0;

    private static ScrollViewer? BuscarScroll(DependencyObject d)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var hijo = VisualTreeHelper.GetChild(d, i);
            if (hijo is ScrollViewer sv) return sv;
            if (BuscarScroll(hijo) is { } r) return r;
        }
        return null;
    }
}
