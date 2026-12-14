using static ProConta.Inicio.Salud.CalendarioFiscal;

namespace ProConta.Inicio.Salud;

/// <summary>
/// Aviso «N reservas sin número de personas» (facturacion/reservas/impuesto-turistico 2026-12-14): reservas no anuladas del semestre del impuesto
/// turístico en curso, de pisos de un municipio con tarifa, que no tienen número de personas y por eso no entran en el cálculo. Abre el informe.
/// </summary>
public sealed class RevisionImpuestoTuristicoSinPersonas : IRevisionSalud
{
    public string Clave => "impuesto-turistico-sin-personas";
    public string Nombre => "Reservas sin número de personas para el impuesto turístico";
    public string Nodo => "facturacion/reservas/impuesto-turistico";

    public async Task<HallazgosSalud> RevisarAsync(IFuenteSalud fuente, ContextoSalud ctx, CancellationToken c)
    {
        var (semestre, n) = await fuente.ImpuestoTuristicoSinPersonasAsync(ctx.IdSociedad, ctx.Hoy, c);
        return Evaluar(semestre, n) is { } e ? HallazgosSalud.De(e) : HallazgosSalud.Nada;
    }

    public static ElementoSalud? Evaluar(ProConta.Facturacion.Ventas.SemestreTuristico semestre, int sinPersonas)
    {
        if (sinPersonas <= 0) return null;
        return new ElementoSalud($"impuesto-turistico-sin-personas-{semestre.Inicio:yyyyMM}", TipoSalud.Aviso, GravedadSalud.Aviso,
            $"{N(sinPersonas, "reserva", "reservas")} sin número de personas",
            $"En el semestre {semestre.Texto} del impuesto turístico hay {N(sinPersonas, "reserva", "reservas")} sin número de personas: no entran en el cálculo del modelo 950 y la cuota sale más baja.",
            semestre.PlazoHasta, new DestinoSalud(PantallaSalud.ImpuestoTuristico, "Ventas › Impuesto turístico", null, null, $"{semestre.Inicio:yyyy-MM}"),
            "facturacion/reservas/impuesto-turistico",
            "Hay ventas por facturar no anuladas, con entrada en el semestre en curso y de un piso de un municipio con tarifa del impuesto turístico, sin número de personas.",
            "Pulsa «Importar ficheros de Avaibook…» en el informe o en Ventas por facturar, o escribe las personas en la ficha de cada venta (filtro «Sin personas»). El aviso desaparece cuando todas las tienen.")
        { Cantidad = sinPersonas };
    }
}
