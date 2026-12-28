using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Ventas;

/// <summary>Un mensaje de la conversación de Avaibook de una reserva, tal como queda guardado.</summary>
public sealed record MensajeAvaibook(int Id, int IdVentaPorFacturar, DateTime Fecha, string Remitente, string Texto, bool Visto)
{
    public const string Huesped = "GUEST", Nosotros = "OWNER", Automatico = "DEFAULT";

    public bool DelHuesped => Remitente == Huesped;
}

/// <summary>Un mensaje del huésped aún no visto, para el bloque de Inicio: con la reserva, el huésped y el piso.</summary>
public sealed record MensajeAvaibookNoVisto(int IdVentaPorFacturar, string? Titular, string? Piso, DateTime Entrada, DateTime? Salida, DateTime Fecha, string Texto);

/// <summary>Resumen de una consulta de mensajes de Avaibook: reservas leídas, mensajes nuevos, nuevos del huésped sin ver y lo que ha fallado.</summary>
/// <summary>Los datos de una reserva que usan «Mensajes de la reserva…» y «Enviar WhatsApp…» (integraciones/whatsapp E5).</summary>
public sealed record ReservaMensajes(int Id, string IdSociedad, string? Titular, string? Piso, DateTime Entrada, DateTime? Salida, string? MovilWhatsApp,
    string? TelefonoTitular, bool EnAvaibook, bool Anulada)
{
    /// <summary>El móvil al que escribir por WhatsApp: el de la ficha y, si no lo tiene, el teléfono de Avaibook con su «+».</summary>
    public string? Movil => MovilWhatsApp ?? MovilesReserva.Normalizar(TelefonoTitular);

    public string Rotulo => VentaPorFacturar.RotuloDe(Id);
}

public sealed record ResumenMensajesAvaibook(int Reservas, int Nuevos, int NuevosDelHuesped, IReadOnlyList<Error> Errores);

/// <summary>
/// Copia de la conversación de Avaibook de las reservas (integraciones/whatsapp E5; propietario 2026-12-27 19:05, 2A y 4A). Como Avaibook no da un
/// número de mensaje ni una marca de leído, cada mensaje se reconoce por su huella (fecha, remitente y texto) y lo visto lo lleva el programa:
/// nacen vistos los nuestros, los automáticos y los del huésped ya contestados después; el resto, hasta abrir «Mensajes de la reserva…».
/// </summary>
public sealed class ServicioMensajesAvaibook(IBaseDatos bd, IClienteAvaibook avaibook, IReloj? reloj = null)
{
    /// <summary>Días hacia delante (llegadas) y hacia atrás (salidas) de las reservas que se consultan (propietario 2026-12-27 13:29).</summary>
    public const int DiasLlegadas = 30, DiasSalidas = 7;

    /// <summary>Cada cuánto se consulta con el programa abierto (propietario 2026-12-27 19:05, 4A).</summary>
    public static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(10);

    /// <summary>Páginas de 100 mensajes que se leen como mucho por reserva.</summary>
    private const int PaginasMaximas = 10;

    private DateTime Ahora => (reloj ?? RelojSistema.Instancia).Ahora;

    /// <summary>La reserva con su piso; null si ya no existe.</summary>
    public async Task<ReservaMensajes?> ReservaAsync(int idVentaPorFacturar)
    {
        var r = await bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT v.IdVentaPorFacturar, v.IdSociedad, v.Titular, a.Nombre AS Piso, v.FechaReferencia, v.FechaFin, v.MovilWhatsApp, v.TelefonoTitular, v.IdApiAvaibook, v.Anulada " +
            "FROM VentasPorFacturar AS v LEFT JOIN Activos AS a ON a.IdActivo = v.IdActivo WHERE v.IdVentaPorFacturar = ?",
            f => new ReservaMensajes(f.Entero("IdVentaPorFacturar"), f.Texto("IdSociedad") ?? "", f.Texto("Titular"), f.Texto("Piso"), f.Fecha("FechaReferencia"),
                f.FechaNula("FechaFin"), f.Texto("MovilWhatsApp"), f.Texto("TelefonoTitular"), !string.IsNullOrEmpty(f.Texto("IdApiAvaibook")), f.Logico("Anulada")), idVentaPorFacturar));
        return r.Count == 0 ? null : r[0];
    }

    /// <summary>Los mensajes guardados de la reserva, por fecha.</summary>
    public Task<IReadOnlyList<MensajeAvaibook>> MensajesAsync(int idVentaPorFacturar) =>
        bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdMensajeAvaibook, IdVentaPorFacturar, Fecha, Remitente, Texto, Visto FROM MensajesAvaibook " +
            "WHERE IdVentaPorFacturar = ? ORDER BY Fecha, IdMensajeAvaibook", Leer, idVentaPorFacturar));

    /// <summary>Los mensajes del huésped aún sin ver de la sociedad, los más recientes primero.</summary>
    public Task<IReadOnlyList<MensajeAvaibookNoVisto>> NoVistosAsync(string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT m.IdVentaPorFacturar, v.Titular, a.Nombre AS Piso, v.FechaReferencia, v.FechaFin, m.Fecha, m.Texto " +
            "FROM (MensajesAvaibook AS m INNER JOIN VentasPorFacturar AS v ON v.IdVentaPorFacturar = m.IdVentaPorFacturar) LEFT JOIN Activos AS a ON a.IdActivo = v.IdActivo " +
            "WHERE m.IdSociedad = ? AND m.Visto = False AND m.Remitente = ? ORDER BY m.Fecha DESC",
            f => new MensajeAvaibookNoVisto(f.Entero("IdVentaPorFacturar"), f.Texto("Titular"), f.Texto("Piso"), f.Fecha("FechaReferencia"), f.FechaNula("FechaFin"),
                f.Fecha("Fecha"), f.Texto("Texto") ?? ""), idSociedad, MensajeAvaibook.Huesped));

    /// <summary>Da por vistos los mensajes del huésped de la reserva (al abrir «Mensajes de la reserva…»).</summary>
    public Task MarcarVistosAsync(int idVentaPorFacturar) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE MensajesAvaibook SET Visto = True, FechaVisto = ? WHERE IdVentaPorFacturar = ? AND Visto = False", Ahora, idVentaPorFacturar));

    /// <summary>
    /// Lee de Avaibook la conversación de una reserva y guarda los mensajes nuevos. Sin conexión activa o sin el id de la reserva en el API, no hace
    /// nada y lo dice.
    /// </summary>
    public async Task<Resultado<ResumenMensajesAvaibook>> ActualizarReservaAsync(int idVentaPorFacturar, CancellationToken cancelacion = default)
    {
        var venta = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT IdSociedad, IdApiAvaibook FROM VentasPorFacturar WHERE IdVentaPorFacturar = ?",
            f => (Sociedad: (f.Texto("IdSociedad") ?? "").Trim(), IdApi: f.Texto("IdApiAvaibook")?.Trim()), idVentaPorFacturar));
        if (string.IsNullOrEmpty(venta.Sociedad)) return Resultado<ResumenMensajesAvaibook>.Correcto(new(0, 0, 0, []));
        if (string.IsNullOrEmpty(venta.IdApi))
            return Resultado<ResumenMensajesAvaibook>.Fallo(new Error("Avaibook.SinIdReserva", "Esta reserva no viene del API de Avaibook.", null,
                "Solo las reservas importadas por el API de Avaibook tienen conversación que leer.", "Consulta la conversación en Avaibook."));
        if (await ImportadorAvaibook.LeerConexionAsync(bd, venta.Sociedad) is not { Activa: true, Token: { Length: > 0 } token } conexion)
            return Resultado<ResumenMensajesAvaibook>.Fallo(new Error("Avaibook.SinConexion", "La conexión con Avaibook no está activa.", null, null,
                "Actívala en Parámetros y tablas › Integraciones › Avaibook · Conexión."));
        var r = await LeerYGuardarAsync(venta.Sociedad, idVentaPorFacturar, conexion.Direccion, token, cancelacion);
        return r.EsCorrecto ? Resultado<ResumenMensajesAvaibook>.Correcto(new(1, r.Valor.Nuevos, r.Valor.DelHuesped, [])) : Resultado<ResumenMensajesAvaibook>.Fallo(r.Errores);
    }

    /// <summary>Longitud máxima de una respuesta por Avaibook (el chat de Avaibook, Airbnb y Booking).</summary>
    public const int LongitudMaximaRespuesta = 4000;

    /// <summary>
    /// Responde al huésped por el chat de Avaibook de la reserva (POST /messages/, que llega a Airbnb o Booking si la reserva viene de allí), sin
    /// confirmación (propietario 2026-12-28 12:05, 2A). Después vuelve a leer la conversación para que la respuesta salga ya en «Mensajes de la
    /// reserva…» y da por vistos los mensajes del huésped. Si la relectura falla, el envío vale igual y se dice.
    /// </summary>
    public async Task<Resultado<string>> ResponderAsync(int idVentaPorFacturar, string texto, CancellationToken cancelacion = default)
    {
        texto = (texto ?? "").Trim();
        if (texto.Length == 0)
            return Resultado<string>.Fallo(new Error("Avaibook.RespuestaVacia", "Escribe el mensaje antes de enviarlo.", null, "El mensaje está vacío.", "Escribe el texto en la caja de abajo."));
        if (texto.Length > LongitudMaximaRespuesta)
            return Resultado<string>.Fallo(new Error("Avaibook.RespuestaLarga", $"El mensaje tiene {texto.Length} caracteres y el chat admite {LongitudMaximaRespuesta}.", null,
                "Las plataformas cortan o rechazan los mensajes muy largos.", "Acórtalo o pártelo en dos mensajes."));
        var venta = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT IdSociedad, IdApiAvaibook, Anulada FROM VentasPorFacturar WHERE IdVentaPorFacturar = ?",
            f => (Sociedad: (f.Texto("IdSociedad") ?? "").Trim(), IdApi: f.Texto("IdApiAvaibook")?.Trim(), Anulada: f.Logico("Anulada")), idVentaPorFacturar));
        if (string.IsNullOrEmpty(venta.Sociedad))
            return Resultado<string>.Fallo(new Error("Ventas.NoExiste", "La reserva ya no existe.", VentaPorFacturar.RotuloDe(idVentaPorFacturar), null, "Actualiza la pantalla."));
        if (string.IsNullOrEmpty(venta.IdApi))
            return Resultado<string>.Fallo(new Error("Avaibook.SinIdReserva", "Esta reserva no viene del API de Avaibook: no tiene chat allí.", VentaPorFacturar.RotuloDe(idVentaPorFacturar),
                "Solo las reservas importadas por el API de Avaibook tienen conversación.", "Respóndele por WhatsApp o desde la plataforma de la reserva."));
        if (await ImportadorAvaibook.LeerConexionAsync(bd, venta.Sociedad) is not { Activa: true, Token: { Length: > 0 } token } conexion)
            return Resultado<string>.Fallo(new Error("Avaibook.SinConexion", "La conexión con Avaibook no está activa.", null, null,
                "Actívala en Parámetros y tablas › Integraciones › Avaibook · Conexión."));
        var envio = await avaibook.EnviarMensajeAsync(conexion.Direccion, token, venta.IdApi, texto, cancelacion);
        if (!envio.EsCorrecto) return Resultado<string>.Fallo(envio.Errores);
        await MarcarVistosAsync(idVentaPorFacturar);
        var leida = await LeerYGuardarAsync(venta.Sociedad, idVentaPorFacturar, conexion.Direccion, token, cancelacion);
        return Resultado<string>.Correcto(leida.EsCorrecto ? "Enviado por Avaibook."
            : $"Enviado por Avaibook; aún no lo he podido volver a leer ({leida.Errores[0].Mensaje}), saldrá en la próxima actualización.");
    }

    /// <summary>
    /// Lee la conversación de las reservas que llegan en los próximos 30 días, las que están en curso y las que salieron hace menos de 7, y guarda lo
    /// nuevo. Un fallo de una reserva no para las demás, salvo que el token no valga.
    /// </summary>
    public async Task<ResumenMensajesAvaibook> ActualizarRecientesAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        if (await ImportadorAvaibook.LeerConexionAsync(bd, idSociedad) is not { Activa: true, Token: { Length: > 0 } token } conexion) return new(0, 0, 0, []);
        var hoy = Ahora.Date;
        var reservas = await bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdVentaPorFacturar FROM VentasPorFacturar WHERE IdSociedad = ? AND Anulada = False AND IdApiAvaibook IS NOT NULL AND IdApiAvaibook <> '' " +
            "AND FechaReferencia <= ? AND IIf(FechaFin Is Null, FechaReferencia, FechaFin) >= ? ORDER BY FechaReferencia",
            f => f.Entero("IdVentaPorFacturar"), idSociedad, hoy.AddDays(DiasLlegadas), hoy.AddDays(-DiasSalidas)));
        int nuevos = 0, delHuesped = 0, leidas = 0;
        var errores = new List<Error>();
        foreach (var id in reservas)
        {
            cancelacion.ThrowIfCancellationRequested();
            var r = await LeerYGuardarAsync(idSociedad, id, conexion.Direccion, token, cancelacion);
            if (r.EsCorrecto) { leidas++; nuevos += r.Valor.Nuevos; delHuesped += r.Valor.DelHuesped; continue; }
            errores.Add(r.Errores[0]);
            if (r.Errores[0].Codigo is "Avaibook.TokenNoValido" or "Avaibook.SinConexion") break;
        }
        return new(leidas, nuevos, delHuesped, errores);
    }

    private async Task<Resultado<(int Nuevos, int DelHuesped)>> LeerYGuardarAsync(string idSociedad, int idVenta, string direccion, string token, CancellationToken cancelacion)
    {
        var leidos = new List<MensajeAvaibookApi>();
        var idApi = await IdApiAsync(idVenta);
        for (var pagina = 1; pagina <= PaginasMaximas; pagina++)
        {
            var p = await avaibook.MensajesAsync(direccion, token, idApi, pagina, cancelacion);
            if (!p.EsCorrecto) return Resultado<(int, int)>.Fallo(p.Errores);
            leidos.AddRange(p.Valor.Mensajes);
            if (!p.Valor.HayMas || p.Valor.Mensajes.Count == 0) break;
        }
        var ahora = Ahora;
        var resultado = await bd.EnTransaccionAsync(async s =>
        {
            var existentes = (await s.ConsultarAsync("SELECT Huella FROM MensajesAvaibook WHERE IdVentaPorFacturar = ?", f => f.Texto("Huella") ?? "", idVenta)).ToHashSet();
            var ultimaNuestra = leidos.Where(m => m.Remitente == MensajeAvaibook.Nosotros).Select(m => (DateTime?)m.Fecha).Max();
            int nuevos = 0, delHuesped = 0;
            foreach (var m in leidos.OrderBy(m => m.Fecha))
            {
                var huella = Huella(m);
                if (!existentes.Add(huella)) continue;
                // Nacen vistos los nuestros, los automáticos y los del huésped que ya contestamos después (en Avaibook o en la plataforma).
                var visto = m.Remitente != MensajeAvaibook.Huesped || ultimaNuestra is DateTime u && u > m.Fecha;
                await s.EjecutarAsync("INSERT INTO MensajesAvaibook (IdSociedad, IdVentaPorFacturar, Fecha, Remitente, Texto, Huella, Visto, FechaVisto, FechaLectura) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)", idSociedad, idVenta, m.Fecha, Recortar(m.Remitente, 20), m.Texto, huella, visto, visto ? ahora : null, ahora);
                nuevos++;
                if (!visto) delHuesped++;
            }
            // Si ya contestamos, los del huésped anteriores sin ver quedan vistos.
            if (ultimaNuestra is DateTime ult)
                await s.EjecutarAsync("UPDATE MensajesAvaibook SET Visto = True, FechaVisto = ? WHERE IdVentaPorFacturar = ? AND Visto = False AND Fecha < ?", ahora, idVenta, ult);
            return (nuevos, delHuesped);
        });
        return Resultado<(int, int)>.Correcto(resultado);
    }

    private Task<string> IdApiAsync(int idVenta) =>
        bd.EjecutarAsync(async s => (await s.EscalarAsync("SELECT IdApiAvaibook FROM VentasPorFacturar WHERE IdVentaPorFacturar = ?", idVenta))?.ToString()?.Trim() ?? "");

    /// <summary>Huella de un mensaje: fecha al segundo, remitente y texto (Avaibook no da un número de mensaje).</summary>
    public static string Huella(MensajeAvaibookApi m) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{m.Fecha.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}|{m.Remitente}|{m.Texto}")))[..32];

    private static MensajeAvaibook Leer(IFilaDatos f) => new(f.Entero("IdMensajeAvaibook"), f.Entero("IdVentaPorFacturar"), f.Fecha("Fecha"),
        (f.Texto("Remitente") ?? "").Trim(), f.Texto("Texto") ?? "", f.Logico("Visto"));

    private static string Recortar(string t, int n) => t.Length <= n ? t : t[..n];
}
