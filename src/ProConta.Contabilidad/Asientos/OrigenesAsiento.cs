using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Asientos;

/// <summary>Un apunte de un asiento que pasa a otra subcuenta: lo que necesita su documento de origen para seguirle.</summary>
/// <param name="CuentaAnterior">Subcuenta que tenía el apunte.</param>
/// <param name="CuentaNueva">Subcuenta que tiene ahora.</param>
/// <param name="IdCentroCoste">Centro de coste del apunte (en ventas, las líneas se agrupan por cuenta y centro).</param>
public sealed record CambioCuentaOrigen(int IdApunte, int Orden, string CuentaAnterior, string CuentaNueva, int? IdCentroCoste);

/// <summary>Qué hizo un origen con los cambios de cuenta de un asiento.</summary>
public enum EstadoOrigen
{
    /// <summary>El asiento no es de este origen.</summary>
    NoEsMio,
    /// <summary>El origen ha recibido todos los cambios: regenerar el asiento desde él daría lo mismo.</summary>
    Completo,
    /// <summary>El asiento es de este origen, pero algún cambio no se ha podido llevar a él (p. ej. la cuenta del proveedor).</summary>
    Parcial,
}

/// <summary>
/// Documento de origen de un asiento automático (contabilidad/asientos 2026-11-29 09:30): factura de compra, factura de venta o
/// línea Norma 43. Al cambiar a mano la subcuenta de unos apuntes, el motor se lo pasa en la misma transacción para que el
/// documento siga al asiento y regenerarlo no deshaga el cambio. Un error cancela toda la operación.
/// </summary>
public interface IOrigenAsiento
{
    Task<Resultado<EstadoOrigen>> AplicarCambiosCuentaAsync(ISesionDatos s, Asiento asiento, IReadOnlyList<CambioCuentaOrigen> cambios, string actor, string motivo, DateTime ahora);
}

/// <summary>
/// Orígenes que usa <see cref="MotorAsientosAccess"/> cuando no se le pasan: los registra la aplicación al arrancar
/// (compras, ventas y Norma 43), para que todas las pantallas que cambian cuentas los usen sin cablearlos una a una.
/// </summary>
public static class OrigenesAsiento
{
    private static IReadOnlyList<IOrigenAsiento> _registrados = [];

    public static IReadOnlyList<IOrigenAsiento> Registrados => _registrados;

    public static void Registrar(params IOrigenAsiento[] origenes) => _registrados = [.. origenes];
}
