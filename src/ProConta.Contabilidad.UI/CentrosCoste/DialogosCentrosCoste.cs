using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.CentrosCoste;

/// <summary>Diálogos WPF de la pantalla de centros de coste (con el aspecto común de DialogoProConta).</summary>
public sealed class DialogosCentrosCoste(Func<Window?> propietario) : IDialogosCentrosCoste
{
    public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, errores, explicacion, opciones);

    public bool Nuevo(NuevoCentroVM nuevo)
    {
        var vista = new VistaNuevoCentro { DataContext = nuevo };
        vista.Loaded += (_, _) => { vista.NombreNuevo.Focus(); };
        return Mostrar(nuevo, "Nuevo centro de coste", vista, "Crear centro", "Crea el centro y lo selecciona en el árbol", "Cierra sin crear nada");
    }

    public bool Mover(MoverCentrosVM mover) =>
        Mostrar(mover, mover.Titulo, new VistaMoverCentros { DataContext = mover }, "Mover", "Mueve los centros con sus hijos y recalcula sus rutas", "Cierra sin mover nada");

    public bool Baja(BajaCentrosVM baja) =>
        Mostrar(baja, baja.Titulo, new VistaBajaCentros { DataContext = baja }, "Dar de baja", "Desactiva los centros y sus hijos", "Cierra sin cambiar nada", peligro: true,
            cerrar: d => baja.Cerrar += (_, _) => d.DialogResult = false);

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalles, opciones);

    public void Error(string titulo, string mensaje) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, null, new OpcionMensaje("Entendido", "Cierra este aviso", Principal: true, Cancelar: true));

    private bool Mostrar(DialogoCentrosVM vm, string titulo, FrameworkElement contenido, string textoAceptar, string ayudaAceptar, string ayudaCancelar,
        bool peligro = false, Action<DialogoProConta>? cerrar = null)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight, Content = contenido };
        if (d.Owner is null) d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var aceptar = new Button
        {
            Content = textoAceptar, Style = (Style)d.FindResource(peligro ? "Boton.Peligro" : "Boton.Primario"), IsDefault = !peligro, Margin = new Thickness(8, 0, 0, 0),
            MinWidth = 90, Command = vm.AceptarCommand, ToolTip = ayudaAceptar,
        };
        ToolTipService.SetShowOnDisabled(aceptar, true);
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, MinWidth = 80, ToolTip = ayudaCancelar, Style = (Style)d.FindResource("Boton") };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        vm.Aceptado += (_, _) => d.DialogResult = true;
        cerrar?.Invoke(d);
        return d.ShowDialog() == true;
    }
}
