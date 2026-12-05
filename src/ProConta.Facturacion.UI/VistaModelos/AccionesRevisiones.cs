using ProConta.Facturacion.Programadas.Revision;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// Acciones sobre revisiones IPC/IRAV que comparten la pantalla «Revisiones IPC/IRAV» y el menú de Facturas programadas
/// (facturacion/contratos 2026-12-04 19:12): avisar por correo o a mano, aplazar un año o un mes y modificar el incremento. Cada una
/// pide lo que necesita, explica lo que no ha podido hacer y lista las facturas ya emitidas con el precio nuevo, que no se rectifican solas.
/// </summary>
internal sealed class AccionesRevisiones(ModuloFacturacion modulo)
{
    private ServiciosFacturacion S => modulo.Servicios;
    private ServicioRevisionesRenta R => S.Revisiones!;
    private IDialogosFacturacion D => modulo.Dialogos;

    private static readonly OpcionMensaje Entendido = new("Entendido", "Cierra el aviso", Principal: true, Cancelar: true);

    /// <summary>Envía por correo el aviso de las revisiones dadas (las que se avisan por correo) en un lote con resumen. Devuelve si ha enviado algo.</summary>
    public async Task<bool> EnviarCorreosAsync(IReadOnlyList<FilaRevision> filas)
    {
        var aEnviar = filas.Where(f => f.Revision.Pendiente && f.Revision.FormaAviso == FormasAviso.Correo).ToList();
        var aMano = filas.Count(f => f.Revision.Pendiente && f.Revision.FormaAviso == FormasAviso.Mano);
        if (aEnviar.Count == 0)
        {
            D.Preguntar("No hay avisos que enviar por correo",
                aMano > 0 ? "Las revisiones elegidas se avisan a mano: copia su texto y, cuando hayas avisado, usa «Marcar como avisado a mano…»."
                          : "Solo se avisan las revisiones por avisar o avisadas que aún no se han aplicado.", null, Entendido);
            return false;
        }
        if (modulo.Correo is null)
        {
            D.Preguntar("El correo no está disponible", "Para enviar los avisos hace falta la cuenta de correo de la empresa.",
                ["Configúrala en Configuración › Parámetros y tablas › Correo › Cuenta de correo, o avisa a mano con «Copiar el texto»."], Entendido);
            return false;
        }
        var yaAvisadas = aEnviar.Count(f => f.Revision.Estado == EstadosRevision.Avisada);
        if (yaAvisadas > 0 && D.Preguntar("Volver a enviar el aviso",
                $"{Formatos.Plural(yaAvisadas, "revisión ya se ha avisado", "revisiones ya se han avisado")}: el inquilino recibirá otro correo con los datos de ahora.", null,
                new OpcionMensaje("Cancelar", "No envía nada", Cancelar: true), new OpcionMensaje("Enviar", "Envía el aviso con los datos actuales", Principal: true)) != 1) return false;
        var lote = aEnviar.Select(f => new ProConta.Correo.PreparacionLote($"{f.Cliente} · {f.Inmueble}",
            () => R.PrepararCorreoAsync(S.Trabajo.IdSociedad, S.Trabajo.IdSociedadEjercicio, f.IdRevisionRenta))).ToList();
        try
        {
            await modulo.Correo.EnviarLoteAsync(S.Trabajo.IdSociedadEjercicio, "Avisos de revisión de renta IPC/IRAV", "Revisiones IPC/IRAV", lote);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            D.MostrarErrores("No se han podido enviar los avisos", [ModuloFacturacion.ErrorEnvioCorreo(ex, "Ha fallado el envío de los avisos de revisión de renta.")]);
        }
        await R.RegistrarCorreosEnviadosAsync(aEnviar.Select(f => f.IdRevisionRenta).ToList());
        return true;
    }

    /// <summary>«Marcar como avisado a mano…»: pide fecha y medio. Es opcional: el incremento se aplica igual.</summary>
    public async Task<bool> MarcarAvisadaAsync(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return false;
        if (D.PedirAvisoAMano("Marcar como avisado a mano",
                $"{Formatos.Plural(ids.Count, "revisión", "revisiones")}: deja constancia de cuándo y cómo avisaste al inquilino. Es opcional: el incremento se aplica igual en su fecha de efecto.",
                DateTime.Today) is not { } aviso) return false;
        var r = await R.MarcarAvisadaAsync(ids, aviso.Fecha, aviso.Medio, S.Actor);
        return Informar(r, n => $"{Formatos.Plural(n, "revisión marcada", "revisiones marcadas")} como avisada{(n == 1 ? "" : "s")}.", "No se ha marcado");
    }

    /// <summary>«Aplazar un año…»: confirma y lo hace; si alguna ya estaba aplicada, avisa de las facturas emitidas con el precio nuevo.</summary>
    public async Task<bool> AplazarUnAnioAsync(IReadOnlyList<int> ids, int aplicadas)
    {
        if (ids.Count == 0) return false;
        var texto = $"{Formatos.Plural(ids.Count, "revisión", "revisiones")}: este año no se aplica el incremento y la próxima revisión pasa al año siguiente, en su mes de siempre. " +
                    "El año que viene solo se aplica el índice de ese año.";
        if (aplicadas > 0) texto += $" {Formatos.Plural(aplicadas, "ya estaba aplicada", "ya estaban aplicadas")}: la programada vuelve al precio anterior; las facturas ya emitidas no se tocan.";
        if (D.Preguntar("Aplazar un año el incremento IPC/IRAV", texto, null,
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true), new OpcionMensaje("Aplazar un año", "No revisa la renta este año", Principal: true)) != 1) return false;
        var r = await R.AplazarUnAnioAsync(ids, S.Actor);
        return Informar(r, n => $"{Formatos.Plural(n, "revisión aplazada", "revisiones aplazadas")} un año.", "No se ha aplazado");
    }

    /// <summary>«Aplazar un mes…»: la fecha de efecto pasa al mes siguiente; a las ya avisadas les ofrece reenviar el aviso.</summary>
    public async Task<bool> AplazarUnMesAsync(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return false;
        if (D.Preguntar("Aplazar un mes el incremento IPC/IRAV",
                $"{Formatos.Plural(ids.Count, "revisión", "revisiones")}: la renta nueva vale desde el día 1 del mes siguiente. La revisión del año que viene sigue en su mes de siempre. " +
                "Si ya estaba aplicada, la programada vuelve al precio anterior y se aplicará en la factura del mes nuevo; las facturas emitidas no se tocan.", null,
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true), new OpcionMensaje("Aplazar un mes", "Mueve la fecha de efecto un mes", Principal: true)) != 1) return false;
        var r = await R.AplazarUnMesAsync(ids, S.Actor);
        var hecho = Informar(r, n => $"{Formatos.Plural(n, "revisión aplazada", "revisiones aplazadas")} un mes.", "No se ha aplazado");
        await OfrecerReenvioAsync(r);
        return hecho;
    }

    /// <summary>«Modificar incremento…»: pide el porcentaje, recalcula y, a las ya avisadas, ofrece reenviar el aviso.</summary>
    public async Task<bool> ModificarAsync(IReadOnlyList<int> ids, decimal? actual, string detalle)
    {
        if (ids.Count == 0) return false;
        if (D.PedirPorcentaje("Modificar incremento IPC/IRAV",
                $"{detalle}\nEl precio nuevo de cada línea revisada es su precio sin IVA × (1 + porcentaje / 100), redondeado al céntimo. " +
                "Queda como escrito a mano: un índice publicado después no lo sustituye.", actual) is not decimal pct) return false;
        var r = await R.ModificarIncrementoAsync(ids, pct, S.Actor);
        var hecho = Informar(r, n => n == 1 ? $"Incremento cambiado a {CalculoRevision.TextoPorcentaje(pct)}." : $"{n} revisiones con el incremento a {CalculoRevision.TextoPorcentaje(pct)}.", "No se ha cambiado");
        await OfrecerReenvioAsync(r);
        return hecho;
    }

    private async Task OfrecerReenvioAsync(Resultado<ResultadoRevisiones> r)
    {
        if (!r.EsCorrecto || r.Valor.YaAvisadas.Count == 0 || modulo.Correo is null) return;
        var filas = (await R.ListarAsync(S.Trabajo.IdSociedad)).Where(f => r.Valor.YaAvisadas.Contains(f.IdRevisionRenta) && f.Revision.Pendiente && f.Revision.FormaAviso == FormasAviso.Correo).ToList();
        if (filas.Count == 0) return;
        if (D.Preguntar("¿Reenviar el aviso?", $"{Formatos.Plural(filas.Count, "revisión ya estaba avisada", "revisiones ya estaban avisadas")} por correo con los datos anteriores.",
                filas.Select(f => $"{f.Cliente} · {f.Inmueble}").ToList(),
                new OpcionMensaje("No reenviar", "El inquilino se queda con el aviso anterior", Cancelar: true),
                new OpcionMensaje("Reenviar el aviso", "Envía otro correo con la nueva fecha o el nuevo importe", Principal: true)) != 1) return;
        var lote = filas.Select(f => new ProConta.Correo.PreparacionLote($"{f.Cliente} · {f.Inmueble}",
            () => R.PrepararCorreoAsync(S.Trabajo.IdSociedad, S.Trabajo.IdSociedadEjercicio, f.IdRevisionRenta))).ToList();
        await modulo.Correo.EnviarLoteAsync(S.Trabajo.IdSociedadEjercicio, "Avisos de revisión de renta IPC/IRAV (reenvío)", "Revisiones IPC/IRAV", lote);
    }

    /// <summary>Un aviso breve si todo ha ido bien; si no, o si hay facturas emitidas con el precio cambiado, un resumen que lo explica.</summary>
    private bool Informar(Resultado<ResultadoRevisiones> r, Func<int, string> hecho, string tituloFallo)
    {
        if (!r.EsCorrecto) { D.MostrarErrores(tituloFallo, r.Errores); return false; }
        var v = r.Valor;
        var detalles = new List<string>();
        if (v.FacturasConPrecioNuevo.Count > 0)
            detalles.Add($"Facturas ya emitidas con el precio anterior de la revisión: {string.Join(", ", v.FacturasConPrecioNuevo)}. No se rectifican solas: si hace falta, haz la rectificativa desde Facturas.");
        detalles.AddRange(v.Incidencias.Select(i => "⚠ " + i));
        if (detalles.Count == 0) { modulo.Avisar(hecho(v.Cambiadas)); return v.Cambiadas > 0; }
        D.Preguntar(v.Cambiadas > 0 ? hecho(v.Cambiadas) : tituloFallo, "Revisa lo siguiente:", detalles, Entendido);
        return v.Cambiadas > 0;
    }
}
