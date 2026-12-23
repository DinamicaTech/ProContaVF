using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Roles;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Cuentas y tipos de compras del ejercicio (SociedadesEjercicios, organizacion/sociedades-ejercicios): retenciones,
/// autorrepercusión, importación, suplidos, redondeo, tipo general y trimestre activo. Los tipos de IVA son los activos del
/// catálogo TiposDeIVA y la cuenta de IVA soportado de cada tipo no se configura: la calcula <see cref="CuentasIva"/> (serie de
/// la actividad o 4720, más el porcentaje con tres cifras; 2026-11-13 20:55).
/// </summary>
public sealed record ConfiguracionCompras(
    decimal? TipoGeneral, IReadOnlyList<decimal> Tipos, int? TrimestreActivo,
    string? RetencionServicios, string? RetencionAlquileres,
    string? IspSoportado, string? IspRepercutido,
    string? IntraSoportadoBienes, string? IntraSoportadoServicios, string? IntraRepercutidoBienes, string? IntraRepercutidoServicios,
    string? Importacion, string? Suplido, string? RedondeoGastos, string? RedondeoIngresos, string? IvaCobradoPorError = null,
    IReadOnlyList<decimal>? TodosLosTipos = null)
{
    /// <summary>
    /// Tipos que admite una factura: todos los del catálogo TiposDeIVA, activos o no, y el 0 %. Un tipo que no está no se contabiliza
    /// ni se le crea subcuenta (revision-incidencias 2026-12-09: el programa no inventa ni da de alta tipos de IVA).
    /// </summary>
    public bool TipoExiste(decimal tipo) => tipo == 0m || (TodosLosTipos ?? Tipos).Contains(tipo);

    /// <summary>El tipo general configurado o, sin configurar, el más alto de los tipos de IVA activos del catálogo (2026-11-06 12:10).</summary>
    public decimal? TipoGeneralEfectivo => TipoGeneral is > 0m ? TipoGeneral : Tipos.Count > 0 ? Tipos.Max() : null;
}

/// <summary>Estado de la exportación de una factura de compra hecha por ProContaVF.</summary>
/// <param name="Generacion">Número de lote vigente (0 el primero; sube con cada contra-asiento de un trimestre cerrado).</param>
/// <param name="IdAsiento">Asiento vigente de la factura (null: no exportada).</param>
/// <param name="IdAsientoAnulado">Asiento que anula el contra-asiento del lote vigente, si lo tiene.</param>
/// <param name="TrimestreLote">Trimestre del libro de IVA del lote vigente (null: lote vacío).</param>
/// <param name="DelErp">Contabilizada en el ERP: <paramref name="IdAsiento"/> es su asiento del ERP, que nunca se toca.</param>
public sealed record EstadoExportacionCompra(int Generacion, int? IdAsiento, int? IdAsientoAnulado, int? TrimestreLote, int? EjercicioLote, bool DelErp = false)
{
    public bool Exportada => IdAsiento is not null;
}

/// <summary>Lo que la exportación necesita del operador antes de seguir.</summary>
public enum PreguntaExportacion
{
    Ninguna,
    /// <summary>Primera exportación de un acreedor (410): ¿proveedor (400) o acreedor (410)? (2026-11-06 12:06)</summary>
    ProveedorOAcreedor,
    /// <summary>El descuadre pasa de 0,03 €: hace falta un motivo para el ajuste manual (2026-10-29 21:05).</summary>
    MotivoAjuste,
    /// <summary>
    /// Posible duplicada (compras/factura-compra 2026-12-12): mismo número del proveedor (en el ejercicio o en otro), o misma fecha y total
    /// con otro número. Hay que confirmar que no es la misma factura (propietario 11:28: avisar, no prohibir).
    /// </summary>
    PosibleDuplicada
}

/// <summary>Resultado de comprobar si una factura se puede exportar.</summary>
public sealed record ComprobacionExportacion(IReadOnlyList<Error> Errores, PreguntaExportacion Pregunta, string? Explicacion, bool TrimestreCerrado, decimal Descuadre)
{
    public bool Lista => Errores.Count == 0;
}

/// <summary>Opciones del operador para exportar.</summary>
/// <param name="EsProveedor">Respuesta a la pregunta 400/410: true pasa la 410 a una 400; false la deja como acreedor.</param>
/// <param name="MotivoAjuste">Motivo del ajuste manual de un descuadre mayor de 0,03 €.</param>
/// <param name="Masiva">En la exportación masiva no se pregunta: la factura que necesita respuesta queda pendiente.</param>
/// <param name="EnSuTrimestre">
/// Re-exportar una factura cuyo asiento es de un trimestre cerrado del ejercicio rehaciendo ese asiento en su trimestre, con su número
/// y su fecha (revision-incidencias 2026-12-04; propietario 15:07: sobrescribir el original, no añadir asientos). El del ERP o de ContaSol
/// pasa al lote de la factura. Para cuando el 303 presentado ya recogía la factura como queda ahora; después hay que repetir la
/// liquidación de ese trimestre. Sin él, contra-asiento y asiento nuevo en el trimestre activo.
/// </param>
/// <param name="NoEsDuplicada">El operador confirma que no es la misma factura que sus posibles duplicadas.</param>
public sealed record OpcionesExportacion(bool? EsProveedor = null, string? MotivoAjuste = null, bool Masiva = false, bool EnSuTrimestre = false, bool NoEsDuplicada = false);

/// <summary>Lo que ha hecho la exportación o su deshacer, para avisar al operador.</summary>
public sealed record ResultadoExportacionCompra(int? IdAsiento, int? IdContraAsiento, string Aviso, string? CuentaProveedor = null);

/// <summary>
/// Exportación de facturas de compra a la contabilidad (compras/factura-compra/contabilizacion y compras/pantallas
/// 2026-11-06 12:10 y 2026-11-07): asiento con la fecha de la factura, o el día 1 del trimestre activo si es anterior
/// (<see cref="TrimestreContable"/>), libro de IVA soportado al trimestre de esa fecha en la misma transacción,
/// re-exportar y deshacer con las reglas del trimestre activo:
/// - si el lote vigente es del trimestre activo, re-exportar lo regenera y deshacer lo anula (borra el asiento);
/// - si es de un trimestre cerrado, no se toca: se abre un lote nuevo con el contra-asiento (y el asiento nuevo al
///   re-exportar), en el trimestre activo. Re-exportar otra vez en el trimestre activo modifica esos dos.
/// Solo se exportan, re-exportan o deshacen las facturas exportadas por ProContaVF; las del ERP no se tocan.
/// </summary>
public sealed class ContabilizadorCompras(IBaseDatos bd, IMotorAsientos motor, ICatalogoCuentas cuentas, ServicioRoles roles, IReloj? reloj = null)
{
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    public const string CuentaProveedores = "400";
    public const string CuentaAcreedores = "410";

    // ---------- configuración ----------

    public Task<ConfiguracionCompras?> ConfiguracionAsync(int idSociedadEjercicio) => bd.EjecutarAsync(s => ConfiguracionAsync(s, idSociedadEjercicio));

    internal static async Task<ConfiguracionCompras?> ConfiguracionAsync(ISesionDatos s, int idSociedadEjercicio)
    {
        var tipos = await CatalogoTiposIva.ActivosAsync(s);
        var todos = await CatalogoTiposIva.TodosAsync(s);
        return await s.ConsultarPrimeroAsync(
            "SELECT TipoIVAGeneral, TrimestreActivo, " +
            "CuentaRetencionServicios, CuentaRetencionAlquileres, CuentaIVAInversionSujetoPasivoSoportado, CuentaIVAInversionSujetoPasivoRepercutido, " +
            "CuentaIVAIntracomunitarioSoportadoBienes, CuentaIVAIntracomunitarioSoportadoServicios, CuentaIVAIntracomunitarioRepercutidoBienes, " +
            "CuentaIVAIntracomunitarioRepercutidoServicios, CuentaIVAImportacion, CuentaSuplido, CuentaRedondeoGastos, CuentaRedondeoIngresos, CuentaIVACobradoPorError " +
            "FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?",
            f => new ConfiguracionCompras(f.EsNulo("TipoIVAGeneral") ? null : Math.Round((decimal)f.Doble("TipoIVAGeneral"), 2), tipos,
                f.EsNulo("TrimestreActivo") ? null : f.Entero("TrimestreActivo"),
                Texto(f, "CuentaRetencionServicios"), Texto(f, "CuentaRetencionAlquileres"),
                Texto(f, "CuentaIVAInversionSujetoPasivoSoportado"), Texto(f, "CuentaIVAInversionSujetoPasivoRepercutido"),
                Texto(f, "CuentaIVAIntracomunitarioSoportadoBienes"), Texto(f, "CuentaIVAIntracomunitarioSoportadoServicios"),
                Texto(f, "CuentaIVAIntracomunitarioRepercutidoBienes"), Texto(f, "CuentaIVAIntracomunitarioRepercutidoServicios"),
                Texto(f, "CuentaIVAImportacion"), Texto(f, "CuentaSuplido"), Texto(f, "CuentaRedondeoGastos"), Texto(f, "CuentaRedondeoIngresos"),
                Texto(f, "CuentaIVACobradoPorError"), todos),
            idSociedadEjercicio);
    }

    private static string? Texto(IFilaDatos f, string campo) => f.Texto(campo) is { } t && !string.IsNullOrWhiteSpace(t) ? t.Trim() : null;

    /// <summary>Trimestre de una fecha (1 a 4).</summary>
    public static int Trimestre(DateTime fecha) => TrimestreContable.De(fecha);

    private static string Nombre(DateTime fecha) => TrimestreContable.De(fecha) switch { 1 => "ene-mar", 2 => "abr-jun", 3 => "jul-sep", _ => "oct-dic" };

    /// <summary>
    /// Código de la actividad de IVA de cada centro de coste de la empresa (heredada por el árbol): cambiar el centro de una contabilizada
    /// sin cambiar de actividad no tiene efectos fiscales (compras/pantallas 2026-12-12).
    /// </summary>
    public async Task<IReadOnlyDictionary<int, string>> ActividadesPorCentroAsync(string idSociedad) =>
        (await new LectorActividadesIva(bd).PorCentroAsync(idSociedad)).ToDictionary(x => x.Key, x => x.Value.Codigo);

    // ---------- estado ----------

    public Task<EstadoExportacionCompra> EstadoAsync(int idRegistro) => bd.EjecutarAsync(s => EstadoAsync(s, idRegistro));

    /// <summary>
    /// Estado de la exportación. Una factura contabilizada en el ERP (Exportada sin asiento de ProContaVF ni lote) da su
    /// asiento del ERP como asiento vigente, marcado <see cref="EstadoExportacionCompra.DelErp"/>: re-exportarla o
    /// deshacerla hace siempre un contra-asiento de él (compras/pantallas 2026-11-07). Null en IdAsiento si no se encuentra.
    /// </summary>
    internal static async Task<EstadoExportacionCompra> EstadoAsync(ISesionDatos s, int idRegistro)
    {
        var fila = await s.ConsultarPrimeroAsync(
            "SELECT IdSociedadEjercicio, GeneracionExportacion, IdAsientoContable, IdAsientoAnulado, Exportada, NumeroFactura, CuentaContableProveedor FROM FacturasCompra WHERE IdRegistro = ?",
            f => (Ejercicio: f.EnteroNulo("IdSociedadEjercicio") ?? 0, Generacion: f.EnteroNulo("GeneracionExportacion") ?? 0,
                Asiento: f.EnteroNulo("IdAsientoContable"), Anulado: f.EnteroNulo("IdAsientoAnulado"), Exportada: f.Logico("Exportada"),
                Numero: f.Texto("NumeroFactura")?.Trim(), Cuenta: f.Texto("CuentaContableProveedor")?.Trim()), idRegistro);
        if (fila.Exportada && fila.Asiento is null && fila.Anulado is null && fila.Generacion == 0)
        {
            // El enlace con el asiento del ERP sale de lo grabado (número y cuenta del proveedor), no de lo que se esté editando.
            var erp = string.IsNullOrEmpty(fila.Numero) || string.IsNullOrEmpty(fila.Cuenta) ? null
                : await RepositorioFacturasCompra.AsientoErpAsync(s, fila.Ejercicio != 0 ? fila.Ejercicio : await RepositorioFacturasCompra.EjercicioDeRegistroAsync(s, idRegistro),
                    fila.Numero, fila.Cuenta);
            return new EstadoExportacionCompra(0, erp?.IdAsiento, null, null, null, DelErp: true);
        }
        // Del ERP pero ya enlazada con su asiento de ContaSol (IdAsientoContable de un asiento que no es de Compras): también es del ERP.
        // Sin esto, re-exportar hacía un asiento nuevo en el trimestre activo sin anular el de ContaSol (revision-incidencias 2026-12-04).
        if (fila.Exportada && fila.Asiento is int enlazado && fila.Anulado is null && fila.Generacion == 0
            && await s.EscalarAsync("SELECT MotorPropietario FROM Asientos WHERE IdAsiento = ?", enlazado) is var motor
            && !string.Equals(motor as string, AsientoCompra.MotorPropietario, StringComparison.Ordinal))
            return new EstadoExportacionCompra(0, enlazado, null, null, null, DelErp: true);
        var lote = AsientoCompra.Lote(idRegistro, fila.Generacion);
        // El trimestre del lote es el menor de los periodos de IVA de sus registros: si uno ya está cerrado, el lote no se toca.
        var periodos = await s.ConsultarAsync(
            "SELECT p.Numero, se.Ejercicio FROM ((Asientos AS a INNER JOIN IVASoportado AS i ON i.IdAsiento = a.IdAsiento) " +
            "INNER JOIN PeriodosIVA AS p ON p.IdPeriodoIVA = i.IdPeriodoIVA) INNER JOIN SociedadesEjercicios AS se ON se.IdSociedadEjercicio = a.IdSociedadEjercicio " +
            "WHERE a.EsAutomatico = True AND a.MotorPropietario = ? AND a.CodigoProceso = ? AND a.ClaveEjecucion = ?",
            f => (Numero: f.Entero("Numero"), Ejercicio: int.TryParse(f.Texto("Ejercicio"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var e) ? e : 0),
            lote.MotorPropietario, lote.CodigoProceso, lote.ClaveEjecucion);
        return new EstadoExportacionCompra(fila.Generacion, fila.Asiento, fila.Anulado,
            periodos.Count == 0 ? null : periodos.Min(p => p.Numero), periodos.Count == 0 ? null : periodos.Min(p => p.Ejercicio));
    }

    /// <summary>
    /// El lote vigente está en un trimestre cerrado: es de otro ejercicio o de un trimestre anterior al activo del
    /// ejercicio de la factura (<see cref="TrimestreContable.Activo"/>).
    /// </summary>
    internal static bool LoteCerrado(EstadoExportacionCompra estado, ConfiguracionCompras config, int ejercicio, DateTime hoy) =>
        estado.DelErp || estado.TrimestreLote is int t && (estado.EjercicioLote != ejercicio || t < TrimestreContable.Activo(config.TrimestreActivo, ejercicio, hoy));

    /// <summary>El asiento vigente de la factura es de un trimestre cerrado: deshacer o re-exportar harán contra-asiento.</summary>
    public async Task<bool> TrimestreCerradoAsync(FacturaCompra f)
    {
        var estado = await EstadoAsync(f.IdRegistro);
        var config = await ConfiguracionAsync(f.Ejercicio.IdSociedadEjercicio);
        return config is not null && LoteCerrado(estado, config, f.Ejercicio.Ejercicio, _reloj.Ahora.Date);
    }

    // ---------- comprobar ----------

    /// <summary>Comprueba si la factura se puede exportar (o re-exportar) y qué hay que preguntar.</summary>
    public async Task<ComprobacionExportacion> ComprobarAsync(FacturaCompra f, OpcionesExportacion? opciones = null)
    {
        opciones ??= new OpcionesExportacion();
        var r = await PrepararAsync(f, opciones);
        return r.Comprobacion;
    }

    /// <param name="PorCrear">Cuentas configuradas en parámetros que aún no existen: se crean al exportar.</param>
    private sealed record Preparacion(ComprobacionExportacion Comprobacion, CuentasCompra? Cuentas, ConfiguracionCompras? Config, EstadoExportacionCompra? Estado,
        IReadOnlyList<(string Codigo, string Nombre)>? PorCrear = null);

    private async Task<Preparacion> PrepararAsync(FacturaCompra f, OpcionesExportacion opciones)
    {
        var registro = f.Rotulo;
        var errores = new List<Error>();
        Preparacion Fallo(params Error[] e) => new(new ComprobacionExportacion([.. errores, .. e], PreguntaExportacion.Ninguna, null, false, 0m), null, null, null);

        var ctx = f.Ejercicio;
        var hoy = _reloj.Ahora.Date;
        if (f.Fecha is { } fp && fp.Year > ctx.Ejercicio)
            return Fallo(new Error("Exportar.EjercicioPosterior", $"La factura tiene fecha {fp:dd/MM/yyyy}, de un ejercicio posterior al {ctx.Ejercicio}.", registro,
                "El asiento lleva la fecha de la factura (o el día 1 del trimestre activo, si es anterior), dentro del ejercicio.", $"Expórtala desde el ejercicio {fp.Year} o corrige la fecha."));
        if (f.Fecha is { } ff && ff.Date > hoy)
            return Fallo(new Error("Exportar.FechaFutura", $"La factura tiene fecha {ff:dd/MM/yyyy}, posterior a hoy.", registro, null, "Corrige la fecha."));

        // Lo que falta en la ficha y el asistente del activo no paran la comprobación: se sigue para decir a la vez todo lo que
        // impide exportar, también las cuentas (compras/pantallas 2026-12-12). El descuadre no está aquí: se pregunta el motivo al exportar.
        var activoSinAsistente = f.EsActivo && f.IdActivo is null;
        // Marcada como activo sin terminar el asistente: la cuenta está pendiente (activos/alta-desde-compra 2026-12-09).
        if (activoSinAsistente)
            errores.Add(new Error("Exportar.ActivoSinAsistente", "La factura está marcada como activo pero falta terminar su asistente.", registro,
                "La cuenta de un activo es su subcuenta propia (o la común) y la crea el asistente al dar de alta el activo; hasta entonces la factura no tiene cuenta.",
                "Abre la factura, pulsa «Asistente…» junto a «¿Es activo?» y termínalo; si no es un activo, desmarca la casilla y elige la cuenta de gasto."));
        var pendiente = f.Pendiente().Where(p => !CuadreImportesCompra.EsPendienteImportes(p) && p is not "terminar el asistente del activo").ToList();
        if (f.ImporteTotal is not null && f.BaseImponible is null) pendiente.Add("base imponible");
        if (pendiente.Count > 0)
            errores.Add(new Error("Exportar.Incompleta", $"Falta {string.Join(", ", pendiente)}.", registro, null, "Complétalo en la ficha y vuelve a exportar."));
        if (f.Duplicada)
            return Fallo(new Error("Exportar.Duplicada", "Esta factura está marcada como duplicada.", registro, null, "Exporta la original."));

        // Duplicadas (compras/factura-compra 2026-12-12): mismo número del proveedor, o misma fecha y total; se pregunta (propietario 11:28:
        // avisar, no prohibir). Solo al exportar por primera vez: re-exportar corrige una ya contabilizada.
        IReadOnlyList<PosibleDuplicada> dudosas = [];
        if (!f.Contabilizada)
        {
            var otras = await bd.EjecutarAsync(s => RepositorioFacturasCompra.ParaDuplicadosAsync(s, ctx.IdSociedad, f.IdProveedor, f.NifProveedor));
            dudosas = ValidacionesCompra.Duplicadas(f, otras);
        }

        var estado = await EstadoAsync(f.IdRegistro);
        if (estado is { DelErp: true, IdAsiento: null })
            return Fallo(SinAsientoErp(registro));

        var config = await ConfiguracionAsync(ctx.IdSociedadEjercicio);
        if (config is null) return Fallo(new Error("Exportar.SinEjercicio", $"No encuentro el ejercicio {ctx.Ejercicio} de esta empresa.", registro,
            "La factura apunta a un ejercicio que ya no está dado de alta (o se ha borrado mientras la tenías abierta).",
            "Comprueba el ejercicio en Configuración › Parámetros y tablas › Ejercicios, cambia al ejercicio correcto y vuelve a exportar."));
        var tipoGeneral = config.TipoGeneralEfectivo;

        var porCrear = new List<(string Codigo, string Nombre)>();
        async Task<string?> Cuenta(string? codigo, string que, string? campo = null, bool obligatoria = true)
        {
            if (string.IsNullOrWhiteSpace(codigo))
            {
                if (obligatoria)
                    errores.Add(new Error("Exportar.SinCuenta", $"Falta la {que}.", campo ?? registro, null,
                        campo is null ? $"Asígnala en Configuración › Parámetros y tablas › Ejercicios, ejercicio {ctx.Ejercicio}, pestaña «Compras y ventas»: «Auto» propone la habitual y la crea si no existe." : "Complétala en la ficha."));
                return null;
            }
            var c = await cuentas.ResolverAsync(ctx, codigo.Trim());
            // Una cuenta de los parámetros del ejercicio que no existe se crea al exportar, con el nombre de su parámetro.
            if (!c.EsCorrecto && campo is null)
            {
                var nombre = que.StartsWith("cuenta de ", StringComparison.Ordinal) ? que["cuenta de ".Length..] : que;
                porCrear.Add((codigo.Trim(), char.ToUpperInvariant(nombre[0]) + nombre[1..]));
                return codigo.Trim();
            }
            if (!c.EsCorrecto)
            {
                errores.Add(new Error("Exportar.CuentaNoExiste", $"La {que} {codigo.Trim()} no existe o no admite apuntes en el ejercicio {ctx.Ejercicio}.", registro, null,
                    "Dala de alta en el plan de cuentas o corrige la configuración."));
                return null;
            }
            return c.Valor.Codigo;
        }

        // Con proveedor pero sin su cuenta en la factura (se reconoció por el NIF), la de su ficha en este ejercicio.
        if (string.IsNullOrWhiteSpace(f.CuentaContableProveedor) && await CuentaDeLaFichaAsync(f) is { } deFicha) f.CuentaContableProveedor = deFicha;
        var proveedor = await Cuenta(f.CuentaContableProveedor, "cuenta del proveedor", "proveedor");
        var gasto = await Cuenta(f.CuentaGasto, "cuenta de gasto", "gasto", obligatoria: !activoSinAsistente);
        var bases = AsientoCompra.Bases(f);
        var iva = new Dictionary<decimal, string>();
        string? retencion = null, autoS = null, autoR = null, importacion = null, suplido = null, porError = null, aranceles = null;
        IReadOnlyDictionary<decimal, (string, string)>? autoPorTipo = null;
        var tipoFactura = f.TipoFactura;
        var conDua = tipoFactura == TipoFacturaCompra.DespachoAduanas && (f.CuotaImportacion ?? 0m) != 0m;
        if (TiposFacturaCompra.Autoliquida(tipoFactura) || conDua)
        {
            if (tipoGeneral is null)
                errores.Add(new Error("Exportar.SinTipoGeneral", "El ejercicio no tiene tipo de IVA general ni tipos de IVA.", registro, null,
                    "Configura el tipo general en Parámetros y tablas › Ejercicios."));
        }
        // Actividad del centro de coste (contabilidad/procesos 2026-11-08): su serie de 472 sustituye a la general. El IVA soportado va
        // siempre a su 472, también si la actividad no lo deduce (propietario 2026-11-24 18:27): el libro lo marca como no deducible con la
        // deducción vigente en la fecha de la factura y la liquidación del trimestre lo lleva a la 6341 (contabilidad/procesos/liquidacion-iva).
        var actividad = f.IdCentroCoste is int idCentro ? (await new LectorActividadesIva(bd).PorCentroAsync(ctx.IdSociedad)).GetValueOrDefault(idCentro) : null;
        var noDeducible = actividad is not null && f.Fecha is { } fechaFactura && actividad.DeducibleEn(fechaFactura) == 0;
        string? Serie(string? cuenta, string sufijo) => actividad?.Serie is { } serie && cuenta is not null ? serie + sufijo : cuenta;
        // La 477 de la actividad sale de su serie de la 472 con el 2 cambiado por el 7 (4728 → 4778; propietario 2026-11-08 09:40).
        string? Serie477(string? cuenta, string sufijo) => actividad?.Serie is { Length: 4 } serie && cuenta is not null ? "477" + serie[3] + sufijo : cuenta;
        string Cola(string? cuenta, int n = 3) => cuenta is { } c && c.Length >= n ? c[^n..] : "";
        string QueActividad(string que) => actividad?.Serie is null ? que : $"{que} de {actividad.Nombre}";
        if (conDua)
            importacion = await Cuenta(Serie(config.Importacion, "4" + ((int)(tipoGeneral ?? 0m)).ToString("00", CultureInfo.InvariantCulture)), QueActividad("cuenta de IVA de importación"));
        if (tipoFactura == TipoFacturaCompra.DespachoAduanas && (f.Aranceles ?? 0m) != 0m)
            aranceles = await Cuenta(string.IsNullOrWhiteSpace(f.CuentaAranceles) ? FacturaCompra.CuentaArancelesPorDefecto : f.CuentaAranceles, "cuenta de los aranceles", "aranceles");
        if (f.IvaCobradoPorError && TiposFacturaCompra.EsIntracomunitaria(tipoFactura) && f.Desgloses.Sum(d => d.CuotaIva) + (f.Desgloses.Count == 0 ? f.CuotaIva ?? 0m : 0m) != 0m)
            porError = await Cuenta(config.IvaCobradoPorError, "cuenta de IVA cobrado por error");
        // Se autoliquidan la ISP nacional, las intracomunitarias y los servicios de fuera de la UE (estos, con las cuentas de la ISP).
        if (TiposFacturaCompra.Autoliquida(tipoFactura))
        {
            // Cada línea se autoliquida a su «% a autoliquidar» (compras/pantallas 2026-12-06): la cuenta lleva ese porcentaje en las dos
            // últimas cifras (4720121 = intracomunitario al 21 %, 4720110 al 10 %; 4720321 = ISP al 21 %). 0 % = el tipo general.
            var intracom = TiposFacturaCompra.EsIntracomunitaria(tipoFactura);
            var servicios = tipoFactura == TipoFacturaCompra.IntraServicios;
            var deQue = intracom ? $"IVA intracomunitario {{0}} de {(servicios ? "servicios" : "bienes")}" : "IVA {0} por inversión del sujeto pasivo";
            var soportada = intracom ? (servicios ? config.IntraSoportadoServicios : config.IntraSoportadoBienes) : config.IspSoportado;
            var repercutida = intracom ? (servicios ? config.IntraRepercutidoServicios : config.IntraRepercutidoBienes) : config.IspRepercutido;
            static string? ConTipo(string? cuenta, string dos) => cuenta is { Length: >= 3 } c ? c[..^2] + dos : cuenta;
            string Sufijo(string? cuenta, string dos) => (intracom ? (Cola(cuenta) is { Length: > 0 } cola ? cola[..1] : "1") : "3") + dos;
            var porTipo = new Dictionary<decimal, (string, string)>();
            foreach (var t in bases.Select(x => AsientoCompra.TipoAutoliquidar(x.Tipo, tipoGeneral ?? 0m)).Distinct())
            {
                if (t <= 0m) continue; // sin tipo general ya hay un error arriba
                if (CuentasIva.Terminacion(t) is not { } terminacion)
                {
                    errores.Add(new Error("Exportar.TipoSinCuenta", CuentasIva.MotivoSinCuenta(t), "iva", null, "Corrige el % a autoliquidar en la ficha."));
                    continue;
                }
                if (!config.TipoExiste(t))
                {
                    errores.Add(TipoNoExiste(t, "% a autoliquidar"));
                    continue;
                }
                var dos = terminacion[1..];
                var pct = $"del {t:0.##} %";
                var cs = await Cuenta(Serie(ConTipo(soportada, dos), Sufijo(soportada, dos)), QueActividad("cuenta de " + string.Format(CultureInfo.InvariantCulture, deQue, "soportado " + pct)));
                var cr = await Cuenta(Serie477(ConTipo(repercutida, dos), Sufijo(repercutida, dos)), QueActividad("cuenta de " + string.Format(CultureInfo.InvariantCulture, deQue, "repercutido " + pct)));
                if (cs is null || cr is null) continue;
                porTipo[t] = (cs, cr);
                if (t == tipoGeneral || autoS is null) (autoS, autoR) = (cs, cr);
            }
            autoPorTipo = porTipo;
        }
        // La importación de bienes, el ticket sin nuestro NIF y la de IVA de otro país no llevan cuentas de IVA (tipo-de-operacion 2026-12-09).
        else if (tipoFactura != TipoFacturaCompra.ImportacionBienes && !f.SinLibro)
        {
            foreach (var (tipo, _, cuota) in bases)
            {
                if (cuota == 0m || iva.ContainsKey(tipo)) continue;
                if (bases.Count == 1 && f.Desgloses.Count == 0 && !config.Tipos.Contains(tipo))
                {
                    errores.Add(new Error("Exportar.SinDesglose", "La factura no tiene desglose de IVA y su cuota no corresponde a ningún tipo del ejercicio.", "iva", null,
                        "Añade el desglose por tipo en la ficha."));
                    continue;
                }
                // Cuenta calculada (2026-11-13 20:55): serie de la actividad (o 4720) más el porcentaje con tres cifras.
                if (CuentasIva.Soportado(tipo, actividad?.Serie) is not { } calculada)
                {
                    errores.Add(new Error("Exportar.TipoSinCuenta", CuentasIva.MotivoSinCuenta(tipo), "iva", null, "Corrige el desglose de IVA en la ficha."));
                    continue;
                }
                if (!config.TipoExiste(tipo))
                {
                    errores.Add(TipoNoExiste(tipo, "tipo de IVA"));
                    continue;
                }
                if (await Cuenta(calculada, QueActividad($"cuenta de IVA soportado del {tipo:0.##} %")) is { } cc) iva[tipo] = cc;
            }
        }
        if ((f.ImporteRetencion ?? 0m) != 0m)
        {
            if (f.ClaseRetencion is null)
                errores.Add(new Error("Exportar.SinClaseRetencion", "La factura retiene pero no dice si es de servicios profesionales o de alquileres.", "retencion", null, "Elige el tipo de retención."));
            else
                retencion = await Cuenta(f.ClaseRetencion == ClaseRetencion.Arrendamientos ? config.RetencionAlquileres : config.RetencionServicios,
                    f.ClaseRetencion == ClaseRetencion.Arrendamientos ? "cuenta de retención de alquileres" : "cuenta de retención de servicios");
        }
        if ((f.Suplido ?? 0m) != 0m) suplido = await Cuenta(config.Suplido, "cuenta de suplidos");

        var descuadre = AsientoCompra.Descuadre(f);
        string? redG = null, redI = null;
        if (descuadre != 0m)
        {
            if (descuadre < 0m) redG = await Cuenta(config.RedondeoGastos, "cuenta de diferencias de redondeo (gastos)");
            else redI = await Cuenta(config.RedondeoIngresos, "cuenta de diferencias de redondeo (ingresos)");
        }

        var cerrado = LoteCerrado(estado, config, ctx.Ejercicio, hoy);
        if (errores.Count > 0) return new(new ComprobacionExportacion(errores, PreguntaExportacion.Ninguna, null, cerrado, descuadre), null, config, estado);

        var pregunta = PreguntaExportacion.Ninguna;
        string? explicacion = null;
        if (dudosas.Count > 0 && !opciones.NoEsDuplicada)
        {
            pregunta = PreguntaExportacion.PosibleDuplicada;
            explicacion = ExplicarDuplicadas(dudosas);
        }
        else if (Math.Abs(descuadre) > AsientoCompra.ToleranciaRedondeo && string.IsNullOrWhiteSpace(opciones.MotivoAjuste))
        {
            pregunta = PreguntaExportacion.MotivoAjuste;
            explicacion = AsientoCompra.ExplicarDescuadre(f);
        }
        else if (opciones.EsProveedor is null && await EsPrimeraDeAcreedorAsync(f, proveedor!))
        {
            pregunta = PreguntaExportacion.ProveedorOAcreedor;
            explicacion = TextoProveedorOAcreedor;
        }
        var nombreGasto = (await cuentas.ResolverAsync(ctx, gasto!)) is { EsCorrecto: true } g ? g.Valor.Nombre : null;
        var cuentasCompra = new CuentasCompra(proveedor!, gasto!, f.IdCentroCoste, iva, retencion, autoS, autoR, importacion, suplido,
            redG ?? "", redI ?? "", tipoGeneral ?? 0m, await NombreProveedorAsync(f), nombreGasto, noDeducible, autoPorTipo, porError, aranceles);
        return new(new ComprobacionExportacion([], pregunta, explicacion, cerrado, descuadre), cuentasCompra, config, estado, porCrear);
    }

    /// <summary>La cuenta de acreedor (o, si no tiene, de proveedor) de la ficha del proveedor en el ejercicio de la factura.</summary>
    private async Task<string?> CuentaDeLaFichaAsync(FacturaCompra f)
    {
        if (f.IdProveedor is not int id) return null;
        var tercero = await bd.EjecutarAsync(s => s.EscalarAsync("SELECT IdTercero FROM Proveedores WHERE IdProveedor = ?", id));
        if (tercero is null or DBNull) return null;
        var c = await roles.CuentasAsync(Convert.ToInt32(tercero, CultureInfo.InvariantCulture), f.Ejercicio);
        return new[] { c.Acreedor, c.Proveedor }.FirstOrDefault(x => x is { ExisteEnEjercicio: true })?.Codigo;
    }

    /// <summary>Nombre del proveedor para las descripciones: el comercial, si no la razón social (o el nombre leído, o la carpeta).</summary>
    private Task<string?> NombreProveedorAsync(FacturaCompra f) => bd.EjecutarAsync(async s =>
    {
        var t = await s.ConsultarPrimeroAsync(
            "SELECT t.NombreComercial, t.RazonSocial, t.Nombre FROM Proveedores AS p INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero WHERE p.IdProveedor = ?",
            r => (Comercial: r.Texto("NombreComercial"), Razon: r.Texto("RazonSocial"), Nombre: r.Texto("Nombre")), f.IdProveedor ?? 0);
        return new[] { t.Comercial, t.Razon, t.Nombre, f.NombreProveedorAeat, f.Carpeta }.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim();
    });

    /// <summary>Un tipo de IVA que no está en el catálogo: no se contabiliza ni se le crea subcuenta (revision-incidencias 2026-12-09).</summary>
    private static Error TipoNoExiste(decimal tipo, string que) => new("Exportar.TipoNoExiste",
        $"El {que} del {tipo.ToString("0.##", CultureInfo.GetCultureInfo("es-ES"))} % no existe en el catálogo «Tipos de IVA».", "iva",
        "Suele salir de una factura con una parte exenta o fuera de base imponible sumada a la base: el IVA leído no corresponde a ningún tipo real.",
        "Corrige el desglose en la ficha con los tipos de la lista; la parte exenta o fuera de base imponible, en un tramo aparte al 0 %.");

    /// <summary>Texto de la pregunta de las posibles duplicadas.</summary>
    internal static string ExplicarDuplicadas(IReadOnlyList<PosibleDuplicada> dudosas) =>
        string.Join(" ", dudosas.Take(3).Select(ValidacionesCompra.DescribirDuplicada)) +
        (dudosas.Count > 3 ? $" Y {dudosas.Count - 3} más." : "") +
        (dudosas.Any(d => d.Tipo == TipoDuplicada.MismoNumero) ? " Un proveedor no suele repetir el número en el ejercicio: si es la misma, contabilizarla otra vez duplicaría el gasto y el IVA." : "") +
        " ¿Es otra factura distinta y la contabilizo igualmente?";

    private static Error SinAsientoErp(string registro) => new("Exportar.SinAsientoErp", "No encuentro el asiento del ERP de esta factura.", registro,
        "Lo busco por el número de factura y la cuenta del proveedor grabados, en el apunte del proveedor que lleva el documento.",
        "Revisa el asiento en Contabilidad; si no existe, corrige la factura con un asiento manual.");

    public const string TextoProveedorOAcreedor =
        "Es la primera factura que se exporta de este acreedor (cuenta 410). Un proveedor (400) es quien te vende lo que forma parte de tu actividad: " +
        "mercaderías, materias primas o lo que revendes o transformas. Un acreedor (410) es quien te presta servicios o te vende otras cosas: " +
        "suministros, alquileres, asesoría, reparaciones, publicidad. ¿Lo dejo como acreedor o lo paso a proveedor (cambia la 410 por una 400)?";

    /// <summary>Primera exportación de un acreedor: su cuenta es una 410 sin apuntes y no tiene otras facturas exportadas.</summary>
    private Task<bool> EsPrimeraDeAcreedorAsync(FacturaCompra f, string cuentaProveedor) =>
        f.Contabilizada || !cuentaProveedor.StartsWith(CuentaAcreedores, StringComparison.Ordinal) || f.IdProveedor is null
            ? Task.FromResult(false)
            : bd.EjecutarAsync(async s =>
            {
                // Ya confirmado (al darlo de alta, al responder antes o a mano): no se vuelve a preguntar (compras/pantallas 2026-12-06).
                var confirmada = await s.EscalarAsync("SELECT ClaseConfirmada FROM Proveedores WHERE IdProveedor = ?", f.IdProveedor);
                if (confirmada is bool c && c) return false;
                var apuntes = await s.EscalarAsync("SELECT NumeroApuntes FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", f.Ejercicio.IdSociedadEjercicio, cuentaProveedor);
                if (apuntes is not null and not DBNull && Convert.ToInt32(apuntes, CultureInfo.InvariantCulture) > 0) return false;
                var otras = await s.EscalarAsync("SELECT COUNT(*) FROM FacturasCompra WHERE IdProveedor = ? AND IdSociedadEjercicio = ? AND Exportada = True AND IdRegistro <> ?",
                    f.IdProveedor, f.Ejercicio.IdSociedadEjercicio, f.IdRegistro);
                return Convert.ToInt32(otras, CultureInfo.InvariantCulture) == 0;
            });

    // ---------- propuesta ----------

    /// <summary>
    /// Asiento que generaría exportar la factura, sin grabar nada (compras/pantallas 2026-11-07): la misma fecha, cuentas y
    /// apuntes que al exportar. Si algo impide exportarla, el mensaje lo dice y no hay asiento; si al exportar habrá que
    /// responder algo (motivo del ajuste, proveedor o acreedor) o se crearán cuentas, el mensaje lo avisa.
    /// </summary>
    public async Task<(AsientoFactura? Asiento, string? Mensaje)> ProponerAsync(FacturaCompra f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var validacion = f.Validar();
        var prep = await PrepararAsync(f, new OpcionesExportacion());
        var comp = prep.Comprobacion;
        // Todo lo que impide exportarla a la vez, una línea por error, y el descuadre con sus cifras (compras/pantallas 2026-12-12).
        var errores = validacion.Errores.Concat(comp.Errores).ToList();
        if (errores.Count > 0)
        {
            var lineas = errores.Select(e => e.AccionCorrectora is { } a ? $"{e.Mensaje} {a}" : e.Mensaje).Distinct().ToList();
            if (Math.Abs(AsientoCompra.Descuadre(f)) > AsientoCompra.ToleranciaRedondeo)
                lineas.Add(AsientoCompra.ExplicarDescuadre(f) + " Al exportar te pediré el motivo del ajuste.");
            return (null, "Aún no se puede exportar:" + string.Concat(lineas.Select(l => "\n• " + l)));
        }
        var avisos = new List<string>();
        string? motivo = null;
        if (comp.Pregunta == PreguntaExportacion.MotivoAjuste)
        {
            motivo = "propuesta";
            avisos.Add(AsientoCompra.ExplicarDescuadre(f) + " Al exportar te pediré el motivo del ajuste.");
        }
        else if (comp.Pregunta == PreguntaExportacion.ProveedorOAcreedor) avisos.Add("Al exportar te preguntaré si es proveedor (400) o acreedor (410).");
        else if (comp.Pregunta == PreguntaExportacion.PosibleDuplicada) avisos.Add("Puede estar duplicada: al exportar te pediré confirmación.");
        var hoy = _reloj.Ahora.Date;
        var config = prep.Config!;
        var ejercicio = f.Ejercicio.Ejercicio;
        var fecha = TrimestreContable.FechaAsiento(f.Fecha!.Value, ejercicio, TrimestreContable.Activo(config.TrimestreActivo, ejercicio, hoy));
        if (AsientoCompra.Construir(f, f.Ejercicio, prep.Cuentas!, fecha, motivo) is not { } propuesta) return (null, AsientoCompra.ExplicarDescuadre(f));
        var porCrear = (prep.PorCrear ?? []).ToDictionary(c => c.Codigo, c => c.Nombre, StringComparer.Ordinal);
        if (porCrear.Count > 0) avisos.Add($"Al exportar se crea{(porCrear.Count == 1 ? "" : "n")} {string.Join(", ", porCrear.Select(c => $"{c.Key} «{c.Value}»"))}.");
        if (prep.Estado is { Exportada: true }) avisos.Add("Ya está exportada: este sería el asiento al re-exportar.");
        var nombres = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var codigo in propuesta.Asiento.Apuntes.Select(a => a.CodigoCuenta).Distinct())
            nombres[codigo] = porCrear.TryGetValue(codigo, out var n) ? $"{n} (se creará)"
                : (await cuentas.ResolverAsync(f.Ejercicio, codigo)) is { EsCorrecto: true } c ? c.Valor.Nombre : null;
        var apuntes = propuesta.Asiento.Apuntes
            .Select(a => new ApunteFactura(a.CodigoCuenta, nombres.GetValueOrDefault(a.CodigoCuenta), a.Debe.Valor, a.Haber.Valor, a.Descripcion)).ToList();
        return (new AsientoFactura(0, propuesta.Asiento.FechaContable, propuesta.Asiento.Descripcion, apuntes), avisos.Count == 0 ? null : string.Join(" ", avisos));
    }

    // ---------- re-exportar en un trimestre liquidado (compras/factura-compra/reexportar-trimestre-liquidado) ----------

    /// <summary>
    /// Si re-exportar la factura en su trimestre cambia alguna cuenta de IVA (472 o 477) de un asiento cuyo trimestre tiene la liquidación
    /// de IVA confirmada, el texto que lo explica (cuentas de antes y de después y que hay que rehacer la liquidación); si no, null.
    /// El asiento de liquidación cancela las cuentas que había al liquidar: si cambian, la liquidación deja de cuadrar (2026-12-12, facturas del ERP).
    /// </summary>
    public async Task<string?> CambioIvaEnLiquidadoAsync(FacturaCompra f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var estado = await EstadoAsync(f.IdRegistro);
        if (estado.IdAsiento is not int id) return null;
        var actual = await bd.EjecutarAsync(async s =>
        {
            var cab = await s.ConsultarPrimeroAsync("SELECT FechaContable, IdSociedadEjercicio FROM Asientos WHERE IdAsiento = ?",
                r => (Fecha: r.FechaNula("FechaContable"), Ejercicio: r.EnteroNulo("IdSociedadEjercicio") ?? 0), id);
            if (cab.Fecha is not DateTime fecha || !s.LeerEsquema().ExisteTabla("LiquidacionesIva")) return null;
            var q = TrimestreContable.De(fecha);
            var liquidado = await s.EscalarAsync("SELECT COUNT(*) FROM LiquidacionesIva WHERE IdSociedadEjercicio = ? AND Trimestre = ? AND IdAsiento IS NOT NULL",
                cab.Ejercicio, q);
            if (Convert.ToInt32(liquidado ?? 0, CultureInfo.InvariantCulture) == 0) return null;
            var apuntes = await s.ConsultarAsync("SELECT CuentaContable, ImporteDebe, ImporteHaber FROM Apuntes WHERE IdAsiento = ?",
                r => (Cuenta: (r.Texto("CuentaContable") ?? "").Trim(), Saldo: (r.DecimalNulo("ImporteDebe") ?? 0m) - (r.DecimalNulo("ImporteHaber") ?? 0m)), id);
            return ((int Trimestre, IReadOnlyList<(string Cuenta, decimal Saldo)> Apuntes)?)(q, apuntes);
        });
        if (actual is not { } a) return null;
        var (propuesta, _) = await ProponerAsync(f);
        if (propuesta is null) return null;
        return ExplicarCambioIva(a.Apuntes, propuesta.Apuntes.Select(x => (x.Cuenta, x.Debe - x.Haber)).ToList(), a.Trimestre);
    }

    /// <summary>Saldo (debe menos haber) por cuenta de IVA, 472 o 477, sin las que quedan a cero.</summary>
    private static Dictionary<string, decimal> SaldosIva(IEnumerable<(string Cuenta, decimal Saldo)> apuntes) =>
        apuntes.Where(x => x.Cuenta.StartsWith("472", StringComparison.Ordinal) || x.Cuenta.StartsWith("477", StringComparison.Ordinal))
            .GroupBy(x => x.Cuenta, StringComparer.Ordinal).Select(g => (g.Key, Saldo: Math.Round(g.Sum(x => x.Saldo), 2)))
            .Where(x => x.Saldo != 0m).ToDictionary(x => x.Key, x => x.Saldo, StringComparer.Ordinal);

    /// <summary>
    /// El aviso de <see cref="CambioIvaEnLiquidadoAsync"/> con los apuntes del asiento actual y los del nuevo; null si las cuentas de IVA
    /// y sus importes no cambian.
    /// </summary>
    public static string? ExplicarCambioIva(IEnumerable<(string Cuenta, decimal Saldo)> antes, IEnumerable<(string Cuenta, decimal Saldo)> despues, int trimestre)
    {
        var a = SaldosIva(antes);
        var d = SaldosIva(despues);
        if (a.Count == d.Count && a.All(x => d.TryGetValue(x.Key, out var v) && v == x.Value)) return null;
        var es = CultureInfo.GetCultureInfo("es-ES");
        static string Lista(Dictionary<string, decimal> c, CultureInfo es) => c.Count == 0 ? "ninguna"
            : string.Join(", ", c.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} {Math.Abs(x.Value).ToString("N2", es)} €"));
        return $"El IVA de esta factura cambia de cuenta: ahora va a {Lista(a, es)} y pasaría a {Lista(d, es)}. " +
               $"El {trimestre}T ya tiene la liquidación del IVA confirmada, y su asiento cancela las cuentas de antes: la liquidación dejaría de cuadrar " +
               "(aviso «Liquidación de IVA incompleta») y habría que deshacerla y confirmarla otra vez en Contabilidad › Liquidación del IVA, " +
               "donde puede salir distinta de lo presentado. Si el cambio de cuenta no es lo que quieres (por ejemplo, el centro de coste lleva a otra actividad), cancela.";
    }

    // ---------- exportar ----------

    /// <summary>
    /// Exporta o re-exporta la factura. Sus datos se guardan siempre en la misma transacción que el asiento, para que la
    /// factura y el asiento coincidan («Guardar y re-exportar» y lo que la ficha propuso). <paramref name="guardarCambios"/>
    /// se conserva por compatibilidad.
    /// </summary>
    public async Task<Resultado<ResultadoExportacionCompra>> ExportarAsync(FacturaCompra f, Actor actor, OpcionesExportacion? opciones = null, bool guardarCambios = false)
    {
        ArgumentNullException.ThrowIfNull(f);
        opciones ??= new OpcionesExportacion();
        var registro = f.Rotulo;
        var validacion = f.Validar();
        if (!validacion.EsCorrecto) return Resultado<ResultadoExportacionCompra>.Fallo(validacion.Errores);
        var prep = await PrepararAsync(f, opciones);
        var comp = prep.Comprobacion;
        if (!comp.Lista) return Resultado<ResultadoExportacionCompra>.Fallo(comp.Errores);
        if (comp.Pregunta != PreguntaExportacion.Ninguna)
            return Resultado<ResultadoExportacionCompra>.Fallo(new Error(comp.Pregunta switch
                {
                    PreguntaExportacion.MotivoAjuste => "Exportar.NecesitaMotivo",
                    PreguntaExportacion.PosibleDuplicada => "Exportar.PosibleDuplicada",
                    _ => "Exportar.Pregunta400",
                },
                opciones.Masiva ? "Necesita una respuesta del operador: queda pendiente de exportar." : comp.Explicacion ?? "", registro, comp.Explicacion,
                "Expórtala sola para responder."));

        var creadas = new List<string>();
        foreach (var (codigo, nombre) in (prep.PorCrear ?? []).Distinct())
        {
            var creada = await cuentas.AltaSubcuentaAsync(f.Ejercicio, codigo, nombre);
            if (!creada.EsCorrecto) return Resultado<ResultadoExportacionCompra>.Fallo(creada.Errores);
            creadas.Add($"{creada.Valor.Codigo} «{creada.Valor.Nombre}»");
        }
        string? cuentaNueva = null;
        var cuentasCompra = prep.Cuentas!;
        // La respuesta a «¿proveedor o acreedor?» queda guardada: no se vuelve a preguntar (compras/pantallas 2026-12-06).
        if (opciones.EsProveedor is not null && f.IdProveedor is int idProv) await MarcarClaseConfirmadaAsync(idProv);
        if (opciones.EsProveedor == true && cuentasCompra.Proveedor.StartsWith(CuentaAcreedores, StringComparison.Ordinal))
        {
            var paso = await PasarAProveedorAsync(f, cuentasCompra.Proveedor);
            if (!paso.EsCorrecto) return Resultado<ResultadoExportacionCompra>.Fallo(paso.Errores);
            cuentaNueva = paso.Valor;
            f.CuentaContableProveedor = cuentaNueva;
            cuentasCompra = cuentasCompra with { Proveedor = cuentaNueva };
            guardarCambios = true;
        }

        var hoy = _reloj.Ahora.Date;
        var config = prep.Config!;
        var ejercicio = f.Ejercicio.Ejercicio;
        var activo = TrimestreContable.Activo(config.TrimestreActivo, ejercicio, hoy);
        var fecha = TrimestreContable.FechaAsiento(f.Fecha!.Value, ejercicio, activo);
        var propuesta = AsientoCompra.Construir(f, f.Ejercicio, cuentasCompra, fecha, opciones.MotivoAjuste);
        if (propuesta is null)
            return Resultado<ResultadoExportacionCompra>.Fallo(new Error("Exportar.NecesitaMotivo", "El asiento no cuadra con el total de la factura.", registro,
                AsientoCompra.ExplicarDescuadre(f), "Corrige las bases, las cuotas o el total en la ficha; si la diferencia es correcta, expórtala sola y escribe el motivo del ajuste."));

        var estado = prep.Estado!;
        var cerrado = LoteCerrado(estado, config, ejercicio, hoy);
        // Corrección en su trimestre cerrado (propietario 2026-12-04 15:07): se rehace el asiento actual, con su número y su fecha.
        int? suTrimestre = null;
        if (cerrado && opciones.EnSuTrimestre && estado.IdAsiento is int idActual)
        {
            var actual = await motor.ObtenerAsync(idActual);
            if (actual is null)
                return Resultado<ResultadoExportacionCompra>.Fallo(new Error("Exportar.SinAsientoAnterior", $"No encuentro el asiento {idActual} de la factura.", registro, null,
                    "Revisa el asiento en Contabilidad."));
            if (actual.FechaContable.Year != ejercicio)
                return Resultado<ResultadoExportacionCompra>.Fallo(new Error("Exportar.SuTrimestreOtroEjercicio",
                    $"El asiento {idActual} es del ejercicio {actual.FechaContable.Year}: solo se corrige en su trimestre una factura del ejercicio {ejercicio}.", registro,
                    "La corrección en su trimestre deja el cambio en un trimestre cerrado del ejercicio en curso.", "Re-expórtala en el trimestre activo."));
            suTrimestre = TrimestreContable.De(actual.FechaContable);
            fecha = actual.FechaContable.Date;
            propuesta = AsientoCompra.Construir(f, f.Ejercicio, cuentasCompra, fecha, opciones.MotivoAjuste)!;
        }
        var generacion = estado.Generacion;
        var anulado = estado.IdAsientoAnulado;
        // El del ERP (o de ContaSol) pasa a ser el asiento del lote de la factura para rehacerlo; su registro del libro se sustituye.
        int? adoptar = suTrimestre is not null && estado.DelErp ? estado.IdAsiento : null;
        if (cerrado && suTrimestre is null)
        {
            generacion++;
            anulado = estado.IdAsiento;
        }
        var asientos = new List<Asiento>();
        var libros = new List<LibroCompra>();
        if (anulado is int idAnulado)
        {
            var contra = await ContraAsync(idAnulado, f, suTrimestre ?? activo);
            if (!contra.EsCorrecto) return Resultado<ResultadoExportacionCompra>.Fallo(contra.Errores);
            asientos.Add(contra.Valor.Asiento);
            libros.Add(contra.Valor.Libro);
        }
        asientos.Add(propuesta.Asiento);
        libros.Add(propuesta.Libro);

        var lote = AsientoCompra.Lote(f.IdRegistro, generacion);
        var reexportando = estado.Exportada;
        var motivo = reexportando ? $"Re-exportar la {registro.ToLowerInvariant()}" : $"Exportar la {registro.ToLowerInvariant()}";
        var r = await motor.ReemplazarLoteAsync(f.Ejercicio, lote, asientos, actor, motivo, new TrabajoLote(
            AlPrincipio: adoptar is int idAdoptado ? s => AdoptarAsync(s, idAdoptado, lote) : null,
            Antes: BorrarLibroAsync,
            Despues: async (s, ids) =>
            {
                // La factura se guarda siempre con el asiento: lo que la ficha propuso (producto, forma de pago) queda igual en los dos.
                {
                    var guardada = await RepositorioFacturasCompra.ActualizarAsync(s, f, permitirExportada: true);
                    if (!guardada.EsCorrecto) return Resultado.Fallo(guardada.Errores);
                    f.Version = guardada.Valor;
                }
                // Cada registro del libro va al trimestre de la fecha de su asiento.
                for (var i = 0; i < ids.Count; i++)
                {
                    // El asiento del ERP puede no tener registro en el libro: su contra-asiento tampoco lo lleva.
                    if (libros[i].Vacio) continue;
                    var periodo = await PeriodoAsync(s, f.Ejercicio.IdSociedadEjercicio, ejercicio, TrimestreContable.De(asientos[i].FechaContable));
                    await GrabarLibroAsync(s, f, ids[i], periodo, libros[i], actor, i < ids.Count - 1);
                }
                await MarcarAsync(s, f.IdRegistro, true, generacion, ids[^1], anulado, _reloj.Ahora);
                return Resultado.Correcto();
            }), suTrimestre is int tq ? new OpcionesLote(TrimestreLiquidado: tq) : null);
        if (!r.EsCorrecto) return Resultado<ResultadoExportacionCompra>.Fallo(r.Errores);
        f.Contabilizada = true;
        var idAsiento = r.Valor[^1];
        int? idContra = r.Valor.Count > 1 ? r.Valor[0] : null;
        var aviso = suTrimestre is int q
            ? $"Corregida en su trimestre ({q}T, cerrado): he rehecho el asiento {idAsiento}, con fecha {fecha:dd/MM/yyyy}, y su registro del libro de IVA. " +
              $"Repite la liquidación del IVA del {q}T en Contabilidad › Liquidación de IVA para que recoja el cambio."
            : idContra is int ic && estado.DelErp
            ? $"El asiento {estado.IdAsiento} es del ERP: queda como estaba y he hecho el contra-asiento {ic} ({Nombre(asientos[0].FechaContable)}) y el asiento nuevo {idAsiento} ({Nombre(fecha)})."
            : idContra is int ic2 && cerrado
            ? $"El asiento anterior es de un trimestre cerrado: queda como estaba y he hecho el contra-asiento {ic2} ({Nombre(asientos[0].FechaContable)}) y el asiento nuevo {idAsiento} ({Nombre(fecha)})."
            : reexportando ? $"Asiento {idAsiento} actualizado con los cambios, con fecha {fecha:dd/MM/yyyy}." : $"Exportada: asiento {idAsiento}, con fecha {fecha:dd/MM/yyyy}.";
        if (AsientoCompra.EsDeImporteCero(f)) aviso += " Todos sus importes son 0 €: el asiento va a 0 € y no hay registro en el libro de IVA.";
        if (propuesta.Descuadre != 0m) aviso += $" Lleva un ajuste de {Math.Abs(propuesta.Descuadre):0.00} € a la cuenta de redondeo.";
        if (cuentaNueva is not null) aviso += $" El proveedor pasa a la cuenta {cuentaNueva}.";
        if (creadas.Count > 0) aviso += $" He creado {(creadas.Count == 1 ? "la cuenta" : "las cuentas")} {string.Join(", ", creadas)}, que estaba{(creadas.Count == 1 ? "" : "n")} en los parámetros del ejercicio.";
        aviso += await CompensarAsync(f, actor);
        return Resultado<ResultadoExportacionCompra>.Correcto(new ResultadoExportacionCompra(idAsiento, idContra, aviso, cuentaNueva));
    }

    // ---------- deshacer ----------

    /// <summary>
    /// Deshace la exportación: si el lote vigente es del trimestre activo, borra su asiento (y su registro del libro), sin
    /// consecuencias fiscales; si es de un trimestre cerrado, hace un contra-asiento en el trimestre activo. Con <paramref name="comoDuplicada"/>
    /// («Es una factura duplicada, anular asiento», compras/factura-compra 2026-12-16), en la misma transacción la marca además como duplicada y su
    /// movimiento del banco pasa a la factura buena de <paramref name="buenas"/> o se desenlaza (compras/factura-compra 2026-12-23).
    /// </summary>
    /// <param name="buenas">Con <paramref name="comoDuplicada"/>: sus posibles duplicadas, candidatas a quedarse con el movimiento del banco.</param>
    public async Task<Resultado<ResultadoExportacionCompra>> DeshacerAsync(FacturaCompra f, Actor actor, bool comoDuplicada = false, IReadOnlyCollection<int>? buenas = null)
    {
        var traslado = "";
        ArgumentNullException.ThrowIfNull(f);
        var registro = f.Rotulo;
        var estado = await EstadoAsync(f.IdRegistro);
        if (estado.IdAsiento is not int actual)
            return Resultado<ResultadoExportacionCompra>.Fallo(estado.DelErp ? SinAsientoErp(registro) : new Error("Deshacer.NoExportada", "La factura no está exportada: no hay nada que deshacer.", registro,
                "No tiene asiento en Contabilidad (quizá otro operador ya ha deshecho la exportación).", "Pulsa Actualizar (F5) para ver su estado."));
        var config = await ConfiguracionAsync(f.Ejercicio.IdSociedadEjercicio);
        if (config is null) return Resultado<ResultadoExportacionCompra>.Fallo(new Error("Exportar.SinEjercicio", $"No encuentro el ejercicio {f.Ejercicio.Ejercicio} de esta empresa.", registro,
            "La factura apunta a un ejercicio que ya no está dado de alta (o se ha borrado mientras la tenías abierta).",
            "Comprueba el ejercicio en Configuración › Parámetros y tablas › Ejercicios, cambia al ejercicio correcto y vuelve a intentarlo."));
        var hoy = _reloj.Ahora.Date;
        var ejercicio = f.Ejercicio.Ejercicio;
        var activo = TrimestreContable.Activo(config.TrimestreActivo, ejercicio, hoy);
        var cerrado = LoteCerrado(estado, config, ejercicio, hoy);

        var generacion = cerrado ? estado.Generacion + 1 : estado.Generacion;
        var anulado = cerrado ? actual : estado.IdAsientoAnulado;
        var lote = AsientoCompra.Lote(f.IdRegistro, generacion);
        var motivo = $"Deshacer la exportación de la {registro.ToLowerInvariant()}";
        if (anulado is not int idAnulado)
        {
            var borrado = await motor.EliminarLoteAsync(f.Ejercicio, lote, actor, motivo, new TrabajoLote(
                Antes: BorrarLibroAsync,
                Despues: async (s, _) =>
                {
                    await MarcarAsync(s, f.IdRegistro, false, generacion, null, null, null);
                    if (comoDuplicada)
                    {
                        await MarcarDuplicadaAsync(s, f.IdRegistro);
                        traslado = await TrasladoBancoDuplicada.TrasladarAsync(s, f.IdRegistro, buenas ?? []);
                    }
                    return Resultado.Correcto();
                }));
            if (!borrado.EsCorrecto) return Resultado<ResultadoExportacionCompra>.Fallo(borrado.Errores);
            f.Contabilizada = false;
            if (comoDuplicada) f.Duplicada = true;
            return Resultado<ResultadoExportacionCompra>.Correcto(new ResultadoExportacionCompra(null, null, $"Exportación deshecha: he borrado el asiento {actual}." + traslado + await CompensarAsync(f, actor)));
        }
        var contra = await ContraAsync(idAnulado, f, activo);
        if (!contra.EsCorrecto) return Resultado<ResultadoExportacionCompra>.Fallo(contra.Errores);
        var r = await motor.ReemplazarLoteAsync(f.Ejercicio, lote, [contra.Valor.Asiento], actor, motivo, new TrabajoLote(
            Antes: BorrarLibroAsync,
            Despues: async (s, ids) =>
            {
                if (!contra.Valor.Libro.Vacio)
                {
                    var periodo = await PeriodoAsync(s, f.Ejercicio.IdSociedadEjercicio, ejercicio, TrimestreContable.De(contra.Valor.Asiento.FechaContable));
                    await GrabarLibroAsync(s, f, ids[0], periodo, contra.Valor.Libro, actor, anulacion: true);
                }
                await MarcarAsync(s, f.IdRegistro, false, generacion, null, idAnulado, null);
                if (comoDuplicada)
                {
                    await MarcarDuplicadaAsync(s, f.IdRegistro);
                    traslado = await TrasladoBancoDuplicada.TrasladarAsync(s, f.IdRegistro, buenas ?? []);
                }
                return Resultado.Correcto();
            }));
        if (!r.EsCorrecto) return Resultado<ResultadoExportacionCompra>.Fallo(r.Errores);
        f.Contabilizada = false;
        if (comoDuplicada) f.Duplicada = true;
        var texto = estado.DelErp
            ? $"El asiento {actual} es del ERP: queda como estaba y he hecho el contra-asiento {r.Valor[0]} ({Nombre(contra.Valor.Asiento.FechaContable)}). La factura vuelve a Pendientes."
            : cerrado
            ? $"El asiento {actual} es de un trimestre cerrado: queda como estaba y he hecho el contra-asiento {r.Valor[0]} ({Nombre(contra.Valor.Asiento.FechaContable)})."
            : $"Exportación deshecha: he quitado el asiento {actual}; queda el contra-asiento {r.Valor[0]} del asiento {idAnulado}, que es de un trimestre cerrado.";
        return Resultado<ResultadoExportacionCompra>.Correcto(new ResultadoExportacionCompra(null, r.Valor[0], texto + traslado + await CompensarAsync(f, actor)));
    }

    /// <summary>
    /// Compensación de la comisión si el proveedor es una plataforma (facturacion/reservas/compensacion-comision/pantalla 2026-12-21): exportar ya no
    /// compensa (queda como propuesta en Ventas › Compensar comisiones); re-exportar con otra 410 u otro importe, o deshacer la exportación, quita la
    /// compensación y su reparto. Va después del lote de la factura y, si falla, no deshace la exportación; el aviso dice qué corregir.
    /// </summary>
    private async Task<string> CompensarAsync(FacturaCompra f, Actor actor)
    {
        var r = await new CompensacionComision(bd, motor, _reloj).RevisarTrasExportacionAsync(f.IdRegistro, actor);
        if (r.EsCorrecto) return r.Valor.Length == 0 ? "" : " " + r.Valor;
        return " " + string.Join(" ", r.Errores.Select(e => e.AccionCorrectora is { } a ? $"{e.Mensaje} {a}" : e.Mensaje));
    }

    // ---------- piezas ----------

    /// <summary>Contra-asiento con la fecha del original, o el día 1 del trimestre activo si es anterior.</summary>
    private async Task<Resultado<(Asiento Asiento, LibroCompra Libro)>> ContraAsync(int idAsiento, FacturaCompra f, int trimestreActivo)
    {
        var original = await motor.ObtenerAsync(idAsiento);
        if (original is null)
            return Resultado<(Asiento, LibroCompra)>.Fallo(new Error("Exportar.SinAsientoAnterior", $"No encuentro el asiento {idAsiento} de la factura.", f.Rotulo, null,
                "Revisa el asiento en Contabilidad."));
        var libro = await bd.EjecutarAsync(s => LeerLibroAsync(s, idAsiento, f));
        var fecha = TrimestreContable.FechaAsiento(original.FechaContable, f.Ejercicio.Ejercicio, trimestreActivo);
        return Resultado<(Asiento, LibroCompra)>.Correcto((AsientoCompra.Contra(original, f.Ejercicio, fecha, f.Rotulo), libro.Negado()));
    }

    /// <summary>
    /// Pasa el acreedor a proveedor: la 410 sin apuntes cambia de código a la siguiente subcuenta libre de la 400; si tiene
    /// apuntes, se crea esa 400 con el mismo nombre. La cuenta cambia también en sus facturas pendientes.
    /// </summary>
    private async Task<Resultado<string>> PasarAProveedorAsync(FacturaCompra f, string cuenta410)
    {
        var ctx = f.Ejercicio;
        var antigua = await cuentas.ResolverAsync(ctx, cuenta410);
        if (!antigua.EsCorrecto) return Resultado<string>.Fallo(antigua.Errores);
        var codigo = await cuentas.SiguienteSubcuentaAsync(ctx, CuentaProveedores);
        if (codigo is null)
            return Resultado<string>.Fallo(new Error("Exportar.SinCodigos400", "No quedan códigos libres en la cuenta 400.", f.Rotulo, null, "Asígnale la cuenta a mano en la ficha del tercero."));
        // Sin apuntes en ningún ejercicio, la 410 cambia de código y pasa a ser la 400: no queda una subcuenta sin usar
        // (propietario 2026-11-07 11:59). Con apuntes, se crea una 400 nueva con el mismo nombre.
        var alta = await cuentas.CambiarCodigoSinApuntesAsync(ctx, antigua.Valor.IdIdentidadContable, codigo);
        var renombrada = alta.EsCorrecto;
        if (!renombrada)
        {
            var padre = await cuentas.ResolverAsync(ctx, CuentaProveedores);
            alta = await cuentas.AltaAsync(ctx, new AltaCuenta(codigo, antigua.Valor.Nombre, padre.EsCorrecto ? padre.Valor.IdCuentaContable : null));
            if (!alta.EsCorrecto) return Resultado<string>.Fallo(alta.Errores);
        }
        var asignada = await roles.AsignarCuentaAsync(ClaseCuentaRol.Proveedor, f.IdProveedor!.Value, ctx.IdSociedad, alta.Valor.IdIdentidadContable);
        if (!asignada.EsCorrecto) return Resultado<string>.Fallo(asignada.Errores);
        await roles.AsignarCuentaAsync(ClaseCuentaRol.Acreedor, f.IdProveedor!.Value, ctx.IdSociedad, null);
        await bd.EjecutarAsync(s => s.EjecutarAsync(
            // Renombrada, el código cambia en todos los ejercicios; si no, solo en este.
            "UPDATE FacturasCompra SET CuentaContableProveedor = ? WHERE IdProveedor = ? AND CuentaContableProveedor = ? AND Exportada = False AND IdRegistro <> ?" +
            (renombrada ? "" : " AND IdSociedadEjercicio = " + ctx.IdSociedadEjercicio.ToString(CultureInfo.InvariantCulture)),
            alta.Valor.Codigo, f.IdProveedor, cuenta410, f.IdRegistro));
        return Resultado<string>.Correcto(alta.Valor.Codigo);
    }

    private Task MarcarClaseConfirmadaAsync(int idProveedor) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Proveedores SET ClaseConfirmada = True WHERE IdProveedor = ?", idProveedor));

    /// <summary>
    /// «¿Proveedor (400) o acreedor (410)?» de la tarjeta del proveedor de la ficha (compras/pantallas 2026-12-06): fija la respuesta sin
    /// esperar a exportar. Proveedor con una 410 pasa a una 400 como al responder la pregunta de la exportación; acreedor la deja. Devuelve
    /// la cuenta nueva del proveedor, o null si no cambia.
    /// </summary>
    public async Task<Resultado<string?>> ConfirmarClaseAsync(FacturaCompra f, bool esProveedor)
    {
        if (f.IdProveedor is not int idProveedor)
            return Resultado<string?>.Fallo(new Error("Proveedor.SinProveedor", "La factura no tiene proveedor.", f.Rotulo, null, "Elige o da de alta el proveedor en la ficha."));
        string? nueva = null;
        var cuenta = string.IsNullOrWhiteSpace(f.CuentaContableProveedor) ? await CuentaDeLaFichaAsync(f) : f.CuentaContableProveedor.Trim();
        if (esProveedor && cuenta is not null && cuenta.StartsWith(CuentaAcreedores, StringComparison.Ordinal))
        {
            var paso = await PasarAProveedorAsync(f, cuenta);
            if (!paso.EsCorrecto) return Resultado<string?>.Fallo(paso.Errores);
            nueva = paso.Valor;
            await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET CuentaContableProveedor = ? WHERE IdRegistro = ? AND Exportada = False", nueva, f.IdRegistro));
        }
        await MarcarClaseConfirmadaAsync(idProveedor);
        return Resultado<string?>.Correcto(nueva);
    }

    /// <summary>
    /// Marca la factura como duplicada (compras/factura-compra 2026-12-16): ya no se puede exportar, no cuenta en las posibles duplicadas de las
    /// demás ni en S10, y la lista la enseña como «Duplicada».
    /// </summary>
    internal static Task MarcarDuplicadaAsync(ISesionDatos s, int idRegistro) =>
        s.EjecutarAsync("UPDATE FacturasCompra SET Duplicada = True, DuplicadaRevisada = False WHERE IdRegistro = ?", idRegistro);

    private static Task MarcarAsync(ISesionDatos s, int idRegistro, bool exportada, int generacion, int? idAsiento, int? idAnulado, DateTime? cuando) =>
        s.EjecutarAsync("UPDATE FacturasCompra SET Exportada = ?, GeneracionExportacion = ?, IdAsientoContable = ?, IdAsientoAnulado = ?, FechaHoraExportacion = ? WHERE IdRegistro = ?",
            exportada, generacion, idAsiento, idAnulado, cuando, idRegistro);

    /// <summary>Antes de borrar los asientos de un lote, se quita su registro del libro de IVA (lo referencia).</summary>
    /// <summary>
    /// El asiento del ERP o de ContaSol de la factura pasa al lote de la factura (corrección en su trimestre, propietario 2026-12-04 15:07),
    /// para que el lote lo rehaga con su número; los cambios quedan en las revisiones del asiento.
    /// </summary>
    private static async Task<Resultado> AdoptarAsync(ISesionDatos s, int idAsiento, IdentidadLote lote)
    {
        await s.EjecutarAsync("UPDATE Asientos SET EsAutomatico = True, MotorPropietario = ?, CodigoProceso = ?, ClaveEjecucion = ? WHERE IdAsiento = ?",
            lote.MotorPropietario, lote.CodigoProceso, lote.ClaveEjecucion, idAsiento);
        return Resultado.Correcto();
    }

    private static async Task BorrarLibroAsync(ISesionDatos s, IReadOnlyList<int> idsAsiento)
    {
        foreach (var id in idsAsiento)
        {
            var registros = await s.ConsultarAsync("SELECT IdIVASoportado FROM IVASoportado WHERE IdAsiento = ?", f => f.Entero("IdIVASoportado"), id);
            foreach (var r in registros)
            {
                await s.EjecutarAsync("DELETE FROM DesglosesIVASoportado WHERE IdIVASoportado = ?", r);
                await s.EjecutarAsync("DELETE FROM IVASoportado WHERE IdIVASoportado = ?", r);
            }
        }
    }

    /// <summary>Periodo de IVA del trimestre en el ejercicio; si aún no existe, se crea abierto.</summary>
    internal static async Task<int> PeriodoAsync(ISesionDatos s, int idSociedadEjercicio, int ejercicio, int trimestre)
    {
        var id = await s.EscalarAsync("SELECT IdPeriodoIVA FROM PeriodosIVA WHERE IdSociedadEjercicio = ? AND Numero = ?", idSociedadEjercicio, (byte)trimestre);
        if (id is not null and not DBNull) return Convert.ToInt32(id, CultureInfo.InvariantCulture);
        var inicio = new DateTime(ejercicio, (trimestre - 1) * 3 + 1, 1);
        await s.EjecutarAsync("INSERT INTO PeriodosIVA (IdSociedadEjercicio, Numero, FechaInicio, FechaFin, Estado) VALUES (?, ?, ?, ?, ?)",
            idSociedadEjercicio, (byte)trimestre, inicio, inicio.AddMonths(3).AddDays(-1), "ABIERTO");
        return await s.UltimoIdAsync();
    }

    /// <summary>
    /// Tipo de operación del libro de IVA soportado (TiposOperacion, catálogo técnico), por el tipo de factura: intracomunitarias → SOPORTADO_1;
    /// importación de bienes y el DUA del despacho de aduanas (<paramref name="dua"/>) → SOPORTADO_2; el resto, también los servicios de fuera
    /// de la UE (interior con ISP), SOPORTADO_0.
    /// </summary>
    internal static async Task<int> TipoOperacionAsync(ISesionDatos s, FacturaCompra f, bool dua = false)
    {
        var codigo = CodigoTipoOperacion(f.TipoFactura, dua);
        var id = await s.EscalarAsync("SELECT IdTipoOperacion FROM TiposOperacion WHERE Codigo = ?", codigo)
            ?? await s.EscalarAsync("SELECT IdTipoOperacion FROM TiposOperacion WHERE Codigo = ?", CodigoTipoInterior);
        if (id is null or DBNull) throw new InvalidOperationException($"Falta el tipo de operación «{codigo}» en TiposOperacion.");
        return Convert.ToInt32(id, CultureInfo.InvariantCulture);
    }

    /// <summary>Código del catálogo TiposOperacion del registro del libro de un tipo de factura.</summary>
    internal static string CodigoTipoOperacion(TipoFacturaCompra tipo, bool dua = false) => dua ? CodigoTipoImportacion : tipo switch
    {
        TipoFacturaCompra.IntraBienes or TipoFacturaCompra.IntraServicios or TipoFacturaCompra.IvaOtroPais => CodigoTipoIntracomunitaria,
        TipoFacturaCompra.ImportacionBienes => CodigoTipoImportacion,
        _ => CodigoTipoInterior,
    };

    // Códigos del catálogo técnico TiposOperacion (los del importador de ContaSol): nacional, intracomunitario e importación.
    // La inversión del sujeto pasivo (nacional o de servicios de fuera de la UE) es una operación interior con la marca InversionSujetoPasivo.
    internal const string CodigoTipoInterior = "SOPORTADO_0";
    internal const string CodigoTipoInversion = "SOPORTADO_0";
    internal const string CodigoTipoIntracomunitaria = "SOPORTADO_1";
    internal const string CodigoTipoImportacion = "SOPORTADO_2";

    /// <summary>
    /// Graba el registro del libro de IVA soportado del asiento. El despacho de aduanas lleva dos: el de sus honorarios (interior) y el del DUA
    /// (importación, con el número del DUA, la base y la cuota del IVA de importación), compras/factura-compra/tipo-de-operacion 2026-12-09.
    /// </summary>
    private static async Task GrabarLibroAsync(ISesionDatos s, FacturaCompra f, int idAsiento, int idPeriodo, LibroCompra libro, Actor actor, bool anulacion)
    {
        var ahora = DateTime.Now;
        var fecha = (f.Fecha ?? ahora).Date;
        var nif = f.NifProveedor;
        var pais = nif is { Length: > 2 } && char.IsAsciiLetter(nif[0]) && char.IsAsciiLetter(nif[1]) && !nif.StartsWith("ES", StringComparison.OrdinalIgnoreCase) && f.Operacion != OperacionCompra.Nacional
            ? nif[..2].ToUpperInvariant() : "ES";
        var nombres = await s.ConsultarPrimeroAsync("SELECT t.RazonSocial, t.Nombre FROM Proveedores AS p INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero WHERE p.IdProveedor = ?",
            r => (Razon: r.Texto("RazonSocial"), Nombre: r.Texto("Nombre")), f.IdProveedor ?? 0);
        var nombreProveedor = new[] { nombres.Razon, nombres.Nombre, f.NombreProveedorAeat, f.Carpeta }.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim();
        var tipoFactura = f.TipoFactura;
        var sinRetencion = (f.ImporteRetencion ?? 0m) == 0m;
        var interiores = libro.Tramos.Where(t => !t.Importacion).ToList();
        var dua = libro.Tramos.Where(t => t.Importacion).ToList();

        async Task RegistroAsync(bool esDua, string? numero, decimal total, IReadOnlyList<TramoLibroCompra> tramos)
        {
            var tipo = await TipoOperacionAsync(s, f, esDua);
            var isp = !esDua && tipoFactura is TipoFacturaCompra.NacionalIsp or TipoFacturaCompra.ServiciosFueraUe;
            // Modelo 347: las interiores sin retención (las que la llevan se declaran en el 190 o el 180), también los servicios de fuera de la UE
            // (acuerdo con «Llevar las compras a los modelos 303 y 347», 2026-12-09); ni el DUA ni las importaciones o intracomunitarias.
            var en347 = !esDua && sinRetencion && (f.Operacion == OperacionCompra.Nacional || tipoFactura == TipoFacturaCompra.ServiciosFueraUe);
            var bienServicio = esDua ? "BIENES" : TiposFacturaCompra.BienServicio(tipoFactura, f.Producto);
            await s.EjecutarAsync(
                "INSERT INTO IVASoportado (IdSociedadEjercicio, IdProveedor, IdAsiento, FechaExpedicion, FechaOperacion, FechaHoraRegistroContable, IdPeriodoIVA, NumeroFactura, " +
                "NombreProveedor, IdentificacionFiscalProveedor, PaisProveedor, IdTipoOperacion, TipoBienServicio, InversionSujetoPasivo, ImporteTotalFactura, BaseImponibleTotal, " +
                "CuotaSoportadaTotal, CuotaDevengadaAutorrepercutidaTotal, CuotaDeducibleTotal, IncluidoModelo347, Estado, Descripcion, OperadorCreacion, FechaHoraCreacion, BienInversion) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                f.Ejercicio.IdSociedadEjercicio, f.IdProveedor, idAsiento, fecha, fecha, ahora, idPeriodo, Recortar(numero, 100),
                Recortar(nombreProveedor, 150), Recortar(nif, 30), pais, tipo, bienServicio, isp,
                total, tramos.Sum(t => t.Base), tramos.Sum(t => t.CuotaSoportada), tramos.Sum(t => t.CuotaAutorrepercutida), tramos.Sum(t => t.CuotaDeducible), en347,
                anulacion ? "ANULACION" : "REGISTRADO", anulacion ? $"Anulación de la {f.Rotulo.ToLowerInvariant()}" : f.Concepto, actor.ToString(), ahora, libro.BienInversion);
            var idLibro = await s.UltimoIdAsync();
            var orden = 1;
            var calificacion = !esDua && TiposFacturaCompra.Autoliquida(tipoFactura) ? "S2" : "S1";
            var clave = esDua || tipoFactura == TipoFacturaCompra.ImportacionBienes ? "13" : TiposFacturaCompra.EsIntracomunitaria(tipoFactura) ? "09" : "01";
            foreach (var t in tramos)
            {
                var idS = t.CuentaSoportado is null ? null : await s.EscalarAsync("SELECT IdCuentaContable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", f.Ejercicio.IdSociedadEjercicio, t.CuentaSoportado);
                var idR = t.CuentaRepercutido is null ? null : await s.EscalarAsync("SELECT IdCuentaContable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", f.Ejercicio.IdSociedadEjercicio, t.CuentaRepercutido);
                await s.EjecutarAsync(
                    "INSERT INTO DesglosesIVASoportado (IdIVASoportado, Orden, ClaveRegimen, CalificacionOperacion, CausaExencion, BaseImponible, TipoIVA, CuotaSoportada, " +
                    "CuotaDevengadaAutorrepercutida, PorcentajeDeducible, CuotaDeducible, IdCuentaIVASoportado, IdCuentaIVARepercutido) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    idLibro, orden++, clave, t.TipoIva == 0m && t.CuotaAutorrepercutida == 0m ? "N1" : calificacion, null, t.Base, t.TipoIva, t.CuotaSoportada,
                    t.CuotaAutorrepercutida, t.PorcentajeDeducible, t.CuotaDeducible, idS is null or DBNull ? null : idS, idR is null or DBNull ? null : idR);
            }
        }

        if (interiores.Count > 0 || dua.Count == 0)
            await RegistroAsync(false, f.NumeroFactura, libro.Total - libro.PagadoDua, interiores);
        if (dua.Count > 0)
            await RegistroAsync(true, string.IsNullOrWhiteSpace(f.NumeroDua) ? f.NumeroFactura : f.NumeroDua.Trim(), dua.Sum(t => t.Base + t.CuotaSoportada), dua);
    }

    /// <summary>
    /// Registro del libro de un asiento, para su contra-asiento. Los registros del ERP no suelen tener IdAsiento: si no hay
    /// ninguno enlazado, se busca el de la factura sin asiento por su número y su proveedor en el ejercicio.
    /// </summary>
    private static async Task<LibroCompra> LeerLibroAsync(ISesionDatos s, int idAsiento, FacturaCompra factura)
    {
        var cabecera = await s.ConsultarPrimeroAsync("SELECT IdIVASoportado, ImporteTotalFactura, BienInversion FROM IVASoportado WHERE IdAsiento = ?",
            f => (Id: f.Entero("IdIVASoportado"), Total: f.Decimal("ImporteTotalFactura"), Bien: f.Logico("BienInversion")), idAsiento);
        var idProveedor = factura.IdProveedor ?? await RepositorioFacturasCompra.ProveedorDeErpAsync(s, factura);
        if (cabecera.Id == 0 && idProveedor is int prov && !string.IsNullOrWhiteSpace(factura.NumeroFactura))
            cabecera = await s.ConsultarPrimeroAsync(
                "SELECT TOP 1 IdIVASoportado, ImporteTotalFactura, BienInversion FROM IVASoportado WHERE IdAsiento Is Null AND IdProveedor = ? AND Trim(NumeroFactura) = ? " +
                "AND (IdSociedadEjercicio = ? OR IdSociedadEjercicio Is Null) ORDER BY IdIVASoportado",
                f => (Id: f.Entero("IdIVASoportado"), Total: f.Decimal("ImporteTotalFactura"), Bien: f.Logico("BienInversion")),
                prov, factura.NumeroFactura.Trim(), factura.Ejercicio.IdSociedadEjercicio);
        // El ERP puede haber grabado el número de otra forma: el mismo proveedor, la misma fecha y el mismo total.
        if (cabecera.Id == 0 && idProveedor is int prov2 && factura.Fecha is DateTime fecha && factura.ImporteTotal is decimal total)
            cabecera = await s.ConsultarPrimeroAsync(
                "SELECT TOP 1 IdIVASoportado, ImporteTotalFactura, BienInversion FROM IVASoportado WHERE IdAsiento Is Null AND IdProveedor = ? AND FechaExpedicion = ? " +
                "AND ImporteTotalFactura = ? AND (IdSociedadEjercicio = ? OR IdSociedadEjercicio Is Null) ORDER BY IdIVASoportado",
                f => (Id: f.Entero("IdIVASoportado"), Total: f.Decimal("ImporteTotalFactura"), Bien: f.Logico("BienInversion")),
                prov2, fecha.Date, total, factura.Ejercicio.IdSociedadEjercicio);
        if (cabecera.Id == 0) return new LibroCompra(0m, []);
        // El despacho de aduanas tiene además el registro de importación del DUA (SOPORTADO_2): sus tramos se leen marcados para volver a su registro.
        if (factura.TipoFactura == TipoFacturaCompra.DespachoAduanas)
        {
            var registros = await s.ConsultarAsync(
                "SELECT i.IdIVASoportado, i.ImporteTotalFactura, i.BienInversion, t.Codigo FROM IVASoportado AS i LEFT JOIN TiposOperacion AS t ON t.IdTipoOperacion = i.IdTipoOperacion " +
                "WHERE i.IdAsiento = ? ORDER BY i.IdIVASoportado",
                f => (Id: f.Entero("IdIVASoportado"), Total: f.Decimal("ImporteTotalFactura"), Bien: f.Logico("BienInversion"), Dua: f.Texto("Codigo") == CodigoTipoImportacion), idAsiento);
            if (registros.Count > 0)
            {
                var todos = new List<TramoLibroCompra>();
                foreach (var r in registros.OrderBy(r => r.Dua)) todos.AddRange(await TramosAsync(r.Id, r.Dua));
                return new LibroCompra(registros.Where(r => !r.Dua).Sum(r => r.Total), todos, registros[0].Bien);
            }
        }
        return new LibroCompra(cabecera.Total, await TramosAsync(cabecera.Id, false), cabecera.Bien);

        Task<IReadOnlyList<TramoLibroCompra>> TramosAsync(int idLibro, bool importacion) => s.ConsultarAsync(
            "SELECT d.TipoIVA, d.BaseImponible, d.CuotaSoportada, d.CuotaDevengadaAutorrepercutida, d.PorcentajeDeducible, cs.Codigo AS CuentaS, cr.Codigo AS CuentaR " +
            "FROM (DesglosesIVASoportado AS d LEFT JOIN CuentasContables AS cs ON d.IdCuentaIVASoportado = cs.IdCuentaContable) " +
            "LEFT JOIN CuentasContables AS cr ON d.IdCuentaIVARepercutido = cr.IdCuentaContable WHERE d.IdIVASoportado = ? ORDER BY d.Orden",
            f => new TramoLibroCompra(f.Decimal("TipoIVA"), f.Decimal("BaseImponible"), f.Decimal("CuotaSoportada"), f.Decimal("CuotaDevengadaAutorrepercutida"),
                f.Texto("CuentaS"), f.Texto("CuentaR"), Deducible: f.EsNulo("PorcentajeDeducible") || f.Decimal("PorcentajeDeducible") > 0m, Importacion: importacion), idLibro);
    }

    private static string? Recortar(string? texto, int maximo) => texto is null ? null : texto.Length <= maximo ? texto : texto[..maximo];
}
