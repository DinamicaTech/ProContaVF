using ProConta.Contabilidad.Mayor;
using ProConta.Contabilidad.UI.Mayor;
using ProConta.UI.Base.Modelos;
using ProConta.UI.Base.Preferencias;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>
/// Vista «Mensual» del Mayor en pantalla (contabilidad/mayor/vista-mensual): titular para reclamar, filtro de incidencias, meses
/// desplegables, texto para copiar y cuándo no se aplica. Datos inventados.
/// </summary>
[Trait("Area", "Contabilidad")]
public class MayorMensualVMTests
{
    private static FuenteMayorMemoria Fuente()
    {
        var f = new FuenteMayorMemoria("S01").Ejercicio(1, 2026);
        f.Cuenta(1, "4300001", "Inquilino de prueba").Cuenta(1, "7520001", "Alquileres").Cuenta(1, "5720001", "Banco de prueba");
        DateTime D(int m, int d) => new(2026, m, d);
        var n = 0;
        void Factura(int mes, string numero) => f.Asiento(new(++n, 1, D(mes, 3), $"Fra. {numero}", [new("4300001", 950m, 0m, null, numero), new("7520001", 0m, 950m)], FechaDocumento: D(mes, 3)));
        void Cobro(int mes, int dia, decimal importe, string? numero) =>
            f.Asiento(new(++n, 1, D(mes, dia), "Ingreso en banco", [new("5720001", importe, 0m), new("4300001", 0m, importe, "Ingreso en BANCO DE PRUEBA", numero)]));
        Factura(1, "A1"); Cobro(1, 5, 950m, "A1");
        Factura(2, "A2"); Cobro(2, 20, 500m, "A2");
        Factura(3, "A3");
        Cobro(4, 2, 950m, null);                                      // sin número: mismo importe que el pendiente de marzo
        return f;
    }

    private static string E(decimal importe) => ProConta.UI.Base.Formato.Formatos.Importe(importe);

    private static async Task<MayorVM> VmAsync(params string[] cuentas)
    {
        var vm = new MayorVM(new ContextoMayor(Fuente(), "S01", 2026, "Sociedad de prueba"), new MayorEmbebidoVMTests.SinDialogos(), _ => { }, preferencias: new MayorEmbebidoVMTests.PreferenciasMemoria());
        await vm.IniciarAsync(cuentas);
        vm.CambiarVista(VistaMayor.Mensual);
        for (var i = 0; i < 50 && vm.Ocupado; i++) await Task.Delay(10);
        return vm;
    }

    [Fact]
    public async Task ElTitularDiceLosMesesPendientesYElFiltroDejaSoloLasIncidencias()
    {
        var vm = await VmAsync("4300001");
        var m = vm.Mensual;

        Assert.True(vm.EsMensual);
        Assert.True(vm.MostrarMensual);
        Assert.False(vm.MostrarFiltros);
        Assert.True(m.Aplicable);
        Assert.Equal($"Están pendientes 2 meses · {E(1400.00m)}", m.Titular);
        Assert.Equal([$"Febrero 2026 · {E(450.00m)}", $"Marzo 2026 · {E(950.00m)}"], m.Pendientes.Select(p => p.Texto));
        Assert.Equal("Además: 1 movimiento sin mes", m.Otros);
        Assert.Equal(["ok", "parcial", "pend", "", "", "", "", "", "", "", "", ""], Assert.Single(m.Calendario).Meses.Select(c => c.Clave));
        Assert.Equal(["Enero 2026", "Febrero 2026", "Marzo 2026"], m.Filas.Select(f => f.TextoMes));
        Assert.Equal(["Cobrado", "Parcial", "Pendiente"], m.Filas.Select(f => f.Estado));
        Assert.Equal("Todos los meses (3)", m.TextoTodos);
        Assert.Equal("Solo incidencias (2)", m.TextoSoloIncidencias);

        m.SoloIncidencias = true;
        Assert.Equal(["Febrero 2026", "Marzo 2026"], m.Filas.Select(f => f.TextoMes));

        // Ir a un mes que el filtro oculta vuelve a «Todos los meses».
        Assert.Equal("Enero 2026", m.Mostrar(new DateTime(2026, 1, 1))?.TextoMes);
        Assert.False(m.SoloIncidencias);

        var sinMes = Assert.Single(m.SinMes);
        Assert.Equal("Asignar a marzo 2026", sinMes.TextoAsignar);
        Assert.Equal("A3", sinMes.Movimiento.NumeroPropuesto);
        // Cuadre: pendiente por meses + sin mes = saldo del Mayor.
        Assert.Equal(vm.Saldo, m.Resultado.Saldo);
        Assert.Contains($"= saldo de la subcuenta {E(450.00m)}", m.TextoCuadre);
    }

    [Fact]
    public async Task UnMesSeDespliegaConSusMovimientosYSeCopiaElTextoParaReclamar()
    {
        var vm = await VmAsync("4300001");
        var m = vm.Mensual;

        m.Alternar(new DateTime(2026, 2, 1));
        Assert.Equal(["Enero 2026", "Febrero 2026", "03/02/2026", "20/02/2026", "Marzo 2026"], m.Filas.Select(f => f.TextoMes));
        Assert.Equal(["Factura", "Cobro"], m.Filas.Where(f => f.EsMovimiento).Select(f => f.Estado));
        Assert.Equal([$"{E(950.00m)}", ""], m.Filas.Where(f => f.EsMovimiento).Select(f => f.Facturado));
        Assert.Equal(["", $"{E(500.00m)}"], m.Filas.Where(f => f.EsMovimiento).Select(f => f.Cobrado));
        m.Alternar(new DateTime(2026, 2, 1));
        Assert.Equal(3, m.Filas.Count);

        var texto = m.TextoReclamar();
        Assert.StartsWith("Recibos pendientes de Inquilino de prueba a ", texto);
        Assert.Contains("- Febrero 2026: 450,00 € (de 950,00 €) · factura A2", texto);
        Assert.Contains("- Marzo 2026: 950,00 € · factura A3", texto);
        Assert.Contains("Total: 1.400,00 €", texto);
        Assert.Equal("", m.TextoReclamar(new DateTime(2026, 1, 1)));
    }

    [Fact]
    public async Task ConOtraCuentaLaVistaDiceQueNoSeAplicaYQueHacer()
    {
        var vm = await VmAsync("5720001");
        Assert.False(vm.Mensual.Aplicable);
        Assert.Equal(CalculadoraMensual.PorQueUnaSubcuenta, vm.Mensual.PorQueNo);

        vm.CambiarVista(VistaMayor.Normal);
        Assert.False(vm.MostrarMensual);
        Assert.True(vm.MostrarFiltros);
    }
}
