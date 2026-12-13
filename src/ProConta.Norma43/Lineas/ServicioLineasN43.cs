using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Lineas;

/// <summary>Resultado de una acción sobre varias líneas: las hechas y las rechazadas con su motivo.</summary>
/// <param name="Recontabilizar">Líneas hechas que ya estaban contabilizadas: su asiento hay que regenerarlo (las de ProContaVF) o sustituirlo
/// (las del ERP aparcadas en la 555 de su banco, norma43/conciliacion 2026-11-29 09:40).</param>
public sealed record ResultadoLineasN43(IReadOnlyList<int> Hechas, IReadOnlyDictionary<int, Error> Rechazadas, IReadOnlyList<int> Recontabilizar)
{
    public static ResultadoLineasN43 Fallo(IEnumerable<int> ids, Error e) => new([], ids.Distinct().ToDictionary(i => i, _ => e), []);
}

/// <summary>Palabra clave bancaria con su cuenta, para el diálogo de palabras clave de una línea.</summary>
public sealed record PalabraClaveLineaN43(int Id, string? Entidad, string? Sentido, string PalabraClave, string? PalabraClave2, int? IdIdentidadContable,
    string? Cuenta, string? NombreCuenta, int? Especial, int Usos)
{
    public bool EsRemesa => Especial == ReglasPalabrasClave.EspecialRemesa;
    public bool EsDevolucion => Especial == ReglasPalabrasClave.EspecialDevolucion;
}

/// <summary>Datos de una palabra clave nueva o modificada (Id null = nueva).</summary>
/// <param name="Sentido">Con el convenio de PalabrasClaveBancarias (el de la 572): «H» para cargos de la línea, «D» para abonos; null = los dos.</param>
public sealed record EdicionPalabraClaveN43(int? Id, string? Entidad, string? Sentido, string PalabraClave, string? PalabraClave2, int? IdIdentidadContable, int? Especial);

/// <summary>
/// Escrituras de la pantalla de líneas N43 (norma43/pantallas) que no son de la conciliación: poner la cuenta de destino a mano,
/// registrar un traspaso entre bancos contra la cuenta puente y mantener las palabras clave desde una línea. Contabilizar, deshacer y
/// actualizar textos son de <see cref="ServicioConciliacionN43"/>; la reasignación automática, de <see cref="AsignadorCuentasN43"/>.
/// </summary>
public sealed partial class ServicioLineasN43(IBaseDatos bd)
{
    /// <summary>Origen de las imputaciones puestas a mano desde la pantalla.</summary>
    public const string OrigenManual = "MANUAL";

    /// <summary>Origen de las imputaciones de un traspaso entre bancos.</summary>
    public const string OrigenTraspaso = "TRASPASO";

    /// <summary>
    /// Cuenta puente de los traspasos entre bancos propios (norma43/pantallas 2026-11-29 09:40): siempre esta, para que los dos lados del
    /// traspaso se compensen en la misma cuenta. La «cuenta puente» de la configuración de cada banco es su 555 de pendientes
    /// (<see cref="CuentaPendientesN43"/>), no la de traspasos.
    /// </summary>
    public const string CuentaPuentePredeterminada = "5729999";

    // ---------- asignar cuenta ----------

    /// <summary>
    /// Pone a las líneas la cuenta de destino indicada (identidad contable) por el importe entero del movimiento, en lugar de la que
    /// tuvieran (las imputaciones anteriores quedan DESCARTADA, sin borrarse). No se tocan las líneas contabilizadas en el ERP, las de
    /// lotes revertidos ni las de ejercicios cerrados; la cuenta tiene que existir en el ejercicio de cada línea. Las que estaban
    /// contabilizadas por ProContaVF salen en <see cref="ResultadoLineasN43.Recontabilizar"/>: su asiento ya no lleva esa cuenta.
    /// </summary>
    public Task<ResultadoLineasN43> AsignarCuentaAsync(string idSociedad, IReadOnlyCollection<int> ids, int idIdentidadContable, Actor actor) =>
        AsignarAsync(idSociedad, ids, _ => (idIdentidadContable, (string?)null), OrigenManual, actor);

    private async Task<ResultadoLineasN43> AsignarAsync(string idSociedad, IReadOnlyCollection<int> ids, Func<LineaEscritura, (int? Identidad, string? Error)> cuenta,
        string origen, Actor actor, int? idPalabra = null)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(actor);
        return await bd.EnTransaccionAsync(async s =>
        {
            var lineas = await LeerAsync(s, idSociedad, ids);
            // Del ERP se admiten, poniendo la cuenta a mano o por palabra clave, las de un asiento «de banco limpio» que no comparten con otras
            // líneas (norma43/conciliacion 2026-11-29 09:40, ampliado a cualquier contrapartida en norma43/asignacion-cuentas 2026-12-08 10:23):
            // al contabilizarlas se sustituye ese asiento.
            // El traspaso solo llega aquí con líneas sin asiento o aparcadas en la 555 (ErrorTraspaso).
            var erp = origen is OrigenManual or AsignadorCuentasN43.Origen or OrigenTraspaso ? await SustituiblesErpAsync(s, lineas.Values) : new Dictionary<int, ErpSustituible>();
            var hechas = new List<int>();
            var recontabilizar = new List<int>();
            var rechazadas = new Dictionary<int, Error>();
            foreach (var id in ids.Distinct())
            {
                if (!lineas.TryGetValue(id, out var l)) { rechazadas[id] = NoExiste(id); continue; }
                if (Bloqueo(l, erp.ContainsKey(id)) is { } e) { rechazadas[id] = e; continue; }
                var (identidad, error) = cuenta(l);
                if (identidad is not int idIdentidad)
                {
                    rechazadas[id] = new Error("Lineas.SinCuentaPuente", error ?? "No hay cuenta que asignar.", l.Rotulo, null,
                        $"Comprueba en el Plan de cuentas que la cuenta existe en el ejercicio {l.Ejercicio} (si es un traspaso, la {CuentaPuentePredeterminada}) y vuelve a intentarlo.");
                    continue;
                }
                var codigo = await CodigoAsync(s, l.IdSociedadEjercicio ?? 0, idIdentidad);
                if (codigo is null)
                {
                    rechazadas[id] = new Error("Lineas.CuentaNoEstaEnEjercicio", $"La cuenta elegida no existe en el ejercicio {l.Ejercicio}.", l.Rotulo,
                        "La cuenta de destino tiene que estar dada de alta en el ejercicio del movimiento, que es donde irá su asiento.",
                        $"Elige una cuenta del ejercicio {l.Ejercicio} o dala de alta en él (en el buscador, «Crear subcuenta…»).");
                    continue;
                }
                var esErp = erp.TryGetValue(id, out var asientoErp);
                if (esErp && ErrorErp(l, asientoErp!, codigo) is { } ef) { rechazadas[id] = ef; continue; }
                await ImputarAsync(s, l, idIdentidad, origen, idPalabra);
                hechas.Add(id);
                // Del ERP, su asiento solo se sustituye si la cuenta cambia de verdad.
                if (l.IdAsiento is not null && !(esErp && asientoErp!.SinCambio(codigo))) recontabilizar.Add(id);
            }
            return new ResultadoLineasN43(hechas, rechazadas, recontabilizar);
        });
    }

    /// <summary>
    /// Pone a la línea la cuenta indicada por el importe entero del movimiento: descarta (sin borrar) sus imputaciones vivas y añade la
    /// nueva con su origen (y la palabra clave que la puso, si la hay). No comprueba nada: lo hace quien la llama, dentro de su transacción.
    /// </summary>
    internal static async Task ImputarAsync(ISesionDatos s, LineaEscritura l, int idIdentidad, string origen, int? idPalabra = null)
    {
        await s.EjecutarAsync("UPDATE ImputacionesLineaExtractoBancario SET Estado = 'DESCARTADA' WHERE IdLineaExtractoBancario = ? AND Estado <> 'DESCARTADA'", l.Id);
        await s.EjecutarAsync(
            "INSERT INTO ImputacionesLineaExtractoBancario (IdLineaExtractoBancario, IdIdentidadContable, Rol, ImporteFirmado, Origen, Confianza, Estado, Concepto, IdCentroCoste, IdPalabraClaveBancaria) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            l.Id, idIdentidad, AsignadorCuentasN43.Rol, l.Sentido == ServicioConciliacionN43.Cargo ? l.Importe : -l.Importe, origen, null, AsignadorCuentasN43.Estado,
            l.Concepto, null, idPalabra);
    }

    /// <summary>
    /// Asiento del ERP de una línea que se puede sustituir al cambiarle la cuenta.
    /// </summary>
    /// <param name="Contrapartidas">Cuentas del asiento que no son la del banco.</param>
    /// <param name="EnPendientes">Su contrapartida es la 555 de pendientes de su banco (movimiento aparcado por el ERP).</param>
    /// <param name="TrimestreCerrado">El movimiento es de un trimestre anterior al activo.</param>
    internal sealed record ErpSustituible(IReadOnlyList<string> Contrapartidas, bool EnPendientes, bool TrimestreCerrado)
    {
        /// <summary>La cuenta nueva es la que ya lleva el asiento: no hay nada que sustituir.</summary>
        public bool SinCambio(string codigo) => Contrapartidas.Count > 0 && Contrapartidas.All(c => string.Equals(c, codigo.Trim(), StringComparison.Ordinal));
    }

    /// <summary>
    /// Líneas del ERP cuyo asiento se puede sustituir: «de banco limpio» (<see cref="AsientosErpN43.Bloqueo"/>), con la cuenta del banco de la
    /// línea y sin otras líneas en el mismo asiento (norma43/asignacion-cuentas 2026-12-08 10:23; antes solo las aparcadas en la 555).
    /// </summary>
    internal static async Task<Dictionary<int, ErpSustituible>> SustituiblesErpAsync(ISesionDatos s, IEnumerable<LineaEscritura> lineas)
    {
        var r = new Dictionary<int, ErpSustituible>();
        var erp = lineas.Where(l => l.IdAsiento is not null && !l.AsientoPropio && l.IdCuentaBancaria is not null && l.IdSociedadEjercicio is not null).ToList();
        if (erp.Count == 0) return r;
        var asientos = await AsientosErpN43.LeerAsync(s, erp.Select(l => l.IdAsiento!.Value));
        var trimestres = new Dictionary<int, int?>();
        foreach (var l in erp)
        {
            if (!asientos.TryGetValue(l.IdAsiento!.Value, out var a) || a.Lineas.Count > 1) continue;
            var banco = await IdentidadBancoAsync(s, l.IdCuentaBancaria!.Value, l.FechaMovimiento);
            if (banco is null) continue;
            var codigoBanco = await CodigoAsync(s, l.IdSociedadEjercicio!.Value, banco.Value);
            if (codigoBanco is null || AsientosErpN43.Bloqueo(a, codigoBanco) is not null) continue;
            var pendientes = await CuentaPendientesN43.IdentidadAsync(s, l.IdCuentaBancaria.Value, l.FechaMovimiento);
            var codigoPendientes = pendientes is int ip ? await CodigoAsync(s, l.IdSociedadEjercicio.Value, ip) : null;
            var contrapartidas = a.Cuentas.Select(c => (c ?? "").Trim()).Where(c => c.Length > 0 && c != codigoBanco).Distinct().ToList();
            if (!trimestres.TryGetValue(l.IdSociedadEjercicio.Value, out var trimestre))
                trimestres[l.IdSociedadEjercicio.Value] = trimestre = await s.EscalarAsync("SELECT TrimestreActivo FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?",
                    l.IdSociedadEjercicio.Value) is { } v and not DBNull ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
            var cerrado = trimestre is int t and >= 1 and <= 4 && l.FechaMovimiento < TrimestreContable.Inicio(l.Ejercicio, t);
            r[l.Id] = new ErpSustituible(contrapartidas, codigoPendientes is not null && contrapartidas.Contains(codigoPendientes), cerrado);
        }
        return r;
    }

    /// <summary>
    /// La línea está aparcada en la 555 de pendientes de su banco con un asiento provisional que se puede sustituir (norma43/pantallas
    /// 2026-12-13 14:19): el de ProContaVF contra esa 555, o el del ERP «de banco limpio», solo suyo, que lleva esa 555. Para las acciones que le
    /// ponen su cuenta buena, no cuenta como contabilizada: le cambian la cuenta y su asiento se regenera (o se sustituye) después.
    /// </summary>
    internal static async Task<bool> AparcadaSustituibleAsync(ISesionDatos s, LineaEscritura l)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(l);
        if (l.IdAsiento is null || l.IdCuentaBancaria is not int cb) return false;
        if (!l.AsientoPropio) return (await SustituiblesErpAsync(s, [l])).TryGetValue(l.Id, out var e) && e.EnPendientes;
        if (await CuentaPendientesN43.IdentidadAsync(s, cb, l.FechaMovimiento) is not int pend) return false;
        var actuales = await s.ConsultarAsync(
            "SELECT IdIdentidadContable FROM ImputacionesLineaExtractoBancario WHERE IdLineaExtractoBancario = ? AND Estado <> 'DESCARTADA'", f => f.Entero("IdIdentidadContable"), l.Id);
        return actuales.Count > 0 && actuales.All(i => i == pend);
    }

    /// <summary>
    /// Por qué no se sustituye el asiento del ERP con la cuenta nueva (null si se puede): en un trimestre cerrado, si la cuenta vieja o la
    /// nueva es fiscal (norma43/asignacion-cuentas 2026-12-08 10:23). Las aparcadas en la 555 sí, porque la conciliación reclasifica la 555.
    /// </summary>
    internal static Error? ErrorErp(LineaEscritura l, ErpSustituible e, string codigoNuevo) =>
        e.EnPendientes || !e.TrimestreCerrado || e.SinCambio(codigoNuevo) ? null
        : ProConta.Contabilidad.Asientos.ReglasAsiento.AfectaTrimestreFiscal(e.Contrapartidas.Append(codigoNuevo)) is { } fiscal
            ? new Error("Lineas.ErpTrimestreCerrado", $"Este movimiento se contabilizó en el ERP (asiento {l.IdAsiento}) en un trimestre cerrado y la {fiscal} es fiscal.", l.Rotulo,
                "Sustituir su asiento cambiaría un trimestre ya presentado.", "Corrígelo desde el Mayor con un asiento en el trimestre activo.")
            : null;

    private static async Task<int?> IdentidadBancoAsync(ISesionDatos s, int idCuentaBancaria, DateTime fecha)
    {
        var filas = await s.ConsultarAsync(
            "SELECT IdIdentidadContableBanco, FechaDesde, FechaHasta FROM ConfiguracionesContablesCuentaBancaria WHERE IdCuentaBancaria = ? ORDER BY FechaDesde DESC",
            f => (Id: f.EnteroNulo("IdIdentidadContableBanco"), Desde: f.FechaNula("FechaDesde"), Hasta: f.FechaNula("FechaHasta")), idCuentaBancaria);
        var enFecha = filas.FirstOrDefault(x => (x.Desde is null || x.Desde.Value.Date <= fecha) && (x.Hasta is null || x.Hasta.Value.Date >= fecha));
        return enFecha.Id ?? filas.FirstOrDefault(x => x.Hasta is null).Id;
    }

    private static async Task<string?> CodigoAsync(ISesionDatos s, int idSociedadEjercicio, int idIdentidad) =>
        await s.EscalarAsync("SELECT TOP 1 Codigo FROM CuentasContables WHERE IdSociedadEjercicio = ? AND IdIdentidadContable = ?", idSociedadEjercicio, idIdentidad) is string c
            ? c.Trim() : null;

    // ---------- aparcar en la 555 de pendientes ----------

    /// <summary>
    /// Primer paso de «Contabilizar pendientes» (norma43/conciliacion 2026-11-29 09:40): pone a las líneas sin cuenta la 555 de partidas
    /// pendientes de aplicación de su banco (<see cref="CuentaPendientesN43"/>) por el importe entero, con origen
    /// <see cref="CuentaPendientesN43.Origen"/>, para contabilizarlas después y tener el banco cuadrado. No toca las que ya tienen cuenta o
    /// asiento, ni las de ejercicios cerrados o lotes revertidos, ni las remesas o recibos devueltos (sus palabras clave Especial 5 y 6), que
    /// se explotan o concilian con sus facturas. Cada línea que no se puede aparcar sale en Rechazadas con su motivo.
    /// </summary>
    public async Task<ResultadoLineasN43> AparcarEnPendientesAsync(string idSociedad, IReadOnlyCollection<int> ids, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(actor);
        if (ids.Count == 0) return new ResultadoLineasN43([], new Dictionary<int, Error>(), []);
        return await bd.EnTransaccionAsync(async s =>
        {
            var lineas = await LeerAsync(s, idSociedad, ids);
            var palabras = await AsignadorCuentasN43.PalabrasAsync(s, idSociedad);
            var conCuenta = new HashSet<int>();
            var paraPalabras = new Dictionary<int, LineaN43ParaAsignar>();
            foreach (var bloque in ids.Distinct().Chunk(300))
            {
                var lista = ConsultaLineasN43.Lista(bloque);
                conCuenta.UnionWith(await s.ConsultarAsync(
                    $"SELECT DISTINCT IdLineaExtractoBancario FROM ImputacionesLineaExtractoBancario WHERE Estado <> 'DESCARTADA' AND IdLineaExtractoBancario IN ({lista})",
                    f => f.Entero("IdLineaExtractoBancario")));
                foreach (var l in await s.ConsultarAsync(
                    "SELECT l.IdLineaExtractoBancario, e.Entidad, l.Sentido, l.Importe, l.ConceptoCompleto, l.Documento, l.Referencia1, l.Referencia2 " +
                    "FROM LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario " +
                    $"WHERE l.IdLineaExtractoBancario IN ({lista})",
                    f => new LineaN43ParaAsignar(f.Entero("IdLineaExtractoBancario"), f.Texto("Entidad") ?? "", f.Texto("Sentido") ?? "", f.Decimal("Importe"),
                        f.Texto("ConceptoCompleto"), f.Texto("Documento"), f.Texto("Referencia1"), f.Texto("Referencia2"))))
                    paraPalabras[l.IdLinea] = l;
            }
            var hechas = new List<int>();
            var rechazadas = new Dictionary<int, Error>();
            foreach (var id in ids.Distinct())
            {
                if (!lineas.TryGetValue(id, out var l)) { rechazadas[id] = NoExiste(id); continue; }
                if (Bloqueo(l) is { } e) { rechazadas[id] = e; continue; }
                if (l.IdAsiento is not null || conCuenta.Contains(id))
                {
                    rechazadas[id] = new Error("Lineas.YaTieneCuenta", "Este movimiento ya tiene cuenta o asiento: no se aparca en la 555.", l.Rotulo, null,
                        "Se contabiliza con su cuenta; si la cuenta no es buena, cámbiala con «Asignar cuenta…» (F2).");
                    continue;
                }
                if (paraPalabras.TryGetValue(id, out var pl) && ReglasPalabrasClave.Elegir(pl, palabras).Palabra is { } palabra
                    && ReglasPalabrasClave.AdmiteSinCuenta(palabra.Especial))
                {
                    rechazadas[id] = palabra.EsRemesa
                        ? new Error("Lineas.EsRemesa", "Este movimiento es una remesa de recibos: no se aparca en la 555.", l.Rotulo,
                            "Las remesas se explotan en sus recibos, cada uno a la cuenta de su cliente.", "Explótala con «Explotar remesa…» o con el botón «Explotar remesas pendientes».")
                        : new Error("Lineas.EsDevolucion", "Este movimiento es un recibo devuelto: no se aparca en la 555.", l.Rotulo,
                            "Los recibos devueltos se concilian con sus facturas, que vuelven a la cuenta de su cliente.", "Concílialo con «Conciliar facturas devueltas…».");
                    continue;
                }
                if (l.IdCuentaBancaria is not int cb || await CuentaPendientesN43.IdentidadAsync(s, cb, l.FechaMovimiento) is not int pendientes)
                {
                    rechazadas[id] = new Error("Lineas.SinCuentaPendientes", $"La cuenta bancaria {l.Ccc} no tiene cuenta de partidas pendientes de aplicación (555).", l.Rotulo,
                        "Los movimientos sin cuenta se aparcan en la 555 de pendientes de su banco, que trajo la migración del ERP; este banco no la tiene.",
                        "Asígnale la cuenta a mano con «Asignar cuenta…» (F2), p. ej. una 555 de pendientes.");
                    continue;
                }
                if (await CodigoAsync(s, l.IdSociedadEjercicio!.Value, pendientes) is null)
                {
                    rechazadas[id] = new Error("Lineas.PendientesNoEstaEnEjercicio", $"La 555 de pendientes de la cuenta bancaria {l.Ccc} no existe en el ejercicio {l.Ejercicio}.", l.Rotulo,
                        "La cuenta tiene que estar dada de alta en el ejercicio del movimiento, que es donde irá su asiento.",
                        $"Dala de alta en el plan de cuentas del ejercicio {l.Ejercicio} y vuelve a intentarlo.");
                    continue;
                }
                await ImputarAsync(s, l, pendientes, CuentaPendientesN43.Origen);
                hechas.Add(id);
            }
            return new ResultadoLineasN43(hechas, rechazadas, []);
        });
    }

    // ---------- traspaso entre bancos ----------

    /// <summary>
    /// Registra dos líneas como traspaso entre cuentas bancarias de la sociedad: el cargo en un banco y el abono en el otro, por el mismo
    /// importe y sin contabilizar. Las dos van a la cuenta puente de traspasos, la <see cref="CuentaPuentePredeterminada"/> del ejercicio de
    /// cada línea, donde sus dos asientos se compensan. Se hace todo o nada.
    /// </summary>
    public async Task<ResultadoLineasN43> TraspasoAsync(string idSociedad, int idA, int idB, Actor actor)
    {
        var ids = new[] { idA, idB };
        var (lineas, aparcadas) = await bd.EjecutarAsync(async s =>
        {
            var leidas = await LeerAsync(s, idSociedad, ids);
            var en555 = new HashSet<int>();
            foreach (var l in leidas.Values)
                if (await AparcadaSustituibleAsync(s, l)) en555.Add(l.Id);
            return (leidas, en555);
        });
        if (!lineas.TryGetValue(idA, out var a) || !lineas.TryGetValue(idB, out var b))
            return ResultadoLineasN43.Fallo(ids, NoExiste(lineas.ContainsKey(idA) ? idB : idA));
        var error = ErrorTraspaso(a, b, aparcadas);
        if (error is not null) return ResultadoLineasN43.Fallo(ids, error);
        var puentes = new Dictionary<int, (int? Id, string? Error)>();
        foreach (var l in new[] { a, b }) puentes[l.Id] = await CuentaPuenteAsync(l);
        if (puentes.Values.FirstOrDefault(p => p.Id is null) is { Error: { } sinPuente })
            return ResultadoLineasN43.Fallo(ids, new Error("Lineas.SinCuentaPuente", sinPuente, null,
                "Los traspasos entre bancos propios se compensan en la cuenta puente.", $"Da de alta la {CuentaPuentePredeterminada} en el plan de cuentas del ejercicio y vuelve a intentarlo."));
        var r = await AsignarAsync(idSociedad, ids, l => puentes[l.Id], OrigenTraspaso, actor);
        if (r.Rechazadas.Count > 0 && r.Hechas.Count > 0)
            throw new InvalidOperationException("El traspaso quedó a medias."); // no ocurre: las comprobaciones son las mismas que las de AsignarAsync
        return r;
    }

    /// <summary>
    /// Por qué dos líneas no forman un traspaso entre bancos (null si sí); mismas reglas que <see cref="AccionesLineasN43"/>. Las aparcadas en la
    /// 555 de pendientes (<paramref name="aparcadas"/>) valen: su asiento provisional se regenera o se sustituye (norma43/pantallas 2026-12-13 14:19).
    /// </summary>
    internal static Error? ErrorTraspaso(LineaEscritura a, LineaEscritura b, IReadOnlySet<int>? aparcadas = null)
    {
        bool Contabilizada(LineaEscritura l) => l.IdAsiento is not null && aparcadas?.Contains(l.Id) != true;
        string? motivo = a.Sentido == b.Sentido ? "Las dos líneas son del mismo sentido: un traspaso es un cargo en un banco y un abono en el otro."
            : a.Importe != b.Importe ? "Los importes no coinciden: un traspaso mueve el mismo importe de un banco a otro."
            : a.IdCuentaBancaria == b.IdCuentaBancaria ? "Las dos líneas son de la misma cuenta bancaria."
            : Contabilizada(a) || Contabilizada(b) ? "Alguna de las dos ya está contabilizada con su cuenta."
            : null;
        if (motivo is null) return Bloqueo(a, aparcadas?.Contains(a.Id) == true) ?? Bloqueo(b, aparcadas?.Contains(b.Id) == true);
        return new Error("Lineas.NoEsTraspaso", motivo, $"{a.Rotulo} y {b.Rotulo}", null,
            "Elige el cargo de un banco y el abono del mismo importe en el otro, sin contabilizar (deshaz antes su asiento si hace falta).");
    }

    // La cuenta puente de traspasos es siempre la 5729999 (norma43/pantallas 2026-11-29 09:40): la de la configuración del banco es su 555 de
    // pendientes, y con ella cada lado del traspaso iría a una 555 distinta y no se compensarían.
    private Task<(int? Id, string? Error)> CuentaPuenteAsync(LineaEscritura l) => bd.EjecutarAsync(async s =>
    {
        var id = await s.EscalarAsync("SELECT TOP 1 IdIdentidadContable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?",
            l.IdSociedadEjercicio ?? 0, CuentaPuentePredeterminada);
        return id is null or DBNull
            ? ((int?)null, (string?)$"El ejercicio {l.Ejercicio} no tiene la cuenta puente de traspasos {CuentaPuentePredeterminada}.")
            : (Convert.ToInt32(id, CultureInfo.InvariantCulture), null);
    });

    // ---------- palabras clave ----------

    /// <summary>Palabras clave activas de la sociedad que encajan con la línea (las que la asignarían), con su cuenta y cuántas líneas asignaron.</summary>
    public async Task<IReadOnlyList<PalabraClaveLineaN43>> PalabrasQueEncajanAsync(string idSociedad, LineaN43 linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        var todas = await PalabrasAsync(idSociedad);
        var l = ParaAsignar(linea);
        return todas.Where(p => ReglasPalabrasClave.Encaja(new PalabraClaveN43(p.Id, p.Entidad, p.Sentido, p.PalabraClave, p.PalabraClave2, p.IdIdentidadContable, p.Especial), l)).ToList();
    }

    private Task<IReadOnlyList<PalabraClaveLineaN43>> PalabrasAsync(string idSociedad) => bd.EjecutarAsync(async s =>
    {
        var palabras = await s.ConsultarAsync(
            "SELECT IdPalabraClaveBancaria, Entidad, Sentido, PalabraClave, PalabraClave2, IdIdentidadContable, Especial FROM PalabrasClaveBancarias " +
            "WHERE IdSociedad = ? AND Activa = True ORDER BY IdPalabraClaveBancaria",
            f => (Id: f.Entero("IdPalabraClaveBancaria"), Entidad: ConsultaLineasN43.Limpio(f.Texto("Entidad")), Sentido: ConsultaLineasN43.Limpio(f.Texto("Sentido")),
                Palabra: f.Texto("PalabraClave") ?? "", Palabra2: ConsultaLineasN43.Limpio(f.Texto("PalabraClave2")), Identidad: f.EnteroNulo("IdIdentidadContable"),
                Especial: f.EnteroNulo("Especial")), idSociedad);
        var usos = (await s.ConsultarAsync(
                "SELECT IdPalabraClaveBancaria, COUNT(*) AS N FROM ImputacionesLineaExtractoBancario WHERE IdPalabraClaveBancaria IS NOT NULL AND Estado <> 'DESCARTADA' GROUP BY IdPalabraClaveBancaria",
                f => (Id: f.Entero("IdPalabraClaveBancaria"), N: f.Entero("N"))))
            .ToDictionary(x => x.Id, x => x.N);
        var cuentas = new Dictionary<int, (string Codigo, string Nombre)?>();
        var r = new List<PalabraClaveLineaN43>();
        foreach (var p in palabras)
        {
            (string Codigo, string Nombre)? c = null;
            if (p.Identidad is int i && !cuentas.TryGetValue(i, out c))
                cuentas[i] = c = await s.ConsultarPrimeroAsync(
                    "SELECT TOP 1 Codigo, Nombre FROM CuentasContables WHERE IdIdentidadContable = ? ORDER BY IdSociedadEjercicio DESC",
                    f => ((string Codigo, string Nombre)?)((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim()), i);
            r.Add(new PalabraClaveLineaN43(p.Id, p.Entidad, p.Sentido, p.Palabra, p.Palabra2, p.Identidad, c?.Codigo, c?.Nombre, p.Especial, usos.GetValueOrDefault(p.Id)));
        }
        return (IReadOnlyList<PalabraClaveLineaN43>)r;
    });

    /// <summary>
    /// Crea o modifica una palabra clave. Tiene que encajar con la línea desde la que se edita (su texto es un trozo literal del concepto) y
    /// llevar cuenta, salvo las de remesa. No cambia ninguna línea: para aplicarla, «Reasignar por palabras clave».
    /// </summary>
    public async Task<Resultado<int>> GuardarPalabraAsync(string idSociedad, LineaN43 linea, EdicionPalabraClaveN43 p)
    {
        ArgumentNullException.ThrowIfNull(linea);
        ArgumentNullException.ThrowIfNull(p);
        if (ValidarPalabra(linea, p) is { } e) return Resultado<int>.Fallo(e);
        return await GuardarValidadaAsync(idSociedad, p);
    }

    private Task<Resultado<int>> GuardarValidadaAsync(string idSociedad, EdicionPalabraClaveN43 p) =>
        bd.EnTransaccionAsync(async s =>
        {
            var palabra = p.PalabraClave.Trim();
            var palabra2 = string.IsNullOrWhiteSpace(p.PalabraClave2) ? null : p.PalabraClave2.Trim();
            var entidad = string.IsNullOrWhiteSpace(p.Entidad) ? null : p.Entidad.Trim();
            var sentido = string.IsNullOrWhiteSpace(p.Sentido) ? null : p.Sentido.Trim().ToUpperInvariant();
            if (p.Id is int id)
            {
                // Corregir la regla le quita la marca de revisada (mantenimiento 2026-12-08, Q1 b): lo revisado ya no es la misma regla.
                var antes = (await LeerPalabrasAsync(s, idSociedad, id)).FirstOrDefault()?.Regla;
                var cambia = antes is null || antes.Entidad != entidad || antes.Sentido != sentido || antes.PalabraClave.Trim() != palabra
                    || antes.PalabraClave2 != palabra2 || antes.IdIdentidadContable != p.IdIdentidadContable || antes.Especial != p.Especial;
                var n = await s.EjecutarAsync(
                    "UPDATE PalabrasClaveBancarias SET Entidad = ?, Sentido = ?, PalabraClave = ?, PalabraClave2 = ?, IdIdentidadContable = ?, Especial = ?" +
                    (cambia ? ", RevisadaEl = NULL, RevisadaPor = NULL" : "") + " WHERE IdPalabraClaveBancaria = ? AND IdSociedad = ?",
                    entidad, sentido, palabra, palabra2, p.IdIdentidadContable, p.Especial, id, idSociedad);
                return n == 1 ? Resultado<int>.Correcto(id)
                    : Resultado<int>.Fallo(new Error("PalabrasClave.NoExiste", "La palabra clave ya no existe.", palabra, "Se ha borrado desde otro puesto.", "Cierra el diálogo y vuelve a abrirlo."));
            }
            await s.EjecutarAsync(
                "INSERT INTO PalabrasClaveBancarias (IdSociedad, Entidad, Sentido, PalabraClave, PalabraClave2, IdIdentidadContable, Especial, Activa) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                idSociedad, entidad, sentido, palabra, palabra2, p.IdIdentidadContable, p.Especial, true);
            return Resultado<int>.Correcto(await s.UltimoIdAsync());
        });

    /// <summary>Por qué no se puede guardar la palabra clave (null si se puede).</summary>
    public static Error? ValidarPalabra(LineaN43 linea, EdicionPalabraClaveN43 p)
    {
        ArgumentNullException.ThrowIfNull(linea);
        ArgumentNullException.ThrowIfNull(p);
        if (ValidarPalabra(p, desdeLinea: true) is { } e) return e;
        var palabra = new PalabraClaveN43(p.Id ?? 0, p.Entidad, p.Sentido, p.PalabraClave, p.PalabraClave2, p.IdIdentidadContable, p.Especial);
        if (!ReglasPalabrasClave.Encaja(palabra, ParaAsignar(linea)))
            return new Error("PalabrasClave.NoEncaja", "La palabra clave no encaja con esta línea.", p.PalabraClave,
                "Su texto (y el segundo, si lo tiene) tiene que aparecer en el concepto de la línea, y el banco y el sentido tienen que ser los suyos.",
                "Elige los textos seleccionándolos en el concepto, o quita la marca de «Solo este banco» o «Solo cargos/abonos».");
        return null;
    }

    /// <summary>Por qué no se puede guardar la palabra clave, sin mirar ninguna línea (null si se puede).</summary>
    public static Error? ValidarPalabra(EdicionPalabraClaveN43 p, bool desdeLinea = false)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (ReglasPalabrasClave.Trozos(p.PalabraClave).Count == 0)
            return new Error("PalabrasClave.Vacia", "Falta el texto de la palabra clave.", null, "La palabra clave es el trozo del concepto que identifica el movimiento.",
                desdeLinea ? "Selecciona en el concepto el trozo que se repite en estos movimientos y pulsa «Usar como palabra clave»."
                    : "Escribe el trozo del concepto que se repite en estos movimientos, o cancela.");
        if (p.IdIdentidadContable is null && !ReglasPalabrasClave.AdmiteSinCuenta(p.Especial))
            return new Error("PalabrasClave.SinCuenta", "Falta la cuenta de la palabra clave.", p.PalabraClave, "Sin cuenta, la palabra clave no asigna nada.",
                desdeLinea ? "Elige la cuenta con «Elegir cuenta…»." : "Elige la cuenta con la lupa (F4).");
        return null;
    }

    /// <summary>
    /// Borra una palabra clave. Si ya asignó cuentas a alguna línea, se desactiva en lugar de borrarse (las líneas guardan qué palabra
    /// las asignó) y deja de aplicarse igual. Devuelve el texto para el operador.
    /// </summary>
    public Task<Resultado<string>> BorrarPalabraAsync(string idSociedad, int idPalabra) => bd.EnTransaccionAsync(async s =>
    {
        var usos = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ImputacionesLineaExtractoBancario WHERE IdPalabraClaveBancaria = ?", idPalabra), CultureInfo.InvariantCulture);
        var n = usos == 0
            ? await s.EjecutarAsync("DELETE FROM PalabrasClaveBancarias WHERE IdPalabraClaveBancaria = ? AND IdSociedad = ?", idPalabra, idSociedad)
            : await s.EjecutarAsync("UPDATE PalabrasClaveBancarias SET Activa = False WHERE IdPalabraClaveBancaria = ? AND IdSociedad = ?", idPalabra, idSociedad);
        if (n != 1)
            return Resultado<string>.Fallo(new Error("PalabrasClave.NoExiste", "La palabra clave ya no existe.", null, "Se ha borrado desde otro puesto.", "Cierra el diálogo y vuelve a abrirlo."));
        return Resultado<string>.Correcto(usos == 0 ? "Palabra clave borrada."
            : $"Palabra clave desactivada: ya no se aplica, pero se conserva porque asignó la cuenta de {usos} línea(s), que no cambian.");
    });

    internal static LineaN43ParaAsignar ParaAsignar(LineaN43 l) =>
        new(l.Id, l.Entidad, l.Sentido, l.Importe, l.Concepto, l.Documento, l.Referencia1, l.Referencia2);

    // ---------- lecturas ----------

    internal sealed record LineaEscritura(int Id, int? IdCuentaBancaria, string Ccc, DateTime FechaOperacion, DateTime FechaValor, string Sentido, decimal Importe,
        string? Concepto, int? IdAsiento, bool AsientoPropio, bool LoteRevertido, int? IdSociedadEjercicio, bool EjercicioCerrado)
    {
        public DateTime FechaMovimiento => ServicioConciliacionN43.FechaMovimiento(FechaOperacion, FechaValor);
        public int Ejercicio => FechaMovimiento.Year;
        public string Rotulo => $"Movimiento del {FechaOperacion:dd/MM/yyyy} de {Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €";
    }

    private static Error NoExiste(int id) => new("Lineas.NoExiste", $"No encuentro el movimiento {id}.", $"Movimiento {id}",
        "Se ha revertido su extracto o es de otra sociedad.", "Actualiza la lista (F5).");

    /// <summary>Por qué no se puede cambiar la cuenta de una línea (null si se puede).</summary>
    /// <param name="erpSustituible">La línea es del ERP con un asiento que se puede sustituir (<see cref="SustituiblesErpAsync"/>): se admite.</param>
    internal static Error? Bloqueo(LineaEscritura l, bool erpSustituible = false) =>
        l.LoteRevertido ? new Error("Lineas.LoteRevertido", "El extracto de este movimiento está revertido.", l.Rotulo, "Sus movimientos no cuentan.", "Vuelve a importar el fichero si el movimiento es bueno.")
        : l.IdSociedadEjercicio is null ? new Error("Lineas.SinEjercicio", $"La sociedad no tiene el ejercicio {l.Ejercicio}.", l.Rotulo,
            "La cuenta de destino se busca en el ejercicio del movimiento.", $"Da de alta el ejercicio {l.Ejercicio} en Parámetros y tablas › Ejercicios.")
        : l.EjercicioCerrado ? new Error("Lineas.EjercicioCerrado", $"El ejercicio {l.Ejercicio} está cerrado.", l.Rotulo, "Las líneas de un ejercicio cerrado solo se consultan.",
            "Si hay que corregir algo, reabre el ejercicio con el proceso contable autorizado.")
        : l.IdAsiento is not null && !l.AsientoPropio && !erpSustituible ? new Error("Lineas.ContabilizadaFuera", $"Este movimiento se contabilizó en el ERP (asiento {l.IdAsiento}).", l.Rotulo,
            "Ese asiento no lo generó ProContaVF y no es solo de banco (lleva IVA, una nómina, lo usa otro proceso o lo comparte con otros movimientos), así que no se sustituye desde aquí.",
            "Corrígelo desde el Mayor con una plantilla de corrección o un asiento manual.")
        : null;

    internal static async Task<Dictionary<int, LineaEscritura>> LeerAsync(ISesionDatos s, string idSociedad, IReadOnlyCollection<int> ids)
    {
        var r = new Dictionary<int, LineaEscritura>();
        var ejercicios = (await s.ConsultarAsync("SELECT IdSociedadEjercicio, Ejercicio, EjercicioCerrado FROM SociedadesEjercicios WHERE IdSociedad = ?",
                f => (Id: f.Entero("IdSociedadEjercicio"), Anio: ConsultaLineasN43.Anio(f.Texto("Ejercicio")), Cerrado: !f.EsNulo("EjercicioCerrado") && f.Logico("EjercicioCerrado")), idSociedad))
            .GroupBy(e => e.Anio).ToDictionary(g => g.Key, g => g.First());
        foreach (var bloque in ids.Distinct().Chunk(300))
        {
            var lista = ConsultaLineasN43.Lista(bloque);
            var filas = await s.ConsultarAsync(
                "SELECT l.IdLineaExtractoBancario, e.IdCuentaBancaria, e.Entidad, e.Oficina, e.Cuenta, l.FechaOperacion, l.FechaValor, l.Sentido, l.Importe, l.ConceptoCompleto, lo.Estado " +
                "FROM (LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
                "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
                $"WHERE lo.IdSociedad = ? AND l.IdLineaExtractoBancario IN ({lista})",
                f => (Id: f.Entero("IdLineaExtractoBancario"), Cuenta: f.EnteroNulo("IdCuentaBancaria"),
                    Ccc: $"{ConsultaLineasN43.Limpio(f.Texto("Entidad"))} {ConsultaLineasN43.Limpio(f.Texto("Oficina"))} {ConsultaLineasN43.Limpio(f.Texto("Cuenta"))}",
                    Op: f.Fecha("FechaOperacion").Date, Valor: f.Fecha("FechaValor").Date, Sentido: (ConsultaLineasN43.Limpio(f.Texto("Sentido")) ?? "").ToUpperInvariant(),
                    Importe: f.Decimal("Importe"), Concepto: ConsultaLineasN43.Limpio(f.Texto("ConceptoCompleto")), Revertido: f.Texto("Estado") == ServicioImportacionN43.EstadoRevertido),
                idSociedad);
            var asientos = (await s.ConsultarAsync(
                    "SELECT c.IdLineaExtractoBancario, c.IdAsiento, a.EsAutomatico, a.MotorPropietario, a.CodigoProceso, a.ClaveEjecucion " +
                    "FROM ContabilizacionesLineaExtracto AS c LEFT JOIN Asientos AS a ON c.IdAsiento = a.IdAsiento " +
                    $"WHERE c.IdLineaExtractoBancario IN ({lista}) ORDER BY c.IdContabilizacionLineaExtracto DESC",
                    f => (Linea: f.Entero("IdLineaExtractoBancario"), Asiento: f.Entero("IdAsiento"), Existe: !f.EsNulo("EsAutomatico"),
                        Propio: !f.EsNulo("EsAutomatico") && f.Logico("EsAutomatico") && f.Texto("MotorPropietario") == ServicioConciliacionN43.MotorPropietario
                            && f.Texto("CodigoProceso") == ServicioConciliacionN43.CodigoProceso
                            && f.Texto("ClaveEjecucion") == f.Entero("IdLineaExtractoBancario").ToString(CultureInfo.InvariantCulture))))
                .Where(x => x.Existe).GroupBy(x => x.Linea).ToDictionary(g => g.Key, g => g.First());
            foreach (var f in filas)
            {
                var anio = ServicioConciliacionN43.FechaMovimiento(f.Op, f.Valor).Year;
                var ej = ejercicios.TryGetValue(anio, out var e) ? e : default;
                var a = asientos.TryGetValue(f.Id, out var x) ? x : default;
                r[f.Id] = new LineaEscritura(f.Id, f.Cuenta, f.Ccc, f.Op, f.Valor, f.Sentido, f.Importe, f.Concepto, a.Linea == 0 ? null : a.Asiento, a.Propio, f.Revertido,
                    ej.Id == 0 ? null : ej.Id, ej.Cerrado);
            }
        }
        return r;
    }
}
