using ProConta.Facturacion.Facturas;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// Lo que comparten «Eliminar factura…» de Facturas y «Deshacer última facturación…» de Facturas programadas (facturacion/pantallas 2027-01-01):
/// explica qué pasará con cada factura, avisa de las que están cobradas, en una remesa o enviadas, pide el motivo de las que hay que rectificar y
/// solo entonces lo hace, en el orden del examen. Cancelar cualquiera de los avisos no cambia nada.
/// </summary>
internal sealed class EliminacionFacturas(ModuloFacturacion modulo)
{
    private readonly ServiciosFacturacion _s = modulo.Servicios;

    /// <summary>Lo hecho y lo que necesita revisión; null si se ha cancelado o no había nada que hacer.</summary>
    internal sealed record Resumen(IReadOnlyList<string> Hechas, IReadOnlyList<string> Problemas, bool Programadas);

    public async Task<Resumen?> EliminarAsync(IReadOnlyCollection<int> idsFacturas)
    {
        var examenes = await _s.Facturas.ExaminarEliminarAsync(idsFacturas);
        return await HacerAsync(examenes.Select(e => (e.Factura.Rotulo, e)).ToList(), [],
            examenes.Count == 1 ? $"Eliminar {examenes[0].Factura.Rotulo}" : $"Eliminar {examenes.Count} facturas", "Eliminar",
            "Una factura solo se elimina si es la última de su serie, no se ha enviado a VeriFactu y su asiento no es de un trimestre cerrado. Las demás se anulan con una rectificativa. " +
            "Si la generó una programada y es su última factura, la programada vuelve a tenerla pendiente.");
    }

    public async Task<Resumen?> DeshacerAsync(IReadOnlyCollection<int> idsProgramadas)
    {
        var examenes = await _s.Facturas.ExaminarUltimasProgramadasAsync(idsProgramadas);
        return await HacerAsync(examenes.Where(e => e.Factura is not null).Select(e => (e.Rotulo, e.Factura!)).ToList(),
            examenes.Where(e => e.Factura is null).Select(e => $"{e.Rotulo}: {e.Impide}").ToList(),
            examenes.Count == 1 ? $"Deshacer la última facturación de {examenes[0].Rotulo}" : $"Deshacer la última facturación de {examenes.Count} programadas", "Deshacer",
            "Se quita la última factura generada por cada programada y su próxima emisión vuelve a ser ese vencimiento, con su periodo. " +
            "Un borrador se elimina. Una validada se elimina con su asiento si es la última de su serie, no se ha enviado a VeriFactu y su asiento no es de un trimestre cerrado; si no, se anula con una rectificativa.");
    }

    private async Task<Resumen?> HacerAsync(IReadOnlyList<(string Rotulo, ExamenFactura Examen)> examenes, IReadOnlyList<string> impedidas, string titulo, string boton, string explicacion)
    {
        string Linea((string Rotulo, ExamenFactura Examen) x) => x.Rotulo == x.Examen.Factura.Rotulo ? x.Examen.Texto : $"{x.Rotulo} · {x.Examen.Texto}";
        var hacer = examenes.Where(x => x.Examen.Destino != DestinoFactura.Nada).ToList();
        var nada = examenes.Where(x => x.Examen.Destino == DestinoFactura.Nada).Select(Linea).Concat(impedidas).ToList();
        if (hacer.Count == 0)
        {
            modulo.Dialogos.Preguntar(titulo, "No hay nada que se pueda hacer. Estos son los motivos:", nada, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
            return null;
        }
        var rectificar = hacer.Where(x => x.Examen.Destino == DestinoFactura.Rectificar).ToList();
        var lineas = hacer.Select(x => Linea(x) + (x.Examen.Destino == DestinoFactura.Rectificar ? " → se rectifica" : "")).Concat(nada.Select(n => $"{n} → no se toca")).ToList();
        if (modulo.Dialogos.Preguntar(titulo, explicacion + " Esto es lo que pasará:", lineas,
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true),
                new OpcionMensaje(rectificar.Count > 0 || hacer.Any(x => x.Examen.Enlaces.Count > 0) ? "Continuar…" : boton,
                    rectificar.Count > 0 || hacer.Any(x => x.Examen.Enlaces.Count > 0) ? "Sigue con los avisos que faltan; aún no cambia nada" : "Hace lo que se indica con cada una", Peligro: true)) != 1) return null;

        var enlazadas = hacer.Where(x => x.Examen.Enlaces.Count > 0).ToList();
        if (enlazadas.Count > 0 && modulo.Dialogos.Preguntar(enlazadas.Count == 1 ? $"{enlazadas[0].Examen.Factura.Rotulo} está enlazada" : $"{enlazadas.Count} facturas están enlazadas",
                (enlazadas.Count == 1 ? "Se puede eliminar, pero antes se desenlaza." : "Se pueden eliminar, pero antes se desenlazan.") + " Revisa lo que pasará con cada enlace. Si no lo ves claro, cancela: no cambia nada.",
                enlazadas.SelectMany(x => x.Examen.Enlaces.Select(e => $"{x.Examen.Factura.Rotulo} {e}.")).ToList(),
                new OpcionMensaje("Cancelar", "No cambia nada, tampoco en las demás", Cancelar: true),
                new OpcionMensaje(rectificar.Count > 0 ? "Desenlazar y continuar…" : "Desenlazar y eliminar", "Quita esos enlaces y elimina las facturas", Peligro: true)) != 1) return null;

        (string Motivo, string Tipo)? motivo = null;
        if (rectificar.Count > 0)
        {
            var una = rectificar.Count == 1 ? rectificar[0].Examen : null;
            // Con varias, los tipos de las completas; a una simplificada el servicio le pone siempre R5.
            var tipos = ReglasFactura.TiposRectificativa((rectificar.FirstOrDefault(x => x.Examen.Factura.TipoFactura != "F2").Examen ?? rectificar[0].Examen).Factura.TipoFactura);
            motivo = modulo.Dialogos.PedirMotivoRectificacion(una?.Factura.Rotulo ?? $"{rectificar.Count} facturas",
                (una is not null ? $"La factura {una.Factura.Rotulo} {una.Explicacion}.\n\nSe anula con una rectificativa por el total, en negativo, que se valida ahora mismo: toma número y asiento, y la factura pasa a «Rectificada»."
                    : string.Join("\n", rectificar.Select(x => $"· {x.Examen.Factura.Rotulo} {x.Examen.Explicacion}.")) +
                      "\n\nCada una se anula con una rectificativa por el total, en negativo, que se valida ahora mismo: toma número y asiento, y la factura pasa a «Rectificada».") +
                " Una rectificativa validada no se puede deshacer si después se numera otra o se envía a VeriFactu.", tipos, validar: true);
            if (motivo is null) return null;
        }

        var hechas = new List<string>();
        var problemas = new List<string>(nada);
        var programadas = false;
        foreach (var (rotulo, e) in hacer)
        {
            var f = e.Factura;
            void Programada(ProConta.Facturacion.Programadas.GeneracionDeshecha? g)
            {
                if (g is null) return;
                programadas = true;
                if (!g.Retrocede) problemas.Add($"{f.Rotulo}: {g.Texto}");
            }
            void Fallo(IReadOnlyList<Error> errores) => problemas.Add($"{rotulo}: {string.Join(" ", errores.Select(x => x.TextoOperador()))}");
            switch (e.Destino)
            {
                case DestinoFactura.EliminarBorrador:
                    var b = await _s.Facturas.EliminarBorradorAsync(f.IdFactura, f.Version, _s.Actor);
                    if (!b.EsCorrecto) { Fallo(b.Errores); break; }
                    hechas.Add($"{f.Rotulo} eliminado");
                    modulo.FacturaEliminada(f.IdFactura);
                    Programada(b.Valor.Programada);
                    break;
                case DestinoFactura.Eliminar:
                    var d = await _s.Facturas.EliminarValidadaAsync(f.IdFactura, f.Version, _s.Actor);
                    if (!d.EsCorrecto) { Fallo(d.Errores); break; }
                    hechas.Add($"{f.Rotulo} eliminada");
                    modulo.FacturaEliminada(f.IdFactura);
                    Programada(d.Valor.Programada);
                    problemas.AddRange(d.Valor.Avisos);
                    break;
                case DestinoFactura.Rectificar:
                    var r = await _s.Facturas.AnularConRectificativaAsync(f.IdFactura, motivo!.Value.Motivo, motivo.Value.Tipo, _s.Trabajo, _s.Actor);
                    if (!r.EsCorrecto) { Fallo(r.Errores); break; }
                    hechas.Add($"{f.Rotulo} rectificada con {r.Valor.Rectificativa.Rotulo}");
                    Programada(r.Valor.Programada);
                    if (r.Valor.Aviso is { } aviso) problemas.Add(aviso);
                    break;
                case DestinoFactura.SoloProgramada:
                    var p = await _s.Facturas.DeshacerProgramadaDeRectificadaAsync(f.IdFactura, _s.Actor);
                    if (!p.EsCorrecto) { Fallo(p.Errores); break; }
                    hechas.Add($"{rotulo} vuelve a tener pendiente su último vencimiento");
                    Programada(p.Valor);
                    break;
            }
        }
        return new Resumen(hechas, problemas, programadas);
    }

    /// <summary>Resultado final: un aviso si todo ha ido bien o un resumen con lo que necesita revisión.</summary>
    public void Informar(Resumen r)
    {
        if (r.Problemas.Count == 0) { modulo.Avisar(string.Join(", ", r.Hechas) + "."); return; }
        modulo.Dialogos.Preguntar(r.Hechas.Count == 0 ? "No se ha podido completar" : "Hecho, con avisos",
            r.Hechas.Count == 0 ? "No ha cambiado ninguna factura. Revisa lo siguiente:" : $"{string.Join(", ", r.Hechas)}. Revisa lo siguiente:", r.Problemas,
            new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
    }
}
