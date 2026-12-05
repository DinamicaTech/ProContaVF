using ProConta.Contabilidad.Plantillas;
using ProConta.Contabilidad.UI.Plantillas;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>Pantalla Parámetros y tablas › Plantillas de asiento sin BD (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44).</summary>
[Trait("Area", "Contabilidad")]
public sealed class EditorPlantillasVMTests
{
    /// <summary>Las plantillas de serie en memoria, con ids y usos.</summary>
    private sealed class AlmacenFalso : IAlmacenPlantillas
    {
        public readonly Dictionary<int, PlantillaAsiento> Plantillas = [];
        public readonly Dictionary<int, int> Usos = [];
        public int Guardadas;
        public bool PuedeEditar = true;

        public AlmacenFalso()
        {
            var id = 1;
            foreach (var p in CatalogoSerie.Plantillas) Plantillas[id] = p with { IdPlantilla = id++ };
        }

        public Task<bool> PuedeEditarAsync() => Task.FromResult(PuedeEditar);

        public Task<IReadOnlyList<ResumenPlantilla>> ListarAsync(string idSociedad) => Task.FromResult<IReadOnlyList<ResumenPlantilla>>(
            Plantillas.Values.Select(p => new ResumenPlantilla(p, Usos.GetValueOrDefault(p.IdPlantilla), CatalogoSerie.EstaCambiada(p))).ToList());

        public Task<Resultado<PlantillaAsiento>> GuardarAsync(PlantillaAsiento p)
        {
            Guardadas++;
            var g = p with { IdPlantilla = p.IdPlantilla > 0 ? p.IdPlantilla : Plantillas.Keys.Max() + 1 };
            Plantillas[g.IdPlantilla] = g;
            return Task.FromResult(Resultado<PlantillaAsiento>.Correcto(g));
        }

        public Task<Resultado<int>> ActivarAsync(IReadOnlyList<int> ids, bool activa)
        {
            foreach (var id in ids) Plantillas[id] = Plantillas[id] with { Activa = activa };
            return Task.FromResult(Resultado<int>.Correcto(ids.Count));
        }

        public Task<Resultado<int>> EliminarAsync(IReadOnlyList<int> ids)
        {
            foreach (var id in ids) Plantillas.Remove(id);
            return Task.FromResult(Resultado<int>.Correcto(ids.Count));
        }

        public Task<Resultado<PlantillaAsiento>> VolverASerieAsync(int idPlantilla)
        {
            var p = Plantillas[idPlantilla];
            Plantillas[idPlantilla] = CatalogoSerie.DeClave(p.ClaveSerie)! with { IdPlantilla = idPlantilla, Activa = p.Activa };
            return Task.FromResult(Resultado<PlantillaAsiento>.Correcto(Plantillas[idPlantilla]));
        }

        public Task<IReadOnlyList<AsientoParaEjemplo>> AsientosParaEjemploAsync(ContextoSociedadEjercicio contexto, string? texto) =>
            Task.FromResult<IReadOnlyList<AsientoParaEjemplo>>([]);

        public Task<Resultado<PlantillaAsiento>> CopiarAsientoEnEjemploAsync(PlantillaAsiento p, int idAsiento) => Task.FromResult(Resultado<PlantillaAsiento>.Correcto(p));
    }

    private sealed class DialogosFalsos : IDialogosPlantillas
    {
        public DatosNuevaPlantilla? Nueva;
        public DatosNuevaPlantilla? PedirNueva(string titulo, string textoAceptar, DatosNuevaPlantilla propuesta, IReadOnlyList<PlantillaAsiento> bases, Func<string, string?> errorNombre) => Nueva;
        public Task<int?> ElegirAsientoAsync(Func<string, Task<IReadOnlyList<AsientoParaEjemplo>>> buscar) => Task.FromResult<int?>(null);
    }

    private readonly AlmacenFalso _almacen = new();
    private readonly DialogosFalsos _dialogos = new();
    private readonly List<string> _preguntas = [];
    private int _respuesta;

    private EditorPlantillasVM Editor() => new(_almacen, new ContextoMantenimiento(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("operador.prueba")),
        _ => { }, (titulo, _, _, _) => { _preguntas.Add(titulo); return _respuesta; }, _dialogos, new AccionesPlantillas { VerAsientos = n => _vistosEnDiario.Add(n) },
        crearVista: _ => new object(), retardoVistaPrevia: TimeSpan.Zero);

    private readonly List<string> _vistosEnDiario = [];

    private static FilaPlantillaVM Fila(EditorPlantillasVM vm, string clave) => vm.Todas.Single(f => f.Plantilla.ClaveSerie == clave);

    /// <summary>
    /// mantenimiento 2026-12-04 20:17: en la lista, el nombre y la segunda línea no se cortan por abajo: la fila crece con su contenido
    /// (antes tenía el alto fijo de una línea). Se construye la pantalla de verdad con los recursos de la aplicación.
    /// </summary>
    [Fact]
    public void En_la_lista_la_fila_crece_con_su_contenido_en_vez_de_cortarlo() => EnSta(() =>
    {
        if (System.Windows.Application.Current is null) _ = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        System.Windows.Application.Current!.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/ProConta.UI.Base;component/Themes/ProConta.xaml", UriKind.Absolute),
        });
        var tesoreria = _almacen.Plantillas.Values.Single(p => p.ClaveSerie == "pago-tesoreria");
        _almacen.Plantillas[tesoreria.IdPlantilla] = tesoreria with
        {
            Nombre = "Pago con la tarjeta de crédito de la empresa de un gasto de viaje del administrador, con su IVA deducible",
        };
        var vm = Editor();
        vm.CargarAsync(soloLectura: false).GetAwaiter().GetResult();
        var vista = new VistaPlantillasAsiento(vm);
        vista.Measure(new System.Windows.Size(1400, 900));
        vista.Arrange(new System.Windows.Rect(0, 0, 1400, 900));
        vista.UpdateLayout();

        var tabla = (System.Windows.Controls.DataGrid)vista.FindName("Tabla");
        var filas = Descendientes<System.Windows.Controls.DataGridRow>(tabla).ToList();
        Assert.NotEmpty(filas);
        var alto = (double)System.Windows.Application.Current.FindResource("Alto.Fila");
        // Nombre y segunda línea: más de una línea en todas las filas.
        Assert.All(filas, f => Assert.True(f.ActualHeight > alto, $"Fila de {((FilaPlantillaVM)f.DataContext).Plantilla.Nombre}: {f.ActualHeight}"));
        // El nombre largo pasa a varias líneas y la fila crece con él.
        var larga = filas.Single(f => ((FilaPlantillaVM)f.DataContext).Plantilla.ClaveSerie == "pago-tesoreria");
        var corta = filas.First(f => ((FilaPlantillaVM)f.DataContext).Plantilla.ClaveSerie == "anular-asiento");
        Assert.True(larga.ActualHeight > corta.ActualHeight, $"larga {larga.ActualHeight}, corta {corta.ActualHeight}");
        Assert.True(larga.ActualHeight >= larga.DesiredSize.Height - 0.5);
    });

    /// <summary>La lupa de Centro y de Cuenta sustituye la fórmula si era solo un código entre comillas; si no, inserta.</summary>
    [Fact]
    public void El_texto_entre_comillas_de_una_formula_se_reconoce_para_sustituirlo()
    {
        Assert.Equal("A01", VistaPlantillasAsiento.Literal(" \"A01\" "));
        Assert.Equal("", VistaPlantillasAsiento.Literal("\"\""));
        Assert.Null(VistaPlantillasAsiento.Literal("Centro"));
        Assert.Null(VistaPlantillasAsiento.Literal("Si(Importe > 0; \"A01\"; \"B02\")"));
        Assert.Null(VistaPlantillasAsiento.Literal(null));
    }

    private static IEnumerable<T> Descendientes<T>(System.Windows.DependencyObject raiz) where T : System.Windows.DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var hijo = System.Windows.Media.VisualTreeHelper.GetChild(raiz, i);
            if (hijo is T t) yield return t;
            foreach (var d in Descendientes<T>(hijo)) yield return d;
        }
    }

    private static void EnSta(Action accion)
    {
        Exception? error = null;
        var hilo = new Thread(() => { try { accion(); } catch (Exception ex) { error = ex; } });
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        hilo.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    [Fact]
    public async Task LaListaSeAgrupaEnGuiasCorreccionesYDeSistemaYLaPrimeraQuedaElegidaSinCambios()
    {
        var vm = Editor();
        await vm.CargarAsync(soloLectura: false);
        Assert.Equal(8, vm.Todas.Count);
        Assert.Equal(["Guías", "Correcciones", "De sistema"], vm.Filas.Groups.Cast<System.Windows.Data.CollectionViewGroup>().Select(g => (string)g.Name));
        Assert.NotNull(vm.Ficha);
        Assert.False(vm.TieneCambios);
        Assert.True(vm.Ficha!.SePuedeGuardar, string.Join(" | ", vm.Ficha.Problemas.Select(p => p.Mensaje)));
        Assert.Equal("de serie", Fila(vm, "anular-asiento").Etiqueta);
        Assert.Equal("sistema", vm.Todas.Single(f => f.EsSistema).Etiqueta);

        vm.Busqueda = "tesorería";
        Assert.Contains(vm.Filas.Cast<FilaPlantillaVM>(), f => f.Plantilla.ClaveSerie == "pago-tesoreria");
        Assert.DoesNotContain(vm.Filas.Cast<FilaPlantillaVM>(), f => f.Plantilla.ClaveSerie == "nomina");
    }

    [Fact]
    public async Task LaDeUnaSolaEmpresaLlevaSuNombreEnLaSegundaLinea()
    {
        var nomina = _almacen.Plantillas.Values.Single(p => p.ClaveSerie == "nomina");
        _almacen.Plantillas[50] = nomina with { IdPlantilla = 50, ClaveSerie = null, IdSociedad = "T01" };
        var vm = Editor();
        await vm.CargarAsync(soloLectura: false);
        var filas = vm.Todas.Where(f => f.EsSistema).ToList();
        Assert.Equal(2, filas.Count);
        Assert.DoesNotContain("Sociedad sintética", filas.Single(f => f.Plantilla.IdSociedad is null).Subtitulo);
        Assert.Equal("Proceso «nominas» · Sociedad sintética · 0 asientos", filas.Single(f => f.Plantilla.IdSociedad == "T01").Subtitulo);
    }

    [Fact]
    public async Task AlCambiarDePlantillaConCambiosPreguntaYSeguirEditandoSeQuedaEnElla()
    {
        var vm = Editor();
        await vm.CargarAsync(false);
        var tesoreria = Fila(vm, "pago-tesoreria");
        var anular = Fila(vm, "anular-asiento");
        Assert.True(await vm.CambiarSeleccionAsync([tesoreria]));
        vm.Ficha!.Descripcion = "Otra descripción";
        Assert.True(vm.TieneCambios);
        Assert.True(tesoreria.SinGuardar);

        _respuesta = 2; // Seguir editando
        Assert.False(await vm.CambiarSeleccionAsync([anular]));
        Assert.Equal(tesoreria, vm.Actual);
        Assert.Equal("Otra descripción", vm.Ficha.Descripcion);

        _respuesta = 1; // Descartar
        Assert.True(await vm.CambiarSeleccionAsync([anular]));
        Assert.Equal(anular, vm.Actual);
        Assert.False(vm.TieneCambios);
        Assert.False(tesoreria.SinGuardar);
        Assert.Equal(0, _almacen.Guardadas);

        // Guardar desde la pregunta guarda y sigue.
        vm.Ficha!.Descripcion = "Cambiada";
        _respuesta = 0;
        Assert.True(await vm.CambiarSeleccionAsync([tesoreria]));
        Assert.Equal(1, _almacen.Guardadas);
        Assert.Equal("cambiada", anular.Etiqueta);
        Assert.Equal(3, _preguntas.Count);
    }

    [Fact]
    public async Task ConErroresNoSeGuardaYElNombreMalEscritoSeArreglaConSuBoton()
    {
        var vm = Editor();
        await vm.CargarAsync(false);
        await vm.CambiarSeleccionAsync([Fila(vm, "pago-tesoreria")]);
        var ficha = vm.Ficha!;
        ficha.Lineas[1].Cuenta = "CuentaTesorera";
        Assert.False(ficha.SePuedeGuardar);
        Assert.Equal("Líneas (2) · 1 ⚠", ficha.TituloLineas);
        Assert.NotNull(ficha.Lineas[1].ErrorCuenta);
        Assert.False(await vm.GuardarAsync());
        Assert.Equal(0, _almacen.Guardadas);
        Assert.Equal(PestanaPlantilla.Lineas, ficha.Pestana);

        var problema = Assert.Single(ficha.Problemas, p => p.TieneArreglo);
        Assert.Equal("Cambiar a «CuentaTesoreria»", problema.TextoArreglo);
        problema.ArreglarCommand.Execute(null);
        Assert.Equal("CuentaTesoreria", ficha.Lineas[1].Cuenta);
        Assert.True(ficha.SePuedeGuardar);
        Assert.False(vm.TieneCambios); // ha vuelto a quedar como estaba
    }

    [Fact]
    public async Task RenombrarUnDatoCambiaSusFormulasYLaVistaPreviaSigueCuadrando()
    {
        var vm = Editor();
        await vm.CargarAsync(false);
        await vm.CambiarSeleccionAsync([Fila(vm, "pago-tesoreria")]);
        var ficha = vm.Ficha!;
        Assert.True(ficha.EstadoCorrecto);
        ficha.Datos[0].Nombre = "Pagado";
        Assert.Equal(["Pagado", "Pagado"], ficha.Lineas.Select(l => l.Importe));
        Assert.Contains("2 fórmulas", ficha.Aviso);
        Assert.True(ficha.EstadoCorrecto, ficha.EstadoVistaPrevia);
        Assert.Equal(1, ficha.AsientosPrevios.Count);
    }

    [Fact]
    public async Task LasLineasSeMuevenEntreAsientosYSeRenumeran()
    {
        var vm = Editor();
        await vm.CargarAsync(false);
        await vm.CambiarSeleccionAsync([Fila(vm, "pago-tesoreria")]);
        var ficha = vm.Ficha!;
        ficha.LineaSeleccionada = ficha.Lineas[0];
        ficha.PasarANuevoAsientoCommand.Execute(null);
        Assert.Equal([1, 2], ficha.Lineas.Select(l => l.NumeroAsiento));
        Assert.Equal(2, ficha.NumeroAsientos);
        Assert.False(ficha.EstadoCorrecto); // dos asientos de una línea: ninguno cuadra
        ficha.LineaSeleccionada = ficha.Lineas[1];
        ficha.PasarAAsiento(1);
        Assert.Equal([1, 1], ficha.Lineas.Select(l => l.NumeroAsiento));
        Assert.Equal([1, 2], ficha.Lineas.Select(l => l.Posicion));
        Assert.True(ficha.EstadoCorrecto, ficha.EstadoVistaPrevia);
    }

    [Fact]
    public async Task NuevaPlantillaSeCreaSinGuardarYCancelarLaQuita()
    {
        var vm = Editor();
        await vm.CargarAsync(false);
        _dialogos.Nueva = new DatosNuevaPlantilla("Pago con tarjeta", ClasePlantilla.Guia, OrigenPlantilla.Ninguno, Fila(vm, "pago-tesoreria").Id);
        vm.NuevaCommand.Execute(null);
        Assert.Equal(9, vm.Todas.Count);
        Assert.True(vm.Actual!.EsNueva);
        Assert.True(vm.TieneCambios);
        Assert.Equal(PestanaPlantilla.Lineas, vm.Ficha!.Pestana);
        Assert.Equal(["H", "D"], vm.Ficha.Lineas.Select(l => l.Lado)); // una guía no tiene Mismo ni Contrario

        vm.CancelarCommand.Execute(null);
        Assert.Equal(8, vm.Todas.Count);
        Assert.False(vm.TieneCambios);
    }

    [Fact]
    public async Task LaUsadaNoSeEliminaLaDeSistemaEsDeSoloLecturaYVolverASerie()
    {
        var vm = Editor();
        await vm.CargarAsync(false);
        var anular = Fila(vm, "anular-asiento");
        _almacen.Usos[anular.Id] = 3;
        await vm.CargarAsync(false);
        anular = Fila(vm, "anular-asiento");
        await vm.CambiarSeleccionAsync([anular]);
        Assert.False(vm.PuedeEliminar);
        Assert.Contains("desactívala", vm.AyudaEliminar);
        Assert.True(vm.PuedeVerAsientos);
        vm.VerAsientosCommand.Execute(null);
        Assert.Equal(["Anular asiento"], _vistosEnDiario);

        var nomina = vm.Todas.Single(f => f.EsSistema);
        await vm.CambiarSeleccionAsync([nomina]);
        Assert.True(vm.Ficha!.SoloLectura);
        Assert.False(vm.PuedeEliminar);
        Assert.False(vm.ActivarCommand.CanExecute(null) || vm.DesactivarCommand.CanExecute(null));

        // Cambiada en la BD: «Volver a la versión de serie» la deja como viene.
        _almacen.Plantillas[anular.Id] = _almacen.Plantillas[anular.Id] with { Descripcion = "Mía" };
        await vm.CargarAsync(false);
        anular = Fila(vm, "anular-asiento");
        await vm.CambiarSeleccionAsync([anular]);
        Assert.True(vm.PuedeVolverASerie);
        _respuesta = 0;
        vm.VolverASerieCommand.Execute(null);
        Assert.False(anular.Cambiada);
        Assert.Equal(CatalogoSerie.DeClave("anular-asiento")!.Descripcion, vm.Ficha!.Descripcion);
    }

    [Fact]
    public async Task EditarEstaPlantillaLaDejaElegidaAunqueEsteDesactivada()
    {
        var vm = Editor();
        var socio = _almacen.Plantillas.Values.Single(p => p.ClaveSerie == "pago-socio");
        _almacen.Plantillas[socio.IdPlantilla] = socio with { Activa = false };
        await vm.ElegirPorIdAsync(socio.IdPlantilla);
        await vm.CargarAsync(false);
        Assert.Equal(socio.IdPlantilla, vm.Actual!.Id);
        Assert.False(vm.SoloActivas);
        Assert.Contains(vm.Filas.Cast<FilaPlantillaVM>(), f => f.Id == socio.IdPlantilla);
    }
}
