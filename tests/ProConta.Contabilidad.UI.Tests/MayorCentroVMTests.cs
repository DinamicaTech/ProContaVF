using ProConta.Contabilidad.Mayor;
using ProConta.Contabilidad.UI.Diario;
using ProConta.Contabilidad.UI.Mayor;
using ProConta.Nucleo.Auditoria;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>«Asignar centro de coste…» del Mayor (contabilidad/mayor 2026-12-16 20:41): todos los apuntes de las filas elegidas, por el motor. Datos inventados.</summary>
[Trait("Area", "Contabilidad")]
public class MayorCentroVMTests
{
    private sealed class Dialogos : IDialogosMayor
    {
        public int? IdCentro { get; set; } = 3;
        public string? Explicacion { get; private set; }
        public readonly List<string> Errores = [];
        public string? ElegirCuenta(SelectorCuentasVM selector, string titulo) => null;
        public void VerAsiento(AsientoMayor asiento, Action<string> abrirMayor) { }
        public void VerHistorial(FilaMayor fila, IReadOnlyList<CambioApunteMayor> cambios) { }
        public void Error(string titulo, string mensaje) => Errores.Add($"{titulo}: {mensaje}");
        public (string Valor, string Motivo)? PedirTexto(string titulo, string explicacion, string etiqueta, string? inicial, int longitud, bool pideMotivo, bool valorObligatorio) => null;
        public string? PedirMotivo(string titulo, string explicacion) => null;
        public LadoCambioSubcuenta? ElegirLadoSubcuenta(string titulo, IReadOnlyList<OpcionLadoSubcuenta> lados) => null;
        public (bool Cuadrada, string Notas)? EditarCuadre(string cuenta, bool cuadrada, string? notas, string informacion) => null;
        public (CentroDiario Centro, string Motivo)? ElegirCentro(IReadOnlyList<CentroDiario> centros, string explicacion)
        {
            Explicacion = explicacion;
            return IdCentro is null ? null : (centros.First(c => c.Id == IdCentro), "Reparto por inmueble");
        }
    }

    [Fact]
    public async Task AsignaElCentroATodosLosApuntesDeLasFilasElegidas()
    {
        var motor = new DiarioVMTests.Motor();
        var dialogos = new Dialogos();
        var avisos = new List<string>();
        var ctx = new ContextoMayor(MayorEmbebidoVMTests.Fuente(), "S01", 2026, "Sociedad de prueba", motor, new Actor("ronald"), Centros: new DiarioVMTests.Centros());
        var vm = new MayorVM(ctx, dialogos, avisos.Add, ["4000001"], new MayorEmbebidoVMTests.PreferenciasMemoria());
        await vm.IniciarAsync();
        Assert.True(vm.PuedeAsignarCentro);
        var filas = vm.Filas.ToList();
        Assert.Equal(2, filas.Count);

        await vm.AsignarCentroAsync(filas);
        Assert.True(motor.UltimoCambio is { CambiaCentro: true, IdCentroCoste: 3 });
        var ids = filas.SelectMany(f => f.Fila.IdsApunte).ToList();
        Assert.Equal($"datos {string.Join(",", ids)} (Reparto por inmueble)", motor.Llamadas[^1]);
        Assert.Contains("2 apuntes de la selección", dialogos.Explicacion);
        Assert.Contains("Guardar y re-exportar", dialogos.Explicacion);
        Assert.Contains(avisos, a => a.Contains("APT · Apartamentos") && a.Contains("2 apuntes"));

        // Cancelar no cambia nada; sin centros de coste la opción no está.
        dialogos.IdCentro = null;
        var llamadas = motor.Llamadas.Count;
        await vm.AsignarCentroAsync(filas);
        Assert.Equal(llamadas, motor.Llamadas.Count);
        var sinCentros = new MayorVM(ctx with { Centros = null }, dialogos, _ => { }, ["4000001"], new MayorEmbebidoVMTests.PreferenciasMemoria());
        Assert.False(sinCentros.PuedeAsignarCentro);
    }
}
