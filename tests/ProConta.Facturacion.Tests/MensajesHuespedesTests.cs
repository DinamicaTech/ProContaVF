using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Mensajes a huéspedes (facturacion/reservas/mensajes-a-huespedes): del cuerpo con marcas sale el HTML que se pega en la plantilla de Avaibook, con
/// los datos fijos del piso puestos; la huella cambia al cambiar el texto o un dato que el mensaje usa, y solo entonces.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class MensajesHuespedesTests
{
    private static readonly Dictionary<string, string> Datos = new() { ["CAJA"] = "0000", ["WIFI_RED"] = "Red <1>", ["PARKING"] = "Plaza 17" };

    [Fact]
    public void ElCuerpoSaleComoLoEscribeElEditorDeAvaibook()
    {
        var html = FormatoMensajeHuesped.Html("Hola #viajero_solo_nombre#:\n\n**Tu reserva**\n\n- Entrada: **#f_entrada#**\n- Salida\n\nRed: {Wifi red}\nCaja: {Código de la caja de llaves}", Datos);
        Assert.Equal(
            "<p style=\"line-height: normal;\">Hola #viajero_solo_nombre#:</p>" +
            "<p style=\"line-height: normal;\"><strong>Tu reserva</strong></p>" +
            "<ul><li>Entrada: <strong>#f_entrada#</strong></li><li>Salida</li></ul>" +
            "<p style=\"line-height: normal;\">Red: Red &lt;1&gt;<br>Caja: 0000</p>", html);
    }

    [Fact]
    public void UnaNegritaSinCerrarSeQuedaComoTexto()
    {
        Assert.Equal("<p style=\"line-height: normal;\">a <strong>b</strong> c **d</p>", FormatoMensajeHuesped.Html("a **b** c **d"));
    }

    [Fact]
    public void LosDatosQueFaltanYLosDesconocidosSeDetectan()
    {
        var cuerpo = "Parking: {Parking}. Teléfono: {Teléfono de ayuda}. {Otra cosa}";
        Assert.Equal(["PARKING", "TELEFONO"], FormatoMensajeHuesped.DatosUsados(cuerpo).Select(d => d.Clave));
        Assert.Equal(["Otra cosa"], FormatoMensajeHuesped.DatosDesconocidos(cuerpo));
        // El dato sin rellenar se queda con sus llaves, para que se vea.
        Assert.Contains("{Teléfono de ayuda}", FormatoMensajeHuesped.Html(cuerpo, Datos));
        Assert.Contains("Plaza 17", FormatoMensajeHuesped.Html(cuerpo, Datos));
    }

    [Fact]
    public void LaHuellaSoloCambiaConLoQueSePega()
    {
        var cuerpo = "Caja: {Código de la caja de llaves}";
        var huella = FormatoMensajeHuesped.Huella("Asunto", cuerpo, Datos);
        Assert.Equal(huella, FormatoMensajeHuesped.Huella(" Asunto ", cuerpo, new Dictionary<string, string>(Datos) { ["PARKING"] = "Otra plaza" }));
        Assert.NotEqual(huella, FormatoMensajeHuesped.Huella("Asunto", cuerpo, new Dictionary<string, string>(Datos) { ["CAJA"] = "1111" }));
        Assert.NotEqual(huella, FormatoMensajeHuesped.Huella("Otro asunto", cuerpo, Datos));
        Assert.NotEqual(huella, FormatoMensajeHuesped.Huella("Asunto", cuerpo + " ya", Datos));
    }

    [Fact]
    public void LosTextosDeFabricaSoloUsanDatosYParametrosDelCatalogo()
    {
        var parametros = CatalogoMensajesHuespedes.Parametros.Select(p => "#" + p.Parametro + "#").ToHashSet();
        foreach (var m in CatalogoMensajesHuespedes.Mensajes.Where(m => m.DeAvaibook))
        {
            var es = CatalogoMensajesHuespedes.DeFabrica(m.Codigo, CatalogoMensajesHuespedes.Espanol);
            Assert.NotNull(es);
            Assert.False(string.IsNullOrWhiteSpace(es.Asunto));
            Assert.DoesNotContain('#', es.Asunto);
            Assert.Empty(FormatoMensajeHuesped.DatosDesconocidos(es.Cuerpo));
            foreach (var t in FormatoMensajeHuesped.Bloques(es.Cuerpo).SelectMany(b => b.Lineas).SelectMany(l => l).Where(t => t.Parametro))
                Assert.Contains(t.Texto, parametros);
        }
        Assert.All(CatalogoMensajesHuespedes.Mensajes.Where(m => !m.DeAvaibook), m => Assert.False(string.IsNullOrWhiteSpace(m.Explicacion)));
    }
}
