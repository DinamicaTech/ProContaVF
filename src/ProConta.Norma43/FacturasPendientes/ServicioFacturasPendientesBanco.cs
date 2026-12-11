using System.Globalization;
using ProConta.Contabilidad.Mayor.Numeracion;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Busqueda;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Lineas;
using ProConta.Norma43.Similares;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.FacturasPendientes;

/// <summary>Última factura de compra registrada de un proveedor.</summary>
public sealed record UltimaFacturaBanco(int IdRegistro, string Numero, DateTime Fecha, decimal Importe)
{
    public string Texto => $"{Numero} · {Fecha:dd/MM/yyyy} · {Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €";
}

/// <summary>Un cargo de la lista con todo lo que enseña la pantalla.</summary>
public sealed record FacturaPendienteBanco(
    LineaN43 Linea, MovimientoBancoN43 Movimiento, LecturaBancoN43 Lectura, TerceroEncontrado? Tercero, UltimaFacturaBanco? Ultima,
    FacturaCompraBanco? Encontrada, ReglaEmisorSinFactura? Regla, MarcaFacturaLinea? Marca, ClasificacionFacturaBanco Clasificacion,
    PagoSinCasar? Pago = null)
{
    public SituacionFacturaBanco Situacion => Clasificacion.Situacion;

    /// <summary>Aparcada en la 555 de su banco con asiento (si no, está sin contabilizar o pagada a un proveedor).</summary>
    public bool En555 => Pago is null && Linea.EnPendientes && Linea.IdAsiento is not null;

    /// <summary>Contabilizada contra la subcuenta 40/41 de un proveedor o acreedor sin casar con ninguna de sus facturas.</summary>
    public bool EnProveedor => Pago is not null;

    /// <summary>Dónde está: sin contabilizar, aparcada en la 555 o pagada a un proveedor sin factura casada.</summary>
    public SituacionContableBanco SituacionContable =>
        Pago is not null ? SituacionContableBanco.EnProveedor : En555 ? SituacionContableBanco.En555 : SituacionContableBanco.SinContabilizar;

    public string DatosParaPedir => ClasificadorFacturasBanco.DatosParaPedir(Movimiento, Lectura);

    /// <summary>
    /// Patrón con que «No necesita factura… › Todo lo de este emisor» guarda la regla: el NIF del acreedor SEPA o, si no hay, el nombre del
    /// emisor (en PayPal, el del final del texto) si está tal cual en el texto; null si no se puede hacer regla.
    /// </summary>
    public (TipoPatronEmisor Tipo, string Patron)? PatronRegla
    {
        get
        {
            if (Lectura.NifAcreedor is { } nif) return (TipoPatronEmisor.Nif, nif);
            if (!Lectura.EmisorUtil) return null;
            var emisor = Lectura.Emisor.StartsWith("PayPal → ", StringComparison.Ordinal) ? Lectura.Emisor["PayPal → ".Length..] : Lectura.Emisor;
            var n = LectorTextoBancoN43.Normalizar(emisor);
            return n.Length >= 4 && $" {LectorTextoBancoN43.Normalizar(Movimiento.Texto)} ".Contains($" {n} ", StringComparison.Ordinal) ? (TipoPatronEmisor.Texto, n) : null;
        }
    }
}

/// <summary>Dónde está un cargo de la lista.</summary>
public enum SituacionContableBanco
{
    SinContabilizar,
    En555,
    /// <summary>Contabilizado contra la 40/41 de un proveedor o acreedor sin casar con ninguna de sus facturas.</summary>
    EnProveedor,
}

/// <summary>
/// Compras › Facturas pendientes desde el banco (compras/facturas-pendientes-desde-banco): lee los cargos N43 de la sociedad del ejercicio de
/// trabajo y del anterior que siguen sin contabilizar o aparcados en la 555 de su banco (norma43/conciliacion), y los contabilizados contra la
/// subcuenta 40/41 de un proveedor o acreedor cuyo pago no está casado con ninguna factura de la subcuenta (<see cref="PagosSinCasar"/>, con la
/// numeración de contabilidad/procesos/numerar-facturas hecha en memoria, sin grabar; sin las subcuentas de plataformas), sin los enlazados a una factura,
/// los traspasos (5729999), las remesas, las devoluciones de recibos y sus recibos, y los clasifica con <see cref="ClasificadorFacturasBanco"/>
/// usando el historial de movimientos parecidos (<see cref="ReglasSimilaresN43"/>), los terceros proveedores y acreedores, la búsqueda por importe
/// (<see cref="ReglasBusquedaImporteN43"/>) y las reglas y marcas del operador. Leer no escribe nada; las reglas y marcas van a EmisoresSinFacturaN43
/// y MarcasFacturaLineaN43, y «Enlazar» usa el enlace de <see cref="BusquedaPorImporteN43"/>. No genera asientos.
/// </summary>
/// <param name="actualizarTextos">
/// Tras enlazar, actualiza los textos del asiento de las líneas contabilizadas por ProContaVF (lo hace la conciliación, como en Líneas N43); null, no.
/// </param>
/// <param name="repasarNumeracion">
/// Tras enlazar un pago a un proveedor, repasa la numeración de facturas de su subcuenta (sociedad, ejercicio, subcuentas) para que el pago tome el
/// número de la factura enlazada; null, no.
/// </param>
/// <param name="numeracion">De dónde se leen las subcuentas 40/41 para saber qué pagos están casados; null, de la BD.</param>
public sealed class ServicioFacturasPendientesBanco(IBaseDatos bd, Func<string, IReadOnlyCollection<int>, Actor, Task>? actualizarTextos = null,
    Func<string, int, IReadOnlyCollection<string>, Actor, Task>? repasarNumeracion = null, IFuenteNumeracion? numeracion = null)
{
    private const string Tabla = "EmisoresSinFacturaN43";
    private const string TablaMarcas = "MarcasFacturaLineaN43";

    /// <summary>Años de líneas que se leen: el del ejercicio de trabajo y el anterior.</summary>
    public static IReadOnlyList<int> Anios(int ejercicio) => [ejercicio - 1, ejercicio];

    /// <summary>¿Entra el cargo en la lista? Solo cargos sin contabilizar o aparcados en la 555, sin facturas enlazadas, que no sean traspasos ni remesas.</summary>
    public static bool Entra(LineaN43 l)
    {
        ArgumentNullException.ThrowIfNull(l);
        if (!l.EsCargo || l.EsRecibo || l.Explotada || l.Especial is not null || l.Facturas is not null) return false;
        if (l.Destinos.Any(d => d.Cuenta == ServicioLineasN43.CuentaPuentePredeterminada)) return false;
        return l.IdAsiento is null || l.EnPendientes;
    }

    /// <summary>
    /// ¿Entra el cargo como pago a un proveedor sin casar? Contabilizado (no en la 555), sin facturas enlazadas, que no sea traspaso, remesa ni
    /// línea especial, y cuyo pago no está casado con ninguna factura de su subcuenta 40/41 (<paramref name="pagos"/>).
    /// </summary>
    public static bool EntraComoPago(LineaN43 l, IReadOnlyDictionary<int, PagoSinCasar> pagos)
    {
        ArgumentNullException.ThrowIfNull(l);
        ArgumentNullException.ThrowIfNull(pagos);
        if (!l.EsCargo || l.EsRecibo || l.Explotada || l.Especial is not null || l.Facturas is not null) return false;
        return l.IdAsiento is not null && !l.EnPendientes && pagos.ContainsKey(l.Id);
    }

    /// <summary>
    /// Pagos con línea N43 de las subcuentas 40 y 41 sin casar con una factura, por línea (contabilidad/procesos/numerar-facturas, en memoria).
    /// Si una línea paga a varias subcuentas, la primera; solo los de los años de <see cref="Anios"/>.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, PagoSinCasar>> PagosSinCasarAsync(string idSociedad, int ejercicio)
    {
        var subcuentas = await (numeracion ?? new FuenteNumeracionAccess(bd)).LeerAsync(idSociedad, ejercicio, ["40", "41"]);
        var anios = Anios(ejercicio);
        var r = new Dictionary<int, PagoSinCasar>();
        foreach (var p in subcuentas.SelectMany(PagosSinCasar.Buscar).Where(p => anios.Contains(p.Fecha.Year)).OrderBy(p => p.Subcuenta, StringComparer.Ordinal))
            r.TryAdd(p.IdLineaN43, p);
        return r;
    }

    public async Task<IReadOnlyList<FacturaPendienteBanco>> ListarAsync(string idSociedad, int ejercicio)
    {
        var consulta = new ConsultaLineasN43(bd);
        var todas = await consulta.LineasAsync(idSociedad, Anios(ejercicio));
        var pagos = await PagosSinCasarAsync(idSociedad, ejercicio);
        var entran = todas.Where(l => Entra(l) || EntraComoPago(l, pagos)).ToList();
        if (entran.Count == 0) return [];

        var (nombreSociedad, nifSociedad, excluidas) = await SociedadAsync(idSociedad);
        var candidatos = await new ConsultaSimilaresN43(bd).CandidatosAsync(idSociedad, ejercicio - ReglasSimilaresN43.Ejercicios, ejercicio);
        var datos = await bd.EjecutarAsync(async s => (
            ConFactura: (await s.ConsultarAsync("SELECT LineaN43 FROM FacturasCompra WHERE LineaN43 > 0", f => f.Entero("LineaN43"))).ToHashSet(),
            Terceros: await TercerosAsync(s, idSociedad),
            Compras: await ComprasAsync(s, idSociedad, entran.Min(l => l.FechaOperacion).AddDays(-ReglasBusquedaImporteN43.DiasCompra),
                entran.Max(l => l.FechaOperacion).AddDays(ReglasBusquedaImporteN43.DiasCompra + 1)),
            Ultimas: await UltimasAsync(s, idSociedad),
            Reglas: await ReglasAsync(s, idSociedad),
            Marcas: await MarcasAsync(s, entran.Select(l => l.Id).ToList())));

        // Palabras de los candidatos una sola vez (la similitud es la de Movimientos similares).
        var palabrasCandidatos = candidatos.Where(c => c.EsCargo).Select(c => (C: c, P: ReglasSimilaresN43.Palabras(c.Concepto))).ToList();
        var abonos = todas.Where(l => !l.EsCargo).Select(Movimiento).ToList();
        var nifs = nifSociedad is null ? [] : new[] { nifSociedad };
        var r = new List<FacturaPendienteBanco>(entran.Count);
        foreach (var l in entran)
        {
            var m = Movimiento(l);
            var lectura = LectorTextoBancoN43.Leer(m, nombreSociedad, nifs);
            var pago = l.IdAsiento is not null && !l.EnPendientes ? pagos.GetValueOrDefault(l.Id) : null;
            // Pagado a un proveedor: el tercero es el de su subcuenta, aunque el texto del banco no lo nombre.
            var tercero = pago is not null && TerceroDeSubcuenta(l, pago, datos.Terceros) is { } delPago
                ? new TerceroEncontrado(delPago, false, false)
                : ClasificadorFacturasBanco.BuscarTercero(m, lectura, datos.Terceros, excluidas);
            var parecidos = new List<ParecidoFacturaBanco>();
            if (ReglasSimilaresN43.Motivo(l) is null)
            {
                var palabras = ReglasSimilaresN43.Palabras(l.Concepto);
                var (desde, hasta) = ReglasSimilaresN43.Rango(l.Ejercicio);
                parecidos.AddRange(palabrasCandidatos
                    .Where(x => x.C.IdLinea != l.Id && x.C.Ejercicio >= desde && x.C.Ejercicio <= hasta)
                    .Select(x => (x.C, Porcentaje: ReglasSimilaresN43.Similitud(palabras, x.P)))
                    .Where(x => x.Porcentaje >= ClasificadorFacturasBanco.MinimoParecido)
                    .OrderByDescending(x => x.Porcentaje).ThenByDescending(x => x.C.Fecha).Take(ReglasSimilaresN43.MaximoLista)
                    .Select(x => new ParecidoFacturaBanco(x.Porcentaje, x.C.Cuenta, x.C.NombreCuenta, datos.ConFactura.Contains(x.C.IdLinea), x.C.IdIdentidadContable)));
            }
            var encontrada = ReglasBusquedaImporteN43.Elegir(l, datos.Compras).FirstOrDefault(c => !c.Enlazada) is { } c
                ? new FacturaCompraBanco(c.Documento.Id, c.Documento.Numero, c.Documento.Fecha, c.Documento.Importe, c.Documento.Tercero) : null;
            var regla = datos.Reglas.FirstOrDefault(x => x.Encaja(lectura, m.Texto));
            var marca = datos.Marcas.GetValueOrDefault(l.Id);
            var asignada = l.IdAsiento is null && l.Destinos.Count == 1 && !l.EnPendientes ? l.Destinos[0].Cuenta : null;
            var anulacion = ClasificadorFacturasBanco.Anulacion(m, lectura, abonos);
            bool? delEmisor = null;
            if (encontrada is not null)
            {
                var doc = datos.Compras.First(x => x.Id == encontrada.IdRegistro);
                if (doc.Nif is { } nifFactura && lectura.Nifs.Contains(nifFactura.Trim().ToUpperInvariant(), StringComparer.Ordinal)
                    || ClasificadorFacturasBanco.NombreEnTexto(doc.Tercero, m.Texto, excluidas)
                    || tercero is not null && (string.Equals(doc.Tercero, tercero.Tercero.Nombre, StringComparison.OrdinalIgnoreCase)
                                               || doc.Nif is { } n2 && string.Equals(n2.Trim(), tercero.Tercero.Nif?.Trim(), StringComparison.OrdinalIgnoreCase)))
                    delEmisor = true;
                else if (MismoNumero(lectura.NumeroFactura, doc.Numero)) delEmisor = true;
                else if (tercero is not null || lectura.EmisorUtil) delEmisor = false;
            }
            var clasificacion = ClasificadorFacturasBanco.Clasificar(new DatosFacturaBanco(m, lectura, tercero, parecidos, encontrada, regla, marca, anulacion, asignada, delEmisor, pago));
            var ultima = tercero is not null ? datos.Ultimas.GetValueOrDefault(tercero.Tercero.IdProveedor) : null;
            r.Add(new FacturaPendienteBanco(l, m, lectura, tercero, ultima, encontrada, regla, marca, clasificacion, pago));
        }
        return r.OrderBy(x => x.Linea.FechaOperacion).ThenBy(x => x.Linea.Id).ToList();
    }

    /// <summary>Tercero proveedor o acreedor dueño de la subcuenta a la que fue el pago (por su identidad contable en la línea); null si no tiene ficha.</summary>
    private static TerceroFacturaBanco? TerceroDeSubcuenta(LineaN43 l, PagoSinCasar pago, IReadOnlyList<TerceroFacturaBanco> terceros) =>
        l.Destinos.FirstOrDefault(d => d.Cuenta == pago.Subcuenta) is { } destino
            ? terceros.FirstOrDefault(t => t.Identidades.Contains(destino.IdIdentidadContable))
            : null;

    public static MovimientoBancoN43 Movimiento(LineaN43 l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return new(l.Id, l.FechaOperacion, l.EsCargo, l.ConceptoComun, l.Concepto, l.Importe, l.NombreBanco);
    }

    // ---------- reglas y marcas ----------

    /// <summary>Reglas aprendidas de la sociedad, de la más reciente a la más antigua.</summary>
    public Task<IReadOnlyList<ReglaEmisorSinFactura>> ReglasAsync(string idSociedad) => bd.EjecutarAsync(s => ReglasAsync(s, idSociedad));

    /// <summary>«No necesita factura… › Todo lo de este emisor»: guarda la regla (si ya hay una igual, le cambia el motivo).</summary>
    public Task<Resultado<int>> GuardarReglaAsync(string idSociedad, TipoPatronEmisor tipo, string patron, string motivo, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var p = (patron ?? "").Trim();
        if (tipo == TipoPatronEmisor.Texto) p = LectorTextoBancoN43.Normalizar(p);
        else p = p.ToUpperInvariant();
        if (p.Length < 3)
            return Task.FromResult(Resultado<int>.Fallo(new Error("FacturasBanco.PatronCorto", "El emisor no tiene un nombre ni un NIF con el que reconocerlo.", "Regla aprendida",
                "Con un texto de menos de 3 letras la regla valdría para movimientos de otros emisores.", "Marca solo esta línea con «Solo esta línea».")));
        if (p.Length > 100) p = p[..100].Trim();
        var m = Motivo(motivo);
        return bd.EnTransaccionAsync(async s =>
        {
            var tipoTexto = TipoTexto(tipo);
            var existente = await s.EscalarAsync($"SELECT IdEmisorSinFacturaN43 FROM {Tabla} WHERE IdSociedad = ? AND TipoPatron = ? AND Patron = ?", idSociedad, tipoTexto, p);
            if (existente is not null and not DBNull)
            {
                var id = Convert.ToInt32(existente, CultureInfo.InvariantCulture);
                await s.EjecutarAsync($"UPDATE {Tabla} SET Motivo = ? WHERE IdEmisorSinFacturaN43 = ?", m, id);
                return Resultado<int>.Correcto(id);
            }
            await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad, TipoPatron, Patron, Motivo, FechaHora, Operador) VALUES (?, ?, ?, ?, ?, ?)",
                idSociedad, tipoTexto, p, m, DateTime.Now, Recortar(actor.ToString(), 100));
            return Resultado<int>.Correcto(await s.UltimoIdAsync());
        });
    }

    /// <summary>Quita una regla aprendida: sus líneas vuelven a la clasificación normal.</summary>
    public Task<int> QuitarReglaAsync(string idSociedad, int id) =>
        bd.EjecutarAsync(s => s.EjecutarAsync($"DELETE FROM {Tabla} WHERE IdSociedad = ? AND IdEmisorSinFacturaN43 = ?", idSociedad, id));

    /// <summary>Marca las líneas: no necesitan factura (con el motivo) o sí la esperan aunque una regla diga que no. Sustituye la marca que tuvieran.</summary>
    public Task<int> MarcarAsync(IReadOnlyCollection<int> idsLineas, bool necesitaFactura, string? motivo, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(idsLineas);
        ArgumentNullException.ThrowIfNull(actor);
        return bd.EnTransaccionAsync(async s =>
        {
            var ahora = DateTime.Now;
            foreach (var id in idsLineas.Distinct())
            {
                await s.EjecutarAsync($"DELETE FROM {TablaMarcas} WHERE LineaN43 = ?", id);
                await s.EjecutarAsync($"INSERT INTO {TablaMarcas} (LineaN43, NecesitaFactura, Motivo, FechaHora, Operador) VALUES (?, ?, ?, ?, ?)",
                    id, necesitaFactura, necesitaFactura ? DBNull.Value : Motivo(motivo), ahora, Recortar(actor.ToString(), 100));
            }
            return idsLineas.Distinct().Count();
        });
    }

    /// <summary>Quita la marca de las líneas.</summary>
    public Task<int> QuitarMarcaAsync(IReadOnlyCollection<int> idsLineas)
    {
        ArgumentNullException.ThrowIfNull(idsLineas);
        return bd.EjecutarAsync(async s =>
        {
            var n = 0;
            foreach (var id in idsLineas.Distinct()) n += await s.EjecutarAsync($"DELETE FROM {TablaMarcas} WHERE LineaN43 = ?", id);
            return n;
        });
    }

    /// <summary>
    /// «Volver a esperar factura»: quita la marca de «no necesita» y, si una regla aprendida sigue quitando la línea, la marca como que sí espera
    /// factura (la marca manda sobre la regla).
    /// </summary>
    public async Task<int> VolverAEsperarAsync(IReadOnlyList<FacturaPendienteBanco> filas, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(filas);
        var conRegla = filas.Where(f => f.Regla is not null).Select(f => f.Linea.Id).ToList();
        var sinRegla = filas.Where(f => f.Regla is null).Select(f => f.Linea.Id).ToList();
        var n = sinRegla.Count > 0 ? await QuitarMarcaAsync(sinRegla) : 0;
        if (conRegla.Count > 0) n += await MarcarAsync(conRegla, true, null, actor);
        return n;
    }

    /// <summary>
    /// «Enlazar con la factura encontrada»: enlaza la factura con la línea como «Buscar por importe» (norma43/busqueda-por-importe) y, si la línea
    /// está contabilizada por ProContaVF, actualiza los textos de su asiento. Si es un pago a un proveedor sin casar (<paramref name="pago"/>),
    /// repasa la numeración de su subcuenta en el <paramref name="ejercicio"/> para que tome el número de la factura. La línea sale de la lista
    /// (ya tiene factura enlazada).
    /// </summary>
    public async Task<ResultadoEnlaceN43> EnlazarAsync(string idSociedad, int idLinea, int idRegistro, Actor actor, PagoSinCasar? pago = null, int ejercicio = 0)
    {
        var r = await new BusquedaPorImporteN43(bd).EnlazarAsync(idSociedad, [new CambioEnlaceN43(idLinea, TipoDocumentoN43.Compra, idRegistro, true)], actor);
        if (r.Lineas.Count > 0 && actualizarTextos is not null) await actualizarTextos(idSociedad, r.Lineas, actor);
        if (r.Lineas.Count > 0 && pago is not null && ejercicio > 0 && repasarNumeracion is not null)
            await repasarNumeracion(idSociedad, ejercicio, [pago.Subcuenta], actor);
        return r;
    }

    // ---------- lecturas ----------

    private async Task<(string? Nombre, string? Nif, IReadOnlySet<string> Excluidas)> SociedadAsync(string idSociedad) => await bd.EjecutarAsync(async s =>
    {
        var todas = await s.ConsultarAsync("SELECT IdSociedad, Nombre, CIF FROM Sociedades",
            f => (Id: (f.Texto("IdSociedad") ?? "").Trim(), Nombre: ConsultaLineasN43.Limpio(f.Texto("Nombre")), Nif: ConsultaLineasN43.Limpio(f.Texto("CIF"))?.ToUpperInvariant()));
        var propia = todas.FirstOrDefault(x => x.Id == idSociedad);
        var excluidas = todas.SelectMany(x => ReglasSimilaresN43.Palabras(x.Nombre)).ToHashSet(StringComparer.Ordinal);
        return (propia.Nombre, propia.Nif, (IReadOnlySet<string>)excluidas);
    });

    /// <summary>¿Es el número de factura del texto del banco el de la factura de compra? Se comparan sus cifras (3 o más): iguales o el de la factura termina en las del texto.</summary>
    internal static bool MismoNumero(string? delTexto, string? deLaFactura)
    {
        var a = new string((delTexto ?? "").Where(char.IsAsciiDigit).ToArray());
        var b = new string((deLaFactura ?? "").Where(char.IsAsciiDigit).ToArray());
        return a.Length >= 3 && b.Length >= 3 && (a == b || b.EndsWith(a, StringComparison.Ordinal) || a.EndsWith(b, StringComparison.Ordinal));
    }

    private static async Task<IReadOnlyList<TerceroFacturaBanco>> TercerosAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync(
            "SELECT p.IdProveedor, t.IdTercero, t.Nombre, t.RazonSocial, t.NombreComercial, t.NIF, t.Email, cps.IdIdentidadContable " +
            "FROM (CuentasProveedoresSociedad AS cps INNER JOIN Proveedores AS p ON cps.IdProveedor = p.IdProveedor) INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero " +
            "WHERE cps.IdSociedad = ?",
            f => (Proveedor: f.Entero("IdProveedor"), Tercero: f.Entero("IdTercero"), Nombre: ConsultaLineasN43.Limpio(f.Texto("RazonSocial")) ?? ConsultaLineasN43.Limpio(f.Texto("Nombre")) ?? "",
                Comercial: ConsultaLineasN43.Limpio(f.Texto("NombreComercial")), Nif: ConsultaLineasN43.Limpio(f.Texto("NIF")), Email: ConsultaLineasN43.Limpio(f.Texto("Email")),
                Identidad: f.EnteroNulo("IdIdentidadContable")), idSociedad);
        return filas.GroupBy(f => f.Tercero).Select(g =>
        {
            var x = g.First();
            return new TerceroFacturaBanco(x.Tercero, x.Proveedor, x.Nombre, x.Comercial, x.Nif, x.Email,
                g.Where(y => y.Identidad is not null).Select(y => y.Identidad!.Value).ToHashSet());
        }).Where(t => t.Nombre.Length > 0).ToList();
    }

    /// <summary>Facturas de compra de la sociedad sin enlazar en las fechas, como las lee la búsqueda por importe.</summary>
    private static async Task<IReadOnlyList<DocumentoN43>> ComprasAsync(ISesionDatos s, string idSociedad, DateTime desde, DateTime hasta) =>
        await s.ConsultarAsync(
            "SELECT fc.IdRegistro, fc.NumeroFactura, fc.Fecha, fc.ImporteTotal, fc.NIF, fc.NombreProveedorAeat, fc.Concepto, t.Nombre AS NombreTercero " +
            "FROM ((FacturasCompra AS fc INNER JOIN SociedadesEjercicios AS se ON fc.IdSociedadEjercicio = se.IdSociedadEjercicio) " +
            "LEFT JOIN Proveedores AS p ON fc.IdProveedor = p.IdProveedor) LEFT JOIN Terceros AS t ON p.IdTercero = t.IdTercero " +
            "WHERE se.IdSociedad = ? AND fc.Fecha >= ? AND fc.Fecha < ? AND (fc.LineaN43 IS NULL OR fc.LineaN43 = 0) AND (fc.Duplicada IS NULL OR fc.Duplicada = False) " +
            "AND fc.ImporteTotal IS NOT NULL",
            f => new DocumentoN43(TipoDocumentoN43.Compra, f.Entero("IdRegistro"), ConsultaLineasN43.Limpio(f.Texto("NumeroFactura")) ?? "(sin número)", f.Fecha("Fecha").Date,
                f.Decimal("ImporteTotal"), ConsultaLineasN43.Limpio(f.Texto("NIF")), ConsultaLineasN43.Limpio(f.Texto("NombreTercero")) ?? ConsultaLineasN43.Limpio(f.Texto("NombreProveedorAeat")),
                ConsultaLineasN43.Limpio(f.Texto("Concepto")), null),
            idSociedad, desde, hasta);

    /// <summary>Última factura de compra (no duplicada) de cada proveedor en la sociedad, de cualquier ejercicio.</summary>
    private static async Task<IReadOnlyDictionary<int, UltimaFacturaBanco>> UltimasAsync(ISesionDatos s, string idSociedad) =>
        (await s.ConsultarAsync(
            "SELECT fc.IdRegistro, fc.IdProveedor, fc.NumeroFactura, fc.Fecha, fc.ImporteTotal FROM FacturasCompra AS fc " +
            "LEFT JOIN SociedadesEjercicios AS se ON fc.IdSociedadEjercicio = se.IdSociedadEjercicio " +
            "WHERE (se.IdSociedad = ? OR (fc.IdSociedadEjercicio IS NULL AND fc.Sociedad = ?)) AND fc.IdProveedor IS NOT NULL AND (fc.Duplicada IS NULL OR fc.Duplicada = False)",
            f => (Proveedor: f.Entero("IdProveedor"), Factura: new UltimaFacturaBanco(f.Entero("IdRegistro"), ConsultaLineasN43.Limpio(f.Texto("NumeroFactura")) ?? "(sin número)",
                f.Fecha("Fecha").Date, f.DecimalNulo("ImporteTotal") ?? 0m)), idSociedad, idSociedad))
        .GroupBy(x => x.Proveedor)
        .ToDictionary(g => g.Key, g => g.Select(x => x.Factura).OrderByDescending(x => x.Fecha).ThenByDescending(x => x.IdRegistro).First());

    private static async Task<IReadOnlyList<ReglaEmisorSinFactura>> ReglasAsync(ISesionDatos s, string idSociedad) =>
        (await s.ConsultarAsync($"SELECT IdEmisorSinFacturaN43, TipoPatron, Patron, Motivo, FechaHora, Operador FROM {Tabla} WHERE IdSociedad = ?",
            f => new ReglaEmisorSinFactura(f.Entero("IdEmisorSinFacturaN43"),
                string.Equals((f.Texto("TipoPatron") ?? "").Trim(), "NIF", StringComparison.OrdinalIgnoreCase) ? TipoPatronEmisor.Nif : TipoPatronEmisor.Texto,
                (f.Texto("Patron") ?? "").Trim(), (f.Texto("Motivo") ?? "").Trim(), f.Fecha("FechaHora"), ConsultaLineasN43.Limpio(f.Texto("Operador"))), idSociedad))
        .OrderByDescending(r => r.FechaHora).ThenByDescending(r => r.Id).ToList();

    private static async Task<IReadOnlyDictionary<int, MarcaFacturaLinea>> MarcasAsync(ISesionDatos s, IReadOnlyList<int> lineas)
    {
        var r = new Dictionary<int, MarcaFacturaLinea>();
        foreach (var bloque in lineas.Distinct().Chunk(300))
            foreach (var m in await s.ConsultarAsync(
                         $"SELECT LineaN43, NecesitaFactura, Motivo, FechaHora, Operador FROM {TablaMarcas} WHERE LineaN43 IN ({ConsultaLineasN43.Lista(bloque)})",
                         f => new MarcaFacturaLinea(f.Entero("LineaN43"), !f.EsNulo("NecesitaFactura") && f.Logico("NecesitaFactura"), ConsultaLineasN43.Limpio(f.Texto("Motivo")),
                             f.Fecha("FechaHora"), ConsultaLineasN43.Limpio(f.Texto("Operador")))))
                r[m.IdLinea] = m;
        return r;
    }

    private static string TipoTexto(TipoPatronEmisor t) => t == TipoPatronEmisor.Nif ? "NIF" : "TEXTO";

    private static string Motivo(string? motivo) => string.IsNullOrWhiteSpace(motivo) ? "Otro" : Recortar(motivo.Trim(), 40);

    private static string Recortar(string texto, int largo) => texto.Length <= largo ? texto : texto[..largo];
}
