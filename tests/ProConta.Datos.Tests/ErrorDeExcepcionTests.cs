using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Datos.Tests;

/// <summary>
/// La causa que se enseña cuando se captura una excepción (contabilidad/procesos/cierre-ejercicio 2026-12-17): el error de un resultado
/// fallido manda (qué falta y dónde ponerlo) y solo se culpa a la BD de lo que viene de ella.
/// </summary>
[Trait("Area", "Datos")]
public sealed class ErrorDeExcepcionTests
{
    [Fact]
    public void ElErrorDeUnResultadoFallidoMandaSobreLaCausaGenerica()
    {
        var falta = new Error("Ejercicio.FaltanCuentas", "Falta la cuenta «Gasto» del ejercicio 2025.", "Ejercicio 2025", "No hay cuenta por defecto.", "Pulsa «Auto».");
        var ex = Assert.Throws<ExcepcionResultado>(() => Resultado<int>.Fallo(falta).Valor);
        var texto = ErrorDeExcepcion.Texto(ex, "No he podido leer la situación del ejercicio.", "La base de datos no ha respondido.", "Pulsa F5.");
        Assert.Contains("Falta la cuenta «Gasto» del ejercicio 2025.", texto);
        Assert.Contains("Qué hacer: Pulsa «Auto».", texto);
        Assert.DoesNotContain("base de datos", texto);
        Assert.False(ErrorDeExcepcion.EsDeBaseDatos(ex));
    }

    [Fact]
    public void SoloLasExcepcionesDeLaBdCuentanComoDeLaBd()
    {
        Assert.True(ErrorDeExcepcion.EsDeBaseDatos(new BloqueoException(new Error("X", "Bloqueada."))));
        Assert.True(ErrorDeExcepcion.EsDeBaseDatos(new InvalidOperationException("envuelta", new TimeoutException())));
        Assert.False(ErrorDeExcepcion.EsDeBaseDatos(new NullReferenceException()));
    }
}
