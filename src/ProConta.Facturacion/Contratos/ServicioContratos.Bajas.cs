using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Programadas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;
using ProConta.Tareas;

namespace ProConta.Facturacion.Contratos;

/// <summary>Lo que ha hecho confirmar (o deshacer) una baja: el acuerdo como ha quedado y el texto para el operador.</summary>
public sealed record BajaHecha(ContratoAlquiler Acuerdo, string Mensaje);

/// <summary>
/// Baja de contrato (facturacion/contratos/baja-de-contrato): el acuerdo de baja es otro contrato, de un tipo de baja, que apunta al contrato
/// que termina. Se prepara y se genera como cualquier contrato; al confirmarlo (firmado) se cierra la factura programada, el contrato pasa a
/// «De baja» y queda anotado el destino de la fianza. Nunca se modifican las facturas ya emitidas (propietario 2026-12-23).
/// </summary>
public sealed partial class ServicioContratos
{
    private static Error SinPermisoBaja(string registro) => new("Seguridad.SinPermiso", "No tienes permiso para dar de baja contratos.", registro,
        "Las bajas de contrato se hacen con el permiso de editar facturas.", "Pídeselo a quien administra los permisos (Configuración › Grupos y permisos).");

    /// <summary>El acuerdo de baja de un contrato, si ya tiene uno (el más reciente).</summary>
    public Task<int?> AcuerdoDeBajaAsync(int idContrato) => _bd.EjecutarAsync(async s =>
        await s.EscalarAsync("SELECT MAX(IdContratoAlquiler) FROM ContratosAlquiler WHERE IdContratoOrigen = ?", idContrato) is int id ? id : (int?)null);

    /// <summary>
    /// El acuerdo de baja de un contrato para abrirlo en la ficha: el que ya tenga o, si no, uno nuevo sin guardar, con el tipo de baja del tipo
    /// del contrato, los mismos arrendatarios y activo, la firma hoy, la baja el día 1 del mes siguiente, la fianza y la garantía del contrato
    /// como fianza depositada, su devolución a 30 días en la cuenta del primer arrendatario y el último mes completo.
    /// </summary>
    public async Task<Resultado<ContratoAlquiler>> PrepararBajaAsync(int idContrato)
    {
        var rotulo = ContratoAlquiler.RotuloDe(idContrato);
        var origen = await CargarAsync(idContrato);
        if (origen is null)
            return Resultado<ContratoAlquiler>.Fallo(new Error("Contratos.NoExiste", "El contrato ya no existe.", rotulo, "Otro operador lo ha eliminado.", "Actualiza el listado."));
        if (origen.EsBaja)
            return Resultado<ContratoAlquiler>.Fallo(new Error("Contratos.BajaDeUnaBaja", $"{rotulo} es un acuerdo de baja: no se puede dar de baja.", rotulo,
                "La baja se hace sobre el contrato de alquiler, no sobre su acuerdo de baja.", $"Elige el contrato {ContratoAlquiler.RotuloDe(origen.Baja!.IdContratoOrigen)} en el listado."));
        if (await AcuerdoDeBajaAsync(idContrato) is int ya && await CargarAsync(ya) is { } existente) return Resultado<ContratoAlquiler>.Correcto(existente);

        var biblioteca = await BibliotecaAsync();
        var tipo = biblioteca.Tipo(origen.IdTipoContrato);
        // La plantilla de baja de su tipo; un tipo sin ella (creado en blanco) usa la primera que haya.
        var tipoBaja = (tipo?.IdTipoBaja is int idb ? biblioteca.Tipo(idb) : null) ?? biblioteca.TiposBaja.FirstOrDefault();
        if (tipoBaja is null)
            return Resultado<ContratoAlquiler>.Fallo(new Error("Contratos.SinPlantillaBaja", $"No puedo preparar la baja de {rotulo} porque no hay ninguna plantilla de baja.", rotulo,
                "Las plantillas de baja de serie (vivienda y local) se cargan al actualizar la base de datos, y en esta no están.",
                "Cierra el programa y vuelve a abrirlo para que se actualice la base de datos; si sigue igual, copia este mensaje y pásamelo."));

        var hoy = _reloj.Ahora.Date;
        var primero = origen.Arrendatarios.FirstOrDefault();
        var iban = primero is null ? null : await _bd.EjecutarAsync(s =>
            s.EscalarAsync("SELECT TOP 1 IBAN FROM Clientes WHERE IdTercero = ? AND IBAN IS NOT NULL ORDER BY Activo, IdCliente", primero.IdTercero)) as string;
        var c = new ContratoAlquiler
        {
            IdSociedad = origen.IdSociedad,
            IdTipoContrato = tipoBaja.Id,
            IdActivo = origen.IdActivo,
            LugarFirma = origen.LugarFirma,
            FechaFirma = hoy,
            Juzgado = origen.Juzgado,
            CrearProgramada = false,
            Personas = [.. origen.Arrendatarios],
            Baja = new DatosBaja
            {
                IdContratoOrigen = origen.Id,
                FechaEfecto = new DateTime(hoy.Year, hoy.Month, 1).AddMonths(1),
                ImporteFianza = origen.Fianza + origen.Garantia,
                IbanDevolucion = FormatoIban(iban),
            },
        };
        return Resultado<ContratoAlquiler>.Correcto(c);
    }

    /// <summary>Lo que impide guardar los datos de una baja (lo que solo falta para el documento sale en «Faltan»).</summary>
    public static IReadOnlyList<Error> ValidarBaja(ContratoAlquiler c, DatosBaja b)
    {
        var r = new List<Error>();
        Error E(string codigo, string mensaje, string accion) => new(codigo, mensaje, c.Rotulo, null, accion);
        if (b.ImporteFianza is < 0) r.Add(E("Bajas.FianzaNegativa", "La fianza depositada no puede ser negativa.", "Escríbela en positivo, o déjala a 0 si no había fianza."));
        if (b.ImporteRetenido is < 0) r.Add(E("Bajas.RetenidoNegativo", "El importe que se descuenta de la fianza no puede ser negativo.", "Escríbelo en positivo, o déjalo vacío si se devuelve entera."));
        if (b.DestinoFianza == DestinosFianza.Devolucion && b.ImporteRetenido is decimal ret && ret > (b.ImporteFianza ?? 0m))
            r.Add(E("Bajas.RetenidoMayor", $"Se descuentan {TextosContrato.Cifra(ret)} € de una fianza de {TextosContrato.Cifra(b.ImporteFianza ?? 0m)} €: no se puede descontar más que la fianza.",
                "Baja el descuento, o elige «El arrendador se queda la fianza» si no se devuelve nada."));
        if (b.ImportePendiente is < 0) r.Add(E("Bajas.PendienteNegativo", "El importe pendiente del arrendatario no puede ser negativo.", "Escríbelo en positivo, o déjalo vacío si no debe nada."));
        if (b.DiasDevolucion is < 0 or > 365) r.Add(E("Bajas.Plazo", $"El plazo para devolver la fianza va de 0 a 365 días y es {b.DiasDevolucion}.", "Corrígelo en Datos › Fianza (lo habitual son 30)."));
        if (b.DestinoFianza is not (DestinosFianza.Devolucion or DestinosFianza.Retencion or DestinosFianza.Traspaso))
            r.Add(E("Bajas.Destino", "Falta el destino de la fianza.", "Elige en Datos › Fianza si se devuelve, se la queda el arrendador o pasa al contrato nuevo."));
        foreach (var (v, n, max) in new[] { (b.MotivoTexto, "La causa de la baja", 255), (b.ConceptoPendiente, "El concepto del importe pendiente", 255), (b.MotivoRetencion, "El motivo del descuento", 255), (b.IbanDevolucion, "La cuenta de la devolución", 40) })
            if (v?.Trim().Length > max) r.Add(E("Bajas.Largo", $"{n} no puede pasar de {max} caracteres.", "Acórtalo."));
        return r;
    }

    private async Task<Error?> ImpideGuardarBajaAsync(ContratoAlquiler c)
    {
        var b = c.Baja!;
        if (!c.EsNuevo && await _bd.EjecutarAsync(s => s.EscalarAsync("SELECT FechaConfirmacion FROM ContratosAlquilerBajas WHERE IdContratoAlquiler = ?", c.Id)) is DateTime)
            return new Error("Bajas.YaConfirmada", "No he guardado los cambios porque esta baja ya está confirmada.", c.Rotulo,
                "Al confirmarla se cerró la factura programada con estos datos.", "Si hay que cambiarla, usa antes «Deshacer la baja», cámbiala y vuelve a confirmarla.");
        var origen = await CargarAsync(b.IdContratoOrigen);
        if (origen is null)
            return new Error("Bajas.SinContrato", "No he guardado la baja porque el contrato que termina ya no existe.", c.Rotulo, "Otro operador lo ha eliminado.", "Cierra la ficha y actualiza el listado.");
        if (b.FechaEfecto is { } f && origen.FechaInicio is { } ini && f.Date < ini.Date)
            return new Error("Bajas.AntesDelInicio", $"La baja ({f:dd/MM/yyyy}) no puede ser anterior al inicio del contrato {origen.Rotulo} ({ini:dd/MM/yyyy}).", c.Rotulo, null,
                "Corrige la fecha de la baja en Datos › Baja.");
        if (c.EsNuevo && await AcuerdoDeBajaAsync(origen.Id) is int otro)
            return new Error("Bajas.YaTieneAcuerdo", $"El contrato {origen.Rotulo} ya tiene un acuerdo de baja ({ContratoAlquiler.RotuloDe(otro)}).", c.Rotulo,
                "Otro operador lo ha creado mientras preparabas este.", "Cierra esta ficha sin guardar y abre ese acuerdo desde «Dar de baja…».");
        return null;
    }

    private async Task<Error?> ImpideEliminarAsync(int id)
    {
        var rotulo = ContratoAlquiler.RotuloDe(id);
        if (await _bd.EjecutarAsync(s => s.EscalarAsync("SELECT FechaConfirmacion FROM ContratosAlquilerBajas WHERE IdContratoAlquiler = ?", id)) is DateTime)
            return new Error("Bajas.EliminarConfirmada", $"No he eliminado {rotulo} porque es una baja confirmada.", rotulo,
                "Su contrato está de baja y su factura programada cerrada por este acuerdo.", "Usa antes «Deshacer la baja» y elimínalo después.");
        if (await AcuerdoDeBajaAsync(id) is int acuerdo)
            return new Error("Bajas.EliminarConAcuerdo", $"No he eliminado {rotulo} porque tiene un acuerdo de baja ({ContratoAlquiler.RotuloDe(acuerdo)}).", rotulo,
                "El acuerdo de baja se quedaría sin su contrato.", $"Elimina antes el acuerdo {ContratoAlquiler.RotuloDe(acuerdo)} (si está confirmado, deshaz la baja primero).");
        return null;
    }

    /// <summary>Facturas de la programada cuyo vencimiento es del mes de la baja en adelante cuando ya no tocaba facturarlo: solo se enseñan.</summary>
    private Task<IReadOnlyList<string>> FacturasPosterioresAsync(int idProgramada, DateTime desde) => _bd.EjecutarAsync<IReadOnlyList<string>>(async s =>
        (await s.ConsultarAsync(
            "SELECT IdFactura, NumeroFactura, FechaProgramadaOrigen FROM Facturas WHERE IdFacturaProgramada = ? AND FechaProgramadaOrigen >= ? ORDER BY FechaProgramadaOrigen",
            f => $"{(string.IsNullOrWhiteSpace(f.Texto("NumeroFactura")) ? $"el borrador {f.Entero("IdFactura")}" : f.Texto("NumeroFactura")!.Trim())} (vencimiento del {f.FechaNula("FechaProgramadaOrigen"):dd/MM/yyyy})",
            idProgramada, desde.Date)).ToList());

    /// <summary>
    /// Confirma la baja, ya firmada (propietario 2026-12-23, Q1): pone fecha final a la factura programada del contrato (la de efecto si la baja
    /// cae a mitad de mes, y así la del día 1 de ese mes es la última; el día anterior si es el día 1, y la de ese mes ya no se genera), pasa el
    /// contrato a «De baja» y, si hay fianza que devolver, crea la tarea «Devolver la fianza». Si el mes de la baja está sin facturar y se eligió
    /// prorratearlo, genera en borrador esa última factura por los días anteriores a la baja. Las facturas ya emitidas no se tocan: las
    /// posteriores a la baja solo se enseñan.
    /// </summary>
    public async Task<Resultado<BajaHecha>> ConfirmarBajaAsync(int idAcuerdo, Actor actor, ContextoSociedadEjercicio contexto)
    {
        var rotulo = ContratoAlquiler.RotuloDe(idAcuerdo);
        Resultado<BajaHecha> Fallo(string codigo, string mensaje, string? causa, string accion) => Resultado<BajaHecha>.Fallo(new Error(codigo, mensaje, rotulo, causa, accion));
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return Resultado<BajaHecha>.Fallo(SinPermisoBaja(rotulo));
        var acuerdo = await CargarAsync(idAcuerdo);
        if (acuerdo?.Baja is not { } b) return Fallo("Bajas.NoExiste", "El acuerdo de baja ya no existe.", "Otro operador lo ha eliminado.", "Actualiza el listado.");
        if (b.Confirmada) return Fallo("Bajas.YaConfirmada", $"Esta baja ya se confirmó el {b.FechaConfirmacion:dd/MM/yyyy}.", null, "No hace falta hacer nada; si hay que cambiarla, usa «Deshacer la baja».");
        if (b.FechaEfecto is not { } efecto)
            return Fallo("Bajas.SinFecha", "No puedo confirmar la baja porque le falta la fecha de efecto.", "De ella sale hasta cuándo se factura.", "Escríbela en Datos › Baja, guarda y vuelve a confirmar.");
        efecto = efecto.Date;
        if (acuerdo.FechaGeneracion is null)
            return Fallo("Bajas.SinDocumento", "No puedo confirmar la baja porque todavía no se ha generado el acuerdo.", "La baja se confirma cuando el cliente ha firmado el acuerdo.",
                "Genera el acuerdo (PDF o Word), envíalo a firmar y confirma la baja cuando esté firmado.");
        var origen = await CargarAsync(b.IdContratoOrigen);
        if (origen is null) return Fallo("Bajas.SinContrato", "No puedo confirmar la baja porque el contrato que termina ya no existe.", "Otro operador lo ha eliminado.", "Actualiza el listado.");
        if (origen.EstaDeBaja) return Fallo("Bajas.ContratoYaDeBaja", $"El contrato {origen.Rotulo} ya está de baja desde el {origen.FechaBaja:dd/MM/yyyy}.", null, "No hace falta hacer nada.");

        var hechos = new List<string> { $"El contrato {origen.Rotulo} queda de baja desde el {efecto:dd/MM/yyyy}." };
        DateTime? finAnterior = null;
        var pausada = false;
        var p = origen.IdFacturaProgramada is int idp ? await _programadas.ObtenerAsync(idp) : null;
        if (p is null)
            hechos.Add("No tiene factura programada: no hay nada que cerrar.");
        else
        {
            var mes = new DateTime(efecto.Year, efecto.Month, 1);
            var prorratear = b.UltimoMes == UltimoMesBaja.Prorrata && b.AMitadDeMes;
            var proxima = p.ProximaCalculada;
            if (prorratear && proxima is { } px && px <= efecto)
            {
                // El mes de la baja está sin facturar: su factura sale prorrateada y en borrador.
                if (p.Periodicidad != Periodicidad.Mensual)
                    return Fallo("Bajas.ProrrataNoMensual", $"No puedo prorratear el último mes porque la programada {p.Rotulo} no es mensual ({p.Periodicidad.Texto.ToLowerInvariant()}).",
                        "La prorrata por días solo se calcula sobre una cuota mensual.", "Elige «Mes completo» en Datos › Baja y ajusta la última factura a mano, o cambia la programada.");
                if (px < mes)
                    return Fallo("Bajas.CuotasAtrasadas", $"No puedo prorratear el último mes porque la programada {p.Rotulo} tiene sin generar el vencimiento del {px:dd/MM/yyyy}, anterior al mes de la baja.",
                        "La última cuota tiene que ser la del mes de la baja.", "Genera antes las facturas pendientes en Facturación › Facturas programadas y vuelve a confirmar la baja.");
                if (!p.Activa)
                    return Fallo("Bajas.ProgramadaPausada", $"No puedo generar la última cuota porque la programada {p.Rotulo} está pausada.", null,
                        "Reanúdala en Facturación › Facturas programadas y vuelve a confirmar, o elige «Mes completo» y haz la última factura a mano.");
                var diasMes = DateTime.DaysInMonth(efecto.Year, efecto.Month);
                var cuota = new UltimaCuota(efecto.AddDays(-1), b.DiasUltimoMes, diasMes, $"Última cuota: {b.DiasUltimoMes} de {diasMes} días ({origen.Rotulo})");
                var lote = await _programadas.GenerarUltimaCuotaAsync(contexto, efecto, p.IdFacturaProgramada, cuota, actor);
                var problema = !lote.EsCorrecto ? string.Join(" ", lote.Errores.Select(e => e.TextoOperador()))
                    : lote.Valor.Facturas.Count == 0 ? string.Join(" ", lote.Valor.Incidencias) : null;
                if (problema is not null)
                    return Fallo("Bajas.UltimaCuota", $"No he confirmado la baja porque no he podido generar la última cuota de {p.Rotulo}.", problema,
                        "Corrige lo que dice la causa y vuelve a confirmar, o elige «Mes completo» en Datos › Baja y haz la última factura a mano.");
                hechos.Add($"He generado en borrador la última factura ({lote.Valor.Facturas[0].Rotulo}): {b.DiasUltimoMes} de {diasMes} días, del {mes:dd/MM/yyyy} al {cuota.Hasta:dd/MM/yyyy}. Revísala y valídala en Ventas › Facturas.");
                p = (await _programadas.ObtenerAsync(p.IdFacturaProgramada))!;
            }
            else if (prorratear)
                hechos.Add($"El mes de la baja ya estaba facturado: no genero ninguna factura ni modifico la emitida.");

            // Fecha final: nunca alarga una programada que ya terminaba antes.
            var fin = b.FechaFinProgramada!.Value;
            finAnterior = p.FechaFin;
            if (p.FechaFin is not { } yaTermina || yaTermina.Date > fin)
            {
                p.FechaFin = fin;
                var g = await _programadas.GuardarAsync(p, actor, $"Fecha final por la baja del contrato {origen.Rotulo} ({rotulo})");
                if (!g.Guardada)
                {
                    // La baja es anterior a su primera factura (o la programada está incompleta): no admite esa fecha final; se pausa.
                    var motivos = string.Join(" ", g.Incidencias.Select(i => i.Mensaje).Distinct());
                    var q = (await _programadas.ObtenerAsync(p.IdFacturaProgramada))!;
                    q.Activa = false;
                    var g2 = await _programadas.GuardarAsync(q, actor, $"Pausada por la baja del contrato {origen.Rotulo} ({rotulo})");
                    if (!g2.Guardada)
                        return Fallo("Bajas.ProgramadaNoCerrada", $"No he confirmado la baja porque no he podido cerrar la programada {p.Rotulo}.",
                            motivos + " " + string.Join(" ", g2.Incidencias.Select(i => i.Mensaje).Distinct()), "Ábrela en Facturación › Facturas programadas, corrígela y vuelve a confirmar la baja.");
                    pausada = true;
                    hechos.Add($"La programada {p.Rotulo} queda pausada, porque no admite la fecha final del {fin:dd/MM/yyyy}: {motivos}");
                }
                else
                {
                    var q = g.Programada!;
                    hechos.Add(q.Finalizada
                        ? $"La programada {p.Rotulo} queda finalizada: ya no generará más facturas."
                        : $"La programada {p.Rotulo} termina el {fin:dd/MM/yyyy}: le queda por generar hasta la del {UltimaEmision(q):dd/MM/yyyy}, que será la última.");
                }
            }
            else hechos.Add($"La programada {p.Rotulo} ya terminaba el {yaTermina:dd/MM/yyyy}: no la cambio.");

            var posteriores = await FacturasPosterioresAsync(p.IdFacturaProgramada, efecto.Day == 1 ? efecto : mes.AddMonths(1));
            if (posteriores.Count > 0)
                hechos.Add($"Ojo: ya hay {(posteriores.Count == 1 ? "una factura generada" : $"{posteriores.Count} facturas generadas")} de después de la baja, que no modifico: {string.Join(", ", posteriores)}. Si no procede, rectifícala desde Ventas › Facturas.");
        }

        // Fianza: solo se anota su destino (el asiento es del seguimiento de fianzas); si hay que devolver, una tarea lo recuerda.
        int? idTarea = null;
        switch (b.DestinoFianza)
        {
            case DestinosFianza.Devolucion when b.ADevolver > 0:
                var vence = efecto.AddDays(b.DiasDevolucion ?? 30);
                var t = await new ServicioTareas(_bd, actor.Nombre, _reloj).GuardarAsync(new Tarea
                {
                    IdSociedad = origen.IdSociedad,
                    Titulo = $"Devolver la fianza de {origen.Rotulo}",
                    Notas = $"{TextosContrato.Cifra(b.ADevolver)} €" + (string.IsNullOrWhiteSpace(b.IbanDevolucion) ? "" : $" a la cuenta {b.IbanDevolucion!.Trim()}") +
                            (b.Retenido > 0 ? $" (fianza de {TextosContrato.Cifra(b.ImporteFianza ?? 0m)} € menos {TextosContrato.Cifra(b.Retenido)} € retenidos)" : "") +
                            $". Baja del {efecto:dd/MM/yyyy}, acuerdo {rotulo}.",
                    Vencimiento = vence,
                    DiasAviso = 7,
                    Vinculo = new VinculoTarea(TipoVinculoTarea.Contrato, origen.Id, origen.Rotulo),
                });
                if (t.EsCorrecto && t.Valor.Creadas.FirstOrDefault() is { } creada)
                {
                    idTarea = creada.Id;
                    hechos.Add($"Fianza: hay que devolver {TextosContrato.Cifra(b.ADevolver)} €{(b.Retenido > 0 ? $" (se retienen {TextosContrato.Cifra(b.Retenido)} €)" : "")}. He creado la tarea «{creada.Titulo}» para el {vence:dd/MM/yyyy}.");
                }
                else
                    hechos.Add($"Fianza: hay que devolver {TextosContrato.Cifra(b.ADevolver)} € antes del {vence:dd/MM/yyyy}. No he podido crear la tarea que lo recuerda ({string.Join(" ", t.Errores.Select(e => e.Mensaje))}): créala en Tareas.");
                break;
            case DestinosFianza.Devolucion:
                hechos.Add("Fianza: no hay nada que devolver.");
                break;
            case DestinosFianza.Retencion:
                hechos.Add($"Fianza: el arrendador se queda los {TextosContrato.Cifra(b.Retenido)} €; no hay nada que devolver.");
                break;
            default:
                hechos.Add($"Fianza: los {TextosContrato.Cifra(b.ADevolver)} € pasan al contrato nuevo; no hay nada que devolver.");
                break;
        }

        var mensaje = string.Join(Environment.NewLine, hechos);
        var ahora = _reloj.Ahora;
        try
        {
            await _bd.EnTransaccionAsync(async s =>
            {
                await s.EjecutarAsync(
                    "UPDATE ContratosAlquilerBajas SET FechaConfirmacion = ?, OperadorConfirmacion = ?, ProgramadaFechaFinAnterior = ?, ProgramadaPausadaPorBaja = ?, EstadoOrigenAnterior = ?, " +
                    "IdTareaFianza = ?, ResultadoConfirmacion = ? WHERE IdContratoAlquiler = ?",
                    ahora, actor.Nombre, finAnterior, pausada, origen.Estado, idTarea, mensaje, idAcuerdo);
                await s.EjecutarAsync("UPDATE ContratosAlquiler SET Estado = ?, FechaBaja = ?, FechaModificacion = ?, OperadorModificacion = ?, Version = Version + 1 WHERE IdContratoAlquiler = ?",
                    EstadosContrato.Baja, efecto, ahora, actor.Nombre, origen.Id);
                await s.EjecutarAsync("UPDATE ContratosAlquiler SET FechaModificacion = ?, OperadorModificacion = ?, Version = Version + 1 WHERE IdContratoAlquiler = ?", ahora, actor.Nombre, idAcuerdo);
                return 0;
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<BajaHecha>.Fallo(ex.Error);
        }
        return Resultado<BajaHecha>.Correcto(new BajaHecha((await CargarAsync(idAcuerdo))!, mensaje));
    }

    /// <summary>La última emisión que le queda a una programada con fecha final.</summary>
    private static DateTime? UltimaEmision(FacturaProgramada p)
    {
        DateTime? r = null;
        for (var i = p.FacturasGeneradas; i < p.FacturasGeneradas + 600 && p.ExisteVencimiento(i); i++) r = p.Emision(i);
        return r;
    }

    /// <summary>
    /// Deshace una baja confirmada: la programada recupera la fecha final que tenía (o se reanuda, si la baja la pausó) y el contrato vuelve a su
    /// estado anterior. La última cuota prorrateada y la tarea de la fianza, si se crearon, se quedan: se eliminan desde sus pantallas.
    /// </summary>
    public async Task<Resultado<BajaHecha>> DeshacerBajaAsync(int idAcuerdo, Actor actor)
    {
        var rotulo = ContratoAlquiler.RotuloDe(idAcuerdo);
        Resultado<BajaHecha> Fallo(string codigo, string mensaje, string? causa, string accion) => Resultado<BajaHecha>.Fallo(new Error(codigo, mensaje, rotulo, causa, accion));
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return Resultado<BajaHecha>.Fallo(SinPermisoBaja(rotulo));
        var acuerdo = await CargarAsync(idAcuerdo);
        if (acuerdo?.Baja is not { } b) return Fallo("Bajas.NoExiste", "El acuerdo de baja ya no existe.", "Otro operador lo ha eliminado.", "Actualiza el listado.");
        if (!b.Confirmada) return Fallo("Bajas.NoConfirmada", "Esta baja no está confirmada: no hay nada que deshacer.", null, "Si no la quieres, elimina el acuerdo desde el listado.");
        var origen = await CargarAsync(b.IdContratoOrigen);

        var hechos = new List<string>();
        if (origen?.IdFacturaProgramada is int idp && await _programadas.ObtenerAsync(idp) is { } p)
        {
            if (b.ProgramadaPausadaPorBaja) p.Activa = true;
            else p.FechaFin = b.ProgramadaFechaFinAnterior;
            var g = await _programadas.GuardarAsync(p, actor, $"Se deshace la baja del contrato {origen.Rotulo} ({rotulo})");
            if (!g.Guardada)
                return Fallo("Bajas.ProgramadaNoRestaurada", $"No he deshecho la baja porque no he podido devolver la programada {p.Rotulo} a como estaba.",
                    string.Join(" ", g.Incidencias.Select(i => i.Mensaje).Distinct()), "Ábrela en Facturación › Facturas programadas, corrígela y vuelve a deshacer la baja.");
            hechos.Add(b.ProgramadaPausadaPorBaja ? $"La programada {p.Rotulo} vuelve a estar activa."
                : b.ProgramadaFechaFinAnterior is { } fa ? $"La programada {p.Rotulo} vuelve a terminar el {fa:dd/MM/yyyy}." : $"La programada {p.Rotulo} vuelve a no tener fecha final.");
        }
        var ahora = _reloj.Ahora;
        try
        {
            await _bd.EnTransaccionAsync(async s =>
            {
                await s.EjecutarAsync(
                    "UPDATE ContratosAlquilerBajas SET FechaConfirmacion = NULL, OperadorConfirmacion = NULL, ProgramadaFechaFinAnterior = NULL, ProgramadaPausadaPorBaja = False, " +
                    "EstadoOrigenAnterior = NULL, IdTareaFianza = NULL, ResultadoConfirmacion = NULL WHERE IdContratoAlquiler = ?", idAcuerdo);
                if (origen is not null)
                    await s.EjecutarAsync("UPDATE ContratosAlquiler SET Estado = ?, FechaBaja = NULL, FechaModificacion = ?, OperadorModificacion = ?, Version = Version + 1 WHERE IdContratoAlquiler = ?",
                        b.EstadoOrigenAnterior ?? EstadosContrato.Generado, ahora, actor.Nombre, origen.Id);
                await s.EjecutarAsync("UPDATE ContratosAlquiler SET FechaModificacion = ?, OperadorModificacion = ?, Version = Version + 1 WHERE IdContratoAlquiler = ?", ahora, actor.Nombre, idAcuerdo);
                return 0;
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<BajaHecha>.Fallo(ex.Error);
        }
        if (origen is not null) hechos.Insert(0, $"El contrato {origen.Rotulo} vuelve a estar vigente.");
        if (b.IdTareaFianza is not null) hechos.Add("La tarea «Devolver la fianza» sigue en Tareas: elimínala allí si ya no procede.");
        if (b.ResultadoConfirmacion?.Contains("última factura", StringComparison.OrdinalIgnoreCase) == true)
            hechos.Add("La última cuota prorrateada que se generó sigue en Ventas › Facturas: elimínala allí si sigue en borrador y ya no procede.");
        return Resultado<BajaHecha>.Correcto(new BajaHecha((await CargarAsync(idAcuerdo))!, string.Join(Environment.NewLine, hechos)));
    }
}
