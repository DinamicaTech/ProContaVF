using System.Windows;
using System.Windows.Media;
using ProConta.Organizacion.Sociedades;

namespace ProConta.App;

/// <summary>
/// Aviso de ejercicio (usabilidad 2026-11-29, criterio 2026-12-16): si el ejercicio de trabajo no es el actual de la sociedad (el
/// abierto del año en curso o, si no lo hay, el último abierto),
/// la etiqueta del ejercicio de la cabecera se resalta y una franja fija debajo de la cabecera lo dice, con «Volver a …».
/// Otro ejercicio abierto: amarillo («lo que grabes irá a …»). Ejercicio cerrado: gris («solo consulta»).
/// </summary>
public partial class VentanaPrincipal
{
    private static readonly Brush AmarilloAviso = Congelado("#F5C518");
    private static readonly Brush AmarilloBorde = Congelado("#C9A100");
    private static readonly Brush TextoAmarillo = Congelado("#2B2000");
    private static readonly Brush GrisCerrado = Congelado("#4A5468");
    private static readonly Brush GrisEtiqueta = Congelado("#D5D9E2");
    private static readonly Brush TintaEtiqueta = Congelado("#16213A");

    private SociedadEjercicio? _ejercicioActual;

    private static Brush Congelado(string color)
    {
        var pincel = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        pincel.Freeze();
        return pincel;
    }

    /// <summary>Lee los ejercicios de la sociedad y pinta el aviso. Si falla la lectura, la cabecera queda como antes y se dice en la barra de estado.</summary>
    private async Task MostrarAvisoEjercicioAsync(IServicioSociedades sociedades)
    {
        try
        {
            var ejercicios = await sociedades.ListarEjerciciosAsync(_ejercicioTrabajo.IdSociedad);
            PintarAvisoEjercicio(EjercicioActual.Evaluar(_ejercicioTrabajo.IdSociedadEjercicio, ejercicios, DateTime.Today.Year));
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Avisar(ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, $"No he podido comprobar si el ejercicio {_ejercicioTrabajo.Ejercicio} es el actual.", "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                "Puedes seguir trabajando; para comprobarlo, pulsa la sociedad y el ejercicio en la cabecera y vuelve a elegirlo."));
        }
    }

    private void PintarAvisoEjercicio(AvisoEjercicio aviso)
    {
        _ejercicioActual = aviso.Actual;
        var ejercicio = _ejercicioTrabajo.Ejercicio;
        var actual = aviso.Actual?.Ejercicio;
        var cualActual = aviso.EsDelAnioEnCurso ? "el del año en curso" : "el actual";
        switch (aviso.Tipo)
        {
            case TipoAvisoEjercicio.OtroAbierto:
                Etiqueta(AmarilloAviso, TextoAmarillo, "Icono.warn", $"Ejercicio {ejercicio} · no es el actual");
                Franja(AmarilloAviso, AmarilloBorde, TextoAmarillo, "Icono.warn",
                    $"Estás trabajando en el ejercicio {ejercicio}, no en {cualActual} ({actual}).", $"Lo que grabes irá a {ejercicio}.");
                Title += " · no es el ejercicio actual";
                break;
            case TipoAvisoEjercicio.Cerrado:
                Etiqueta(GrisEtiqueta, TintaEtiqueta, "Icono.lock", $"Ejercicio {ejercicio} · cerrado");
                Franja(GrisCerrado, GrisCerrado, Brushes.White, "Icono.lock",
                    $"Ejercicio {ejercicio} cerrado: solo consulta.", actual is int a ? (aviso.EsDelAnioEnCurso ? $"El del año en curso es {a}." : $"El actual es {a}.") : "La sociedad no tiene ningún ejercicio abierto.");
                Title += " · cerrado";
                break;
            default:
                FranjaEjercicio.Visibility = Visibility.Collapsed;
                return;
        }
        if (aviso.Actual is { } destino)
        {
            BotonVolverEjercicio.Content = $"Volver a {destino.Ejercicio}";
            BotonVolverEjercicio.ToolTip = $"Cambia al ejercicio actual ({destino.Ejercicio}): pregunta si hay cambios sin guardar, cierra las pestañas y abre Inicio de {destino.Ejercicio}";
            BotonVolverEjercicio.Visibility = Visibility.Visible;
        }
        else BotonVolverEjercicio.Visibility = Visibility.Collapsed;
    }

    private void Etiqueta(Brush fondo, Brush tinta, string icono, string texto)
    {
        EtiquetaEjercicio.Background = fondo;
        EtiquetaEjercicio.Padding = new Thickness(8, 2, 8, 2);
        IconoEjercicio.Data = (Geometry)FindResource(icono);
        IconoEjercicio.Stroke = tinta;
        FlechaEjercicio.Stroke = tinta;
        TextoEjercicio.Foreground = tinta;
        TextoEjercicio.FontWeight = FontWeights.Bold;
        TextoEjercicio.Text = texto;
    }

    private void Franja(Brush fondo, Brush borde, Brush tinta, string icono, string texto, string detalle)
    {
        FranjaEjercicio.Background = fondo;
        FranjaEjercicio.BorderBrush = borde;
        IconoFranjaEjercicio.Data = (Geometry)FindResource(icono);
        IconoFranjaEjercicio.Stroke = tinta;
        TextoFranjaEjercicio.Foreground = tinta;
        TextoFranjaEjercicio.Text = texto;
        DetalleFranjaEjercicio.Foreground = tinta;
        DetalleFranjaEjercicio.Text = detalle;
        FranjaEjercicio.ToolTip = "Para evitar grabar en el ejercicio equivocado: el ejercicio actual es el abierto del año en curso o, si no lo hay, el último abierto de la sociedad. Pulsa la etiqueta del ejercicio en la cabecera para elegir otro.";
        FranjaEjercicio.Visibility = Visibility.Visible;
    }

    private async void AlVolverAlEjercicioActual(object sender, RoutedEventArgs e)
    {
        if (_cambiandoContexto || _ejercicioActual is not { } destino) return;
        _cambiandoContexto = true;
        try
        {
            await CambiarContextoAsync((destino.IdSociedad, destino.IdSociedadEjercicio));
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Avisar(ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido cambiar de ejercicio; sigues en el de antes.", "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                "Vuelve a pulsar el botón para ir al ejercicio actual."));
        }
        finally
        {
            _cambiandoContexto = false;
        }
    }
}
