using ProConta.Contabilidad.Asientos;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Mayor.Numeracion;

/// <summary>Un número que se propone poner a un cobro, pago o devolución.</summary>
public sealed record FilaNumeracion(string Subcuenta, string Nombre, int IdApunte, DateTime Fecha, decimal Importe, string Numero, PasoNumeracion Paso,
    DateTime? FechaFactura, string? ConceptoBanco)
{
    /// <summary>Cómo se ha sacado, para el operador.</summary>
    public string Como => Paso switch
    {
        PasoNumeracion.Enlace => "Factura enlazada con la línea N43",
        PasoNumeracion.Referencia => "El concepto del banco trae el número",
        PasoNumeracion.ImporteUnico => "Única factura pendiente con ese importe",
        PasoNumeracion.Secuencia => "Mismo importe: única factura en los días habituales",
        PasoNumeracion.Devolucion => "Recibo devuelto: número de la factura del cobro",
        _ => "",
    };
}

/// <summary>Un número ya puesto que no cuadra; no se cambia, se enseña para revisarlo a mano.</summary>
public sealed record FilaIncoherencia(string Subcuenta, string Nombre, int IdApunte, DateTime Fecha, decimal Importe, string Numero, string Motivo);

/// <summary>Lo que hará la numeración en unas subcuentas: los números que pone, los incoherentes y cuántos cobros y pagos se quedan en blanco.</summary>
public sealed record PropuestaNumeracion(int Ejercicio, int Subcuentas, IReadOnlyList<FilaNumeracion> Numeros, IReadOnlyList<FilaIncoherencia> Incoherencias, int EnBlanco)
{
    public static PropuestaNumeracion Vacia(int ejercicio) => new(ejercicio, 0, [], [], 0);
}

/// <summary>
/// Numeración automática de facturas (contabilidad/mayor 2026-12-10): pone el número de la factura a los cobros y pagos de las subcuentas
/// 40, 41 y 43 que no lo tienen, con <see cref="EmparejadorFacturas"/>. Se usa desde el Mayor (las subcuentas de la vista), desde el proceso
/// contable «Numerar facturas» (todas) y sola al guardar asientos (<see cref="RepasarAsync"/>). Propone los cobros y pagos del ejercicio y del
/// anterior; graba por el motor de asientos, que solo rellena los que siguen vacíos y marca el número como automático.
/// </summary>
public sealed class ServicioNumeracionFacturas(IFuenteNumeracion fuente, IMotorAsientos motor)
{
    public const string Motivo = "Numeración automática de facturas";

    /// <summary>Propone los números de las subcuentas indicadas (subcuentas o códigos cortos; null: todas las 40, 41 y 43) para el ejercicio.</summary>
    public async Task<PropuestaNumeracion> ProponerAsync(string idSociedad, int ejercicio, IReadOnlyCollection<string>? subcuentas = null, CancellationToken cancelacion = default)
    {
        var leidas = await fuente.LeerAsync(idSociedad, ejercicio, subcuentas, cancelacion);
        var numeros = new List<FilaNumeracion>();
        var incoherencias = new List<FilaIncoherencia>();
        var enBlanco = 0;
        bool EnPlazo(DateTime fecha) => fecha.Year >= ejercicio - 1 && fecha.Year <= ejercicio;
        foreach (var sc in leidas)
        {
            var r = EmparejadorFacturas.Emparejar(sc.Movimientos, sc.EsPlataforma);
            var porId = sc.Movimientos.ToDictionary(m => m.IdApunte);
            foreach (var a in r.Asignaciones)
            {
                var m = porId[a.IdApunte];
                if (EnPlazo(m.Fecha)) numeros.Add(new(sc.Codigo, sc.Nombre, m.IdApunte, m.Fecha, -m.Importe, a.Numero, a.Paso, a.FechaFactura, m.ConceptoBanco));
            }
            foreach (var i in r.Incoherencias)
            {
                var m = porId[i.IdApunte];
                if (EnPlazo(m.Fecha)) incoherencias.Add(new(sc.Codigo, sc.Nombre, m.IdApunte, m.Fecha, -m.Importe, i.Numero, i.Motivo));
            }
            var asignados = r.Asignaciones.Select(a => a.IdApunte).ToHashSet();
            enBlanco += sc.Movimientos.Count(m => m.EsBanco && m.Importe < 0 && EmparejadorFacturas.SinNumero(m.Numero) && !m.Manual && !asignados.Contains(m.IdApunte) && EnPlazo(m.Fecha));
        }
        return new PropuestaNumeracion(ejercicio, leidas.Count,
            numeros.OrderBy(n => n.Subcuenta, StringComparer.Ordinal).ThenBy(n => n.Fecha).ToList(),
            incoherencias.OrderBy(n => n.Subcuenta, StringComparer.Ordinal).ThenBy(n => n.Fecha).ToList(), enBlanco);
    }

    /// <summary>Graba los números de la propuesta; devuelve cuántos ha puesto (los que alguien numeró mientras tanto se saltan).</summary>
    public async Task<Resultado<int>> GrabarAsync(PropuestaNumeracion propuesta, Actor actor) =>
        propuesta.Numeros.Count == 0
            ? Resultado<int>.Correcto(0)
            : await motor.AsignarNumerosAutomaticosAsync(propuesta.Numeros.Select(n => (n.IdApunte, n.Numero)).ToList(), actor, Motivo);

    /// <summary>
    /// Repaso automático tras guardar asientos (contabilidad/asientos 2026-12-10): propone y graba los números de las subcuentas 40, 41 y 43
    /// tocadas. Devuelve cuántos ha puesto.
    /// </summary>
    public async Task<Resultado<int>> RepasarAsync(string idSociedad, int ejercicio, IReadOnlyCollection<string> cuentas, Actor actor, CancellationToken cancelacion = default)
    {
        var deLosGrupos = cuentas.Where(FuenteNumeracionAccess.EsDeLosGrupos).ToList();
        if (deLosGrupos.Count == 0) return Resultado<int>.Correcto(0);
        return await GrabarAsync(await ProponerAsync(idSociedad, ejercicio, deLosGrupos, cancelacion), actor);
    }
}
