using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// Un mensaje de la secuencia que recibe el huésped (facturacion/reservas/mensajes-a-huespedes). Los «de Avaibook» son plantillas automáticas suyas: se
/// escriben en el programa y se pegan a mano allí, una por piso e idioma. Los demás los envía ProContaVF y aquí solo se explican.
/// </summary>
public sealed record MensajeHuesped(string Codigo, string Titulo, bool DeAvaibook, string Evento, string Cuando, string Adjunto, string Explicacion = "");

/// <summary>Un dato fijo del piso que se inserta en los mensajes como «{Nombre}».</summary>
public sealed record DatoPisoMensaje(string Clave, string Nombre, string Ayuda);

/// <summary>Texto de un mensaje en un idioma: asunto y cuerpo con marcas. Sin fecha, es el de fábrica.</summary>
public sealed record TextoMensajeHuesped(string Codigo, string Idioma, string Asunto, string Cuerpo, DateTime? FechaCambio = null);

/// <summary>Marca de un mensaje, piso e idioma pegado en Avaibook, con la huella de lo que se pegó.</summary>
public sealed record PegadoMensajeHuesped(string Codigo, int IdActivo, string Idioma, DateTime FechaPegado, string Huella);

/// <summary>Cómo está un mensaje, piso e idioma respecto a su plantilla de Avaibook.</summary>
public enum EstadoPegadoMensaje { SinTraducir, SinPegar, Cambiado, AlDia }

/// <summary>Secuencia, idiomas, datos fijos, parámetros de Avaibook y textos de fábrica de los mensajes a huéspedes.</summary>
public static class CatalogoMensajesHuespedes
{
    public const string Espanol = "es";

    /// <summary>Paso 0 de la secuencia: no es un mensaje, son los datos fijos de cada piso.</summary>
    public const string CodigoDatos = "0";
    public const string CodigoPersonas = "1b";
    public const string CodigoTasa = "3b";
    public const string CodigoPuerta = "4";

    /// <summary>Texto de fábrica de un mensaje que envía ProContaVF (1b, 3b o 4); nada si el código no es de esos.</summary>
    public static string? DefectoProConta(string codigo) => codigo switch
    {
        CodigoPersonas => ServicioWebHuespedes.MensajePersonasPorDefecto,
        CodigoTasa => ServicioWebHuespedes.MensajePorDefecto,
        CodigoPuerta => ServicioNuki.MensajePorDefecto,
        _ => null,
    };

    /// <summary>Marcas que el programa sustituye en un mensaje suyo; la primera es obligatoria (si falta, va al final).</summary>
    public static IReadOnlyList<string> MarcasProConta(string codigo) => codigo == CodigoPuerta
        ? ["codigo", "piso", "entrada", "salida", "horaDesde", "horaHasta"]
        : ["enlace", "huesped", "piso", "entrada", "salida"];

    /// <summary>Máximo de caracteres del texto de un mensaje de ProContaVF, para que con el enlace o el código quepa en el chat de Avaibook.</summary>
    public static int LongitudProConta(string codigo) => ServicioWebHuespedes.LongitudMaximaMensaje - (codigo == CodigoPuerta ? 100 : 300);

    /// <summary>Dónde está la conexión de la que depende un mensaje de ProContaVF.</summary>
    public static string DondeProConta(string codigo) => codigo == CodigoPuerta
        ? "Parámetros y tablas › Integraciones › «Nuki · Conexión»" : "Parámetros y tablas › Integraciones › «Web de huéspedes · Conexión»";

    /// <summary>Los idiomas de las plantillas, con el español (texto base) primero.</summary>
    public static IReadOnlyList<(string Codigo, string Nombre)> Idiomas { get; } =
        [("es", "Español"), ("en", "Inglés"), ("de", "Alemán"), ("fr", "Francés"), ("it", "Italiano")];

    public static IReadOnlyList<DatoPisoMensaje> DatosPiso { get; } =
    [
        new("PORTAL", "Portal y puerta", "Escalera, planta y puerta del piso, lo que no dice la dirección del alojamiento de Avaibook"),
        new("CAJA", "Código de la caja de llaves", "Código de la caja de llaves de la puerta de la calle"),
        new("PUERTA", "Cómo llegar a la puerta", "Cómo se llega desde la calle hasta la puerta del piso"),
        new("PARKING", "Parking", "Plaza de parking y cómo se aparca, o que no hay"),
        new("WIFI_RED", "Wifi red", "Nombre de la red wifi del piso"),
        new("WIFI_CLAVE", "Wifi contraseña", "Contraseña de la wifi del piso"),
        new("TELEFONO", "Teléfono de ayuda", "Teléfono al que llama el huésped si necesita ayuda"),
        new("GUIA", "Guía del piso", "Dirección de la guía del piso en la web (sin códigos ni wifi)"),
    ];

    /// <summary>Parámetros que Avaibook rellena con los datos de la reserva; en el cuerpo, entre almohadillas.</summary>
    public static IReadOnlyList<(string Parametro, string Nombre)> Parametros { get; } =
    [
        ("viajero_solo_nombre", "Nombre del huésped"), ("nombre_alojamiento", "Nombre del alojamiento"), ("f_entrada", "Fecha de entrada"),
        ("f_salida", "Fecha de salida"), ("hora_check_in", "Hora de entrada"), ("hora_check_out", "Hora de salida"), ("numero_noches", "Número de noches"),
        ("ocupacion", "Ocupación"), ("direccion_alojamiento", "Dirección del alojamiento"), ("localidad", "Localidad"), ("mapa_alojamiento", "Mapa del alojamiento"),
        ("enlace_fastcheckin", "Enlace del Fast Check-in"),
    ];

    public static IReadOnlyList<MensajeHuesped> Mensajes { get; } =
    [
        new(CodigoDatos, "Datos de cada piso", false, "—", "Lo que cambia de un piso a otro; se escribe una vez", "—",
            "No es un mensaje: son los datos fijos de cada piso, que se insertan solos en los mensajes de Avaibook que los usan."),
        new("1", "Confirmación de la reserva", true, "Al recibir o crear una reserva confirmada", "En el momento del evento", "—"),
        new("1b", "¿Cuántos sois?", false, "—", "Al entrar la reserva, con el enlace para confirmar las personas", "—",
            "Lleva el enlace de la web de huéspedes donde el huésped confirma adultos, niños, bebés y mascotas. Va en inglés y en español en el mismo mensaje."),
        new("2", "Registro de viajeros", true, "El Fast Check-in de Avaibook", "Como hoy", "—"),
        new("3", "Preparación de la llegada", true, "En el check-in de la reserva", "2 días antes, a las 10:00 · «Enviar aunque la reserva llegue con menos antelación»", "—"),
        new("3b", "Enlace de la tasa turística", false, "—", "Automatización «Enlace de la tasa», unos días antes de la entrada", "—",
            "Lleva el enlace de cobro de la tasa turística con su importe calculado. Es el mismo texto de Parámetros y tablas › Integraciones › «Web de huéspedes · Conexión»."),
        new("4", "Código de la puerta", false, "—", "Al crear el código de acceso de la reserva en Nuki", "—",
            "Lleva el código de la cerradura del piso y desde cuándo y hasta cuándo vale. Es el mismo texto de Parámetros y tablas › Integraciones › «Nuki · Conexión»."),
        new("5", "Cómo entrar", true, "En el check-in de la reserva", "El mismo día, a las 08:00 · «Enviar aunque la reserva llegue con menos antelación»", "Guía de llegada (PDF)"),
        new("6", "Bienvenida y normas", true, "En el check-in de la reserva", "El mismo día, a las 18:00", "Normas (PDF)"),
        new("7", "Salida", true, "En el check-out de la reserva", "1 día antes, a las 17:00", "Instrucciones de salida (PDF)"),
    ];

    public static MensajeHuesped? Mensaje(string codigo) => Mensajes.FirstOrDefault(m => m.Codigo == codigo);

    /// <summary>Texto de fábrica de un mensaje en un idioma, o nada si no lo trae (hay que traducirlo).</summary>
    public static TextoMensajeHuesped? DeFabrica(string codigo, string idioma) =>
        Fabrica.TryGetValue((codigo, idioma), out var t) ? new(codigo, idioma, t.Asunto, t.Cuerpo.Replace("\r\n", "\n").Trim()) : null;

    private static readonly Dictionary<(string, string), (string Asunto, string Cuerpo)> Fabrica = new()
    {
        [("1", "es")] = ("Tu reserva está confirmada", """
            Hola #viajero_solo_nombre#:

            🎉 Gracias por tu reserva. Será un placer recibiros en **#nombre_alojamiento#**.

            **📅 Tu reserva**

            - Entrada: **#f_entrada#**, a partir de las #hora_check_in#
            - Salida: **#f_salida#**, hasta las #hora_check_out#

            **⚠️ A tener en cuenta**

            - La entrada es autónoma, con un código que recibirás el día antes de la llegada.
            - Puedes entrar cuando quieras, pero a partir de las 23:00 no estaremos localizables (por si te surge alguna incidencia). Si puedes, pasa antes de esa hora para verificar que todo esté correcto.
            - La tasa turística no está incluida y se paga en el check-in.

            En un momento recibirás otro mensaje con un enlace para confirmar cuántos vendréis. Unos días antes de llegar te enviaremos las instrucciones.

            Marta
            """),
        [("1", "en")] = ("Your booking is confirmed", """
            Hello #viajero_solo_nombre#,

            🎉 Thank you for your booking. We look forward to welcoming you to **#nombre_alojamiento#**.

            **📅 Your booking**

            - Check-in: **#f_entrada#**, from #hora_check_in#
            - Check-out: **#f_salida#**, by #hora_check_out#

            **⚠️ Good to know**

            - Check-in is self-service, with a code you will receive the day before arrival.
            - You can check in whenever you like, but after 11 pm we will not be reachable (in case anything comes up). If you can, drop by before then to check that everything is in order.
            - Tourist tax is not included and is paid at check-in.

            In a moment you will get another message with a link to confirm how many of you are coming. A few days before you arrive we will send you the instructions.

            Marta
            """),
        [("2", "es")] = ("Completa el registro de viajeros", """
            Hola #viajero_solo_nombre#:

            Ya queda poco para vuestra llegada. El registro de todos los huéspedes es obligatorio; complétalo aquí antes de llegar:

            #enlace_fastcheckin#

            Puedes hacerlo en varias veces: los datos se guardan.

            Marta
            """),
        [("3", "es")] = ("En dos días os esperamos", """
            Hola #viajero_solo_nombre#:

            En dos días os esperamos en #localidad#.

            **🕒 Hora de llegada**

            ¿A qué hora pensáis llegar? Así estaremos pendientes del teléfono.

            **📋 Registro de viajeros**

            Si aún no lo has hecho, complétalo aquí: #enlace_fastcheckin#

            **💶 Tasa turística**

            No está incluida en la reserva y se paga en el check-in. Si prefieres dejarla pagada antes de llegar, recibirás un enlace para pagarla con tarjeta o PayPal.

            **📖 Guía del piso**

            Cómo llegar, vídeos del acceso y del parking, y todo lo del piso: {Guía del piso}

            El día antes de la llegada recibirás el código de la puerta.

            Marta
            """),
        [("5", "es")] = ("Cómo entrar en el apartamento", """
            **#direccion_alojamiento#**
            {Portal y puerta}
            #mapa_alojamiento#
            Entrada a partir de las #hora_check_in#

            **🚪 1. Puerta de la calle**

            Abre la caja de llaves con el código {Código de la caja de llaves} y abre con esa llave la puerta peatonal.
            **⚠️ Importante:** devuelve la llave a la caja, ciérrala y mueve los números. Tu llave está dentro del piso.

            **🔑 2. Puerta del piso**

            {Cómo llegar a la puerta} Teclea en el teclado negro de la pared el código de 6 cifras que has recibido en otro mensaje.

            **🏠 3. Dentro**

            En el mueble del comedor están la llave del recinto y el mando del parking.

            **🚗 4. Parking**

            {Parking}

            **📶 Wifi**

            Red: {Wifi red}
            Contraseña: {Wifi contraseña}

            **📞 Si necesitas ayuda**

            Marta: {Teléfono de ayuda}, hasta las 23:00 h

            Guarda una captura de este mensaje por si llegas sin conexión. Vídeos y fotos del acceso: {Guía del piso}
            """),
        [("6", "es")] = ("Bienvenidos", """
            👋 Bienvenidos. Esperamos que ya estéis instalados.

            **📶 Wifi**

            Red: {Wifi red}
            Contraseña: {Wifi contraseña}

            **📜 Normas básicas**

            - No se fuma dentro del piso; en el balcón sí.
            - Sin ruido a partir de las 22:00 h, también en la piscina.
            - Prohibido saltar del balcón a la piscina.
            - La puerta de la comunidad, siempre cerrada.
            - La basura, a los contenedores de la calle, nunca en el recinto.
            - Con el aire acondicionado encendido, ventanas cerradas; apágalo si salís varias horas.
            - Las toallas no salen del piso.
            - Las mascotas no suben al sofá.

            El resto está en la guía: {Guía del piso}

            Y la norma principal: disfrutad de la estancia.

            Marta
            """),
        [("7", "es")] = ("Mañana es vuestra salida", """
            Hola #viajero_solo_nombre#:

            Mañana, #f_salida#, es vuestra salida, hasta las #hora_check_out#.

            - Tirad la basura y las botellas en los contenedores de la calle.
            - Dejad las llaves y el mando del parking en el mueble del comedor.
            - Cerrad ventanas y apagad el aire acondicionado.
            - Si la tasa turística sigue pendiente, se paga antes de salir.

            Gracias por alojaros con nosotros y buen viaje. ✈️

            Marta
            """),
    };
}

/// <summary>Un trozo de una línea del cuerpo: texto normal, en negrita, parámetro de Avaibook o dato fijo del piso.</summary>
public sealed record TrozoMensaje(string Texto, bool Negrita, bool Parametro = false, bool DatoPiso = false);

/// <summary>Un bloque del cuerpo: un párrafo (con sus líneas) o una lista con puntos (cada línea, un elemento).</summary>
public sealed record BloqueMensaje(bool Lista, IReadOnlyList<IReadOnlyList<TrozoMensaje>> Lineas);

/// <summary>
/// El cuerpo de un mensaje se escribe con marcas sencillas: una línea en blanco separa párrafos, las líneas que empiezan por «- » forman una lista,
/// **así** va en negrita, #parametro# lo rellena Avaibook y {Dato del piso} se sustituye por el dato fijo del piso. De ahí salen la vista previa y el
/// HTML que se pega en la plantilla de Avaibook (con los párrafos como los escribe su editor).
/// </summary>
public static partial class FormatoMensajeHuesped
{
    [GeneratedRegex(@"\{([^{}\r\n]+)\}")]
    private static partial Regex Llaves();

    [GeneratedRegex(@"#([a-z_áéíóúñ]+)#")]
    private static partial Regex Almohadillas();

    /// <summary>Nombres de los datos del piso que usa el cuerpo y que existen en el catálogo.</summary>
    public static IReadOnlyList<DatoPisoMensaje> DatosUsados(string cuerpo) =>
        CatalogoMensajesHuespedes.DatosPiso.Where(d => cuerpo.Contains("{" + d.Nombre + "}", StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Marcas «{…}» del cuerpo que no son ningún dato del piso (un nombre mal escrito).</summary>
    public static IReadOnlyList<string> DatosDesconocidos(string cuerpo) =>
        Llaves().Matches(cuerpo).Select(m => m.Groups[1].Value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(n => !CatalogoMensajesHuespedes.DatosPiso.Any(d => d.Nombre.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();

    /// <summary>
    /// Parte el cuerpo en párrafos y listas. <paramref name="datos"/> son los datos fijos del piso por clave; el que falta se deja como «{Nombre}»,
    /// marcado como dato del piso, para que se vea que está sin rellenar.
    /// </summary>
    public static IReadOnlyList<BloqueMensaje> Bloques(string? cuerpo, IReadOnlyDictionary<string, string>? datos = null)
    {
        List<BloqueMensaje> bloques = [];
        List<IReadOnlyList<TrozoMensaje>> lineas = [];
        bool? lista = null;
        void Cerrar()
        {
            if (lineas.Count > 0) bloques.Add(new(lista == true, lineas));
            lineas = [];
            lista = null;
        }
        foreach (var bruta in (cuerpo ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var linea = bruta.Trim();
            if (linea.Length == 0) { Cerrar(); continue; }
            var esLista = linea.StartsWith("- ", StringComparison.Ordinal) || linea.StartsWith("• ", StringComparison.Ordinal);
            if (lista is bool l && l != esLista) Cerrar();
            lista = esLista;
            lineas.Add(Trozos(esLista ? linea[2..].Trim() : linea, datos));
        }
        Cerrar();
        return bloques;
    }

    private static IReadOnlyList<TrozoMensaje> Trozos(string linea, IReadOnlyDictionary<string, string>? datos)
    {
        List<TrozoMensaje> trozos = [];
        var partes = linea.Split("**");
        for (var i = 0; i < partes.Length; i++)
        {
            // Un «**» sin cerrar no pone en negrita el resto: se deja como texto, con sus asteriscos.
            var sinCerrar = i % 2 == 1 && i == partes.Length - 1;
            Partir(sinCerrar ? "**" + partes[i] : partes[i], i % 2 == 1 && !sinCerrar, datos, trozos);
        }
        return trozos;
    }

    private static void Partir(string texto, bool negrita, IReadOnlyDictionary<string, string>? datos, List<TrozoMensaje> trozos)
    {
        var pos = 0;
        var marcas = Llaves().Matches(texto).Cast<Match>().Concat(Almohadillas().Matches(texto)).OrderBy(m => m.Index);
        foreach (var m in marcas)
        {
            if (m.Index < pos) continue;
            if (m.Value[0] == '{')
            {
                var dato = CatalogoMensajesHuespedes.DatosPiso.FirstOrDefault(d => d.Nombre.Equals(m.Groups[1].Value.Trim(), StringComparison.OrdinalIgnoreCase));
                if (dato is null) continue;
                if (m.Index > pos) trozos.Add(new(texto[pos..m.Index], negrita));
                var valor = datos is not null && datos.TryGetValue(dato.Clave, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : "{" + dato.Nombre + "}";
                trozos.Add(new(valor, negrita, DatoPiso: true));
            }
            else
            {
                if (m.Index > pos) trozos.Add(new(texto[pos..m.Index], negrita));
                trozos.Add(new(m.Value, negrita, Parametro: true));
            }
            pos = m.Index + m.Length;
        }
        if (pos < texto.Length) trozos.Add(new(texto[pos..], negrita));
    }

    /// <summary>El cuerpo como HTML para pegarlo en «Descripción» de la plantilla de Avaibook, con los datos del piso ya puestos.</summary>
    public static string Html(string? cuerpo, IReadOnlyDictionary<string, string>? datos = null)
    {
        var sb = new StringBuilder();
        foreach (var b in Bloques(cuerpo, datos))
        {
            if (b.Lista)
            {
                sb.Append("<ul>");
                foreach (var l in b.Lineas) sb.Append("<li>").Append(HtmlLinea(l)).Append("</li>");
                sb.Append("</ul>");
            }
            else sb.Append("<p style=\"line-height: normal;\">").Append(string.Join("<br>", b.Lineas.Select(HtmlLinea))).Append("</p>");
        }
        return sb.ToString();
    }

    private static string HtmlLinea(IReadOnlyList<TrozoMensaje> linea)
    {
        var sb = new StringBuilder();
        foreach (var t in linea)
        {
            // Solo lo imprescindible: los acentos y los emojis van tal cual, que es como llegan bien.
            var texto = t.Texto.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
            sb.Append(t.Negrita ? "<strong>" + texto + "</strong>" : texto);
        }
        return sb.ToString().Replace("</strong><strong>", "");
    }

    /// <summary>El cuerpo como texto sin marcas, con los datos del piso puestos (para ver cuánto ocupa o copiarlo sin formato).</summary>
    public static string TextoPlano(string? cuerpo, IReadOnlyDictionary<string, string>? datos = null) =>
        string.Join("\n\n", Bloques(cuerpo, datos).Select(b => string.Join("\n", b.Lineas.Select(l => (b.Lista ? "• " : "") + string.Concat(l.Select(t => t.Texto))))));

    /// <summary>Huella de lo que se pega en Avaibook: el asunto y el HTML del cuerpo con los datos del piso.</summary>
    public static string Huella(string? asunto, string? cuerpo, IReadOnlyDictionary<string, string>? datos = null) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((asunto ?? "").Trim() + "\n" + Html(cuerpo, datos))));
}

/// <summary>Lo guardado de los mensajes a huéspedes de una sociedad.</summary>
public sealed record EstadoMensajesHuespedes(
    IReadOnlyList<TextoMensajeHuesped> Textos,
    IReadOnlyDictionary<int, IReadOnlyDictionary<string, string>> DatosPiso,
    IReadOnlyList<PegadoMensajeHuesped> Pegados)
{
    private static readonly IReadOnlyDictionary<string, string> SinDatos = new Dictionary<string, string>();

    /// <summary>
    /// El texto propio de los mensajes que envía ProContaVF y que vive en su conexión (3b en la web de huéspedes, 4 en Nuki): la clave existe solo si la
    /// conexión está dada de alta; el valor es nulo si vale el de fábrica.
    /// </summary>
    public IReadOnlyDictionary<string, string?> TextosConexion { get; init; } = new Dictionary<string, string?>();

    /// <summary>Si el texto de un mensaje de ProContaVF se puede guardar: el 1b siempre; 3b y 4, con su conexión dada de alta.</summary>
    public bool ConConexion(string codigo) => codigo == CatalogoMensajesHuespedes.CodigoPersonas || TextosConexion.ContainsKey(codigo);

    /// <summary>El texto propio de un mensaje de ProContaVF; nada si vale el de fábrica.</summary>
    public string? TextoProConta(string codigo)
    {
        var t = codigo == CatalogoMensajesHuespedes.CodigoPersonas
            ? Textos.FirstOrDefault(x => x.Codigo == codigo && x.Idioma == CatalogoMensajesHuespedes.Espanol)?.Cuerpo
            : TextosConexion.GetValueOrDefault(codigo);
        return string.IsNullOrWhiteSpace(t) ? null : t.Replace("\r\n", "\n").Trim();
    }

    /// <summary>Textos propios de un piso (propietario 2026-12-31): mandan sobre el común para ese piso, mensaje e idioma.</summary>
    public IReadOnlyList<(int IdActivo, TextoMensajeHuesped Texto)> TextosPiso { get; init; } = [];

    /// <summary>El texto propio de un piso para un mensaje e idioma; nada si usa el común.</summary>
    public TextoMensajeHuesped? TextoPropio(string codigo, int idActivo, string idioma) =>
        TextosPiso.FirstOrDefault(t => t.IdActivo == idActivo && t.Texto.Codigo == codigo && t.Texto.Idioma == idioma).Texto;

    /// <summary>
    /// El texto de un mensaje en un idioma: con piso, el propio del piso si lo tiene; si no, el común guardado o, si no hay, el de fábrica; nada si está
    /// sin traducir.
    /// </summary>
    public TextoMensajeHuesped? Texto(string codigo, string idioma, int? idActivo = null) =>
        (idActivo is int piso ? TextoPropio(codigo, piso, idioma) : null)
        ?? Textos.FirstOrDefault(t => t.Codigo == codigo && t.Idioma == idioma) ?? CatalogoMensajesHuespedes.DeFabrica(codigo, idioma);

    public IReadOnlyDictionary<string, string> Datos(int idActivo) => DatosPiso.GetValueOrDefault(idActivo, SinDatos);

    public PegadoMensajeHuesped? Pegado(string codigo, int idActivo, string idioma) =>
        Pegados.FirstOrDefault(p => p.Codigo == codigo && p.IdActivo == idActivo && p.Idioma == idioma);

    /// <summary>Cómo está un mensaje, piso e idioma: sin traducir, sin pegar, cambiado desde que se pegó o al día.</summary>
    public EstadoPegadoMensaje Estado(string codigo, int idActivo, string idioma)
    {
        if (Texto(codigo, idioma, idActivo) is not { } t || string.IsNullOrWhiteSpace(t.Cuerpo)) return EstadoPegadoMensaje.SinTraducir;
        if (Pegado(codigo, idActivo, idioma) is not { } p) return EstadoPegadoMensaje.SinPegar;
        return p.Huella == FormatoMensajeHuesped.Huella(t.Asunto, t.Cuerpo, Datos(idActivo)) ? EstadoPegadoMensaje.AlDia : EstadoPegadoMensaje.Cambiado;
    }
}

/// <summary>
/// Guarda y lee los mensajes a huéspedes (facturacion/reservas/mensajes-a-huespedes): el texto de cada mensaje por idioma, los datos fijos de cada piso
/// y la marca de lo pegado en Avaibook. No envía nada ni habla con Avaibook: sus plantillas se pegan a mano.
/// </summary>
public sealed class ServicioMensajesHuespedes(IBaseDatos bd, IReloj? reloj = null)
{
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    public const int LongitudAsunto = 200;
    public const int LongitudDato = 255;

    public Task<EstadoMensajesHuespedes> LeerAsync(string idSociedad) => bd.EjecutarAsync(async s =>
    {
        var textos = await s.ConsultarAsync(
            "SELECT Codigo, Idioma, Asunto, Cuerpo, FechaCambio FROM TextosMensajesHuespedes WHERE IdSociedad = ?",
            f => new TextoMensajeHuesped((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Idioma") ?? "").Trim(), f.Texto("Asunto") ?? "", f.Texto("Cuerpo") ?? "", f.FechaNula("FechaCambio")), idSociedad);
        var textosPiso = await s.ConsultarAsync(
            "SELECT IdActivo, Codigo, Idioma, Asunto, Cuerpo, FechaCambio FROM TextosMensajesHuespedesPiso WHERE IdSociedad = ?",
            f => (f.Entero("IdActivo"), new TextoMensajeHuesped((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Idioma") ?? "").Trim(), f.Texto("Asunto") ?? "", f.Texto("Cuerpo") ?? "", f.FechaNula("FechaCambio"))), idSociedad);
        var datos = await s.ConsultarAsync(
            "SELECT IdActivo, Clave, Valor FROM DatosPisoMensajes WHERE IdSociedad = ?",
            f => (IdActivo: f.Entero("IdActivo"), Clave: (f.Texto("Clave") ?? "").Trim(), Valor: f.Texto("Valor") ?? ""), idSociedad);
        var pegados = await s.ConsultarAsync(
            "SELECT Codigo, IdActivo, Idioma, FechaPegado, Huella FROM MensajesHuespedesPegados WHERE IdSociedad = ?",
            f => new PegadoMensajeHuesped((f.Texto("Codigo") ?? "").Trim(), f.Entero("IdActivo"), (f.Texto("Idioma") ?? "").Trim(), f.Fecha("FechaPegado"), (f.Texto("Huella") ?? "").Trim()), idSociedad);
        var conexiones = new Dictionary<string, string?>();
        foreach (var (codigo, tabla) in new[] { (CatalogoMensajesHuespedes.CodigoTasa, ServicioWebHuespedes.Tabla), (CatalogoMensajesHuespedes.CodigoPuerta, ServicioNuki.Tabla) })
            if ((await s.ConsultarAsync($"SELECT TextoMensaje FROM {tabla} WHERE IdSociedad = ?", f => f.Texto("TextoMensaje"), idSociedad)) is { Count: > 0 } filas)
                conexiones[codigo] = filas[0];
        return new EstadoMensajesHuespedes(textos,
            datos.GroupBy(d => d.IdActivo).ToDictionary(g => g.Key, g => (IReadOnlyDictionary<string, string>)g.ToDictionary(d => d.Clave, d => d.Valor)),
            pegados) { TextosConexion = conexiones, TextosPiso = textosPiso };
    });

    /// <summary>El texto propio del mensaje 1b (confirmar las personas); nada si vale el de fábrica.</summary>
    internal static async Task<string?> TextoPersonasAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync("SELECT Cuerpo FROM TextosMensajesHuespedes WHERE IdSociedad = ? AND Codigo = ? AND Idioma = ?",
            f => f.Texto("Cuerpo"), idSociedad, CatalogoMensajesHuespedes.CodigoPersonas, CatalogoMensajesHuespedes.Espanol);
        return filas.Count > 0 && !string.IsNullOrWhiteSpace(filas[0]) ? filas[0] : null;
    }

    /// <summary>
    /// Guarda el texto de un mensaje que envía ProContaVF: el 1b en los textos de los mensajes; el 3b y el 4 en su conexión (el mismo «Texto del mensaje»
    /// de Integraciones). Vacío o igual al de fábrica, vuelve a valer el de fábrica. Falso si la conexión no está dada de alta.
    /// </summary>
    public async Task<bool> GuardarTextoProContaAsync(string idSociedad, string codigo, string? texto, string? operador)
    {
        texto = (texto ?? "").Replace("\r\n", "\n").Trim();
        if (texto == CatalogoMensajesHuespedes.DefectoProConta(codigo)) texto = "";
        if (codigo == CatalogoMensajesHuespedes.CodigoPersonas)
        {
            await GuardarTextoAsync(idSociedad, codigo, CatalogoMensajesHuespedes.Espanol, "", texto, operador);
            return true;
        }
        var tabla = codigo == CatalogoMensajesHuespedes.CodigoTasa ? ServicioWebHuespedes.Tabla
            : codigo == CatalogoMensajesHuespedes.CodigoPuerta ? ServicioNuki.Tabla : throw new ArgumentException("No es un mensaje de ProContaVF.", nameof(codigo));
        return await bd.EjecutarAsync(s => s.EjecutarAsync(
            $"UPDATE {tabla} SET TextoMensaje = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdSociedad = ?",
            texto.Length == 0 ? null : texto, SinMilisegundos(_reloj.Ahora), operador, idSociedad)) > 0;
    }

    /// <summary>Guarda el texto de un mensaje en un idioma. Con el cuerpo vacío, borra lo guardado y vuelve a valer el de fábrica (o queda sin traducir).</summary>
    public Task GuardarTextoAsync(string idSociedad, string codigo, string idioma, string? asunto, string? cuerpo, string? operador) => bd.EnTransaccionAsync(async s =>
    {
        asunto = (asunto ?? "").Trim();
        if (asunto.Length > LongitudAsunto) asunto = asunto[..LongitudAsunto];
        cuerpo = (cuerpo ?? "").Replace("\r\n", "\n").Trim();
        await s.EjecutarAsync("DELETE FROM TextosMensajesHuespedes WHERE IdSociedad = ? AND Codigo = ? AND Idioma = ?", idSociedad, codigo, idioma);
        if (cuerpo.Length > 0)
            await s.EjecutarAsync(
                "INSERT INTO TextosMensajesHuespedes (IdSociedad, Codigo, Idioma, Asunto, Cuerpo, FechaCambio, Operador) VALUES (?, ?, ?, ?, ?, ?, ?)",
                idSociedad, codigo, idioma, asunto, cuerpo, SinMilisegundos(_reloj.Ahora), operador);
        return true;
    });

    /// <summary>Guarda el texto propio de un piso para un mensaje e idioma. Con el cuerpo vacío lo borra y el piso vuelve al texto común.</summary>
    public Task GuardarTextoPisoAsync(string idSociedad, int idActivo, string codigo, string idioma, string? asunto, string? cuerpo, string? operador) => bd.EnTransaccionAsync(async s =>
    {
        asunto = (asunto ?? "").Trim();
        if (asunto.Length > LongitudAsunto) asunto = asunto[..LongitudAsunto];
        cuerpo = (cuerpo ?? "").Replace("\r\n", "\n").Trim();
        await s.EjecutarAsync("DELETE FROM TextosMensajesHuespedesPiso WHERE IdActivo = ? AND Codigo = ? AND Idioma = ?", idActivo, codigo, idioma);
        if (cuerpo.Length > 0)
            await s.EjecutarAsync(
                "INSERT INTO TextosMensajesHuespedesPiso (IdSociedad, IdActivo, Codigo, Idioma, Asunto, Cuerpo, FechaCambio, Operador) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                idSociedad, idActivo, codigo, idioma, asunto, cuerpo, SinMilisegundos(_reloj.Ahora), operador);
        return true;
    });

    /// <summary>Guarda un dato fijo de un piso; vacío, lo borra.</summary>
    public Task GuardarDatoPisoAsync(string idSociedad, int idActivo, string clave, string? valor) => bd.EnTransaccionAsync(async s =>
    {
        valor = (valor ?? "").Trim();
        if (valor.Length > LongitudDato) valor = valor[..LongitudDato];
        await s.EjecutarAsync("DELETE FROM DatosPisoMensajes WHERE IdActivo = ? AND Clave = ?", idActivo, clave);
        if (valor.Length > 0)
            await s.EjecutarAsync("INSERT INTO DatosPisoMensajes (IdSociedad, IdActivo, Clave, Valor, FechaCambio) VALUES (?, ?, ?, ?, ?)",
                idSociedad, idActivo, clave, valor, SinMilisegundos(_reloj.Ahora));
        return true;
    });

    /// <summary>Apunta que un mensaje, piso e idioma está pegado en Avaibook con el texto de ahora (su huella).</summary>
    public Task MarcarPegadoAsync(string idSociedad, string codigo, int idActivo, string idioma, string huella, string? operador) => bd.EnTransaccionAsync(async s =>
    {
        await s.EjecutarAsync("DELETE FROM MensajesHuespedesPegados WHERE IdActivo = ? AND Codigo = ? AND Idioma = ?", idActivo, codigo, idioma);
        await s.EjecutarAsync(
            "INSERT INTO MensajesHuespedesPegados (IdSociedad, Codigo, IdActivo, Idioma, FechaPegado, Huella, Operador) VALUES (?, ?, ?, ?, ?, ?, ?)",
            idSociedad, codigo, idActivo, idioma, SinMilisegundos(_reloj.Ahora), huella, operador);
        return true;
    });

    /// <summary>Quita la marca de pegado (se marcó por error o se borró la plantilla en Avaibook).</summary>
    public Task DesmarcarPegadoAsync(int idActivo, string codigo, string idioma) => bd.EjecutarAsync(s =>
        s.EjecutarAsync("DELETE FROM MensajesHuespedesPegados WHERE IdActivo = ? AND Codigo = ? AND Idioma = ?", idActivo, codigo, idioma));

    private static DateTime SinMilisegundos(DateTime d) => new(d.Year, d.Month, d.Day, d.Hour, d.Minute, d.Second);
}
