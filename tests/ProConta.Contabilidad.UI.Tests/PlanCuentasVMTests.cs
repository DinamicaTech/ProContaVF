using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.UI.PlanCuentas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>Árbol, filtros, ficha y diálogos de Parámetros y tablas › Contabilidad e IVA › Plan de cuentas sin BD (contabilidad/cuenta-contable/mantenimiento).</summary>
[Trait("Area", "Contabilidad")]
public class PlanCuentasVMTests
{
    private static readonly ContextoSociedadEjercicio Trabajo = new("T01", 9001, 2026);
    private static int _id;

    private static CuentaDelPlan C(string codigo, string nombre, decimal saldo = 0m, int apuntes = 0, DateTime? ultimo = null, bool activa = true, string? descripcion = null,
        IReadOnlyList<string>? usos = null)
    {
        var id = Interlocked.Increment(ref _id);
        return new(id, id, codigo, nombre, descripcion, null, null, codigo.Length >= 7, activa, false, 0m, saldo, apuntes, ultimo, usos ?? [],
            ultimo >= new DateTime(2021, 12, 2), false);
    }

    private static PlanDeCuentas Plan() => new(Trabajo, new DateTime(2021, 12, 2),
    [
        C("6", "Compras y gastos"), C("62", "Servicios exteriores"), C("628", "Suministros"),
        C("6280001", "Electricidad", 120m, 3, new DateTime(2026, 11, 3), descripcion: "Contrato de la nave"),
        C("6280002", "Agua", 0m, 0, new DateTime(2019, 5, 1)),
        C("6280003", "Gas antiguo", activa: false),
        C("629", "Otros servicios"), C("6290001", "Mensajería", usos: ["Tercero cliente: Cliente sintético"]),
    ], [new OpcionCentroPlan(1, "1", "General")], [2027]);

    private sealed class ServicioFalso(PlanDeCuentas plan) : IMantenimientoPlanCuentas
    {
        public List<(int Identidad, DatosCuentaPlan Datos)> Modificadas { get; } = [];
        public Task<PlanDeCuentas> LeerAsync(ContextoSociedadEjercicio trabajo) => Task.FromResult(plan);
        public Task<Resultado> ModificarAsync(ContextoSociedadEjercicio trabajo, int idIdentidadContable, DatosCuentaPlan datos)
        {
            Modificadas.Add((idIdentidadContable, datos));
            return Task.FromResult(Resultado.Correcto());
        }
        public Task<Resultado<CuentaDelPlan>> AltaAsync(ContextoSociedadEjercicio trabajo, string codigo, DatosCuentaPlan datos) => throw new NotImplementedException();
        public IReadOnlyList<EvaluacionCuenta> EvaluarBaja(PlanDeCuentas p, IReadOnlyCollection<int> identidades) =>
            p.Cuentas.Where(c => identidades.Contains(c.IdIdentidadContable)).Select(c => MantenimientoPlanCuentasAccess.EvaluarBaja(p, c)).ToList();
        public Task<Resultado<int>> DarDeBajaAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades) => throw new NotImplementedException();
        public Task<Resultado<int>> ReactivarAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades) => throw new NotImplementedException();
        public IReadOnlyList<EvaluacionCuenta> EvaluarEliminacion(PlanDeCuentas p, IReadOnlyCollection<int> identidades) =>
            p.Cuentas.Where(c => identidades.Contains(c.IdIdentidadContable)).Select(c => MantenimientoPlanCuentasAccess.EvaluarEliminacion(p, c, new HashSet<string>())).ToList();
        public Task<IReadOnlyList<EvaluacionCuenta>> EliminarAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades) => throw new NotImplementedException();
        public Task<Resultado<PropuestaCambioCodigo>> ProponerCambioCodigoAsync(ContextoSociedadEjercicio trabajo, int idIdentidadContable, string codigoNuevo)
        {
            var origen = plan.Cuentas.Single(c => c.IdIdentidadContable == idIdentidadContable);
            var destino = plan.PorCodigo(codigoNuevo);
            return Task.FromResult(Resultado<PropuestaCambioCodigo>.Correcto(new PropuestaCambioCodigo(destino is null ? TipoCambioCodigo.ConApuntes : TipoCambioCodigo.Fusion,
                origen, codigoNuevo, destino, null, origen.Apuntes, 0, 0, 0, [2026], [], null)));
        }
        public Task<ResultadoCambioCodigo> CambiarCodigoAsync(ContextoSociedadEjercicio trabajo, PropuestaCambioCodigo propuesta, bool datosDeLaQueSeVa, Actor actor) =>
            throw new NotImplementedException();
    }

    private sealed class DialogosFalsos : IDialogosPlanCuentas
    {
        public bool Nueva(NuevaCuentaVM nueva) => false;
        public CambioCodigoVM? UltimoCambio { get; private set; }
        public bool CambiarCodigo(CambioCodigoVM cambio) { UltimoCambio = cambio; return false; }
        public bool Evaluacion(EvaluacionCuentasVM evaluacion) => false;
        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) => 2;
        public void Error(string titulo, string mensaje, IReadOnlyList<string>? detalles = null) { }
    }

    private static (PlanCuentasVM Vm, ServicioFalso Servicio, PlanDeCuentas Plan) Crear() => Crear(new DialogosFalsos());

    private static (PlanCuentasVM Vm, ServicioFalso Servicio, PlanDeCuentas Plan) Crear(DialogosFalsos dialogos)
    {
        var plan = Plan();
        var servicio = new ServicioFalso(plan);
        var vm = new PlanCuentasVM(new ContextoPlanCuentas(servicio, Trabajo, "Sociedad sintética", new Actor("prueba"), _ => { }), dialogos);
        return (vm, servicio, plan);
    }

    [Fact]
    public async Task FusionarSoloSaleConDosSubcuentasYPorDefectoSeQuedaLaDeMasApuntes()
    {
        var dialogos = new DialogosFalsos();
        var (vm, _, plan) = Crear(dialogos);
        await vm.CargarAsync(soloLectura: false);
        vm.DesplegarCommand.Execute(null);
        int Id(string codigo) => plan.PorCodigo(codigo)!.IdIdentidadContable;

        vm.Seleccionar([Id("6280002")]);
        Assert.False(vm.VerFusionar);
        vm.Seleccionar([Id("6280002"), Id("6280001"), Id("6290001")]);
        Assert.False(vm.VerFusionar); // nunca más de dos a la vez
        vm.Seleccionar([Id("628"), Id("6280001")]);
        Assert.False(vm.VerFusionar); // una agrupación no se fusiona
        vm.Seleccionar([Id("6280002"), Id("6280001")]);
        Assert.True(vm.VerFusionar);
        Assert.True(vm.FusionarCommand.CanExecute(null));

        vm.FusionarCommand.Execute(null);
        await Task.Delay(50);
        var cambio = dialogos.UltimoCambio!;
        Assert.True(cambio.ModoFusion);
        Assert.True(cambio.EsFusion);
        Assert.Equal(("6280002", "6280001"), (cambio.Origen.Codigo, cambio.Propuesta!.CodigoNuevo)); // la 6280001 tiene 3 apuntes
        Assert.Equal("Fusionar la 6280002 y la 6280001", cambio.Titulo);
        Assert.Contains("Contrato de la nave", cambio.TextoDatosQueda);

        await cambio.IntercambiarAsync();
        Assert.Equal(("6280001", "6280002"), (cambio.Origen.Codigo, cambio.Propuesta!.CodigoNuevo));
        Assert.Equal("Fusionar la 6280001 y la 6280002", cambio.Titulo);
    }

    [Fact]
    public void LosDatosQueSeConservanVanJuntosYElCentroSeHeredaSiFalta()
    {
        CuentaDelPlan Con(string codigo, string nombre, string? descripcion, int? centro) =>
            C(codigo, nombre, descripcion: descripcion) with { IdCentroCoste = centro };
        var va = Con("6280002", "Agua", "Suministro de agua", 7);
        var queda = Con("6280001", "Electricidad", null, null);
        Assert.Equal(("Electricidad", (string?)null, (int?)7), MantenimientoPlanCuentasAccess.DatosQueSeConservan(va, queda, deLaQueSeVa: false));
        Assert.Equal(("Agua", "Suministro de agua", (int?)7), MantenimientoPlanCuentasAccess.DatosQueSeConservan(va, queda, deLaQueSeVa: true));
        var quedaConCentro = queda with { IdCentroCoste = 3 };
        Assert.Equal(3, MantenimientoPlanCuentasAccess.DatosQueSeConservan(va, quedaConCentro, deLaQueSeVa: false).IdCentroCoste);
        Assert.Equal(7, MantenimientoPlanCuentasAccess.DatosQueSeConservan(va, quedaConCentro, deLaQueSeVa: true).IdCentroCoste);
        Assert.Equal(3, MantenimientoPlanCuentasAccess.DatosQueSeConservan(va with { IdCentroCoste = null }, quedaConCentro, deLaQueSeVa: true).IdCentroCoste);
    }

    [Fact]
    public async Task ElArbolCuelgaCadaCuentaDeLaDeCodigoMasLargoYSumaLasDeAgrupacion()
    {
        var (vm, _, _) = Crear();
        await vm.CargarAsync(soloLectura: false);
        vm.DesplegarCommand.Execute(null);
        Assert.Equal(["6", "62", "628", "6280001", "6280002", "629", "6290001"], vm.Filas.Select(f => f.Codigo)); // sin la de baja: el filtro empieza en «Activas»
        Assert.Equal([0, 1, 2, 3, 3, 2, 3], vm.Filas.Select(f => f.Nivel));
        var g628 = vm.Filas.Single(f => f.Codigo == "628");
        Assert.Equal((120m, 3, new DateTime(2026, 11, 3)), (g628.SaldoOrden, g628.ApuntesOrden, g628.UltimoOrden!.Value));
        Assert.Equal("Agrupación", g628.Estado);
        Assert.Equal("8 cuentas · 4 subcuentas · 1 de baja", vm.Recuento);
    }

    [Fact]
    public async Task LosFiltrosDejanSoloLasSubcuentasQueLosCumplen()
    {
        var (vm, _, _) = Crear();
        await vm.CargarAsync(soloLectura: false);
        vm.Busqueda = "628.2";
        Assert.Equal(["6", "62", "628", "6280002"], vm.Filas.Select(f => f.Codigo));
        vm.Busqueda = "nave"; // en la descripción
        Assert.Equal("6280001", vm.Filas[^1].Codigo);
        // Criterios encadenados con «;»: se cumplen todos (contabilidad/cuenta-contable 2026-12-13).
        vm.Busqueda = "629;mensaj";
        Assert.Equal("6290001", vm.Filas[^1].Codigo);
        Assert.DoesNotContain(vm.Filas, f => f.Codigo.StartsWith("628", StringComparison.Ordinal));
        vm.Busqueda = "628;mensaj";
        Assert.Empty(vm.Filas);
        vm.Busqueda = "";
        vm.SoloSubcuentas = true;
        Assert.Equal(["6280001", "6280002", "6290001"], vm.Filas.Select(f => f.Codigo));
        vm.SoloConSaldo = true;
        Assert.Equal(["6280001"], vm.Filas.Select(f => f.Codigo));
        vm.SoloConSaldo = false;
        vm.SePuedenEliminar = true;
        Assert.Equal("Todas", vm.FiltroEstado);
        // La 6280001 tiene apuntes recientes y la 6290001 la usa un tercero; la 6280002 (último apunte en 2019) y la de baja sin apuntes, sí.
        Assert.Equal(["6280002", "6280003"], vm.Filas.Select(f => f.Codigo));
        vm.SePuedenEliminar = false;
        vm.FiltroEstado = "De baja";
        Assert.Equal(["6280003"], vm.Filas.Select(f => f.Codigo));
    }

    [Fact]
    public async Task LaFichaGuardaNombreDescripcionYCentroYAvisaDeAQueEjerciciosAfecta()
    {
        var (vm, servicio, plan) = Crear();
        await vm.CargarAsync(soloLectura: false);
        vm.DesplegarCommand.Execute(null);
        var electricidad = plan.PorCodigo("6280001")!;
        vm.Seleccionar([electricidad.IdIdentidadContable]);
        Assert.Equal("6280001 · Electricidad", vm.TituloFicha);
        Assert.Equal("Cuelga de 628 · Suministros", "Cuelga de " + vm.PadreFicha);
        Assert.False(vm.TieneCambios);
        vm.Nombre = "Luz";
        vm.CentroFicha = vm.OpcionesCentro.Single(o => o.Id == 1);
        Assert.True(vm.TieneCambios);
        Assert.Contains(vm.AvisosFicha, a => a.Texto.Contains("2026 y los ejercicios posteriores", StringComparison.Ordinal));
        Assert.True(await vm.GuardarAsync());
        Assert.Equal((electricidad.IdIdentidadContable, "Luz", "Contrato de la nave", (int?)1), (servicio.Modificadas[0].Identidad, servicio.Modificadas[0].Datos.Nombre,
            servicio.Modificadas[0].Datos.Descripcion, servicio.Modificadas[0].Datos.IdCentroCoste));
    }

    [Fact]
    public async Task EnSoloConsultaNoSePuedeEscribir()
    {
        var (vm, _, plan) = Crear();
        await vm.CargarAsync(soloLectura: true);
        vm.DesplegarCommand.Execute(null);
        vm.Seleccionar([plan.PorCodigo("6280002")!.IdIdentidadContable]);
        Assert.False(vm.NuevaCommand.CanExecute(null));
        Assert.False(vm.CambiarCodigoCommand.CanExecute(null));
        Assert.False(vm.EliminarCommand.CanExecute(null));
        Assert.True(vm.SoloLectura);
    }

    [Fact]
    public void NuevaCuentaDecideElTipoPorElCodigoYPideLaCuentaPadre()
    {
        var plan = Plan();
        var ctx = new ContextoPlanCuentas(new ServicioFalso(plan), Trabajo, "Sociedad sintética", new Actor("prueba"), _ => { });
        Assert.Equal("6280004", NuevaCuentaVM.SiguienteSubcuenta(plan, "628"));
        Assert.Equal("6210001", NuevaCuentaVM.SiguienteSubcuenta(plan with { Cuentas = [.. plan.Cuentas, C("621", "Arrendamientos")] }, "621"));
        var vm = new NuevaCuentaVM(ctx, plan) { Codigo = "6310001", Nombre = "Tributos" };
        Assert.True(vm.HayErrorCodigo);
        Assert.Contains("Da de alta antes la 631", vm.ErrorCodigo);
        vm.Codigo = "6280001";
        Assert.Contains("Ya existe", vm.ErrorCodigo);
        vm.Codigo = "62a8";
        Assert.Equal("628", vm.Codigo);
        Assert.Contains("Ya existe", vm.ErrorCodigo);
        vm.Codigo = "6285";
        Assert.False(vm.EsSubcuenta);
        Assert.Contains("cuelga de 628 · Suministros", vm.InfoCodigo);
        Assert.True(vm.PuedeAceptar);
    }

    [Fact]
    public void EliminarEnsenaPorQueNoYOfreceDarDeBajaLasRecientes()
    {
        var plan = Plan();
        var conSaldoCero = C("6280009", "Reciente sin saldo", 0m, 1, new DateTime(2026, 6, 1));
        plan = plan with { Cuentas = [.. plan.Cuentas, conSaldoCero] };
        var ctx = new ContextoPlanCuentas(new ServicioFalso(plan), Trabajo, "Sociedad sintética", new Actor("prueba"), _ => { });
        var ev = new ServicioFalso(plan).EvaluarEliminacion(plan, plan.Cuentas.Where(c => c.Codigo is "6280009" or "6280002" or "6290001").Select(c => c.IdIdentidadContable).ToList());
        var vm = new EvaluacionCuentasVM(ctx, plan, eliminar: true, ev, _ => Task.FromResult(Resultado.Correcto()));
        Assert.Equal("Eliminar la que se puede", vm.TextoAceptar);
        Assert.True(vm.HaySugeridas);
        Assert.Equal("Dar de baja esa", vm.TextoBotonBaja);
        Assert.Contains(vm.Filas, f => f.Codigo == "6290001" && f.Texto.Contains("Quita el rol", StringComparison.Ordinal));
        Assert.Equal("No se puede deshacer.", vm.Irreversible);
    }
}
