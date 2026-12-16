using ProConta.Compras.Facturas;
using ProConta.Compras.UI.VistaModelos;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.UI;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.UI.Tests;

/// <summary>Buscador de cuentas común (contabilidad/cuenta-contable 2026-11-06) y su uso en la cuenta de gasto de la ficha.</summary>
[Trait("Area", "Compras")]
public sealed class BuscadorCuentasVMTests
{
    private static readonly ContextoSociedadEjercicio Ctx = new("T01", 9001, 2026);

    private static CuentaContable C(int id, string codigo, string nombre, bool imputable = true) =>
        new(id, id, 9001, null, codigo, nombre, true, false, imputable, null, 0m, 0m, 0);

    /// <summary>Plan en memoria: lista, resuelve, da de alta y propone el siguiente código.</summary>
    private sealed class PlanFalso : ICatalogoCuentas
    {
        public List<CuentaContable> Cuentas { get; } =
            [C(1, "629", "Otros servicios", imputable: false), C(2, "6290001", "Gastos de viaje") with { Descripcion = "Desplazamientos del personal" }, C(3, "6280011", "Suministros: electricidad"), C(4, "5720017", "Banco Santander"),
             C(5, "6299", "Otros servicios: varios", imputable: false), C(6, "6299001", "Mensajería"), C(7, "62950", "Cuenta de cinco cifras")];

        public Task<IReadOnlyList<CuentaContable>> ListarAsync(ContextoSociedadEjercicio contexto, string? prefijo = null) =>
            Task.FromResult<IReadOnlyList<CuentaContable>>(Cuentas.Where(c => prefijo is null || c.Codigo.StartsWith(prefijo, StringComparison.Ordinal)).ToList());

        public Task<Resultado<CuentaContable>> ResolverAsync(ContextoSociedadEjercicio contexto, string codigo) =>
            Task.FromResult(Cuentas.FirstOrDefault(c => c.Codigo == codigo) is { } c ? Resultado<CuentaContable>.Correcto(c) : Resultado<CuentaContable>.Fallo(new Error("Cuentas.NoExiste", "No existe")));

        public Task<Resultado<CuentaContable>> AltaAsync(ContextoSociedadEjercicio contexto, AltaCuenta alta)
        {
            if (string.IsNullOrWhiteSpace(alta.Nombre)) return Task.FromResult(Resultado<CuentaContable>.Fallo(new Error("Cuentas.NombreNoValido", "Falta el nombre de la cuenta.")));
            var c = C(Cuentas.Count + 1, alta.Codigo, alta.Nombre, alta.EsImputable) with
            {
                IdCuentaPadre = alta.IdCuentaPadre, Descripcion = alta.Descripcion, IdCentroCostePredeterminado = alta.IdCentroCostePredeterminado,
            };
            Cuentas.Add(c);
            return Task.FromResult(Resultado<CuentaContable>.Correcto(c));
        }

        public Task<string?> SiguienteSubcuentaAsync(ContextoSociedadEjercicio contexto, string cuenta) =>
            Task.FromResult(BuscadorCuentas.SiguienteCodigo(cuenta, Cuentas.Select(c => c.Codigo)));

        public Task<CuentaContable?> ObtenerAsync(int idCuentaContable) => throw new NotSupportedException();
        public Task<CuentaContable?> CuentaDeIdentidadAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable) => throw new NotSupportedException();
        public Task<CuentaContable?> UltimaCuentaDeIdentidadAsync(int idIdentidadContable) => throw new NotSupportedException();
        public Task<Resultado<CuentaContable>> AltaEnEjercicioAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable, string? codigo = null, string? nombre = null) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Solo_con_saldo_deja_las_subcuentas_con_saldo_actual_y_dice_que_hacer_si_no_queda_ninguna()
    {
        var plan = new PlanFalso();
        var i = plan.Cuentas.FindIndex(c => c.Codigo == "6280011");
        plan.Cuentas[i] = plan.Cuentas[i] with { SaldoInicial = 10m, SaldoActual = 125.40m };
        var j = plan.Cuentas.FindIndex(c => c.Codigo == "6299001");
        plan.Cuentas[j] = plan.Cuentas[j] with { SaldoInicial = 50m, SaldoActual = 0.004m };   // redondea a cero
        var vm = new BuscadorCuentasVM(plan, Ctx, ["62"]);
        await vm.CargarAsync();
        Assert.False(vm.SoloConSaldo);
        Assert.Equal(3, vm.Resultados.Count);

        vm.SoloConSaldo = true;
        Assert.Equal(["6280011"], vm.Resultados.Select(c => c.Codigo));
        Assert.Equal(125.40m, vm.Resultados[0].SaldoActual);
        Assert.Equal(10m, vm.Resultados[0].SaldoInicial);

        vm.Texto = "mensaj";
        Assert.Empty(vm.Resultados);
        Assert.Contains("Quita «Solo con saldo»", vm.Estado);

        vm.SoloConSaldo = false;
        Assert.Equal(["6299001"], vm.Resultados.Select(c => c.Codigo));
    }

    /// <summary>
    /// La ventana única de cuentas (contabilidad/cuenta-contable/unificar-buscadores) enseña en el modo «apunte» las filas del
    /// buscador, con los saldos guardados del ejercicio de trabajo, y la selección de la tabla y la del modelo van juntas.
    /// </summary>
    [Fact]
    public async Task Las_filas_de_la_ventana_siguen_al_filtro_con_sus_saldos_y_la_seleccion_va_en_los_dos_sentidos()
    {
        var plan = new PlanFalso();
        var i = plan.Cuentas.FindIndex(c => c.Codigo == "6290001");
        plan.Cuentas[i] = plan.Cuentas[i] with { SaldoInicial = 5m, SaldoActual = 80.25m };
        var vm = new BuscadorCuentasVM(plan, Ctx, ["62"]);
        await vm.CargarAsync();
        Assert.Equal(vm.Resultados.Select(c => c.Codigo), vm.Filas.Select(f => f.Codigo));
        var viaje = vm.Filas.Single(f => f.Codigo == "6290001");
        Assert.Equal((5m, 80.25m, "Desplazamientos del personal"), (viaje.SaldoInicial, viaje.SaldoActual, viaje.Descripcion));

        vm.FilaSeleccionada = viaje;
        Assert.Equal("6290001", vm.Seleccionada!.Codigo);

        // Al filtrar se elige la fila que coincide con el código escrito, y la tabla la recibe aunque las filas sean nuevas.
        var avisos = new List<string?>();
        vm.PropertyChanged += (_, e) => avisos.Add(e.PropertyName);
        vm.Texto = "6299001";
        Assert.Equal("6299001", vm.FilaSeleccionada!.Codigo);
        Assert.Contains(nameof(BuscadorCuentasVM.Filas), avisos);
        Assert.Contains(nameof(BuscadorCuentasVM.FilaSeleccionada), avisos);
        Assert.Same(vm.Filas.Single(), vm.FilaSeleccionada);

        vm.FilaSeleccionada = null;   // la tabla sin selección no deja al modelo sin cuenta
        Assert.Equal("6299001", vm.Seleccionada!.Codigo);
    }

    [Fact]
    public async Task Sin_el_filtro_la_cuenta_de_gasto_admite_inmovilizado_y_las_otras_permitidas_pero_no_el_banco()
    {
        var plan = new PlanFalso();
        plan.Cuentas.Add(C(20, "2180001", "Elementos de transporte"));
        plan.Cuentas.Add(C(21, "4070001", "Anticipos a proveedores"));
        var vm = new BuscadorCuentasVM(plan, Ctx, FacturaCompra.GruposCuentaGasto, null, ampliados: FacturaCompra.OtrasCuentasGasto);
        await vm.CargarAsync();
        Assert.DoesNotContain(vm.Resultados, c => c.Codigo == "2180001");
        vm.SoloGrupos = false;
        Assert.Contains(vm.Resultados, c => c.Codigo == "2180001");
        Assert.Contains(vm.Resultados, c => c.Codigo == "4070001");
        Assert.DoesNotContain(vm.Resultados, c => c.Codigo == "5720017");
        Assert.False((await vm.SiguienteCodigoAsync("572")).EsCorrecto);
    }

    [Fact]
    public async Task Filtra_por_grupo_con_casilla_y_propone_la_cuenta_de_la_seleccionada()
    {
        var vm = new BuscadorCuentasVM(new PlanFalso(), Ctx, ["6"], "santander");
        await vm.CargarAsync();
        Assert.Empty(vm.Resultados);
        Assert.Contains("Solo el grupo 6", vm.Estado);
        vm.SoloGrupos = false;
        Assert.Equal(["5720017"], vm.Resultados.Select(c => c.Codigo));
        vm.SoloGrupos = true;
        vm.Texto = "desplazamientos";
        Assert.Equal(["6290001"], vm.Resultados.Select(c => c.Codigo));
        vm.Texto = "629.1";
        Assert.Equal("6290001", vm.Seleccionada?.Codigo);
        Assert.Equal("629", vm.CuentaPropuesta);
        // La propuesta es la cuenta más larga de la que cuelga la seleccionada; la lista no enseña las de menos de 7 cifras.
        vm.Texto = "6299";
        Assert.Equal(["6299001"], vm.Resultados.Select(c => c.Codigo));
        Assert.Equal("6299", vm.CuentaPropuesta);

        // Con el filtro quitado, una cuenta de otro grupo no se propone para la subcuenta.
        vm.SoloGrupos = false;
        vm.Texto = "santander";
        Assert.Equal("5720017", vm.Seleccionada?.Codigo);
        Assert.Equal("", vm.CuentaPropuesta);
    }

    [Fact]
    public async Task Crear_subcuenta_propone_el_siguiente_codigo_y_la_elige()
    {
        var plan = new PlanFalso();
        var vm = new BuscadorCuentasVM(plan, Ctx, ["6"], "agua");
        await vm.CargarAsync();
        Assert.Empty(vm.Resultados);

        Assert.Equal("Cuentas.CuentaNoValida", (await vm.SiguienteCodigoAsync("62")).Errores[0].Codigo);
        Assert.Equal("Cuentas.FueraDeGrupo", (await vm.SiguienteCodigoAsync("572")).Errores[0].Codigo);
        var siguiente = await vm.SiguienteCodigoAsync("629");
        Assert.Equal("6290002", siguiente.Valor);

        Assert.Equal("Cuentas.CodigoFueraDeCuenta", (await vm.CrearAsync("629", "6280002", "Agua")).Errores[0].Codigo);
        Assert.False((await vm.CrearAsync("629", "6290002", " ")).EsCorrecto);
        Assert.Equal(["629", "62950", "6299"], vm.CuentasPadre.Select(c => c.Codigo));
        Assert.Equal("Cuentas.CodigoFueraDeCuenta", (await vm.CrearAsync("629", "629001", "Corto")).Errores[0].Codigo);
        var creada = await vm.CrearAsync("629", "6290002", "Suministros: agua", "Agua de la oficina", 3);
        Assert.True(creada.EsCorrecto);
        Assert.Equal((1, "Agua de la oficina", 3), (creada.Valor.IdCuentaPadre, creada.Valor.Descripcion, creada.Valor.IdCentroCostePredeterminado!.Value));
        Assert.Equal("6290002", vm.Seleccionada?.Codigo);
        Assert.Equal(["6290002"], vm.Resultados.Select(c => c.Codigo));
    }

    [Fact]
    public async Task Nueva_cuenta_da_de_alta_la_cuenta_que_falta_en_el_plan_y_despues_su_subcuenta()
    {
        // La 4759 no existe: se crea como cuenta de agrupación y después la 4759000 cuelga de ella (contabilidad/cuenta-contable 2026-11-30).
        var plan = new PlanFalso();
        plan.Cuentas.Add(C(20, "4758", "H.P. acreedora por subvenciones", imputable: false));
        plan.Cuentas.Add(C(21, "47", "Administraciones públicas", imputable: false));
        var vm = new BuscadorCuentasVM(plan, Ctx, ["4"], "4759");
        await vm.CargarAsync();
        Assert.Equal("4759", vm.CuentaNuevaPropuesta);
        Assert.DoesNotContain(vm.CuentasPadre, c => c.Codigo == "4759");

        Assert.Equal("Cuentas.CuentaNoValida", (await vm.CrearCuentaAsync("47", "Corta")).Errores[0].Codigo);
        Assert.Equal("Cuentas.CuentaNoValida", (await vm.CrearCuentaAsync("4759000", "Subcuenta")).Errores[0].Codigo);
        Assert.Equal("Cuentas.FueraDeGrupo", (await vm.CrearCuentaAsync("6299", "Otro grupo")).Errores[0].Codigo);
        Assert.Equal("Cuentas.Repetida", (await vm.CrearCuentaAsync("4758", "Repetida")).Errores[0].Codigo);
        Assert.False((await vm.CrearCuentaAsync("4759", " ")).EsCorrecto);

        var cuenta = await vm.CrearCuentaAsync("4759", "H.P. acreedora por tasas turísticas", "Tasa turística de los pisos");
        Assert.True(cuenta.EsCorrecto);
        Assert.Equal((false, 21, "Tasa turística de los pisos"), (cuenta.Valor.EsImputable, cuenta.Valor.IdCuentaPadre!.Value, cuenta.Valor.Descripcion));
        Assert.Contains(vm.CuentasPadre, c => c.Codigo == "4759");
        Assert.Equal("", vm.CuentaNuevaPropuesta);
        Assert.DoesNotContain(vm.Resultados, c => c.Codigo == "4759");   // no admite apuntes: no sale en la lista de subcuentas

        // Sin subcuentas propone la 4759001, como cualquier cuenta vacía; el código es editable y se escribe la 4759000.
        Assert.Equal("4759001", (await vm.SiguienteCodigoAsync("4759")).Valor);
        var subcuenta = await vm.CrearAsync("4759", "4759000", "Tasas turísticas");
        Assert.True(subcuenta.EsCorrecto);
        Assert.Equal(cuenta.Valor.IdCuentaContable, subcuenta.Valor.IdCuentaPadre);
        Assert.Equal("4759000", vm.Seleccionada?.Codigo);
    }

    /// <summary>Centros de la sociedad: uno activo e imputable y otro inactivo.</summary>
    private sealed class CentrosFalsos : ICatalogoCentrosCoste
    {
        public Task<IReadOnlyList<CentroCoste>> ListarAsync(string idSociedad) => Task.FromResult<IReadOnlyList<CentroCoste>>(
            [new CentroCoste(3, "T01", null, "300", "Piso A", true, true, 0, "300"), new CentroCoste(4, "T01", null, "OLD", "Antiguo", true, false, 0, "OLD")]);
        public Task<CentroCoste?> ObtenerAsync(int idCentroCoste) => throw new NotSupportedException();
        public Task<Resultado<CentroCoste>> AltaAsync(string idSociedad, string codigo, string nombre, int? idPadre = null, bool esImputable = true) => throw new NotSupportedException();
        public Task<Resultado> ComprobarImputableAsync(string idSociedad, int idCentroCoste) => throw new NotSupportedException();
    }

    [Fact]
    public async Task La_lista_muestra_el_centro_de_coste_por_defecto_de_cada_subcuenta_aunque_el_centro_este_inactivo()
    {
        var plan = new PlanFalso();
        plan.Cuentas[plan.Cuentas.FindIndex(c => c.Codigo == "6290001")] = plan.Cuentas.Single(c => c.Codigo == "6290001") with { IdCentroCostePredeterminado = 3 };
        plan.Cuentas[plan.Cuentas.FindIndex(c => c.Codigo == "6299001")] = plan.Cuentas.Single(c => c.Codigo == "6299001") with { IdCentroCostePredeterminado = 4 };
        plan.Cuentas[plan.Cuentas.FindIndex(c => c.Codigo == "6280011")] = plan.Cuentas.Single(c => c.Codigo == "6280011") with { IdCentroCostePredeterminado = 99 };
        var vm = new BuscadorCuentasVM(plan, Ctx, ["62"], centrosCoste: new CentrosFalsos());
        await vm.CargarAsync();

        string Centro(string codigo) => vm.CentroDe(vm.Resultados.Single(c => c.Codigo == codigo));
        Assert.Equal("300 · Piso A", Centro("6290001"));
        Assert.Equal("OLD · Antiguo", Centro("6299001"));   // inactivo: no se ofrece en el alta, pero la cuenta lo sigue teniendo
        Assert.Equal("Centro 99", Centro("6280011"));       // un id que ya no existe no deja la celda en blanco
        Assert.Equal(["300"], vm.CentrosCoste.Select(c => c.Codigo));   // el alta solo ofrece los activos e imputables

        var sinCentros = new BuscadorCuentasVM(plan, Ctx, ["62"]);
        await sinCentros.CargarAsync();
        Assert.Equal("", sinCentros.CentroDe(plan.Cuentas.Single(c => c.Codigo == "5720017")));
    }

    private static FichaCompraVM Ficha(Func<string, Task<CuentaContable?>> buscar, List<string> textos)
    {
        var f = new FacturaCompra
        {
            IdRegistro = 5, Ejercicio = Ctx, RutaPdf = @"X:\D\f.pdf", Md5 = "0123456789abcdef0123456789abcdef", Carpeta = "Ficticio",
            NifProveedor = "B61465332", NumeroFactura = "FV1", Fecha = new DateTime(2026, 2, 10), CuentaGasto = "6000000", Version = 1,
        };
        var ficha = new FichaCompraVM(f, [], [new("6000000 · Compras", "6000000"), new("6290001 · Gastos de viaje", "6290001")],
            [new CentroCoste(3, "T01", null, "3", "COCHES", true, true, 0, "3")], [], soloLectura: false);
        ficha.BuscarCuenta = t => { textos.Add(t); return buscar(t); };
        return ficha;
    }

    [Fact]
    public async Task La_cuenta_de_gasto_admite_el_punto_y_abre_el_buscador_con_un_codigo_desconocido()
    {
        var textos = new List<string>();
        // El buscador «responde» cuando la prueba lo suelta: así no compite con la comprobación de que todavía no se ha abierto.
        var respuesta = new TaskCompletionSource<CuentaContable?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ficha = Ficha(_ => respuesta.Task, textos);
        Assert.Equal(("6000000", "Compras"), (ficha.CodigoCuentaGasto, ficha.NombreCuentaGasto));

        ficha.CodigoCuentaGasto = "629.1";
        Assert.Equal(("6290001", "Gastos de viaje"), (ficha.CodigoCuentaGasto, ficha.NombreCuentaGasto));
        Assert.True(ficha.TieneCambios);
        Assert.Empty(textos);

        ficha.CodigoCuentaGasto = "agua";
        Assert.Equal("6290001", ficha.CodigoCuentaGasto);
        // El buscador se abre después de escribir el valor, no dentro del enlace.
        respuesta.SetResult(C(9, "6290002", "Suministros: agua") with { IdCentroCostePredeterminado = 3 });
        for (var i = 0; i < 100 && ficha.CodigoCuentaGasto != "6290002"; i++) await Task.Delay(20);
        Assert.Equal(["agua"], textos);
        Assert.Equal(("6290002", "Suministros: agua"), (ficha.CodigoCuentaGasto, ficha.NombreCuentaGasto));
        Assert.Contains(ficha.CuentasGasto, c => c.Valor == "6290002");
        Assert.Equal(("6290002", 3), (ficha.Construir().CuentaGasto, ficha.Construir().IdCentroCoste!.Value));

        ficha.CodigoCuentaGasto = "";
        Assert.Null(ficha.Construir().CuentaGasto);
    }

    [Fact]
    public async Task Cancelar_el_buscador_deja_la_cuenta_que_habia()
    {
        var textos = new List<string>();
        var ficha = Ficha(_ => Task.FromResult<CuentaContable?>(null), textos);
        await ficha.BuscarCuentaGastoAsync(null, diferir: false);
        Assert.Equal(["6000000"], textos);
        Assert.Equal("6000000", ficha.CodigoCuentaGasto);
        Assert.False(ficha.TieneCambios);
    }
}
