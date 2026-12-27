using ProConta.Inicio.Salud;

namespace ProConta.Inicio.Tests;

/// <summary>Aviso de WhatsApp sin leer en Inicio (integraciones/whatsapp E3), sin BD. Datos inventados.</summary>
[Trait("Area", "Inicio")]
public sealed class SaludWhatsAppTests
{
    [Fact]
    public void Sin_WhatsApp_no_dice_nada_y_sin_pendientes_sale_como_correcta()
    {
        Assert.Same(HallazgosSalud.Nada, RevisionWhatsAppSinLeer.Evaluar(null));
        Assert.Single(RevisionWhatsAppSinLeer.Evaluar([]).Correctas);
    }

    [Fact]
    public void Cuenta_los_mensajes_y_los_numeros_sin_asignar_y_abre_la_pantalla()
    {
        var h = RevisionWhatsAppSinLeer.Evaluar([new("Ana García", 2, false), new("+34611111111", 1, true), new("John", 1, false), new("Luis", 3, false)]);
        var e = Assert.Single(h.Elementos);
        Assert.Equal("7 WhatsApp sin leer", e.Titulo);
        Assert.Equal(7, e.Cantidad);
        Assert.Equal("Ana García (2), +34611111111 (1), John (1) y 1 más. Uno es de un número sin asignar.", e.Explicacion);
        Assert.Equal(PantallaSalud.WhatsApp, e.Destino.Pantalla);
        Assert.Equal("Un WhatsApp sin leer", Assert.Single(RevisionWhatsAppSinLeer.Evaluar([new("Ana", 1, false)]).Elementos).Titulo);
    }
}
