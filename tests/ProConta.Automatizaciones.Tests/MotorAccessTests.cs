using System.Globalization;
using ProConta.Automatizaciones;
using ProConta.Correo;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Pruebas.Access;

namespace ProConta.Automatizaciones.Tests;

/// <summary>
/// Criterios de aceptación del motor de automatizaciones (docs/plataforma/automatizaciones.md) sobre una copia de pruebas al esquema del
/// programa, con datos sintéticos y un emisor de correo falso: nunca sale ningún correo real.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Automatizaciones")]
public sealed class MotorAccessTests : IDisposable
{
    private sealed class Reloj(DateTime ahora) : IReloj { public DateTime Ahora { get; set; } = ahora; }

    private sealed class EmisorFalso : IEmisorAvisos
    {
        public List<AvisoAutomatizacion> Enviados { get; } = [];
        public Task<string> EnviarAsync(AvisoAutomatizacion aviso, CancellationToken cancelacion)
        {
            Enviados.Add(aviso);
            return Task.FromResult($"Correo enviado a admin@example.invalid: {AsuntosAutomatizaciones.De(aviso.Linea.Resultado, aviso.Accion)}");
        }
    }

    private sealed class TransporteFalso : ITransporteSmtp
    {
        public List<MensajeTransmision> Enviados { get; } = [];
        public Task<ResultadoTransmision> EnviarAsync(CuentaCorreo cuenta, MensajeTransmision mensaje, CancellationToken cancelacion = default)
        {
            Enviados.Add(mensaje);
            return Task.FromResult(new ResultadoTransmision(ClaseResultado.Aceptado, "Fin", "250 ok", "ok",
                mensaje.Destinatarios.Select(d => new ResultadoDireccion(d.Direccion, ResultadoDestinatario.Aceptado, "250 ok")).ToList()));
        }
        public Task<ResultadoPrueba> ProbarAsync(CuentaCorreo cuenta, CancellationToken cancelacion = default) => Task.FromResult(new ResultadoPrueba(true, "ok"));
    }

    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Reloj _reloj = new(new DateTime(2026, 12, 23, 10, 2, 0));
    private readonly EmisorFalso _emisor = new();
    private readonly Actor _ana = new("ana");

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private MotorAutomatizaciones Motor(string? propietario = null, IEmisorAvisos? avisos = null) => new(Bd, avisos: avisos ?? _emisor, reloj: _reloj, propietario: propietario);
    private RepositorioAutomatizaciones Repo => new(Bd);
    private Task<int> Contar(string sql, params object?[] p) => Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(sql, p), CultureInfo.InvariantCulture));

    private async Task ConfigurarAsync(NivelAutomatizacion nivel, ModoPrueba modo = ModoPrueba.Anotar, Horario? horario = null, bool correoHecho = false)
    {
        if (await Contar("SELECT COUNT(*) FROM Sociedades WHERE IdSociedad = 'T01'") == 0) await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        var accion = new AccionPrueba();
        var e = await Repo.EntradaAsync("T01", accion);
        var r = await Repo.GuardarConfiguracionAsync("T01", accion.Codigo, new ConfiguracionAccion(nivel, horario ?? Horario.CadaLatido, correoHecho,
            modo == ModoPrueba.Anotar ? null : modo.ToString()), e.Version, _ana, _reloj.Ahora, accion.Nombre);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
    }

    private Task<int> LineasAsync() => Contar("SELECT COUNT(*) FROM AutomatizacionesHistorial");

    [Fact]
    public async Task Apagada_no_se_hace_sola()
    {
        await ConfigurarAsync(NivelAutomatizacion.Apagada);
        var r = await Motor().LatidoAsync();
        Assert.Empty(r!.Acciones);
        Assert.Equal(0, await LineasAsync());
        Assert.NotNull((await Repo.EstadoAsync()).UltimoLatido);
    }

    [Fact]
    public async Task El_latido_la_hace_una_vez_y_el_segundo_no_repite()
    {
        await ConfigurarAsync(NivelAutomatizacion.Automatica);
        var primero = await Motor().LatidoAsync();
        Assert.Equal(Desenlace.Hecho, Assert.Single(primero!.Acciones).Desenlace);
        _reloj.Ahora = _reloj.Ahora.AddMinutes(5);
        var segundo = await Motor().LatidoAsync();
        Assert.Empty(segundo!.Acciones);
        Assert.Equal(1, await LineasAsync());
        var linea = Assert.Single(await Repo.HistorialAsync("T01"));
        Assert.Equal(MotorAutomatizaciones.OperadorAgente, linea.Operador);
        Assert.Empty(_emisor.Enviados);
    }

    [Fact]
    public async Task Tras_un_hueco_recoge_lo_atrasado_en_una_sola_vez()
    {
        await ConfigurarAsync(NivelAutomatizacion.Automatica);
        await Motor().LatidoAsync();
        _reloj.Ahora = _reloj.Ahora.AddHours(2);
        var r = await Motor().LatidoAsync();
        Assert.Equal(Desenlace.Hecho, Assert.Single(r!.Acciones).Desenlace);
        var ultima = (await Repo.HistorialAsync("T01"))[0];
        Assert.Contains("8 latidos atrasados", ultima.Texto);
        Assert.Equal(2, await LineasAsync());
    }

    [Fact]
    public async Task Preparar_y_avisar_no_ejecuta_y_espera_la_revision()
    {
        await ConfigurarAsync(NivelAutomatizacion.PrepararYAvisar, ModoPrueba.SimularEnvio);
        var r = await Motor().LatidoAsync();
        Assert.Equal(Desenlace.Preparado, Assert.Single(r!.Acciones).Desenlace);
        var preparado = Assert.Single(await Repo.HistorialAsync("T01"));
        Assert.True(preparado.EsperaRevision);
        Assert.Equal("[ProContaVF] Acción de prueba: preparado, falta tu revisión", AsuntosAutomatizaciones.De(Assert.Single(_emisor.Enviados).Linea.Resultado, "Acción de prueba"));

        _reloj.Ahora = _reloj.Ahora.AddMinutes(30);
        var otra = await Motor().LatidoAsync();
        Assert.Equal(Desenlace.EsperaRevision, Assert.Single(otra!.Acciones).Desenlace);
        Assert.Equal(1, await LineasAsync());

        var ejecutado = await Motor().EjecutarPreparadoAsync(preparado.IdEjecucion, _ana);
        Assert.Equal(Desenlace.Hecho, ejecutado.Valor);
        Assert.False((await Repo.LineaAsync(preparado.IdEjecucion))!.EsperaRevision);
        Assert.False((await Motor().EjecutarPreparadoAsync(preparado.IdEjecucion, _ana)).EsCorrecto);
    }

    [Fact]
    public async Task Descartar_lo_preparado_lo_deja_resuelto()
    {
        await ConfigurarAsync(NivelAutomatizacion.PrepararYAvisar, ModoPrueba.SimularEnvio);
        await Motor().LatidoAsync();
        var preparado = (await Repo.HistorialAsync("T01"))[0];
        Assert.True((await Motor().DescartarPreparadoAsync(preparado.IdEjecucion, _ana)).EsCorrecto);
        Assert.Equal(EstadoPreparado.Descartado, (await Repo.LineaAsync(preparado.IdEjecucion))!.EstadoPreparado);
    }

    [Fact]
    public async Task Un_fallo_deja_una_linea_y_un_correo_y_al_repetirse_suma_intentos()
    {
        await ConfigurarAsync(NivelAutomatizacion.Automatica, ModoPrueba.Fallar);
        var r = await Motor().LatidoAsync();
        Assert.Equal(Desenlace.Fallo, Assert.Single(r!.Acciones).Desenlace);
        var fallo = Assert.Single(await Repo.HistorialAsync("T01"));
        Assert.Equal(ResultadoAutomatizacion.Fallo, fallo.Resultado);
        Assert.NotNull(fallo.Fallo!.QueHacer);
        Assert.Single(_emisor.Enviados);

        for (var i = 0; i < 3; i++)
        {
            _reloj.Ahora = _reloj.Ahora.AddMinutes(15);
            var otra = await Motor().LatidoAsync();
            Assert.Equal(Desenlace.FalloRepetido, Assert.Single(otra!.Acciones).Desenlace);
        }
        var linea = Assert.Single(await Repo.HistorialAsync("T01"));
        Assert.Equal(4, linea.Intentos);
        Assert.Single(_emisor.Enviados);
        Assert.Single(await Repo.PendientesDeAtencionAsync("T01"));
    }

    [Fact]
    public async Task Tras_un_fallo_que_se_arregla_el_aviso_desaparece()
    {
        await ConfigurarAsync(NivelAutomatizacion.Automatica, ModoPrueba.Fallar);
        await Motor().LatidoAsync();
        await ConfigurarAsync(NivelAutomatizacion.Automatica, ModoPrueba.Anotar);
        _reloj.Ahora = _reloj.Ahora.AddMinutes(15);
        await Motor().LatidoAsync();
        Assert.Empty(await Repo.PendientesDeAtencionAsync("T01"));
    }

    [Fact]
    public async Task El_correo_de_hecho_solo_si_se_pide()
    {
        await ConfigurarAsync(NivelAutomatizacion.Automatica, correoHecho: true);
        await Motor().LatidoAsync();
        var aviso = Assert.Single(_emisor.Enviados);
        Assert.Equal(ResultadoAutomatizacion.Hecho, aviso.Linea.Resultado);
        Assert.StartsWith("Correo enviado", (await Repo.HistorialAsync("T01"))[0].Correo);
    }

    [Fact]
    public async Task Dos_ejecuciones_no_trabajan_a_la_vez()
    {
        await ConfigurarAsync(NivelAutomatizacion.Automatica);
        Assert.True(await Repo.TomarTurnoAsync("otro", _reloj.Ahora, MotorAutomatizaciones.DuracionTurno));
        Assert.Null(await Motor("yo").LatidoAsync());
        var ahora = await Motor("yo").EjecutarAhoraAsync("T01", [AccionPrueba.CodigoPrueba], _ana);
        Assert.Equal("Automatizaciones.Ocupado", ahora.Error!.Codigo);
        Assert.Equal(0, await LineasAsync());

        // Un turno caducado (el agente se quedó colgado) no bloquea para siempre.
        _reloj.Ahora = _reloj.Ahora.AddMinutes(31);
        Assert.Single((await Motor("yo").LatidoAsync())!.Acciones);
    }

    [Fact]
    public async Task En_pausa_el_agente_no_hace_nada_y_al_reanudar_si()
    {
        await ConfigurarAsync(NivelAutomatizacion.Automatica);
        await Repo.PausarAsync(true, _ana, _reloj.Ahora);
        var r = await Motor().LatidoAsync();
        Assert.True(r!.Pausada);
        Assert.Equal(0, await LineasAsync());
        await Repo.PausarAsync(false, _ana, _reloj.Ahora);
        Assert.Single((await Motor().LatidoAsync())!.Acciones);
    }

    [Fact]
    public async Task Ejecutar_ahora_no_ejecuta_las_apagadas()
    {
        await ConfigurarAsync(NivelAutomatizacion.Apagada);
        var r = await Motor().EjecutarAhoraAsync("T01", [AccionPrueba.CodigoPrueba], _ana);
        Assert.Equal(Desenlace.Apagada, Assert.Single(r.Valor.Acciones).Desenlace);
        Assert.Contains("Se ha saltado 1 acción apagada", r.Valor.Texto("Ejecutado ahora"));
        Assert.Equal(0, await LineasAsync());
        Assert.Null((await Repo.EntradaAsync("T01", new AccionPrueba())).UltimaEjecucion);
    }

    [Fact]
    public async Task Ejecutar_ahora_hace_lo_pendiente_aunque_este_en_pausa()
    {
        await ConfigurarAsync(NivelAutomatizacion.Automatica);
        await Repo.PausarAsync(true, _ana, _reloj.Ahora);
        var r = await Motor().EjecutarAhoraAsync("T01", [AccionPrueba.CodigoPrueba], _ana);
        Assert.Equal(Desenlace.Hecho, Assert.Single(r.Valor.Acciones).Desenlace);
        Assert.Equal("ana", (await Repo.HistorialAsync("T01"))[0].Operador);
    }

    [Fact]
    public async Task Dos_pantallas_no_pisan_la_configuracion()
    {
        await ConfigurarAsync(NivelAutomatizacion.Apagada);
        var accion = new AccionPrueba();
        var e = await Repo.EntradaAsync("T01", accion);
        var cfg = e.Configuracion with { Nivel = NivelAutomatizacion.Automatica };
        Assert.True((await Repo.GuardarConfiguracionAsync("T01", accion.Codigo, cfg, e.Version, _ana, _reloj.Ahora, accion.Nombre)).EsCorrecto);
        var otra = await Repo.GuardarConfiguracionAsync("T01", accion.Codigo, cfg, e.Version, new Actor("luis"), _reloj.Ahora, accion.Nombre);
        Assert.Equal("Automatizaciones.Cambiada", otra.Error!.Codigo);
    }

    [Fact]
    public async Task El_correo_real_va_a_los_administradores_desde_la_cuenta_del_ejercicio()
    {
        await ConfigurarAsync(NivelAutomatizacion.Automatica, ModoPrueba.Fallar);
        await DatosSinteticos.EjercicioAsync(Bd, 9101, "T01", 2026);
        var (idOperador, idTercero) = await DatosSinteticos.OperadorConTerceroAsync(Bd, "Admin");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Terceros SET Email = 'admin@example.invalid' WHERE IdTercero = ?", idTercero));
        var grupo = await Contar("SELECT COUNT(*) FROM GruposOperadores WHERE Codigo = 'ADMINISTRADORES'") == 0
            ? await DatosSinteticos.GrupoAsync(Bd, "ADMINISTRADORES")
            : await Contar("SELECT MIN(IdGrupoOperadores) FROM GruposOperadores WHERE Codigo = 'ADMINISTRADORES'");
        await DatosSinteticos.MiembroAsync(Bd, idOperador, grupo);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO CuentasCorreo (IdSociedadEjercicio, Activa, Direccion, PuertoSmtp, SeguridadSmtp, PuertoPop3, SeguridadPop3, " +
            "EliminarTrasProcesar, IntervaloRecepcionMinutos, TiempoEsperaSegundos, Version) VALUES (9101, True, 'avisos@example.invalid', 587, 'StartTls', 995, 'Ssl', False, 15, 30, 1)"));
        var transporte = new TransporteFalso();

        await Motor(avisos: new EmisorAvisosCorreo(Bd, transporte, _reloj)).LatidoAsync();

        var enviado = Assert.Single(transporte.Enviados);
        Assert.Equal("[ProContaVF] FALLO · Acción de prueba", enviado.Asunto);
        Assert.Contains(enviado.Destinatarios, d => d.Direccion == "admin@example.invalid");
        Assert.Contains("admin@example.invalid", (await Repo.HistorialAsync("T01"))[0].Correo);
    }
}
