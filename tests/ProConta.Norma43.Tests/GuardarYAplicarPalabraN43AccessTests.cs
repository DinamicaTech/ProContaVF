using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Plantillas;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;
using ProConta.Norma43.UI.VistaModelos;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.UI.Base.Controles;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Aplicar una palabra clave tras crearla o corregirla (norma43/asignacion-cuentas/guardar-y-aplicar) contra una copia de pruebas con datos
/// inventados: recuento de líneas en que encaja, la pregunta también desde una línea contabilizada, la lista previa y «Aplicar a todas».
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Norma43")]
public sealed class GuardarYAplicarPalabraN43AccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private readonly Dictionary<string, int> _identidades = [];

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ServicioLineasN43 Servicio => new(Bd);
    private ServicioConciliacionN43 Conciliacion => new(Bd, new MotorAsientosAccess(Bd), new ServicioPlantillasAsiento(Bd));

    private static Mov M(int dia, decimal importe, bool cargo, string concepto) => new(new DateTime(2026, 3, dia), importe, cargo, concepto, Comun: "02");

    /// <summary>
    /// Sociedad T01 (2026) con un banco y cuatro movimientos: [0] luz sin cuenta, [1] luz con la cuenta de la palabra «HOGAR 02» y contabilizada,
    /// [2] luz con la 6290001 puesta a mano y [3] un cobro que no tiene nada que ver. Devuelve los Id de las líneas y el de la palabra «HOGAR 02».
    /// </summary>
    private async Task<(int[] Ids, int Hogar02)> PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var catalogo = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("5720001", "Banco uno ficticio"), ("6280001", "Suministros ficticios"), ("6290001", "Otros servicios ficticios") })
        {
            var c = await catalogo.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, EntidadOriginal, Oficina, Cuenta, Divisa, Nombre, Activa) VALUES (?, ?, ?, ?, ?, ?, ?)",
                "T01", "0049", "1500", "0012345678", "EUR", "Banco uno ficticio", true);
            var id = await s.UltimoIdAsync();
            return await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, FechaDesde) VALUES (?, ?, ?)",
                id, _identidades["5720001"], new DateTime(2000, 1, 1));
        });
        Mov[] movs = [M(2, 80.10m, true, "RECIBO LUZ FICTICIA HOGAR 01"), M(3, 82.40m, true, "RECIBO LUZ FICTICIA HOGAR 02"),
            M(4, 79.95m, true, "RECIBO LUZ FICTICIA HOGAR 03"), M(5, 500m, false, "TRANSFERENCIA DE CLIENTE FICTICIO")];
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", movs.Min(m => m.Fecha), movs.Max(m => m.Fecha), 1000m, "EMPRESA FICTICIA", movs).Bytes();
        Assert.Equal(VeredictoImportacion.Importable, (await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, "uno.n43", null, _actor)).Veredicto);
        var ids = (await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdLineaExtractoBancario FROM LineasExtractoBancario ORDER BY OrdinalMovimiento", f => f.Entero("IdLineaExtractoBancario")))).ToArray();

        var linea1 = await LineaAsync(ids[1]);
        var hogar02 = await Servicio.GuardarPalabraAsync("T01", linea1, new EdicionPalabraClaveN43(null, "0049", "H", "HOGAR 02", null, _identidades["6280001"], null));
        Assert.True(hogar02.EsCorrecto);
        Assert.Single((await Servicio.AsignarCuentaAsync("T01", [ids[2]], _identidades["6290001"], _actor)).Hechas);
        Assert.Equal(1, (await new AsignadorCuentasN43(Bd).AsignarAsync(_ctx)).Asignadas);
        Assert.Equal(1, (await Conciliacion.ContabilizarLineasAsync("T01", [ids[1]], _actor)).Hechas);
        return (ids, hogar02.Valor);
    }

    private async Task<LineaN43> LineaAsync(int id) => Assert.Single(await new ConsultaLineasN43(Bd).LineasAsync("T01", [2026], [id]));

    private Task<int> ContarAsync(string sql, params object?[] p) => Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(sql, p), CultureInfo.InvariantCulture));

    [Fact]
    public async Task El_recuento_separa_las_lineas_sin_cuenta_con_otra_cuenta_y_con_la_suya()
    {
        var (ids, _) = await PrepararAsync();
        var nueva = await Servicio.GuardarPalabraAsync("T01", await LineaAsync(ids[0]), new EdicionPalabraClaveN43(null, "0049", "H", "RECIBO LUZ", null, _identidades["6290001"], null));

        var e = await Servicio.EncajesAsync("T01", nueva.Valor);

        Assert.Equal([ids[0]], e.SinCuenta);
        Assert.Equal([ids[1]], e.ConOtra);
        // La puesta a mano con su misma cuenta cuenta como «ya con esta».
        Assert.Equal([ids[2]], e.ConEsta);
        Assert.Equal(3, e.Total);
        Assert.StartsWith("Encaja con 3 líneas: 1 sin cuenta", e.Texto, StringComparison.Ordinal);
        Assert.Equal(0, (await Servicio.EncajesAsync("T01", 999999)).Total);
    }

    [Fact]
    public async Task Aplicar_a_todas_pone_la_cuenta_nueva_a_las_lineas_de_la_palabra_y_regenera_su_asiento()
    {
        var (ids, hogar02) = await PrepararAsync();
        var linea1 = await LineaAsync(ids[1]);
        Assert.True((await Servicio.GuardarPalabraAsync("T01", linea1, new EdicionPalabraClaveN43(hogar02, "0049", "H", "HOGAR 02", null, _identidades["6290001"], null))).EsCorrecto);

        var suyas = await Servicio.LineasDePalabraAsync("T01", hogar02);
        Assert.Equal([ids[1]], suyas);
        Assert.Empty(await Servicio.BloqueosAsync("T01", suyas));
        var r = await Servicio.AplicarCuentaDePalabraAsync("T01", hogar02, suyas, _actor);
        Assert.Equal([ids[1]], r.Hechas);
        Assert.Equal([ids[1]], r.Recontabilizar);
        Assert.Equal(1, (await Conciliacion.ContabilizarLineasAsync("T01", r.Recontabilizar, _actor)).Hechas);

        var despues = await LineaAsync(ids[1]);
        var destino = Assert.Single(despues.Destinos);
        Assert.Equal(("6290001", AsignadorCuentasN43.Origen, "HOGAR 02"), (destino.Cuenta, destino.Origen, destino.PalabraClave));
        Assert.NotNull(despues.IdAsiento);
        // El asiento regenerado lleva la cuenta nueva y cuadra.
        var (debe, haber, con6290) = await Bd.EjecutarAsync(async s =>
        {
            var apuntes = await s.ConsultarAsync("SELECT ImporteDebe, ImporteHaber, CuentaContable FROM Apuntes WHERE IdAsiento = ?",
                f => (Debe: f.EsNulo("ImporteDebe") ? 0m : f.Decimal("ImporteDebe"), Haber: f.EsNulo("ImporteHaber") ? 0m : f.Decimal("ImporteHaber"), Cuenta: (f.Texto("CuentaContable") ?? "").Trim()), despues.IdAsiento!.Value);
            return (apuntes.Sum(a => a.Debe), apuntes.Sum(a => a.Haber), apuntes.Any(a => a.Cuenta == "6290001"));
        });
        Assert.Equal(debe, haber);
        Assert.True(con6290);
        // La puesta a mano no era de la palabra clave: no está en la lista ni cambia.
        Assert.Equal(ServicioLineasN43.OrigenManual, Assert.Single((await LineaAsync(ids[2])).Destinos).Origen);
    }

    private sealed class Dialogos(Action<PalabrasClaveN43VM> palabras, Func<IReadOnlyList<OpcionMensaje>, int> elegir, Func<RevisionLineasN43VM, bool> revisar,
        CuentaElegidaN43? cuenta) : IDialogosLineasN43
    {
        public List<IReadOnlyList<OpcionMensaje>> Preguntas { get; } = [];
        public List<RevisionLineasN43VM> Revisiones { get; } = [];
        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones)
        {
            Preguntas.Add(opciones);
            return elegir(opciones);
        }
        public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
            throw new InvalidOperationException(string.Join(" ", errores.Select(e => e.TextoOperador())));
        public string? PedirMotivo(string titulo, string explicacion, string textoBoton) => null;
        public CuentaElegidaN43? ElegirCuenta(ContextoSociedadEjercicio ejercicio, string titulo, string? texto) => cuenta;
        public void VerPropuesta(PropuestaLineaN43 propuesta) { }
        public void PalabrasClave(PalabrasClaveN43VM vm) => palabras(vm);
        public bool RevisarLineas(RevisionLineasN43VM vm)
        {
            Revisiones.Add(vm);
            return revisar(vm);
        }
    }

    private static int Opcion(IReadOnlyList<OpcionMensaje> opciones, string inicio) =>
        opciones.Select((o, i) => (o, i)).Single(x => x.o.Texto.StartsWith(inicio, StringComparison.Ordinal)).i;

    private async Task<LineasN43VM> PantallaAsync(IDialogosLineasN43 dialogos, List<string> avisos, int seleccion)
    {
        var pantalla = new LineasN43VM(new ConsultaLineasN43(Bd), new ServicioLineasN43(Bd), Conciliacion, new AsignadorCuentasN43(Bd), dialogos,
            new ContextoLineasN43(_ctx, "Sociedad sintética", _actor, avisos.Add));
        await pantalla.IniciarAsync();
        pantalla.CambiarSeleccion(pantalla.Filas.Where(f => f.Id == seleccion).ToList());
        return pantalla;
    }

    [Fact]
    public async Task Desde_una_linea_contabilizada_la_pregunta_sale_y_a_todas_las_pendientes_ensena_la_lista_antes()
    {
        var (ids, _) = await PrepararAsync();
        var cuenta = new CuentaElegidaN43(_identidades["6290001"], "6290001", "Otros servicios ficticios");
        string? recuento = null;
        var dialogos = new Dialogos(vm =>
            {
                vm.SoloSentido = true;
                Assert.True(vm.UsarSeleccion("RECIBO LUZ", segunda: false));
                vm.ElegirCuenta();
                Assert.True(vm.GuardarAsync().GetAwaiter().GetResult(), vm.Error);
                recuento = vm.Recuento;
            },
            o => Opcion(o, "A todas las pendientes"), _ => true, cuenta);
        var avisos = new List<string>();
        var pantalla = await PantallaAsync(dialogos, avisos, ids[1]);

        await pantalla.PalabrasClaveAsync();

        Assert.StartsWith("Encaja con 3 líneas", recuento, StringComparison.Ordinal);
        var opciones = Assert.Single(dialogos.Preguntas);
        Assert.Equal(["A esta línea", "A todas las pendientes", "Ahora no"], opciones.Select(o => o.Texto));
        var revision = Assert.Single(dialogos.Revisiones);
        var fila = Assert.Single(revision.Filas);
        Assert.Equal((ids[0], "6290001"), (fila.Id, fila.CuentaNueva));
        Assert.False(revision.SoloConsulta);
        Assert.Equal("6290001", (await LineaAsync(ids[0])).CuentaDestino);
        // Las demás no cambian.
        Assert.Equal("6280001", (await LineaAsync(ids[1])).CuentaDestino);
        Assert.Contains(avisos, a => a.Contains("1 de 1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancelar_la_lista_previa_no_cambia_nada()
    {
        var (ids, _) = await PrepararAsync();
        var cuenta = new CuentaElegidaN43(_identidades["6290001"], "6290001", "Otros servicios ficticios");
        var dialogos = new Dialogos(vm =>
            {
                Assert.True(vm.UsarSeleccion("RECIBO LUZ", segunda: false));
                vm.ElegirCuenta();
                Assert.True(vm.GuardarAsync().GetAwaiter().GetResult(), vm.Error);
            },
            o => Opcion(o, "A todas las pendientes"), _ => false, cuenta);
        var pantalla = await PantallaAsync(dialogos, [], ids[0]);
        var antes = await ContarAsync("SELECT COUNT(*) FROM ImputacionesLineaExtractoBancario");

        await pantalla.PalabrasClaveAsync();

        Assert.Single(dialogos.Revisiones);
        Assert.Equal(antes, await ContarAsync("SELECT COUNT(*) FROM ImputacionesLineaExtractoBancario"));
        Assert.Null((await LineaAsync(ids[0])).CuentaDestino);
    }

    [Fact]
    public async Task Cambiar_la_cuenta_de_una_palabra_ofrece_aplicar_a_todas_y_regenera_sus_asientos()
    {
        var (ids, _) = await PrepararAsync();
        var cuenta = new CuentaElegidaN43(_identidades["6290001"], "6290001", "Otros servicios ficticios");
        var dialogos = new Dialogos(vm =>
            {
                vm.Editar(vm.Existentes.Single(p => p.Datos.PalabraClave == "HOGAR 02"));
                vm.ElegirCuenta();
                Assert.True(vm.GuardarAsync().GetAwaiter().GetResult(), vm.Error);
                Assert.Equal("6290001", Assert.Single(vm.CuentasCambiadas).Cuenta);
            },
            o => Opcion(o, "Aplicar a todas"), _ => true, cuenta);
        var avisos = new List<string>();
        var pantalla = await PantallaAsync(dialogos, avisos, ids[1]);

        await pantalla.PalabrasClaveAsync();

        Assert.Equal(["A esta línea", "A todas las pendientes", "Aplicar a todas («HOGAR 02»)", "Ahora no"], Assert.Single(dialogos.Preguntas).Select(o => o.Texto));
        var fila = Assert.Single(Assert.Single(dialogos.Revisiones).Filas);
        Assert.Equal((ids[1], "6280001", "6290001", false), (fila.Id, fila.CuentaActual, fila.CuentaNueva, fila.NoCambia));
        var despues = await LineaAsync(ids[1]);
        Assert.Equal("6290001", despues.CuentaDestino);
        Assert.NotNull(despues.IdAsiento);
        Assert.Contains(avisos, a => a.StartsWith("6290001 · ", StringComparison.Ordinal) && a.Contains(" puesta a 1 línea; 1 asiento regenerado", StringComparison.Ordinal));
    }
}
