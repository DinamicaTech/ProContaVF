using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Lineas;
using ProConta.Norma43.UI.VistaModelos;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.UI.Base.Controles;

namespace ProConta.Norma43.Tests;

/// <summary>Pantalla de líneas N43 (norma43/pantallas) sin base de datos: filtros, reglas de las acciones y selección por Id.</summary>
[Trait("Area", "Norma43")]
public sealed class LineasN43Tests
{
    private static LineaN43 L(int id, decimal importe, bool cargo = true, int banco = 1, string concepto = "RECIBO LUZ FICTICIA", int? asiento = null, bool propio = true,
        bool cuenta = false, int ejercicio = 2026, bool cerrado = false, DateTime? fecha = null, string? tipo = "Recibo") =>
        new(id, 1, banco, banco == 1 ? "Banco uno" : "Banco dos", banco == 1 ? "0049 1500 0012345678" : "2100 0001 0099999999", banco == 1 ? "0049" : "2100",
            fecha ?? new DateTime(ejercicio, 3, id), fecha ?? new DateTime(ejercicio, 3, id), ejercicio, cerrado, cargo ? "D" : "H", importe, "02", concepto, "0000012345", null, null,
            banco == 1 ? "5720001" : "5720002", banco == 1 ? "Banco uno" : "Banco dos",
            cuenta || asiento is not null ? [new DestinoLineaN43(10, "6280001", "Suministros ficticios", cargo ? importe : -importe, "MANUAL", null, null)] : [],
            asiento, propio, tipo);

    // ---------- filtros ----------

    [Fact]
    public void Los_filtros_se_combinan_en_Y_y_cada_ficha_se_quita_por_separado()
    {
        var lineas = new[]
        {
            L(1, 120.50m, concepto: "RECIBO LUZ ELÉCTRICA FICTICIA"),
            L(2, 120.50m, cargo: false, banco: 2, concepto: "TRANSFERENCIA DE CLIENTE", cuenta: true),
            L(3, 99m, concepto: "RECIBO AGUA", asiento: 50),
        };
        var f = new FiltroLineasN43(FiltroEstadoN43.Pendientes, Importe: -120.5m);
        Assert.Equal([1, 2], lineas.Where(f.Cumple).Select(l => l.Id));
        // Texto sin distinguir acentos ni mayúsculas, todas las palabras.
        Assert.Equal([1], lineas.Where((f with { Texto = "electrica luz" }).Cumple).Select(l => l.Id));
        Assert.Equal([2], lineas.Where((f with { IdCuentaBancaria = 2 }).Cumple).Select(l => l.Id));
        Assert.Equal([3], lineas.Where(new FiltroLineasN43(FiltroEstadoN43.Contabilizadas).Cumple).Select(l => l.Id));
        Assert.Equal([2], lineas.Where(new FiltroLineasN43(FiltroEstadoN43.ConCuenta).Cumple).Select(l => l.Id));
        Assert.Equal([2, 3], lineas.Where(new FiltroLineasN43(Desde: new DateTime(2026, 3, 2), Hasta: new DateTime(2026, 3, 3)).Cumple).Select(l => l.Id));
        // El texto también busca en las cuentas de destino.
        Assert.Equal([2, 3], lineas.Where(new FiltroLineasN43(Texto: "suministros").Cumple).Select(l => l.Id));

        var todas = new FiltroLineasN43(FiltroEstadoN43.SinCuenta, 1, "luz", 10m, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31));
        Assert.Equal(["estado", "banco", "texto", "importe", "desde", "hasta"], todas.Fichas(_ => "Banco uno").Select(x => x.Clave));
        Assert.Equal("Importe: 10,xx €", todas.Fichas().Single(x => x.Clave == "importe").Texto);
        Assert.Equal("Importe: 10,30 € ± 0,50 €", (todas with { Importe = 10.30m, ImporteConDecimales = true }).Fichas().Single(x => x.Clave == "importe").Texto);
        var sinTexto = todas.Sin("texto");
        Assert.Null(sinTexto.Texto);
        Assert.Equal(todas with { Texto = null }, sinTexto);
        Assert.Empty(FiltroLineasN43.Ninguno.Fichas());
    }

    [Fact]
    public void El_importe_sin_decimales_busca_la_parte_entera_y_con_decimales_un_margen_de_50_centimos()
    {
        // Sin decimales: la parte entera, sin signo.
        Assert.True(FiltroLineasN43.CumpleImporte(100m, false, 100.99m));
        Assert.True(FiltroLineasN43.CumpleImporte(-100m, false, 100.00m));
        Assert.False(FiltroLineasN43.CumpleImporte(100m, false, 101.00m));
        Assert.False(FiltroLineasN43.CumpleImporte(100m, false, 99.99m));
        // Con decimales: ±0,50 €, bordes incluidos.
        Assert.True(FiltroLineasN43.CumpleImporte(100.30m, true, 99.80m));
        Assert.True(FiltroLineasN43.CumpleImporte(100.30m, true, 100.80m));
        Assert.False(FiltroLineasN43.CumpleImporte(100.30m, true, 100.81m));
        Assert.False(FiltroLineasN43.CumpleImporte(100.30m, true, 99.79m));
        // Qué cuenta como «con decimales» en lo que se escribe.
        Assert.False(FiltroLineasN43.TieneDecimales("100"));
        Assert.False(FiltroLineasN43.TieneDecimales("1.234"));
        Assert.True(FiltroLineasN43.TieneDecimales("100,00 €"));
        Assert.True(FiltroLineasN43.TieneDecimales("100,3"));
        Assert.True(FiltroLineasN43.TieneDecimales("100.30"));

        var vm = Pantalla(L(1, 100.20m), L(2, 100.90m), L(3, 101.10m), L(4, 99.60m));
        vm.ImporteFiltro = "100";
        Assert.Equal([1, 2], vm.Filas.Select(f => f.Id));
        vm.ImporteFiltro = "101,00";
        Assert.Equal([2, 3], vm.Filas.Select(f => f.Id));
        vm.ImporteFiltro = "-101,00 €";
        Assert.Equal([2, 3], vm.Filas.Select(f => f.Id));
        vm.ImporteFiltro = "100,10";
        Assert.Equal([1, 4], vm.Filas.Select(f => f.Id));
    }

    // ---------- acciones ----------

    [Fact]
    public void Sin_seleccion_todo_se_desactiva_salvo_reasignar_las_pendientes()
    {
        var a = AccionesLineasN43.Evaluar([]);
        Assert.NotNull(a.AsignarCuenta);
        Assert.NotNull(a.Contabilizar);
        Assert.NotNull(a.Deshacer);
        Assert.NotNull(a.Traspaso);
        Assert.Null(a.Reasignar);
        Assert.Contains("pendientes", a.TextoReasignar);
    }

    [Fact]
    public void Las_acciones_dicen_por_que_no_se_pueden_hacer()
    {
        var sinCuenta = AccionesLineasN43.Evaluar([L(1, 10m)]);
        Assert.Null(sinCuenta.AsignarCuenta);
        Assert.Contains("Asignar cuenta", sinCuenta.Contabilizar);
        Assert.Contains("no está contabilizada", sinCuenta.Deshacer);
        Assert.Null(sinCuenta.PalabrasClave);

        var conCuenta = AccionesLineasN43.Evaluar([L(1, 10m, cuenta: true), L(2, 5m)]);
        Assert.Null(conCuenta.Contabilizar);
        Assert.Equal("Contabilizar (1)", conCuenta.TextoContabilizar);
        Assert.Equal([1], conCuenta.AContabilizar);
        Assert.NotNull(conCuenta.PalabrasClave); // solo con una línea

        var propia = AccionesLineasN43.Evaluar([L(1, 10m, asiento: 7)]);
        Assert.Equal("Recontabilizar", propia.TextoContabilizar);
        Assert.Null(propia.Deshacer);
        Assert.Null(propia.ActualizarTextos);
        Assert.NotNull(propia.Reasignar); // contabilizada: no se reasigna

        // Del ERP con un asiento que no es «de banco limpio»: no se deshace, y el motivo lo dice (norma43/conciliacion 2026-11-25 15:30).
        var erp = AccionesLineasN43.Evaluar([L(1, 10m, asiento: 8, propio: false) with { BloqueoDeshacerErp = "Su asiento 8 es el de una nómina (lleva la 6400000)." }]);
        Assert.Contains("ERP", erp.AsignarCuenta);
        Assert.NotNull(erp.Contabilizar);
        Assert.Contains("ERP", erp.Deshacer);
        Assert.Contains("nómina", erp.Deshacer);
        Assert.Empty(erp.ADeshacer);

        // Del ERP con asiento de banco limpio: se deshace; sus textos no se actualizan, y se le puede asignar cuenta (sustituye su asiento,
        // norma43/asignacion-cuentas 2026-12-08 10:23) salvo si comparte asiento con otras líneas, que pide deshacer antes.
        var limpia = AccionesLineasN43.Evaluar([L(1, 10m, asiento: 8, propio: false)]);
        Assert.Null(limpia.Deshacer);
        Assert.Equal([1], limpia.ADeshacer);
        Assert.Empty(limpia.AActualizar);
        Assert.NotNull(limpia.ActualizarTextos);
        Assert.Null(limpia.AsignarCuenta);
        Assert.Contains("Deshacer el asiento", AccionesLineasN43.Evaluar([L(1, 10m, asiento: 8, propio: false) with { LineasMismoAsiento = [2] }]).AsignarCuenta);

        // Mezcla: deshace la propia y la limpia del ERP; actualiza solo la propia.
        var mezcla = AccionesLineasN43.Evaluar([L(1, 10m, asiento: 7), L(2, 10m, asiento: 8, propio: false),
            L(3, 10m, asiento: 9, propio: false) with { BloqueoDeshacerErp = "nómina" }]);
        Assert.Equal([1, 2], mezcla.ADeshacer);
        Assert.Equal([1], mezcla.AActualizar);

        var cerrada = AccionesLineasN43.Evaluar([L(1, 10m, cuenta: true, ejercicio: 2024, cerrado: true)]);
        Assert.Contains("2024 está cerrado", cerrada.AsignarCuenta);
        Assert.Contains("2024 está cerrado", cerrada.Contabilizar);
        Assert.Null(cerrada.VerAsiento); // consultar sí
    }

    [Fact]
    public void El_traspaso_pide_un_cargo_y_un_abono_del_mismo_importe_en_bancos_distintos_sin_contabilizar()
    {
        Assert.Contains("exactamente dos", AccionesLineasN43.Evaluar([L(1, 10m)]).Traspaso);
        Assert.Contains("cargos", AccionesLineasN43.Evaluar([L(1, 10m), L(2, 10m, banco: 2)]).Traspaso);
        Assert.Contains("no coinciden", AccionesLineasN43.Evaluar([L(1, 10m), L(2, 11m, cargo: false, banco: 2)]).Traspaso);
        Assert.Contains("misma cuenta bancaria", AccionesLineasN43.Evaluar([L(1, 10m), L(2, 10m, cargo: false)]).Traspaso);
        Assert.Contains("contabilizada", AccionesLineasN43.Evaluar([L(1, 10m, asiento: 3), L(2, 10m, cargo: false, banco: 2)]).Traspaso);
        Assert.Null(AccionesLineasN43.Evaluar([L(1, 10m), L(2, 10m, cargo: false, banco: 2)]).Traspaso);
    }

    // ---------- pantalla ----------

    private sealed class SinBd : IBaseDatos
    {
        public string Ruta => "sin-bd";
        public Task<T> EjecutarAsync<T>(Func<ISesionDatos, Task<T>> trabajo, CancellationToken cancelacion = default) => throw new InvalidOperationException("Sin BD en esta prueba");
        public Task<T> EnTransaccionAsync<T>(Func<ISesionDatos, Task<T>> trabajo, CancellationToken cancelacion = default) => throw new InvalidOperationException("Sin BD en esta prueba");
    }

    private sealed class SinDialogos : IDialogosLineasN43
    {
        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) => opciones.Length - 1;
        public string? PedirMotivo(string titulo, string explicacion, string textoBoton) => null;
        public CuentaElegidaN43? ElegirCuenta(ContextoSociedadEjercicio ejercicio, string titulo, string? texto) => null;
        public void VerPropuesta(PropuestaLineaN43 propuesta) { }
        public void PalabrasClave(PalabrasClaveN43VM vm) { }
    }

    private static LineasN43VM Pantalla(params LineaN43[] lineas)
    {
        var bd = new SinBd();
        var vm = new LineasN43VM(new ConsultaLineasN43(bd), new ServicioLineasN43(bd), new ServicioConciliacionN43(bd), new AsignadorCuentasN43(bd), new SinDialogos(),
            new ContextoLineasN43(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("Pruebas"), _ => { }));
        vm.Mostrar(lineas, [new EjercicioLineasN43(9001, 2026, false), new EjercicioLineasN43(9000, 2025, true)]);
        return vm;
    }

    [Fact]
    public void La_seleccion_se_guarda_por_Id_al_filtrar_y_al_volver_a_leer_las_lineas()
    {
        var vm = Pantalla(L(1, 10m, concepto: "RECIBO LUZ"), L(2, 10m, cargo: false, banco: 2, concepto: "TRASPASO RECIBIDO", tipo: "Transferencia"), L(3, 30m, concepto: "RECIBO AGUA"));
        Assert.Equal(3, vm.Filas.Count);
        Assert.Equal("Ejercicio 2026", vm.TextoEjercicios);
        vm.CambiarSeleccion([vm.Filas[0], vm.Filas[1]]);
        Assert.True(vm.AccionTraspaso.Habilitada, vm.AccionTraspaso.Ayuda);

        // Filtrar oculta la 2: la selección la recuerda, pero las acciones actúan solo sobre la visible.
        vm.TextoFiltro = "recibo";
        Assert.Equal([1, 3], vm.Filas.Select(f => f.Id));
        Assert.Equal([1], vm.Seleccion.Select(f => f.Id));
        Assert.Equal(new HashSet<int> { 1, 2 }, vm.IdsSeleccionados.ToHashSet());
        Assert.Contains("seleccionada oculta", vm.Resumen);
        Assert.False(vm.AccionTraspaso.Habilitada);
        Assert.Contains("exactamente dos", vm.AccionTraspaso.Ayuda);
        var ficha = Assert.Single(vm.Fichas);
        Assert.Equal("texto", ficha.Clave);

        // La vista, al restaurar la selección tras filtrar, no la cambia.
        vm.Restaurando = true;
        vm.CambiarSeleccion([]);
        vm.Restaurando = false;
        Assert.Equal([1], vm.Seleccion.Select(f => f.Id));

        // Quitar la ficha vuelve a mostrar la 2, seleccionada.
        ficha.Quitar.Execute(null);
        Assert.Empty(vm.Fichas);
        Assert.Equal([1, 2], vm.Seleccion.Select(f => f.Id));

        // Volver a leer (p. ej. tras contabilizar) conserva la misma fila con los datos nuevos y la selección.
        var fila1 = vm.Filas[0];
        vm.Mostrar([L(1, 10m, concepto: "RECIBO LUZ", asiento: 77), L(2, 10m, cargo: false, banco: 2), L(3, 30m)]);
        Assert.Same(fila1, vm.Filas[0]);
        Assert.Equal("77", fila1.Asiento);
        Assert.Equal([1, 2], vm.Seleccion.Select(f => f.Id));
        // Una línea que desaparece (lote revertido) sale de la selección.
        vm.Mostrar([L(1, 10m, asiento: 77), L(3, 30m)]);
        Assert.Equal([1], vm.IdsSeleccionados);
    }

    [Fact]
    public void El_refresco_tras_una_accion_cambia_las_filas_en_su_sitio_sin_sustituir_la_coleccion()
    {
        // Sustituir la colección hacía que la rejilla perdiera su orden y su posición (norma43/pantallas 2026-11-25 20:40).
        var vm = Pantalla(L(1, 10m), L(2, 20m), L(3, 30m), L(4, 40m));
        vm.EstadoFiltro = vm.Estados.Single(e => e.Valor == FiltroEstadoN43.Pendientes);
        var coleccion = vm.Filas;
        var fila3 = vm.Filas[2];
        vm.CambiarSeleccion([fila3]);

        // A la 3 se le asigna cuenta: sigue pendiente, la misma fila, en el mismo sitio y seleccionada.
        fila3.Datos = L(3, 30m, cuenta: true);
        vm.Filtrar(enSitio: true);
        Assert.Same(coleccion, vm.Filas);
        Assert.Equal([1, 2, 3, 4], vm.Filas.Select(f => f.Id));
        Assert.Same(fila3, vm.Filas[2]);
        Assert.Equal([3], vm.Seleccion.Select(f => f.Id));

        // La 2 se contabiliza: deja de cumplir el filtro y sale sin mover las demás.
        vm.Filas[1].Datos = L(2, 20m, asiento: 9);
        vm.Filtrar(enSitio: true);
        Assert.Same(coleccion, vm.Filas);
        Assert.Equal([1, 3, 4], vm.Filas.Select(f => f.Id));

        // Cambiar un filtro sí sustituye las filas (la tabla común conserva su orden, plataforma/ui-base).
        vm.QuitarFiltros();
        Assert.NotSame(coleccion, vm.Filas);
    }

    [Fact]
    public void Sincronizar_filas_quita_las_que_sobran_y_mete_las_nuevas_en_su_orden()
    {
        var f = Enumerable.Range(1, 5).Select(i => new FilaLineaN43VM(L(i, i))).ToArray();
        var filas = new System.Collections.ObjectModel.ObservableCollection<FilaLineaN43VM>([f[0], f[2], f[3]]);
        LineasN43VM.SincronizarFilas(filas, [f[0], f[1], f[3], f[4]]);
        Assert.Equal([1, 2, 4, 5], filas.Select(x => x.Id));
        LineasN43VM.SincronizarFilas(filas, []);
        Assert.Empty(filas);
    }

    [Fact]
    public void Las_acciones_de_la_pantalla_siguen_a_la_seleccion_y_los_filtros_de_estado_y_banco()
    {
        var vm = Pantalla(L(1, 10m, cuenta: true), L(2, 20m, asiento: 5), L(3, 30m, banco: 2));
        Assert.Equal(3, vm.Bancos.Count); // «Todos» y los dos bancos
        vm.BancoFiltro = vm.Bancos.Single(b => b.Valor == 2);
        Assert.Equal([3], vm.Filas.Select(f => f.Id));
        Assert.StartsWith("Banco: ", Assert.Single(vm.Fichas).Texto);
        vm.QuitarFiltros();
        vm.EstadoFiltro = vm.Estados.Single(e => e.Valor == FiltroEstadoN43.Pendientes);
        Assert.Equal([1, 3], vm.Filas.Select(f => f.Id));
        vm.QuitarFiltros();

        Assert.False(vm.AccionAsignar.Habilitada);
        Assert.True(vm.AccionReasignar.Habilitada);
        vm.CambiarSeleccion([vm.Filas[0], vm.Filas[1]]);
        Assert.True(vm.AccionContabilizar.Habilitada);
        Assert.Equal("Contabilizar (2)", vm.AccionContabilizar.Texto);
        Assert.Equal("Deshacer el asiento…", vm.AccionDeshacer.Texto);
        Assert.True(vm.AccionDeshacer.Habilitada);
        Assert.False(vm.AccionPalabras.Habilitada);
        vm.CambiarSeleccion([vm.Filas[2]]);
        Assert.False(vm.AccionContabilizar.Habilitada);
        Assert.Contains("no tiene cuenta", vm.AccionContabilizar.Ayuda);
        Assert.Equal("Ver el asiento propuesto", vm.AccionVerAsiento.Texto);
    }

    [Fact]
    public void Las_fechas_e_importes_mal_escritos_no_filtran_y_lo_dicen()
    {
        var vm = Pantalla(L(1, 10m), L(2, 20m));
        vm.DesdeTexto = "32/13/2026";
        Assert.NotNull(vm.ErrorFechas);
        Assert.Equal(2, vm.Filas.Count);
        vm.DesdeTexto = "2/3/2026";
        Assert.Null(vm.ErrorFechas);
        Assert.Equal([2], vm.Filas.Select(f => f.Id));
        vm.ImporteFiltro = "abc";
        Assert.True(vm.ImporteNoValido);
        Assert.Equal([2], vm.Filas.Select(f => f.Id));
        vm.ImporteFiltro = "20,00 €";
        Assert.False(vm.ImporteNoValido);
        Assert.Equal(2, vm.Fichas.Count);
    }

    [Fact]
    public void Una_palabra_clave_tiene_que_encajar_con_la_linea_y_llevar_cuenta()
    {
        var linea = L(1, 10m, concepto: "RECIBO ENDESA ENERGIA REF 99");
        Assert.Contains("Falta el texto", ServicioLineasN43.ValidarPalabra(linea, new(null, null, null, " ", null, 5, null))!.Mensaje);
        Assert.Contains("Falta la cuenta", ServicioLineasN43.ValidarPalabra(linea, new(null, null, null, "ENDESA", null, null, null))!.Mensaje);
        Assert.Null(ServicioLineasN43.ValidarPalabra(linea, new(null, null, null, "ENDESA", null, null, ReglasPalabrasClave.EspecialRemesa)));
        Assert.Contains("no encaja", ServicioLineasN43.ValidarPalabra(linea, new(null, null, null, "IBERDROLA", null, 5, null))!.Mensaje);
        // Cargo: el sentido de la palabra clave es el de la 572 (H); D no encajaría.
        Assert.Null(ServicioLineasN43.ValidarPalabra(linea, new(null, "0049", "H", "ENDESA", "REF 99", 5, null)));
        Assert.NotNull(ServicioLineasN43.ValidarPalabra(linea, new(null, "0049", "D", "ENDESA", null, 5, null)));
        Assert.NotNull(ServicioLineasN43.ValidarPalabra(linea, new(null, "2100", null, "ENDESA", null, 5, null)));
    }

    [Fact]
    public void El_dialogo_de_palabras_clave_solo_acepta_trozos_literales_del_concepto()
    {
        var bd = new SinBd();
        var vm = new PalabrasClaveN43VM(new ServicioLineasN43(bd), new SinDialogos(), "T01", L(1, 10m, concepto: "RECIBO ENDESA ENERGIA"), new ContextoSociedadEjercicio("T01", 9001, 2026));
        Assert.False(vm.UsarSeleccion("", segunda: false));
        Assert.NotNull(vm.Error);
        Assert.False(vm.UsarSeleccion("IBERDROLA", segunda: false));
        Assert.True(vm.UsarSeleccion(" ENDESA ", segunda: false));
        Assert.Equal("ENDESA", vm.Palabra);
        Assert.Null(vm.Error);
        Assert.True(vm.UsarSeleccion("ENERGIA", segunda: true));
        var e = vm.Edicion;
        Assert.Equal(("0049", "H", "ENDESA", "ENERGIA"), (e.Entidad, e.Sentido, e.PalabraClave, e.PalabraClave2));
        vm.SoloBanco = false;
        vm.SoloSentido = false;
        Assert.Equal((null, null), (vm.Edicion.Entidad, vm.Edicion.Sentido));
    }

    // ---------- deshacer los asientos del ERP (norma43/conciliacion 2026-11-25 15:30) ----------

    private static AsientoErpN43 Erp(params string[] cuentas) => new(8, true, cuentas, false, null, [1]);

    [Fact]
    public void Solo_se_deshace_el_asiento_del_ERP_de_banco_limpio_y_el_motivo_dice_por_que_no()
    {
        Assert.Null(AsientosErpN43.Bloqueo(Erp("6280001", "5720001"), "5720001"));
        Assert.Null(AsientosErpN43.Bloqueo(Erp("5230100", "5720001", "6260011"), "5720001")); // reparto con comisión
        Assert.Null(AsientosErpN43.Bloqueo(Erp("4751000", "5720001"), "5720001"));             // pago de retenciones a Hacienda
        Assert.Null(AsientosErpN43.Bloqueo(Erp("5720001", "5720002"), "5720002"));             // traspaso: lleva la de este banco
        Assert.Null(AsientosErpN43.Bloqueo(Erp("6280001", "5720001"), null));                  // sin banco conocido basta una 572

        Assert.Contains("ya no existe", AsientosErpN43.Bloqueo(null, "5720001"));
        Assert.Contains("ContaSol", AsientosErpN43.Bloqueo(Erp("6280001", "5720001") with { ImportadoContaSol = false }, "5720001"));
        Assert.Contains("factura", AsientosErpN43.Bloqueo(Erp("4300019", "7050030", "4770021"), "5720001"));
        Assert.Contains("factura", AsientosErpN43.Bloqueo(Erp("6280001", "5720001") with { LibroIva = true }, "5720001"));
        Assert.Contains("una factura de compra", AsientosErpN43.Bloqueo(Erp("4000001", "5720001") with { UsadoPor = "una factura de compra" }, "5720001"));
        Assert.Contains("nómina", AsientosErpN43.Bloqueo(Erp("6400000", "4650102", "4751000", "4760003"), "5720001"));
        // La 555 puente como contrapartida (movimiento aparcado sin cuenta) no lo impide (propietario 2026-11-25 16:52), y en un banco ficticio
        // (remesas) la 555 es la propia cuenta del banco.
        Assert.Null(AsientosErpN43.Bloqueo(Erp("5720001", "5550017"), "5720001"));
        Assert.Null(AsientosErpN43.Bloqueo(Erp("5550025", "4300001"), "5550025"));
        Assert.Null(AsientosErpN43.Bloqueo(Erp("5550025", "4300001"), null));
        Assert.Contains("movimiento dividido", AsientosErpN43.Bloqueo(Erp("5550045", "4300001"), "5720001")); // fracción de un SPLIT del ERP
        Assert.Contains("no lleva la cuenta 5720001", AsientosErpN43.Bloqueo(Erp("4300001", "7050000"), "5720001"));
        Assert.Contains("ninguna cuenta de banco", AsientosErpN43.Bloqueo(Erp("4300001", "7050000"), null));
        Assert.Contains("5720001", AsientosErpN43.Bloqueo(Erp("6280001", "5720009"), "5720001"));
    }

    // ---------- contabilizar pendientes (norma43/conciliacion 2026-11-29 09:40) ----------

    [Fact]
    public void Contabilizar_pendientes_trata_las_pendientes_visibles_de_ejercicios_abiertos_y_deja_las_remesas_sin_explotar()
    {
        var lineas = new[]
        {
            L(1, 10m),                                      // sin cuenta
            L(2, 20m, cuenta: true),                        // con cuenta
            L(3, 30m, asiento: 70),                         // contabilizada
            L(4, 40m, cerrado: true),                       // ejercicio cerrado
            L(5, 50m, cargo: false, cuenta: true) with { Especial = ReglasPalabrasClave.EspecialRemesa },          // remesa sin explotar
            L(6, 60m, cargo: false, cuenta: true) with { Especial = ReglasPalabrasClave.EspecialRemesa, IdExtractoDesglose = 9 }, // explotada
        };
        Assert.Equal([1, 2, 6], AccionesLineasN43.ParaContabilizarPendientes(lineas).Select(l => l.Id));
    }

    [Fact]
    public void Las_aparcadas_en_la_555_cuentan_como_pendientes_y_se_pueden_reasignar_y_cambiar_de_cuenta()
    {
        var aparcada = L(1, 10m, asiento: 80) with { EnPendientes = true };
        Assert.True(aparcada.AparcadaContabilizada);
        Assert.Equal("En la 555", FiltroLineasN43.TextoEstado(aparcada));
        Assert.True(new FiltroLineasN43(FiltroEstadoN43.Pendientes).Cumple(aparcada));
        Assert.False(new FiltroLineasN43(FiltroEstadoN43.Contabilizadas).Cumple(aparcada));
        var a = AccionesLineasN43.Evaluar([aparcada]);
        Assert.Null(a.Reasignar);
        Assert.Null(a.AsignarCuenta);

        // Del ERP: solo si su asiento es «de banco limpio» y solo suyo, esté o no en la 555 (norma43/asignacion-cuentas 2026-12-08 10:23).
        var erp = L(2, 10m, asiento: 81, propio: false) with { EnPendientes = true };
        Assert.True(AccionesLineasN43.ErpSustituible(erp));
        Assert.Null(AccionesLineasN43.Evaluar([erp]).AsignarCuenta);
        Assert.False(AccionesLineasN43.ErpSustituible(erp with { LineasMismoAsiento = [3] }));
        Assert.NotNull(AccionesLineasN43.Evaluar([erp with { BloqueoDeshacerErp = "Es una nómina." }]).AsignarCuenta);
        Assert.Null(AccionesLineasN43.Evaluar([erp with { EnPendientes = false }]).AsignarCuenta);
    }

    [Fact]
    public void La_reclasificacion_de_la_555_lleva_cada_cuenta_a_su_lado_y_la_555_por_el_total_y_cuadra()
    {
        // Cargo repartido: las cuentas al Debe (importe firmado positivo) y la 555 al Haber.
        var cargo = ServicioConciliacionN43.Reclasificacion(7, [new(1, "6400001", "Sueldos", 1000m, null, null), new(2, "6290001", "Otros", 500m, null, 3)],
            "5550015", new DateTime(2026, 10, 1), "PAGO NOMINA");
        Assert.Equal(new DateTime(2026, 10, 1), cargo.Fecha);
        Assert.True(cargo.Cuadrado);
        Assert.Contains(cargo.Apuntes, x => x is { Cuenta: "6400001", AlDebe: true, Importe: 1000m });
        Assert.Contains(cargo.Apuntes, x => x is { Cuenta: "6290001", AlDebe: true, Importe: 500m, IdCentroCoste: 3 });
        Assert.Contains(cargo.Apuntes, x => x is { Cuenta: "5550015", AlDebe: false, Importe: 1500m });
        // Abono: al revés.
        var abono = ServicioConciliacionN43.Reclasificacion(8, [new(1, "4751001", "Retenciones", -200m, null, null)], "5550015", new DateTime(2026, 10, 1), null);
        Assert.True(abono.Cuadrado);
        Assert.Contains(abono.Apuntes, x => x is { Cuenta: "4751001", AlDebe: false, Importe: 200m });
        Assert.Contains(abono.Apuntes, x => x is { Cuenta: "5550015", AlDebe: true, Importe: 200m });
        Assert.Contains("5550015", abono.Descripcion);
    }

    // ---------- ir a unas líneas (norma43/pantallas 2026-12-11 10:40) ----------

    [Fact]
    public void El_filtro_de_texto_con_almohadilla_busca_por_Id_exacto()
    {
        var lineas = new[] { L(5, 10m, concepto: "RECIBO 15"), L(15, 10m, concepto: "RECIBO LUZ"), L(150, 20m, concepto: "RECIBO AGUA", fecha: new DateTime(2026, 4, 1)) };
        Assert.Equal([15], lineas.Where(new FiltroLineasN43(Texto: "#15").Cumple).Select(l => l.Id));
        Assert.Equal([5, 150], lineas.Where(new FiltroLineasN43(Texto: "#5 #150").Cumple).Select(l => l.Id));
        // Con otras palabras, se combinan en Y.
        Assert.Equal([150], lineas.Where(new FiltroLineasN43(Texto: "#5 #150 agua").Cumple).Select(l => l.Id));
        Assert.Null(FiltroLineasN43.IdDePalabra("#"));
        Assert.Null(FiltroLineasN43.IdDePalabra("#12a"));
        Assert.Equal("#3 #7", FiltroLineasN43.TextoIds([3, 7, 3]));
    }

    // ---------- número y notas del movimiento (norma43/pantallas 2026-12-20 19:34) ----------

    [Fact]
    public void El_texto_busca_tambien_en_las_notas_pero_no_en_el_importe()
    {
        var lineas = new[]
        {
            L(1, 37.03m, concepto: "TRANSACCION CONTACTLESS FICTICIA") with { Notas = "Factura solicitada por email el 13/12/2026" },
            L(2, 45m, concepto: "RECIBO REF 3712") with { Notas = null },
        };
        Assert.Equal([1], lineas.Where(new FiltroLineasN43(Texto: "solicitada email").Cumple).Select(l => l.Id));
        // «37» es texto: encuentra la referencia 3712 del concepto, no el importe de 37,03 € (para eso está el filtro de importe).
        Assert.Equal([2], lineas.Where(new FiltroLineasN43(Texto: "37").Cumple).Select(l => l.Id));
        Assert.Equal([1], lineas.Where(new FiltroLineasN43(Importe: 37m).Cumple).Select(l => l.Id));
    }

    [Fact]
    public void La_fila_ensena_el_numero_del_movimiento_y_sus_notas_y_Notas_pide_una_sola_linea()
    {
        var vm = Pantalla(L(6087, 37.03m, fecha: new DateTime(2026, 6, 1)) with { Notas = "Reclamar exceso\nal Ayuntamiento" }, L(2, 10m));
        var fila = vm.Filas.Single(f => f.Id == 6087);
        Assert.Equal("6087", fila.Numero);
        Assert.Equal("Reclamar exceso al Ayuntamiento", fila.Notas);
        Assert.Contains("Notas…", vm.Filas.Single(f => f.Id == 2).AyudaNotas);
        vm.CambiarSeleccion([fila]);
        Assert.True(vm.AccionNotas.Habilitada, vm.AccionNotas.Ayuda);
        vm.CambiarSeleccion(vm.Filas.ToList());
        Assert.False(vm.AccionNotas.Habilitada);
        Assert.Contains("un solo movimiento", vm.AccionNotas.Ayuda);
    }

    [Fact]
    public void Ir_a_unas_lineas_deja_marcados_solo_sus_ejercicios()
    {
        var vm = Pantalla(L(1, 10m));
        Assert.Equal([2026], vm.AniosMarcados);
        Assert.True(vm.MarcarSoloEjercicios([2025]));
        Assert.Equal([2025], vm.AniosMarcados);
        // Ya estaban así: no hace falta volver a leer.
        Assert.False(vm.MarcarSoloEjercicios([2025]));
        // Un año que la sociedad no tiene no cambia nada.
        Assert.False(vm.MarcarSoloEjercicios([2019]));
        Assert.Equal([2025], vm.AniosMarcados);
    }

    [Fact]
    public void Ir_a_unas_lineas_quita_los_filtros_y_escribe_sus_Id_en_la_busqueda()
    {
        var vm = Pantalla(L(1, 10m, concepto: "RECIBO LUZ"), L(2, 10m, cargo: false, banco: 2), L(3, 30m, concepto: "RECIBO AGUA"));
        vm.TextoFiltro = "luz";
        vm.MostrarLineas([3, 2]);
        Assert.Equal("#2 #3", vm.TextoFiltro);
        Assert.Equal(new HashSet<int> { 2, 3 }, vm.Filas.Select(f => f.Id).ToHashSet());
        Assert.Equal(new HashSet<int> { 2, 3 }, vm.IdsSeleccionados.ToHashSet());
        Assert.Contains(vm.Actual?.Id ?? 0, new[] { 2, 3 });
    }

    [Fact]
    public void Con_mas_de_veinte_lineas_no_se_escriben_en_la_busqueda()
    {
        var lineas = Enumerable.Range(1, LineasN43VM.MaximoLineasEnBusqueda + 2).Select(i => L(i, i)).ToArray();
        var vm = Pantalla(lineas);
        var ids = lineas.Take(LineasN43VM.MaximoLineasEnBusqueda + 1).Select(l => l.Id).ToList();
        vm.MostrarLineas(ids);
        Assert.Equal("", vm.TextoFiltro);
        Assert.Equal(lineas.Length, vm.Filas.Count);
        Assert.Equal(ids.Count, vm.IdsSeleccionados.Count);
    }

    // ---------- aparcadas en la 555 de pendientes (norma43/pantallas 2026-12-13 14:19) ----------

    [Fact]
    public void Una_linea_aparcada_en_la_555_admite_dividendos_activos_y_traspaso_sin_deshacer_su_asiento()
    {
        var aparcada = L(1, 300m, asiento: 70) with { EnPendientes = true };
        Assert.True(aparcada.AparcadaSustituible && aparcada.PendienteDeAplicar);
        var a = AccionesLineasN43.Evaluar([aparcada]);
        Assert.Null(a.PagoDividendos);
        Assert.Null(Remesas.ServicioRemesasN43.BloqueoPagoDividendos(aparcada));
        Assert.Null(ServicioActivosN43.Bloqueo(aparcada));
        var abono = L(2, 300m, cargo: false, banco: 2);
        Assert.Null(AccionesLineasN43.Evaluar([aparcada, abono]).Traspaso);
    }

    [Fact]
    public void Del_ERP_solo_vale_la_aparcada_con_asiento_de_banco_limpio_y_solo_suyo()
    {
        var limpia = L(1, 300m, asiento: 70, propio: false) with { EnPendientes = true };
        Assert.True(limpia.AparcadaSustituible);
        Assert.Null(AccionesLineasN43.Evaluar([limpia]).PagoDividendos);
        var compartida = limpia with { LineasMismoAsiento = [9] };
        Assert.False(compartida.AparcadaSustituible);
        Assert.NotNull(AccionesLineasN43.Evaluar([compartida]).PagoDividendos);
        var conIva = limpia with { BloqueoDeshacerErp = "Lleva IVA." };
        Assert.False(conIva.AparcadaSustituible);
        Assert.NotNull(ServicioActivosN43.Bloqueo(conIva));
    }

    [Fact]
    public void Una_linea_contabilizada_con_su_cuenta_sigue_pidiendo_deshacer_el_asiento()
    {
        var contabilizada = L(1, 300m, asiento: 70);
        Assert.False(contabilizada.PendienteDeAplicar);
        Assert.Contains("Deshacer el asiento", AccionesLineasN43.Evaluar([contabilizada]).PagoDividendos);
        Assert.NotNull(Remesas.ServicioRemesasN43.BloqueoPagoDividendos(contabilizada));
        Assert.NotNull(ServicioActivosN43.Bloqueo(contabilizada));
        Assert.NotNull(AccionesLineasN43.Evaluar([contabilizada, L(2, 300m, cargo: false, banco: 2)]).Traspaso);
    }
}
