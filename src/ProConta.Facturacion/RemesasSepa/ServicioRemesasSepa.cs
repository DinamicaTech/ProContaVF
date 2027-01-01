using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Remesas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.RemesasSepa;

/// <summary>Cuenta bancaria de la empresa en que se pueden cobrar los recibos.</summary>
public sealed record CuentaCobroSepa(int Id, string Nombre, string? Iban)
{
    public string Texto => $"{Nombre} · {Ibanes.Agrupar(Iban) ?? "sin IBAN"}";
}

/// <summary>Lo que necesita «Nueva remesa» al abrirse: cuentas, la propuesta por defecto, la fecha propuesta y los datos del acreedor.</summary>
/// <param name="FaltaAcreedor">Qué le falta a la empresa para poder generar el fichero; null si nada.</param>
public sealed record DatosNuevaRemesa(IReadOnlyList<CuentaCobroSepa> Cuentas, int? IdCuentaPropuesta, DateTime FechaCargo, string IdentificadorAcreedor, string? FaltaAcreedor);

/// <summary>Remesa en la lista de «Remesas SEPA».</summary>
public sealed record RemesaSepa(int Id, string Numero, string Estado, DateTime FechaAlta, DateTime FechaCargo, int IdCuentaBancaria, string Cuenta, int Recibos,
    decimal Importe, int Devueltos, string? Fichero, int? LineaN43)
{
    public string TextoEstado => EstadosRemesaSepa.Texto(Estado);
}

/// <summary>Recibo de una remesa, para su detalle.</summary>
public sealed record ReciboSepa(int Id, int IdFactura, string Factura, string Cliente, decimal Importe, int Intento, string ReferenciaMandato, string Iban,
    bool MandatoModificado, string Identificador, string Estado, string? Motivo)
{
    public string TextoEstado => EstadosRemesaSepa.TextoRecibo(Estado);
}

/// <summary>Lo que el operador deja en «Nueva remesa»: cuenta, fecha de cargo y facturas marcadas.</summary>
/// <param name="IdBorrador">Borrador que se continúa; null en una remesa nueva.</param>
public sealed record PeticionRemesaSepa(int? IdBorrador, int IdCuentaBancaria, DateTime FechaCargo, IReadOnlyList<int> Facturas);

/// <summary>Remesa guardada: su número, cuántos recibos y por cuánto, y dónde está el fichero (si se generó).</summary>
public sealed record RemesaGuardada(int Id, string Numero, int Recibos, decimal Importe, string? Fichero, string Texto);

/// <summary>
/// Remesas de recibos domiciliados SEPA Core (facturacion/remesas-sepa): propone las facturas de venta SEPA pendientes de cobro y
/// las devueltas, genera el fichero pain.008.001.08 con los mandatos guardados, y lleva la vida de la remesa (borrador, generada,
/// enviada; la cierra la explosión de su línea N43, norma43/remesas).
/// </summary>
public sealed partial class ServicioRemesasSepa(IBaseDatos bd, IReloj? reloj = null)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    /// <summary>Forma de pago «Recibo domiciliado», cuya cuenta de cobro se propone.</summary>
    public const int FormaPagoRecibo = 110;

    // ---------- nueva remesa ----------

    public async Task<DatosNuevaRemesa> PrepararAsync(string idSociedad)
    {
        var (cuentas, propuesta, acreedor) = await bd.EjecutarAsync(async s =>
        {
            var cuentas = await CuentasAsync(s, idSociedad);
            // La cuenta de la última remesa de la empresa (propietario 2026-12-12); si no hay, la de la forma de pago SEPA.
            var ultima = await s.ConsultarPrimeroAsync("SELECT TOP 1 IdCuentaBancaria FROM RemesasSEPA WHERE IdSociedad = ? ORDER BY FechaAlta DESC, IdRemesaSEPA DESC",
                f => f.EnteroNulo("IdCuentaBancaria"), idSociedad);
            var propuesta = await s.ConsultarPrimeroAsync("SELECT fps.IdCuentaBancaria FROM FormasPagoSociedad AS fps INNER JOIN FormasPago AS fp ON fps.IdFormaPago = fp.Id " +
                "WHERE fps.IdSociedad = ? AND fp.SEPA = True AND fps.IdCuentaBancaria IS NOT NULL ORDER BY IIF(fps.IdFormaPago = ?, 0, 1), fps.IdFormaPago",
                f => f.EnteroNulo("IdCuentaBancaria"), idSociedad, FormaPagoRecibo);
            return (cuentas, ultima is int u && cuentas.Any(c => c.Id == u) ? u : propuesta, await AcreedorAsync(s, idSociedad, null));
        });
        var id = propuesta is int p && cuentas.Any(c => c.Id == p) ? p : cuentas.FirstOrDefault()?.Id;
        return new DatosNuevaRemesa(cuentas, id, ReglasRemesasSepa.FechaCargoPropuesta(_reloj.Ahora), acreedor.Acreedor?.Identificador ?? "", acreedor.Falta);
    }

    /// <summary>
    /// Facturas propuestas para la remesa (ver <see cref="ReglasRemesasSepa.Proponer"/>); con un borrador, vienen marcadas las suyas.
    /// Con <paramref name="verCobradas"/> salen también las marcadas a mano como cobradas, sin poder girarse.
    /// </summary>
    public async Task<IReadOnlyList<CandidataSepa>> CandidatasAsync(string idSociedad, DateTime fechaCargo, DateTime? hasta, int? idBorrador = null, bool verCobradas = false)
    {
        var (facturas, mandatos, delBorrador) = await bd.EjecutarAsync(async s =>
        {
            var f = await FacturasAsync(s, idSociedad, idBorrador, verCobradas);
            var m = await MandatosAsync(s, idSociedad);
            var b = idBorrador is int id
                ? (await s.ConsultarAsync("SELECT IdFactura FROM RecibosSEPA WHERE IdRemesaSEPA = ?", x => x.Entero("IdFactura"), id)).ToHashSet()
                : null;
            return (f, m, b);
        });
        var propuestas = ReglasRemesasSepa.Proponer(facturas, mandatos, fechaCargo, delBorrador is null ? hasta : null);
        return delBorrador is null ? propuestas
            : propuestas.Where(c => delBorrador.Contains(c.Factura.IdFactura) || hasta is null || c.Factura.Reintento || c.Vencimiento <= hasta.Value.Date)
                .Select(c => c with { Marcada = c.Girable && delBorrador.Contains(c.Factura.IdFactura) }).ToList();
    }

    /// <summary>Número que tendrá la próxima remesa nueva de la empresa (para proponer el nombre del fichero).</summary>
    public Task<string> NumeroPropuestoAsync(string idSociedad) => bd.EjecutarAsync(s => SiguienteNumeroAsync(s, idSociedad, _reloj.Ahora.Year));

    /// <summary>Guarda la selección como borrador (no reserva las facturas).</summary>
    public Task<Resultado<RemesaGuardada>> GuardarBorradorAsync(string idSociedad, PeticionRemesaSepa p, Actor actor) => GuardarAsync(idSociedad, p, null, actor);

    /// <summary>
    /// Genera la remesa: comprueba fecha, cuenta, acreedor y cada factura (pendiente, girable y en ninguna otra remesa viva), la deja
    /// GENERADA con sus recibos, actualiza el IBAN y el último cargo de los mandatos y escribe el fichero en <paramref name="ruta"/>.
    /// </summary>
    public Task<Resultado<RemesaGuardada>> GenerarAsync(string idSociedad, PeticionRemesaSepa p, string ruta, Actor actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        return GuardarAsync(idSociedad, p, ruta, actor);
    }

    private async Task<Resultado<RemesaGuardada>> GuardarAsync(string idSociedad, PeticionRemesaSepa p, string? ruta, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(actor);
        var generar = ruta is not null;
        if (p.Facturas.Count == 0)
            return Resultado<RemesaGuardada>.Fallo(new Error("Remesa.SinRecibos", "La remesa no tiene ninguna factura marcada.", null, null, "Marca en la lista las facturas que entran."));
        var ahora = _reloj.Ahora;
        if (generar && ReglasRemesasSepa.ComprobarFechaCargo(p.FechaCargo, ahora).Error is { } ef) return Resultado<RemesaGuardada>.Fallo(ef);
        var hecho = await bd.EnTransaccionAsync(async s =>
        {
            var cuenta = (await CuentasAsync(s, idSociedad)).FirstOrDefault(c => c.Id == p.IdCuentaBancaria);
            if (cuenta is null)
                return Fallo(new Error("Remesa.Cuenta", "La cuenta de cobro elegida no es de esta empresa o no está activa.", null, null, "Elige otra cuenta de cobro."));
            var acreedor = await AcreedorAsync(s, idSociedad, cuenta);
            if (generar && acreedor.Falta is { } falta)
                return Fallo(new Error("Remesa.Acreedor", $"Para el fichero falta {falta}.", null, "El banco necesita los datos del acreedor en cada remesa.",
                    "Complétalos en Parámetros y tablas › Empresas y ejercicios (empresa y cuentas bancarias) y vuelve a generar."));
            RemesaExistente? borrador = null;
            if (p.IdBorrador is int idb)
            {
                borrador = await RemesaAsync(s, idSociedad, idb);
                if (borrador is null || borrador.Estado != EstadosRemesaSepa.Borrador)
                    return Fallo(new Error("Remesa.NoBorrador", "El borrador ya no existe o ya se ha generado.", null, "Se ha cambiado desde otro puesto.", "Cierra la pestaña y vuelve a abrir la remesa."));
            }
            var facturas = (await FacturasAsync(s, idSociedad, p.IdBorrador)).ToDictionary(f => f.IdFactura);
            var mandatos = await MandatosAsync(s, idSociedad);
            var recibos = new List<(FacturaSepa Factura, CandidataSepa Candidata)>();
            foreach (var id in p.Facturas.Distinct())
            {
                if (!facturas.TryGetValue(id, out var f))
                    return Fallo(new Error("Remesa.FacturaNoPendiente", "Una de las facturas marcadas ya no está pendiente de cobro o ya no es SEPA.", null,
                        "Se ha cobrado o cambiado mientras preparabas la remesa.", "Vuelve a cargar la lista (cambia la fecha o pulsa «Actualizar»)."));
                if (f.EnOtraRemesa is { } otra)
                    return Fallo(new Error("Remesa.FacturaEnOtra", $"La factura {f.Numero} ya está en la remesa {otra}.", f.Numero, null,
                        $"Quítala de esta o vuelve a borrador la {otra}."));
                mandatos.TryGetValue(f.IdCliente, out var m);
                var (bloqueo, arreglo, aviso) = ReglasRemesasSepa.Evaluar(f, m, p.FechaCargo);
                if (generar && bloqueo is not null)
                    return Fallo(new Error("Remesa.NoGirable", $"La factura {f.Numero} de {f.Cliente} no se puede girar: {bloqueo}", f.Numero, null, arreglo));
                recibos.Add((f, new CandidataSepa(f, ReglasRemesasSepa.Vencimiento(f.Fecha, f.DiaDePago), m, bloqueo, arreglo, aviso, true)));
            }
            var importe = recibos.Sum(r => r.Factura.Importe);
            string numero;
            int idRemesa;
            var estado = generar ? EstadosRemesaSepa.Generada : EstadosRemesaSepa.Borrador;
            if (borrador is not null)
            {
                numero = borrador.Numero;
                idRemesa = borrador.Id;
                await s.EjecutarAsync("DELETE FROM RecibosSEPA WHERE IdRemesaSEPA = ?", idRemesa);
                await s.EjecutarAsync("UPDATE RemesasSEPA SET Estado = ?, FechaCargo = ?, IdCuentaBancaria = ?, NumeroRecibos = ?, Importe = ?, FechaModificacion = ?, OperadorModificacion = ? " +
                    "WHERE IdRemesaSEPA = ?", estado, p.FechaCargo.Date, cuenta.Id, recibos.Count, importe, ahora, actor.Nombre, idRemesa);
            }
            else
            {
                numero = await SiguienteNumeroAsync(s, idSociedad, ahora.Year);
                await s.EjecutarAsync("INSERT INTO RemesasSEPA (IdSociedad, Numero, Estado, FechaCargo, IdCuentaBancaria, NumeroRecibos, Importe, FechaAlta, OperadorAlta) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)", idSociedad, numero, estado, p.FechaCargo.Date, cuenta.Id, recibos.Count, importe, ahora, actor.Nombre);
                idRemesa = await s.UltimoIdAsync();
            }
            var orden = 0;
            foreach (var (f, c) in recibos)
            {
                orden++;
                var m = c.Mandato;
                await s.EjecutarAsync("INSERT INTO RecibosSEPA (IdRemesaSEPA, IdFactura, Intento, Importe, IdMandatoSEPA, ReferenciaMandato, FechaFirmaMandato, Iban, IbanAnterior, " +
                    "IdentificadorRecibo, Estado, NombreDeudor) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", idRemesa, f.IdFactura, (short)f.Intento, f.Importe, m?.Id, m?.Referencia ?? "",
                    m?.FechaFirma ?? p.FechaCargo.Date, c.Iban, c.IbanCambiado ? m!.Iban : null, ReglasRemesasSepa.IdentificadorRecibo(idSociedad, numero, orden),
                    EstadosRemesaSepa.ReciboPendiente, ReglasRemesasSepa.NombreDeudor(f));
                if (generar && m is not null)
                    await s.EjecutarAsync("UPDATE MandatosSEPA SET Iban = ?, FechaUltimoCargo = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdMandatoSEPA = ?",
                        c.Iban, p.FechaCargo.Date, ahora, actor.Nombre, m.Id);
            }
            string? idMensaje = null;
            byte[]? bytes = null;
            if (generar)
            {
                idMensaje = IdMensaje(numero, ahora);
                bytes = FicheroPain008.Bytes(await FicheroAsync(s, idSociedad, idRemesa, idMensaje, ahora) ?? throw new InvalidOperationException("La remesa recién guardada no se encuentra."));
                await s.EjecutarAsync("UPDATE RemesasSEPA SET IdMensaje = ?, Fichero = ?, FechaGeneracion = ? WHERE IdRemesaSEPA = ?", idMensaje, ProConta.Nucleo.Ficheros.RaicesFicheros.ParaGuardar(ruta), ahora, idRemesa);
            }
            return Resultado<(RemesaGuardada, byte[]?)>.Correcto((new RemesaGuardada(idRemesa, numero, recibos.Count, importe, ruta,
                generar ? $"Remesa {numero} generada: {ReglasRemesasSepa.Resumen(recibos.Select(r => r.Factura.Importe).ToList())}. Súbela a la banca electrónica y márcala como enviada."
                        : $"Borrador {numero} guardado con {ReglasRemesasSepa.Resumen(recibos.Select(r => r.Factura.Importe).ToList())}."), bytes));
        });
        if (!hecho.EsCorrecto) return Resultado<RemesaGuardada>.Fallo(hecho.Errores);
        var (remesa, contenido) = hecho.Valor;
        if (contenido is not null && ruta is not null && await EscribirAsync(ruta, contenido, remesa.Numero) is { } ee) return Resultado<RemesaGuardada>.Fallo(ee);
        return Resultado<RemesaGuardada>.Correcto(remesa);

        static Resultado<(RemesaGuardada, byte[]?)> Fallo(Error e) => Resultado<(RemesaGuardada, byte[]?)>.Fallo(e);
    }

    /// <summary>Vuelve a escribir el fichero de una remesa generada o enviada (mismo contenido, nuevo identificador de mensaje).</summary>
    public async Task<Resultado<RemesaGuardada>> GuardarFicheroAsync(string idSociedad, int idRemesa, string ruta, Actor actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        ArgumentNullException.ThrowIfNull(actor);
        var ahora = _reloj.Ahora;
        var r = await bd.EnTransaccionAsync(async s =>
        {
            if (await RemesaAsync(s, idSociedad, idRemesa) is not { } rem || rem.Estado == EstadosRemesaSepa.Borrador)
                return Resultado<(RemesaGuardada, byte[])>.Fallo(new Error("Remesa.SinFichero", "Esta remesa aún es un borrador o ya no existe.", null, null, "Genera antes la remesa desde «Nueva remesa»."));
            var idMensaje = IdMensaje(rem.Numero, ahora);
            var fichero = await FicheroAsync(s, idSociedad, idRemesa, idMensaje, ahora);
            if (fichero is null)
                return Resultado<(RemesaGuardada, byte[])>.Fallo(new Error("Remesa.Acreedor", "Faltan datos del acreedor o de la cuenta de cobro para el fichero.", rem.Numero, null,
                    "Complétalos en Parámetros y tablas › Empresas y ejercicios."));
            await s.EjecutarAsync("UPDATE RemesasSEPA SET IdMensaje = ?, Fichero = ?, FechaGeneracion = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdRemesaSEPA = ?",
                idMensaje, ProConta.Nucleo.Ficheros.RaicesFicheros.ParaGuardar(ruta), ahora, ahora, actor.Nombre, idRemesa);
            return Resultado<(RemesaGuardada, byte[])>.Correcto((new RemesaGuardada(idRemesa, rem.Numero, fichero.Recibos.Count, fichero.Total, ruta,
                $"Fichero de la remesa {rem.Numero} guardado en {ruta}."), FicheroPain008.Bytes(fichero)));
        });
        if (!r.EsCorrecto) return Resultado<RemesaGuardada>.Fallo(r.Errores);
        if (await EscribirAsync(ruta, r.Valor.Item2, r.Valor.Item1.Numero) is { } e) return Resultado<RemesaGuardada>.Fallo(e);
        return Resultado<RemesaGuardada>.Correcto(r.Valor.Item1);
    }

    // ---------- vida de la remesa ----------

    public Task<IReadOnlyList<RemesaSepa>> ListarAsync(string idSociedad) => bd.EjecutarAsync(async s =>
    {
        var cuentas = (await CuentasAsync(s, idSociedad, todas: true)).ToDictionary(c => c.Id);
        var devueltos = (await s.ConsultarAsync("SELECT r.IdRemesaSEPA, COUNT(*) AS N FROM RecibosSEPA AS r INNER JOIN RemesasSEPA AS m ON r.IdRemesaSEPA = m.IdRemesaSEPA " +
            "WHERE m.IdSociedad = ? AND r.Estado = ? GROUP BY r.IdRemesaSEPA", f => (Id: f.Entero("IdRemesaSEPA"), N: f.Entero("N")), idSociedad, EstadosRemesaSepa.ReciboDevuelto))
            .ToDictionary(x => x.Id, x => x.N);
        return (IReadOnlyList<RemesaSepa>)await s.ConsultarAsync(
            "SELECT IdRemesaSEPA, Numero, Estado, FechaAlta, FechaCargo, IdCuentaBancaria, NumeroRecibos, Importe, Fichero, LineaN43 FROM RemesasSEPA WHERE IdSociedad = ? " +
            "ORDER BY FechaAlta DESC, IdRemesaSEPA DESC",
            f => new RemesaSepa(f.Entero("IdRemesaSEPA"), f.Texto("Numero") ?? "", f.Texto("Estado") ?? "", f.Fecha("FechaAlta"), f.Fecha("FechaCargo"), f.Entero("IdCuentaBancaria"),
                cuentas.TryGetValue(f.Entero("IdCuentaBancaria"), out var c) ? c.Texto : "", f.Entero("NumeroRecibos"), f.Decimal("Importe"),
                devueltos.GetValueOrDefault(f.Entero("IdRemesaSEPA")), ProConta.Nucleo.Ficheros.RaicesFicheros.CompletaONula(f.Texto("Fichero")), f.EnteroNulo("LineaN43")), idSociedad);
    });

    public Task<IReadOnlyList<ReciboSepa>> RecibosAsync(string idSociedad, int idRemesa) => bd.EjecutarAsync(async s =>
        (IReadOnlyList<ReciboSepa>)await s.ConsultarAsync(
            "SELECT r.IdReciboSEPA, r.IdFactura, r.Intento, r.Importe, r.ReferenciaMandato, r.Iban, r.IbanAnterior, r.IdentificadorRecibo, r.Estado, r.MotivoDevolucion, " +
            "sf.Prefijo, f.NumeroFactura, f.RazonSocial, f.Nombre FROM ((RecibosSEPA AS r INNER JOIN RemesasSEPA AS m ON r.IdRemesaSEPA = m.IdRemesaSEPA) " +
            "LEFT JOIN Facturas AS f ON r.IdFactura = f.IdFactura) LEFT JOIN SeriesFacturacion AS sf ON f.IdSerie = sf.IdSerie WHERE m.IdSociedad = ? AND r.IdRemesaSEPA = ? " +
            "ORDER BY r.IdentificadorRecibo",
            f => new ReciboSepa(f.Entero("IdReciboSEPA"), f.Entero("IdFactura"), NumeroFactura(f), Cliente(f), f.Decimal("Importe"), f.Entero("Intento"),
                f.Texto("ReferenciaMandato") ?? "", f.Texto("Iban") ?? "", !string.IsNullOrEmpty(f.Texto("IbanAnterior")), f.Texto("IdentificadorRecibo") ?? "",
                f.Texto("Estado") ?? "", f.Texto("MotivoDevolucion")), idSociedad, idRemesa));

    /// <summary>Marca la remesa generada como subida al banco.</summary>
    public Task<Resultado> MarcarEnviadaAsync(string idSociedad, int idRemesa, Actor actor) =>
        CambiarEstadoAsync(idSociedad, idRemesa, [EstadosRemesaSepa.Generada], EstadosRemesaSepa.Enviada, actor,
            "Solo se marca como enviada una remesa generada.", "FechaEnvio = ?, ");

    /// <summary>Vuelve a borrador una remesa generada o enviada que aún no se ha cargado: sus facturas se pueden poner en otra.</summary>
    public Task<Resultado> VolverABorradorAsync(string idSociedad, int idRemesa, Actor actor) =>
        CambiarEstadoAsync(idSociedad, idRemesa, [EstadosRemesaSepa.Generada, EstadosRemesaSepa.Enviada], EstadosRemesaSepa.Borrador, actor,
            "Solo vuelve a borrador una remesa generada o enviada que aún no se ha cargado (su línea N43 no se ha explotado).", null);

    /// <summary>
    /// «Esta factura ya se ha cobrado» (propietario 2026-12-12): marca a mano facturas SEPA pendientes como cobradas aunque no estén
    /// casadas con un cobro N43 (las de antes de conciliar con N43). No hace asiento: solo dejan de proponerse en las remesas y en la
    /// conciliación N43. Una factura en una remesa generada o enviada sin cargar no se marca. Devuelve cuántas se han marcado.
    /// </summary>
    public async Task<Resultado<int>> MarcarCobradasAsync(string idSociedad, IReadOnlyCollection<int> idsFacturas, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(idsFacturas);
        ArgumentNullException.ThrowIfNull(actor);
        var ahora = _reloj.Ahora;
        return await bd.EnTransaccionAsync(async s =>
        {
            var facturas = (await FacturasAsync(s, idSociedad, null, true)).ToDictionary(f => f.IdFactura);
            var n = 0;
            foreach (var id in idsFacturas.Distinct())
            {
                if (!facturas.TryGetValue(id, out var f))
                    return Resultado<int>.Fallo(new Error("Remesa.FacturaNoPendiente", "Una de las facturas ya no está pendiente de cobro o ya no es SEPA.", null,
                        "Se ha cambiado desde otro puesto.", "Pulsa «Actualizar» y vuelve a elegirlas."));
                if (f.EnOtraRemesa is { } otra)
                    return Resultado<int>.Fallo(new Error("Remesa.FacturaEnOtra", $"La factura {f.Numero} está en la remesa {otra}, que aún no se ha cargado.", f.Numero,
                        "Una factura que va en una remesa no se puede dar por cobrada aparte.", $"Si no se va a cobrar con esa remesa, vuelve antes la remesa {otra} a borrador."));
                if (f.MarcaCobrada is not null) continue;
                await s.EjecutarAsync("INSERT INTO FacturasMarcadasCobradas (IdFactura, FechaMarca, Operador) VALUES (?, ?, ?)", id, ahora, actor.Nombre);
                n++;
            }
            return Resultado<int>.Correcto(n);
        });
    }

    /// <summary>«Quitar la marca de cobrada»: las facturas vuelven a estar pendientes de cobro. Devuelve cuántas tenían la marca.</summary>
    public Task<int> QuitarMarcaCobradaAsync(IReadOnlyCollection<int> idsFacturas)
    {
        ArgumentNullException.ThrowIfNull(idsFacturas);
        return bd.EnTransaccionAsync(async s =>
        {
            var n = 0;
            foreach (var id in idsFacturas.Distinct()) n += await s.EjecutarAsync("DELETE FROM FacturasMarcadasCobradas WHERE IdFactura = ?", id);
            return n;
        });
    }

    /// <summary>Borra un borrador con sus recibos.</summary>
    public async Task<Resultado> BorrarBorradorAsync(string idSociedad, int idRemesa)
    {
        return await bd.EnTransaccionAsync(async s =>
        {
            if (await RemesaAsync(s, idSociedad, idRemesa) is not { Estado: EstadosRemesaSepa.Borrador })
                return Resultado.Fallo(new Error("Remesa.NoBorrador", "Solo se borran los borradores.", null, null, "Para quitar una remesa generada, vuélvela antes a borrador."));
            await s.EjecutarAsync("DELETE FROM RecibosSEPA WHERE IdRemesaSEPA = ?", idRemesa);
            await s.EjecutarAsync("DELETE FROM RemesasSEPA WHERE IdRemesaSEPA = ?", idRemesa);
            return Resultado.Correcto();
        });
    }

    private async Task<Resultado> CambiarEstadoAsync(string idSociedad, int idRemesa, string[] desde, string a, Actor actor, string motivo, string? fecha)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var ahora = _reloj.Ahora;
        return await bd.EnTransaccionAsync(async s =>
        {
            var rem = await RemesaAsync(s, idSociedad, idRemesa);
            if (rem is null || !desde.Contains(rem.Estado) || rem.LineaN43 is not null)
                return Resultado.Fallo(new Error("Remesa.Estado", motivo, rem?.Numero, rem is null ? "La remesa ya no existe." : $"Está «{EstadosRemesaSepa.Texto(rem.Estado)}».",
                    "Actualiza la lista y revisa su estado."));
            if (fecha is null)
                await s.EjecutarAsync("UPDATE RemesasSEPA SET Estado = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdRemesaSEPA = ?", a, ahora, actor.Nombre, idRemesa);
            else
                await s.EjecutarAsync($"UPDATE RemesasSEPA SET Estado = ?, {fecha}FechaModificacion = ?, OperadorModificacion = ? WHERE IdRemesaSEPA = ?", a, ahora, ahora, actor.Nombre, idRemesa);
            return Resultado.Correcto();
        });
    }

    // ---------- lectura ----------

    private sealed record RemesaExistente(int Id, string Numero, string Estado, DateTime FechaCargo, int IdCuentaBancaria, int? LineaN43);

    private static Task<RemesaExistente?> RemesaAsync(ISesionDatos s, string idSociedad, int id) =>
        s.ConsultarPrimeroAsync("SELECT IdRemesaSEPA, Numero, Estado, FechaCargo, IdCuentaBancaria, LineaN43 FROM RemesasSEPA WHERE IdSociedad = ? AND IdRemesaSEPA = ?",
            f => (RemesaExistente?)new RemesaExistente(f.Entero("IdRemesaSEPA"), f.Texto("Numero") ?? "", f.Texto("Estado") ?? "", f.Fecha("FechaCargo"),
                f.Entero("IdCuentaBancaria"), f.EnteroNulo("LineaN43")), idSociedad, id);

    private static async Task<IReadOnlyList<CuentaCobroSepa>> CuentasAsync(ISesionDatos s, string idSociedad, bool todas = false) =>
        await s.ConsultarAsync("SELECT IdCuentaBancaria, Nombre, EntidadOriginal, Oficina, Cuenta, Iban FROM CuentasBancarias WHERE IdSociedad = ?" +
            (todas ? "" : " AND Activa = True AND Cuenta NOT IN ('0000000000', '0000000001')") + " ORDER BY Nombre",
            f => new CuentaCobroSepa(f.Entero("IdCuentaBancaria"),
                (f.Texto("Nombre") ?? "").Trim() is { Length: > 0 } n ? n : $"{f.Texto("EntidadOriginal")} {f.Texto("Oficina")} {f.Texto("Cuenta")}",
                IbanCuenta(f)), idSociedad);

    /// <summary>
    /// IBAN de la cuenta: el guardado o, si no lo tiene (las cuentas del ERP no lo traen), el calculado con la entidad, la oficina y la
    /// cuenta, como lo propone la ficha de la cuenta bancaria (norma43). Las ficticias de remesas y devoluciones no tienen.
    /// </summary>
    private static string? IbanCuenta(IFilaDatos f)
    {
        if (Ibanes.Normalizar(f.Texto("Iban")) is { Length: > 0 } guardado) return guardado;
        var cuenta = (f.Texto("Cuenta") ?? "").Trim();
        if (cuenta is ServicioRemesasN43.CuentaRemesas or ServicioRemesasN43.CuentaDevueltos) return null;
        return Ibanes.Normalizar(ProConta.Norma43.Cuaderno43.LectorCuaderno43.Iban((f.Texto("EntidadOriginal") ?? "").Trim(), (f.Texto("Oficina") ?? "").Trim(), cuenta));
    }

    private static async Task<(AcreedorRemesa? Acreedor, string? Falta)> AcreedorAsync(ISesionDatos s, string idSociedad, CuentaCobroSepa? cuenta)
    {
        var a = await s.ConsultarPrimeroAsync("SELECT Nombre, CIF, DireccionFiscal, CodigoPostalFiscal, PoblacionFiscal, SufijoAcreedorSepa FROM Sociedades WHERE IdSociedad = ?",
            f => (AcreedorRemesa?)new AcreedorRemesa((f.Texto("Nombre") ?? "").Trim(), (f.Texto("CIF") ?? "").Trim(), (f.Texto("SufijoAcreedorSepa") ?? "").Trim(),
                (f.Texto("DireccionFiscal") ?? "").Trim(), (f.Texto("CodigoPostalFiscal") ?? "").Trim(), (f.Texto("PoblacionFiscal") ?? "").Trim(), cuenta?.Iban ?? ""), idSociedad);
        if (a is null) return (null, "la empresa de trabajo");
        var faltan = new List<string>();
        if (a.Nombre.Length == 0) faltan.Add("el nombre de la empresa");
        if (a.Nif.Length == 0) faltan.Add("su NIF");
        if (a.Poblacion.Length == 0) faltan.Add("su población fiscal");
        if (cuenta is not null && !Ibanes.EsValido(cuenta.Iban)) faltan.Add($"el IBAN de la cuenta {cuenta.Nombre}");
        return (a, faltan.Count == 0 ? null : string.Join(", ", faltan));
    }

    /// <summary>Mandatos activos de la empresa, por cliente.</summary>
    private static async Task<IReadOnlyDictionary<int, MandatoSepaGuardado>> MandatosAsync(ISesionDatos s, string idSociedad) =>
        (await s.ConsultarAsync("SELECT IdMandatoSEPA, IdSociedad, IdCliente, Referencia, FechaFirma, OrigenFechaFirma, Iban, Tipo, Estado, FechaUltimoCargo FROM MandatosSEPA " +
            "WHERE IdSociedad = ? AND Estado = ? ORDER BY IdMandatoSEPA", RepositorioMandatosSepa.Leer, idSociedad, ValoresMandatoSepa.Activo))
            .GroupBy(m => m.IdCliente).ToDictionary(g => g.Key, g => g.Last());

    /// <summary>
    /// Facturas de venta SEPA de la empresa con número, pendientes de cobro (nunca cobradas o con el último recibo devuelto), con el
    /// intento que sería su recibo y la remesa viva en que ya estén (sin contar <paramref name="salvoRemesa"/>). Con
    /// <paramref name="conMarcadas"/>, también las marcadas a mano como cobradas, con su marca.
    /// </summary>
    private static async Task<IReadOnlyList<FacturaSepa>> FacturasAsync(ISesionDatos s, string idSociedad, int? salvoRemesa, bool conMarcadas = false)
    {
        var filas = await s.ConsultarAsync(
            "SELECT f.IdFactura, sf.Prefijo, f.NumeroFactura, f.FechaFactura, f.ImporteTotal, f.DiaDePago, f.IdCliente, f.RazonSocial, f.Nombre, c.IBAN, c.IdTercero, tt.Nombre AS Titular " +
            "FROM ((((Facturas AS f INNER JOIN SociedadesEjercicios AS se ON f.IdSociedadEjercicio = se.IdSociedadEjercicio) INNER JOIN FormasPago AS fp ON f.FormaDePago = fp.Id) " +
            "LEFT JOIN SeriesFacturacion AS sf ON f.IdSerie = sf.IdSerie) LEFT JOIN Clientes AS c ON f.IdCliente = c.IdCliente) LEFT JOIN Terceros AS tt ON c.IdTerceroTitularIban = tt.IdTercero " +
            "WHERE se.IdSociedad = ? AND fp.SEPA = True AND f.NumeroFactura IS NOT NULL AND f.EstadoFactura IN (1, 4) AND f.ImporteTotal > 0 AND f.IdCliente IS NOT NULL " +
            "AND (f.LineaN43 IS NULL OR f.LineaN43 = 0 OR f.LineaN43Devolucion > 0 OR f.IdFactura IN (SELECT IdFactura FROM RecibosSEPA WHERE Estado = 'DEVUELTO'))",
            f => (Id: f.Entero("IdFactura"), Numero: NumeroFactura(f), Fecha: f.Fecha("FechaFactura").Date, Importe: f.Decimal("ImporteTotal"), Dia: f.EnteroNulo("DiaDePago"),
                Cliente: f.Entero("IdCliente"), Nombre: Cliente(f), Iban: Ibanes.Normalizar(f.Texto("IBAN")), Tercero: f.EnteroNulo("IdTercero") ?? 0,
                Titular: (f.Texto("Titular") ?? "").Trim() is { Length: > 0 } tit ? tit : null), idSociedad);
        var intentos = await CobrosFacturasN43.IntentosPendientesAsync(s, filas.Select(f => f.Id).ToList(), conMarcadas);
        var marcas = new Dictionary<int, string>();
        if (conMarcadas)
            foreach (var x in await s.ConsultarAsync("SELECT m.IdFactura, m.FechaMarca, m.Operador FROM (FacturasMarcadasCobradas AS m INNER JOIN Facturas AS f ON m.IdFactura = f.IdFactura) " +
                         "INNER JOIN SociedadesEjercicios AS se ON f.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE se.IdSociedad = ?",
                         f => (Id: f.Entero("IdFactura"), Texto: $"el {f.Fecha("FechaMarca"):dd/MM/yyyy}" + (f.Texto("Operador") is { Length: > 0 } o ? $" por {o}" : "")), idSociedad))
                marcas[x.Id] = x.Texto;
        var vivas = (await s.ConsultarAsync("SELECT r.IdFactura, m.Numero, m.IdRemesaSEPA FROM RecibosSEPA AS r INNER JOIN RemesasSEPA AS m ON r.IdRemesaSEPA = m.IdRemesaSEPA " +
                "WHERE m.IdSociedad = ? AND m.Estado IN (?, ?) AND r.Estado = ?", f => (Id: f.Entero("IdFactura"), Numero: f.Texto("Numero") ?? "", Remesa: f.Entero("IdRemesaSEPA")),
                idSociedad, EstadosRemesaSepa.Generada, EstadosRemesaSepa.Enviada, EstadosRemesaSepa.ReciboPendiente))
            .Where(x => x.Remesa != salvoRemesa).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().Numero);
        // Subcuenta del cliente en la empresa: la del último ejercicio en que la tiene.
        var subcuentas = new Dictionary<int, string>();
        foreach (var x in await s.ConsultarAsync("SELECT ccs.IdCliente, cc.Codigo FROM (CuentasClientesSociedad AS ccs INNER JOIN CuentasContables AS cc ON ccs.IdIdentidadContable = cc.IdIdentidadContable) " +
                     "INNER JOIN SociedadesEjercicios AS se ON cc.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE ccs.IdSociedad = ? AND se.IdSociedad = ? AND ccs.Clase = 'CLIENTE' ORDER BY se.Ejercicio",
                     f => (Id: f.Entero("IdCliente"), Codigo: f.Texto("Codigo") ?? ""), idSociedad, idSociedad))
            subcuentas[x.Id] = x.Codigo;
        // Último recibo de cada factura en una remesa emitida: si se devolvió, la factura se puede volver a girar aunque la devolución aún
        // no se haya conciliado con su línea N43 (propietario 2026-12-12), salvo que se haya decidido cobrarla por otra vía.
        var ultimos = (await s.ConsultarAsync("SELECT r.IdReciboSEPA, r.IdFactura, r.Estado, r.Intento, r.MotivoDevolucion, r.Decision, r.Iban FROM RecibosSEPA AS r " +
                "INNER JOIN RemesasSEPA AS m ON r.IdRemesaSEPA = m.IdRemesaSEPA WHERE m.IdSociedad = ? AND m.Estado <> ?",
                f => (Id: f.Entero("IdReciboSEPA"), Factura: f.Entero("IdFactura"), Estado: f.Texto("Estado") ?? "", Intento: f.Entero("Intento"), Motivo: f.Texto("MotivoDevolucion"),
                    Decision: f.Texto("Decision"), Iban: f.Texto("Iban") ?? ""), idSociedad, EstadosRemesaSepa.Borrador))
            .GroupBy(x => x.Factura).ToDictionary(g => g.Key, g => g.MaxBy(x => x.Id));
        var marcadas = (await s.ConsultarAsync("SELECT IdFactura FROM FacturasMarcadasCobradas", f => f.Entero("IdFactura"))).ToHashSet();
        var r = new List<FacturaSepa>();
        foreach (var f in filas)
        {
            var u = ultimos.GetValueOrDefault(f.Id);
            var devuelta = u.Estado == EstadosRemesaSepa.ReciboDevuelto;
            if (devuelta && u.Decision == DecisionesDevolucionSepa.OtraVia) continue;
            if (marcadas.Contains(f.Id) && !conMarcadas) continue;
            var intento = Math.Max(intentos.GetValueOrDefault(f.Id), devuelta ? u.Intento + 1 : 0);
            if (intento == 0) continue;
            r.Add(new FacturaSepa(f.Id, f.Numero, f.Fecha, f.Importe, f.Dia, f.Cliente, f.Nombre, subcuentas.GetValueOrDefault(f.Cliente), f.Iban, intento,
                vivas.GetValueOrDefault(f.Id), f.Tercero, marcas.GetValueOrDefault(f.Id), devuelta ? new DevolucionAnterior(u.Motivo, u.Iban, u.Decision) : null, f.Titular));
        }
        return r;
    }

    /// <summary>Datos del fichero de una remesa guardada; null si falta el acreedor o la cuenta.</summary>
    private static async Task<RemesaFichero?> FicheroAsync(ISesionDatos s, string idSociedad, int idRemesa, string idMensaje, DateTime ahora)
    {
        if (await RemesaAsync(s, idSociedad, idRemesa) is not { } rem) return null;
        var cuenta = (await CuentasAsync(s, idSociedad, todas: true)).FirstOrDefault(c => c.Id == rem.IdCuentaBancaria);
        var (acreedor, falta) = await AcreedorAsync(s, idSociedad, cuenta);
        if (acreedor is null || falta is not null || cuenta is null) return null;
        var recibos = await s.ConsultarAsync(
            "SELECT r.IdFactura, r.IdentificadorRecibo, r.Importe, r.ReferenciaMandato, r.FechaFirmaMandato, r.Iban, r.IbanAnterior, r.NombreDeudor, sf.Prefijo, f.NumeroFactura, f.RazonSocial, f.Nombre " +
            "FROM (RecibosSEPA AS r LEFT JOIN Facturas AS f ON r.IdFactura = f.IdFactura) LEFT JOIN SeriesFacturacion AS sf ON f.IdSerie = sf.IdSerie " +
            "WHERE r.IdRemesaSEPA = ? ORDER BY r.IdentificadorRecibo",
            f => new ReciboFichero(f.Texto("IdentificadorRecibo") ?? "", f.Decimal("Importe"), NumeroFactura(f),
                (f.Texto("NombreDeudor") ?? "").Trim() is { Length: > 0 } deudor ? deudor : Cliente(f), f.Texto("ReferenciaMandato") ?? "",
                f.Fecha("FechaFirmaMandato"), f.Texto("Iban") ?? "", f.Texto("IbanAnterior")), idRemesa);
        return new RemesaFichero(rem.Numero, idMensaje, ahora, rem.FechaCargo, acreedor, recibos);
    }

    private static async Task<string> SiguienteNumeroAsync(ISesionDatos s, string idSociedad, int anio)
    {
        var numeros = await s.ConsultarAsync("SELECT Numero FROM RemesasSEPA WHERE IdSociedad = ? AND Numero LIKE ?", f => f.Texto("Numero") ?? "",
            idSociedad, string.Create(CultureInfo.InvariantCulture, $"REM-{anio}-%"));
        var ultimo = numeros.Select(n => ReglasRemesasSepa.Secuencia(n, anio) ?? 0).DefaultIfEmpty(0).Max();
        return ReglasRemesasSepa.Numero(anio, ultimo + 1);
    }

    private static string IdMensaje(string numero, DateTime ahora) => $"{numero}-{ahora:yyyyMMddHHmmss}";

    private static string NumeroFactura(IFilaDatos f) => ((f.Texto("Prefijo") ?? "").Trim() + (f.Texto("NumeroFactura") ?? "").Trim()) is { Length: > 0 } n ? n
        // Recibo de una factura eliminada después de enviar la remesa (facturacion/factura-venta 2027-01-01).
        : f.Entero("IdFactura") is var id && id < 0 ? "Factura eliminada" : id.ToString(CultureInfo.InvariantCulture);

    private static string Cliente(IFilaDatos f) => (f.Texto("RazonSocial") ?? "").Trim() is { Length: > 0 } r ? r : (f.Texto("Nombre") ?? "").Trim();

    private static async Task<Error?> EscribirAsync(string ruta, byte[] contenido, string numero)
    {
        try
        {
            if (Path.GetDirectoryName(ruta) is { Length: > 0 } carpeta) Directory.CreateDirectory(carpeta);
            await File.WriteAllBytesAsync(ruta, contenido);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return new Error("Remesa.Fichero", $"La remesa {numero} está guardada, pero no he podido escribir su fichero en {ruta}.", numero,
                ex is UnauthorizedAccessException ? "No hay permiso para escribir en esa carpeta." : "La carpeta no existe, el disco está lleno o el fichero está abierto en otro programa.",
                "En «Remesas SEPA», clic derecho sobre la remesa › «Guardar otra vez el fichero XML…» y elige otra carpeta.", ex.Message); // texto técnico: va al DetalleTecnico del error
        }
    }

    /// <summary>Texto de un importe para el operador.</summary>
    public static string Euros(decimal importe) => importe.ToString("N2", Es) + " €";
}
