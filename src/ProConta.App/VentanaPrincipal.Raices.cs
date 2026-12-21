using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ProConta.Nucleo.Ficheros;
using ProConta.Plataforma.Configuracion;
using ProConta.UI.Base.Controles;

namespace ProConta.App;

/// <summary>
/// Configuración › «Carpetas en este equipo…» (plataforma/configuracion/raices-documentos): dónde ve este equipo la carpeta de documentos de la
/// empresa y la del NAS, si no es donde las ve el equipo principal. Se guarda solo en la configuración local de este equipo y vale al momento.
/// </summary>
public partial class VentanaPrincipal
{
    private void AbrirCarpetasEsteEquipo()
    {
        var actuales = RaicesFicheros.Actuales;
        var panel = new StackPanel { Margin = new Thickness(20, 12, 20, 12), Width = 600 };
        panel.Children.Add(new TextBlock
        {
            Text = "Si este equipo ve las carpetas de documentos en otro sitio que el equipo principal (por ejemplo, por la red: \\\\EQUIPO\\ProConta\\datos), " +
                   "indícalo aquí para que encuentre los PDF, los ficheros de bancos y los demás documentos. Vacía: la misma que en el equipo principal. " +
                   "Solo cambia este equipo.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
        });
        var documentos = Fila(panel, "Carpeta de documentos de la empresa", actuales.DocumentosBd, actuales.DocumentosLocal,
            "Parámetros y tablas › Empresas › «Carpeta de documentos»",
            "Dónde ve este equipo la carpeta de documentos de la empresa (facturas de venta, gestor documental, bancos…). Vacía: la del equipo principal");
        var nas = Fila(panel, "Carpeta del NAS", actuales.NasBd, actuales.NasLocal,
            "Parámetros y tablas › Configuración general › «Carpeta del NAS»",
            "Dónde ve este equipo la carpeta del NAS (las carpetas de compras de cada año). Vacía: la del equipo principal");

        var aceptar = new Button { Content = "Guardar", IsDefault = true, MinWidth = 100, Margin = new Thickness(8, 0, 0, 0), Style = (Style)FindResource("Boton.Primario"),
            ToolTip = "Guarda las carpetas en la configuración de este equipo; valen al momento" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, MinWidth = 90, ToolTip = "No cambia nada" };
        var dialogo = new DialogoProConta { Title = "Carpetas en este equipo", Owner = this, SizeToContent = SizeToContent.WidthAndHeight, Content = panel,
            Botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancelar, aceptar } } };
        aceptar.Click += (_, _) =>
        {
            var problemas = RaicesEquipo.Comprobar(documentos?.Text, nas?.Text);
            if (problemas.Count > 0)
            {
                ServicioMensajes.Preguntar(dialogo, "Revisa las carpetas", "Alguna carpeta no se puede usar desde este equipo, así que no he guardado nada.", problemas,
                    new OpcionMensaje("Entendido", "Vuelve al formulario para corregirla", Principal: true, Cancelar: true));
                return;
            }
            var almacen = new AlmacenConfiguracionLocalJson();
            var r = RaicesEquipo.Guardar(almacen, actuales, documentos?.Text, nas?.Text);
            if (!r.EsCorrecto)
            {
                InformarError("No he podido guardar las carpetas", r.Error!);
                return;
            }
            RaicesFicheros.Configurar(RaicesEquipo.Combinar(actuales with { DocumentosLocal = null, NasLocal = null }, r.Valor));
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        if (dialogo.ShowDialog() == true) Avisar("Carpetas de este equipo guardadas. Vuelve a abrir las pantallas que tenías abiertas para que las usen.");
    }

    /// <summary>
    /// Una raíz: cómo la guarda la BD y la caja para situarla en este equipo con «Examinar…». Null (y un texto que dice dónde se pone) si la BD
    /// no tiene esa carpeta.
    /// </summary>
    private TextBox? Fila(StackPanel panel, string titulo, string? enBd, string? local, string dondeSePone, string ayuda)
    {
        panel.Children.Add(new TextBlock { Text = titulo, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 2) });
        if (string.IsNullOrWhiteSpace(enBd))
        {
            panel.Children.Add(new TextBlock { Text = $"La base de datos no tiene esta carpeta. Se pone en {dondeSePone}.", TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12), Opacity = 0.75 });
            return null;
        }
        panel.Children.Add(new TextBlock { Text = $"En el equipo principal: {enBd}", TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
        var caja = new TextBox { Text = local ?? "", Width = 470, Margin = new Thickness(0, 4, 0, 0), ToolTip = ayuda };
        var examinar = new Button { Content = "Examinar…", MinWidth = 90, Margin = new Thickness(8, 4, 0, 0), ToolTip = "Elige la carpeta en el Explorador" };
        examinar.Click += (_, _) =>
        {
            var d = new OpenFolderDialog { Title = titulo, InitialDirectory = Directory.Exists(caja.Text.Trim()) ? caja.Text.Trim() : "" };
            if (d.ShowDialog(this) == true) caja.Text = d.FolderName;
        };
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12), Children = { caja, examinar } });
        return caja;
    }
}
