using ProConta.Correo;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Avisos;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Contactos;

namespace ProConta.Facturacion.RemesasSepa;

/// <summary>
/// Aviso de un recibo devuelto al cliente (integraciones/whatsapp E4b, propietario 2026-12-27 17:31), por el canal de su ficha: el tercero, si va
/// por WhatsApp, y los valores de la plantilla aviso_recibo_devuelto en orden: nombre, factura, importe, IBAN completo de la cuenta de la remesa
/// (para la transferencia) y empresa.
/// </summary>
public sealed record AvisoDevolucion(int IdRecibo, string Rotulo, CanalAvisoCliente Canal, IReadOnlyList<string> Valores);

public sealed partial class ServicioRemesasSepa
{
    /// <summary>Origen del aviso en el correo y el WhatsApp enviados (TipoOrigen), con el recibo como IdOrigen.</summary>
    public const string OrigenAvisoDevolucion = "ReciboDevuelto";

    /// <summary>Plantilla de WhatsApp del aviso (integraciones/whatsapp E4b).</summary>
    public const string PlantillaAvisoDevolucion = "aviso_recibo_devuelto";

    /// <summary>
    /// Los avisos de los recibos devueltos dados: el canal de su cliente y los valores. Los que no se pueden avisar (sin ficha de tercero o sin el
    /// IBAN de la cuenta de la remesa) van en los errores, y los demás se devuelven igual.
    /// </summary>
    public Task<(IReadOnlyList<AvisoDevolucion> Avisos, IReadOnlyList<Error> Errores)> AvisosDevolucionAsync(string idSociedad, IReadOnlyCollection<int> idsRecibos) =>
        bd.EjecutarAsync(async s =>
        {
            var todos = await RecibosEmitidosAsync(s, idSociedad);
            var cuentas = (await CuentasAsync(s, idSociedad, todas: true)).ToDictionary(c => c.Id);
            var empresa = (await s.EscalarAsync("SELECT Nombre FROM Sociedades WHERE IdSociedad = ?", idSociedad) as string ?? "").Trim();
            var avisos = new List<AvisoDevolucion>();
            var errores = new List<Error>();
            foreach (var r in todos.Where(r => idsRecibos.Contains(r.Id)))
            {
                var rotulo = r.Texto;
                if (r.Estado != EstadosRemesaSepa.ReciboDevuelto)
                {
                    errores.Add(new Error("Remesas.NoDevuelto", $"{rotulo}: el recibo no está devuelto.", rotulo, null, "Solo se avisan los recibos devueltos."));
                    continue;
                }
                var canal = r.IdTercero > 0 ? await CanalesAvisoClientes.DeTerceroAsync(s, r.IdTercero) : null;
                if (canal is null)
                {
                    errores.Add(new Error("Remesas.SinTercero", $"{rotulo}: el cliente no tiene ficha de tercero.", rotulo,
                        "El aviso va al email o al móvil de la ficha del tercero.", "Abre la factura y elige un cliente con ficha de tercero."));
                    continue;
                }
                var idCuenta = await s.ConsultarPrimeroAsync("SELECT IdCuentaBancaria FROM RemesasSEPA WHERE IdRemesaSEPA = ?", f => f.EnteroNulo("IdCuentaBancaria"), r.IdRemesa);
                var iban = idCuenta is int ic && cuentas.TryGetValue(ic, out var cuenta) ? cuenta.Iban : null;
                if (string.IsNullOrWhiteSpace(iban))
                {
                    errores.Add(new Error("Remesas.CuentaSinIban", $"{rotulo}: la cuenta de cobro de la remesa {r.Remesa} no tiene IBAN.", rotulo,
                        "El aviso le da al cliente el IBAN de esa cuenta para que pueda pagar por transferencia.", "Escribe el IBAN en la ficha de la cuenta bancaria (Bancos) y repite el aviso."));
                    continue;
                }
                avisos.Add(new AvisoDevolucion(r.Id, rotulo, canal, [canal.Nombre, r.Factura, Euros(r.Importe), Ibanes.Agrupar(iban) ?? iban, empresa]));
            }
            return ((IReadOnlyList<AvisoDevolucion>)avisos, (IReadOnlyList<Error>)errores);
        });

    /// <summary>Asunto y texto del correo del aviso (el equivalente a la plantilla de WhatsApp, con los mismos valores).</summary>
    public static (string Asunto, string Texto) TextosAvisoDevolucion(IReadOnlyList<string> v) =>
        ($"Recibo devuelto de la factura {v[1]}",
         $"Buenos días, {v[0]}:\n\nPara informarte que nos ha llegado devuelto el recibo de la factura {v[1]} por importe de {v[2]}. " +
         $"Por favor, confírmame si quieres que volvamos a pasar el recibo o si prefieres hacer una transferencia a {v[3]}.\n\nUn cordial saludo,\n{v[4]}");

    /// <summary>El correo del aviso, a los emails del tercero marcados para facturas.</summary>
    public async Task<Resultado<MensajeNuevo>> PrepararCorreoDevolucionAsync(int idSociedadEjercicio, AvisoDevolucion a)
    {
        var tercero = await new ProConta.Terceros.RepositorioTercerosAccess(bd).ObtenerAsync(a.Canal.IdTercero);
        var d = ResolutorDestinatarios.Resolver(tercero?.DatosContacto ?? [], FinalidadEnvio.Facturas, a.Rotulo);
        if (d.Emails.Count == 0)
            return Resultado<MensajeNuevo>.Fallo(d.Incidencia ?? new Error("Contactos.SinEmail", $"{a.Rotulo}: el cliente no tiene email.", a.Rotulo, "No hay a quién enviar el aviso.",
                "Añade un email en la ficha del cliente marcado para el envío de facturas, o cambia «Avisos por» a WhatsApp."));
        var (asunto, texto) = TextosAvisoDevolucion(a.Valores);
        return Resultado<MensajeNuevo>.Correcto(new MensajeNuevo
        {
            IdSociedadEjercicio = idSociedadEjercicio,
            TipoCorreo = TiposCorreo.Otro,
            TipoOrigen = OrigenAvisoDevolucion,
            IdOrigen = a.IdRecibo,
            ReferenciaOrigen = $"Recibo devuelto · {a.Rotulo}",
            Destinatarios = d.Emails.Select(e => new Destinatario(TipoDestinatario.Para, e, a.Canal.Nombre)).ToList(),
            Asunto = asunto,
            CuerpoHtml = ServicioPlantillasCorreo.HtmlDeTexto(texto),
            CuerpoTexto = texto,
        });
    }

    /// <summary>
    /// El último aviso de cada recibo devuelto (correo aceptado por el servidor o WhatsApp no fallido): «Correo 27/12/2026» o «WhatsApp 27/12/2026».
    /// </summary>
    private static async Task<IReadOnlyDictionary<int, string>> AvisosDevueltosAsync(ISesionDatos s, string idSociedad)
    {
        var r = new Dictionary<int, (DateTime Fecha, string Texto)>();
        void Anotar(int id, DateTime fecha, string canal)
        {
            if (!r.TryGetValue(id, out var x) || fecha > x.Fecha) r[id] = (fecha, $"{canal} {fecha:dd/MM/yyyy}");
        }
        foreach (var c in await s.ConsultarAsync("SELECT IdOrigen, FechaCreacion FROM MensajesCorreo WHERE TipoOrigen = ? AND Estado IN (?, ?)",
                     f => (Id: f.EnteroNulo("IdOrigen") ?? 0, Fecha: f.Fecha("FechaCreacion")), OrigenAvisoDevolucion, nameof(EstadoMensaje.Aceptado), nameof(EstadoMensaje.AceptadoEnParte)))
            Anotar(c.Id, c.Fecha, "Correo");
        foreach (var w in await s.ConsultarAsync("SELECT IdOrigen, FechaMensaje FROM MensajesWhatsApp WHERE IdSociedad = ? AND TipoOrigen = ? AND Estado <> 'Fallido'",
                     f => (Id: f.EnteroNulo("IdOrigen") ?? 0, Fecha: f.Fecha("FechaMensaje")), idSociedad, OrigenAvisoDevolucion))
            Anotar(w.Id, w.Fecha, "WhatsApp");
        return r.ToDictionary(x => x.Key, x => x.Value.Texto);
    }
}
