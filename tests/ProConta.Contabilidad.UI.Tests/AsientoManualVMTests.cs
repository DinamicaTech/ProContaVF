using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Plantillas;
using ProConta.Contabilidad.UI.Asientos;
using ProConta.Datos.Esquema.Migraciones;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>Pantalla de asiento manual sin BD (contabilidad/pantallas, PR 2 de contabilidad/plantillas-asiento).</summary>
[Trait("Area", "Contabilidad")]
public class AsientoManualVMTests
{
    private static readonly ContextoSociedadEjercicio Ctx = new("T01", 1, 2026);
    private static readonly IReadOnlyList<PlantillaAsiento> Catalogo =
        PlantillasJson.LeerCatalogo(SemillaPlantillasAsiento.JsonCatalogo).Select((p, i) => p with { IdPlantilla = i + 1 }).ToList();

    /// <summary>Fuente en memoria: cuentas del ejercicio, trimestre activo 2, un asiento manual (1) y uno automático (2); anota lo que se grabaría.</summary>
    private sealed class Fuente : IFuenteAsientoManual
    {
        public readonly List<(PropuestaPlantilla Propuesta, string Motivo)> Ejecutadas = [];
        public readonly List<(IReadOnlyList<Asiento> Asientos, string Motivo)> Nuevos = [];
        public readonly List<(Asiento Asiento, string Motivo)> Modificados = [];
        public readonly List<(Asiento Asiento, string Motivo)> Corregidos = [];
        public bool ConLibroIva { get; init; }
        public int Escrituras => Ejecutadas.Count + Nuevos.Count + Modificados.Count + Corregidos.Count;

        public Task<Resultado<Asiento>> CorregirAutomaticoAsync(Asiento asiento, string motivo)
        {
            Corregidos.Add((asiento, motivo));
            return Task.FromResult(Resultado<Asiento>.Correcto(asiento));
        }

        public Task<bool> TieneLibroIvaAsync(int idAsiento) => Task.FromResult(ConLibroIva);
        public int? Trimestre { get; init; } = 2;

        public ContextoSociedadEjercicio Contexto => Ctx;

        public Task<IReadOnlyList<PlantillaAsiento>> PlantillasAsync(OrigenPlantilla? origen = null) =>
            Task.FromResult<IReadOnlyList<PlantillaAsiento>>(Catalogo.Where(p => origen is null || p.Origen == origen).ToList()); // también la de sistema: la pantalla la quita

        public Task<EntornoSociedad> EntornoAsync(PlantillaAsiento? plantilla = null) => Task.FromResult(new EntornoSociedad(Ctx, "1130000", "5700000", Trimestre,
            new Dictionary<string, string>
            {
                ["6220001"] = "Reparaciones", ["6290001"] = "Otros servicios", ["5720001"] = "Banco", ["4000001"] = "Proveedor sintético", ["5700000"] = "Caja",
                ["1130000"] = "Reservas voluntarias", ["5510001"] = "Socio sintético", ["4720021"] = "IVA soportado",
                ["4300001"] = "Cliente sintético", ["4300002"] = "Otro cliente sintético", ["4360001"] = "Cliente sintético (dudoso cobro)",
                ["6940000"] = "Deterioro", ["4900000"] = "Corrección de valor", ["6500000"] = "Incobrables", ["7940000"] = "Reversión",
            },
            plantilla?.Nombre == "Pago por un socio" ? new Dictionary<string, string> { ["CuentaSocio"] = "5510001" } : null));

        public Task<IReadOnlyList<CentroCoste>> CentrosAsync() =>
            Task.FromResult<IReadOnlyList<CentroCoste>>([new CentroCoste(3, "T01", null, "3", "Coches", true, true, 0, "3"), new CentroCoste(4, "T01", null, "4", "Inactivo", true, false, 0, "4")]);

        public Task<Resultado<OrigenApunte>> OrigenApunteAsync(int idApunte)
        {
            var a = Asiento(1, new DateTime(2026, 2, 10), "Reparación sintética", ("6220001", 242m, 0m), ("5720001", 0m, 242m));
            return Task.FromResult(Resultado<OrigenApunte>.Correcto(new OrigenApunte(a, 1)));
        }

        public Task<Resultado<OrigenSubcuenta>> OrigenSubcuentaAsync(string cuenta) =>
            Task.FromResult(Resultado<OrigenSubcuenta>.Correcto(new OrigenSubcuenta(cuenta, "Subcuenta sintética", 300m, 120m)));

        /// <summary>Retoque del asiento leído (p. ej. ponerle un vencimiento) antes de entregarlo a la pantalla.</summary>
        public Action<Asiento>? AlLeer { get; init; }

        public Task<Asiento?> AsientoAsync(int idAsiento)
        {
            var a = idAsiento switch
            {
                1 => Asiento(1, new DateTime(2026, 5, 3), "Gasto sintético", ("6290001", 50m, 0m), ("5720001", 0m, 50m)),
                2 => Automatico(),
                3 => AutomaticoDeBanco(),
                _ => null,
            };
            if (a is not null) AlLeer?.Invoke(a);
            return Task.FromResult(a);
        }

        /// <summary>Automático con un apunte de banco (una nómina pagada): la 572 no se corrige a mano.</summary>
        private static Asiento AutomaticoDeBanco()
        {
            var a = Asiento(3, new DateTime(2026, 5, 4), "Nómina sintética", ("6290001", 100m, 0m), ("5720001", 0m, 100m));
            typeof(Asiento).GetProperty(nameof(Contabilidad.Asientos.Asiento.Lote))!.SetValue(a, new IdentidadLote("nominas", "NOMINA", "7.1"));
            return a;
        }

        public Task<Resultado<IReadOnlyList<int>>> EjecutarPlantillaAsync(PropuestaPlantilla propuesta, string motivo)
        {
            Ejecutadas.Add((propuesta, motivo));
            return Task.FromResult(Resultado<IReadOnlyList<int>>.Correcto(propuesta.Asientos.Select((_, i) => 100 + i).ToList()));
        }

        public Task<Resultado<IReadOnlyList<int>>> GuardarNuevosAsync(IReadOnlyList<Asiento> asientos, string motivo)
        {
            Nuevos.Add((asientos, motivo));
            return Task.FromResult(Resultado<IReadOnlyList<int>>.Correcto(asientos.Select((_, i) => 200 + i).ToList()));
        }

        public Task<Resultado<Asiento>> ModificarAsync(Asiento asiento, string motivo)
        {
            Modificados.Add((asiento, motivo));
            return Task.FromResult(Resultado<Asiento>.Correcto(asiento));
        }

        private static Asiento Asiento(int id, DateTime fecha, string descripcion, params (string Cuenta, decimal Debe, decimal Haber)[] apuntes)
        {
            var a = new Asiento(Ctx, fecha, descripcion);
            typeof(Asiento).GetProperty(nameof(Contabilidad.Asientos.Asiento.IdAsiento))!.SetValue(a, id);
            var orden = 0;
            foreach (var (c, d, h) in apuntes)
            {
                var x = d != 0 ? Apunte.AlDebe(c, d, descripcion) : Apunte.AlHaber(c, h, descripcion);
                typeof(Apunte).GetProperty(nameof(Apunte.Orden))!.SetValue(x, ++orden);
                typeof(Apunte).GetProperty(nameof(Apunte.IdApunte))!.SetValue(x, id * 10 + orden);
                a.Apuntes.Add(x);
            }
            return a;
        }

        private static Asiento Automatico()
        {
            var a = Asiento(2, new DateTime(2026, 5, 2), "Factura de compra sintética", ("6220001", 100m, 0m), ("4000001", 0m, 100m));
            typeof(Asiento).GetProperty(nameof(Contabilidad.Asientos.Asiento.Lote))!.SetValue(a, new IdentidadLote("compras/factura-compra", "EXPORTAR", "FC-1"));
            return a;
        }
    }

    private sealed class Dialogos : IDialogosAsiento
    {
        public (string Codigo, string Nombre)? Cuenta { get; set; }
        /// <summary>Cuentas que devuelve el buscador por orden, con los grupos con que se abrió; vacía, devuelve <see cref="Cuenta"/>.</summary>
        public readonly Queue<(string Codigo, string Nombre)?> Cuentas = new();
        public readonly List<string> Grupos = [];
        public decimal? Importe { get; set; }
        public readonly List<string> Errores = [];
        public (string Codigo, string Nombre)? ElegirCuenta(string? texto, IReadOnlyList<string> grupos, string titulo)
        {
            Grupos.Add(string.Join(",", grupos));
            return Cuentas.Count > 0 ? Cuentas.Dequeue() : Cuenta;
        }
        public decimal? PedirImporte(string titulo, string explicacion) => Importe;
        public void Error(string titulo, string mensaje) => Errores.Add(mensaje);
    }

    private static (AsientoManualVM Vm, Fuente Fuente, Dialogos Dialogos) Crear(Fuente? fuente = null)
    {
        var f = fuente ?? new Fuente();
        var d = new Dialogos();
        return (new AsientoManualVM(f, d), f, d);
    }

    private static void Linea(LineaAsientoVM l, string cuenta, string debe = "", string haber = "")
    {
        l.Cuenta = cuenta;
        if (debe.Length > 0) l.Debe = debe;
        if (haber.Length > 0) l.Haber = haber;
    }

    [Fact]
    public async Task Arranca_en_Sin_plantilla_y_no_ofrece_la_de_sistema()
    {
        var (vm, _, _) = Crear();
        await vm.IniciarNuevoAsync();
        Assert.Equal("Sin plantilla", vm.Plantilla!.Texto);
        // En el asiento manual «puro» no sale ninguna corrección: solo las guías.
        Assert.Equal(["Sin plantilla", "Pasar un cliente de cobro dudoso a incobrable"], vm.Plantillas.Select(p => p.Texto));
        Assert.DoesNotContain(vm.Plantillas, p => p.Plantilla?.Tipo == TipoPlantilla.Sistema);
        Assert.False(vm.TieneCambios);
        Assert.Single(vm.Bloques);
        Assert.Equal(["Sin centro", "3 · Coches"], vm.Centros.Select(c => c.Texto)); // solo centros activos e imputables
    }

    [Fact]
    public async Task Guardar_solo_con_el_asiento_cuadrado_y_su_ayuda_dice_por_cuanto()
    {
        var (vm, fuente, _) = Crear();
        await vm.IniciarNuevoAsync();
        var b = vm.Bloques[0];
        b.Descripcion = "Gasto de prueba";
        Linea(b.Lineas[0], "6290001", debe: "100");
        Linea(b.Lineas[1], "5720001", haber: "90");
        b.Lineas[1].Concepto = "Reparación sintética";
        b.Lineas[1].Documento = "F-9";
        vm.AnadirLinea(b);
        Assert.Equal(("Gasto de prueba", "F-9"), (b.Lineas[2].Concepto, b.Lineas[2].Documento)); // concepto: la descripción; documento: el de la anterior
        Assert.False(vm.PuedeGuardar);
        Assert.Contains("10,00", vm.AyudaGuardar);
        Assert.Contains("Haber", vm.AyudaGuardar);
        Assert.StartsWith("Descuadre: 10,00", b.TextoDescuadre);
        Assert.EndsWith("(falta Haber)", b.TextoDescuadre);

        vm.CuadrarCon(b.Lineas[1]);
        Assert.Equal(100m, b.Lineas[1].ValorHaber);
        Assert.True(b.Cuadrado);
        Assert.True(vm.PuedeGuardar, vm.AyudaGuardar);
        Assert.True(vm.TieneCambios);

        Assert.True(await vm.GuardarAsync());
        var (asientos, motivo) = Assert.Single(fuente.Nuevos);
        var a = Assert.Single(asientos);
        Assert.Equal([("6290001", 100m, 0m), ("5720001", 0m, 100m)], a.Apuntes.Select(x => (x.CodigoCuenta, x.Debe.Valor, x.Haber.Valor))); // la línea vacía no se graba
        Assert.Equal("Alta manual", motivo);
        Assert.Null(a.IdPlantilla);
    }

    [Fact]
    public async Task Invertir_duplicar_borrar_e_importes_negativos_o_ilegibles()
    {
        var (vm, _, _) = Crear();
        await vm.IniciarNuevoAsync();
        var b = vm.Bloques[0];
        var l = b.Lineas[0];
        Linea(l, "6290001", debe: "121,50");
        l.Haber = "10";
        Assert.Equal((0m, 10m), (l.ValorDebe, l.ValorHaber)); // un importe en un lado borra el otro
        l.Debe = "-30";
        Assert.Equal((0m, 30m), (l.ValorDebe, l.ValorHaber)); // en negativo va al lado contrario
        vm.Invertir(l);
        Assert.Equal((30m, 0m), (l.ValorDebe, l.ValorHaber));
        vm.Duplicar(l);
        Assert.Equal(3, b.Lineas.Count);
        Assert.Equal(("6290001", 30m), (b.Lineas[1].Cuenta, b.Lineas[1].ValorDebe));
        vm.Borrar(b.Lineas[1]);
        Assert.Equal(2, b.Lineas.Count);
        b.Lineas[1].Haber = "veinte";
        Assert.False(b.Lineas[1].ImporteValido);
        Assert.False(vm.PuedeGuardar);
        b.Lineas[1].Cuenta = "629.1";
        Assert.Equal("6290001", b.Lineas[1].Cuenta); // el punto se completa
        b.Lineas[1].Cuenta = "6999999";
        Assert.False(b.Lineas[1].CuentaValida);
    }

    [Fact]
    public async Task Nuevo_desde_el_Mayor_lleva_la_cuenta_y_el_importe_al_lado_contrario()
    {
        var (vm, _, _) = Crear();
        await vm.IniciarNuevoAsync("4000001", -121m); // la selección tiene saldo acreedor de 121 €
        var l = vm.Bloques[0].Lineas[0];
        Assert.Equal(("4000001", 121m, 0m), (l.Cuenta, l.ValorDebe, l.ValorHaber));
        Assert.Equal(2, vm.Bloques[0].Lineas.Count);
    }

    [Fact]
    public async Task La_guia_ensena_su_ejemplo_y_al_usarla_como_base_pide_las_subcuentas_y_el_importe()
    {
        var (vm, fuente, dialogos) = Crear();
        await vm.IniciarNuevoAsync();
        vm.Plantilla = vm.Plantillas.Single(p => p.Texto == "Pasar un cliente de cobro dudoso a incobrable");
        await Task.Yield();
        Assert.True(vm.EsGuia);
        Assert.Equal("Usar como base", vm.TextoAplicar);
        Assert.Contains("436", vm.DescripcionPlantilla);
        Assert.All(vm.Datos, d => Assert.Equal("", d.Valor)); // nunca las subcuentas del ejemplo
        Assert.Equal(2, vm.VistaPrevia.Count);
        Assert.Contains("ficticios", vm.TextoVistaPrevia);
        Assert.True(vm.PuedeAplicar, vm.AyudaAplicar);
        Assert.False(vm.TieneCambios); // elegir plantilla no es un cambio

        // Cancelar el buscador a medias no toca la rejilla.
        dialogos.Cuentas.Enqueue(("4300001", "Cliente sintético"));
        dialogos.Cuentas.Enqueue(null);
        vm.Aplicar();
        Assert.Single(vm.Bloques);
        Assert.Equal("4300001", vm.Datos[0].Valor);

        foreach (var c in new[] { "4360001", "6940000", "4900000", "6500000", "7940000" }) dialogos.Cuentas.Enqueue((c, c));
        dialogos.Importe = 1210m;
        vm.Aplicar();
        Assert.Equal(["430", "436", "436", "694", "490", "650", "794"], dialogos.Grupos); // cada subcuenta, con el buscador filtrado por su cuenta
        Assert.Equal(2, vm.Bloques.Count);
        Assert.All(vm.Bloques, b => Assert.True(b.Cuadrado));
        Assert.Equal([("4360001", 1210m, 0m), ("4300001", 0m, 1210m), ("6940000", 1210m, 0m), ("4900000", 0m, 1210m)],
            vm.Bloques[0].Lineas.Select(l => (l.Cuenta, l.ValorDebe, l.ValorHaber)));

        // El incobrable aún no toca: se quita su asiento y se guarda el otro.
        Assert.True(vm.Bloques[1].PuedeQuitarse);
        vm.QuitarBloque(vm.Bloques[1]);
        Assert.Single(vm.Bloques);
        Assert.True(await vm.GuardarAsync(), vm.AyudaGuardar);
        var (asientos, _) = Assert.Single(fuente.Nuevos);
        Assert.Equal(Catalogo.Single(p => p.Clase == ClasePlantilla.Guia).IdPlantilla, Assert.Single(asientos).IdPlantilla);
    }

    [Fact]
    public async Task El_concepto_de_las_lineas_sigue_a_la_descripcion_mientras_no_se_toque()
    {
        var (vm, _, _) = Crear();
        await vm.IniciarNuevoAsync();
        var b = vm.Bloques[0];
        b.Descripcion = "Alquiler de marzo";
        Assert.All(b.Lineas, l => Assert.Equal("Alquiler de marzo", l.Concepto));
        b.Lineas[1].Concepto = "Fianza";
        b.Descripcion = "Alquiler de abril";
        Assert.Equal(["Alquiler de abril", "Fianza"], b.Lineas.Select(l => l.Concepto));
        vm.AnadirLinea(b);
        Assert.Equal("Alquiler de abril", b.Lineas[2].Concepto);
    }

    [Fact]
    public async Task Con_filas_de_una_sola_cuenta_el_asistente_solo_ofrece_las_correcciones_de_subcuenta()
    {
        var (vm, fuente, _) = Crear();
        Assert.True((await vm.IniciarCorreccionAsync(null, "4300001")).EsCorrecto);
        Assert.Equal(["Sin plantilla", "Pasar saldo a otra cuenta", "Ajustar saldo inicial contra la 113"], vm.Plantillas.Select(p => p.Texto));
        Assert.Contains("saldo en el ejercicio", vm.Subtitulo);
        vm.Plantilla = vm.Plantillas[1];
        await Task.Yield();
        Assert.Equal("300,00", vm.Datos.Single(d => d.Dato.Nombre == "ImporteTraspaso").Valor); // se propone el saldo de la subcuenta
        vm.Datos.Single(d => d.Dato.Nombre == "NuevaCuenta").Valor = "4300002";
        vm.Aplicar();
        Assert.Equal([("4300001", 0m, 300m), ("4300002", 300m, 0m)], vm.Bloques[0].Lineas.Select(l => (l.Cuenta, l.ValorDebe, l.ValorHaber)));
        vm.Plantilla = vm.Plantillas[2];
        await Task.Yield();
        Assert.Equal("120,00", vm.Datos.Single().Valor); // el ajuste propone el saldo de apertura
        vm.Plantilla = vm.Plantillas[1];
        await Task.Yield();
        vm.Datos.Single(d => d.Dato.Nombre == "NuevaCuenta").Valor = "4300002";
        vm.Aplicar();
        vm.Motivo = "Cliente duplicado";
        Assert.True(await vm.GuardarAsync(), vm.AyudaGuardar);
        var (propuesta, _) = Assert.Single(fuente.Ejecutadas);
        Assert.Null(propuesta.IdApunteOrigen); // de subcuenta: sin relación ni punteo de un apunte
    }

    [Fact]
    public async Task Correccion_anular_y_rehacer_propone_dos_asientos_y_se_guardan_juntos_con_el_origen()
    {
        var (vm, fuente, _) = Crear();
        Assert.True((await vm.IniciarCorreccionAsync(11)).EsCorrecto);
        Assert.Equal(ModoAsientoManual.Correccion, vm.Modo);
        Assert.Equal(6, vm.Plantillas.Count - 1); // con un apunte: las de su asiento, las del apunte y las de su subcuenta
        Assert.DoesNotContain(vm.Plantillas, p => p.Plantilla?.Clase == ClasePlantilla.Guia);
        vm.Plantilla = vm.Plantillas.Single(p => p.Texto == "Anular y rehacer con otra cuenta");
        await Task.Yield();
        Assert.False(vm.PuedeAplicar); // falta la nueva cuenta
        Assert.Contains("Nueva cuenta", vm.AyudaAplicar);
        vm.Datos.Single().Valor = "6290001";
        Assert.Equal("Otros servicios", vm.Datos.Single().NombreCuenta);
        Assert.Equal(2, vm.VistaPrevia.Count);
        Assert.True(vm.PuedeAplicar, vm.AyudaAplicar);

        vm.Aplicar();
        Assert.Equal(2, vm.Bloques.Count);
        Assert.All(vm.Bloques, b => Assert.True(b.Cuadrado));
        Assert.Equal("Asiento 1 de 2", vm.Bloques[0].Titulo);
        Assert.Equal("01/04/2026", vm.Bloques[0].Fecha); // primer día del trimestre activo
        Assert.Equal([("6290001", 242m, 0m), ("5720001", 0m, 242m)], vm.Bloques[1].Lineas.Select(l => (l.Cuenta, l.ValorDebe, l.ValorHaber)));
        Assert.False(vm.PuedeGuardar);
        Assert.Contains("motivo", vm.AyudaGuardar);

        vm.Motivo = "La reparación era de otro servicio";
        vm.Bloques[1].Lineas[0].Concepto = "Rehecho a mano"; // la propuesta se puede cambiar antes de guardar
        Assert.True(await vm.GuardarAsync());
        var (propuesta, motivo) = Assert.Single(fuente.Ejecutadas);
        Assert.Equal("La reparación era de otro servicio", motivo);
        Assert.Equal((1, 11), (propuesta.IdAsientoOrigen, propuesta.IdApunteOrigen));
        Assert.Equal(2, propuesta.Asientos.Count);
        Assert.Equal("Rehecho a mano", propuesta.Asientos[1].Apuntes[0].Concepto);
        Assert.Equal("Anular y rehacer con otra cuenta", propuesta.Plantilla.Nombre);
    }

    [Fact]
    public async Task Correccion_pago_por_tesoreria_propone_el_motivo_y_pago_por_socio_la_ultima_551()
    {
        var (vm, _, _) = Crear();
        await vm.IniciarCorreccionAsync(12);
        vm.Plantilla = vm.Plantillas.Single(p => p.Texto == "Pago por tesorería");
        await Task.Yield();
        Assert.Equal("Pasamos pago a caja/tesorería", vm.Motivo);
        Assert.Equal("242,00", vm.Datos.Single().Valor);
        vm.Plantilla = vm.Plantillas.Single(p => p.Texto == "Pago por un socio");
        await Task.Yield();
        Assert.Equal("5510001", vm.Datos.Single(d => d.Dato.Nombre == "CuentaSocio").Valor);
    }

    [Fact]
    public async Task Cancelar_no_escribe_nada()
    {
        var (vm, fuente, _) = Crear();
        var cancelado = false;
        vm.Cancelado += () => cancelado = true;
        await vm.IniciarCorreccionAsync(11);
        vm.Plantilla = vm.Plantillas.Single(p => p.Texto == "Anular asiento");
        await Task.Yield();
        vm.Aplicar();
        vm.Motivo = "No lo voy a guardar";
        vm.CancelarCommand.Execute(null);
        vm.Descartar();
        Assert.True(cancelado);
        Assert.Equal(0, fuente.Escrituras);
        Assert.False(vm.TieneCambios);
    }

    [Fact]
    public async Task Un_asiento_automatico_se_abre_en_solo_lectura_y_dice_desde_donde_se_corrige()
    {
        var (vm, fuente, _) = Crear();
        Assert.True((await vm.IniciarModificarAsync(2)).EsCorrecto);
        Assert.True(vm.SoloLectura);
        Assert.Contains("Compras › Facturas de compra", vm.AvisoSoloLectura);
        Assert.False(vm.PuedeGuardar);
        Assert.False(await vm.GuardarAsync());
        Assert.Equal(0, fuente.Escrituras);
    }

    [Fact]
    public async Task Un_automatico_se_corrige_a_mano_salvo_su_apunte_de_banco_y_con_motivo()
    {
        var (vm, fuente, _) = Crear();
        Assert.True((await vm.IniciarModificarAsync(3, corregirAutomatico: true)).EsCorrecto);
        Assert.False(vm.SoloLectura);
        Assert.True(vm.CorrigeAutomatico);
        Assert.False(vm.LineasFijas);
        Assert.Contains("572", vm.AvisoCorreccion);
        Assert.Single(vm.Plantillas);                       // sin plantillas: sustituirían las líneas
        var b = vm.Bloques[0];
        var (gasto, banco) = (b.Lineas[0], b.Lineas[1]);

        // El apunte de la 572 está bloqueado: ni cuenta, ni importe, ni se borra; su ayuda dice por qué.
        Assert.True(banco.Bloqueada);
        banco.Cuenta = "5700000";
        banco.Haber = "90";
        Assert.Equal(("5720001", 100m), (banco.Cuenta, banco.ValorHaber));
        Assert.Contains("572", banco.AyudaCuenta);
        Assert.False(vm.BorrarLineaCommand.CanExecute(banco));
        Assert.False(vm.InvertirLineaCommand.CanExecute(banco));
        vm.Borrar(banco);
        Assert.Equal(2, b.Lineas.Count);

        // El resto sí: otra cuenta y repartir el importe en dos líneas.
        Assert.False(gasto.Bloqueada);
        gasto.Cuenta = "6220001";
        gasto.Debe = "60";
        vm.AnadirLinea(b);
        Linea(b.Lineas[2], "6290001", debe: "40");
        Assert.True(b.Cuadrado);
        Assert.False(vm.PuedeGuardar);                      // falta el motivo
        Assert.Contains("motivo", vm.AyudaGuardar);
        vm.Motivo = "El gasto era de reparaciones";
        Assert.True(await vm.GuardarAsync());
        var (corregido, motivo) = Assert.Single(fuente.Corregidos);
        Assert.Empty(fuente.Modificados);
        Assert.Equal("El gasto era de reparaciones", motivo);
        Assert.Equal(3, corregido.IdAsiento);
        Assert.Equal(["6220001", "5720001", "6290001"], corregido.Apuntes.Select(x => x.CodigoCuenta));
        Assert.Equal(corregido.TotalDebe, corregido.TotalHaber);
    }

    [Fact]
    public async Task En_el_asiento_de_una_factura_solo_se_cambian_las_subcuentas_que_no_son_de_IVA()
    {
        var fuente = new Fuente
        {
            ConLibroIva = true,
            AlLeer = a =>
            {
                if (a.IdAsiento != 2) return;
                // Factura de compra con su línea de IVA: 6220001 100 + 4720021 21 = 4000001 121.
                a.Apuntes[1].Haber = Nucleo.Importes.Importe.Redondear(121m);
                var iva = Apunte.AlDebe("4720021", 21m);
                typeof(Apunte).GetProperty(nameof(Apunte.Orden))!.SetValue(iva, 3);
                a.Apuntes.Add(iva);
            },
        };
        var (vm, _, _) = Crear(fuente);
        Assert.True((await vm.IniciarModificarAsync(2, corregirAutomatico: true)).EsCorrecto);
        Assert.True(vm.LineasFijas);
        Assert.Contains("libro de IVA", vm.AvisoCorreccion);
        var b = vm.Bloques[0];
        Assert.True(b.FechaSoloLectura);
        Assert.False(vm.AnadirLineaCommand.CanExecute(b));
        Assert.False(vm.BorrarLineaCommand.CanExecute(b.Lineas[0]));
        vm.AnadirLinea(b);
        Assert.Equal(3, b.Lineas.Count);

        var (gasto, proveedor, iva) = (b.Lineas[0], b.Lineas[1], b.Lineas[2]);
        gasto.Debe = "200";                                   // los importes van con el libro de IVA
        Assert.Equal(100m, gasto.ValorDebe);
        Assert.True(gasto.ImporteSoloLectura);
        Assert.False(gasto.CuentaSoloLectura);
        iva.Cuenta = "6290001";                               // la línea de IVA no cambia de cuenta
        Assert.Equal("4720021", iva.Cuenta);
        Assert.True(iva.CuentaSoloLectura);

        gasto.Cuenta = "6290001";
        vm.Motivo = "Gasto en otra subcuenta";
        Assert.True(await vm.GuardarAsync());
        var corregido = Assert.Single(fuente.Corregidos).Asiento;
        Assert.Equal(["6290001", "4000001", "4720021"], corregido.Apuntes.Select(x => x.CodigoCuenta));
        Assert.Equal([100m, 0m, 21m], corregido.Apuntes.Select(x => x.Debe.Valor));
        Assert.Equal(proveedor.ValorHaber, corregido.Apuntes[1].Haber.Valor);
    }

    [Fact]
    public async Task Modificar_conserva_el_vencimiento_y_el_tercero_que_la_rejilla_no_ensena()
    {
        var fuente = new Fuente
        {
            AlLeer = a =>
            {
                a.Apuntes[0].FechaVencimiento = new DateTime(2026, 6, 30);
                a.Apuntes[0].IdProveedor = 77;
                a.Apuntes[1].IdCliente = 5;
            },
        };
        var (vm, _, _) = Crear(fuente);
        await vm.IniciarModificarAsync(1);
        vm.Bloques[0].Lineas[1].Cuenta = "5700000";           // cambia la cuenta: su cliente ya no vale
        vm.Motivo = "Se pagó por caja";
        Assert.True(await vm.GuardarAsync());
        var guardado = Assert.Single(fuente.Modificados).Asiento;
        Assert.Equal((new DateTime(2026, 6, 30), 77), (guardado.Apuntes[0].FechaVencimiento, guardado.Apuntes[0].IdProveedor));
        Assert.Null(guardado.Apuntes[1].IdCliente);
    }

    [Fact]
    public async Task Usar_un_asiento_como_base_abre_uno_nuevo_con_sus_lineas_y_no_toca_el_original()
    {
        var (vm, fuente, _) = Crear();
        Assert.True((await vm.IniciarNuevoDesdeAsync(1)).EsCorrecto);
        Assert.Equal(ModoAsientoManual.Nuevo, vm.Modo);
        Assert.Equal("Asiento nuevo", vm.Titulo);
        Assert.True(vm.TieneCambios);
        var b = vm.Bloques[0];
        Assert.Equal("Gasto sintético", b.Descripcion);
        Assert.Equal([("6290001", 50m, 0m), ("5720001", 0m, 50m)], b.Lineas.Select(l => (l.Cuenta, l.ValorDebe, l.ValorHaber)));
        Assert.NotEqual("03/05/2026", b.Fecha);              // la fecha propuesta, no la del original
        Assert.True(await vm.GuardarAsync());
        Assert.Single(fuente.Nuevos);
        Assert.Empty(fuente.Modificados);
        Assert.Equal("Asientos.NoExiste", (await Crear().Vm.IniciarNuevoDesdeAsync(99)).Error!.Codigo);
    }

    [Fact]
    public async Task Modificar_exige_motivo_y_guarda_por_el_motor_con_el_mismo_asiento()
    {
        var (vm, fuente, _) = Crear();
        await vm.IniciarModificarAsync(1);
        Assert.Equal("Asiento 1", vm.Titulo);
        var b = vm.Bloques[0];
        Assert.Equal(["6290001", "5720001"], b.Lineas.Select(l => l.Cuenta));
        b.Lineas[0].Debe = "60";
        vm.CuadrarCon(b.Lineas[1]);
        Assert.False(vm.PuedeGuardar);
        vm.Motivo = "Importe corregido";
        Assert.True(await vm.GuardarAsync());
        var (a, motivo) = Assert.Single(fuente.Modificados);
        Assert.Equal((1, "Importe corregido", 60m), (a.IdAsiento, motivo, a.TotalDebe.Valor));
    }

    [Fact]
    public async Task La_fecha_propuesta_nunca_es_anterior_al_trimestre_activo()
    {
        var (vm, _, _) = Crear();
        await vm.IniciarNuevoAsync();
        Assert.Equal(new DateTime(2026, 4, 1), vm.FechaPropuesta(new DateTime(2026, 2, 1)));
        Assert.Equal(new DateTime(2026, 12, 31), vm.FechaPropuesta(new DateTime(2027, 3, 5)));
    }

    /// <summary>
    /// contabilidad/pantallas 2026-12-13 13:25: en un trimestre cerrado se admite un asiento sin cuentas fiscales (traspaso entre bancos);
    /// con una cuenta fiscal (472) la fecha se rechaza, y vuelve a valer al quitarla o al pasar al trimestre activo.
    /// </summary>
    [Fact]
    public async Task En_trimestre_cerrado_solo_se_rechaza_la_fecha_si_hay_cuenta_fiscal()
    {
        var (vm, fuente, _) = Crear();
        await vm.IniciarNuevoAsync();
        var b = vm.Bloques[0];
        b.Fecha = "15/03/2026";
        b.Descripcion = "Traspaso entre bancos";
        Linea(b.Lineas[0], "5720001", debe: "0,69");
        Linea(b.Lineas[1], "5700000", haber: "0,69");
        Assert.True(b.FechaValida, b.AyudaFecha);
        Assert.True(vm.PuedeGuardar, vm.AyudaGuardar);

        Linea(b.Lineas[1], "4720021", haber: "0,69");
        Assert.False(b.FechaValida);
        Assert.Contains("trimestre cerrado", vm.AyudaGuardar);
        Assert.Contains("4720021", vm.AyudaGuardar);
        Assert.False(vm.PuedeGuardar);

        b.Fecha = "02/04/2026";
        Assert.True(vm.PuedeGuardar, vm.AyudaGuardar);
        b.Fecha = "15/03/2026";
        Linea(b.Lineas[1], "5700000", haber: "0,69");
        Assert.True(await vm.GuardarAsync(), vm.ErrorGuardado);
        var (asientos, _) = Assert.Single(fuente.Nuevos);
        Assert.Equal(new DateTime(2026, 3, 15), Assert.Single(asientos).FechaContable);
    }

    [Fact]
    public async Task El_buscador_pone_la_cuenta_y_una_subcuenta_nueva_ya_vale()
    {
        var (vm, _, dialogos) = Crear();
        await vm.IniciarNuevoAsync();
        var l = vm.Bloques[0].Lineas[0];
        dialogos.Cuenta = ("6290009", "Subcuenta creada en el buscador");
        vm.BuscarCuentaLinea(l);
        Assert.Equal(("6290009", "Subcuenta creada en el buscador", true), (l.Cuenta, l.NombreCuenta, l.CuentaValida));
    }
}
