using ProConta.Facturacion.UI.ReglasVenta;
using ProConta.Facturacion.Ventas;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// Ficha propia de «Reglas de venta» (facturacion/reservas 2026-11-29 17:35, maqueta v2): lista agrupada por origen con la general primero, IVA y
/// destinatario como una sola elección, frase que resume la regla, «Duplicar para otro activo», «Borrar…» con varias y Guardar/Descartar.
/// Sin datos nuevos: la pantalla guarda con el proveedor de la tabla los mismos campos de siempre. El proveedor aquí es falso, en memoria.
/// </summary>
[Trait("Area", "UIBase")]
public class PantallaReglasVentaTests
{
    private static readonly ContextoMantenimiento Ctx = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("prueba"));

    /// <summary>Proveedor en memoria con los campos y las opciones del de verdad.</summary>
    private sealed class Falso : ProveedorBase
    {
        public List<RegistroMantenimiento> Filas { get; } = [];
        public List<object?> Borradas { get; } = [];
        public int Guardados { get; private set; }
        private int _siguiente = 100;

        public override string Clave => "reglasventa";
        public override string Titulo => "Reglas de venta";
        public override string Categoria => "Facturación";
        public override string Finalidad => "Reglas";
        public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
        public override string NombreRegistro => "regla";
        public override IReadOnlyList<ColumnaLista> Columnas => [];

        public override IReadOnlyList<CampoMantenimiento> Campos =>
        [
            new("IdOrigenVenta", "Origen", TipoCampo.Lista) { Obligatorio = true, Opciones = [new(1, "Airbnb"), new(2, "Booking")] },
            new("IdActivo", "Activo relacionado", TipoCampo.Lista) { Opciones = [new(null, "Todos los activos"), new(10, "Piso Mar"), new(11, "Piso Centro"), new(12, "Piso Puerto")] },
            new("IdConcepto", "Concepto", TipoCampo.Lista) { Opciones = [new(null, "Sin concepto"), new(5, "Alquiler piso turístico (7520001)")] },
            new("CausaExencion", "Tratamiento del IVA", TipoCampo.Lista),
            new("TipoIva", "IVA (%)", TipoCampo.Porcentaje),
            new("IdCliente", "Cliente", TipoCampo.Lista) { Opciones = [new(null, "Sin cliente (cada venta lleva el suyo)"), new("4300012", "Clientes varios Airbnb (4300012)")] },
            new("FacturaAlHuesped", "Factura nominal al huésped", TipoCampo.Logico),
            new("IdAcreedor", "Acreedor", TipoCampo.Lista) { Opciones = [new(null, "El mismo tercero que el cliente"), new("4100031", "Airbnb Ireland UC (4100031)")] },
            new("Agrupar", "Agrupar ventas", TipoCampo.Lista) { Obligatorio = true },
            new("SepararPorActivo", "Separar facturas por activo", TipoCampo.Logico),
            new("AlFacturar", "Al facturar", TipoCampo.Lista) { Obligatorio = true },
            new("Activa", "Activa", TipoCampo.Logico),
        ];

        public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) =>
            Task.FromResult<IReadOnlyList<RegistroMantenimiento>>(Filas.Select(f => f.Copia()).ToList());

        public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
            Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?>
            {
                ["Activa"] = true, ["CausaExencion"] = "E1", ["Agrupar"] = AgrupacionVentas.Mensual, ["SepararPorActivo"] = true, ["AlFacturar"] = ReglaVenta.Borrador, ["FacturaAlHuesped"] = false,
            }));

        public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
        {
            Guardados++;
            var guardado = r.Copia();
            if (guardado.EsNuevo) guardado.Clave = _siguiente++;
            Filas.RemoveAll(f => Equals(f.Clave, guardado.Clave));
            Filas.Add(guardado.Copia());
            return Task.FromResult(Resultado<RegistroMantenimiento>.Correcto(guardado));
        }

        public override Task<Resultado> EliminarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
        {
            Borradas.Add(r.Clave);
            Filas.RemoveAll(f => Equals(f.Clave, r.Clave));
            return Task.FromResult(Resultado.Correcto());
        }
    }

    private static RegistroMantenimiento Regla(int id, int origen, int? activo, string? causa = "E1", decimal? iva = null, bool huesped = false, string agrupar = AgrupacionVentas.Mensual) =>
        new(id, new Dictionary<string, object?>
        {
            ["IdOrigenVenta"] = origen, ["IdActivo"] = activo, ["IdConcepto"] = 5, ["CausaExencion"] = causa, ["TipoIva"] = iva, ["IdCliente"] = "4300012",
            ["FacturaAlHuesped"] = huesped, ["IdAcreedor"] = null, ["Agrupar"] = agrupar, ["SepararPorActivo"] = true, ["AlFacturar"] = ReglaVenta.Borrador, ["Activa"] = true,
        });

    private static (EditorReglasVentaVM Vm, Falso Proveedor, List<string> Avisos) Crear(int respuesta = 0, params RegistroMantenimiento[] reglas)
    {
        var p = new Falso();
        p.Filas.AddRange(reglas);
        var avisos = new List<string>();
        var vm = new EditorReglasVentaVM(p, Ctx, avisos.Add, (_, _, _, _) => respuesta, _ => new object());
        vm.CargarAsync(soloLectura: false).GetAwaiter().GetResult();
        return (vm, p, avisos);
    }

    private static FilaReglaVM Fila(EditorReglasVentaVM vm, int id) => vm.Todas.First(f => Equals(f.Registro.Clave, id));

    [Fact]
    public void La_lista_va_agrupada_por_origen_con_la_regla_general_primero() => EnSta(() =>
    {
        var (vm, _, _) = Crear(0, Regla(1, 2, null), Regla(2, 1, 11, causa: null, iva: 10m), Regla(3, 1, null), Regla(4, 1, 10, huesped: true));

        var orden = vm.Filas.Cast<FilaReglaVM>().Select(f => $"{f.NombreOrigen}/{f.NombreActivo}").ToList();
        Assert.Equal(["Airbnb/Todos los activos", "Airbnb/Piso Centro", "Airbnb/Piso Mar", "Booking/Todos los activos"], orden);
        Assert.Equal(["Airbnb", "Booking"], vm.Filas.Groups!.Cast<System.Windows.Data.CollectionViewGroup>().Select(g => (string)g.Name));
        Assert.Equal("4 reglas en 2 orígenes", vm.Recuento);
        Assert.Equal("Exenta E1", Fila(vm, 3).TextoIva);
        Assert.Equal("10 %", Fila(vm, 2).TextoIva);
        Assert.Equal("Huésped", Fila(vm, 4).TextoFacturaA);
        Assert.Equal("Por reserva", Fila(vm, 4).TextoAgrupa);
        Assert.Equal("Mensual", Fila(vm, 3).TextoAgrupa);
        // Se abre con la primera regla elegida y sin cambios.
        Assert.Same(Fila(vm, 3), vm.Actual);
        Assert.False(vm.TieneCambios);
    });

    [Fact]
    public void El_IVA_es_una_sola_eleccion_que_se_guarda_en_los_campos_de_siempre() => EnSta(() =>
    {
        var (vm, p, _) = Crear(0, Regla(1, 1, null));
        var f = Fila(vm, 1);
        Assert.True(f.EsExenta);

        f.Porcentaje = "10";
        Assert.True(f.EsSujeta);
        Assert.Null(f.Registro["CausaExencion"]);
        Assert.Equal(10m, f.Registro.Decimal("TipoIva"));
        Assert.Contains("con IVA del 10 % incluido en el importe", string.Concat(f.Frase.Select(t => t.Texto)));
        Assert.True(vm.TieneCambios);
        Assert.Equal("1 regla con cambios sin guardar", vm.TextoCambios);

        f.EsDelConcepto = true;
        Assert.Null(f.Registro["CausaExencion"]);
        Assert.Null(f.Registro["TipoIva"]);
        Assert.Equal("Del concepto", f.TextoIva);

        // Volver a exenta recuerda la causa; elegir otra causa la deja exenta.
        f.EsExenta = true;
        Assert.Equal("E1", f.Registro["CausaExencion"]);
        f.Causa = EditorReglasVentaVM.Causas.Single(c => (string)c.Valor! == "E6");
        Assert.Equal("E6", f.Registro["CausaExencion"]);
        Assert.Null(f.Registro["TipoIva"]);

        Assert.True(vm.GuardarAsync().GetAwaiter().GetResult());
        Assert.Equal("E6", p.Filas.Single()["CausaExencion"]);
        Assert.False(vm.TieneCambios);
    });

    [Fact]
    public void Sujeta_sin_porcentaje_no_se_guarda_y_dice_como_arreglarlo() => EnSta(() =>
    {
        var (vm, p, avisos) = Crear(0, Regla(1, 1, null), Regla(2, 2, null));
        var f = Fila(vm, 2);
        f.EsSujeta = true;
        Assert.True(f.EsSujeta);
        Assert.Equal("? %", f.TextoIva);

        Assert.False(vm.GuardarAsync().GetAwaiter().GetResult());
        Assert.Equal(0, p.Guardados);
        Assert.True(f.HayError);
        Assert.Contains("Escribe el porcentaje de IVA", f.Error);
        Assert.Same(f, vm.Actual); // la ficha se pone en la regla con el problema
        Assert.StartsWith("No se ha guardado «Booking · Todos los activos»", vm.MensajePie);
        Assert.Contains(avisos, a => a.StartsWith("No he guardado", StringComparison.Ordinal));

        f.Porcentaje = "21";
        Assert.False(f.HayError);
        Assert.True(vm.GuardarAsync().GetAwaiter().GetResult());
        Assert.Equal(21m, p.Filas.Single(r => Equals(r.Clave, 2)).Decimal("TipoIva"));
    });

    [Fact]
    public void A_cada_huesped_fija_una_factura_por_reserva_sin_tocar_la_agrupacion_guardada() => EnSta(() =>
    {
        var (vm, _, _) = Crear(0, Regla(1, 1, null));
        var f = Fila(vm, 1);
        Assert.Equal("Cliente", f.EtiquetaCliente);
        Assert.True(f.PuedeAgrupar);
        Assert.True(f.PuedeSeparar);
        Assert.Contains("a Clientes varios Airbnb", string.Concat(f.Frase.Select(t => t.Texto)));
        Assert.Contains("una factura al mes por activo", string.Concat(f.Frase.Select(t => t.Texto)));

        f.AlHuesped = true;
        Assert.False(f.APlataforma);
        Assert.Equal("Cliente que presta su cuenta 430", f.EtiquetaCliente);
        Assert.False(f.PuedeAgrupar);
        Assert.False(f.PuedeSeparar);
        Assert.Equal(AgrupacionVentas.No, f.Agrupar!.Valor);
        Assert.Equal(AgrupacionVentas.Mensual, f.Registro["Agrupar"]);
        var frase = string.Concat(f.Frase.Select(t => t.Texto));
        Assert.Contains("a nombre de cada huésped, con la cuenta 430 de Clientes varios Airbnb", frase);
        Assert.Contains("una factura por reserva", frase);

        // Sin agrupar, «una factura por activo» no se aplica.
        f.APlataforma = true;
        f.Agrupar = EditorReglasVentaVM.Agrupaciones.Single(a => (string)a.Valor! == AgrupacionVentas.No);
        Assert.False(f.PuedeSeparar);
        Assert.Equal("No agrupar", f.TextoAgrupa);
    });

    [Fact]
    public void Desmarcar_una_opcion_al_cambiar_de_regla_no_cambia_la_regla_que_se_deja() => EnSta(() =>
    {
        // Al pasar de una regla a otra, WPF desmarca la opción del grupo antes de mover su enlace: ese «false» llega a la regla que se deja.
        var (vm, p, _) = Crear(0, Regla(1, 1, null, huesped: true), Regla(2, 2, null));
        var a = Fila(vm, 1);
        a.Validar = true;
        Assert.True(vm.GuardarAsync().GetAwaiter().GetResult());
        a.ACadaHuesped = false;
        a.APlataforma = false;
        a.NumerarYValidar = false;
        a.Borrador = false;
        Assert.True(a.AlHuesped);
        Assert.True(a.Validar);
        Assert.False(vm.TieneCambios);
        // Marcar sí cambia.
        a.APlataforma = true;
        Assert.False(a.AlHuesped);
        a.ACadaHuesped = true;
        a.Borrador = true;
        Assert.False(a.Validar);
        Assert.True(vm.GuardarAsync().GetAwaiter().GetResult());
        Assert.True(p.Filas.Single(r => Equals(r.Clave, 1)).Logico("FacturaAlHuesped"));
        Assert.Equal(ReglaVenta.Borrador, p.Filas.Single(r => Equals(r.Clave, 1))["AlFacturar"]);
    });

    [Fact]
    public void Duplicar_para_otro_activo_ofrece_solo_los_del_origen_sin_regla_y_se_guarda_con_Guardar() => EnSta(() =>
    {
        var (vm, p, _) = Crear(0, Regla(1, 1, null, causa: null, iva: 10m), Regla(2, 1, 10), Regla(3, 2, 11));
        vm.Seleccion = [Fila(vm, 1)];
        Assert.Equal([11, 12], vm.ActivosParaDuplicar.Select(a => (int)a.Valor!));

        vm.DuplicarCommand.Execute(vm.ActivosParaDuplicar[1]);
        var copia = Assert.Single(vm.Todas, f => f.EsNueva);
        Assert.Same(copia, vm.Actual);
        Assert.Equal(12, copia.Registro["IdActivo"]);
        Assert.Equal(10m, copia.Registro.Decimal("TipoIva"));
        Assert.Equal("Airbnb · Piso Puerto", copia.TituloFicha);
        Assert.Equal(0, p.Guardados);

        Assert.True(vm.GuardarAsync().GetAwaiter().GetResult());
        Assert.Equal(1, p.Guardados);
        Assert.Equal(4, p.Filas.Count);
        Assert.False(copia.EsNueva);
        Assert.Equal([11], vm.ActivosParaDuplicar.Select(a => (int)a.Valor!));
    });

    [Fact]
    public void Borrar_varias_pide_confirmacion_y_cancelar_no_borra_nada() => EnSta(() =>
    {
        var (vm, p, _) = Crear(1, Regla(1, 1, null), Regla(2, 1, 10), Regla(3, 2, null));
        vm.Seleccion = [Fila(vm, 2), Fila(vm, 3)];
        Assert.Equal("Borrar las 2 reglas…", vm.TextoBorrar);
        vm.BorrarCommand.Execute(null);
        Assert.Empty(p.Borradas);
        Assert.Equal(3, vm.Todas.Count);

        var (vm2, p2, avisos) = Crear(0, Regla(1, 1, null), Regla(2, 1, 10), Regla(3, 2, null));
        vm2.Seleccion = [Fila(vm2, 2), Fila(vm2, 3)];
        vm2.BorrarCommand.Execute(null);
        SpinWait.SpinUntil(() => p2.Borradas.Count == 2, 2000);
        Assert.Equal([2, 3], p2.Borradas.Cast<int>().Order());
        Assert.Single(vm2.Todas);
        Assert.Contains(avisos, a => a.StartsWith("Borradas 2 reglas de venta", StringComparison.Ordinal));
    });

    [Fact]
    public void Descartar_quita_las_nuevas_y_vuelve_a_lo_guardado() => EnSta(() =>
    {
        var (vm, p, _) = Crear(0, Regla(1, 1, null));
        Fila(vm, 1).Activa = false;
        Assert.True(Fila(vm, 1).Inactiva);
        Assert.StartsWith("Regla inactiva", Fila(vm, 1).Frase[0].Texto);
        vm.NuevaCommand.Execute(null);
        SpinWait.SpinUntil(() => vm.Todas.Count == 2, 2000);
        var nueva = vm.Todas.Single(f => f.EsNueva);
        Assert.Equal(1, nueva.Registro["IdOrigenVenta"]); // del origen que se estaba mirando
        Assert.Equal(2, vm.NumeroCambios);
        Assert.Contains("«Airbnb · Todos los activos»: regla nueva", vm.DescribirCambios());

        vm.Descartar();
        Assert.Single(vm.Todas);
        Assert.True(Fila(vm, 1).Activa);
        Assert.False(vm.TieneCambios);
        Assert.Equal(0, p.Guardados);
    });

    private sealed class SinTerceros : ProConta.Terceros.Busqueda.ISelectorTerceros
    {
        public ProConta.Terceros.Busqueda.TerceroEncontrado? Elegir(ProConta.Terceros.Busqueda.PeticionTercero peticion) => null;
    }

    [Fact]
    public void El_cliente_y_el_acreedor_se_eligen_en_la_ventana_de_terceros() => EnSta(() =>
    {
        var p = new Falso();
        p.Filas.Add(Regla(1, 1, null));
        ProConta.Terceros.Busqueda.TerceroEncontrado? respuesta = null;
        var vm = new EditorReglasVentaVM(p, Ctx, _ => { }, (_, _, _, _) => 0, _ => new object()) { ElegirTercero = _ => respuesta };
        vm.CargarAsync(soloLectura: false).GetAwaiter().GetResult();
        var f = Fila(vm, 1);
        Assert.Equal("", f.TextoAcreedor);
        f.ElegirAcreedorCommand.Execute(null);      // cancelar no cambia nada
        Assert.False(vm.TieneCambios);
        respuesta = new(70, null, "Plataforma Inventada", null, null, true, null, null, null,
            [new(ProConta.Terceros.Busqueda.RolBusqueda.Cliente, 701, true), new(ProConta.Terceros.Busqueda.RolBusqueda.Proveedor, 702, true)], [], []);
        f.ElegirAcreedorCommand.Execute(null);
        f.ElegirClienteCommand.Execute(null);
        Assert.Equal((702, 701), (f.Registro["IdAcreedor"], f.Registro["IdCliente"]));
        Assert.Equal("Plataforma Inventada (702)", f.TextoAcreedor);
        f.QuitarAcreedorCommand.Execute(null);
        Assert.Equal("", f.TextoAcreedor);
        Assert.Null(f.Registro["IdAcreedor"]);
    });

    [Fact]
    public void El_proveedor_con_vista_delega_en_el_de_la_tabla_y_oculta_el_Nuevo_generico()
    {
        var falso = new Falso();
        var p = new ProveedorReglasVentaConVista(falso, new SinTerceros());
        Assert.Equal("reglasventa", p.Clave);
        Assert.Equal("Facturación", p.Categoria);
        Assert.False(p.PermiteAlta);
        Assert.False(p.PermiteBaja);
        Assert.Equal(falso.Campos.Count, p.Campos.Count);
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
}
