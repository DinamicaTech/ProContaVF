using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;

namespace ProConta.Facturacion.Ventas;

/// <summary>Lectura y escritura de VentasPorFacturar, OrigenesVenta y AlojamientosAvaibook dentro de una sesión.</summary>
internal static class RepositorioVentas
{
    private const string Columnas =
        "v.IdVentaPorFacturar, v.IdSociedad, v.IdOrigenVenta, v.IdCliente, v.IdActivo, v.IdConcepto, v.FechaReferencia, v.FechaFin, v.Cantidad, v.Importe, " +
        "v.Comision, v.TipoIva, v.CausaExencion, v.Descripcion, v.Referencia, v.Titular, v.EmailTitular, v.TelefonoTitular, " +
        "v.Personas, v.PersonasAvaibook, v.OrigenPersonas, v.Menores, v.OrigenMenores, v.EstanciaExenta, v.MotivoExencion, v.IdAvaibook, v.IdApiAvaibook, v.EnlaceTasaEnviado, v.TasaCobrada, v.TasaFechaCobro, v.TasaTransaccion, v.TasaEnMetalico, v.Bebes, v.Mascotas, v.Cuna, v.PersonasConfirmadas, v.EnlacePersonasEnviado, v.CodigoAcceso, v.CodigoAccesoEnviado, v.IdAutorizacionNuki, v.HoraLlegada, v.Anulada, v.MotivoAnulacion, v.FacturadaFuera, v.IdFactura, " +
        "v.Fuente, v.IdExterno, v.Huella, v.Incidencia, v.Notas, v.FechaAlta, v.OperadorAlta, v.FechaModificacion, v.Version, v.MovilWhatsApp, v.MovilWhatsAppManual, " +
        "f.EstadoFactura AS EstadoFacturaEnlazada, f.NumeroFactura AS NumeroFacturaEnlazada";

    private const string Desde = "VentasPorFacturar AS v LEFT JOIN Facturas AS f ON v.IdFactura = f.IdFactura";

    internal static VentaPorFacturar Mapear(IFilaDatos r)
    {
        var v = new VentaPorFacturar
        {
            IdVentaPorFacturar = r.Entero("IdVentaPorFacturar"),
            IdSociedad = (r.Texto("IdSociedad") ?? "").Trim(),
            IdOrigenVenta = r.Entero("IdOrigenVenta"),
            IdCliente = r.EnteroNulo("IdCliente"),
            IdActivo = r.EnteroNulo("IdActivo"),
            IdConcepto = r.EnteroNulo("IdConcepto"),
            FechaReferencia = r.Fecha("FechaReferencia"),
            FechaFin = r.FechaNula("FechaFin"),
            Cantidad = r.Decimal("Cantidad"),
            Importe = r.Decimal("Importe"),
            Comision = r.DecimalNulo("Comision"),
            TipoIva = r.DecimalNulo("TipoIva"),
            CausaExencion = r.Texto("CausaExencion")?.Trim(),
            Descripcion = r.Texto("Descripcion"),
            Referencia = r.Texto("Referencia"),
            Titular = r.Texto("Titular"),
            EmailTitular = r.Texto("EmailTitular"),
            TelefonoTitular = r.Texto("TelefonoTitular"),
            MovilWhatsApp = r.Texto("MovilWhatsApp")?.Trim() is { Length: > 0 } wa ? wa : null,
            MovilWhatsAppManual = r.Logico("MovilWhatsAppManual"),
            Personas = r.EnteroNulo("Personas"),
            PersonasAvaibook = r.EnteroNulo("PersonasAvaibook"),
            OrigenPersonas = r.Texto("OrigenPersonas")?.Trim(),
            Menores = r.EnteroNulo("Menores"),
            OrigenMenores = r.Texto("OrigenMenores")?.Trim(),
            EstanciaExenta = r.Logico("EstanciaExenta"),
            MotivoExencion = r.Texto("MotivoExencion"),
            IdAvaibook = r.Texto("IdAvaibook")?.Trim(),
            IdApiAvaibook = r.Texto("IdApiAvaibook")?.Trim(),
            EnlaceTasaEnviado = r.FechaNula("EnlaceTasaEnviado"),
            TasaCobrada = r.DecimalNulo("TasaCobrada"),
            TasaFechaCobro = r.FechaNula("TasaFechaCobro"),
            TasaTransaccion = r.Texto("TasaTransaccion")?.Trim(),
            TasaEnMetalico = r.Logico("TasaEnMetalico"),
            Bebes = r.EnteroNulo("Bebes"),
            Mascotas = r.EnteroNulo("Mascotas"),
            Cuna = r.Logico("Cuna"),
            PersonasConfirmadas = r.FechaNula("PersonasConfirmadas"),
            EnlacePersonasEnviado = r.FechaNula("EnlacePersonasEnviado"),
            CodigoAcceso = r.Texto("CodigoAcceso")?.Trim(),
            CodigoAccesoEnviado = r.FechaNula("CodigoAccesoEnviado"),
            IdAutorizacionNuki = r.Texto("IdAutorizacionNuki")?.Trim() is { Length: > 0 } nuki ? nuki : null,
            HoraLlegada = r.Texto("HoraLlegada")?.Trim(),
            Anulada = r.Logico("Anulada"),
            MotivoAnulacion = r.Texto("MotivoAnulacion"),
            FacturadaFuera = r.Logico("FacturadaFuera"),
            IdFactura = r.EnteroNulo("IdFactura"),
            Fuente = (r.Texto("Fuente") ?? FuenteVenta.Manual).Trim(),
            IdExterno = r.Texto("IdExterno"),
            Huella = r.Texto("Huella"),
            Incidencia = r.Texto("Incidencia"),
            Notas = r.Texto("Notas"),
            FechaAlta = r.Fecha("FechaAlta"),
            OperadorAlta = r.Texto("OperadorAlta"),
            FechaModificacion = r.FechaNula("FechaModificacion"),
            Version = r.Entero("Version"),
        };
        if (v.IdFactura is int id && r.EnteroNulo("EstadoFacturaEnlazada") is int estado)
        {
            v.EstadoFacturaEnlazada = (EstadoFactura)estado;
            v.RotuloFactura = r.Texto("NumeroFacturaEnlazada") ?? FacturaVenta.RotuloBorrador(id);
        }
        return v;
    }

    public static Task<VentaPorFacturar?> CargarAsync(ISesionDatos s, int id) =>
        s.ConsultarPrimeroAsync($"SELECT {Columnas} FROM {Desde} WHERE v.IdVentaPorFacturar = ?", Mapear, id);

    public static Task<IReadOnlyList<VentaPorFacturar>> ListarAsync(ISesionDatos s, string idSociedad, DateTime? desde = null, DateTime? hasta = null) =>
        (desde, hasta) switch
        {
            (DateTime d, DateTime h) => s.ConsultarAsync($"SELECT {Columnas} FROM {Desde} WHERE v.IdSociedad = ? AND v.FechaReferencia >= ? AND v.FechaReferencia < ? ORDER BY v.FechaReferencia DESC, v.IdVentaPorFacturar DESC",
                Mapear, idSociedad, d.Date, h.Date.AddDays(1)),
            _ => s.ConsultarAsync($"SELECT {Columnas} FROM {Desde} WHERE v.IdSociedad = ? ORDER BY v.FechaReferencia DESC, v.IdVentaPorFacturar DESC", Mapear, idSociedad),
        };

    /// <summary>Ventas pendientes de facturar (sin factura, no anuladas ni facturadas fuera); con <paramref name="hasta"/>, solo las de fecha de referencia hasta ese día.</summary>
    public static Task<IReadOnlyList<VentaPorFacturar>> PendientesAsync(ISesionDatos s, string idSociedad, DateTime? hasta = null) =>
        s.ConsultarAsync($"SELECT {Columnas} FROM {Desde} WHERE v.IdSociedad = ? AND v.IdFactura IS NULL AND v.Anulada = False AND v.FacturadaFuera = False " +
                         "AND v.FechaReferencia < ? ORDER BY v.FechaReferencia, v.IdVentaPorFacturar", Mapear, idSociedad, (hasta ?? new DateTime(9000, 1, 1)).Date.AddDays(1));

    public static Task<IReadOnlyList<VentaPorFacturar>> PorExternoAsync(ISesionDatos s, string idSociedad, string fuente) =>
        s.ConsultarAsync($"SELECT {Columnas} FROM {Desde} WHERE v.IdSociedad = ? AND v.Fuente = ? AND v.IdExterno IS NOT NULL", Mapear, idSociedad, fuente);

    public static async Task<int> InsertarAsync(ISesionDatos s, VentaPorFacturar v)
    {
        await s.EjecutarAsync(
            "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, IdCliente, IdActivo, IdConcepto, FechaReferencia, FechaFin, Cantidad, Importe, Comision, TipoIva, CausaExencion, " +
            "Descripcion, Referencia, Titular, EmailTitular, TelefonoTitular, Anulada, MotivoAnulacion, FacturadaFuera, IdFactura, Fuente, IdExterno, Huella, Incidencia, Notas, FechaAlta, OperadorAlta, FechaModificacion, " +
            "Personas, PersonasAvaibook, OrigenPersonas, Menores, OrigenMenores, EstanciaExenta, MotivoExencion, IdAvaibook, IdApiAvaibook, Version) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0)",
            v.IdSociedad, v.IdOrigenVenta, v.IdCliente, v.IdActivo, v.IdConcepto, v.FechaReferencia.Date, v.FechaFin?.Date, v.Cantidad, v.Importe, v.Comision, v.TipoIva,
            Vacio(v.CausaExencion), Recortar(v.Descripcion, 255), Recortar(v.Referencia, 60), Recortar(v.Titular, 150), Recortar(v.EmailTitular, 255), Recortar(v.TelefonoTitular, 50), v.Anulada, Recortar(v.MotivoAnulacion, 255), v.FacturadaFuera,
            v.IdFactura, v.Fuente, Recortar(v.IdExterno, 80), v.Huella, Recortar(v.Incidencia, 255), Vacio(v.Notas), v.FechaAlta, Recortar(v.OperadorAlta, 100), v.FechaModificacion,
            v.Personas, v.PersonasAvaibook, Recortar(v.OrigenPersonas, 10), v.Menores, Recortar(v.OrigenMenores, 10), v.EstanciaExenta, Recortar(v.MotivoExencion, 255), Recortar(v.IdAvaibook, 20), Recortar(v.IdApiAvaibook, 20));
        return await s.UltimoIdAsync();
    }

    /// <summary>Actualiza los datos de la venta si nadie la ha cambiado desde que se leyó (Version); si no, ConflictoConcurrenciaException.</summary>
    public static Task ActualizarAsync(ISesionDatos s, VentaPorFacturar v) =>
        s.ActualizarConVersionAsync(
            "UPDATE VentasPorFacturar SET IdOrigenVenta = ?, IdCliente = ?, IdActivo = ?, IdConcepto = ?, FechaReferencia = ?, FechaFin = ?, Cantidad = ?, Importe = ?, Comision = ?, " +
            "TipoIva = ?, CausaExencion = ?, Descripcion = ?, Referencia = ?, Titular = ?, EmailTitular = ?, TelefonoTitular = ?, Anulada = ?, MotivoAnulacion = ?, Huella = ?, Incidencia = ?, Notas = ?, " +
            "FechaModificacion = ?, Version = Version + 1 WHERE IdVentaPorFacturar = ? AND Version = ?",
            v.Rotulo,
            v.IdOrigenVenta, v.IdCliente, v.IdActivo, v.IdConcepto, v.FechaReferencia.Date, v.FechaFin?.Date, v.Cantidad, v.Importe, v.Comision, v.TipoIva,
            Vacio(v.CausaExencion), Recortar(v.Descripcion, 255), Recortar(v.Referencia, 60), Recortar(v.Titular, 150), Recortar(v.EmailTitular, 255), Recortar(v.TelefonoTitular, 50),
            v.Anulada, Recortar(v.MotivoAnulacion, 255), v.Huella, Recortar(v.Incidencia, 255), Vacio(v.Notas), v.FechaModificacion, v.IdVentaPorFacturar, v.Version);

    /// <summary>Pone a una venta pendiente sin cliente el del huésped dado de alta; devuelve si la ha cambiado.</summary>
    public static async Task<bool> AsignarClienteHuespedAsync(ISesionDatos s, int id, int idCliente, DateTime ahora) =>
        await s.EjecutarAsync("UPDATE VentasPorFacturar SET IdCliente = ?, FechaModificacion = ?, Version = Version + 1 " +
                              "WHERE IdVentaPorFacturar = ? AND IdCliente IS NULL AND IdFactura IS NULL AND Anulada = False AND FacturadaFuera = False", idCliente, ahora, id) == 1;

    /// <summary>Pone el email y el teléfono del huésped de una venta sin tocar nada más (ni su versión: no cambia lo que se factura).</summary>
    public static Task CompletarContactoTitularAsync(ISesionDatos s, int id, string? email, string? telefono) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET EmailTitular = ?, TelefonoTitular = ? WHERE IdVentaPorFacturar = ?", Recortar(email, 255), Recortar(telefono, 50), id);

    /// <summary>
    /// Guarda la ocupación de la venta para el impuesto turístico (personas, menores, estancia exenta y código de Avaibook) sin tocar nada más ni su
    /// versión: no cambia lo que se factura, así que vale también en ventas facturadas o anuladas (facturacion/reservas/impuesto-turistico).
    /// </summary>
    public static Task GuardarOcupacionAsync(ISesionDatos s, VentaPorFacturar v) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET Personas = ?, PersonasAvaibook = ?, OrigenPersonas = ?, Menores = ?, OrigenMenores = ?, EstanciaExenta = ?, " +
                        "MotivoExencion = ?, IdAvaibook = ? WHERE IdVentaPorFacturar = ?",
            v.Personas, v.PersonasAvaibook, Recortar(v.OrigenPersonas, 10), v.Menores, Recortar(v.OrigenMenores, 10), v.EstanciaExenta,
            Recortar(v.MotivoExencion, 255), Recortar(v.IdAvaibook, 20), v.IdVentaPorFacturar);

    /// <summary>
    /// Guarda el móvil de WhatsApp que pone o quita el operador (integraciones/whatsapp E5), sin tocar nada más ni la versión: no cambia lo que se
    /// factura, así que vale también en ventas facturadas o anuladas. Queda marcado como puesto a mano y la importación ya no lo toca.
    /// </summary>
    public static Task GuardarMovilWhatsAppAsync(ISesionDatos s, int id, string? movil) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET MovilWhatsApp = ?, MovilWhatsAppManual = True WHERE IdVentaPorFacturar = ?", Recortar(movil, 20), id);

    /// <summary>
    /// Rellena el móvil de WhatsApp de las reservas de la sociedad que no lo tienen ni lo ha quitado el operador, desde el teléfono que da Avaibook,
    /// si parece un móvil (integraciones/whatsapp E5). Devuelve cuántas ha rellenado.
    /// </summary>
    public static async Task<int> RellenarMovilesWhatsAppAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync("SELECT IdVentaPorFacturar, TelefonoTitular FROM VentasPorFacturar WHERE IdSociedad = ? AND MovilWhatsApp IS NULL " +
            "AND MovilWhatsAppManual = False AND TelefonoTitular IS NOT NULL", f => (Id: f.Entero("IdVentaPorFacturar"), Telefono: f.Texto("TelefonoTitular")), idSociedad);
        var n = 0;
        foreach (var (id, telefono) in filas)
            if (MovilesReserva.Normalizar(telefono) is { } movil)
            {
                await s.EjecutarAsync("UPDATE VentasPorFacturar SET MovilWhatsApp = ? WHERE IdVentaPorFacturar = ?", movil, id);
                n++;
            }
        return n;
    }

    /// <summary>Pone el id de la reserva en el API de Avaibook sin tocar nada más ni la versión (enlace-para-el-huesped).</summary>
    public static Task GuardarIdApiAvaibookAsync(ISesionDatos s, int id, string idApi) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET IdApiAvaibook = ? WHERE IdVentaPorFacturar = ?", Recortar(idApi, 20), id);

    /// <summary>
    /// Apunta lo que confirmó el huésped en la web (confirmar-personas): bebés, mascotas, cuna y cuándo, más personas y menores tal como los deja
    /// <c>ServicioWebHuespedes.AplicarConfirmadas</c>. Sin tocar nada más ni la versión: no cambia lo que se factura.
    /// </summary>
    public static Task GuardarPersonasConfirmadasAsync(ISesionDatos s, VentaPorFacturar v) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET Personas = ?, OrigenPersonas = ?, Menores = ?, OrigenMenores = ?, Bebes = ?, Mascotas = ?, Cuna = ?, PersonasConfirmadas = ? " +
                        "WHERE IdVentaPorFacturar = ?",
            v.Personas, Recortar(v.OrigenPersonas, 10), v.Menores, Recortar(v.OrigenMenores, 10), v.Bebes, v.Mascotas, v.Cuna, v.PersonasConfirmadas, v.IdVentaPorFacturar);

    /// <summary>Apunta cuándo se envió el enlace para confirmar las personas, sin tocar nada más ni la versión (confirmar-personas).</summary>
    public static Task GuardarEnvioEnlacePersonasAsync(ISesionDatos s, int id, DateTime cuando) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET EnlacePersonasEnviado = ? WHERE IdVentaPorFacturar = ?", cuando, id);

    /// <summary>Apunta cuándo se envió el enlace de cobro de la tasa, sin tocar nada más ni la versión.</summary>
    public static Task GuardarEnvioEnlaceTasaAsync(ISesionDatos s, int id, DateTime cuando) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET EnlaceTasaEnviado = ? WHERE IdVentaPorFacturar = ?", cuando, id);

    /// <summary>
    /// Apunta el cobro de la tasa en la web (importe, fecha y transacción de PayPal) sin tocar nada más ni la versión: no cambia lo que se factura, así que vale
    /// también en ventas facturadas o anuladas.
    /// </summary>
    public static Task GuardarCobroTasaAsync(ISesionDatos s, int id, decimal? importe, DateTime? fecha, string? transaccion, bool enMetalico = false) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET TasaCobrada = ?, TasaFechaCobro = ?, TasaTransaccion = ?, TasaEnMetalico = ? WHERE IdVentaPorFacturar = ?",
            importe, fecha, Recortar(transaccion, 30), enMetalico && importe is not null, id);

    // ---------- planning de reservas (planilla-de-reservas/planning) ----------

    /// <summary>
    /// Guarda el código de acceso de la estancia sin tocar nada más ni la versión (no cambia lo que se factura). Si el código cambia, la marca de enviado
    /// se borra: el huésped tiene el código viejo.
    /// </summary>
    public static Task GuardarCodigoAccesoAsync(ISesionDatos s, int id, string? codigo) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET CodigoAccesoEnviado = IIf(CodigoAcceso = ?, CodigoAccesoEnviado, Null), CodigoAcceso = ? WHERE IdVentaPorFacturar = ?",
            Recortar(codigo, 10) ?? "", Recortar(codigo, 10), id);

    /// <summary>
    /// Apunta cuándo se envió al huésped el código de acceso (null: quita la marca), sin tocar nada más ni la versión. Lo usan el planning, al marcarlo a
    /// mano, y el envío del código (integraciones/nuki).
    /// </summary>
    public static Task GuardarEnvioCodigoAccesoAsync(ISesionDatos s, int id, DateTime? cuando) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET CodigoAccesoEnviado = ? WHERE IdVentaPorFacturar = ?", cuando, id);

    /// <summary>
    /// Guarda el código de acceso creado en Nuki y el id de su autorización (integraciones/nuki), sin tocar nada más ni la versión. Si el código cambia, la
    /// marca de enviado se borra, como al escribirlo a mano.
    /// </summary>
    public static Task GuardarCodigoNukiAsync(ISesionDatos s, int id, string? codigo, string? idAutorizacion) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET CodigoAccesoEnviado = IIf(CodigoAcceso = ?, CodigoAccesoEnviado, Null), CodigoAcceso = ?, IdAutorizacionNuki = ? WHERE IdVentaPorFacturar = ?",
            Recortar(codigo, 10) ?? "", Recortar(codigo, 10), Recortar(idAutorizacion, 40), id);

    /// <summary>Quita el id de la autorización de Nuki (ya borrada allí) sin tocar el código ni nada más (integraciones/nuki).</summary>
    public static Task QuitarAutorizacionNukiAsync(ISesionDatos s, int id) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET IdAutorizacionNuki = Null WHERE IdVentaPorFacturar = ?", id);

    /// <summary>Las ventas de la sociedad con autorización de Nuki, en cualquier estado (integraciones/nuki).</summary>
    public static Task<IReadOnlyList<VentaPorFacturar>> ListarConNukiAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync($"SELECT {Columnas} FROM {Desde} WHERE v.IdSociedad = ? AND v.IdAutorizacionNuki IS NOT NULL AND v.IdAutorizacionNuki <> ''", Mapear, idSociedad);

    /// <summary>Guarda la hora de llegada («HH:mm» o null) sin tocar nada más ni la versión.</summary>
    public static Task GuardarHoraLlegadaAsync(ISesionDatos s, int id, string? hora) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET HoraLlegada = ? WHERE IdVentaPorFacturar = ?", Recortar(hora, 5), id);

    /// <summary>
    /// Apunta la hora de llegada que da el primer uso del código de Nuki (integraciones/nuki/gestion-cerraduras) solo si la reserva aún no tiene ninguna:
    /// nunca pisa la escrita a mano. Devuelve cuántas filas ha cambiado (0 si ya tenía hora).
    /// </summary>
    public static Task<int> ProponerHoraLlegadaAsync(ISesionDatos s, int id, string hora) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET HoraLlegada = ? WHERE IdVentaPorFacturar = ? AND (HoraLlegada IS NULL OR HoraLlegada = '')", Recortar(hora, 5), id);

    /// <summary>
    /// Guarda las notas internas en cualquier estado de la venta (no salen en la factura). Sube la versión para que una ficha abierta con las notas de
    /// antes no las pise al guardar: devuelve la versión nueva.
    /// </summary>
    public static async Task<int> GuardarNotasAsync(ISesionDatos s, int id, string? notas)
    {
        await s.EjecutarAsync("UPDATE VentasPorFacturar SET Notas = ?, Version = Version + 1 WHERE IdVentaPorFacturar = ?", Vacio(notas), id);
        return Convert.ToInt32(await s.EscalarAsync("SELECT Version FROM VentasPorFacturar WHERE IdVentaPorFacturar = ?", id), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Solo anota una incidencia de la fuente (venta ya facturada que ha cambiado), sin tocar sus datos.</summary>
    public static Task AnotarIncidenciaAsync(ISesionDatos s, int id, string? incidencia) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET Incidencia = ? WHERE IdVentaPorFacturar = ?", Recortar(incidencia, 255), id);

    /// <summary>Enlaza la venta con su factura solo si sigue pendiente; devuelve si la ha enlazado.</summary>
    public static async Task<bool> EnlazarFacturaAsync(ISesionDatos s, int id, int version, int idFactura, DateTime ahora) =>
        await s.EjecutarAsync("UPDATE VentasPorFacturar SET IdFactura = ?, FechaModificacion = ?, Version = Version + 1 " +
                              "WHERE IdVentaPorFacturar = ? AND Version = ? AND IdFactura IS NULL AND Anulada = False AND FacturadaFuera = False", idFactura, ahora, id, version) == 1;

    /// <summary>Al borrar un borrador, sus ventas vuelven a pendientes (en la misma transacción que el borrado).</summary>
    public static Task<int> LiberarDeFacturaAsync(ISesionDatos s, int idFactura) =>
        s.EjecutarAsync("UPDATE VentasPorFacturar SET IdFactura = NULL, Version = Version + 1 WHERE IdFactura = ?", idFactura);

    public static Task BorrarAsync(ISesionDatos s, int id) => s.EjecutarAsync("DELETE FROM VentasPorFacturar WHERE IdVentaPorFacturar = ?", id);

    // ---------- orígenes y alojamientos ----------

    internal static OrigenVenta MapearOrigen(IFilaDatos r) => new(r.Entero("IdOrigenVenta"), (r.Texto("IdSociedad") ?? "").Trim(), (r.Texto("Codigo") ?? "").Trim(),
        r.Texto("Nombre") ?? "", r.Texto("TextosImportacion"), r.Logico("EsDirecta"), r.Logico("Activo"));

    public static Task<IReadOnlyList<OrigenVenta>> OrigenesAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync("SELECT IdOrigenVenta, IdSociedad, Codigo, Nombre, TextosImportacion, EsDirecta, Activo FROM OrigenesVenta WHERE IdSociedad = ? ORDER BY Nombre",
            MapearOrigen, idSociedad);

    public static async Task<int> InsertarOrigenAsync(ISesionDatos s, OrigenVenta o)
    {
        await s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, TextosImportacion, EsDirecta, Activo) VALUES (?, ?, ?, ?, ?, ?)",
            o.IdSociedad, o.Codigo, o.Nombre, Vacio(o.TextosImportacion), o.EsDirecta, o.Activo);
        return await s.UltimoIdAsync();
    }

    internal static AlojamientoAvaibook MapearAlojamiento(IFilaDatos r) => new(r.Entero("IdAlojamientoAvaibook"), (r.Texto("IdSociedad") ?? "").Trim(),
        (r.Texto("IdExterno") ?? "").Trim(), r.Texto("Nombre"), r.EnteroNulo("IdActivo"), r.Logico("Activo"));

    public static Task<IReadOnlyList<AlojamientoAvaibook>> AlojamientosAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync("SELECT IdAlojamientoAvaibook, IdSociedad, IdExterno, Nombre, IdActivo, Activo FROM AlojamientosAvaibook WHERE IdSociedad = ?",
            MapearAlojamiento, idSociedad);

    public static async Task<int> InsertarAlojamientoAsync(ISesionDatos s, AlojamientoAvaibook a)
    {
        await s.EjecutarAsync("INSERT INTO AlojamientosAvaibook (IdSociedad, IdExterno, Nombre, IdActivo, Activo) VALUES (?, ?, ?, ?, ?)",
            a.IdSociedad, a.IdExterno, Recortar(a.Nombre, 255), a.IdActivo, a.Activo);
        return await s.UltimoIdAsync();
    }

    internal static ReglaVenta MapearRegla(IFilaDatos r) => new(r.Entero("IdReglaVenta"), (r.Texto("IdSociedad") ?? "").Trim(), r.Entero("IdOrigenVenta"), r.EnteroNulo("IdActivo"),
        r.EnteroNulo("IdConcepto"), Vacio(r.Texto("CausaExencion")), r.DecimalNulo("TipoIva"), r.EnteroNulo("IdCliente"), r.Logico("Activa"),
        AgrupacionVentas.Normalizar(r.Texto("Agrupar")), r.Logico("SepararPorActivo"), (r.Texto("AlFacturar") ?? ReglaVenta.Borrador).Trim(),
        !r.EsNulo("FacturaAlHuesped") && r.Logico("FacturaAlHuesped"), r.EnteroNulo("IdAcreedor"));

    public static Task<IReadOnlyList<ReglaVenta>> ReglasAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync("SELECT IdReglaVenta, IdSociedad, IdOrigenVenta, IdActivo, IdConcepto, CausaExencion, TipoIva, IdCliente, Activa, Agrupar, SepararPorActivo, AlFacturar, FacturaAlHuesped, IdAcreedor FROM ReglasVenta WHERE IdSociedad = ? ORDER BY IdReglaVenta",
            MapearRegla, idSociedad);

    public static async Task<int> InsertarReglaAsync(ISesionDatos s, ReglaVenta r)
    {
        await s.EjecutarAsync("INSERT INTO ReglasVenta (IdSociedad, IdOrigenVenta, IdActivo, IdConcepto, CausaExencion, TipoIva, IdCliente, Activa, Agrupar, SepararPorActivo, AlFacturar, FacturaAlHuesped, IdAcreedor) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            r.IdSociedad, r.IdOrigenVenta, r.IdActivo, r.IdConcepto, Vacio(r.CausaExencion), r.TipoIva, r.IdCliente, r.Activa, AgrupacionVentas.Normalizar(r.Agrupar), r.SepararPorActivo, r.AlFacturar, r.FacturaAlHuesped, r.IdAcreedor);
        return await s.UltimoIdAsync();
    }

    internal static string? Vacio(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();

    internal static string? Recortar(string? t, int longitud)
    {
        if (string.IsNullOrWhiteSpace(t)) return null;
        t = t.Trim();
        return t.Length <= longitud ? t : t[..longitud];
    }
}
