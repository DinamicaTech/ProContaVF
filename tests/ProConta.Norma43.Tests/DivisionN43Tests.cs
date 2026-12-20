using System.Windows;
using ProConta.Norma43.Lineas;
using ProConta.Norma43.Remesas;
using ProConta.Norma43.UI.VistaModelos;
using ProConta.Norma43.UI.Vistas;

namespace ProConta.Norma43.Tests;

/// <summary>
/// «Dividir línea…» sin BD (norma43/dividir-linea): cuándo se puede dividir, qué partes valen, la propuesta de lo que falta en el diálogo y humo de la
/// vista con los recursos de la aplicación. Datos inventados.
/// </summary>
[Trait("Area", "Norma43")]
public sealed class DivisionN43Tests
{
    private static LineaN43 Cargo(decimal importe, int? asiento = null, string? facturas = null, int? desglose = null, int? origen = null, bool cerrado = false,
        IReadOnlyList<DestinoLineaN43>? destinos = null) =>
        new(1, 1, 1, "Banco ficticio", "0049 1500 0012345678", "0049", new DateTime(2026, 9, 5), new DateTime(2026, 9, 5), 2026, cerrado,
            "D", importe, "12", "AMAZON EU SARL COMPRA", null, null, null, "5720001", "Banco ficticio", destinos ?? [], asiento, asiento is not null, null, facturas,
            IdExtractoDesglose: desglose, IdLineaOrigen: origen);

    private static ParteDivisionN43 P(decimal importe, string? notas = null) => new(importe, notas);

    [Fact]
    public void Solo_se_divide_una_linea_del_banco_sin_asiento_sin_facturas_ni_desglose()
    {
        Assert.Null(ServicioRemesasN43.BloqueoDivision(Cargo(100m)));
        Assert.Null(AccionesLineasN43.Evaluar([Cargo(100m)]).DividirLinea);
        Assert.Equal("Division.Contabilizada", ServicioRemesasN43.BloqueoDivision(Cargo(100m, asiento: 7))?.Codigo);
        Assert.Equal("Division.ConFacturas", ServicioRemesasN43.BloqueoDivision(Cargo(100m, facturas: "F-12"))?.Codigo);
        Assert.Equal("Division.YaDesglosada", ServicioRemesasN43.BloqueoDivision(Cargo(100m, desglose: 3))?.Codigo);
        Assert.Equal("Division.EsParte", ServicioRemesasN43.BloqueoDivision(Cargo(100m, origen: 9))?.Codigo);
        Assert.Equal("Division.EjercicioCerrado", ServicioRemesasN43.BloqueoDivision(Cargo(100m, cerrado: true))?.Codigo);
        Assert.NotNull(AccionesLineasN43.Evaluar([Cargo(100m), Cargo(50m)]).DividirLinea);
        Assert.NotNull(AccionesLineasN43.Evaluar([Cargo(100m)]).DeshacerDivision);
    }

    [Fact]
    public void Una_linea_dividida_se_deshace_con_deshacer_division_y_no_con_deshacer_explosion()
    {
        var dividida = Cargo(100m, desglose: 3, destinos: [new DestinoLineaN43(55, "5550045", "Divisiones", 100m, ServicioRemesasN43.OrigenDivision, null, null)]);
        var a = AccionesLineasN43.Evaluar([dividida]);
        Assert.Null(a.DeshacerDivision);
        Assert.NotNull(a.DeshacerExplosion);
        Assert.NotNull(a.DividirLinea);
        var parte = AccionesLineasN43.Evaluar([Cargo(40m, origen: 1)]);
        Assert.NotNull(parte.DeshacerDivision);
        Assert.NotNull(parte.DividirLinea);
    }

    [Fact]
    public void Las_partes_tienen_que_ser_dos_o_mas_positivas_y_sumar_el_movimiento()
    {
        var l = Cargo(100m);
        Assert.Null(ServicioRemesasN43.ErrorPartes(l, [P(60m, "Proveedor uno"), P(40m, "Proveedor dos")]));
        Assert.Equal("Division.PocasPartes", ServicioRemesasN43.ErrorPartes(l, [P(100m)])?.Codigo);
        Assert.Equal("Division.ImporteNoValido", ServicioRemesasN43.ErrorPartes(l, [P(100m), P(0m)])?.Codigo);
        Assert.Equal("Division.ImporteNoValido", ServicioRemesasN43.ErrorPartes(l, [P(99.995m), P(0.005m)])?.Codigo);
        Assert.Equal("Division.NoCuadra", ServicioRemesasN43.ErrorPartes(l, [P(60m), P(30m)])?.Codigo);
        Assert.Equal("Division.NotasLargas", ServicioRemesasN43.ErrorPartes(l, [P(60m, new string('x', 256)), P(40m)])?.Codigo);
    }

    [Fact]
    public void El_dialogo_propone_lo_que_falta_en_la_ultima_parte_y_solo_cuadra_al_centimo()
    {
        var vm = new DivisionN43VM(Cargo(100m));
        Assert.Equal(2, vm.Filas.Count);
        Assert.Equal("100,00", vm.Filas[1].ImporteTexto);
        Assert.False(vm.Cuadra);

        vm.Filas[0].ImporteTexto = "35,50";
        Assert.Equal("64,50", vm.Filas[1].ImporteTexto);
        Assert.True(vm.Cuadra);
        vm.Filas[0].Notas = "Proveedor uno";

        // Una tercera parte propone lo que falta; la que era la última se queda con su importe.
        vm.Filas[1].ImporteTexto = "40";
        Assert.False(vm.Cuadra);
        vm.Anadir();
        Assert.Equal(3, vm.Filas.Count);
        Assert.Equal("24,50", vm.Filas[2].ImporteTexto);
        Assert.True(vm.Cuadra);
        Assert.Equal([P(35.50m, "Proveedor uno"), P(40m, ""), P(24.50m, "")], vm.Partes());

        // Quitar una parte renumera y vuelve a proponer en la última si no se ha escrito en ella.
        vm.Quitar(vm.Filas[1]);
        Assert.Equal(["Parte 1", "Parte 2"], vm.Filas.Select(f => f.Rotulo));
        Assert.Equal("64,50", vm.Filas[1].ImporteTexto);
        Assert.True(vm.Cuadra);
        vm.Quitar(vm.Filas[0]);
        Assert.Equal(2, vm.Filas.Count);
    }

    [Fact]
    public void El_dialogo_se_construye_con_los_recursos_de_la_aplicacion() => EnSta(() =>
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Application.Current!.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/ProConta.UI.Base;component/Themes/ProConta.xaml", UriKind.Absolute),
        });
        var vm = new DivisionN43VM(Cargo(100m));
        var d = DialogosLineasN43.CrearDividirLinea(vm, null);
        Assert.NotNull(d.Botones);
        vm.Anadir();
        d.Measure(new Size(820, 480));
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
