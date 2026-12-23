using System.Globalization;
using ProConta.Activos.Financieros;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Activos.Gestion;

/// <summary>
/// Activos financieros (activos/activos-financieros 2026-11-23 20:32 y 20:38): el instrumento (InstrumentosFinancieros, uno por ISIN y común a todas las
/// sociedades), su enlace con el activo (ActivosInversiones, con las participaciones) y las compras (OperacionesInversion, tipo 1). Ninguna operación graba
/// asientos. El coste del activo es la suma del coste de sus lotes y su fecha de compra la del primero.
/// </summary>
public sealed partial class ServicioActivos
{
    /// <summary>El activo de la sociedad que ya tiene ese ISIN, con su código; null si no hay.</summary>
    public Task<(int IdActivo, string Codigo)?> ActivoConIsinAsync(string idSociedad, string isin) => _bd.EjecutarAsync(s => s.ConsultarPrimeroAsync<(int, string)?>(
        "SELECT a.IdActivo, a.Codigo FROM (ActivosInversiones AS ai INNER JOIN Activos AS a ON ai.IdActivo = a.IdActivo) " +
        "INNER JOIN InstrumentosFinancieros AS i ON ai.IdInstrumentoFinanciero = i.IdInstrumentoFinanciero WHERE a.IdSociedad = ? AND i.Isin = ?",
        f => (f.Entero("IdActivo"), (f.Texto("Codigo") ?? "").Trim()), idSociedad, Isin.Normalizar(isin)));

    /// <summary>
    /// Un activo de tipo «Inversión financiera» se da de alta con su instrumento y su primera compra; los demás tipos, sin ellos. El ISIN debe ser válido
    /// y no estar ya en otro activo de la sociedad (para comprar más se usa «Nueva compra»). Null si todo está bien.
    /// </summary>
    private async Task<Error?> ValidarAltaInversionAsync(ContextoSociedadEjercicio ctx, AltaActivo alta, DatosActivo d, string registro)
    {
        var esInversion = TiposActivoPgc.EsInversion(d.CodigoTipo);
        if (!esInversion)
            return alta.Instrumento is null && alta.Compra is null ? null
                : new Error("Inversiones.TipoNoFinanciero", "Solo los activos de tipo «Inversión financiera» llevan ISIN y compras.", registro, null, "Elige ese tipo o quita el ISIN.");
        if (d.EsAjeno)
            return new Error("Inversiones.Ajeno", "Un activo financiero no puede ser ajeno a la sociedad: sus compras son de la sociedad.", registro, null, "Desmarca «No es de la sociedad».");
        if (alta.Instrumento is not { } i || alta.Compra is not { } c)
            return new Error("Inversiones.FaltaIsin", "Falta el ISIN o la compra del activo financiero.", registro, null, "Escribe el ISIN, busca sus datos y escribe la compra.");
        if (Isin.Error(i.Isin) is { } errorIsin) return new Error("Inversiones.IsinNoValido", errorIsin, registro, null, "Corrige el ISIN en el alta y vuelve a pulsar «Buscar».");
        if (string.IsNullOrWhiteSpace(i.Nombre)) return new Error("Inversiones.SinNombre", "Falta el nombre del instrumento.", registro, null, "Escríbelo o búscalo por su ISIN.");
        if (c.Validar(DateTime.Today) is { Count: > 0 } errores) return new Error("Inversiones.DatoNoValido", string.Join(" ", errores), registro, null, "Corrige la compra en el alta y vuelve a pulsar «Crear el activo».");
        if (await ActivoConIsinAsync(ctx.IdSociedad, i.Isin) is { } otro)
            return new Error("Inversiones.IsinRepetido", $"El ISIN {Isin.Normalizar(i.Isin)} ya es el del activo {otro.Codigo}.", registro, null,
                $"Para sumarle participaciones, cierra el alta y usa «Nueva compra…» en el menú contextual del activo {otro.Codigo}.");
        return null;
    }

    /// <summary>El instrumento y las operaciones de un activo financiero; null si el activo no lo es.</summary>
    public Task<InversionDeActivo?> InversionAsync(int idActivo) => _bd.EjecutarAsync(s => InversionAsync(s, idActivo));

    private static async Task<InversionDeActivo?> InversionAsync(ISesionDatos s, int idActivo)
    {
        var i = await s.ConsultarPrimeroAsync(
            "SELECT i.IdInstrumentoFinanciero, i.Isin, i.Nombre, i.Ticker, i.TickerEodhd, i.Bolsa, i.MonedaCotizacion, i.TipoInstrumento, i.OrigenDatos, ai.ParticipacionesActuales " +
            "FROM ActivosInversiones AS ai INNER JOIN InstrumentosFinancieros AS i ON ai.IdInstrumentoFinanciero = i.IdInstrumentoFinanciero WHERE ai.IdActivo = ?",
            f => (Id: f.Entero("IdInstrumentoFinanciero"), Participaciones: f.DecimalNulo("ParticipacionesActuales") ?? 0m,
                Datos: new DatosInstrumento((f.Texto("Isin") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim(), Vacio(f.Texto("Ticker")), Vacio(f.Texto("TickerEodhd")),
                    Vacio(f.Texto("Bolsa")), (f.Texto("MonedaCotizacion") ?? "EUR").Trim(), (f.Texto("TipoInstrumento") ?? "").Trim(), Origen(f.Texto("OrigenDatos")))),
            idActivo);
        if (i.Datos is null) return null;
        var ops = await s.ConsultarAsync(
            "SELECT IdOperacionInversion, Tipo, FechaOperacion, Participaciones, PrecioUnitario, Moneda, TipoCambioEuro, ImporteTotalEur, Notas, LineaN43 FROM OperacionesInversion " +
            "WHERE IdActivo = ? ORDER BY FechaOperacion, IdOperacionInversion",
            f => new OperacionDeInversion(f.Entero("IdOperacionInversion"), Convert.ToInt32(f.Valor("Tipo"), CultureInfo.InvariantCulture), f.Fecha("FechaOperacion").Date,
                f.Decimal("Participaciones"), f.Decimal("PrecioUnitario"), (f.Texto("Moneda") ?? "EUR").Trim(), f.Decimal("TipoCambioEuro"), f.Decimal("ImporteTotalEur"),
                Vacio(f.Texto("Notas")), f.EnteroNulo("LineaN43")), idActivo);
        var coste = CosteMedioInversion.Calcular(ops.Select(Movimiento));
        return new InversionDeActivo(idActivo, i.Id, i.Datos, i.Participaciones,
            ops.Select(o => o.EsVenta ? o with { CosteVendido = coste.CosteVendido.GetValueOrDefault(o.IdOperacion) } : o).ToList());
    }

    private static MovimientoCoste Movimiento(OperacionDeInversion o) => new(o.IdOperacion, o.Tipo, o.Fecha, o.Participaciones, o.ImporteTotalEur);

    private static FuenteCotizacion Origen(string? texto) => (texto ?? "").Trim().ToUpperInvariant() switch
    {
        "EODHD" => FuenteCotizacion.Eodhd,
        "MANUAL" => FuenteCotizacion.Manual,
        _ => FuenteCotizacion.Yahoo,
    };

    /// <summary>
    /// Dentro del alta: el instrumento (lo reutiliza si ya existe por ISIN, poniéndole al día nombre, símbolos y bolsa), su enlace con el activo y la
    /// primera compra.
    /// </summary>
    private static async Task AltaInversionAsync(ISesionDatos s, int idActivo, DatosInstrumento instrumento, CompraInversion compra)
    {
        var isin = Isin.Normalizar(instrumento.Isin);
        var idInstrumento = await s.EscalarAsync("SELECT IdInstrumentoFinanciero FROM InstrumentosFinancieros WHERE Isin = ?", isin) is { } v and not DBNull
            ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : (int?)null;
        var nombre = Recortar(instrumento.Nombre, 255);
        var origen = instrumento.Origen.ToString().ToUpperInvariant();
        if (idInstrumento is int id)
        {
            await s.EjecutarAsync("UPDATE InstrumentosFinancieros SET Nombre = ?, Ticker = ?, TickerEodhd = ?, Bolsa = ?, MonedaCotizacion = ?, TipoInstrumento = ?, OrigenDatos = ?, " +
                "EstaActivo = True WHERE IdInstrumentoFinanciero = ?",
                nombre, Recortar(instrumento.TickerYahoo, 30), Recortar(instrumento.TickerEodhd, 40), Recortar(instrumento.Bolsa, 60), Moneda(instrumento.Moneda),
                Recortar(instrumento.TipoInstrumento, 40) ?? "OTRO", origen, id);
        }
        else
        {
            await s.EjecutarAsync("INSERT INTO InstrumentosFinancieros (Nombre, Isin, Ticker, TipoInstrumento, MonedaCotizacion, UrlInformacion, EsCandidato, EstaActivo, " +
                "TickerEodhd, Bolsa, OrigenDatos) VALUES (?, ?, ?, ?, ?, ?, False, True, ?, ?, ?)",
                nombre, isin, Recortar(instrumento.TickerYahoo, 30), Recortar(instrumento.TipoInstrumento, 40) ?? "OTRO", Moneda(instrumento.Moneda),
                instrumento.TickerYahoo is { Length: > 0 } t ? Recortar(UrlsCotizaciones.FichaYahoo(t), 255) : null,
                Recortar(instrumento.TickerEodhd, 40), Recortar(instrumento.Bolsa, 60), origen);
            idInstrumento = await s.UltimoIdAsync();
        }
        await s.EjecutarAsync("INSERT INTO ActivosInversiones (IdActivo, IdInstrumentoFinanciero, ParticipacionesActuales) VALUES (?, ?, ?)", idActivo, idInstrumento, 0m);
        await InsertarCompraAsync(s, idActivo, idInstrumento.Value, compra);
        await RecalcularInversionAsync(s, idActivo, cambiarVersion: false);
    }

    /// <summary>
    /// «Nueva compra» de un activo financiero (2026-11-23 20:32): una operación de compra más, sin pedir el ISIN; suma participaciones y coste al activo.
    /// No graba asientos.
    /// </summary>
    public async Task<Resultado<int>> NuevaCompraAsync(ContextoSociedadEjercicio ctx, int idActivo, CompraInversion compra)
    {
        var registro = $"Activo {idActivo}";
        if (!await PuedeAsync()) return Resultado<int>.Fallo(SinPermiso(registro));
        if (compra.Validar(DateTime.Today) is { Count: > 0 } errores)
            return Resultado<int>.Fallo(errores.Select(e => new Error("Inversiones.DatoNoValido", e, registro, null, "Corrige ese dato en el formulario y vuelve a guardar.")));
        return await _bd.EnTransaccionAsync(async s =>
        {
            var activo = await s.ConsultarPrimeroAsync("SELECT a.Codigo, a.FechaBaja, ai.IdInstrumentoFinanciero FROM Activos AS a INNER JOIN ActivosInversiones AS ai ON a.IdActivo = ai.IdActivo " +
                "WHERE a.IdActivo = ? AND a.IdSociedad = ?", f => (Codigo: (f.Texto("Codigo") ?? "").Trim(), Baja: f.FechaNula("FechaBaja"), Instrumento: f.Entero("IdInstrumentoFinanciero")),
                idActivo, ctx.IdSociedad);
            if (activo.Codigo is null)
                return Resultado<int>.Fallo(new Error("Inversiones.NoEsFinanciero", "Este activo no es un activo financiero (no tiene ISIN): no se le pueden añadir compras.", registro, null,
                    "Elige un activo de tipo «Inversión financiera»."));
            if (activo.Baja is not null)
                return Resultado<int>.Fallo(new Error("Inversiones.DeBaja", $"El activo {activo.Codigo} está de baja: no se le pueden añadir compras.", $"Activo {activo.Codigo}",
                    "Un activo de baja ya no admite movimientos.", "Si la baja no es correcta, usa «Deshacer la baja…» en el menú contextual del listado de activos y vuelve a anotar la compra."));
            var id = await InsertarCompraAsync(s, idActivo, activo.Instrumento, compra);
            await RecalcularInversionAsync(s, idActivo, cambiarVersion: true);
            return Resultado<int>.Correcto(id);
        });
    }

    /// <summary>
    /// Cambia el coste total de un lote con el importe que confirma el bróker (2026-11-23 20:32, B) y recalcula el coste del activo. No toca el precio
    /// del proveedor guardado en la operación.
    /// </summary>
    public async Task<Resultado<bool>> CambiarCosteLoteAsync(ContextoSociedadEjercicio ctx, int idOperacion, decimal importeTotalEur)
    {
        var registro = $"Operación {idOperacion}";
        if (!await PuedeAsync()) return Resultado<bool>.Fallo(SinPermiso(registro));
        if (importeTotalEur <= 0m)
            return Resultado<bool>.Fallo(new Error("Inversiones.CosteNoValido", "El importe total debe ser mayor que cero.", registro, null, "Escribe el importe que te ha confirmado el bróker."));
        if (decimal.Round(importeTotalEur, 2) != importeTotalEur)
            return Resultado<bool>.Fallo(new Error("Inversiones.CosteNoValido", "El importe total va en euros con dos decimales como mucho.", registro, null,
                "Escribe el importe con dos decimales como mucho, tal como te lo ha confirmado el bróker."));
        return await _bd.EnTransaccionAsync(async s =>
        {
            var op = await s.ConsultarPrimeroAsync("SELECT o.IdActivo, o.Tipo, o.LineaN43 FROM OperacionesInversion AS o INNER JOIN Activos AS a ON o.IdActivo = a.IdActivo " +
                "WHERE o.IdOperacionInversion = ? AND a.IdSociedad = ?",
                f => (Activo: (int?)f.Entero("IdActivo"), Tipo: Convert.ToInt32(f.Valor("Tipo"), CultureInfo.InvariantCulture), Linea: f.EnteroNulo("LineaN43")), idOperacion, ctx.IdSociedad);
            if (op.Activo is not int idActivo)
                return Resultado<bool>.Fallo(new Error("Inversiones.NoExiste", "Esa operación ya no existe.", registro, null, "Pulsa Actualizar (F5) en la ficha."));
            if (op.Linea is not null)
                return Resultado<bool>.Fallo(new Error("Inversiones.Conciliada", "Esta operación ya está conciliada con el banco: su importe es el del movimiento bancario.", registro,
                    "El asiento del banco se generó con ese importe.", "Si el importe está mal, deshaz el asiento de la línea en Líneas N43 y vuelve a conciliarla."));
            await s.EjecutarAsync("UPDATE OperacionesInversion SET ImporteTotalEur = ? WHERE IdOperacionInversion = ?", importeTotalEur, idOperacion);
            await RecalcularInversionAsync(s, idActivo, cambiarVersion: true);
            return Resultado<bool>.Correcto(true);
        });
    }

    /// <summary>
    /// Corrige la fecha de una compra (activos/activos-financieros/fecha-compra-y-nombre-del-fondo 2026-12-23): cambia la fecha de la operación y, con
    /// ella, la fecha de compra del activo (la de su primera compra). No toca asientos ni el precio guardado. No se permite si con la fecha nueva una venta
    /// vendería más participaciones de las que había, ni si cambia el coste medio de una venta ya conciliada con el banco (su asiento lo lleva grabado).
    /// </summary>
    /// <returns>Si la compra está conciliada con el banco (su asiento conserva la fecha del movimiento).</returns>
    public async Task<Resultado<bool>> CambiarFechaCompraAsync(ContextoSociedadEjercicio ctx, int idOperacion, DateTime fecha)
    {
        var registro = $"Operación {idOperacion}";
        if (!await PuedeAsync()) return Resultado<bool>.Fallo(SinPermiso(registro));
        if (fecha.Date > DateTime.Today)
            return Resultado<bool>.Fallo(new Error("Inversiones.FechaFutura", "La fecha de compra no puede ser posterior a hoy.", registro, null, "Escribe el día en que se compró, tal como sale en el extracto del bróker."));
        return await _bd.EnTransaccionAsync(async s =>
        {
            var op = await s.ConsultarPrimeroAsync("SELECT o.IdActivo, o.Tipo, o.LineaN43, a.Codigo FROM OperacionesInversion AS o INNER JOIN Activos AS a ON o.IdActivo = a.IdActivo " +
                "WHERE o.IdOperacionInversion = ? AND a.IdSociedad = ?",
                f => (Activo: (int?)f.Entero("IdActivo"), Tipo: Convert.ToInt32(f.Valor("Tipo"), CultureInfo.InvariantCulture), Linea: f.EnteroNulo("LineaN43"), Codigo: (f.Texto("Codigo") ?? "").Trim()),
                idOperacion, ctx.IdSociedad);
            if (op.Activo is not int idActivo)
                return Resultado<bool>.Fallo(new Error("Inversiones.NoExiste", "Esa operación ya no existe.", registro, null, "Pulsa Actualizar (F5) en la ficha."));
            if (op.Tipo != OperacionDeInversion.TipoCompra)
                return Resultado<bool>.Fallo(new Error("Inversiones.NoEsCompra", "Solo se puede cambiar la fecha de una compra.", registro, null, "Elige una compra en la lista de operaciones."));
            var ops = await MovimientosAsync(s, idActivo);
            var actual = ops.First(o => o.IdOperacion == idOperacion);
            if (actual.Fecha.Date == fecha.Date) return Resultado<bool>.Correcto(op.Linea is not null);
            var nuevas = ops.Select(o => o.IdOperacion == idOperacion ? o with { Fecha = fecha.Date } : o).ToList();
            var antes = CosteMedioInversion.Calcular(ops);
            var despues = CosteMedioInversion.Calcular(nuevas);
            if (despues.Descubierto && !antes.Descubierto)
            {
                var venta = PrimeraVentaDescubierta(nuevas);
                return Resultado<bool>.Fallo(new Error("Inversiones.SinParticipaciones",
                    $"Con la compra el {fecha:dd/MM/yyyy}, la venta del {venta:dd/MM/yyyy} del activo {op.Codigo} vendería más participaciones de las que había ese día.",
                    $"Activo {op.Codigo}", "Las participaciones de esa venta salían de esta compra.",
                    $"Escribe una fecha de compra que no sea posterior al {venta:dd/MM/yyyy}, o corrige antes esa venta."));
            }
            var conciliadas = await s.ConsultarAsync("SELECT IdOperacionInversion, FechaOperacion FROM OperacionesInversion WHERE IdActivo = ? AND Tipo = ? AND LineaN43 IS NOT NULL",
                f => (Id: f.Entero("IdOperacionInversion"), Fecha: f.Fecha("FechaOperacion").Date), idActivo, (byte)OperacionDeInversion.TipoVenta);
            if (conciliadas.FirstOrDefault(v => antes.CosteVendido.GetValueOrDefault(v.Id) != despues.CosteVendido.GetValueOrDefault(v.Id)) is { Id: > 0 } c)
                return Resultado<bool>.Fallo(new Error("Inversiones.VentaConciliada",
                    $"Con la compra el {fecha:dd/MM/yyyy} cambiaría el coste medio de la venta del {c.Fecha:dd/MM/yyyy}, que ya está conciliada con el banco.",
                    $"Activo {op.Codigo}", "El asiento de esa venta se grabó con el coste medio de entonces, y este cambio no toca asientos.",
                    "Deshaz el asiento de esa venta en Líneas N43, cambia la fecha de la compra y vuelve a conciliar la venta."));
            await s.EjecutarAsync("UPDATE OperacionesInversion SET FechaOperacion = ? WHERE IdOperacionInversion = ?", fecha.Date, idOperacion);
            await RecalcularInversionAsync(s, idActivo, cambiarVersion: true);
            return Resultado<bool>.Correcto(op.Linea is not null);
        });
    }

    /// <summary>Fecha de la primera venta que vende más participaciones de las que había (con el orden de <see cref="CosteMedioInversion"/>).</summary>
    private static DateTime PrimeraVentaDescubierta(IEnumerable<MovimientoCoste> ops)
    {
        var participaciones = 0m;
        foreach (var o in ops.OrderBy(o => o.Fecha.Date).ThenBy(o => o.Tipo).ThenBy(o => o.IdOperacion))
        {
            if (o.Tipo == OperacionDeInversion.TipoCompra) participaciones += o.Participaciones;
            else if (o.Tipo == OperacionDeInversion.TipoVenta)
            {
                if (o.Participaciones > participaciones) return o.Fecha;
                participaciones -= o.Participaciones;
            }
        }
        return DateTime.Today;
    }

    /// <summary>
    /// «Vender…» de un activo financiero (activos/activos-financieros 2026-11-24 09:14): participaciones (como mucho las que había en esa fecha), fecha
    /// e importe total (si no se escribe, participaciones × precio del día en euros). Las participaciones y el coste bajan a coste medio ponderado y, si
    /// no queda ninguna, el activo pasa a inactivo con la fecha de la venta (2026-11-24 09:27). No graba asientos: el de la venta sale de su línea
    /// bancaria con «Venta de activo…» en Líneas N43.
    /// </summary>
    /// <param name="importeEscrito">Si el importe total lo escribió el operador (si no, es el estimado con el precio del día).</param>
    public async Task<Resultado<int>> VenderAsync(ContextoSociedadEjercicio ctx, int idActivo, CompraInversion venta, bool importeEscrito)
    {
        var registro = $"Activo {idActivo}";
        if (!await PuedeAsync()) return Resultado<int>.Fallo(SinPermiso(registro));
        if (venta.Validar(DateTime.Today, esVenta: true) is { Count: > 0 } errores)
            return Resultado<int>.Fallo(errores.Select(e => new Error("Inversiones.DatoNoValido", e, registro, null, "Corrige ese dato en el formulario y vuelve a guardar.")));
        return await _bd.EnTransaccionAsync(async s =>
        {
            var activo = await s.ConsultarPrimeroAsync("SELECT a.Codigo, a.FechaBaja, ai.IdInstrumentoFinanciero FROM Activos AS a INNER JOIN ActivosInversiones AS ai ON a.IdActivo = ai.IdActivo " +
                "WHERE a.IdActivo = ? AND a.IdSociedad = ?", f => (Codigo: (f.Texto("Codigo") ?? "").Trim(), Baja: f.FechaNula("FechaBaja"), Instrumento: f.Entero("IdInstrumentoFinanciero")),
                idActivo, ctx.IdSociedad);
            if (activo.Codigo is null)
                return Resultado<int>.Fallo(new Error("Inversiones.NoEsFinanciero", "Este activo no es un activo financiero (no tiene ISIN): no se le pueden anotar ventas de participaciones.",
                    registro, null, "Elige un activo de tipo «Inversión financiera»."));
            if (activo.Baja is not null)
                return Resultado<int>.Fallo(new Error("Inversiones.Inactivo", $"El activo {activo.Codigo} está inactivo desde el {activo.Baja:dd/MM/yyyy}: ya no tiene participaciones que vender.",
                    $"Activo {activo.Codigo}", "Pasó a inactivo al venderse todas sus participaciones.",
                    "Si esa venta no es correcta, corrígela en la pestaña Operaciones de la ficha del activo; si lo es, no queda nada que vender."));
            var ops = await MovimientosAsync(s, idActivo);
            var antes = CosteMedioInversion.Calcular(ops.Where(o => o.Fecha.Date <= venta.Fecha.Date)).Participaciones;
            var despues = CosteMedioInversion.Calcular([.. ops, new MovimientoCoste(int.MaxValue, OperacionDeInversion.TipoVenta, venta.Fecha, venta.Participaciones, venta.ImporteTotalEur)]);
            if (venta.Participaciones > antes || despues.Descubierto)
                return Resultado<int>.Fallo(new Error("Inversiones.SinParticipaciones",
                    $"El {venta.Fecha:dd/MM/yyyy} el activo {activo.Codigo} tenía {antes.ToString("#,##0.######", CultureInfo.GetCultureInfo("es-ES"))} participaciones: no se pueden vender " +
                    $"{venta.Participaciones.ToString("#,##0.######", CultureInfo.GetCultureInfo("es-ES"))}.", $"Activo {activo.Codigo}",
                    despues.Descubierto && venta.Participaciones <= antes ? "Una venta posterior ya cuenta con esas participaciones." : null,
                    "Corrige las participaciones o la fecha de la venta."));
            var id = await InsertarOperacionAsync(s, idActivo, activo.Instrumento, venta, OperacionDeInversion.TipoVenta, importeEscrito);
            await RecalcularInversionAsync(s, idActivo, cambiarVersion: true);
            return Resultado<int>.Correcto(id);
        });
    }

    private static async Task<IReadOnlyList<MovimientoCoste>> MovimientosAsync(ISesionDatos s, int idActivo) =>
        await s.ConsultarAsync("SELECT IdOperacionInversion, Tipo, FechaOperacion, Participaciones, ImporteTotalEur FROM OperacionesInversion WHERE IdActivo = ?",
            f => new MovimientoCoste(f.Entero("IdOperacionInversion"), Convert.ToInt32(f.Valor("Tipo"), CultureInfo.InvariantCulture), f.Fecha("FechaOperacion").Date,
                f.Decimal("Participaciones"), f.Decimal("ImporteTotalEur")), idActivo);

    private static Task<int> InsertarCompraAsync(ISesionDatos s, int idActivo, int idInstrumento, CompraInversion c) =>
        InsertarOperacionAsync(s, idActivo, idInstrumento, c, OperacionDeInversion.TipoCompra, importeEscrito: false);

    private static async Task<int> InsertarOperacionAsync(ISesionDatos s, int idActivo, int idInstrumento, CompraInversion c, int tipo, bool importeEscrito)
    {
        var notas = c.Cotizacion is { } p
            ? $"Precio de {p.Origen} del {p.FechaCotizacion:dd/MM/yyyy}" + (p.Moneda == "EUR" ? "" : $"; cambio del BCE del {p.FechaCambio:dd/MM/yyyy}") + "."
            : "Precio escrito a mano.";
        if (tipo == OperacionDeInversion.TipoVenta) notas += importeEscrito ? " Importe de la venta escrito a mano." : " Importe de la venta estimado con el precio del día.";
        await s.EjecutarAsync("INSERT INTO OperacionesInversion (IdActivo, Tipo, FechaOperacion, Participaciones, PrecioUnitario, Moneda, TipoCambioEuro, GastosEur, ImporteTotalEur, Notas) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            idActivo, (byte)tipo, c.Fecha.Date, c.Participaciones, c.PrecioUnitario, Moneda(c.Moneda), c.UnidadesPorEuro, 0m, c.ImporteTotalEur, notas);
        var id = await s.UltimoIdAsync();
        if (c.Cotizacion is { } q) await GuardarCotizacionAsync(s, idInstrumento, q);
        return id;
    }

    /// <summary>Guarda en el histórico la cotización que se usó (si ya hay una de ese día, la deja).</summary>
    private static async Task GuardarCotizacionAsync(ISesionDatos s, int idInstrumento, PrecioEnEuros p)
    {
        var hay = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM CotizacionesInstrumentoFinanciero WHERE IdInstrumentoFinanciero = ? AND FechaCotizacion = ?",
            idInstrumento, p.FechaCotizacion.Date), CultureInfo.InvariantCulture) > 0;
        if (!hay)
            await s.EjecutarAsync("INSERT INTO CotizacionesInstrumentoFinanciero (IdInstrumentoFinanciero, FechaCotizacion, Precio, Moneda, Origen, FechaHoraImportacion) VALUES (?, ?, ?, ?, ?, ?)",
                idInstrumento, p.FechaCotizacion.Date, p.Precio, Moneda(p.Moneda), Recortar(p.Origen, 50), DateTime.Now);
    }

    /// <summary>
    /// Participaciones y coste del activo a coste medio ponderado (<see cref="CosteMedioInversion"/>): el coste de lo que queda es también su valor
    /// contable, y la fecha de compra la de la primera. Si ya no le quedan participaciones tras una venta, pasa a inactivo con la fecha de la última
    /// venta (activos/activos-financieros 2026-11-24 09:27). Con <paramref name="cambiarVersion"/>, sube la versión del activo para que una ficha abierta
    /// sepa que ha cambiado.
    /// </summary>
    public static async Task RecalcularInversionAsync(ISesionDatos s, int idActivo, bool cambiarVersion)
    {
        ArgumentNullException.ThrowIfNull(s);
        var ops = await MovimientosAsync(s, idActivo);
        var coste = CosteMedioInversion.Calcular(ops);
        var compras = ops.Where(o => o.Tipo == OperacionDeInversion.TipoCompra).ToList();
        DateTime? primera = compras.Count == 0 ? null : compras.Min(o => o.Fecha);
        await s.EjecutarAsync("UPDATE ActivosInversiones SET ParticipacionesActuales = ? WHERE IdActivo = ?", coste.Participaciones, idActivo);
        await s.EjecutarAsync("UPDATE Activos SET CosteAdquisicionActual = ?, ValorContable = ?, FechaAdquisicion = ?" + (cambiarVersion ? ", Version = Version + 1" : "") +
            " WHERE IdActivo = ?", coste.Coste, coste.Coste, primera, idActivo);
        var ventas = ops.Where(o => o.Tipo == OperacionDeInversion.TipoVenta).ToList();
        if (coste.Participaciones <= 0m && ventas.Count > 0)
            await s.EjecutarAsync("UPDATE Activos SET FechaBaja = ? WHERE IdActivo = ? AND FechaBaja IS NULL", ventas.Max(o => o.Fecha), idActivo);
    }

    private static string Moneda(string moneda) => ServicioCotizaciones.AMonedaIso(0m, moneda).Moneda is { Length: 3 } m ? m : moneda.Trim().ToUpperInvariant()[..Math.Min(3, moneda.Trim().Length)];

    private static string? Recortar(string? texto, int maximo)
    {
        var t = texto?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= maximo ? t : t[..maximo];
    }
}
