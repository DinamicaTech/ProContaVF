using ProConta.Automatizaciones;
using ProConta.Inicio.Salud;

namespace ProConta.Automatizaciones.Tests;

/// <summary>Reglas sin BD del motor de automatizaciones (docs/plataforma/automatizaciones.md): horarios, acción de prueba, asuntos y tarea de Windows.</summary>
[Trait("Area", "Automatizaciones")]
public sealed class ReglasAutomatizacionesTests
{
    private static readonly DateTime Ahora = new(2026, 12, 23, 10, 37, 0); // miércoles

    [Fact]
    public void El_latido_va_por_cuartos_de_hora()
    {
        Assert.Equal(new DateTime(2026, 12, 23, 10, 30, 0), Horario.CadaLatido.InicioPeriodo(Ahora));
        Assert.Equal(new DateTime(2026, 12, 23, 10, 45, 0), Horario.CadaLatido.InicioSiguiente(Ahora));
    }

    [Fact]
    public void Cada_dia_antes_de_su_hora_sigue_en_el_periodo_de_ayer()
    {
        var h = new Horario(TipoHorario.CadaDia, new TimeSpan(11, 0, 0));
        Assert.Equal(new DateTime(2026, 12, 22, 11, 0, 0), h.InicioPeriodo(Ahora));
        Assert.Equal(new DateTime(2026, 12, 23, 11, 0, 0), h.InicioSiguiente(Ahora));
    }

    [Fact]
    public void Cada_semana_y_cada_mes_calculan_su_periodo()
    {
        var lunes = new Horario(TipoHorario.CadaSemana, new TimeSpan(8, 0, 0), DiaSemana: 1);
        Assert.Equal(new DateTime(2026, 12, 21, 8, 0, 0), lunes.InicioPeriodo(Ahora));
        var dia1 = new Horario(TipoHorario.CadaMes, new TimeSpan(7, 0, 0), DiaMes: 1);
        Assert.Equal(new DateTime(2026, 12, 1, 7, 0, 0), dia1.InicioPeriodo(Ahora));
        Assert.Equal(new DateTime(2027, 1, 1, 7, 0, 0), dia1.InicioSiguiente(Ahora));
    }

    [Fact]
    public void Toca_si_nunca_se_hizo_o_se_dejo_al_dia_antes_del_periodo()
    {
        var h = new Horario(TipoHorario.CadaHora);
        Assert.True(h.Toca(null, Ahora));
        Assert.True(h.Toca(new DateTime(2026, 12, 23, 9, 59, 0), Ahora));
        Assert.False(h.Toca(new DateTime(2026, 12, 23, 10, 5, 0), Ahora));
    }

    [Fact]
    public async Task La_accion_de_prueba_recoge_los_latidos_atrasados()
    {
        var a = new AccionPrueba();
        var cfg = new ConfiguracionAccion(NivelAutomatizacion.Automatica, Horario.CadaLatido, false);
        var inicio = Horario.CadaLatido.InicioPeriodo(Ahora);
        var alDia = await a.PendienteAsync(new ContextoAccion(null!, "T01", new("x"), Ahora, cfg, inicio.AddMinutes(1), inicio), default);
        Assert.Null(alDia);
        var atrasada = await a.PendienteAsync(new ContextoAccion(null!, "T01", new("x"), Ahora, cfg, Ahora.AddHours(-1), inicio), default);
        Assert.Equal(4, atrasada!.Cantidad);
    }

    [Fact]
    public void Solo_simular_un_envio_emite()
    {
        var a = new AccionPrueba();
        Assert.False(a.EmiteOEnvia(null));
        Assert.False(a.EmiteOEnvia(nameof(ModoPrueba.Fallar)));
        Assert.True(a.EmiteOEnvia(nameof(ModoPrueba.SimularEnvio)));
    }

    [Fact]
    public void Los_asuntos_son_fijos_por_accion()
    {
        Assert.Equal("[ProContaVF] Acción de prueba: hecho", AsuntosAutomatizaciones.De(ResultadoAutomatizacion.Hecho, "Acción de prueba"));
        Assert.Equal("[ProContaVF] Acción de prueba: preparado, falta tu revisión", AsuntosAutomatizaciones.De(ResultadoAutomatizacion.Preparado, "Acción de prueba"));
        Assert.Equal("[ProContaVF] FALLO · Acción de prueba", AsuntosAutomatizaciones.De(ResultadoAutomatizacion.Fallo, "Acción de prueba"));
        Assert.Equal(2, AsuntosAutomatizaciones.Todos("X", emiteOEnvia: false).Count);
        Assert.Equal(3, AsuntosAutomatizaciones.Todos("X", emiteOEnvia: true).Count);
    }

    [Fact]
    public void El_nombre_de_la_tarea_distingue_la_instalacion()
    {
        var pruebas = TareaWindows.Nombre(@"C:\copias\ProConta-01.accdb", esPruebas: true);
        var otra = TareaWindows.Nombre(@"C:\otra\ProConta-01.accdb", esPruebas: true);
        Assert.StartsWith("ProContaVF Automatizaciones - Pruebas - ProConta-01 - ", pruebas);
        Assert.NotEqual(pruebas, otra);
        Assert.Contains(" - Produccion - ", TareaWindows.Nombre(@"C:\copias\ProConta-01.accdb", esPruebas: false));
        Assert.Equal(pruebas, TareaWindows.Nombre(@"c:\COPIAS\ProConta-01.accdb", esPruebas: true));
    }

    [Fact]
    public void La_tarea_despierta_cada_15_minutos_y_al_iniciar_sesion_sin_contrasena()
    {
        var xml = TareaWindows.Xml(@"C:\P\Agente\ProContaAgente.exe", @"C:\d\b.accdb", @"EQUIPO\ana", new DateTime(2026, 12, 23, 10, 0, 0), "d");
        Assert.Contains("<Interval>PT15M</Interval>", xml);
        Assert.Contains("<LogonTrigger>", xml);
        Assert.Contains("<LogonType>InteractiveToken</LogonType>", xml);
        Assert.Contains("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>", xml);
        Assert.Contains("<Arguments>--bd \"C:\\d\\b.accdb\"</Arguments>", xml);
        Assert.DoesNotContain("Password", xml);
        Assert.Equal((@"C:\P\Agente\ProContaAgente.exe", "--bd \"C:\\d\\b.accdb\""), TareaWindows.Accion(xml));
    }

    [Fact]
    public void Una_tarea_que_no_existe_no_es_un_error()
    {
        // Las llamadas dinámicas a COM traducen «no existe» a FileNotFoundException, no a COMException: así falló la pantalla el 2026-12-23.
        Assert.True(TareaWindows.NoExiste(new FileNotFoundException()));
        Assert.True(TareaWindows.NoExiste(new DirectoryNotFoundException()));
        Assert.True(TareaWindows.NoExiste(new System.Runtime.InteropServices.COMException("", unchecked((int)0x80070002))));
        Assert.False(TareaWindows.NoExiste(new UnauthorizedAccessException()));
        // Contra el Programador de tareas real, solo lectura: una tarea con un nombre que no existe.
        var estado = TareaWindows.Consultar("ProContaVF Automatizaciones - Prueba - no existe " + Guid.NewGuid().ToString("N"), @"C:\P\Agente\ProContaAgente.exe", @"C:\d\b.accdb");
        Assert.Equal(SituacionTarea.NoExiste, estado.Situacion);
    }

    private static LineaHistorial Linea(ResultadoAutomatizacion r, EstadoPreparado? e = null) =>
        new(1, "T01", "PRUEBA", Ahora, Ahora, "Agente", r, "texto", [], r == ResultadoAutomatizacion.Fallo ? new("falló", "porque", "haz esto") : null,
            null, 1, null, null, e, null, null, null, null);

    [Fact]
    public void Inicio_avisa_de_fallos_preparados_pausa_y_atraso()
    {
        
        var sano = new SaludAutomatizaciones(["Acción de prueba"], new EstadoAutomatizaciones(false, null, null, Ahora.AddMinutes(-10), "PC", "PC"), []);
        Assert.Empty(RevisionAutomatizaciones.Evaluar(sano, Ahora).Elementos);

        var mal = new SaludAutomatizaciones(["Acción de prueba"], new EstadoAutomatizaciones(true, Ahora.AddDays(-1), "ana", Ahora.AddHours(-3), "PC", "PC"),
            [("Acción de prueba", Linea(ResultadoAutomatizacion.Fallo)), ("Acción de prueba", Linea(ResultadoAutomatizacion.Preparado, EstadoPreparado.Pendiente))]);
        var claves = RevisionAutomatizaciones.Evaluar(mal, Ahora).Elementos.Select(e => e.Clave).ToList();
        Assert.Contains(claves, c => c.Contains("pausa"));
        Assert.DoesNotContain(claves, c => c.Contains("atraso")); // en pausa, el aviso de la pausa ya lo explica
        Assert.Contains(claves, c => c.StartsWith("automatizacion-fallo-"));
        Assert.Contains(claves, c => c.Contains("prepar"));
    }

    [Fact]
    public void Inicio_avisa_si_el_agente_va_atrasado()
    {
        var atrasado = new SaludAutomatizaciones(["Acción de prueba"], new EstadoAutomatizaciones(false, null, null, Ahora.AddHours(-3), "PC", "PC"), []);
        Assert.Equal("automatizaciones-atraso", Assert.Single(RevisionAutomatizaciones.Evaluar(atrasado, Ahora).Elementos).Clave);
    }

    [Fact]
    public void Sin_acciones_activas_Inicio_no_avisa_del_agente_parado()
    {
        var nada = new SaludAutomatizaciones([], EstadoAutomatizaciones.Vacio, []);
        Assert.Empty(RevisionAutomatizaciones.Evaluar(nada, Ahora).Elementos);
    }

    [Fact]
    public void La_marca_del_asunto_lleva_la_ejecucion_y_su_clave()
    {
        var clave = ClaveRespuesta.Nueva();
        Assert.Matches("^[A-HJ-NP-Z2-9]{10}$", clave);
        Assert.NotEqual(clave, ClaveRespuesta.Nueva());
        var asunto = "RE: Re: ProContaVF · algo · preparado " + ClaveRespuesta.Marca(42, clave);
        Assert.Equal((42, clave), ClaveRespuesta.Leer(asunto));
        Assert.Equal((42, clave), ClaveRespuesta.Leer(asunto.ToLowerInvariant()));
        Assert.Null(ClaveRespuesta.Leer("RE: ProContaVF · algo · preparado"));
        Assert.Null(ClaveRespuesta.Leer(null));
    }

    [Theory]
    [InlineData("Sí", true)]
    [InlineData("SI, envíalo", true)]
    [InlineData("ok", true)]
    [InlineData("  Vale.", true)]
    [InlineData("No", false)]
    [InlineData("NO, espera", false)]
    [InlineData("Descartar", false)]
    [InlineData("Siempre", null)]
    [InlineData("¿Qué es esto?", null)]
    [InlineData(null, null)]
    public void La_primera_linea_dice_si_ejecutar_o_descartar(string? linea, bool? esperado) =>
        Assert.Equal(esperado, RespuestasCorreoAutomatizaciones.Orden(linea));

    [Fact]
    public void Los_avisos_de_una_accion_van_a_sus_direcciones()
    {
        var cfg = new ConfiguracionAccion(NivelAutomatizacion.PrepararYAvisar, Horario.CadaLatido, true, null, " ana@example.invalid; Ana@example.invalid ,luis@example.invalid ");
        Assert.Equal(["ana@example.invalid", "luis@example.invalid"], cfg.DestinatariosAvisos);
        Assert.Empty((cfg with { CorreoAvisos = null }).DestinatariosAvisos);
    }
}
