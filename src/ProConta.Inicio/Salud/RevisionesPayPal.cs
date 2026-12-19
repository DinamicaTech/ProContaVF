using ProConta.Norma43.PayPal;
using static ProConta.Inicio.Salud.CalendarioFiscal;

namespace ProConta.Inicio.Salud;

/// <summary>
/// Cuadre de PayPal con el banco (norma43/integracion-con-paypal 2026-12-06 09:05): avisa si alguna recarga o retirada de PayPal no tiene su
/// línea en el banco (o al revés), los importes no coinciden, un lado está contabilizado y el otro no, la cuenta puente no se compensa o falta
/// la compensación con la cuenta de socios. Sin movimientos de PayPal descargados no dice nada.
/// </summary>
public sealed class RevisionCuadrePayPal : IRevisionSalud
{
    public string Clave => "paypal-cuadre";
    public string Nombre => "PayPal cuadrado con el banco";
    public string Nodo => "norma43/integracion-con-paypal";

    public async Task<HallazgosSalud> RevisarAsync(IFuenteSalud fuente, ContextoSalud ctx, CancellationToken c) =>
        Evaluar(await fuente.CuadrePayPalAsync(ctx.IdSociedad, ctx.Ejercicio.Ejercicio, c));

    public static HallazgosSalud Evaluar(ResultadoCuadrePayPal? r)
    {
        if (r is null || !r.HayPayPal) return HallazgosSalud.Nada;
        if (r.Descuadres.Count == 0)
            return HallazgosSalud.Correcta($"PayPal cuadra con el banco: {N(r.Completas.Count, "pareja completa", "parejas completas")}", "norma43/integracion-con-paypal");
        var n = r.Descuadres.Count;
        var todasSinPareja = r.Descuadres.All(d => d.SinPareja);
        // Con pocos, cada uno con su fecha, importe, banco y cuentas (norma43/integracion-con-paypal/mensajes-del-cuadre); con más, por motivo.
        var detalle = n <= 3 ? string.Join(". ", r.Descuadres.Select(d => d.Que.TrimEnd('.')))
            : Apuntes.Lista(r.Descuadres.GroupBy(d => d.Titulo).Select(g => $"{g.Key}: {g.Count()}"), 3);
        var queHacer = n == 1 ? r.Descuadres[0].QueHacer + " " : "";
        return HallazgosSalud.De(new ElementoSalud("paypal-cuadre", TipoSalud.Aviso, GravedadSalud.Atencion,
            todasSinPareja ? $"PayPal: {N(n, "movimiento sin pareja", "movimientos sin pareja")}" : $"PayPal: {N(n, "movimiento sin pareja o descuadrado", "movimientos sin pareja o descuadrados")}",
            $"{detalle}. {N(r.Completas.Count, "pareja completa", "parejas completas")}.",
            null, new DestinoSalud(PantallaSalud.Bancos, "Bancos › Descargar PayPal… › Comprobar el cuadre con el banco…"), "norma43/integracion-con-paypal",
            "Cada recarga de PayPal desde el banco y cada retirada al banco deben tener su línea en el extracto del banco con el mismo importe (y cada cargo o " +
            "abono de PayPal del banco, su movimiento en PayPal); las dos, contabilizadas o ninguna, y compensadas en la cuenta puente de traspasos.",
            queHacer + "En Bancos pulsa «Descargar PayPal…» y, en la vista previa, «Comprobar el cuadre con el banco…»: la lista dice qué falta en cada pareja y qué hacer, " +
            "y con doble clic lleva a sus líneas en Líneas N43. El aviso desaparece cuando todo cuadra.")
        { Cantidad = n, Importe = r.Descuadres.Sum(d => d.Importe) });
    }
}
