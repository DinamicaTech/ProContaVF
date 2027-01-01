using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// «Probar la conexión» guarda lo que responde el servicio (el número y el nombre de WhatsApp): la ficha se vuelve a leer para enseñarlo, salvo
/// que haya cambios sin guardar (integraciones/whatsapp 2027-01-01: el propietario no veía el número ni el nombre tras probar).
/// </summary>
[Trait("Area", "UIBase")]
public class PruebaConexionRecargaTests
{
    private static readonly ContextoMantenimiento Ctx = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("prueba"));

    private sealed class Conexion : ProveedorBase, IConEstadoConexion
    {
        public string? Numero { get; set; }
        public string Movil { get; set; } = "34600000001";
        public override string Clave => "conexionprueba";
        public override string Titulo => "Conexión de prueba";
        public override string Categoria => "Integraciones";
        public override string Finalidad => "Prueba.";
        public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
        public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
        public override string NombreRegistro => "conexión";
        public override IReadOnlyList<CampoMantenimiento> Campos =>
            [new("Movil", "Móvil") { Ayuda = "Móvil." }, new("Numero", "Número") { Ayuda = "Lo rellena la prueba.", SoloLectura = true }];
        public override IReadOnlyList<ColumnaLista> Columnas => [];
        public override IReadOnlyList<AccionMantenimiento> Acciones => [new("probar", "Probar la conexión", "Prueba.", Modifica: false)];
        public string AccionProbar => "probar";
        public EstadoConexion EstadoGuardado(RegistroMantenimiento r) => new(NivelConexion.SinProbar, "Sin probar", "Sin probar.");

        public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) =>
            Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([new RegistroMantenimiento("T01", new Dictionary<string, object?> { ["Movil"] = Movil, ["Numero"] = Numero })]);
        public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c) => Task.FromResult(Resultado<RegistroMantenimiento>.Correcto(r));
        public override Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento r, ContextoMantenimiento c)
        {
            Numero = "+34 699 31 50 95"; // lo que guarda la prueba en la BD
            return Task.FromResult(Resultado<ResultadoAccion>.Correcto(new ResultadoAccion("Conexión correcta.")));
        }
    }

    private static CampoEdicionVM Campo(PantallaMantenimientoVM p, string clave) => p.Grupos.SelectMany(g => g.Campos).Single(c => c.Clave == clave);

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        for (var i = 0; i < 100 && !condicion(); i++) await Task.Delay(20);
    }

    [Fact]
    public async Task Tras_probar_la_ficha_enseña_lo_que_ha_guardado_la_prueba()
    {
        var conexion = new Conexion();
        var p = new PantallaMantenimientoVM(new ServicioMantenimiento([conexion], () => Task.FromResult(true)), Ctx, (_, _, _, _) => 0, _ => { }, _ => new object());
        await p.IniciarAsync();
        Assert.Equal("", Campo(p, "Numero").Texto);

        p.AccionCommand.Execute("probar");
        await EsperarAsync(() => Campo(p, "Numero").Texto != "");
        Assert.Equal("+34 699 31 50 95", Campo(p, "Numero").Texto);
    }

    [Fact]
    public async Task Con_cambios_sin_guardar_probar_no_los_pierde()
    {
        var conexion = new Conexion();
        var p = new PantallaMantenimientoVM(new ServicioMantenimiento([conexion], () => Task.FromResult(true)), Ctx, (_, _, _, _) => 0, _ => { }, _ => new object());
        await p.IniciarAsync();
        Campo(p, "Movil").Texto = "34600000002";
        Assert.True(p.TieneCambios);

        p.AccionCommand.Execute("probar");
        await EsperarAsync(() => conexion.Numero is not null);
        await Task.Delay(100);
        Assert.Equal("34600000002", Campo(p, "Movil").Texto);
        Assert.True(p.TieneCambios);
    }
}
