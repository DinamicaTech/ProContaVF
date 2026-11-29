using ProConta.UI.Base.Atajos;

namespace ProConta.Correo.UI.Atajos;

/// <summary>
/// Operativas de los menús contextuales y los botones de las pantallas de este módulo, publicadas sin tecla en el catálogo de atajos
/// (plataforma/atajos-de-teclado, respuesta «Todas» del propietario): el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
/// Cada pantalla las enlaza con su comando con pc:Atajo y su menú enseña la tecla con pc:Tecla.
/// </summary>
public static class OperativasSinTecla
{
    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        // Correo recibido
        new("CorreoRecibido.RecibirAhora", "Mirar el buzón ahora", "Descarga y procesa ya el correo nuevo de todas las cuentas, sin esperar a su intervalo", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Correo recibido", Ruta = "Correo › Correo recibido", Donde = "Menú contextual" },
        new("CorreoRecibido.Reprocesar", "Volver a procesar", "Para un mensaje con incidencia, de un remitente que ya has autorizado o en espera: vuelve a procesar lo que falló y responde de nuevo al remitente. Lo ya registrado no se repite", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Correo recibido", Ruta = "Correo › Correo recibido", Donde = "Menú contextual" },
        new("CorreoRecibido.AbrirOriginal", "Abrir el mensaje original", "Abre la copia .eml del mensaje tal como llegó, con el programa de correo de Windows", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Correo recibido", Ruta = "Correo › Correo recibido", Donde = "Menú contextual" },
        new("CorreoRecibido.VerRespuesta", "Ver la respuesta enviada", "Muestra la respuesta enviada al remitente en el registro de correo enviado", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Correo recibido", Ruta = "Correo › Correo recibido", Donde = "Menú contextual" },
        // Correo enviado
        new("CorreoEnviado.Reenviar", "Reenviar…", "Envía otra vez los aceptados seleccionados como mensajes nuevos, enlazados al original: el destinatario los recibirá de nuevo", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Correo enviado", Ruta = "Correo › Correo enviado", Donde = "Menú contextual" },
        new("CorreoEnviado.DarPorEnviado", "Dar por enviado…", "Para un incierto que sabes que llegó: lo marca como aceptado, con tu nombre y el motivo (solo con uno seleccionado)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Correo enviado", Ruta = "Correo › Correo enviado", Donde = "Menú contextual" },
        new("CorreoEnviado.VolverAEnviar", "Volver a enviar…", "Para un incierto que no llegó: lo envía otra vez, aceptando que podría llegar dos veces (solo con uno seleccionado)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Correo enviado", Ruta = "Correo › Correo enviado", Donde = "Menú contextual" },
        new("CorreoEnviado.CancelarEnvio", "Cancelar el envío", "Saca de la cola los pendientes seleccionados que aún no se han empezado a enviar; los que ya se están enviando no se pueden detener", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Correo enviado", Ruta = "Correo › Correo enviado", Donde = "Menú contextual" },
        new("CorreoEnviado.AbrirOrigen", "Abrir el origen", "Abre la factura (u otro documento) de la que salió el mensaje (solo con uno seleccionado)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Correo enviado", Ruta = "Correo › Correo enviado", Donde = "Menú contextual" },
        new("CorreoEnviado.LimpiarFiltros", "Limpiar filtros", "Vacía la búsqueda y quita el filtro de estado", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Correo enviado", Ruta = "Correo › Correo enviado", Donde = "Botón de la pantalla" },
    ];
}
