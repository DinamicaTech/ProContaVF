using ProConta.Facturacion.Ventas;
using ProConta.Inicio.Salud;

namespace ProConta.Inicio.Tests;

/// <summary>Avisos de las cerraduras Nuki en Inicio (integraciones/nuki/gestion-cerraduras), sin BD ni Nuki. Datos inventados.</summary>
[Trait("Area", "Inicio")]
public sealed class SaludCerradurasNukiTests
{
    private static readonly DateTime Ahora = new(2026, 12, 26, 17, 0, 0);

    private static CerraduraGuardada C(string id, int? bateria = 80, bool critica = false, bool teclado = false, bool enLinea = true, DateTime? sinConexion = null,
        DateTime? leido = null) =>
        new(1, id, "Piso " + id, 7, true, 1, 3, enLinea, sinConexion, bateria, critica, teclado, "4.3.8", null, null, leido ?? Ahora.AddMinutes(-5));

    [Fact]
    public void Sin_cerraduras_o_sin_leer_no_dice_nada_y_si_todo_va_bien_sale_como_correcta()
    {
        Assert.Same(HallazgosSalud.Nada, RevisionCerradurasNuki.Evaluar(null));
        Assert.Same(HallazgosSalud.Nada, RevisionCerradurasNuki.Evaluar(new SaludCerradurasNuki(Ahora, [], [])));
        var sinLeer = C("A") with { FechaEstado = null };
        Assert.Same(HallazgosSalud.Nada, RevisionCerradurasNuki.Evaluar(new SaludCerradurasNuki(Ahora, [sinLeer], [])));
        var h = RevisionCerradurasNuki.Evaluar(new SaludCerradurasNuki(Ahora, [C("A"), C("B")], []));
        Assert.Empty(h.Elementos);
        Assert.StartsWith("Cerraduras Nuki bien: 2 cerraduras", Assert.Single(h.Correctas).Texto);
        Assert.Contains("cerraduras-nuki", ServicioSalud.Todas.Select(r => r.Clave));
    }

    [Fact]
    public void Bateria_baja_o_critica_y_teclado_bajo_avisan_con_la_hora_de_la_lectura_y_llevan_a_Cerraduras()
    {
        var h = RevisionCerradurasNuki.Evaluar(new SaludCerradurasNuki(Ahora, [C("A", bateria: 18), C("B", bateria: 60, critica: true, teclado: true)], []));
        Assert.Equal(["nuki-bateria-A", "nuki-bateria-B", "nuki-teclado-B"], h.Elementos.Select(e => e.Clave));
        var a = h.Elementos[0];
        Assert.Equal((GravedadSalud.Aviso, PantallaSalud.CerradurasNuki), (a.Gravedad, a.Destino.Pantalla));
        Assert.Contains("18 %", a.Explicacion, StringComparison.Ordinal);
        Assert.Contains("Estado leído de Nuki el 26/12/2026 a las 16:55", a.Explicacion, StringComparison.Ordinal);
        Assert.Equal(GravedadSalud.Atencion, h.Elementos[1].Gravedad);
        Assert.Contains("teclado", h.Elementos[2].Titulo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Sin_conexion_avisa_solo_pasada_una_hora()
    {
        var poco = RevisionCerradurasNuki.Evaluar(new SaludCerradurasNuki(Ahora, [C("A", enLinea: false, sinConexion: Ahora.AddMinutes(-40))], []));
        Assert.Empty(poco.Elementos);
        var mucho = RevisionCerradurasNuki.Evaluar(new SaludCerradurasNuki(Ahora, [C("A", enLinea: false, sinConexion: Ahora.AddMinutes(-75))], []));
        var e = Assert.Single(mucho.Elementos);
        Assert.Equal("nuki-conexion-A", e.Clave);
        Assert.Contains("26/12/2026 a las 15:45", e.Explicacion, StringComparison.Ordinal);
    }

    [Fact]
    public void Las_reservas_de_manana_sin_codigo_son_una_tarea_con_su_cantidad()
    {
        var h = RevisionCerradurasNuki.Evaluar(new SaludCerradurasNuki(Ahora, [C("A")], ["HM1 · Ana", "HM2 · Luis"]));
        var e = Assert.Single(h.Elementos);
        Assert.Equal(("nuki-sin-codigo-20261226", TipoSalud.Tarea, (int?)2, PantallaSalud.CerradurasNuki), (e.Clave, e.Tipo, e.Cantidad, e.Destino.Pantalla));
        Assert.Equal("2 reservas entran mañana sin código de acceso", e.Titulo);
        Assert.Contains("HM1 · Ana", e.Explicacion, StringComparison.Ordinal);
    }
}
