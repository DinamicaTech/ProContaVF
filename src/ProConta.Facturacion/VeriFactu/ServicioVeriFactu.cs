using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Nucleo.Auditoria;

namespace ProConta.Facturacion.VeriFactu;

/// <summary>Un intento ya registrado: su resultado, el CSV de la AEAT y la URL de validación (para el QR).</summary>
public sealed record EnvioFacturaVeriFactu(int NumeroIntento, ResultadoIntentoVeriFactu Resultado, string? Csv, string? UrlValidacion, string? Huella)
{
    public bool Aceptado => Resultado.Aceptado;
}

/// <summary>
/// Un intento de comunicar a la AEAT una factura numerada (facturacion/verifactu, «Ciclo de un intento»): elige alta nueva o reenvío técnico
/// según el último intento, lo registra en VeriFactuEnvios antes de transmitir y guarda la respuesta en VeriFactuRespuestas. No cambia el
/// estado de la factura: eso lo hace <see cref="ServicioFacturas"/> con el resultado. Nunca se llama dentro de una transacción.
/// </summary>
public sealed class ServicioVeriFactu(IBaseDatos bd, IClienteAeatVeriFactu cliente, LectorConfiguracionVeriFactu? lector = null, IReloj? reloj = null)
{
    private readonly LectorConfiguracionVeriFactu _lector = lector ?? new LectorConfiguracionVeriFactu(bd);
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    /// <summary>Espera máxima por el turno de envío (otro operador u otro proceso enviando).</summary>
    public static readonly TimeSpan EsperaTurno = TimeSpan.FromSeconds(60);

    /// <summary>Lo que falta para poder enviar facturas de la empresa del ejercicio (vacío si está todo).</summary>
    public async Task<IReadOnlyList<string>> FaltasAsync(int idSociedadEjercicio, CancellationToken cancelacion = default) =>
        (await _lector.ObtenerAsync(await SociedadAsync(idSociedadEjercicio, cancelacion), cancelacion)).Faltas;

    /// <summary>
    /// Último intento de la factura (null si nunca se ha enviado). Con <paramref name="desde"/> (la emisión vigente), un intento anterior a esa
    /// fecha es de antes de volver a borrador: cuenta para numerar los intentos, pero no su resultado (Estado y Xml nulos).
    /// </summary>
    public Task<(short Numero, EstadoEnvioVeriFactu? Estado, string? Xml)?> UltimoIntentoAsync(int idFactura, DateTime? desde = null) =>
        bd.EjecutarAsync(s => UltimoAsync(s, idFactura, desde));

    /// <summary>
    /// Envía la factura (pendiente de validar, ya numerada). Tras una comunicación dudosa reenvía el mismo registro; tras un rechazo o un error
    /// previo genera un alta nueva; si el último intento ya fue aceptado no vuelve a enviar.
    /// </summary>
    public async Task<EnvioFacturaVeriFactu> EnviarAsync(FacturaVenta f, FacturaVenta? original, CancellationToken cancelacion = default)
    {
        var idSociedad = await SociedadAsync(f.IdSociedadEjercicio, cancelacion);
        var estado = await _lector.ObtenerAsync(idSociedad, cancelacion);
        var registro = TraductorVeriFactu.Traducir(f, original);
        if (!estado.Completa)
            return await RegistrarPrevioAsync(f, TextosVeriFactu.Codigo(EntornoVeriFactu.Pruebas), "CONFIGURACION",
                "No se ha enviado a la AEAT: " + string.Join(" ", estado.Faltas), cancelacion);
        var config = estado.Configuracion!;

        using var turno = await BloqueoEnvioVeriFactu.TomarAsync(config.CarpetaDatos, EsperaTurno, cancelacion);
        if (turno is null)
            return await RegistrarPrevioAsync(f, TextosVeriFactu.Codigo(config.Entorno), "OCUPADO",
                "No se ha enviado a la AEAT: otro envío de VeriFactu lleva más de un minuto en curso (en este u otro equipo). Vuelve a intentarlo en unos minutos.", cancelacion);

        // Dentro del turno se relee el último intento: otro proceso puede haberla enviado mientras se esperaba.
        // Los intentos de antes de volver a borrador no cuentan: la AEAT confirmó que no la tiene y el registro de ahora es otro.
        var ultimo = await bd.EjecutarAsync(s => UltimoAsync(s, f.IdFactura, f.FechaHoraEmision), cancelacion);
        if (ultimo is { Estado: { } previo } u && TextosVeriFactu.EsAceptado(previo))
        {
            var ya = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
                "SELECT r.CSV, e.URLValidacion, e.Huella FROM VeriFactuEnvios AS e LEFT JOIN VeriFactuRespuestas AS r ON r.IdEnvio = e.IdEnvio " +
                "WHERE e.IdFactura = ? AND e.TipoRegistro = 'ALTA' AND e.NumeroIntento = ?",
                x => (Csv: x.Texto("CSV"), Url: x.Texto("URLValidacion"), Huella: x.Texto("Huella")), f.IdFactura, u.Numero), cancelacion);
            return new EnvioFacturaVeriFactu(u.Numero, new ResultadoIntentoVeriFactu(previo, null, false, null, "Ya estaba aceptada por la AEAT."), ya.Csv, ya.Url, ya.Huella);
        }
        var reenvio = ultimo is { Estado: EstadoEnvioVeriFactu.ComunicacionDudosa };
        var numero = (short)((ultimo?.Numero ?? 0) + 1);
        var generacion = _reloj.Ahora;
        var idEnvio = await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO VeriFactuEnvios (IdFactura, TipoRegistro, NumeroIntento, Entorno, EstadoEnvio, FechaHoraGeneracion, TipoHuella) VALUES (?, ?, ?, ?, ?, ?, ?)",
                f.IdFactura, "ALTA", numero, TextosVeriFactu.Codigo(config.Entorno), "PENDIENTE", generacion, config.AlgoritmoHuella);
            return await s.UltimoIdAsync();
        }, cancelacion);

        var respuesta = await Task.Run(() => reenvio ? cliente.Reenviar(registro, ultimo!.Value.Xml, config) : cliente.EnviarAlta(registro, config), cancelacion);
        var resultado = ClasificadorVeriFactu.Clasificar(respuesta);
        var xml = respuesta.XmlSolicitud ?? (reenvio ? ultimo!.Value.Xml : null);
        await bd.EnTransaccionAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE VeriFactuEnvios SET EstadoEnvio = ?, FechaHoraHusoGenRegistro = ?, FechaHoraEnvio = ?, Endpoint = ?, XMLSolicitud = ?, Huella = ?, HuellaAnterior = ?, URLValidacion = ? WHERE IdEnvio = ?",
                TextosVeriFactu.EstadoEnvio(resultado.Estado), Nulo(respuesta.FechaHoraHuso, 35), resultado.Estado == EstadoEnvioVeriFactu.ErrorPrevioEnvio ? null : _reloj.Ahora,
                Nulo(respuesta.Endpoint, 255), xml, Nulo(respuesta.Huella, 64), Nulo(respuesta.HuellaAnterior, 64), respuesta.UrlValidacion, idEnvio);
            await s.EjecutarAsync("INSERT INTO VeriFactuRespuestas (IdEnvio, FechaHoraRespuesta, ResultCode, ResultMessage, EstadoRegistro, CSV, CodigoError, DescripcionError, EsDuplicado, EstadoRegistroDuplicado, TiempoEspera, RespuestaCompleta) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                idEnvio, _reloj.Ahora, TextosVeriFactu.Codigo(resultado.Estado), resultado.Mensaje, TextosVeriFactu.EstadoRegistroBd(resultado.EstadoRegistro), Nulo(respuesta.Csv, 100),
                Nulo(respuesta.CodigoError, 50), respuesta.DescripcionError, resultado.EsDuplicado, TextosVeriFactu.EstadoDuplicadoBd(resultado.EstadoDuplicado),
                (int)Math.Clamp(respuesta.TiempoEsperaMs, 0, int.MaxValue), respuesta.RespuestaCompleta);
            return true;
        }, cancelacion);
        return new EnvioFacturaVeriFactu(numero, resultado, respuesta.Csv, respuesta.UrlValidacion, respuesta.Huella);
    }

    /// <summary>
    /// Pregunta a la AEAT si tiene la factura (consulta de registros propios, solo lectura), por su NIF de emisor y número, en el periodo del
    /// registro que se le comunicó. Usa el mismo turno que los envíos: la biblioteca tiene una sola configuración por proceso.
    /// </summary>
    public async Task<RespuestaConsultaVeriFactu> ConsultarAsync(FacturaVenta f, FacturaVenta? original, CancellationToken cancelacion = default)
    {
        var estado = await _lector.ObtenerAsync(await SociedadAsync(f.IdSociedadEjercicio, cancelacion), cancelacion);
        if (!estado.Completa)
            return new(SituacionConsultaVeriFactu.NoDisponible, Detalle: "No se puede consultar a la AEAT: " + string.Join(" ", estado.Faltas));
        var config = estado.Configuracion!;
        var registro = TraductorVeriFactu.Traducir(f, original);
        var consulta = new ConsultaFacturaVeriFactu(registro.NifEmisor, registro.NombreEmisor, registro.NumeroFactura, registro.FechaExpedicion,
            registro.FechaOperacion ?? registro.FechaExpedicion);
        using var turno = await BloqueoEnvioVeriFactu.TomarAsync(config.CarpetaDatos, EsperaTurno, cancelacion);
        if (turno is null)
            return new(SituacionConsultaVeriFactu.NoDisponible, Detalle: "Otro envío de VeriFactu lleva más de un minuto en curso (en este u otro equipo). Vuelve a intentarlo en unos minutos.");
        return await Task.Run(() => cliente.Consultar(consulta, config), cancelacion);
    }

    /// <summary>
    /// Último intento que salió hacia la AEAT (no cuenta los errores previos, en los que no se transmitió nada): su resultado y cuándo se
    /// envió. Null si la factura nunca ha llegado a transmitirse, y entonces la AEAT no puede tenerla.
    /// </summary>
    public Task<(EstadoEnvioVeriFactu Estado, DateTime Enviado)?> UltimoTransmitidoAsync(int idFactura, DateTime? desde = null) =>
        bd.EjecutarAsync(async s =>
        {
            var filas = await s.ConsultarAsync(
                "SELECT e.NumeroIntento, e.EstadoEnvio, e.FechaHoraEnvio, e.FechaHoraGeneracion, r.ResultCode FROM VeriFactuEnvios AS e LEFT JOIN VeriFactuRespuestas AS r ON r.IdEnvio = e.IdEnvio " +
                "WHERE e.IdFactura = ? AND e.TipoRegistro = 'ALTA' ORDER BY e.NumeroIntento DESC",
                x => (Generado: x.FechaNula("FechaHoraGeneracion"), Estado: TextosVeriFactu.Resultado(x.Texto("EstadoEnvio"), x.Texto("ResultCode")),
                      Enviado: x.EsNulo("FechaHoraEnvio") ? (x.EsNulo("FechaHoraGeneracion") ? DateTime.MinValue : x.Fecha("FechaHoraGeneracion")) : x.Fecha("FechaHoraEnvio")), idFactura);
            foreach (var fila in filas)
                if ((desde is null || fila.Generado is null || fila.Generado >= desde) && fila.Estado is { } e && e != EstadoEnvioVeriFactu.ErrorPrevioEnvio)
                    return ((EstadoEnvioVeriFactu, DateTime)?)(e, fila.Enviado);
            return null;
        });

    /// <summary>
    /// La consulta confirma que la AEAT tiene aceptado el último envío de la ronda (que había quedado dudoso o sin respuesta): se anota como
    /// respondido y aceptado, para que no se vuelva a enviar y su URL y huella sirvan después (PDF con QR).
    /// </summary>
    public Task RegistrarConfirmadaAsync(int idFactura, DateTime? desde, string? estadoRegistro) =>
        bd.EnTransaccionAsync(async s =>
        {
            var envios = await s.ConsultarAsync(
                "SELECT IdEnvio, EstadoEnvio, FechaHoraGeneracion FROM VeriFactuEnvios WHERE IdFactura = ? AND TipoRegistro = 'ALTA' ORDER BY NumeroIntento DESC",
                x => (Id: x.Entero("IdEnvio"), Estado: x.Texto("EstadoEnvio"), Generado: x.FechaNula("FechaHoraGeneracion")), idFactura);
            var envio = envios.FirstOrDefault(e => !string.Equals(e.Estado?.Trim(), "ERROR", StringComparison.OrdinalIgnoreCase)
                                                   && (desde is null || e.Generado is null || e.Generado >= desde));
            if (envio.Id == 0) return false;
            await s.EjecutarAsync("UPDATE VeriFactuEnvios SET EstadoEnvio = ? WHERE IdEnvio = ?", "RESPONDIDO", envio.Id);
            // Una sola respuesta por envío (índice único UX_VeriFactuRespuestas_IdEnvio): la del intento dudoso se corrige con lo que dice la consulta.
            const string mensaje = "Confirmada con una consulta a la AEAT: tiene el registro aceptado.";
            var filas = await s.EjecutarAsync("UPDATE VeriFactuRespuestas SET FechaHoraRespuesta = ?, ResultCode = ?, ResultMessage = ?, EstadoRegistro = ? WHERE IdEnvio = ?",
                _reloj.Ahora, TextosVeriFactu.Codigo(EstadoEnvioVeriFactu.Aceptado), mensaje, TextosVeriFactu.EstadoRegistroBd(estadoRegistro), envio.Id);
            if (filas == 0)
                await s.EjecutarAsync("INSERT INTO VeriFactuRespuestas (IdEnvio, FechaHoraRespuesta, ResultCode, ResultMessage, EstadoRegistro, EsDuplicado, TiempoEspera) VALUES (?, ?, ?, ?, ?, ?, ?)",
                    envio.Id, _reloj.Ahora, TextosVeriFactu.Codigo(EstadoEnvioVeriFactu.Aceptado), mensaje, TextosVeriFactu.EstadoRegistroBd(estadoRegistro), false, 0);
            return true;
        });

    /// <summary>Registra un intento que no ha llegado a la biblioteca (configuración incompleta, turno ocupado): nada transmitido.</summary>
    private async Task<EnvioFacturaVeriFactu> RegistrarPrevioAsync(FacturaVenta f, string entorno, string codigo, string mensaje, CancellationToken cancelacion)
    {
        var resultado = new ResultadoIntentoVeriFactu(EstadoEnvioVeriFactu.ErrorPrevioEnvio, null, false, null, mensaje);
        var numero = await bd.EnTransaccionAsync(async s =>
        {
            var n = (short)(((await UltimoAsync(s, f.IdFactura))?.Numero ?? 0) + 1);
            await s.EjecutarAsync("INSERT INTO VeriFactuEnvios (IdFactura, TipoRegistro, NumeroIntento, Entorno, EstadoEnvio, FechaHoraGeneracion, TipoHuella) VALUES (?, ?, ?, ?, ?, ?, ?)",
                f.IdFactura, "ALTA", n, entorno, TextosVeriFactu.EstadoEnvio(resultado.Estado), _reloj.Ahora, "01");
            var id = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO VeriFactuRespuestas (IdEnvio, FechaHoraRespuesta, ResultCode, ResultMessage, CodigoError, DescripcionError, EsDuplicado, TiempoEspera) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                id, _reloj.Ahora, TextosVeriFactu.Codigo(resultado.Estado), mensaje, codigo, mensaje, false, 0);
            return n;
        }, cancelacion);
        return new EnvioFacturaVeriFactu(numero, resultado, null, null, null);
    }

    private static async Task<(short Numero, EstadoEnvioVeriFactu? Estado, string? Xml)?> UltimoAsync(ISesionDatos s, int idFactura, DateTime? desde = null)
    {
        var fila = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 e.NumeroIntento, e.EstadoEnvio, e.XMLSolicitud, e.FechaHoraGeneracion, r.ResultCode FROM VeriFactuEnvios AS e LEFT JOIN VeriFactuRespuestas AS r ON r.IdEnvio = e.IdEnvio " +
            "WHERE e.IdFactura = ? AND e.TipoRegistro = 'ALTA' ORDER BY e.NumeroIntento DESC, r.IdRespuesta DESC",
            x => (Numero: (short)x.Entero("NumeroIntento"), Estado: x.Texto("EstadoEnvio"), Xml: x.Texto("XMLSolicitud"), Codigo: x.Texto("ResultCode"),
                  Generado: x.FechaNula("FechaHoraGeneracion")), idFactura);
        if (fila.Numero == 0) return null;
        if (desde is { } d && fila.Generado is { } g && g < d) return (fila.Numero, null, null);
        // Tras un rechazo o un error previo, el XML anterior no sirve: el siguiente intento es un alta nueva.
        return (fila.Numero, TextosVeriFactu.Resultado(fila.Estado, fila.Codigo), fila.Xml);
    }

    private async Task<string> SociedadAsync(int idSociedadEjercicio, CancellationToken cancelacion) =>
        Convert.ToString(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT IdSociedad FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?", idSociedadEjercicio), cancelacion),
            CultureInfo.InvariantCulture) ?? "";

    private static string? Nulo(string? texto, int maximo) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Length <= maximo ? texto : texto[..maximo];
}
