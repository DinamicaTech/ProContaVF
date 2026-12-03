using System.Windows;
using System.Windows.Controls;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.PlanCuentas;

/// <summary>Diálogos WPF de la pantalla del plan de cuentas (con el aspecto común de DialogoProConta).</summary>
public sealed class DialogosPlanCuentas(Func<Window?> propietario) : IDialogosPlanCuentas
{
    public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, errores, explicacion, opciones);

    public bool Nueva(NuevaCuentaVM nueva)
    {
        var vista = new VistaNuevaCuenta { DataContext = nueva };
        vista.Loaded += (_, _) => { if (nueva.Codigo.Length > 0) vista.NombreNuevo.Focus(); else vista.CodigoNuevo.Focus(); };
        return Mostrar(nueva, "Nueva cuenta", vista, "Dar de alta", "Da de alta la cuenta en el ejercicio de trabajo y la selecciona en el árbol", "Cierra sin crear nada");
    }

    public bool CambiarCodigo(CambioCodigoVM cambio)
    {
        var vista = new VistaCambioCodigo { DataContext = cambio };
        vista.Loaded += (_, _) => { if (cambio.ModoFusion) return; vista.CodigoNuevo.Focus(); vista.CodigoNuevo.SelectAll(); };
        return Mostrar(cambio, cambio.Titulo, vista, cambio.TextoAceptar, "Cambia el código (o fusiona) con todo lo que la lleva, ejercicio a ejercicio", "Cierra sin cambiar nada", peligro: cambio.EsFusion,
            ajustar: (d, boton) => cambio.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(CambioCodigoVM.Titulo)) d.Title = cambio.Titulo;
                if (e.PropertyName is nameof(CambioCodigoVM.TextoAceptar) or nameof(CambioCodigoVM.EsFusion))
                {
                    boton.Content = cambio.TextoAceptar;
                    boton.Style = (Style)d.FindResource(cambio.EsFusion ? "Boton.Peligro" : "Boton.Primario");
                }
            });
    }

    public bool Evaluacion(EvaluacionCuentasVM evaluacion) =>
        Mostrar(evaluacion, evaluacion.Titulo, new VistaEvaluacionCuentas { DataContext = evaluacion }, evaluacion.TextoAceptar,
            evaluacion.Eliminar ? "Borra las que se pueden; las demás se quedan como están" : "Da de baja las que se pueden; las demás se quedan como están",
            evaluacion.HayPosibles ? "Cierra sin cambiar nada" : "Cierra este diálogo", peligro: evaluacion.Eliminar, conAceptar: evaluacion.HayPosibles,
            ajustar: (d, _) => evaluacion.Cerrar += (_, _) => d.DialogResult = false);

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalles, opciones);

    public void Error(string titulo, string mensaje, IReadOnlyList<string>? detalles = null) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalles, new OpcionMensaje("Entendido", "Cierra este aviso", Principal: true, Cancelar: true));

    private bool Mostrar(DialogoPlanVM vm, string titulo, FrameworkElement contenido, string textoAceptar, string ayudaAceptar, string ayudaCancelar,
        bool peligro = false, bool conAceptar = true, Action<DialogoProConta, Button>? ajustar = null)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight, Content = contenido };
        if (d.Owner is null) d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var aceptar = new Button
        {
            Content = textoAceptar, Style = (Style)d.FindResource(peligro ? "Boton.Peligro" : "Boton.Primario"), IsDefault = !peligro, Margin = new Thickness(8, 0, 0, 0),
            MinWidth = 90, Command = vm.AceptarCommand, ToolTip = ayudaAceptar,
        };
        ToolTipService.SetShowOnDisabled(aceptar, true);
        var cancelar = new Button { Content = conAceptar ? "Cancelar" : "Cerrar", IsCancel = true, MinWidth = 80, ToolTip = ayudaCancelar, Style = (Style)d.FindResource("Boton") };
        cancelar.Click += (_, _) => d.DialogResult = false;
        var botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar } };
        if (conAceptar) botones.Children.Add(aceptar);
        d.Botones = botones;
        vm.Aceptado += (_, _) => d.DialogResult = true;
        ajustar?.Invoke(d, aceptar);
        return d.ShowDialog() == true;
    }
}
