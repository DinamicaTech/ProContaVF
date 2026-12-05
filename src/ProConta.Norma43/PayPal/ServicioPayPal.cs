using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;

namespace ProConta.Norma43.PayPal;

/// <summary>Conexión con PayPal guardada de una sociedad (ConexionesPayPal), con el Secret descifrado.</summary>
/// <param name="MotivoSecreto">Por qué el Secret guardado no se puede usar; null si se puede.</param>
public sealed record ConexionPayPal(string? ClienteId, string? Secreto, string? MotivoSecreto, DateTime DescargarDesde, string? FormasPagoEmpresa);

/// <summary>Lo que ha pasado al guardar una descarga.</summary>
public sealed record ResumenGuardadoPayPal(int Nuevos, int Actualizados, int SinCambios);

/// <summary>Resultado de «Descargar PayPal…».</summary>
public sealed record ResultadoDescargaPayPal(DateTime Desde, DateTime Hasta, int Descargados, ResumenGuardadoPayPal Guardado)
{
    /// <summary>Resumen para el aviso y para «Última descarga» de la conexión, sin datos personales.</summary>
    public string Texto =>
        $"del {Desde:dd/MM/yyyy} al {Hasta:dd/MM/yyyy}: {Descargados} {(Descargados == 1 ? "movimiento" : "movimientos")}, " +
        $"{Guardado.Nuevos} {(Guardado.Nuevos == 1 ? "nuevo" : "nuevos")}, {Guardado.Actualizados} {(Guardado.Actualizados == 1 ? "actualizado" : "actualizados")}";
}

/// <summary>
/// Descarga de los movimientos de PayPal de una sociedad a MovimientosPayPal (norma43/integracion-con-paypal, entrega 1): lee la conexión de
/// Integraciones › «PayPal · Conexión», pide el token, busca desde la última fecha descargada (o la de la conexión) hasta ahora en tramos de
/// 31 días y guarda cada transacción una sola vez por sociedad: si ya estaba y ha cambiado (estado, importe…), la actualiza. No toca
/// extractos, imputaciones ni asientos.
/// </summary>
public sealed class ServicioPayPal(IBaseDatos bd, IClientePayPal cliente, Func<DateTime>? ahoraUtc = null)
{
    public const string TablaConexiones = "ConexionesPayPal";
    public const string TablaMovimientos = "MovimientosPayPal";

    /// <summary>Fecha desde la que se descarga si la conexión no dice otra (norma43/integracion-con-paypal 2026-12-05 09:10).</summary>
    public static readonly DateTime DesdePorDefecto = new(2026, 1, 1);

    /// <summary>Días que se vuelven a pedir antes del último movimiento guardado, para recoger los que cambian de estado (pendientes, retenciones).</summary>
    public const int DiasSolape = 3;

    private const string DondeSeCambia = "Parámetros y tablas › Integraciones › «PayPal · Conexión»";
    private readonly Func<DateTime> _ahoraUtc = ahoraUtc ?? (() => DateTime.UtcNow);

    public Task<ConexionPayPal?> ConexionAsync(string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync($"SELECT ClienteId, SecretoProtegido, DescargarDesde, FormasPagoEmpresa FROM {TablaConexiones} WHERE IdSociedad = ?", f =>
        {
            var protegido = f.Texto("SecretoProtegido");
            var secreto = SecretoProtegido.Desproteger(protegido);
            return new ConexionPayPal(f.Texto("ClienteId")?.Trim(), secreto,
                string.IsNullOrWhiteSpace(protegido) ? "no hay Secret guardado" : secreto is null ? "el Secret guardado no se puede descifrar en este equipo" : null,
                f.FechaNula("DescargarDesde") ?? DesdePorDefecto, f.Texto("FormasPagoEmpresa"));
        }, idSociedad));

    /// <summary>Token de acceso con las claves guardadas de la sociedad.</summary>
    public async Task<Resultado<string>> TokenAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        var c = await ConexionAsync(idSociedad);
        if (c?.ClienteId is null)
            return Resultado<string>.Fallo(new Error("PayPal.SinConexion", "Aún no hay claves de PayPal guardadas para esta sociedad.", null,
                "La descarga necesita el Client ID y el Secret de una app de PayPal con el permiso «Transaction search».",
                $"Escríbelos en {DondeSeCambia} (haz clic en la etiqueta «Client ID» para ver cómo conseguirlos), guarda y vuelve a intentarlo."));
        if (c.Secreto is null)
            return Resultado<string>.Fallo(new Error("PayPal.SecretoNoValido", $"No puedo usar las claves de PayPal: {c.MotivoSecreto}.", null,
                "El Secret se guarda cifrado para este equipo y usuario de Windows.", $"Escribe de nuevo el Secret en {DondeSeCambia} y guarda."));
        return await cliente.TokenAsync(c.ClienteId, c.Secreto, cancelacion);
    }

    /// <summary>«Probar la conexión»: pide el token y busca las últimas 24 horas, sin guardar nada.</summary>
    public async Task<Resultado<string>> ProbarAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        var token = await TokenAsync(idSociedad, cancelacion);
        if (!token.EsCorrecto) return Resultado<string>.Fallo(token.Errores);
        var hasta = _ahoraUtc();
        var r = await cliente.PaginaAsync(token.Valor, hasta.AddDays(-1), hasta, 1, cancelacion);
        if (!r.EsCorrecto) return Resultado<string>.Fallo(r.Errores);
        var n = r.Valor.Movimientos.Count;
        return Resultado<string>.Correcto($"Conexión correcta: PayPal acepta las claves y deja consultar los movimientos ({(n == 0 ? "ninguno" : n.ToString(CultureInfo.InvariantCulture))} en las últimas 24 horas; " +
            "PayPal tarda hasta 3 horas en mostrar los más recientes). No se ha guardado nada.");
    }

    /// <summary>Desde cuándo descargar: unos días antes del último movimiento guardado, sin pasar de la fecha de la conexión.</summary>
    public async Task<DateTime> DesdeAsync(string idSociedad, DateTime desdeConexion)
    {
        var ultimo = await bd.EjecutarAsync(async s => await s.EscalarAsync($"SELECT MAX(Fecha) FROM {TablaMovimientos} WHERE IdSociedad = ?", idSociedad));
        var desde = ultimo is DateTime u ? u.Date.AddDays(-DiasSolape) : desdeConexion.Date;
        return desde < desdeConexion.Date ? desdeConexion.Date : desde;
    }

    /// <summary>Descarga y guarda los movimientos nuevos o cambiados, y apunta la descarga en la conexión.</summary>
    public async Task<Resultado<ResultadoDescargaPayPal>> DescargarAsync(string idSociedad, Actor actor, CancellationToken cancelacion = default)
    {
        var c = await ConexionAsync(idSociedad);
        var token = await TokenAsync(idSociedad, cancelacion);
        if (!token.EsCorrecto) return Resultado<ResultadoDescargaPayPal>.Fallo(token.Errores);
        var desdeLocal = await DesdeAsync(idSociedad, c!.DescargarDesde);
        var hastaUtc = _ahoraUtc();
        var desdeUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(desdeLocal, DateTimeKind.Unspecified), LectorTransaccionesPayPal.ZonaMadrid);
        var r = await DescargadorPayPal.DescargarAsync(cliente, token.Valor, desdeUtc, hastaUtc, cancelacion);
        if (!r.EsCorrecto) return Resultado<ResultadoDescargaPayPal>.Fallo(r.Errores);
        var guardado = await GuardarAsync(idSociedad, r.Valor);
        var hastaLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(hastaUtc, DateTimeKind.Utc), LectorTransaccionesPayPal.ZonaMadrid);
        var resultado = new ResultadoDescargaPayPal(desdeLocal, hastaLocal, r.Valor.Count, guardado);
        await bd.EjecutarAsync(s => s.EjecutarAsync($"UPDATE {TablaConexiones} SET UltimaDescarga = ?, OperadorUltimaDescarga = ?, ResumenUltimaDescarga = ? WHERE IdSociedad = ?",
            hastaLocal, Recortar(actor.Nombre, 100), Recortar(resultado.Texto, 255), idSociedad));
        return Resultado<ResultadoDescargaPayPal>.Correcto(resultado);
    }

    /// <summary>
    /// Guarda los movimientos: los nuevos se insertan; los que ya estaban (misma sociedad e IdTransaccion) se actualizan solo si su JSON ha
    /// cambiado. Después pone el importe en euros a los de otra moneda que tengan la conversión de PayPal guardada.
    /// </summary>
    public async Task<ResumenGuardadoPayPal> GuardarAsync(string idSociedad, IReadOnlyList<MovimientoPayPal> movimientos)
    {
        var ahora = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(_ahoraUtc(), DateTimeKind.Utc), LectorTransaccionesPayPal.ZonaMadrid);
        ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerSecond));
        return await bd.EnTransaccionAsync(async s =>
        {
            int nuevos = 0, actualizados = 0, iguales = 0;
            foreach (var m in movimientos)
            {
                var previo = await s.ConsultarPrimeroAsync($"SELECT IdMovimientoPayPal, JsonBruto FROM {TablaMovimientos} WHERE IdSociedad = ? AND IdTransaccion = ?",
                    f => (Id: f.Entero("IdMovimientoPayPal"), Json: f.Texto("JsonBruto")), idSociedad, m.IdTransaccion);
                object?[] campos =
                [
                    m.Fecha, m.FechaActualizacion, m.Evento, m.Estado, m.Importe, m.Moneda, m.Comision, m.IdReferencia, m.TipoReferencia, m.ReferenciaBanco,
                    m.NumeroFactura, m.NombreContraparte, m.CorreoContraparte, m.TipoInstrumento, m.SubtipoInstrumento, m.Articulo, m.JsonBruto,
                ];
                if (previo.Id == 0)
                {
                    await s.EjecutarAsync($"INSERT INTO {TablaMovimientos} (IdSociedad, IdTransaccion, Fecha, FechaActualizacion, Evento, Estado, Importe, Moneda, Comision, " +
                        "IdReferencia, TipoReferencia, ReferenciaBanco, NumeroFactura, NombreContraparte, CorreoContraparte, TipoInstrumento, SubtipoInstrumento, Articulo, " +
                        "JsonBruto, ImporteEur, FechaDescarga) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                        [idSociedad, m.IdTransaccion, .. campos, m.ImporteEur, ahora]);
                    nuevos++;
                }
                else if (!string.Equals(previo.Json, m.JsonBruto, StringComparison.Ordinal))
                {
                    await s.EjecutarAsync($"UPDATE {TablaMovimientos} SET Fecha = ?, FechaActualizacion = ?, Evento = ?, Estado = ?, Importe = ?, Moneda = ?, Comision = ?, " +
                        "IdReferencia = ?, TipoReferencia = ?, ReferenciaBanco = ?, NumeroFactura = ?, NombreContraparte = ?, CorreoContraparte = ?, TipoInstrumento = ?, " +
                        "SubtipoInstrumento = ?, Articulo = ?, JsonBruto = ?, ImporteEur = ?, FechaDescarga = ? WHERE IdMovimientoPayPal = ?",
                        [.. campos, m.ImporteEur, ahora, previo.Id]);
                    actualizados++;
                }
                else iguales++;
            }
            await ImportesEnEurosAsync(s, idSociedad);
            return new ResumenGuardadoPayPal(nuevos, actualizados, iguales);
        });
    }

    /// <summary>
    /// Importe en euros de los movimientos en otra moneda: el de la conversión de moneda de PayPal (T0200 en EUR) que apunta a ellos.
    /// Sin conversión (por ejemplo, lo cargó la tarjeta en su moneda) se queda vacío.
    /// </summary>
    private static async Task ImportesEnEurosAsync(ISesionDatos s, string idSociedad)
    {
        var pendientes = await s.ConsultarAsync($"SELECT IdMovimientoPayPal, IdTransaccion FROM {TablaMovimientos} WHERE IdSociedad = ? AND Moneda <> 'EUR' AND ImporteEur Is Null",
            f => (Id: f.Entero("IdMovimientoPayPal"), Transaccion: f.Texto("IdTransaccion")!), idSociedad);
        foreach (var p in pendientes)
        {
            if (await s.EscalarAsync($"SELECT SUM(Importe) FROM {TablaMovimientos} WHERE IdSociedad = ? AND Evento = 'T0200' AND Moneda = 'EUR' AND IdReferencia = ?",
                    idSociedad, p.Transaccion) is not decimal eur) continue;
            await s.EjecutarAsync($"UPDATE {TablaMovimientos} SET ImporteEur = ? WHERE IdMovimientoPayPal = ?", eur, p.Id);
        }
    }

    /// <summary>
    /// Movimientos descargados de la sociedad, del más reciente al más antiguo, sin el JSON, con su marca y sus enlaces: la línea del extracto
    /// de PayPal (si su lote no está revertido) y la del banco.
    /// </summary>
    public Task<IReadOnlyList<MovimientoPayPal>> MovimientosAsync(string idSociedad) => bd.EjecutarAsync(s => LeerAsync(s, idSociedad));

    internal static async Task<IReadOnlyList<MovimientoPayPal>> LeerAsync(ISesionDatos s, string idSociedad)
    {
        var vivas = (await s.ConsultarAsync(
            $"SELECT m.IdLineaExtractoBancario FROM (({TablaMovimientos} AS m INNER JOIN LineasExtractoBancario AS l ON m.IdLineaExtractoBancario = l.IdLineaExtractoBancario) " +
            "INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
            "WHERE m.IdSociedad = ? AND lo.Estado <> ?", f => f.Entero("IdLineaExtractoBancario"), idSociedad, Importacion.ServicioImportacionN43.EstadoRevertido)).ToHashSet();
        return await s.ConsultarAsync($"SELECT IdTransaccion, Fecha, FechaActualizacion, Evento, Estado, Importe, Moneda, Comision, ImporteEur, IdReferencia, TipoReferencia, " +
            $"ReferenciaBanco, NumeroFactura, NombreContraparte, CorreoContraparte, TipoInstrumento, SubtipoInstrumento, Articulo, Marca, IdLineaExtractoBancario, IdLineaBanco " +
            $"FROM {TablaMovimientos} WHERE IdSociedad = ? ORDER BY Fecha DESC, IdMovimientoPayPal DESC", f => new MovimientoPayPal(
                f.Texto("IdTransaccion")!, f.Fecha("Fecha"), f.FechaNula("FechaActualizacion"), f.Texto("Evento") ?? "", f.Texto("Estado"), f.Decimal("Importe"),
                f.Texto("Moneda") ?? "", f.DecimalNulo("Comision"), f.DecimalNulo("ImporteEur"), f.Texto("IdReferencia"), f.Texto("TipoReferencia"), f.Texto("ReferenciaBanco"),
                f.Texto("NumeroFactura"), f.Texto("NombreContraparte"), f.Texto("CorreoContraparte"), f.Texto("TipoInstrumento"), f.Texto("SubtipoInstrumento"),
                f.Texto("Articulo"), "")
            {
                Marca = string.IsNullOrWhiteSpace(f.Texto("Marca")) ? null : f.Texto("Marca")!.Trim(),
                IdLineaExtracto = f.EnteroNulo("IdLineaExtractoBancario") is int l && vivas.Contains(l) ? l : null,
                IdLineaBanco = f.EnteroNulo("IdLineaBanco"),
            }, idSociedad);
    }

    /// <summary>
    /// Pone o quita a mano la marca de empresa o particular de los pagos (<paramref name="marca"/> null la quita): la de un movimiento que cuelga
    /// de un pago va al pago. No se cambia la de un pago que ya está en el extracto de PayPal: se dice y se explica qué hacer.
    /// </summary>
    public async Task<Resultado<int>> MarcarAsync(string idSociedad, IReadOnlyCollection<string> idsTransaccion, string? marca, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(idsTransaccion);
        ArgumentNullException.ThrowIfNull(actor);
        if (marca is not (null or ClasificadorPayPal.MarcaEmpresa or ClasificadorPayPal.MarcaParticular)) throw new ArgumentOutOfRangeException(nameof(marca));
        var ahora = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(_ahoraUtc(), DateTimeKind.Utc), LectorTransaccionesPayPal.ZonaMadrid);
        ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerSecond));
        return await bd.EnTransaccionAsync(async s =>
        {
            var todos = await LeerAsync(s, idSociedad);
            var clases = ClasificadorPayPal.Clasificar(todos);
            var pagos = idsTransaccion.Select(id => clases.TryGetValue(id, out var c) ? c.IdPago : null).OfType<string>().Distinct().ToList();
            if (pagos.Count == 0)
                return Resultado<int>.Fallo(new Error("PayPal.SinPago", "Lo seleccionado no es un pago ni cuelga de ninguno: no hay nada que marcar.", null,
                    "La marca de empresa o particular va en los pagos; sus recargas, devoluciones y conversiones la toman de él.", "Selecciona pagos (filtro «Pagos y cobros»)."));
            var porId = todos.ToDictionary(m => m.IdTransaccion);
            var enExtracto = pagos.Where(p => todos.Any(m => (m.IdTransaccion == p || m.IdReferencia == p) && m.IdLineaExtracto is not null)).ToList();
            if (enExtracto.Count > 0)
            {
                var p = porId[enExtracto[0]];
                return Resultado<int>.Fallo(new Error("PayPal.YaEnExtracto",
                    $"{(enExtracto.Count == 1 ? "El pago" : $"{enExtracto.Count} de los pagos, como el")} del {p.Fecha:dd/MM/yyyy} a {p.NombreContraparte ?? p.CorreoContraparte ?? p.IdTransaccion} ya está en el extracto de PayPal: no cambio su marca.",
                    null, "Sus líneas del extracto ya existen y pueden tener cuenta o asiento.",
                    "Si no es de empresa, en Líneas N43 (banco PayPal) deshaz el asiento de sus líneas y revierte su extracto en Bancos; después cambia la marca y vuelve a crear el extracto."));
            }
            foreach (var p in pagos)
                await s.EjecutarAsync($"UPDATE {TablaMovimientos} SET Marca = ?, FechaMarca = ?, OperadorMarca = ? WHERE IdSociedad = ? AND IdTransaccion = ?",
                    marca, ahora, Recortar(actor.Nombre, 100), idSociedad, p);
            return Resultado<int>.Correcto(pagos.Count);
        });
    }

    private static string? Recortar(string? s, int maximo) => s is null || s.Length <= maximo ? s : s[..maximo];
}
