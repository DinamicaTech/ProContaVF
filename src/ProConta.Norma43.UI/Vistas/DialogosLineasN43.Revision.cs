using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ProConta.Norma43.UI.VistaModelos;
using ProConta.UI.Base.Controles;

namespace ProConta.Norma43.UI.Vistas;

public sealed partial class DialogosLineasN43
{
    /// <summary>
    /// Lista de líneas N43 que cambiarían al aplicar palabras clave (norma43/asignacion-cuentas/guardar-y-aplicar): «Aplicar» devuelve true,
    /// «Cancelar» no cambia nada. Sin texto de aplicar es una lista de solo consulta con «Cerrar».
    /// </summary>
    public bool RevisarLineas(RevisionLineasN43VM vm) => CrearRevisarLineas(vm, Activa()).ShowDialog() == true;

    /// <summary>Construye el diálogo de la lista previa sin abrirlo (también para capturas fuera de pantalla).</summary>
    public static DialogoProConta CrearRevisarLineas(RevisionLineasN43VM vm, Window? propietario)
    {
        ArgumentNullException.ThrowIfNull(vm);
        var d = new DialogoProConta
        {
            Title = vm.Titulo, Owner = propietario, Width = 1100, Height = 600, MinWidth = 640, MinHeight = 320,
            SizeToContent = SizeToContent.Manual, Redimensionable = true,
        };
        var cab = new TextBlock { Text = vm.Explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        var tabla = new ProConta.UI.Base.Tablas.TablaProConta
        {
            ClavePreferencias = "norma43.lineas.revision", TituloExportacion = vm.Titulo, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Extended,
            ItemsSource = vm.Filas,
        };
        DataGridTextColumn Col(string titulo, string ruta, double ancho, string estilo, string ayuda)
        {
            var c = new DataGridTextColumn
            {
                Header = new TextBlock { Text = titulo, ToolTip = ayuda }, Binding = new Binding(ruta), ElementStyle = (Style)d.FindResource(estilo),
                Width = ancho > 0 ? new DataGridLength(ancho) : new DataGridLength(1, DataGridLengthUnitType.Star),
            };
            if (estilo == "Texto.Celda.Importe") c.HeaderStyle = (Style)d.FindResource("Tabla.Cabecera.Derecha");
            ProConta.UI.Base.Tablas.TablaProConta.SetClave(c, ruta);
            return c;
        }
        tabla.Columns.Add(Col("Fecha", nameof(FilaRevisionN43.Fecha), 92, "Texto.Celda.Mono", "Fecha de operación del movimiento"));
        tabla.Columns.Add(Col("Banco", nameof(FilaRevisionN43.Banco), 130, "Texto.Celda", "Cuenta bancaria del movimiento"));
        tabla.Columns.Add(Col("Concepto", nameof(FilaRevisionN43.Concepto), 0, "Texto.Celda", "Concepto completo, con referencias y documento"));
        tabla.Columns.Add(Col("Importe", nameof(FilaRevisionN43.Importe), 110, "Texto.Celda.Importe", "Positivo si entra dinero, negativo si sale"));
        tabla.Columns.Add(Col("Cuenta actual", nameof(FilaRevisionN43.CuentaActual), 100, "Texto.Celda.Mono", "Cuenta de destino que tiene ahora"));
        if (vm.ConCuentaNueva)
            tabla.Columns.Add(Col("Nueva", nameof(FilaRevisionN43.CuentaNueva), 100, "Texto.Celda.Mono", "Cuenta de destino que tendrá al aplicar"));
        tabla.Columns.Add(Col("Estado", nameof(FilaRevisionN43.Estado), 120, "Texto.Celda", "Sin cuenta, con cuenta, contabilizada o en la 555"));
        if (vm.ConQuePasara)
            tabla.Columns.Add(Col("Qué pasará", nameof(FilaRevisionN43.QuePasara), 280, "Texto.Celda", "Qué hará «Aplicar» con esta línea, o por qué no cambia"));
        // Las que no cambian (ejercicio cerrado, asiento del ERP…) se ven apagadas.
        var estiloFila = new Style(typeof(DataGridRow), tabla.RowStyle ?? (Style?)d.TryFindResource(typeof(DataGridRow)));
        var apagada = new DataTrigger { Binding = new Binding(nameof(FilaRevisionN43.NoCambia)), Value = true };
        apagada.Setters.Add(new Setter(Control.ForegroundProperty, (Brush)d.FindResource("Pincel.Apagado")));
        estiloFila.Triggers.Add(apagada);
        tabla.RowStyle = estiloFila;

        var pie = new TextBlock
        {
            Margin = new Thickness(0, 8, 0, 0), FontWeight = FontWeights.SemiBold,
            Text = vm.SoloConsulta ? $"{vm.Filas.Count} línea(s)"
                : vm.Cambian == vm.Filas.Count ? $"Cambiarán {vm.Cambian} línea(s)" : $"Cambiarán {vm.Cambian} de {vm.Filas.Count} línea(s); las apagadas no se pueden tocar y dicen por qué",
        };
        var cuerpo = new DockPanel();
        DockPanel.SetDock(cab, Dock.Top);
        DockPanel.SetDock(pie, Dock.Bottom);
        cuerpo.Children.Add(cab);
        cuerpo.Children.Add(pie);
        cuerpo.Children.Add(tabla);
        d.Content = cuerpo;

        if (vm.TextoAplicar is { } aplicar)
        {
            var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia ninguna línea" };
            var ok = new Button
            {
                Content = aplicar, Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
                IsEnabled = vm.Cambian > 0, ToolTip = vm.Cambian > 0 ? "Aplica la cuenta a las líneas de la lista que se pueden cambiar" : "Ninguna línea de la lista se puede cambiar",
            };
            cancelar.Click += (_, _) => d.DialogResult = false;
            ok.Click += (_, _) => d.DialogResult = true;
            d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, ok } };
        }
        else
        {
            var cerrar = new Button { Content = "Cerrar", IsCancel = true, IsDefault = true, ToolTip = "Cierra la lista; no cambia nada" };
            cerrar.Click += (_, _) => d.DialogResult = false;
            d.Botones = cerrar;
        }
        return d;
    }
}
