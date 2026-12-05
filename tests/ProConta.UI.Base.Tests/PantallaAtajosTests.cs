using ProConta.Mantenimiento.Atajos;
using ProConta.Mantenimiento.UI.Atajos;
using ProConta.Pruebas.Access;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Controles;

namespace ProConta.UI.Base.Tests;

/// <summary>Pantalla «Atajos de teclado» (plataforma/atajos-de-teclado 2026-11-29 10:30): cambiar, resolver choques, guardar y aplicar sin reiniciar.</summary>
[Trait("Area", "UIBase")]
public class PantallaAtajosTests
{
    private sealed class AlmacenMemoria(Dictionary<string, string>? inicial = null) : IAlmacenAtajos
    {
        public Dictionary<string, string> Guardado { get; private set; } = inicial ?? [];
        public int Guardados { get; private set; }
        public Task<IReadOnlyDictionary<string, string>> LeerAsync(CancellationToken c = default) => Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Guardado));
        public Task GuardarAsync(IReadOnlyDictionary<string, string> d, CancellationToken c = default) { Guardado = new(d); Guardados++; return Task.CompletedTask; }
    }

    private static (EditorAtajosVM Vm, CatalogoAtajos Catalogo, AlmacenMemoria Almacen, List<string> Avisos) Crear(Dictionary<string, string>? guardado = null, int respuesta = 0)
    {
        var c = new CatalogoAtajos();
        c.Registrar(AtajosTecladoTests.CatalogoInicial);
        var almacen = new AlmacenMemoria(guardado);
        var avisos = new List<string>();
        var vm = new EditorAtajosVM(c, almacen, avisos.Add, (_, _, _, _) => respuesta, _ => new object());
        return (vm, c, almacen, avisos);
    }

    private static FilaAtajoVM Fila(EditorAtajosVM vm, string id) => vm.Filas.SourceCollection.Cast<FilaAtajoVM>().First(f => f.Id == id);

    [Fact]
    public void Un_choque_no_deja_guardar_y_se_resuelve_quitandole_la_tecla_a_la_otra() => EnSta(() =>
    {
        var (vm, c, almacen, avisos) = Crear(new() { ["LineasN43.Similares"] = "Ctrl+M" });
        vm.CargarAsync(soloLectura: false).GetAwaiter().GetResult();
        Assert.False(vm.TieneCambios);
        Assert.Equal("Ctrl+M", c.Tecla("LineasN43.Similares"));
        Assert.Equal(EstadoAtajo.Cambiada, Fila(vm, "LineasN43.Similares").Estado);

        vm.Seleccion = [Fila(vm, "LineasN43.BuscarPorImporte")];
        vm.Capturar("Ctrl+E");
        Assert.Equal("aviso", vm.NivelAviso);
        Assert.True(vm.HayChoques);
        Assert.Contains("Contabilizar lo seleccionado", vm.MensajeAviso);
        Assert.Contains("Hay 2 choques", vm.MensajePie); // las dos operativas que comparten la tecla
        Assert.False(vm.GuardarCommand.CanExecute(null));
        Assert.False(vm.GuardarAsync().GetAwaiter().GetResult());
        Assert.Equal(0, almacen.Guardados);

        var acciones = vm.AccionesAviso;
        Assert.Contains(acciones, a => a.Propuesta && a.Texto.StartsWith("Usar ", StringComparison.Ordinal));
        var quitar = Assert.Single(acciones, a => a.Texto.StartsWith("Quitársela a «Contabilizar lo seleccionado»", StringComparison.Ordinal));
        quitar.Comando.Execute(null);
        Assert.False(vm.HayChoques);
        Assert.Equal("ok", vm.NivelAviso);
        Assert.Equal(2, vm.NumeroCambios);

        Assert.True(vm.GuardarAsync().GetAwaiter().GetResult());
        Assert.Equal(1, almacen.Guardados);
        Assert.Equal("Ctrl+E", almacen.Guardado["LineasN43.BuscarPorImporte"]);
        Assert.Equal("", almacen.Guardado["Pantalla.Contabilizar"]);
        Assert.Equal("Ctrl+M", almacen.Guardado["LineasN43.Similares"]);
        Assert.Equal(3, almacen.Guardado.Count);
        // Se aplica al catálogo sin reiniciar: menús, tooltips y la escucha ya ven la tecla nueva.
        Assert.Equal("Ctrl+E", c.Tecla("LineasN43.BuscarPorImporte"));
        Assert.Equal("", c.Tecla("Pantalla.Contabilizar"));
        Assert.False(vm.TieneCambios);
        Assert.Contains(avisos, a => a.StartsWith("Guardado:", StringComparison.Ordinal));
    });

    [Fact]
    public void Una_tecla_reservada_no_se_asigna_y_la_ficha_dice_por_que() => EnSta(() =>
    {
        var (vm, c, _, _) = Crear();
        vm.CargarAsync(false).GetAwaiter().GetResult();
        vm.Seleccion = [Fila(vm, "Diario.Modificar")];
        vm.Capturar("Ctrl+C");
        Assert.Equal("error", vm.NivelAviso);
        Assert.Contains("edición", vm.MensajeAviso);
        Assert.Equal("", Fila(vm, "Diario.Modificar").Asignada);
        Assert.False(vm.TieneCambios);
        Assert.Contains(vm.AccionesAviso, a => a.Texto.StartsWith("Dejar", StringComparison.Ordinal));
        // Una tecla libre sí se asigna, y Descartar la quita.
        vm.Capturar("Ctrl+Mayús+D");
        Assert.Equal("Ctrl+Mayús+D", Fila(vm, "Diario.Modificar").Asignada);
        Assert.True(vm.TieneCambios);
        vm.Descartar();
        Assert.False(vm.TieneCambios);
        Assert.Equal("", c.Tecla("Diario.Modificar"));
    });

    [Fact]
    public void Con_el_perfil_de_consulta_no_se_cambia_ni_se_guarda() => EnSta(() =>
    {
        var (vm, _, almacen, _) = Crear();
        vm.CargarAsync(soloLectura: true).GetAwaiter().GetResult();
        vm.Seleccion = [Fila(vm, "Mayor.Puntear")];
        Assert.False(vm.QuitarCommand.CanExecute(null));
        vm.Capturar("Ctrl+F7");
        Assert.Equal("F4", Fila(vm, "Mayor.Puntear").Asignada);
        Assert.False(vm.GuardarAsync().GetAwaiter().GetResult());
        Assert.Equal(0, almacen.Guardados);
    });

    [Fact]
    public void Los_filtros_y_quien_usa_una_tecla() => EnSta(() =>
    {
        var (vm, _, _, _) = Crear();
        vm.CargarAsync(false).GetAwaiter().GetResult();
        vm.FiltrarPorTecla("F4");
        var visibles = vm.Filas.Cast<FilaAtajoVM>().Select(f => f.Id).ToList();
        Assert.Equal(["Asientos.Revisado", "Campo.AbrirBuscador", "Diario.Puntear", "Mayor.Puntear", "Tipologias.Revisada"], visibles.Order().ToList());
        vm.Busqueda = "PalabrasClave";
        Assert.Equal("LineasN43.PalabrasClave", Assert.Single(vm.Filas.Cast<FilaAtajoVM>()).Id);
        vm.Busqueda = "";
        vm.FiltroSinTecla = true;
        Assert.All(vm.Filas.Cast<FilaAtajoVM>(), f => Assert.Equal("", f.Asignada));
        Assert.DoesNotContain(vm.Filas.Cast<FilaAtajoVM>(), f => f.EsFija);
        Assert.Contains(vm.Teclas, t => t.Tecla == "F4" && t.Pantallas.Contains("Diario") && t.Generales.Contains("Campos con lupa"));
    });

    [Fact]
    public void Restaurar_todo_vuelve_a_las_teclas_por_defecto() => EnSta(() =>
    {
        var (vm, _, _, _) = Crear(new() { ["Mayor.Puntear"] = "", ["LineasN43.Similares"] = "Ctrl+M" });
        vm.CargarAsync(false).GetAwaiter().GetResult();
        vm.RestaurarTodoCommand.Execute(null);
        Assert.Equal("F4", Fila(vm, "Mayor.Puntear").Asignada);
        Assert.Equal("", Fila(vm, "LineasN43.Similares").Asignada);
        Assert.Equal(2, vm.NumeroCambios);
    });

    private static void EnSta(Action accion)
    {
        Exception? error = null;
        var hilo = new Thread(() => { try { accion(); } catch (Exception ex) { error = ex; } });
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        hilo.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }
}

/// <summary>Tabla AtajosTeclado contra una copia de pruebas: solo las teclas distintas de la de por defecto, con la vacía como «sin tecla».</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "UIBase")]
public sealed class RepositorioAtajosAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    [Fact]
    public async Task Guarda_y_lee_las_teclas_cambiadas_y_las_quitadas()
    {
        var repo = new RepositorioAtajosTeclado(_copia.Bd());
        Assert.Empty(await repo.LeerAsync());
        await repo.GuardarAsync(new Dictionary<string, string> { ["LineasN43.BuscarPorImporte"] = "Ctrl+Mayús+B", ["Mayor.Puntear"] = "" });
        var leidas = await repo.LeerAsync();
        Assert.Equal(2, leidas.Count);
        Assert.Equal("Ctrl+Mayús+B", leidas["LineasN43.BuscarPorImporte"]);
        Assert.Equal("", leidas["Mayor.Puntear"]);
        // Guardar sustituye todo lo anterior.
        await repo.GuardarAsync(new Dictionary<string, string> { ["Diario.Modificar"] = "Ctrl+F7" });
        Assert.Equal("Ctrl+F7", Assert.Single(await repo.LeerAsync()).Value);
        await Assert.ThrowsAsync<ArgumentException>(() => repo.GuardarAsync(new Dictionary<string, string> { [new string('x', 101)] = "F7" }));
    }
}
