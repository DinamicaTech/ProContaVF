using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ProConta.Datos.Persistencia.Access;
using ProConta.Plataforma.Configuracion;

namespace ProConta.App;

/// <summary>
/// Cierre de los puestos para actualizar (plataforma/entrega/cierre-para-actualizar): vigila el fichero de aviso cada 10 s y,
/// si aparece, avisa con un minuto de cuenta atrás y cierra el programa; al arrancar no deja entrar mientras exista; y en
/// «Actualizar ahora» deja el aviso y espera a que los demás puestos suelten la BD.
/// </summary>
internal static class CierreParaActualizar
{
    private static DispatcherTimer? _vigilancia;
    private static IReadOnlyList<string> _carpetas = [];
    private static VentanaCuentaAtras? _cuentaAtras;
    private static bool _cerrando;

    /// <summary>Carpetas donde se busca el aviso para esta BD: la suya y la del programa.</summary>
    internal static IReadOnlyList<string> Carpetas(UbicacionDatos ubicacion) =>
        AvisoActualizacion.Carpetas(ubicacion.RutaBaseDatos, AppContext.BaseDirectory);

    /// <summary>Empieza a mirar cada 10 s si hay aviso de actualización. Se llama una vez, al abrir la ventana principal.</summary>
    internal static void Vigilar(UbicacionDatos ubicacion)
    {
        _carpetas = Carpetas(ubicacion);
        if (_vigilancia is not null) return;
        _vigilancia = new DispatcherTimer(AvisoActualizacion.IntervaloComprobacion, DispatcherPriority.Background, (_, _) => Comprobar(), Application.Current.Dispatcher);
        _vigilancia.Start();
    }

    private static void Comprobar()
    {
        var hallado = AvisoActualizacion.Buscar(_carpetas);
        var aviso = hallado is { } h && !h.Aviso.EsDeEsteProceso ? h.Aviso : null;
        if (aviso is not null && _cuentaAtras is null)
        {
            _cuentaAtras = new VentanaCuentaAtras(aviso);
            _cuentaAtras.Empezar();
        }
        else if (aviso is null && _cuentaAtras is not null)
        {
            // Han quitado el aviso (actualización cancelada): se sigue trabajando.
            _cuentaAtras.Anular();
            _cuentaAtras = null;
        }
    }

    /// <summary>
    /// Cierra ProContaVF sin preguntar por los cambios sin guardar (el aviso ya lo ha dicho). Si algo lo retiene (un diálogo
    /// abierto, una operación que no termina), a los 5 s termina el proceso.
    /// </summary>
    internal static void CerrarYa()
    {
        if (_cerrando) return;
        _cerrando = true;
        _vigilancia?.Stop();
        foreach (var principal in Application.Current.Windows.OfType<VentanaPrincipal>()) principal.SalirSinPreguntar();
        _ = new Timer(_ => BaseDatosAccess.TerminarProceso(0), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        Application.Current.Shutdown(0);
    }

    /// <summary>
    /// Al arrancar: si hay aviso de actualización, no deja entrar y lo explica; mira cada 10 s y entra solo cuando desaparece.
    /// Si el aviso es de hace más de 30 min, ofrece quitarlo. Devuelve false si el operador sale.
    /// </summary>
    internal static bool EsperarParaEntrar(UbicacionDatos ubicacion)
    {
        var carpetas = Carpetas(ubicacion);
        if (AvisoActualizacion.Buscar(carpetas) is null) return true;
        return new VentanaEsperaEntrada(carpetas).ShowDialog() == true;
    }

    /// <summary>
    /// «Actualizar ahora»: deja el aviso junto a la BD y espera a que nadie más la tenga abierta, diciendo qué equipos siguen dentro.
    /// Devuelve la ruta del aviso (que el llamador borra al terminar de actualizar) o null si el operador cancela.
    /// </summary>
    internal static string? AvisarYEsperar(UbicacionDatos ubicacion)
    {
        string ruta;
        try
        {
            ruta = AvisoActualizacion.Crear(ubicacion.DirectorioDatos, "actualizar la base de datos");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            VentanaAviso.Mostrar("No he podido avisar a los demás puestos", new Nucleo.Resultados.Error("Actualizacion.AvisoNoCreado",
                "No he podido dejar el aviso de actualización junto a la base de datos, así que los demás puestos no sabrían que tienen que salir.",
                ubicacion.DirectorioDatos, "La carpeta no deja escribir: falta permiso, está en solo lectura o no está disponible.",
                "Comprueba que puedes crear ficheros en esa carpeta y vuelve a abrir ProContaVF.", ex.Message));
            return null;
        }
        if (!BloqueoAccess.EnUso(ubicacion.RutaBaseDatos)) return ruta;
        if (new VentanaEsperaPuestos(ubicacion.RutaBaseDatos).ShowDialog() == true) return ruta;
        AvisoActualizacion.Borrar(ruta);
        return null;
    }

    /// <summary>Ventana base de estos avisos, con el mismo aspecto que <see cref="VentanaAviso"/>.</summary>
    private abstract class VentanaBase : Window
    {
        protected readonly TextBlock Titulo;
        protected readonly TextBlock Texto;
        protected readonly TextBlock Detalle;
        protected readonly StackPanel Botones;

        protected VentanaBase(string titulo)
        {
            Title = "ProContaVF · " + titulo;
            Style = (Style)Application.Current.FindResource("Ventana.ProConta");
            SizeToContent = SizeToContent.Height;
            Width = 560;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var raiz = new DockPanel { Margin = new Thickness(24) };
            Botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            DockPanel.SetDock(Botones, Dock.Bottom);
            raiz.Children.Add(Botones);
            var panel = new StackPanel();
            Titulo = new TextBlock { Text = titulo, Style = (Style)FindResource("Texto.Titulo"), Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap };
            Texto = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            Detalle = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 10, 0, 0), Foreground = (Brush)FindResource("Pincel.Apagado") };
            panel.Children.Add(Titulo);
            panel.Children.Add(Texto);
            panel.Children.Add(Detalle);
            raiz.Children.Add(panel);
            Content = raiz;
        }

        protected Button Boton(string texto, string ayuda, bool principal, Action alPulsar)
        {
            var b = new Button { Content = texto, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), ToolTip = ayuda };
            if (principal) { b.IsDefault = true; b.Style = (Style)FindResource("Boton.Primario"); }
            b.Click += (_, _) => alPulsar();
            Botones.Children.Add(b);
            return b;
        }
    }

    /// <summary>
    /// Aviso de un minuto en un ProContaVF abierto. No bloquea: se puede apartar con «Seguir guardando» y seguir trabajando para
    /// guardar; la cuenta atrás sigue en el título de la ventana principal y al llegar a cero el programa se cierra.
    /// </summary>
    private sealed class VentanaCuentaAtras : VentanaBase
    {
        private readonly DispatcherTimer _segundos;
        private readonly DateTime _fin = DateTime.Now + AvisoActualizacion.PlazoCierre;
        private readonly AvisoActualizacion _aviso;
        private bool _anulada;

        public VentanaCuentaAtras(AvisoActualizacion aviso) : base("Hay que cerrar ProContaVF para actualizarlo")
        {
            _aviso = aviso;
            Topmost = true;
            // En el mismo monitor que la ventana principal: con dos pantallas, centrado en la otra pasaba desapercibido.
            if (Application.Current.MainWindow is { IsVisible: true } principal)
            {
                Owner = principal;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            ShowInTaskbar = true;
            Detalle.Text = "Lo que tengas sin guardar cuando se cierre se perderá. Puedes apartar este aviso y guardar ahora; " +
                "la cuenta atrás sigue en el título de la ventana. Cuando termine la actualización podrás volver a entrar.";
            Boton("Seguir guardando", "Aparta este aviso para guardar lo que tengas a medias; ProContaVF se cerrará igualmente al acabar la cuenta atrás", false, Hide);
            Boton("Cerrar ahora", "Cierra ProContaVF ya, sin esperar al final de la cuenta atrás", true, CerrarYa);
            // Cerrarla con la X es apartarla: la cuenta atrás sigue.
            Closing += (_, e) => { if (!_anulada && !_cerrando) { e.Cancel = true; Hide(); } };
            _segundos = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => Avanzar(), Dispatcher);
        }

        public void Empezar()
        {
            Avanzar();
            _segundos.Start();
            Show();
            Activate();
        }

        private void Avanzar()
        {
            var quedan = Math.Max(0, (int)Math.Ceiling((_fin - DateTime.Now).TotalSeconds));
            var que = string.IsNullOrEmpty(_aviso.Motivo) ? "Se está instalando una versión nueva o actualizando la base de datos" : "Se va a " + _aviso.Motivo;
            Texto.Text = $"{que} {_aviso.Origen}. ProContaVF se cerrará solo dentro de {quedan} s.";
            foreach (var principal in Application.Current.Windows.OfType<VentanaPrincipal>())
                principal.MostrarCuentaAtras(quedan == 0 ? null : $"Se cierra en {quedan} s para actualizar");
            if (quedan == 0) { _segundos.Stop(); CerrarYa(); }
        }

        /// <summary>El aviso ha desaparecido antes de tiempo: se deja de contar y se sigue trabajando.</summary>
        public void Anular()
        {
            _anulada = true;
            _segundos.Stop();
            foreach (var principal in Application.Current.Windows.OfType<VentanaPrincipal>()) principal.MostrarCuentaAtras(null);
            Close();
        }
    }

    /// <summary>Al arrancar con aviso: explica por qué no se puede entrar y entra solo cuando desaparece.</summary>
    private sealed class VentanaEsperaEntrada : VentanaBase
    {
        private readonly IReadOnlyList<string> _carpetas;
        private readonly DispatcherTimer _comprobacion;
        private readonly Button _quitar;
        private string? _ruta;

        public VentanaEsperaEntrada(IReadOnlyList<string> carpetas) : base("Se está actualizando ProContaVF")
        {
            _carpetas = carpetas;
            Boton("Salir", "Cierra ProContaVF; puedes volver a abrirlo cuando termine la actualización", false, () => DialogResult = false).IsCancel = true;
            _quitar = Boton("Quitar el aviso y entrar", "El aviso es de hace más de media hora: la actualización se quedó a medias. Lo quita y entra", true, Quitar);
            _comprobacion = new DispatcherTimer(AvisoActualizacion.IntervaloComprobacion, DispatcherPriority.Normal, (_, _) => Comprobar(), Dispatcher);
            Loaded += (_, _) => { Comprobar(); _comprobacion.Start(); };
            Closed += (_, _) => _comprobacion.Stop();
        }

        private void Comprobar()
        {
            if (AvisoActualizacion.Buscar(_carpetas) is not { } hallado)
            {
                DialogResult = true;
                return;
            }
            _ruta = hallado.Ruta;
            var caducado = hallado.Aviso.EstaCaducado(DateTime.Now);
            Texto.Text = $"No se puede entrar mientras se instala una versión nueva o se actualiza la base de datos ({hallado.Aviso.Origen}). " +
                "Lo compruebo cada 10 segundos y entraré solo en cuanto termine.";
            Detalle.Text = caducado
                ? $"El aviso lleva más de {AvisoActualizacion.Caducidad.TotalMinutes:0} minutos: es probable que la actualización se quedara a medias. " +
                  "Si en el otro equipo ya no se está actualizando nada, pulsa «Quitar el aviso y entrar»."
                : $"Si tarda más de lo normal, pregunta en {(string.IsNullOrEmpty(hallado.Aviso.Equipo) ? "el equipo que actualiza" : hallado.Aviso.Equipo)} si ha terminado. Aviso en {hallado.Ruta}.";
            _quitar.Visibility = caducado ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Quitar()
        {
            if (_ruta is not null) AvisoActualizacion.Borrar(_ruta);
            Comprobar();
        }
    }

    /// <summary>«Actualizar ahora» con la BD abierta en otros puestos: espera a que salgan y dice quién sigue dentro.</summary>
    private sealed class VentanaEsperaPuestos : VentanaBase
    {
        private readonly string _rutaBd;
        private readonly DispatcherTimer _comprobacion;
        private readonly DateTime _inicio = DateTime.Now;

        public VentanaEsperaPuestos(string rutaBd) : base("Esperando a que salgan los demás puestos")
        {
            _rutaBd = rutaBd;
            Boton("Cancelar", "No actualiza: quita el aviso a los demás puestos y cierra ProContaVF", false, () => DialogResult = false).IsCancel = true;
            _comprobacion = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Normal, (_, _) => Comprobar(), Dispatcher);
            Loaded += (_, _) => { Comprobar(); _comprobacion.Start(); };
            Closed += (_, _) => _comprobacion.Stop();
        }

        private void Comprobar()
        {
            if (!BloqueoAccess.EnUso(_rutaBd))
            {
                DialogResult = true;
                return;
            }
            var equipos = BloqueoAccess.Equipos(_rutaBd);
            var otros = equipos.Where(e => !string.Equals(e, Environment.MachineName, StringComparison.OrdinalIgnoreCase)).ToList();
            // El aviso solo cierra ProContaVF: si la tiene un programa de este equipo (Access, el conector…), se dice cuál (2026-12-23).
            var locales = ProgramasEnEsteEquipo.Describir(ProgramasEnEsteEquipo.Leer(), _rutaBd, Environment.ProcessId);
            var texto = "Para actualizar la base de datos nadie más puede tenerla abierta. He avisado a los demás puestos: ProContaVF se cerrará en ellos " +
                "en como mucho un minuto, o antes si pulsan «Cerrar ahora». En cuanto la suelten, actualizo sin que hagas nada.";
            if (otros.Count > 0) texto += $"{Environment.NewLine}{Environment.NewLine}Otros equipos que siguen dentro: {string.Join(", ", otros)}.";
            if (locales.Count > 0)
                texto += $"{Environment.NewLine}{Environment.NewLine}En este equipo ({Environment.MachineName}) la puede tener abierta: {string.Join("; ", locales)}. " +
                    "El aviso no cierra estos programas: ciérralos tú (guarda antes si tenías algo a medias).";
            else if (otros.Count == 0)
                texto += $"{Environment.NewLine}{Environment.NewLine}No veo a nadie dentro, pero la base de datos sigue ocupada: puede ser una copia de seguridad o un antivirus que la está leyendo; " +
                    "suele soltarla en unos segundos.";
            Texto.Text = texto;
            Detalle.Text = DateTime.Now - _inicio > TimeSpan.FromSeconds(90)
                ? "Ya ha pasado más de un minuto. Si un equipo sigue en la lista, puede que tenga una versión anterior de ProContaVF (que no atiende el aviso), " +
                  "un diálogo de Windows abierto o que se haya colgado: ciérralo a mano en ese equipo. Access no siempre borra de la lista a quien ya ha salido, " +
                  "así que lo que manda es que la base de datos quede libre."
                : "Access no siempre borra de la lista a quien ya ha salido: lo que manda es que la base de datos quede libre.";
        }
    }
}
