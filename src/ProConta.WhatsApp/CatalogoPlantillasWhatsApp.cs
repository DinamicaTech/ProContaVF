namespace ProConta.WhatsApp;

/// <summary>Un hueco {{n}} de una plantilla: qué pone el programa y el ejemplo que pide Meta para revisarla.</summary>
public sealed record HuecoCatalogo(string Descripcion, string Ejemplo);

/// <summary>
/// Una plantilla de WhatsApp que usa el programa (integraciones/whatsapp E7a, 2026-12-31): su nombre en Meta, el grupo de la pestaña, para qué sirve,
/// desde dónde se envía, los idiomas que necesita, si lleva un documento en la cabecera, sus huecos y el texto base de cada idioma.
/// </summary>
public sealed record PlantillaCatalogo(string Nombre, string Grupo, string Uso, string Desde, IReadOnlyList<string> Idiomas, bool CabeceraDocumento,
    IReadOnlyList<HuecoCatalogo> Huecos, IReadOnlyDictionary<string, string> Textos)
{
    /// <summary>El texto base es una propuesta aún sin acordar con el propietario (se revisa en la pantalla antes de crearla en Meta).</summary>
    public bool Propuesta { get; init; }
    /// <summary>
    /// Plantilla de Autenticación de Meta (integraciones/whatsapp, propietario 2027-01-02 11:15 «Dos mensajes seguidos»): el texto lo pone Meta en cada idioma y no
    /// se edita; solo lleva el código, en el cuerpo y en el botón «Copiar código». Los textos del catálogo son los que enseña Meta, para la vista previa.
    /// </summary>
    public bool Autenticacion { get; init; }
}

/// <summary>
/// Las plantillas de WhatsApp de los procesos del programa, con sus textos base. Los textos en español e inglés son los acordados con el propietario
/// en cada entrega (docs/integraciones/whatsapp.md); los de alemán, francés e italiano y los de los cierres de reservas son propuestas que el
/// propietario revisa en Integraciones › WhatsApp › pestaña «Plantillas» antes de crearlas en Meta (2026-12-31 10:22).
/// </summary>
public static class CatalogoPlantillasWhatsApp
{
    public const string GrupoHuespedes = "Huéspedes", GrupoClientes = "Inquilinos y clientes", GrupoInternos = "Avisos internos",
        GrupoPropias = "Plantillas propias (envío manual)";

    /// <summary>Idiomas que maneja la pestaña, en su orden (propietario 2026-12-31 09:58, 2B; sin catalán, 10:09).</summary>
    public static IReadOnlyList<(string Codigo, string Nombre)> Idiomas { get; } =
        [("es", "Español"), ("en", "Inglés"), ("de", "Alemán"), ("fr", "Francés"), ("it", "Italiano")];

    /// <summary>
    /// Hueco con que acaban las plantillas a huéspedes y clientes: la firma de la ficha de WhatsApp o, si está vacía, el nombre de la sociedad
    /// (antes «Empresa»; propietario 2027-01-01 13:07).
    /// </summary>
    public const string HuecoFirma = "Firma";

    /// <summary>Categoría de Meta de las plantillas con código de un solo uso.</summary>
    public const string CategoriaAutenticacion = "AUTHENTICATION";

    /// <summary>Si la plantilla de ese nombre es de Autenticación (texto fijo de Meta).</summary>
    public static bool EsAutenticacion(string nombrePlantilla) => Buscar(nombrePlantilla)?.Autenticacion == true;

    /// <summary>Posición (desde 0) del hueco «Firma» en la plantilla del catálogo de ese nombre; null si no es del catálogo o no firma.</summary>
    public static int? PosicionFirma(string nombrePlantilla) =>
        Buscar(nombrePlantilla)?.Huecos.Select((h, i) => (h, i)).Where(x => x.h.Descripcion == HuecoFirma).Select(x => (int?)x.i).FirstOrDefault();

    /// <summary>Los valores con la firma en el hueco «Firma» de la plantilla; sin firma (o si la plantilla no firma), tal cual.</summary>
    public static IReadOnlyList<string> ConFirma(string nombrePlantilla, IReadOnlyList<string> valores, string? firma)
    {
        if (string.IsNullOrWhiteSpace(firma) || PosicionFirma(nombrePlantilla) is not int i || i >= valores.Count) return valores;
        var r = valores.ToArray();
        r[i] = firma.Trim();
        return r;
    }

    public static string NombreIdioma(string codigo) => Idiomas.FirstOrDefault(i => i.Codigo == codigo).Nombre ?? codigo;

    private static readonly string[] Huesped = ["es", "en", "de", "fr", "it"], Cliente = ["es", "en"], Interno = ["es"];

    private static HuecoCatalogo[] H(params (string, string)[] h) => h.Select(x => new HuecoCatalogo(x.Item1, x.Item2)).ToArray();

    public static IReadOnlyList<PlantillaCatalogo> Todas { get; } =
    [
        new("contacto_reserva_llegada", GrupoHuespedes, "Saludo para abrir WhatsApp con el huésped",
            "«Enviar WhatsApp…» de una reserva (Listado, Calendario y Planning) cuando han pasado más de 24 horas", Huesped, false,
            H(("Nombre del huésped", "Eda"), ("Piso", "Apartamento Playa"), ("Entrada", "02/01/2027"), ("Salida", "05/01/2027"), (HuecoFirma, "Marta")),
            new Dictionary<string, string>
            {
                ["es"] = "Hola, {{1}}, soy {{5}}. Te escribo por tu reserva en {{2}} del {{3}} al {{4}} para coordinar tu llegada. Contesta a este mensaje y te enviaremos las instrucciones de entrada. Un saludo.",
                ["en"] = "Hi {{1}}, this is {{5}}. I am writing about your booking at {{2}} from {{3}} to {{4}} to arrange your arrival. Reply to this message and we will send you the check-in instructions. Best regards.",
                ["de"] = "Hallo {{1}}, hier ist {{5}}. Ich schreibe Ihnen wegen Ihrer Buchung in {{2}} vom {{3}} bis {{4}}, um Ihre Ankunft abzustimmen. Antworten Sie auf diese Nachricht und wir senden Ihnen die Anreiseinformationen. Viele Grüße.",
                ["fr"] = "Bonjour {{1}}, c'est {{5}}. Je vous écris au sujet de votre réservation à {{2}} du {{3}} au {{4}} pour organiser votre arrivée. Répondez à ce message et nous vous enverrons les instructions d'arrivée. Cordialement.",
                ["it"] = "Ciao {{1}}, sono {{5}}. Ti scrivo per la tua prenotazione a {{2}} dal {{3}} al {{4}} per organizzare il tuo arrivo. Rispondi a questo messaggio e ti invieremo le istruzioni per l'ingresso. Un saluto.",
            }),
        new("enlace_tasa_turistica", GrupoHuespedes, "Enlace para pagar la tasa turística",
            "Automatización del enlace de la tasa y «Enviar el enlace de la tasa…» de la reserva", Huesped, false,
            H(("Nombre del huésped", "Eda"), ("Piso", "Apartamento Playa"), ("Enlace de pago", "https://huespedes.example.com/t/AB12"), (HuecoFirma, "Marta")),
            new Dictionary<string, string>
            {
                ["es"] = "Hola, {{1}}, soy {{4}}. Esperamos que disfrutes de tu estancia en {{2}}. La normativa nos exige cobrar una tasa turística por cada huésped adulto y noche. En este enlace puedes pagarla de forma segura y ver cómo se calcula: {{3}}. Un saludo.",
                ["en"] = "Hi {{1}}, this is {{4}}. We hope you enjoy your stay at {{2}}. Current regulations require us to charge a tourist tax for each adult guest per night. You can pay it securely and see how it is calculated at this link: {{3}}. Best regards.",
                ["de"] = "Hallo {{1}}, hier ist {{4}}. Wir hoffen, Sie genießen Ihren Aufenthalt in {{2}}. Die Vorschriften verpflichten uns, eine Touristensteuer pro erwachsenem Gast und Nacht zu erheben. Unter diesem Link können Sie sie sicher bezahlen und sehen, wie sie berechnet wird: {{3}}. Viele Grüße.",
                ["fr"] = "Bonjour {{1}}, c'est {{4}}. Nous espérons que vous profitez de votre séjour à {{2}}. La réglementation nous oblige à percevoir une taxe de séjour par adulte et par nuit. Vous pouvez la payer en toute sécurité et voir comment elle est calculée sur ce lien : {{3}}. Cordialement.",
                ["it"] = "Ciao {{1}}, sono {{4}}. Speriamo che tu stia godendo il soggiorno a {{2}}. La normativa ci obbliga a riscuotere una tassa di soggiorno per ogni ospite adulto e per notte. A questo link puoi pagarla in modo sicuro e vedere come viene calcolata: {{3}}. Un saluto.",
            }),
        new("como_entrar", GrupoHuespedes, "Cómo entrar en el piso (Nuki)",
            "«Enviar el código de acceso al huésped…» de la reserva, justo antes de codigo_puerta", Huesped, false,
            H(("Nombre del huésped", "Eda"), ("Piso", "Apartamento Playa"), ("Día de entrada", "02/01/2027"), ("Hora de entrada", "16:00"),
              ("Día de salida", "05/01/2027"), ("Hora de salida", "11:00"), (HuecoFirma, "Marta")),
            new Dictionary<string, string>
            {
                ["es"] = "Hola, {{1}}, soy {{7}}. Te escribimos por tu reserva en {{2}} para explicarte cómo entrar.\n\nLa puerta de la entrada tiene un teclado. En el mensaje siguiente te llegan los dígitos que tienes que pulsar en él para abrirla.\n\nPodrás entrar desde el {{3}} a las {{4}} hasta el {{5}} a las {{6}}.\n\nSi sales del piso, puedes pulsar el botón con la flecha durante dos segundos para bloquear la puerta.\n\nRecibes este mensaje porque tienes una reserva confirmada. Si tienes algún problema para entrar, por favor, contacta con nosotros para que te podamos ayudar.",
                ["en"] = "Hi {{1}}, this is {{7}}. We are writing about your booking at {{2}} to explain how to get in.\n\nThe entrance door has a keypad. In the next message you will receive the digits to press on it to open the door.\n\nYou can get in from {{3}} at {{4}} until {{5}} at {{6}}.\n\nIf you leave the apartment, you can press the arrow button for two seconds to lock the door.\n\nYou are receiving this message because you have a confirmed booking. If you have any trouble getting in, please contact us so we can help you.",
                ["de"] = "Hallo {{1}}, hier ist {{7}}. Wir schreiben Ihnen wegen Ihrer Buchung in {{2}}, um Ihnen zu erklären, wie Sie hineinkommen.\n\nDie Eingangstür hat ein Tastenfeld. In der nächsten Nachricht erhalten Sie die Ziffern, die Sie darauf drücken müssen, um die Tür zu öffnen.\n\nSie können vom {{3}} um {{4}} Uhr bis zum {{5}} um {{6}} Uhr hinein.\n\nWenn Sie die Wohnung verlassen, können Sie die Pfeiltaste zwei Sekunden lang drücken, um die Tür zu verriegeln.\n\nSie erhalten diese Nachricht, weil Sie eine bestätigte Buchung haben. Wenn Sie Probleme beim Hineinkommen haben, kontaktieren Sie uns bitte, damit wir Ihnen helfen können.",
                ["fr"] = "Bonjour {{1}}, c'est {{7}}. Nous vous écrivons au sujet de votre réservation à {{2}} pour vous expliquer comment entrer.\n\nLa porte d'entrée a un clavier. Dans le message suivant, vous recevrez les chiffres à taper dessus pour ouvrir la porte.\n\nVous pourrez entrer du {{3}} à {{4}} au {{5}} à {{6}}.\n\nSi vous quittez l'appartement, vous pouvez appuyer pendant deux secondes sur le bouton avec la flèche pour verrouiller la porte.\n\nVous recevez ce message parce que vous avez une réservation confirmée. Si vous avez du mal à entrer, contactez-nous et nous vous aiderons.",
                ["it"] = "Ciao {{1}}, sono {{7}}. Ti scriviamo per la tua prenotazione a {{2}} per spiegarti come entrare.\n\nLa porta d'ingresso ha una tastiera. Nel prossimo messaggio riceverai le cifre da premere per aprire la porta.\n\nPotrai entrare dal {{3}} alle {{4}} fino al {{5}} alle {{6}}.\n\nSe esci dall'appartamento, puoi tenere premuto per due secondi il pulsante con la freccia per bloccare la porta.\n\nRicevi questo messaggio perché hai una prenotazione confermata. Se hai problemi a entrare, contattaci e ti aiuteremo.",
            }),
        // Texto fijo de Meta (Autenticación, sin aviso de seguridad ni caducidad): Meta trata cualquier código de acceso como Autenticación (2027-01-02).
        new("codigo_puerta", GrupoHuespedes, "Los dígitos de la puerta (Nuki)",
            "«Enviar el código de acceso al huésped…» de la reserva, justo después de como_entrar", Huesped, false,
            H(("Código", "345678")),
            new Dictionary<string, string>
            {
                ["es"] = "Tu código de verificación es *{{1}}*.",
                ["en"] = "*{{1}}* is your verification code.",
                ["de"] = "Dein Verifizierungscode lautet *{{1}}*.",
                ["fr"] = "Votre code de vérification est *{{1}}*.",
                ["it"] = "*{{1}}* è il tuo codice di verifica.",
            }) { Autenticacion = true },
        new("aviso_revision_renta", GrupoClientes, "Subida de la renta por IPC/IRAV", "Revisión de rentas de las programadas, al aplicar la revisión", Cliente, false,
            H(("Nombre", "Luis"), ("Inmueble", "Mayor 61, 2º"), ("Índice", "IPC"), ("Variación", "2,8 %"), ("Fecha de efecto", "01/02/2027"), ("Importe nuevo", "812,40 €"),
              ("Importe anterior", "790,27 €"), (HuecoFirma, "Marta")),
            new Dictionary<string, string>
            {
                ["es"] = "Buenos días, {{1}}, soy {{8}}. Solo para informarte que a partir del {{5}} el recibo del alquiler de {{2}} vendrá incrementado según el {{3}} ({{4}}) vigente. El importe del nuevo recibo será de {{6}} (antes {{7}}). Un cordial saludo.",
                ["en"] = "Good morning, {{1}}, this is {{8}}. Just to let you know that from {{5}} the rent payment for {{2}} will be increased according to the current {{3}} ({{4}}). The new payment will be {{6}} (previously {{7}}). Kind regards.",
            }),
        new("aviso_recibo_devuelto", GrupoClientes, "Recibo devuelto por el banco", "Remesas SEPA, al apuntar una devolución", Cliente, false,
            H(("Nombre", "Luis"), ("Factura", "F2026-0142"), ("Importe", "812,40 €"), ("IBAN para la transferencia", "ES12 0000 0000 0000 0000 0000"), (HuecoFirma, "Marta")),
            new Dictionary<string, string>
            {
                ["es"] = "Buenos días, {{1}}, soy {{5}}. Te escribo para informarte de que nos ha llegado devuelto el recibo de la factura {{2}} por importe de {{3}}. Por favor, confírmame si quieres que volvamos a pasar el recibo o si prefieres hacer una transferencia a {{4}}. Un cordial saludo.",
                ["en"] = "Good morning, {{1}}, this is {{5}}. Just to let you know that the direct debit for invoice {{2}} for {{3}} has been returned to us. Please let me know whether you would like us to collect it again or would rather make a bank transfer to {{4}}. Kind regards.",
            }),
        new("mandato_sepa", GrupoClientes, "Orden de domiciliación SEPA para firmar", "Ficha del tercero › Contabilidad › «Enviar el mandato SEPA…»", Cliente, true,
            H(("Nombre", "Luis"), ("Cuenta (IBAN)", "ES12 •••• 0000"), (HuecoFirma, "Marta")),
            new Dictionary<string, string>
            {
                ["es"] = "Buenos días, {{1}}, soy {{3}}. Te adjunto la orden de domiciliación SEPA para poder girar los recibos de alquiler en tu cuenta {{2}}. Por favor, envíamela firmada. Gracias de antemano.",
                ["en"] = "Good morning, {{1}}, this is {{3}}. Please find attached the SEPA direct debit mandate so that we can collect the rent payments from your account {{2}}. Please send it back to me signed. Thank you in advance.",
            }),
        new("envio_documento", GrupoClientes, "Envío de una factura, un contrato o un certificado", "«Enviar por WhatsApp…» de facturas, contratos y certificados", Cliente, true,
            H(("Nombre", "Luis"), ("Qué documento", "la factura F2026-0142"), (HuecoFirma, "Marta")),
            new Dictionary<string, string>
            {
                ["es"] = "Buenos días, {{1}}, soy {{3}}. Te adjunto {{2}} para que lo tengas a mano. Si tienes cualquier duda, contesta a este mensaje. Un cordial saludo.",
                ["en"] = "Good morning, {{1}}, this is {{3}}. Please find attached {{2}} for your records. If you have any questions, just reply to this message. Kind regards.",
            }) { Propuesta = true },
        new("aviso_llegada", GrupoInternos, "El huésped ha entrado por primera vez", "Intermediario en AWS, cada 2 minutos (lista de Nuki › «Avisos por WhatsApp»)", Interno, false,
            H(("Quien recibe", "Marta"), ("Huésped", "Eda Muñoz"), ("Piso", "Apartamento Playa"), ("Hora", "16:42"), ("Reserva y plataforma", "HM0102 · Airbnb"),
              ("Entrada", "02/01/2027"), ("Salida", "05/01/2027")),
            new Dictionary<string, string> { ["es"] = "Hola, {{1}}, te aviso de que el huésped {{2}} acaba de entrar por primera vez en el piso {{3}} a las {{4}}. Es la reserva {{5}}, con entrada el {{6}} y salida el {{7}}. Puedes verla en ProContaVF." }),
        new("aviso_cerradura", GrupoInternos, "Batería baja o cerradura sin conexión", "Intermediario en AWS, cada 15 minutos", Interno, false,
            H(("Quien recibe", "Marta"), ("Piso", "Apartamento Playa"), ("Incidencia", "batería baja de la cerradura (18 %)")),
            new Dictionary<string, string> { ["es"] = "Hola, {{1}}. Aviso de la cerradura de {{2}}: {{3}}. Revísala cuando puedas." }),
        new("cierre_reservas", GrupoInternos, "Resultado del cierre de reservas del día", "Automatización «Cerrar las reservas del día» (20:00)", Interno, false,
            H(("Fecha", "01/01"), ("Pisos", "cerrados: Playa, Centro; ya ocupados o cerrados en Avaibook: Mar")),
            new Dictionary<string, string> { ["es"] = "Este es el resultado del cierre de reservas de hoy, {{1}}: {{2}}. Puedes revisarlo en ProContaVF." }) { Propuesta = true },
        new("cierre_reservas_fallo", GrupoInternos, "No se han podido cerrar las reservas", "Automatización «Cerrar las reservas del día»", Interno, false,
            H(("Fecha", "01/01"), ("Motivo", "Avaibook no acepta el token")),
            new Dictionary<string, string> { ["es"] = "No he podido cerrar las reservas del {{1}}: {{2}}. Revísalo en ProContaVF." }) { Propuesta = true },
    ];

    public static PlantillaCatalogo? Buscar(string nombre) => Todas.FirstOrDefault(p => string.Equals(p.Nombre, nombre, StringComparison.OrdinalIgnoreCase));
}
