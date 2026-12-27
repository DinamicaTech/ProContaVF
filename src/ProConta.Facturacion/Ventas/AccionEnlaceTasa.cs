using System.Globalization;
using ProConta.Automatizaciones;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Facturacion.Conceptos;
using ProConta.Facturacion.Facturas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.Sociedades;
using ProConta.Seguridad.Permisos;
using ProConta.Terceros.Roles;
using ProConta.Terceros;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// Automatización «Enviar el enlace de la tasa a los huéspedes» (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped, entrega 3;
/// propietario 2026-12-23 19:25, respuestas 1A–4A): cada día, a partir de las 10:00, importa antes las reservas de Avaibook por el API y envía
/// por su API de mensajes el enlace de cobro de la tasa a las reservas a las que les toca (<see cref="ServicioWebHuespedes.TocaEnviar"/>).
/// Empieza en «Preparar y avisar»: deja la lista preparada y el operador la envía desde el historial. Cada reserva lo recibe una sola vez,
/// porque el envío apunta la fecha en la venta y la acción no vuelve a elegir las ya enviadas ni las pagadas.
/// </summary>
public sealed class AccionEnlaceTasa : IAccionAutomatizada
{
    public const string CodigoAccion = "TASAWEB";

    private readonly ServicioWebHuespedes _web;
    private readonly Func<string, Actor, CancellationToken, Task<Resultado<ResultadoImportacionAvaibook>>>? _importar;

    /// <param name="importar">Importación de Avaibook por el API antes de elegir (null: no importa; las pruebas).</param>
    public AccionEnlaceTasa(ServicioWebHuespedes web, Func<string, Actor, CancellationToken, Task<Resultado<ResultadoImportacionAvaibook>>>? importar)
    {
        _web = web;
        _importar = importar;
    }

    /// <summary>
    /// La acción con todo lo que necesita, para el agente sin pantalla y la pantalla de Automatizaciones: los mismos servicios de ventas que el
    /// programa, sin control de permisos (trabaja como el operador «Agente», un proceso).
    /// </summary>
    /// <param name="whatsApp">Envío por WhatsApp a las reservas con móvil de WhatsApp, a la vez que por Avaibook (integraciones/whatsapp E5, 1A); null: solo Avaibook.</param>
    public static AccionEnlaceTasa Crear(Datos.Persistencia.IBaseDatos bd, HttpClient http, ProConta.Nucleo.Mensajeria.IEnvioWhatsAppReservas? whatsApp = null)
    {
        var cuentas = new CatalogoCuentasAccess(bd);
        var roles = new ServicioRoles(bd, cuentas);
        var sociedades = new ServicioSociedadesAccess(bd);
        var terceros = new RepositorioTercerosAccess(bd);
        var autorizador = AutorizadorTodo.Instancia;
        var facturas = new ServicioFacturas(bd, sociedades, terceros, roles, cuentas, new ContabilizadorVentas(bd, new MotorAsientosAccess(bd), cuentas, roles, sociedades), autorizador);
        var ventas = new ServicioVentas(bd, sociedades, facturas, new CatalogoConceptos(bd, cuentas), autorizador, terceros: terceros, roles: roles);
        var avaibook = new ClienteAvaibookHttp(http);
        var importador = new ImportadorAvaibook(bd, ventas, avaibook, autorizador);
        var web = new ServicioWebHuespedes(bd, avaibook, autorizador, acortador: new AcortadorEnlacesHttp(http)) { WhatsApp = whatsApp };
        // Tras reimportar, los códigos de Nuki se ponen al día como tras «Importar de Avaibook…» (integraciones/nuki): si Nuki falla, se reintenta en la siguiente.
        var nuki = new ServicioNuki(bd, new ClienteNukiHttp(http), avaibook, autorizador);
        return new AccionEnlaceTasa(web, async (sociedad, actor, c) =>
        {
            var r = await importador.ImportarAsync(sociedad, actor, cancelacion: c);
            return r.EsCorrecto ? Resultado<ResultadoImportacionAvaibook>.Correcto(await nuki.TrasImportarAsync(sociedad, r.Valor, c)) : r;
        });
    }

    public string Codigo => CodigoAccion;
    public string Nombre => "Enviar el enlace de la tasa a los huéspedes";
    public string Descripcion =>
        "Importa las reservas de Avaibook y envía por su chat el enlace de cobro de la tasa turística a las que les toca (desde «Días antes» de la entrada hasta la salida), una vez por reserva; si la reserva tiene móvil de WhatsApp, también por WhatsApp.";

    /// <summary>Envía mensajes a los huéspedes: siempre tiene «Preparar y avisar».</summary>
    public bool EmiteOEnvia(string? parametros) => true;

    /// <summary>Preparar y avisar, cada día a partir de las 10:00 (propietario 2026-12-23 19:25, 1A y 2A).</summary>
    public ConfiguracionAccion PorDefecto { get; } = new(NivelAutomatizacion.PrepararYAvisar, new Horario(TipoHorario.CadaDia, new TimeSpan(10, 0, 0)), true);

    /// <summary>
    /// Importa antes de Avaibook (4A; es lo único que cambia datos aquí, y es lo mismo que «Importar de Avaibook…») y cuenta las reservas a las
    /// que toca enviar. Si la importación falla, sigue con las reservas que ya hay; si además no hay ninguna, devuelve un pendiente sin
    /// reservas para que la ejecución acabe en fallo con el motivo.
    /// </summary>
    public async Task<Pendiente?> PendienteAsync(ContextoAccion c, CancellationToken cancelacion)
    {
        if (await _web.ConexionAsync(c.IdSociedad) is not { Activa: true }) return null;
        Error? fallo = null;
        if (_importar is not null)
        {
            var importacion = await _importar(c.IdSociedad, c.Actor, cancelacion);
            if (!importacion.EsCorrecto) fallo = importacion.Errores.FirstOrDefault();
        }
        var lista = await _web.PorEnviarAsync(c.IdSociedad, c.Ahora.Date);
        if (lista.Count == 0)
            return fallo is null ? null : new Pendiente("No se han podido importar las reservas de Avaibook", [fallo.Mensaje, fallo.Causa ?? "", fallo.AccionCorrectora ?? ""], 0);
        var detalle = lista.Select(x => Linea(x.Venta, x.Datos)).ToList();
        if (fallo is not null) detalle.Add($"Aviso: no se han podido importar las reservas de Avaibook ({fallo.Mensaje}); van las que ya estaban en el programa.");
        return new Pendiente(lista.Count == 1 ? "1 reserva" : $"{lista.Count} reservas", detalle, lista.Count);
    }

    public async Task<ResultadoAccion> PrepararAsync(ContextoAccion c, Pendiente pendiente, CancellationToken cancelacion)
    {
        if (pendiente.Cantidad == 0) return FalloImportacion(pendiente);
        var lista = await _web.PorEnviarAsync(c.IdSociedad, c.Ahora.Date);
        if (lista.Count == 0) return ResultadoAccion.Hecho("No queda ninguna reserva a la que enviar el enlace");
        var ids = string.Join(",", lista.Select(x => x.Venta.IdVentaPorFacturar.ToString(CultureInfo.InvariantCulture)));
        // El aviso enseña, por reserva, lo que recibirá el huésped (Ronald 2026-12-23 20:05): personas, importe y el mensaje con su enlace.
        var detalle = new List<string>();
        foreach (var (v, d) in lista)
        {
            cancelacion.ThrowIfCancellationRequested();
            var e = await _web.EnlaceAsync(v.IdVentaPorFacturar, cancelacion);
            detalle.Add(Ficha(v, d, e.EsCorrecto ? e.Valor.Mensaje : null,
                e.EsCorrecto ? e.Valor.AvisoCorto : e.Errores.FirstOrDefault()?.Mensaje));
        }
        detalle.AddRange(pendiente.Detalle.Where(d => d.StartsWith("Aviso:", StringComparison.Ordinal)));
        return ResultadoAccion.PreparadoParaRevisar(
            lista.Count == 1 ? "1 enlace de cobro de la tasa preparado, sin enviar" : $"{lista.Count} enlaces de cobro de la tasa preparados, sin enviar",
            ids, [.. detalle]);
    }

    /// <summary>
    /// Envía. Con lo preparado, solo a esas reservas y si les sigue tocando hoy (no enviadas, no pagadas, antes de la salida): lo que ha cambiado
    /// desde que se preparó se salta y se dice.
    /// </summary>
    public async Task<ResultadoAccion> EjecutarAsync(ContextoAccion c, Pendiente? pendiente, string? preparado, CancellationToken cancelacion)
    {
        if (preparado is null && pendiente is { Cantidad: 0 }) return FalloImportacion(pendiente);
        var lista = await _web.PorEnviarAsync(c.IdSociedad, c.Ahora.Date);
        var detalle = new List<string>();
        if (preparado is not null)
        {
            var pedidas = preparado.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(t => int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0).Where(n => n > 0).ToHashSet();
            var siguen = lista.Where(x => pedidas.Contains(x.Venta.IdVentaPorFacturar)).ToList();
            foreach (var id in pedidas.Where(id => siguen.All(x => x.Venta.IdVentaPorFacturar != id)))
                detalle.Add($"Venta {id}: no se envía (ya se envió o pagó, se anuló o ya pasó la salida).");
            lista = siguen;
        }
        var enviadas = 0;
        var fallidas = new List<string>();
        foreach (var (venta, datos) in lista)
        {
            cancelacion.ThrowIfCancellationRequested();
            var r = await _web.EnviarAsync(venta.IdVentaPorFacturar, c.Actor, cancelacion);
            if (r.EsCorrecto)
            {
                enviadas++;
                detalle.Add("Enviado: " + Linea(venta, datos) + (r.Valor.AvisoCorto is { } a ? $" (con el enlace largo: {a})" : "") +
                    (r.Valor.Canales is { } canales ? $". {canales}" : ""));
            }
            else
            {
                var e = r.Errores.FirstOrDefault();
                fallidas.Add($"{venta.Rotulo}: {e?.Mensaje}");
                detalle.Add($"No enviado: {Linea(venta, datos)}. {e?.Mensaje} {e?.AccionCorrectora}".TrimEnd());
            }
        }
        if (enviadas == 0 && fallidas.Count > 0)
            return ResultadoAccion.Fallido(new FalloAccion(
                fallidas.Count == 1 ? "No se ha podido enviar el enlace de la tasa." : $"No se ha podido enviar ninguno de los {fallidas.Count} enlaces de la tasa.",
                string.Join(" ", fallidas),
                "Revisa la conexión con Avaibook y la de la web de huéspedes en Parámetros y tablas › Integraciones. El agente lo reintenta en el siguiente latido."));
        var texto = enviadas switch
        {
            0 => "No había ningún enlace que enviar",
            1 => "1 enlace de cobro de la tasa enviado",
            _ => $"{enviadas} enlaces de cobro de la tasa enviados",
        };
        if (fallidas.Count > 0) texto += $"; {fallidas.Count} sin enviar";
        return new ResultadoAccion(texto, detalle);
    }

    private static ResultadoAccion FalloImportacion(Pendiente p) => ResultadoAccion.Fallido(new FalloAccion(
        p.Resumen + ".", p.Detalle.Count > 1 && p.Detalle[1].Length > 0 ? p.Detalle[1] : p.Detalle.FirstOrDefault() ?? "",
        p.Detalle.Count > 2 && p.Detalle[2].Length > 0 ? p.Detalle[2] : "Prueba «Importar de Avaibook…» en Ventas por facturar para ver el detalle."));

    /// <summary>«Venta 12 · CARRER CADIZ 3 · 22/12–01/01 · Denys»: lo que sale en el historial y en el correo.</summary>
    /// <summary>Una reserva en el aviso: la línea, personas, noches e importe, y el mensaje tal como se enviará (o por qué no se ha podido preparar).</summary>
    internal static string Ficha(VentaPorFacturar v, DatosEnlaceTasa d, string? mensaje, string? aviso)
    {
        var (noches, pagan, cuota, iva, total) = ServicioWebHuespedes.Importe(d);
        var personas = (d.Adultos == 1 ? "1 adulto" : $"{d.Adultos} adultos") + (d.Menores > 0 ? (d.Menores == 1 ? ", 1 menor (exento)" : $", {d.Menores} menores (exentos)") : "");
        var texto = new System.Text.StringBuilder(Linea(v, d));
        texto.Append('\n').Append($"{personas} · {(noches == 1 ? "1 noche" : $"{noches} noches")}{(pagan < noches ? $" (pagan {pagan})" : "")} · " +
            $"tasa {Euros(cuota)} € + IVA {d.TipoIva} % {Euros(iva)} € = {Euros(total)} €");
        if (aviso is not null) texto.Append('\n').Append("Aviso: ").Append(aviso);
        if (mensaje is not null) texto.Append('\n').Append("Mensaje que recibirá:").Append('\n').Append(mensaje.Trim());
        return texto.ToString();
    }

    private static string Euros(int centimos) => (centimos / 100m).ToString("N2", CultureInfo.GetCultureInfo("es-ES"));

    internal static string Linea(VentaPorFacturar v, DatosEnlaceTasa d) =>
        $"{v.Rotulo} · {d.Piso} · {d.Entrada:dd/MM}–{d.Salida:dd/MM}" + (string.IsNullOrWhiteSpace(v.Titular) ? "" : $" · {v.Titular.Trim()}");
}
