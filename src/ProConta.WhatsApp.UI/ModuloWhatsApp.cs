using ProConta.Datos.Persistencia;
using System.Windows;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;
using ProConta.WhatsApp.UI.Vistas;

namespace ProConta.WhatsApp.UI;

/// <summary>Contexto de WhatsApp en la ventana: el servicio, la sociedad de trabajo, el operador y el aviso de la barra de estado.</summary>
public sealed record ContextoWhatsApp(ServicioWhatsApp Servicio, string IdSociedad, string Operador, Action<string> Avisar);

/// <summary>Diálogos de WhatsApp (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosWhatsApp : IDialogosBase
{
    /// <summary>La ventana «Enviar WhatsApp…»; true si se ha enviado.</summary>
    bool Enviar(EnviarWhatsAppVM envio);
}

/// <summary>
/// WhatsApp en las pantallas (integraciones/whatsapp E2): la ventana «Enviar WhatsApp…» con una plantilla aprobada y la pestaña WhatsApp de la
/// ficha del tercero con el historial al estilo de WhatsApp. Después de enviar, las pestañas abiertas de ese tercero se vuelven a leer.
/// </summary>
public sealed class ModuloWhatsApp(ContextoWhatsApp contexto, IDialogosWhatsApp dialogos)
{
    private readonly List<WeakReference<PanelWhatsAppVM>> _paneles = [];
    private (bool Disponible, DateTime Cuando)? _disponible;

    internal ContextoWhatsApp Contexto => contexto;
    internal IDialogosWhatsApp Dialogos => dialogos;

    /// <summary>La sociedad tiene la conexión activa y lista para enviar (se mira en la BD como mucho cada minuto).</summary>
    public async Task<bool> DisponibleAsync()
    {
        if (_disponible is { } d && DateTime.Now - d.Cuando < TimeSpan.FromMinutes(1)) return d.Disponible;
        bool si;
        try { si = (await contexto.Servicio.ConexionAsync(contexto.IdSociedad))?.PuedeEnviar == true; }
        catch { si = false; }
        _disponible = (si, DateTime.Now);
        return si;
    }

    /// <summary>La pestaña WhatsApp de un tercero.</summary>
    public FrameworkElement CrearPanel(int idTercero, string nombre)
    {
        var vm = new PanelWhatsAppVM(this, idTercero, nombre);
        lock (_paneles) _paneles.Add(new WeakReference<PanelWhatsAppVM>(vm));
        return new VistaPanelWhatsApp { DataContext = vm };
    }

    /// <summary>
    /// Abre «Enviar WhatsApp…» para un tercero, con ese móvil elegido si se da. Si aún no hay plantillas leídas, las lee de Meta antes. Devuelve
    /// true si se ha enviado.
    /// </summary>
    public async Task<bool> EnviarAsync(int idTercero, string nombre, string? movil)
    {
        try { return await EnviarSinCapturarAsync(idTercero, nombre, movil); }
        catch (Exception ex)
        {
            dialogos.MostrarErrores("Enviar WhatsApp", [ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorInesperado", "No he podido preparar el envío del WhatsApp.",
                "Ha fallado la lectura de los móviles o de las plantillas guardadas.", "Vuelve a pulsar «Enviar WhatsApp…»; si sigue, copia este mensaje para consultarlo.")]);
            return false;
        }
    }

    private async Task<bool> EnviarSinCapturarAsync(int idTercero, string nombre, string? movil)
    {
        var servicio = contexto.Servicio;
        var moviles = await servicio.MovilesAsync(idTercero);
        if (moviles.Count == 0)
        {
            dialogos.MostrarErrores("Enviar WhatsApp", [new Error("WhatsApp.SinMovil", $"{nombre} no tiene ningún móvil con la casilla WhatsApp marcada.", "WhatsApp",
                "Solo se envía WhatsApp a los móviles cuyo titular ha aceptado recibirlos.",
                "En la pestaña Tercero de su ficha, marca la casilla WhatsApp del móvil (si lo ha aceptado), guarda y vuelve a pulsar «Enviar WhatsApp».")]);
            return false;
        }
        var plantillas = await servicio.PlantillasAsync(contexto.IdSociedad);
        if (plantillas.Count == 0)
        {
            var leidas = await servicio.ActualizarPlantillasAsync(contexto.IdSociedad);
            if (!leidas.EsCorrecto)
            {
                dialogos.MostrarErrores("Enviar WhatsApp", leidas.Errores, "No hay plantillas guardadas y no he podido leerlas de Meta.");
                return false;
            }
            plantillas = leidas.Valor;
        }
        var vm = new EnviarWhatsAppVM(this, idTercero, nombre, moviles, plantillas, movil);
        if (!dialogos.Enviar(vm)) return false;
        contexto.Avisar($"WhatsApp enviado a {vm.MovilElegido?.Valor} ({vm.PlantillaElegida?.Nombre}).");
        await RefrescarAsync(idTercero);
        return true;
    }

    /// <summary>Vuelve a leer las pestañas abiertas de ese tercero.</summary>
    internal async Task RefrescarAsync(int idTercero)
    {
        List<PanelWhatsAppVM> vivos;
        lock (_paneles)
        {
            _paneles.RemoveAll(w => !w.TryGetTarget(out _));
            vivos = _paneles.Select(w => w.TryGetTarget(out var p) ? p : null).OfType<PanelWhatsAppVM>().Where(p => p.IdTercero == idTercero).ToList();
        }
        foreach (var p in vivos) await p.CargarAsync(conEstados: false);
    }
}
