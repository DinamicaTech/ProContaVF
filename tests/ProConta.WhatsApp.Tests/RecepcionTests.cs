using ProConta.WhatsApp;

namespace ProConta.WhatsApp.Tests;

/// <summary>Recepción (integraciones/whatsapp E3): cómo se lee cada tipo de mensaje del intermediario, a quién se asigna y la ventana de 24 horas.</summary>
[Trait("Area", "WhatsApp")]
public sealed class RecepcionTests
{
    private static string Json(string mensaje, string? fichero = null) =>
        "{\"contacts\":[{\"profile\":{\"name\":\"Ana\"},\"wa_id\":\"34600000001\"}],\"message\":{\"from\":\"34600000001\",\"id\":\"wamid.X\",\"timestamp\":\"1798358400\"," +
        mensaje + "}" + (fichero is null ? "" : ",\"fichero\":\"" + fichero + "\"") + "}";

    [Theory]
    [InlineData("\"type\":\"text\",\"text\":{\"body\":\"Hola\"}", "Texto", "Hola")]
    [InlineData("\"type\":\"image\",\"image\":{\"id\":\"1\",\"caption\":\"El contador\"}", "Imagen", "[Imagen]\nEl contador")]
    [InlineData("\"type\":\"document\",\"document\":{\"id\":\"1\",\"filename\":\"nomina.pdf\"}", "Documento", "[Documento] nomina.pdf")]
    [InlineData("\"type\":\"audio\",\"audio\":{\"id\":\"1\",\"voice\":true}", "Audio", "[Nota de voz]")]
    [InlineData("\"type\":\"reaction\",\"reaction\":{\"message_id\":\"wamid.Y\",\"emoji\":\"👍\"}", "Reaccion", "[Ha reaccionado con 👍 a un mensaje]")]
    [InlineData("\"type\":\"button\",\"button\":{\"text\":\"Sí, confirmo\",\"payload\":\"SI\"}", "Texto", "Sí, confirmo")]
    [InlineData("\"type\":\"interactive\",\"interactive\":{\"type\":\"button_reply\",\"button_reply\":{\"id\":\"1\",\"title\":\"Llegaré tarde\"}}", "Texto", "Llegaré tarde")]
    [InlineData("\"type\":\"location\",\"location\":{\"latitude\":41.38,\"longitude\":2.17,\"name\":\"Piso\"}", "Ubicacion", "[Ubicación] Piso 41.38, 2.17")]
    [InlineData("\"type\":\"order\",\"order\":{}", "Otro", "[Mensaje de tipo «order» que el programa todavía no enseña; míralo en el móvil de la sociedad]")]
    public void Lee_cada_tipo_de_mensaje(string mensaje, string tipo, string texto)
    {
        var m = RepositorioRecepcionWhatsApp.Leer(Json(mensaje));
        Assert.NotNull(m);
        Assert.Equal(tipo, m!.Tipo);
        Assert.Equal(texto, m.Texto);
        Assert.Equal("34600000001", m.Movil);
        Assert.Equal("Ana", m.NombrePerfil);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1798358400).LocalDateTime, m.Fecha);
    }

    [Fact]
    public void Lo_que_no_se_entiende_se_ignora()
    {
        Assert.Null(RepositorioRecepcionWhatsApp.Leer("no es json"));
        Assert.Null(RepositorioRecepcionWhatsApp.Leer("""{"message":{"type":"text"}}"""));
        Assert.Equal("entrantes/x.pdf", RepositorioRecepcionWhatsApp.Leer(Json("\"type\":\"document\",\"document\":{\"id\":\"1\"}", "entrantes/x.pdf"))!.Fichero);
    }

    private static readonly ReservaWhatsApp Pasada = new(1, "John", "HM1", null, new DateTime(2026, 6, 1), new DateTime(2026, 6, 5), "+44 7700 900123");
    private static readonly ReservaWhatsApp Proxima = new(2, "John", "HM2", null, new DateTime(2027, 1, 2), new DateTime(2027, 1, 4), "0044 7700 900123");

    [Fact]
    public void Se_asigna_por_el_numero()
    {
        var fecha = new DateTime(2026, 12, 27);
        var previas = new Dictionary<string, (int?, int?)> { ["34699999999"] = (7, null) };
        var telefonos = new List<AsignadorWhatsApp.TelefonoTercero>
        {
            new(1, "34600000001", false),
            new(2, "34600000002", true), new(3, "34600000002", false),
            new(4, "34600000003", false), new(5, "34600000003", false),
            new(6, "447700900123", false),
        };
        Assert.Equal((7, (int?)null), AsignadorWhatsApp.Asignar("34699999999", fecha, previas, telefonos, []));
        Assert.Equal((1, (int?)null), AsignadorWhatsApp.Asignar("34600000001", fecha, previas, telefonos, []));
        // Dos terceros con el mismo número: gana el de la casilla WhatsApp; si ninguno o los dos, sin asignar.
        Assert.Equal((2, (int?)null), AsignadorWhatsApp.Asignar("34600000002", fecha, previas, telefonos, []));
        Assert.Equal(((int?)null, (int?)null), AsignadorWhatsApp.Asignar("34600000003", fecha, previas, telefonos, []));
        // Sin tercero, la reserva más cercana al mensaje con ese móvil del titular.
        Assert.Equal(((int?)null, (int?)2), AsignadorWhatsApp.Asignar("447700900123", fecha, previas, telefonos.Take(5).ToList(), [Pasada, Proxima]));
        Assert.Equal(((int?)null, (int?)null), AsignadorWhatsApp.Asignar("34611111111", fecha, previas, telefonos, [Pasada, Proxima]));
    }

    [Fact]
    public void La_ventana_de_24_horas_cuenta_desde_su_ultimo_mensaje()
    {
        var ultimo = new DateTime(2026, 12, 27, 9, 0, 0);
        Assert.Equal(TimeSpan.FromHours(20), Ventana24h.Restante(ultimo, ultimo.AddHours(4)));
        Assert.Contains("20 h 0 min", Ventana24h.Texto(ultimo, ultimo.AddHours(4)));
        Assert.Contains("45 min", Ventana24h.Texto(ultimo, ultimo.AddHours(23).AddMinutes(15)));
        Assert.Null(Ventana24h.Restante(ultimo, ultimo.AddHours(24)));
        Assert.Contains("solo puedes escribirle con una plantilla", Ventana24h.Texto(ultimo, ultimo.AddHours(30)));
        Assert.Contains("todavía no te ha escrito", Ventana24h.Texto(null, ultimo));
    }

    [Fact]
    public void La_conversacion_se_enseña_con_el_mejor_nombre()
    {
        var c = new ConversacionWhatsApp("34611111111", null, null, null, null, null, "Hola", DateTime.Now, false, EstadoMensajeWhatsApp.Recibido, 1, DateTime.Now);
        Assert.Equal("+34 611 111 111", c.Nombre);
        Assert.Equal("Ana", (c with { NombrePerfil = "Ana" }).Nombre);
        Assert.Equal("John", (c with { IdReserva = 2, DescripcionReserva = "John · 02/01/2027" }).Nombre);
        Assert.Equal("Ana García", (c with { IdTercero = 1, NombreTercero = "Ana García", NombrePerfil = "Ana" }).Nombre);
        Assert.True(c.SinAsignar);
    }
}
