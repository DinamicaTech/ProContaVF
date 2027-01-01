using System.IO;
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

    /// <summary>Elegir una reserva para asignarle una conversación; null si se cancela.</summary>
    ReservaWhatsApp? ElegirReserva(string titulo, IReadOnlyList<ReservaWhatsApp> reservas);

    /// <summary>Abre un fichero con el programa que tenga asociado Windows.</summary>
    void AbrirFichero(string ruta);
}

/// <summary>
/// WhatsApp en las pantallas (integraciones/whatsapp E2): la ventana «Enviar WhatsApp…» con una plantilla aprobada y la pestaña WhatsApp de la
/// ficha del tercero con el historial al estilo de WhatsApp. Después de enviar, las pestañas abiertas de ese tercero se vuelven a leer.
/// </summary>
public sealed class ModuloWhatsApp(ContextoWhatsApp contexto, IDialogosWhatsApp dialogos)
{
    private readonly List<WeakReference<PanelWhatsAppVM>> _paneles = [];
    private (bool Disponible, DateTime Cuando)? _disponible;

    /// <summary>Elegir un tercero con el buscador común («Buscar tercero»): su id y el nombre a enseñar; null si se cancela.</summary>
    public Func<string, (int Id, string Nombre)?>? ElegirTercero { get; set; }

    /// <summary>Abre la ficha del tercero (en su pestaña WhatsApp).</summary>
    public Action<int>? AbrirFichaTercero { get; set; }

    /// <summary>Han llegado mensajes o se ha visto una conversación: la pantalla de WhatsApp y el aviso de Inicio se vuelven a leer.</summary>
    public event EventHandler? Cambiado;

    internal void AvisarCambio() => Cambiado?.Invoke(this, EventArgs.Empty);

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

    private PantallaWhatsAppVM? _pantalla;

    /// <summary>Abre (o activa) la pantalla de WhatsApp, con la conversación de ese móvil elegida si se da; recoge del intermediario al abrir.</summary>
    public void AbrirPantalla(ProConta.UI.Base.Contenedor.IAnfitrionPestanas anfitrion, FiltroConversaciones? filtro = null, string? movil = null)
    {
        if (_pantalla is null)
        {
            _pantalla = new PantallaWhatsAppVM(this, () => _pantalla = null);
            anfitrion.Abrir(_pantalla);
        }
        else anfitrion.Activar(_pantalla);
        if (movil is not null) _pantalla.Filtro = FiltroConversaciones.Todas;
        else if (filtro is { } f) _pantalla.Filtro = f;
        var pantalla = _pantalla;
        _ = AbrirAsync();

        async Task AbrirAsync()
        {
            await pantalla.CargarAsync(recoger: movil is null);
            if (movil is not null) pantalla.Elegir(movil);
        }
    }

    /// <summary>Chats con mensajes recibidos sin leer, del más reciente al más antiguo, para el bloque de Inicio (integraciones/whatsapp E4);
    /// null si la sociedad no tiene la conexión activa.</summary>
    public async Task<IReadOnlyList<ConversacionWhatsApp>?> ChatsSinLeerAsync()
    {
        if (!await DisponibleAsync()) return null;
        return (await contexto.Servicio.ConversacionesAsync(contexto.IdSociedad)).Where(c => c.NoVistos > 0).OrderByDescending(c => c.UltimaFecha).ToList();
    }

    /// <summary>Mensajes sin leer de la sociedad (para el aviso de Inicio y el menú); 0 si falla.</summary>
    public async Task<int> NoVistosAsync()
    {
        try { return await contexto.Servicio.NoVistosAsync(contexto.IdSociedad); }
        catch { return 0; }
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
        try { return await EnviarSinCapturarAsync(idTercero, nombre, movil, null); }
        catch (Exception ex)
        {
            dialogos.MostrarErrores("Enviar WhatsApp", [ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorInesperado", "No he podido preparar el envío del WhatsApp.",
                "Ha fallado la lectura de los móviles o de las plantillas guardadas.", "Vuelve a pulsar «Enviar WhatsApp…»; si sigue, copia este mensaje para consultarlo.")]);
            return false;
        }
    }

    /// <summary>
    /// Manda un documento (factura, contrato, certificado…) por WhatsApp a un tercero (E4): abre «Enviar WhatsApp…» con el PDF en la cabecera
    /// y solo las plantillas con cabecera «Documento». Devuelve true si se ha enviado.
    /// </summary>
    public async Task<bool> EnviarDocumentoAsync(int idTercero, string nombre, DocumentoWhatsApp documento)
    {
        try { return await EnviarSinCapturarAsync(idTercero, nombre, null, documento); }
        catch (Exception ex)
        {
            dialogos.MostrarErrores("Enviar por WhatsApp", [ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorInesperado", $"No he podido preparar el envío de {documento.Descripcion} por WhatsApp.",
                "Ha fallado la lectura de los móviles o de las plantillas guardadas.", "Vuelve a pulsar «Enviar por WhatsApp…»; si sigue, copia este mensaje para consultarlo.")]);
            return false;
        }
    }

    /// <summary>
    /// Aviso sin ventana (E4b: subida IPC/IRAV, recibo devuelto, mandato SEPA): la plantilla por su nombre en el idioma del móvil, al primer móvil
    /// con la casilla WhatsApp. Si no está guardada, lee las plantillas de Meta una vez y lo repite. Devuelve el medio («WhatsApp a +34…»).
    /// </summary>
    public async Task<Resultado<string>> EnviarAvisoAsync(int idTercero, string plantilla, IReadOnlyList<string> valores, string tipoOrigen, int? idOrigen,
        DocumentoWhatsApp? documento = null)
    {
        try
        {
            var s = contexto.Servicio;
            var r = await s.EnviarAvisoAsync(contexto.IdSociedad, idTercero, plantilla, valores, tipoOrigen, idOrigen, contexto.Operador, documento);
            if (!r.EsCorrecto && r.Errores[0].Codigo == "WhatsApp.SinPlantilla" && (await s.ActualizarPlantillasAsync(contexto.IdSociedad)).EsCorrecto)
                r = await s.EnviarAvisoAsync(contexto.IdSociedad, idTercero, plantilla, valores, tipoOrigen, idOrigen, contexto.Operador, documento);
            if (r.EsCorrecto || r.Errores[0].Codigo != ServicioWhatsApp.ErrorSinMovil) await RefrescarAsync(idTercero);
            return r.EsCorrecto ? Resultado<string>.Correcto($"WhatsApp a +{r.Valor.Movil}") : Resultado<string>.Fallo(r.Errores);
        }
        catch (Exception ex)
        {
            return Resultado<string>.Fallo(ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorInesperado", "No he podido mandar el aviso por WhatsApp.",
                "Ha fallado la lectura de los móviles, de las plantillas o el envío a Meta.", "Repite el aviso; si sigue, copia este mensaje para consultarlo."));
        }
    }

    private async Task<bool> EnviarSinCapturarAsync(int idTercero, string nombre, string? movil, DocumentoWhatsApp? documento)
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
        var vm = new EnviarWhatsAppVM(this, idTercero, nombre, moviles, plantillas, movil, documento, await servicio.FirmaAsync(contexto.IdSociedad));
        if (!dialogos.Enviar(vm)) return false;
        contexto.Avisar(documento is null ? $"WhatsApp enviado a {vm.MovilElegido?.Valor} ({vm.PlantillaElegida?.Nombre})."
            : $"{documento.NombreFichero} enviado por WhatsApp a {vm.MovilElegido?.Valor} ({vm.PlantillaElegida?.Nombre}).");
        await RefrescarAsync(idTercero);
        return true;
    }

    /// <summary>
    /// «Enviar plantilla…» a un móvil desde la pantalla de WhatsApp (de un tercero, de una reserva o sin asignar): no hace falta la casilla WhatsApp
    /// porque es el móvil que ha escrito.
    /// </summary>
    public async Task<bool> EnviarAMovilAsync(string movil, string nombre, int? idTercero)
    {
        try
        {
            var plantillas = await contexto.Servicio.PlantillasAsync(contexto.IdSociedad);
            if (plantillas.Count == 0)
            {
                var leidas = await contexto.Servicio.ActualizarPlantillasAsync(contexto.IdSociedad);
                if (!leidas.EsCorrecto) { dialogos.MostrarErrores("Enviar WhatsApp", leidas.Errores, "No hay plantillas guardadas y no he podido leerlas de Meta."); return false; }
                plantillas = leidas.Valor;
            }
            var vm = new EnviarWhatsAppVM(this, idTercero, nombre, [new MovilWhatsApp(movil, ConversacionWhatsApp.MovilVisible(movil), null)], plantillas, movil,
                firma: await contexto.Servicio.FirmaAsync(contexto.IdSociedad));
            if (!dialogos.Enviar(vm)) return false;
            contexto.Avisar($"WhatsApp enviado a {ConversacionWhatsApp.MovilVisible(movil)} ({vm.PlantillaElegida?.Nombre}).");
            await RefrescarAsync(idTercero);
            return true;
        }
        catch (Exception ex)
        {
            dialogos.MostrarErrores("Enviar WhatsApp", [ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorInesperado", "No he podido preparar el envío del WhatsApp.",
                "Ha fallado la lectura de las plantillas guardadas.", "Vuelve a pulsar «Enviar plantilla…»; si sigue, copia este mensaje para consultarlo.")]);
            return false;
        }
    }

    /// <summary>
    /// «Enviar WhatsApp…» desde una reserva (integraciones/whatsapp E5). Dentro de las 24 horas desde el último mensaje del huésped, asigna su móvil a la
    /// reserva y abre su conversación para escribir texto libre. Fuera, enseña la plantilla de saludo contacto_reserva_llegada con sus datos y la manda si se
    /// confirma; queda en la conversación de la reserva. Devuelve true si se ha enviado o abierto la conversación.
    /// </summary>
    /// <summary>Null si al móvil se le puede escribir texto libre ahora (24 horas desde su último mensaje); si no, el motivo.</summary>
    public async Task<string?> MotivoSinTextoLibreAsync(string movil)
    {
        if (ClienteWhatsApp.NormalizarMovil(movil) is not { } destino) return $"«{movil}» no parece un móvil para WhatsApp.";
        var ultimo = await contexto.Servicio.UltimoRecibidoAsync(contexto.IdSociedad, destino);
        return Ventana24h.Restante(ultimo, contexto.Servicio.Ahora) is null
            ? Ventana24h.Texto(ultimo, contexto.Servicio.Ahora) + " Usa «Enviar WhatsApp…» para mandarle una plantilla." : null;
    }

    /// <summary>
    /// Texto libre desde «Mensajes de la reserva…» (propietario 2026-12-28 12:04): asigna el móvil a la reserva, como «Enviar WhatsApp…», y le escribe
    /// si está dentro de las 24 horas. Devuelve el medio o el error.
    /// </summary>
    public async Task<Resultado<string>> ResponderAReservaAsync(int idReserva, string movil, string texto)
    {
        if (ClienteWhatsApp.NormalizarMovil(movil) is not { } destino)
            return Resultado<string>.Fallo(new Error("WhatsApp.MovilNoValido", $"«{movil}» no parece un móvil.", "Enviar WhatsApp",
                "Para WhatsApp hace falta un móvil con su prefijo de país (+34 si es de España).", "Corrige el campo «WhatsApp del huésped» de la reserva."));
        if (await MotivoSinTextoLibreAsync(destino) is { } motivo)
            return Resultado<string>.Fallo(new Error("WhatsApp.VentanaCerrada", motivo, "Enviar WhatsApp",
                "WhatsApp solo deja escribir texto libre hasta 24 horas después del último mensaje del cliente.", "Pulsa «Enviar WhatsApp…» para mandarle una plantilla."));
        await contexto.Servicio.AsignarAsync(contexto.IdSociedad, destino, null, idReserva);
        var r = await contexto.Servicio.EnviarTextoAsync(contexto.IdSociedad, destino, texto, contexto.Operador);
        AvisarCambio();
        if (!r.EsCorrecto) return Resultado<string>.Fallo(r.Errores);
        return Resultado<string>.Correcto($"WhatsApp a +{destino}");
    }

    public async Task<bool> EnviarAReservaAsync(int idReserva, string nombre, string movil, IReadOnlyList<string> valoresContacto, Action<string>? abrirChat)
    {
        const string titulo = "Enviar WhatsApp";
        try
        {
            if (ClienteWhatsApp.NormalizarMovil(movil) is not { } destino)
            {
                dialogos.MostrarErrores(titulo, [new Error("WhatsApp.MovilNoValido", $"«{movil}» no parece un móvil.", titulo,
                    "Para WhatsApp hace falta un móvil con su prefijo de país (+34 si es de España).", "Corrige el campo «WhatsApp» de la reserva.")]);
                return false;
            }
            var ahora = contexto.Servicio.Ahora;
            if (abrirChat is not null && Ventana24h.Restante(await contexto.Servicio.UltimoRecibidoAsync(contexto.IdSociedad, destino), ahora) is not null)
            {
                await contexto.Servicio.AsignarAsync(contexto.IdSociedad, destino, null, idReserva);
                abrirChat(destino);
                return true;
            }
            var plantilla = await contexto.Servicio.PlantillaParaAsync(contexto.IdSociedad, PlantillaContacto, destino);
            if (!plantilla.EsCorrecto && (await contexto.Servicio.ActualizarPlantillasAsync(contexto.IdSociedad)).EsCorrecto)
                plantilla = await contexto.Servicio.PlantillaParaAsync(contexto.IdSociedad, PlantillaContacto, destino);
            if (!plantilla.EsCorrecto)
            {
                dialogos.MostrarErrores(titulo, plantilla.Errores, "Han pasado más de 24 horas desde su último mensaje (o no ha escrito nunca): WhatsApp solo deja empezar con una plantilla aprobada.");
                return false;
            }
            var texto = plantilla.Valor.Componer(ServicioWhatsApp.ValoresAviso(plantilla.Valor, await contexto.Servicio.ConFirmaAsync(contexto.IdSociedad, PlantillaContacto, valoresContacto)));
            if (dialogos.Preguntar($"Enviar WhatsApp a {nombre}",
                    $"Han pasado más de 24 horas desde su último mensaje (o no ha escrito nunca), así que WhatsApp solo deja empezar con una plantilla aprobada. " +
                    $"Irá este mensaje a {ConversacionWhatsApp.MovilVisible(destino)} y no se puede deshacer; cuando conteste, podrás escribirle lo que quieras:", [texto],
                    new OpcionMensaje("Cancelar", "No envía nada", Cancelar: true), new OpcionMensaje("Enviar", "Manda el saludo", Principal: true)) != 1) return false;
            var r = await contexto.Servicio.EnviarPlantillaAReservaAsync(contexto.IdSociedad, idReserva, destino, PlantillaContacto, valoresContacto, "Reserva", contexto.Operador);
            if (!r.EsCorrecto) { dialogos.MostrarErrores(titulo, r.Errores, "El huésped no ha recibido nada."); return false; }
            contexto.Avisar($"WhatsApp enviado a {ConversacionWhatsApp.MovilVisible(destino)}: cuando conteste, saldrá en Correo › WhatsApp con su reserva.");
            Cambiado?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex)
        {
            dialogos.MostrarErrores(titulo, [ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorInesperado", "No he podido preparar el WhatsApp a la reserva.",
                "Ha fallado la lectura de las plantillas o de la conversación.", "Vuelve a pulsar «Enviar WhatsApp…»; si sigue, copia este mensaje para consultarlo.")]);
            return false;
        }
    }

    /// <summary>Plantilla de saludo para escribir a un huésped fuera de las 24 horas (integraciones/whatsapp E5).</summary>
    public const string PlantillaContacto = "contacto_reserva_llegada";

    /// <summary>Los WhatsApp de una reserva, para su historial conjunto con Avaibook (E5).</summary>
    public Task<IReadOnlyList<MensajeWhatsApp>> MensajesDeReservaAsync(int idReserva, string? movil, DateTime entrada, DateTime salida) =>
        contexto.Servicio.MensajesDeReservaAsync(contexto.IdSociedad, idReserva, movil, entrada, salida);

    /// <summary>El estado de un mensaje enviado, en palabras: enviado, entregado, leído o fallido (con el motivo).</summary>
    public static string TextoEstado(MensajeWhatsApp m) => m.Estado switch
    {
        EstadoMensajeWhatsApp.Entregado => "Entregado",
        EstadoMensajeWhatsApp.Leido => "Leído",
        EstadoMensajeWhatsApp.Fallido => "No entregado" + (string.IsNullOrWhiteSpace(m.Error) ? "" : $": {m.Error}"),
        _ => "Enviado",
    };

    /// <summary>Descarga del intermediario el fichero de un mensaje recibido a una carpeta temporal y lo abre.</summary>
    internal void AbrirFichero(MensajeWhatsApp m) => _ = AbrirFicheroAsync(m);

    /// <summary>Abre un documento del gestor documental (los PDF enviados, E4); lo da la ventana principal.</summary>
    public Action<int>? AbrirDocumento { get; set; }

    private async Task AbrirFicheroAsync(MensajeWhatsApp m)
    {
        if (m.IdDocumento is { } idDocumento && string.IsNullOrWhiteSpace(m.Fichero))
        {
            AbrirDocumento?.Invoke(idDocumento);
            return;
        }
        if (m.Fichero is not { Length: > 0 } clave) return;
        try
        {
            var r = await contexto.Servicio.DescargarFicheroAsync(contexto.IdSociedad, clave);
            if (!r.EsCorrecto) { dialogos.MostrarErrores("Abrir el fichero de WhatsApp", r.Errores); return; }
            var nombre = NombreFichero(m, clave);
            var carpeta = Path.Combine(Path.GetTempPath(), "ProContaVF", "WhatsApp");
            Directory.CreateDirectory(carpeta);
            var ruta = Path.Combine(carpeta, nombre);
            await File.WriteAllBytesAsync(ruta, r.Valor);
            dialogos.AbrirFichero(ruta);
        }
        catch (Exception ex)
        {
            dialogos.MostrarErrores("Abrir el fichero de WhatsApp", [ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorFichero", "No he podido abrir el fichero que ha mandado el cliente.",
                "Ha fallado la descarga o no hay programa para abrirlo.", "Vuelve a pulsar «Abrir»; si sigue, copia este mensaje para consultarlo.")]);
        }
    }

    /// <summary>El nombre del documento si lo trae («[Documento] factura.pdf»); si no, el del fichero del bucket.</summary>
    internal static string NombreFichero(MensajeWhatsApp m, string clave)
    {
        var nombre = m.Texto.StartsWith("[Documento] ", StringComparison.Ordinal) ? m.Texto["[Documento] ".Length..].Split('\n')[0].Trim() : Path.GetFileName(clave);
        foreach (var c in Path.GetInvalidFileNameChars()) nombre = nombre.Replace(c, '_');
        if (string.IsNullOrWhiteSpace(Path.GetExtension(nombre)) && Path.GetExtension(clave) is { Length: > 0 } ext) nombre += ext;
        return $"{m.Fecha:yyyyMMdd-HHmmss}-{nombre}";
    }

    /// <summary>Recoge del intermediario mensajes y estados sin decir nada si falla (lo hace el reloj de la ventana); true si ha llegado algo.</summary>
    public async Task<bool> RecogerEnSegundoPlanAsync()
    {
        try
        {
            if (!await DisponibleAsync()) return false;
            var r = await contexto.Servicio.RecogerAsync(contexto.IdSociedad);
            if (!r.EsCorrecto || r.Valor.Nuevos + r.Valor.Estados == 0) return false;
            if (r.Valor.Nuevos > 0) contexto.Avisar(r.Valor.Nuevos == 1 ? "Ha llegado un WhatsApp nuevo." : $"Han llegado {r.Valor.Nuevos} WhatsApp nuevos.");
            AvisarCambio();
            List<PanelWhatsAppVM> vivos;
            lock (_paneles) vivos = _paneles.Select(w => w.TryGetTarget(out var p) ? p : null).OfType<PanelWhatsAppVM>().ToList();
            foreach (var p in vivos) await p.CargarAsync(conEstados: false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Vuelve a leer las pestañas abiertas de ese tercero y la pantalla de WhatsApp.</summary>
    internal async Task RefrescarAsync(int? idTercero)
    {
        AvisarCambio();
        if (idTercero is null) return;
        List<PanelWhatsAppVM> vivos;
        lock (_paneles)
        {
            _paneles.RemoveAll(w => !w.TryGetTarget(out _));
            vivos = _paneles.Select(w => w.TryGetTarget(out var p) ? p : null).OfType<PanelWhatsAppVM>().Where(p => p.IdTercero == idTercero).ToList();
        }
        foreach (var p in vivos) await p.CargarAsync(conEstados: false);
    }
}
