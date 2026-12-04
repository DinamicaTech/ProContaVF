using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Norma43.Remesas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;

namespace ProConta.App;

/// <summary>
/// Conecta los ajustes de importe de las remesas (norma43/remesas) con facturación: la factura de diferencia y la programada las hace
/// <see cref="AjustesCobroFacturas"/>, y la factura nueva se enlaza con el mismo recibo que la original.
/// </summary>
public sealed class AjustesRemesaFacturacion(AjustesCobroFacturas ajustes, IBaseDatos bd) : IAjustesRemesaN43
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public async Task<IReadOnlyList<PropuestaAjusteN43>> ProponerAsync(IReadOnlyList<(int IdFactura, decimal Cobrado)> facturas)
    {
        ArgumentNullException.ThrowIfNull(facturas);
        var r = new List<PropuestaAjusteN43>();
        foreach (var (id, cobrado) in facturas)
            if (await ajustes.PlanAsync(id, cobrado) is { } p)
                r.Add(new PropuestaAjusteN43(p.IdFactura, p.Numero, p.Importe, p.Cobrado, p.PuedeProgramada, p.MotivoSinProgramada, p.TotalProgramada,
                    p.PuedeDiferencia, p.MotivoSinDiferencia, p.TotalesDiferencia?.BaseImponible.Valor, p.PuedeSustituir, p.MotivoSinSustitucion));
        return r;
    }

    public async Task<ResultadoAjustesN43> AplicarAsync(IReadOnlyList<AjusteElegidoN43> elegidos, ContextoSociedadEjercicio trabajo, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(elegidos);
        var hechos = new List<string>();
        var fallos = new List<string>();
        var recordatorios = new List<string>();
        foreach (var a in elegidos)
        {
            var plan = await ajustes.PlanAsync(a.IdFactura, a.Cobrado);
            if (plan is null) { fallos.Add($"La factura {a.IdFactura} ya no existe: puede que otro puesto la haya eliminado. Pulsa Actualizar (F5) en Líneas N43 y vuelve a elegir los ajustes."); continue; }
            if (a.ActualizarProgramada)
            {
                var p = await ajustes.ActualizarProgramadaAsync(a.IdFactura, a.Cobrado, actor);
                if (p.EsCorrecto) hechos.Add(p.Valor);
                else fallos.AddRange(p.Errores.Select(e => e.TextoOperador()));
            }
            if (plan.CobraMas && a.EmitirDiferencia)
            {
                var d = await ajustes.EmitirDiferenciaAsync(a.IdFactura, a.Cobrado, trabajo, actor);
                if (!d.EsCorrecto) { fallos.AddRange(d.Errores.Select(e => e.TextoOperador())); continue; }
                var enlazada = await bd.EnTransaccionAsync(s => CobrosFacturasN43.RegistrarCobroAsync(s, d.Valor.IdFactura, a.IdLineaRecibo));
                var total = d.Valor.Totales.ImporteTotal.Valor;
                hechos.Add($"Emitida la factura {d.Valor.Rotulo} por la diferencia de {total.ToString("N2", Es)} € de {plan.Numero}" +
                    (enlazada ? ", cobrada con el mismo recibo" : ", pero no se ha podido enlazar con el recibo: enlázala con «Buscar por importe»") +
                    (total == plan.Diferencia ? "." : $" (con su IVA no se llega a {plan.Diferencia.ToString("N2", Es)} €: el céntimo de redondeo queda en la cuenta del cliente).") +
                    PendienteAeat(d.Valor));
            }
            if (!plan.CobraMas)
            {
                if (a.Menor == ModoMenorN43.CobrarAlCliente)
                    hechos.Add($"{plan.Numero}: la diferencia de {(-plan.Diferencia).ToString("N2", Es)} € queda pendiente en la cuenta del cliente.");
                else
                {
                    var s = await ajustes.SustituirAsync(a.IdFactura, a.Cobrado, trabajo, actor);
                    if (!s.EsCorrecto) fallos.AddRange(s.Errores.Select(e => e.TextoOperador()));
                    else
                    {
                        // La rectificativa (en negativo) y la nueva van con el mismo recibo que la original: la cuenta del cliente queda a cero.
                        var enlazadas = await bd.EnTransaccionAsync(async t =>
                            await CobrosFacturasN43.RegistrarCobroAsync(t, s.Valor.Rectificativa.IdFactura, a.IdLineaRecibo)
                            & await CobrosFacturasN43.RegistrarCobroAsync(t, s.Valor.Nueva.IdFactura, a.IdLineaRecibo));
                        hechos.Add($"{plan.Numero} anulada con la rectificativa {s.Valor.Rectificativa.Rotulo} y sustituida por {s.Valor.Nueva.Rotulo} de " +
                            $"{s.Valor.Nueva.Totales.ImporteTotal.Valor.ToString("N2", Es)} €" +
                            (enlazadas ? ", las dos con el mismo recibo." : "; enlázalas al recibo con «Buscar por importe».") +
                            PendienteAeat(s.Valor.Nueva));
                    }
                }
                recordatorios.Add($"Actualiza en el banco la remesa SEPA de {plan.Numero}: cobró {plan.Cobrado.ToString("N2", Es)} € y la factura es de {plan.Importe.ToString("N2", Es)} €.");
            }
        }
        return new ResultadoAjustesN43(hechos, fallos, recordatorios);
    }

    /// <summary>
    /// Con VeriFactu, la factura emitida puede quedar numerada y pendiente de la AEAT (facturacion/verifactu/pdf-qr, P3): se enlaza igual
    /// con el recibo y su asiento se genera cuando la AEAT la acepte.
    /// </summary>
    private static string PendienteAeat(FacturaVenta f) => f.Estado == EstadoFactura.PendienteValidar
        ? $" {f.NumeroFactura} tiene número, pero la AEAT aún no la ha aceptado: su asiento se generará cuando la acepte. Envíala con «Enviar pendientes a VeriFactu» en Facturas."
        : "";
}
