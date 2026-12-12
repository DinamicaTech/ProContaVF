using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Plantillas;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Importacion;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Conciliacion;

/// <summary>Imputación de una línea con su cuenta del ejercicio del asiento.</summary>
/// <param name="ImporteFirmado">Positivo: la contrapartida va al Debe (cargo); negativo: al Haber (abono).</param>
public sealed record ImputacionConciliada(int IdIdentidadContable, string? Cuenta, string? NombreCuenta, decimal ImporteFirmado, string? Concepto, int? IdCentroCoste);

/// <summary>
/// Propuesta de asiento de una línea N43 (norma43/conciliacion): el asiento que generaría contabilizarla, sin grabar nada, o los motivos por
/// los que no se puede. Se puede corregir el asiento (sus apuntes) antes de pasarla a <see cref="ServicioConciliacionN43.ContabilizarAsync(IReadOnlyList{PropuestaLineaN43}, Actor)"/>.
/// </summary>
/// <param name="IdAsientoActual">Asiento que ya tiene la línea (de ProContaVF o del ERP), si lo tiene.</param>
/// <param name="Regenera">La línea ya está contabilizada por ProContaVF: contabilizarla otra vez sustituye su asiento (mismo número).</param>
/// <param name="Reclasifica">
/// La línea está contabilizada contra la 555 de pendientes de su banco en un trimestre cerrado y su cuenta nueva es fiscal (norma43/conciliacion
/// 2026-11-29 09:40): su asiento no se toca y <see cref="Asiento"/> es la reclasificación de la 555 a la cuenta nueva, el día 1 del trimestre
/// activo, que se graba como lote propio (<see cref="ServicioConciliacionN43.LoteReclasificacion"/>).
/// </param>
/// <param name="SustituyeErp">
/// La línea está contabilizada en el ERP contra la 555 de pendientes de su banco y ya tiene cuenta: contabilizarla borra ese asiento (con copia
/// en «Asientos borrados…», como «Deshacer el asiento…») y graba el de ProContaVF, con otro número.
/// </param>
public sealed record PropuestaLineaN43(
    int IdLineaExtractoBancario,
    DateTime FechaOperacion,
    DateTime FechaValor,
    string Sentido,
    decimal Importe,
    string? Concepto,
    string? CuentaBanco,
    ContextoSociedadEjercicio? Contexto,
    AsientoPropuesto? Asiento,
    IReadOnlyList<ImputacionConciliada> Imputaciones,
    IReadOnlyList<Error> Errores,
    IReadOnlyList<string> Avisos,
    int? IdAsientoActual = null,
    bool Regenera = false,
    int? IdPlantilla = null,
    string? Tipo = null,
    bool Reclasifica = false,
    bool SustituyeErp = false)
{
    public bool Contabilizable => Errores.Count == 0 && Asiento is not null && Contexto is not null;

    /// <summary>Importe con signo desde el punto de vista del banco: positivo si entra dinero (abono, el banco al Debe).</summary>
    public decimal ImporteBanco => Sentido == ServicioConciliacionN43.Abono ? Importe : -Importe;

    public string Rotulo => $"Movimiento del {FechaOperacion:dd/MM/yyyy} de {Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €";
}

/// <summary>Resultado de contabilizar o deshacer varias líneas: lo que se hizo y lo que no, con sus motivos.</summary>
public sealed record ResultadoConciliacionN43(IReadOnlyDictionary<int, int> Asientos, IReadOnlyDictionary<int, IReadOnlyList<Error>> Rechazadas)
{
    public int Hechas => Asientos.Count;

    /// <summary>
    /// Al actualizar textos, las líneas de <see cref="Asientos"/> cuyo asiento ya tenía los textos que tocan: no se ha grabado nada
    /// (norma43/conciliacion/actualizar-textos).
    /// </summary>
    public IReadOnlyCollection<int> SinCambios { get; init; } = [];
}

/// <summary>
/// Conciliación bancaria asistida (norma43/conciliacion): genera con el motor de asientos un asiento por cada línea N43 con cuenta
/// asignada, de la 572 de su cuenta bancaria contra la cuenta (o cuentas, si está repartida) de sus imputaciones. Los apuntes salen de la
/// plantilla de sistema «Movimiento bancario (Norma 43)» (proceso <see cref="ClaveProceso"/>) con el motor de plantillas; primero se
/// proponen, sin grabar nada, y después se contabilizan. Una línea sin cuenta no se contabiliza (no hay cuenta puente). Cada asiento es un
/// lote automático propio de la línea: contabilizarla otra vez lo sustituye con el mismo número, y deshacer lo borra. Las líneas
/// contabilizadas en el ERP (su asiento es de ContaSol) no se regeneran; solo se deshacen si su asiento es «de banco limpio» (AsientosErpN43).
/// </summary>
public sealed class ServicioConciliacionN43(IBaseDatos bd, IMotorAsientos motor, ServicioPlantillasAsiento plantillas, IReloj? reloj = null,
    IFacturasLineaN43? facturas = null)
{
    public ServicioConciliacionN43(IBaseDatos bd) : this(bd, new MotorAsientosAccess(bd), new ServicioPlantillasAsiento(bd)) { }

    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;
    private readonly IFacturasLineaN43 _facturas = facturas ?? new FacturasEnlazadasN43(bd);

    /// <summary>Longitud del número de documento de un apunte.</summary>
    private const int LongitudDocumento = 100;

    /// <summary>Motor propietario de los asientos de la conciliación.</summary>
    public const string MotorPropietario = "norma43/conciliacion";
    public const string CodigoProceso = "LINEA_N43";

    /// <summary>Clave de proceso de la plantilla de sistema que da los apuntes.</summary>
    public const string ClaveProceso = "norma43";

    /// <summary>Los campos que da cada imputación de una línea a las fórmulas de su plantilla, para comprobarla en el mantenimiento.</summary>
    public static IReadOnlyList<string> CamposPlantilla { get; } =
        ["CuentaBanco", "NombreBanco", "Contrapartida", "NombreContrapartida", "Importe", "Sentido", "Concepto", "Centro", "Documento"];

    /// <summary>Estado de la fila de ContabilizacionesLineaExtracto mientras el asiento existe.</summary>
    public const string EstadoContabilizada = "CONTABILIZADA";

    /// <summary>Versión de las reglas con que se generó el asiento (ContabilizacionesLineaExtracto.VersionProceso; la migración del ERP usa 1).</summary>
    public const int VersionProceso = 2;

    public const string Cargo = "D";
    public const string Abono = "H";

    public static IdentidadLote Lote(int idLinea) => new(MotorPropietario, CodigoProceso, idLinea.ToString(CultureInfo.InvariantCulture));

    /// <summary>Proceso de la reclasificación de la 555 de pendientes a una cuenta fiscal en el trimestre activo (norma43/conciliacion 2026-11-29 09:40).</summary>
    public const string CodigoProcesoReclasificacion = "LINEA_N43_555";

    /// <summary>Lote de la reclasificación de una línea: uno por línea, que se sustituye o se borra con ella.</summary>
    public static IdentidadLote LoteReclasificacion(int idLinea) => new(MotorPropietario, CodigoProcesoReclasificacion, idLinea.ToString(CultureInfo.InvariantCulture));

    // ---------- proponer ----------

    /// <summary>
    /// Propone el asiento de cada línea, en el orden pedido, sin grabar nada. Las líneas que no existen o son de otra sociedad salen con su
    /// error. <paramref name="idSociedad"/> es la sociedad activa.
    /// </summary>
    public async Task<IReadOnlyList<PropuestaLineaN43>> ProponerAsync(string idSociedad, IReadOnlyCollection<int> idsLineas)
    {
        ArgumentNullException.ThrowIfNull(idsLineas);
        var lineas = await LeerLineasAsync(idsLineas);
        var contexto = await ContextoPropuestaAsync(idSociedad, idsLineas);
        var r = new List<PropuestaLineaN43>();
        foreach (var id in idsLineas)
        {
            if (!lineas.TryGetValue(id, out var l))
            {
                r.Add(SinLinea(id));
                continue;
            }
            r.Add(await ProponerLineaAsync(idSociedad, l, contexto));
        }
        return r;
    }

    /// <summary>Lo que comparten las propuestas de una llamada: plantilla, reglas de tipo, facturas enlazadas y cachés.</summary>
    private sealed record ContextoPropuesta(PlantillaAsiento Plantilla, IReadOnlyList<ConceptoN43> Conceptos, IReadOnlyDictionary<int, IReadOnlyList<FacturaEnlazadaN43>> Facturas,
        Dictionary<int, EjercicioConciliacion?> Ejercicios, Dictionary<int, string?> Terceros, DateTime Hoy);

    private async Task<ContextoPropuesta> ContextoPropuestaAsync(string idSociedad, IReadOnlyCollection<int> idsLineas) => new(
        await plantillas.DeProcesoAsync(ClaveProceso, idSociedad) ?? PlantillaConciliacionN43.Predeterminada,
        await ReglasConceptoN43.LeerAsync(bd), await _facturas.FacturasAsync(idsLineas), [], [], _reloj.Ahora.Date);

    /// <summary>
    /// Tipo de cada movimiento (ConceptosN43.ConceptoReducido; norma43/conciliacion 2026-11-13 10:50) para la rejilla de líneas N43: se
    /// calcula al vuelo con el código, el sentido, la entidad, el texto y la cuenta de la primera imputación. Sin regla, vacío.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, string?>> TiposAsync(IReadOnlyCollection<int> idsLineas)
    {
        ArgumentNullException.ThrowIfNull(idsLineas);
        var lineas = await LeerLineasAsync(idsLineas);
        var conceptos = await ReglasConceptoN43.LeerAsync(bd);
        var codigos = new Dictionary<int, string?>();
        var r = new Dictionary<int, string?>();
        foreach (var l in lineas.Values)
        {
            string? cuenta = null;
            if (l.Imputaciones.FirstOrDefault() is { } i)
            {
                if (!codigos.TryGetValue(i.IdIdentidad, out cuenta)) codigos[i.IdIdentidad] = cuenta = await UltimoCodigoAsync(i.IdIdentidad);
            }
            r[l.Id] = ReglasConceptoN43.Elegir(conceptos, Movimiento(l, cuenta))?.ConceptoReducido;
        }
        return r;
    }

    private static MovimientoConceptoN43 Movimiento(LineaLeida l, string? cuentaDestino) => new(l.ConceptoComun, l.Sentido, l.Entidad, l.Concepto, cuentaDestino);

    private async Task<PropuestaLineaN43> ProponerLineaAsync(string idSociedad, LineaLeida l, ContextoPropuesta cp)
    {
        var plantilla = cp.Plantilla;
        var ejercicios = cp.Ejercicios;
        var hoy = cp.Hoy;
        var errores = new List<Error>();
        var avisos = new List<string>();
        string? tipo = null;
        var registro = $"Movimiento del {l.FechaOperacion:dd/MM/yyyy} de {l.Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €";
        var reclasifica = false;
        var sustituyeErp = false;
        PropuestaLineaN43 Fin(ContextoSociedadEjercicio? ctx = null, string? banco = null, AsientoPropuesto? asiento = null, IReadOnlyList<ImputacionConciliada>? imp = null,
            bool regenera = false) =>
            new(l.Id, l.FechaOperacion, l.FechaValor, l.Sentido, l.Importe, l.Concepto, banco, ctx, asiento, imp ?? [], errores, avisos, l.IdAsiento, regenera,
                plantilla.IdPlantilla > 0 ? plantilla.IdPlantilla : null, tipo ?? ReglasConceptoN43.Elegir(cp.Conceptos, Movimiento(l, null))?.ConceptoReducido,
                reclasifica, sustituyeErp);

        if (!string.Equals(l.IdSociedad, idSociedad, StringComparison.OrdinalIgnoreCase))
        {
            errores.Add(new Error("Conciliacion.OtraSociedad", $"Este movimiento es de la sociedad {l.IdSociedad}.", registro,
                "Solo se contabilizan los movimientos de la sociedad activa.", $"Cambia a la sociedad {l.IdSociedad} para contabilizarlo."));
            return Fin();
        }
        if (l.LoteRevertido)
        {
            errores.Add(new Error("Conciliacion.LoteRevertido", "El extracto de este movimiento está revertido.", registro,
                "Los movimientos de un lote revertido no cuentan.", "Vuelve a importar el fichero si el movimiento es bueno."));
            return Fin();
        }

        // Ya contabilizada: por ProContaVF (se regenera) o fuera, en el ERP (no se toca, salvo que su asiento sea «de banco limpio» y la línea
        // ya tenga otra cuenta: entonces se sustituye o, si estaba aparcada en la 555 y es de un trimestre cerrado con cuenta fiscal, se
        // reclasifica; norma43/asignacion-cuentas 2026-12-08 10:23).
        var regenera = false;
        AsientoErpN43? asientoErp = null;
        if (l.IdAsiento is int actual)
        {
            if (l.AsientoEsDeLaLinea) regenera = true;
            else if ((asientoErp = await AsientoErpSustituibleAsync(l, actual)) is not null) sustituyeErp = true;
            else
            {
                errores.Add(new Error("Conciliacion.ContabilizadaFuera", $"Este movimiento ya está contabilizado en el asiento {actual}, que no generó ProContaVF.", registro,
                    "Se contabilizó en el ERP (o en ContaSol) y ese asiento no se regenera desde aquí.",
                    "Si hay que corregirlo, hazlo desde el Mayor con una plantilla de corrección o un asiento manual."));
                return Fin();
            }
        }

        // Cuenta bancaria y su 572.
        if (l.IdCuentaBancaria is null)
        {
            errores.Add(new Error("Conciliacion.SinCuentaBancaria", "El extracto de este movimiento no está asociado a ninguna cuenta bancaria de la sociedad.", registro,
                "Sin cuenta bancaria no sé a qué cuenta 572 va el movimiento.", "Asocia la cuenta en Bancos y vuelve a intentarlo."));
            return Fin(regenera: regenera);
        }

        var fechaMovimiento = FechaMovimiento(l);
        var ejercicioMovimiento = fechaMovimiento.Year;
        if (!ejercicios.TryGetValue(ejercicioMovimiento, out var ej))
            ejercicios[ejercicioMovimiento] = ej = await EjercicioAsync(idSociedad, ejercicioMovimiento);
        if (ej is null)
        {
            errores.Add(new Error("Conciliacion.SinEjercicio", $"La sociedad {idSociedad} no tiene el ejercicio {ejercicioMovimiento}.", registro,
                "El asiento va al ejercicio de la fecha del movimiento.", $"Da de alta el ejercicio {ejercicioMovimiento} en Parámetros y tablas › Ejercicios."));
            return Fin(regenera: regenera);
        }
        if (ej.Cerrado)
        {
            errores.Add(new Error("Conciliacion.EjercicioCerrado", $"El ejercicio {ej.Contexto.Ejercicio} está cerrado.", registro,
                "En un ejercicio cerrado no se generan asientos.", "Contabiliza el movimiento con un asiento manual en el ejercicio abierto, si procede."));
            return Fin(ej.Contexto, regenera: regenera);
        }
        var ctx = ej.Contexto;

        var banco = await IdentidadBancoAsync(l.IdCuentaBancaria.Value, fechaMovimiento);
        var cuentaBanco = banco is int ib ? await CuentaAsync(ctx, ib) : null;
        if (banco is null)
            errores.Add(new Error("Conciliacion.BancoSinCuenta", $"La cuenta bancaria {l.Ccc} no tiene cuenta contable (572).", registro,
                "La cuenta 572 de cada cuenta bancaria se configura en Bancos.", "Asígnale su cuenta 572 en Bancos y vuelve a intentarlo."));
        else if (cuentaBanco is null)
            errores.Add(new Error("Conciliacion.BancoNoEstaEnEjercicio", $"La cuenta contable de la cuenta bancaria {l.Ccc} no existe en el ejercicio {ctx.Ejercicio}.", registro,
                "La 572 del banco tiene que estar dada de alta en el ejercicio del movimiento.", $"Dala de alta en el plan de cuentas del ejercicio {ctx.Ejercicio}."));

        // Imputaciones: sin ninguna no hay asiento (no se usa cuenta puente).
        var imputaciones = new List<ImputacionConciliada>();
        foreach (var i in l.Imputaciones)
        {
            var cuenta = await CuentaAsync(ctx, i.IdIdentidad);
            if (cuenta is null)
            {
                var ultima = await UltimoCodigoAsync(i.IdIdentidad);
                errores.Add(new Error("Conciliacion.CuentaNoEstaEnEjercicio",
                    $"La cuenta asignada{(ultima is null ? "" : $" ({ultima})")} no existe en el ejercicio {ctx.Ejercicio}.", registro,
                    "Las cuentas del asiento tienen que estar dadas de alta en el ejercicio del movimiento.",
                    $"Dala de alta en el plan de cuentas del ejercicio {ctx.Ejercicio} o asigna otra cuenta al movimiento."));
            }
            imputaciones.Add(new ImputacionConciliada(i.IdIdentidad, cuenta?.Codigo, cuenta?.Nombre, i.ImporteFirmado, i.Concepto, i.IdCentro ?? cuenta?.IdCentro));
        }
        if (imputaciones.Count == 0)
            errores.Add(new Error("Conciliacion.SinCuenta", "Este movimiento no tiene cuenta asignada.", registro,
                "Sin cuenta de contrapartida no se genera el asiento: no se usa ninguna cuenta puente.", "Asígnale una cuenta y vuelve a contabilizarlo."));
        else
        {
            var esperado = l.Sentido == Cargo ? l.Importe : -l.Importe;
            var reparto = imputaciones.Sum(i => i.ImporteFirmado);
            if (reparto != esperado)
                errores.Add(new Error("Conciliacion.RepartoDescuadrado",
                    $"Las cuentas asignadas suman {Math.Abs(reparto).ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} € y el movimiento es de {l.Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €.",
                    registro, reparto == -esperado ? "El reparto tiene el signo cambiado (cargo y abono intercambiados)." : "El reparto entre cuentas no suma el importe del movimiento.",
                    "Corrige el reparto del movimiento entre sus cuentas."));
        }
        if (errores.Count > 0) return Fin(ctx, cuentaBanco?.Codigo, imp: imputaciones, regenera: regenera);

        // Aparcada en la 555 de pendientes de su banco (norma43/conciliacion 2026-11-29 09:40): con la cuenta nueva se regenera su asiento
        // (mismo número y misma fecha, también en un trimestre cerrado, porque el asiento de banco no lleva cuentas fiscales). Si la cuenta
        // nueva es fiscal y el movimiento es de un trimestre cerrado, el asiento de la 555 no se toca: se reclasifica la 555 a la cuenta nueva
        // el día 1 del trimestre activo.
        var fiscal = ReglasAsiento.AfectaTrimestreFiscal(imputaciones.Select(i => i.Cuenta));
        if ((regenera || sustituyeErp) && fiscal is not null && ej.TrimestreActivo is int activo and >= 1 and <= 4
            && fechaMovimiento < TrimestreContable.Inicio(ctx.Ejercicio, activo)
            && await PendientesDelAsientoAsync(l, ctx, fechaMovimiento, asientoErp) is { } pendientes)
        {
            if (imputaciones.All(i => i.Cuenta == pendientes.Codigo))
            {
                errores.Add(new Error("Conciliacion.SigueEnPendientes", $"Este movimiento sigue en la {pendientes.Codigo} de pendientes.", registro,
                    "No hay nada que cambiar en su asiento.", "Asígnale la cuenta buena con «Asignar cuenta…» (F2)."));
                return Fin(ctx, cuentaBanco?.Codigo, imp: imputaciones, regenera: regenera);
            }
            reclasifica = true;
            sustituyeErp = false;
            var fechaReclas = TrimestreContable.Inicio(ctx.Ejercicio, activo);
            avisos.Add($"El movimiento es de un trimestre cerrado y la cuenta {fiscal} es fiscal: su asiento {l.IdAsiento} con la {pendientes.Codigo} se queda como está " +
                       $"y se graba una reclasificación de la {pendientes.Codigo} a la cuenta nueva el {fechaReclas:dd/MM/yyyy}, primer día del trimestre activo.");
            return Fin(ctx, cuentaBanco?.Codigo, Reclasificacion(l, imputaciones, pendientes.Codigo, fechaReclas), imputaciones, regenera);
        }
        if (sustituyeErp && asientoErp is not null && ej.TrimestreActivo is int activoErp and >= 1 and <= 4
            && fechaMovimiento < TrimestreContable.Inicio(ctx.Ejercicio, activoErp)
            && ReglasAsiento.AfectaTrimestreFiscal(asientoErp.Cuentas.Select(c => (string?)c).Concat(imputaciones.Select(i => i.Cuenta))) is { } fiscalErp)
        {
            errores.Add(new Error("Conciliacion.ErpTrimestreCerrado", $"Este movimiento se contabilizó en el ERP (asiento {l.IdAsiento}) en un trimestre cerrado y la {fiscalErp} es fiscal.",
                registro, "Sustituir su asiento cambiaría un trimestre ya presentado.", "Corrígelo desde el Mayor con un asiento en el trimestre activo."));
            return Fin(ctx, cuentaBanco?.Codigo, imp: imputaciones, regenera: regenera);
        }
        if (sustituyeErp)
            avisos.Add($"Está contabilizado en el ERP (asiento {l.IdAsiento}): ese asiento se borrará, con copia en «Asientos borrados…», " +
                       "y se grabará uno nuevo de ProContaVF con otro número.");

        // La plantilla da los apuntes (un registro por imputación, agrupando el banco); la fecha la fija la conciliación.
        // Fecha (norma43/conciliacion 2026-11-13 09:45): la del movimiento aunque sea de un trimestre cerrado, porque el asiento de banco no
        // toca el IVA ni las retenciones; solo si lleva una cuenta fiscal del trimestre (p. ej. imputado a la 640) va al trimestre activo.
        var fecha = fiscal is null
            ? fechaMovimiento
            : TrimestreContable.FechaAsiento(fechaMovimiento, ctx.Ejercicio, TrimestreContable.Activo(ej.TrimestreActivo, ctx.Ejercicio, hoy));
        if (fecha != fechaMovimiento) avisos.Add($"El movimiento es de un trimestre cerrado: el asiento va al {fecha:dd/MM/yyyy}, primer día del trimestre activo.");
        if (regenera) avisos.Add($"Ya está contabilizado en el asiento {l.IdAsiento}: contabilizarlo otra vez lo sustituye.");
        var banco572 = cuentaBanco!;

        // Textos (norma43/conciliacion 2026-11-13 10:50): tipo y frase de ConceptosN43 (con la cuenta de la primera imputación), nombre del
        // tercero de la cuenta (o la cuenta) y, si hay facturas enlazadas, su descripción abreviada o sus números en el concepto y su número
        // en el documento de los apuntes.
        var regla = ReglasConceptoN43.Elegir(cp.Conceptos, Movimiento(l, imputaciones[0].Cuenta));
        tipo = regla?.ConceptoReducido;
        var nombres = new List<string>();
        foreach (var i in imputaciones)
            if ((await NombreTerceroAsync(idSociedad, i.IdIdentidadContable, cp.Terceros) ?? i.NombreCuenta) is { Length: > 0 } nombre) nombres.Add(nombre);
        var descripcion = Descripcion(regla, l.Sentido, nombres, l.NombreCuentaBancaria ?? banco572.Nombre);
        var enlazadas = cp.Facturas.GetValueOrDefault(l.Id) ?? [];
        var concepto = ConceptoConFacturas(descripcion, enlazadas);
        var documento = DocumentoFacturas(enlazadas) ?? DocumentoBanco(l.Documento);
        var registros = imputaciones.Select((i, n) => new RegistroProceso($"{l.Id}.{n + 1}", fechaMovimiento, new Dictionary<string, object?>
        {
            ["CuentaBanco"] = banco572.Codigo,
            ["NombreBanco"] = banco572.Nombre,
            ["Contrapartida"] = i.Cuenta,
            ["NombreContrapartida"] = i.NombreCuenta,
            ["Importe"] = i.ImporteFirmado,
            ["Sentido"] = l.Sentido,
            ["Concepto"] = concepto,
            ["Centro"] = i.IdCentroCoste,
            ["Documento"] = documento,
        })).ToList();
        var entorno = new EntornoSociedad(ctx, TrimestreActivo: ej.TrimestreActivo,
            Centros: await bd.EjecutarAsync(s => ServicioPlantillasAsiento.CentrosAsync(s, ctx.IdSociedad)));
        var propuesta = MotorPlantillas.Proponer(plantilla, new OrigenProceso(ClaveProceso, registros), null, entorno, fecha);
        if (!propuesta.EsCorrecto)
        {
            errores.AddRange(propuesta.Errores);
            return Fin(ctx, banco572.Codigo, imp: imputaciones, regenera: regenera);
        }
        if (propuesta.Valor.Asientos.Count != 1)
        {
            errores.Add(new Error("Conciliacion.PlantillaNoValida", $"La plantilla «{plantilla.Nombre}» genera {propuesta.Valor.Asientos.Count} asientos para un movimiento.", registro,
                "Cada movimiento se contabiliza en un único asiento.", "Corrige la plantilla en el mantenimiento de plantillas (un solo número de asiento y agrupar por cuenta)."));
            return Fin(ctx, banco572.Codigo, imp: imputaciones, regenera: regenera);
        }
        var asiento = propuesta.Valor.Asientos[0] with
        {
            Descripcion = descripcion,
            Apuntes = propuesta.Valor.Asientos[0].Apuntes.Select(a => a with { Documento = a.Documento ?? documento }).ToList(),
        };
        if (ErrorBanco(asiento, banco572.Codigo, l.Sentido == Abono ? l.Importe : -l.Importe, registro) is { } eb)
        {
            errores.Add(eb);
            return Fin(ctx, banco572.Codigo, imp: imputaciones, regenera: regenera);
        }
        return Fin(ctx, banco572.Codigo, asiento, imputaciones, regenera);
    }

    /// <summary>
    /// Fecha contable del movimiento: la fecha valor, como hacía el ERP (en 589 de sus 6.587 asientos de banco solo coincidía con ella y en 9
    /// solo con la de operación); si la fecha valor es de un año anterior al de la operación (un cargo del 5 de enero con valor del 29 de
    /// diciembre), la de operación, para que el movimiento quede en el ejercicio de su extracto.
    /// </summary>
    public static DateTime FechaMovimiento(DateTime fechaOperacion, DateTime fechaValor) =>
        fechaValor.Year < fechaOperacion.Year ? fechaOperacion.Date : fechaValor.Date;

    private static DateTime FechaMovimiento(LineaLeida l) => FechaMovimiento(l.FechaOperacion, l.FechaValor);

    /// <summary>
    /// Reclasificación de la 555 de pendientes a las cuentas de la línea (norma43/conciliacion 2026-11-29 09:40): cada cuenta por su importe en
    /// el mismo lado que tendría en el asiento del banco (al Debe en un cargo) y la 555 por el total al lado contrario.
    /// </summary>
    internal static AsientoPropuesto Reclasificacion(int idLinea, IReadOnlyList<ImputacionConciliada> imputaciones, string cuentaPendientes, DateTime fecha, string? conceptoBanco)
    {
        var descripcion = Recortar($"Reclasificación de la {cuentaPendientes}: movimiento bancario {idLinea}", ReglasAsiento.LongitudDescripcion);
        var concepto = Recortar(string.IsNullOrWhiteSpace(conceptoBanco) ? descripcion : $"{descripcion} · {conceptoBanco.Trim()}", ReglasAsiento.LongitudDescripcion);
        var apuntes = new List<ApuntePropuesto>();
        foreach (var i in imputaciones)
            apuntes.Add(new ApuntePropuesto(i.Cuenta!, i.ImporteFirmado > 0, Math.Abs(i.ImporteFirmado), concepto, null, i.IdCentroCoste));
        var neto = imputaciones.Sum(i => i.ImporteFirmado);
        apuntes.Add(new ApuntePropuesto(cuentaPendientes, neto < 0, Math.Abs(neto), concepto, null, null));
        return new AsientoPropuesto(1, fecha, descripcion, apuntes);
    }

    private static AsientoPropuesto Reclasificacion(LineaLeida l, IReadOnlyList<ImputacionConciliada> imputaciones, string cuentaPendientes, DateTime fecha) =>
        Reclasificacion(l.Id, imputaciones, cuentaPendientes, fecha, l.Concepto);

    /// <summary>
    /// Si el asiento del ERP de la línea se puede sustituir («de banco limpio», con la cuenta de su banco y sin otras líneas) y la línea ya
    /// tiene otra cuenta que la de ese asiento, el asiento; si no, null (norma43/asignacion-cuentas 2026-12-08 10:23; antes solo las
    /// aparcadas en la 555 de pendientes).
    /// </summary>
    private async Task<AsientoErpN43?> AsientoErpSustituibleAsync(LineaLeida l, int idAsiento)
    {
        if (l.IdCuentaBancaria is not int cb || l.IdSociedadEjercicioAsiento is not int idEj || l.EjercicioAsiento is not int anio || l.Imputaciones.Count == 0) return null;
        var a = (await bd.EjecutarAsync(s => AsientosErpN43.LeerAsync(s, [idAsiento]))).GetValueOrDefault(idAsiento);
        if (a is null || a.Lineas.Count > 1) return null;
        var ctx = new ContextoSociedadEjercicio(l.IdSociedad, idEj, anio);
        var fecha = FechaMovimiento(l);
        var banco = await IdentidadBancoAsync(cb, fecha) is int ib ? (await CuentaAsync(ctx, ib))?.Codigo : null;
        if (banco is null || AsientosErpN43.Bloqueo(a, banco) is not null) return null;
        // Solo si la cuenta cambia de verdad: con la misma contrapartida, el asiento del ERP se queda.
        var contrapartidas = a.Cuentas.Select(c => (c ?? "").Trim()).Where(c => c.Length > 0 && c != banco.Trim()).Distinct().ToList();
        var nuevas = new List<string>();
        foreach (var i in l.Imputaciones)
            if ((await CuentaAsync(ctx, i.IdIdentidad))?.Codigo is { } codigo) nuevas.Add(codigo.Trim());
        return nuevas.Count > 0 && contrapartidas.Count > 0 && nuevas.Distinct().OrderBy(c => c, StringComparer.Ordinal).SequenceEqual(contrapartidas.OrderBy(c => c, StringComparer.Ordinal))
            ? null : a;
    }

    /// <summary>La 555 de pendientes del banco de la línea si su asiento actual (de ProContaVF o del ERP) la lleva; si no, null.</summary>
    private async Task<CuentaLeida?> PendientesDelAsientoAsync(LineaLeida l, ContextoSociedadEjercicio ctx, DateTime fecha, AsientoErpN43? asientoErp)
    {
        if (l.IdCuentaBancaria is not int cb || l.IdAsiento is not int idAsiento) return null;
        var pendientes = await bd.EjecutarAsync(s => CuentaPendientesN43.IdentidadAsync(s, cb, fecha));
        if (pendientes is not int ip || await CuentaAsync(ctx, ip) is not { } cuenta) return null;
        IEnumerable<string?> cuentas = asientoErp is not null ? asientoErp.Cuentas
            : (await motor.ObtenerAsync(idAsiento))?.Apuntes.Select(a => (string?)a.CodigoCuenta) ?? [];
        return cuentas.Any(c => string.Equals((c ?? "").Trim(), cuenta.Codigo, StringComparison.Ordinal)) ? cuenta : null;
    }

    /// <summary>
    /// Descripción corta del asiento (norma43/conciliacion 2026-11-13 10:50): la frase de su tipo y el nombre (el de la contrapartida o, si la
    /// regla lo dice, el del banco); si el movimiento está repartido, el primer nombre y « y otras». Sin regla, «Pago a» o «Cobro de».
    /// </summary>
    public static string Descripcion(ConceptoN43? regla, string sentido, IReadOnlyList<string> nombres, string? nombreBanco)
    {
        var frase = regla?.Frase is { Length: > 0 } f ? f : ReglasConceptoN43.FraseSinTipo(sentido);
        var nombre = regla?.NombreDe == NombreConceptoN43.Banco ? nombreBanco
            : nombres.Count switch { 0 => null, 1 => nombres[0], _ => nombres[0] + " y otras" };
        return Recortar(string.IsNullOrWhiteSpace(nombre) ? frase : $"{frase} {nombre.Trim()}", ReglasAsiento.LongitudDescripcion);
    }

    /// <summary>
    /// Concepto de los dos apuntes: la descripción corta y, si la línea tiene facturas enlazadas, « · » y la descripción abreviada de la
    /// factura (o su número si no tiene) o, con varias, « · Fras. » y sus números. Se recorta el final, nunca el principio.
    /// </summary>
    public static string ConceptoConFacturas(string descripcion, IReadOnlyList<FacturaEnlazadaN43> facturas)
    {
        var sufijo = facturas.Count switch
        {
            0 => "",
            1 => " · " + (facturas[0].DescripcionAbreviada is { Length: > 0 } d ? d.Trim() : $"Fra. {facturas[0].Numero}"),
            _ => " · Fras. " + string.Join(", ", facturas.Select(x => x.Numero)),
        };
        return Recortar(descripcion + sufijo, ReglasAsiento.LongitudDescripcion);
    }

    /// <summary>Documento de los apuntes si hay facturas enlazadas: sus números.</summary>
    public static string? DocumentoFacturas(IReadOnlyList<FacturaEnlazadaN43> facturas) =>
        facturas.Count == 0 ? null : Recortar(string.Join(", ", facturas.Select(x => x.Numero)), LongitudDocumento);

    private static string Recortar(string texto, int longitud) => texto.Length <= longitud ? texto : texto[..longitud].TrimEnd();

    /// <summary>Documento del banco para los apuntes (el número de recibo en las remesas); nada si viene vacío o a ceros.</summary>
    internal static string? DocumentoBanco(string? documento) =>
        string.IsNullOrWhiteSpace(documento) || documento.Trim().All(c => c == '0') ? null : documento.Trim();

    /// <summary>Nombre del tercero (cliente o proveedor de la sociedad) de la cuenta, si la cuenta es de un tercero.</summary>
    private Task<string?> NombreTerceroAsync(string idSociedad, int idIdentidad, Dictionary<int, string?> cache)
    {
        if (cache.TryGetValue(idIdentidad, out var n)) return Task.FromResult(n);
        return bd.EjecutarAsync(async s =>
        {
            var nombre = await s.EscalarAsync(
                "SELECT TOP 1 t.Nombre FROM (CuentasClientesSociedad AS c INNER JOIN Clientes AS x ON c.IdCliente = x.IdCliente) INNER JOIN Terceros AS t ON x.IdTercero = t.IdTercero " +
                "WHERE c.IdIdentidadContable = ? AND c.IdSociedad = ? ORDER BY c.IdCuentaClienteSociedad", idIdentidad, idSociedad)
                ?? await s.EscalarAsync(
                "SELECT TOP 1 t.Nombre FROM (CuentasProveedoresSociedad AS c INNER JOIN Proveedores AS x ON c.IdProveedor = x.IdProveedor) INNER JOIN Terceros AS t ON x.IdTercero = t.IdTercero " +
                "WHERE c.IdIdentidadContable = ? AND c.IdSociedad = ? ORDER BY c.IdCuentaProveedorSociedad", idIdentidad, idSociedad);
            var texto = nombre is string t && !string.IsNullOrWhiteSpace(t) ? t.Trim() : null;
            cache[idIdentidad] = texto;
            return texto;
        });
    }

    /// <summary>
    /// El asiento lleva el movimiento entero en la cuenta del banco: la suma de sus apuntes (Debe − Haber) es el importe del movimiento con
    /// el signo del banco. Así una propuesta corregida a mano no puede contabilizar otro importe ni otro banco.
    /// </summary>
    internal static Error? ErrorBanco(AsientoPropuesto asiento, string cuentaBanco, decimal importeBanco, string registro)
    {
        var neto = asiento.Apuntes.Where(a => a.Cuenta == cuentaBanco).Sum(a => a.Debe - a.Haber);
        return neto == importeBanco ? null
            : new Error("Conciliacion.BancoNoCuadra", $"El asiento no lleva el movimiento entero en la cuenta del banco {cuentaBanco}.", registro,
                $"El banco suma {neto.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} € y el movimiento es de {importeBanco.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €.",
                "Deja en el asiento el importe del movimiento en la cuenta del banco y reparte solo la contrapartida.");
    }

    private static PropuestaLineaN43 SinLinea(int id) =>
        new(id, default, default, "", 0m, null, null, null, null, [],
            [new Error("Conciliacion.NoExiste", $"No encuentro el movimiento {id}.", $"Movimiento {id}", "Se ha borrado o el extracto se ha revertido.", "Vuelve a cargar la lista de movimientos.")], []);

    // ---------- contabilizar ----------

    /// <summary>
    /// Propone y contabiliza las líneas indicadas; las que no se pueden contabilizar quedan en <see cref="ResultadoConciliacionN43.Rechazadas"/>.
    /// <paramref name="avance"/> recibe, antes de cada línea, su número (desde 1) y su rótulo, para el aviso de espera.
    /// </summary>
    public async Task<ResultadoConciliacionN43> ContabilizarLineasAsync(string idSociedad, IReadOnlyCollection<int> idsLineas, Actor actor, Action<int, string>? avance = null) =>
        await ContabilizarAsync(await ProponerAsync(idSociedad, idsLineas), actor, avance);

    /// <summary>
    /// Contabiliza las propuestas (tal cual o con los apuntes corregidos): cada línea en su transacción, con su asiento como lote automático
    /// propio y su fila en ContabilizacionesLineaExtracto. Si una falla, las demás siguen. Antes de grabar se vuelve a comprobar que la línea
    /// sigue igual (sin contabilizar fuera, mismo importe) y que el asiento lleva el movimiento entero en la cuenta del banco.
    /// </summary>
    public async Task<ResultadoConciliacionN43> ContabilizarAsync(IReadOnlyList<PropuestaLineaN43> propuestas, Actor actor, Action<int, string>? avance = null)
    {
        ArgumentNullException.ThrowIfNull(propuestas);
        var hechas = new Dictionary<int, int>();
        var rechazadas = new Dictionary<int, IReadOnlyList<Error>>();
        var actuales = await LeerLineasAsync(propuestas.Select(p => p.IdLineaExtractoBancario).ToList());
        var numero = 0;
        foreach (var p in propuestas)
        {
            avance?.Invoke(++numero, p.Rotulo);
            if (!p.Contabilizable)
            {
                rechazadas[p.IdLineaExtractoBancario] = p.Errores.Count > 0 ? p.Errores
                    : [new Error("Conciliacion.SinPropuesta", "No hay asiento propuesto para este movimiento.", p.Rotulo, null, "Vuelve a proponer el asiento.")];
                continue;
            }
            // Las del ERP solo si se propusieron para sustituir o reclasificar su asiento, y con el mismo asiento.
            if (!actuales.TryGetValue(p.IdLineaExtractoBancario, out var l) || l.LoteRevertido || l.Importe != p.Importe || l.Sentido != p.Sentido
                || (l.IdAsiento is not null && !l.AsientoEsDeLaLinea && !(p.SustituyeErp || p.Reclasifica))
                || ((p.SustituyeErp || p.Reclasifica) && l.IdAsiento != p.IdAsientoActual))
            {
                rechazadas[p.IdLineaExtractoBancario] =
                [
                    new Error("Conciliacion.HaCambiado", "El movimiento ha cambiado desde que se propuso su asiento.", p.Rotulo,
                        "Otra persona lo ha contabilizado, revertido o modificado.", "Vuelve a proponer el asiento."),
                ];
                continue;
            }
            var r = await GrabarAsync(p, actor);
            if (r.EsCorrecto) hechas[p.IdLineaExtractoBancario] = r.Valor;
            else rechazadas[p.IdLineaExtractoBancario] = r.Errores;
        }
        return new ResultadoConciliacionN43(hechas, rechazadas);
    }

    private async Task<Resultado<int>> GrabarAsync(PropuestaLineaN43 p, Actor actor)
    {
        var propuesta = p.Asiento!;
        var id = p.IdLineaExtractoBancario;
        // Notas del asiento: el texto completo del movimiento N43 (norma43/conciliacion 2026-11-13 10:50).
        var asiento = new Asiento(p.Contexto!, propuesta.Fecha, propuesta.Descripcion) { IdPlantilla = p.Reclasifica ? null : p.IdPlantilla, Notas = p.Concepto };
        foreach (var x in propuesta.Apuntes)
        {
            var apunte = x.AlDebe ? Apunte.AlDebe(x.Cuenta, x.Importe, x.Concepto) : Apunte.AlHaber(x.Cuenta, x.Importe, x.Concepto);
            apunte.NumeroDocumento = x.Documento;
            apunte.IdCentroCoste = x.IdCentroCoste;
            asiento.Apuntes.Add(apunte);
        }
        // Reclasificación de la 555 en el trimestre activo (norma43/conciliacion 2026-11-29 09:40): lote propio; el asiento del banco no cambia.
        if (p.Reclasifica)
        {
            var rr = await motor.ReemplazarLoteAsync(p.Contexto!, LoteReclasificacion(id), [asiento], actor, $"Reclasificar desde la 555 de pendientes el movimiento bancario {id}");
            return rr.EsCorrecto ? Resultado<int>.Correcto(rr.Valor[0]) : Resultado<int>.Fallo(rr.Errores);
        }
        if (ErrorBanco(propuesta, p.CuentaBanco ?? "", p.ImporteBanco, p.Rotulo) is { } eb) return Resultado<int>.Fallo(eb);
        // Aparcada en la 555 en el ERP: primero se borra su asiento de ContaSol, como «Deshacer el asiento…».
        if (p.SustituyeErp && p.IdAsientoActual is int idErp)
        {
            var lineas = await LeerLineasAsync([id]);
            if (!lineas.TryGetValue(id, out var leida)) return Resultado<int>.Fallo(SinLinea(id).Errores);
            var erp = (await bd.EjecutarAsync(s => AsientosErpN43.LeerAsync(s, [idErp]))).GetValueOrDefault(idErp);
            var borrado = await DeshacerErpAsync(leida, idErp, erp, p.Rotulo, actor, $"Sustituir el asiento del ERP del movimiento bancario {id}, aparcado en la 555 de pendientes, por el de su cuenta");
            if (!borrado.EsCorrecto) return Resultado<int>.Fallo(borrado.Errores);
        }
        var motivo = p.Regenera ? $"Volver a contabilizar el movimiento bancario {id}" : $"Contabilizar el movimiento bancario {id}";
        var r = await motor.ReemplazarLoteAsync(p.Contexto!, Lote(id), [asiento], actor, motivo, new TrabajoLote(
            Despues: async (s, ids) =>
            {
                await s.EjecutarAsync("DELETE FROM ContabilizacionesLineaExtracto WHERE IdLineaExtractoBancario = ?", id);
                await s.EjecutarAsync(
                    "INSERT INTO ContabilizacionesLineaExtracto (IdLineaExtractoBancario, IdAsiento, Estado, VersionProceso, FechaHora, Operador) VALUES (?, ?, ?, ?, ?, ?)",
                    id, ids[0], EstadoContabilizada, VersionProceso, _reloj.Ahora, actor.Nombre);
                return Resultado.Correcto();
            }));
        if (!r.EsCorrecto) return Resultado<int>.Fallo(r.Errores);
        // Si tenía una reclasificación de la 555 (su cuenta era fiscal y ya no hace falta), se borra.
        await QuitarReclasificacionAsync(p.Contexto!, id, actor, $"La cuenta del movimiento bancario {id} ya va en su asiento: sobra la reclasificación de la 555");
        return Resultado<int>.Correcto(r.Valor[0]);
    }

    /// <summary>Borra la reclasificación de la 555 de una línea, si la tiene (norma43/conciliacion 2026-11-29 09:40).</summary>
    private async Task<Resultado> QuitarReclasificacionAsync(ContextoSociedadEjercicio ctx, int idLinea, Actor actor, string motivo)
    {
        var existe = await bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(
            "SELECT COUNT(*) FROM Asientos WHERE EsAutomatico = True AND MotorPropietario = ? AND CodigoProceso = ? AND ClaveEjecucion = ?",
            MotorPropietario, CodigoProcesoReclasificacion, idLinea.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture) > 0);
        if (!existe) return Resultado.Correcto();
        var r = await motor.EliminarLoteAsync(ctx, LoteReclasificacion(idLinea), actor, motivo);
        return r.EsCorrecto ? Resultado.Correcto() : Resultado.Fallo(r.Errores);
    }

    // ---------- actualizar textos ----------

    /// <summary>
    /// Vuelve a calcular la descripción, las notas, el concepto y el documento de los asientos de las líneas ya contabilizadas por
    /// ProContaVF (norma43/conciliacion 2026-11-13 10:50), p. ej. al enlazar una factura o cambiar su descripción abreviada o su número.
    /// Es el mismo asiento, con sus fechas, cuentas e importes; el motor lo registra con su motivo y lo admite también en un trimestre
    /// cerrado, porque no tiene efecto fiscal. Las líneas del ERP no se tocan; en un ejercicio cerrado no se actualiza y se dice. Si la
    /// propuesta ya no lleva las mismas cuentas e importes, no se toca: hay que volver a contabilizar la línea.
    /// </summary>
    public async Task<ResultadoConciliacionN43> ActualizarTextosAsync(string idSociedad, IReadOnlyCollection<int> idsLineas, Actor actor, string? motivo = null)
    {
        ArgumentNullException.ThrowIfNull(idsLineas);
        var hechas = new Dictionary<int, int>();
        var rechazadas = new Dictionary<int, IReadOnlyList<Error>>();
        var sinCambios = new List<int>();
        var lineas = await LeerLineasAsync(idsLineas);
        var cp = await ContextoPropuestaAsync(idSociedad, idsLineas);
        foreach (var id in idsLineas)
        {
            if (!lineas.TryGetValue(id, out var l) || !string.Equals(l.IdSociedad, idSociedad, StringComparison.OrdinalIgnoreCase))
            {
                rechazadas[id] = SinLinea(id).Errores;
                continue;
            }
            var registro = $"Movimiento del {l.FechaOperacion:dd/MM/yyyy} de {l.Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €";
            if (l.IdAsiento is not int idAsiento || !l.AsientoEsDeLaLinea)
            {
                rechazadas[id] = [l.IdAsiento is null
                    ? new Error("Conciliacion.NoContabilizada", "Este movimiento no está contabilizado.", registro, null, "Contabilízalo primero.")
                    : new Error("Conciliacion.ContabilizadaFuera", $"El asiento {l.IdAsiento} de este movimiento no lo generó ProContaVF.", registro,
                        "Se contabilizó en el ERP (o en ContaSol) y sus textos no se regeneran desde aquí.", "Si hay que cambiarlos, hazlo desde el Mayor.")];
                continue;
            }
            var actual = await motor.ObtenerAsync(idAsiento);
            if (actual is null)
            {
                rechazadas[id] = [new Error("Conciliacion.NoContabilizada", "El asiento de este movimiento ya no existe.", registro, null, "Vuelve a contabilizarlo.")];
                continue;
            }
            if (await EjercicioCerradoAsync(actual.Contexto.IdSociedadEjercicio))
            {
                rechazadas[id] = [new Error("Conciliacion.EjercicioCerrado", $"El ejercicio {actual.Contexto.Ejercicio} está cerrado: no actualizo los textos del asiento {idAsiento}.",
                    registro, "Un ejercicio cerrado no admite cambios en sus asientos.", "Si hace falta, reabre el ejercicio con el proceso contable autorizado.")];
                continue;
            }
            var p = await ProponerLineaAsync(idSociedad, l, cp);
            if (p.Asiento is null)
            {
                rechazadas[id] = p.Errores;
                continue;
            }
            // Con la reclasificación de la 555 su asiento del banco se queda como está: no hay textos que tocar.
            if (p.Reclasifica)
            {
                hechas[id] = idAsiento;
                sinCambios.Add(id);
                continue;
            }
            // Mismos apuntes (cuenta, lado e importe) en el mismo orden: solo cambian los textos.
            var nuevos = p.Asiento.Apuntes;
            if (nuevos.Count != actual.Apuntes.Count || nuevos.Zip(actual.Apuntes).Any(x =>
                    x.First.Cuenta != x.Second.CodigoCuenta.Trim() || x.First.Debe != x.Second.Debe.Valor || x.First.Haber != x.Second.Haber.Valor))
            {
                rechazadas[id] = [new Error("Conciliacion.AsientoDistinto", $"El asiento {idAsiento} ya no lleva las cuentas o importes que tocan.", registro,
                    "Han cambiado las cuentas asignadas al movimiento después de contabilizarlo.", "Vuelve a contabilizar el movimiento para regenerar el asiento.")];
                continue;
            }
            // Si ya tiene los textos que tocan, no se graba nada: así ventas, compras y terceros pueden avisar en cada guardado sin
            // llenar el registro de cambios (norma43/conciliacion/actualizar-textos).
            if (Igual(actual.Descripcion, p.Asiento.Descripcion) && Igual(actual.Notas, l.Concepto) && actual.Apuntes.Zip(nuevos).All(x =>
                    Igual(x.First.Descripcion, x.Second.Concepto) && Igual(x.First.NumeroDocumento, x.Second.Documento)))
            {
                hechas[id] = idAsiento;
                sinCambios.Add(id);
                continue;
            }
            actual.Descripcion = p.Asiento.Descripcion;
            actual.Notas = l.Concepto;
            foreach (var (apunte, nuevo) in actual.Apuntes.Zip(nuevos))
            {
                apunte.Descripcion = nuevo.Concepto;
                apunte.NumeroDocumento = nuevo.Documento;
            }
            var r = await motor.ReemplazarLoteAsync(actual.Contexto, Lote(id), [actual], actor,
                string.IsNullOrWhiteSpace(motivo) ? $"Actualizar los textos del movimiento bancario {id}" : motivo.Trim());
            if (r.EsCorrecto) hechas[id] = r.Valor[0];
            else rechazadas[id] = r.Errores;
        }
        return new ResultadoConciliacionN43(hechas, rechazadas) { SinCambios = sinCambios };
    }

    private static bool Igual(string? a, string? b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.Ordinal);

    private Task<bool> EjercicioCerradoAsync(int idSociedadEjercicio) => bd.EjecutarAsync(async s =>
        await s.EscalarAsync("SELECT EjercicioCerrado FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?", idSociedadEjercicio) is bool b && b);

    // ---------- deshacer ----------

    /// <summary>
    /// Deshace la contabilización de las líneas: borra su asiento (con el motor, que lo registra con el motivo) y su fila de
    /// ContabilizacionesLineaExtracto; la línea vuelve a estar pendiente. Las de ProContaVF y las del ERP con asiento «de banco limpio» (este con copia en «Asientos borrados…»,
    /// y con él las demás líneas que lo compartían), si el trimestre lo permite (si no, el motor lo rechaza y lo dice).
    /// </summary>
    public async Task<ResultadoConciliacionN43> DeshacerAsync(string idSociedad, IReadOnlyCollection<int> idsLineas, Actor actor, string motivo)
    {
        ArgumentNullException.ThrowIfNull(idsLineas);
        var hechas = new Dictionary<int, int>();
        var rechazadas = new Dictionary<int, IReadOnlyList<Error>>();
        if (string.IsNullOrWhiteSpace(motivo))
        {
            foreach (var id in idsLineas)
                rechazadas[id] = [new Error("Conciliacion.SinMotivo", "Falta el motivo para deshacer la contabilización.", $"Movimiento {id}",
                    "Borrar un asiento queda registrado con su motivo.", "Escribe por qué deshaces la contabilización.")];
            return new ResultadoConciliacionN43(hechas, rechazadas);
        }
        var lineas = await LeerLineasAsync(idsLineas);
        var erp = await bd.EjecutarAsync(s => AsientosErpN43.LeerAsync(s,
            lineas.Values.Where(l => l.IdAsiento is not null && !l.AsientoEsDeLaLinea).Select(l => l.IdAsiento!.Value)));
        // Asientos del ERP ya borrados en esta llamada: las demás líneas que los compartían ya están deshechas.
        var borradosErp = new HashSet<int>();
        foreach (var id in idsLineas)
        {
            if (!lineas.TryGetValue(id, out var l) || !string.Equals(l.IdSociedad, idSociedad, StringComparison.OrdinalIgnoreCase))
            {
                rechazadas[id] = SinLinea(id).Errores;
                continue;
            }
            var registro = $"Movimiento del {l.FechaOperacion:dd/MM/yyyy} de {l.Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €";
            if (l.IdAsiento is not int actual)
            {
                rechazadas[id] = [new Error("Conciliacion.NoContabilizada", "Este movimiento no está contabilizado.", registro, null, "No hay nada que deshacer.")];
                continue;
            }
            if (!l.AsientoEsDeLaLinea)
            {
                if (borradosErp.Contains(actual)) { hechas[id] = actual; continue; }
                var hechasErp = await DeshacerErpAsync(l, actual, erp.GetValueOrDefault(actual), registro, actor, motivo.Trim());
                if (hechasErp.EsCorrecto)
                {
                    borradosErp.Add(actual);
                    foreach (var otra in hechasErp.Valor) hechas[otra] = actual;
                }
                else rechazadas[id] = hechasErp.Errores;
                continue;
            }
            if (l.IdSociedadEjercicioAsiento is not int idEj || l.EjercicioAsiento is not int anio)
            {
                rechazadas[id] = SinLinea(id).Errores;
                continue;
            }
            var ctx = new ContextoSociedadEjercicio(l.IdSociedad, idEj, anio);
            var r = await motor.EliminarLoteAsync(ctx, Lote(id), actor, motivo.Trim(), new TrabajoLote(Despues: async (s, _) =>
            {
                await QuitarContabilizacionAsync(s, id);
                return Resultado.Correcto();
            }));
            if (r.EsCorrecto)
            {
                hechas[id] = actual;
                // Y su reclasificación de la 555, si la tenía (norma43/conciliacion 2026-11-29 09:40).
                var q = await QuitarReclasificacionAsync(ctx, id, actor, motivo.Trim());
                if (!q.EsCorrecto) rechazadas[id] = q.Errores;
            }
            else rechazadas[id] = r.Errores;
        }
        return new ResultadoConciliacionN43(hechas, rechazadas);
    }

    /// <summary>
    /// Deshace una línea contabilizada en el ERP (norma43/conciliacion 2026-11-25 15:30): si su asiento de ContaSol es «de banco limpio»
    /// (<see cref="AsientosErpN43.Bloqueo"/>), lo borra con el motor (copia en «Asientos borrados…») y todas las líneas que lo compartían vuelven a
    /// estar pendientes, con la cuenta que tenían. Devuelve esas líneas.
    /// </summary>
    private async Task<Resultado<IReadOnlyList<int>>> DeshacerErpAsync(LineaLeida l, int idAsiento, AsientoErpN43? asiento, string registro, Actor actor, string motivo)
    {
        string? banco = null;
        if (l.IdCuentaBancaria is int cb && l.IdSociedadEjercicioAsiento is int idEj && l.EjercicioAsiento is int anio
            && await IdentidadBancoAsync(cb, l.FechaValor) is int identidad)
            banco = (await CuentaAsync(new ContextoSociedadEjercicio(l.IdSociedad, idEj, anio), identidad))?.Codigo;
        if (AsientosErpN43.Bloqueo(asiento, banco) is { } porQue)
            return Resultado<IReadOnlyList<int>>.Fallo(new Error("Conciliacion.ErpNoDeshacible", $"El asiento {idAsiento} de este movimiento, del ERP, no se borra desde aquí.", registro,
                porQue, "Corrígelo desde el Mayor (doble clic en su cuenta) con «Asistente de corrección…» o «Modificar el asiento…»."));
        var todas = asiento!.Lineas.Count > 0 ? asiento.Lineas : [l.Id];
        var r = await motor.EliminarImportadoContaSolAsync(idAsiento, actor, motivo, new TrabajoLote(Despues: async (s, _) =>
        {
            foreach (var otra in todas) await QuitarContabilizacionAsync(s, otra);
            return Resultado.Correcto();
        }));
        return r.EsCorrecto ? Resultado<IReadOnlyList<int>>.Correcto(todas) : Resultado<IReadOnlyList<int>>.Fallo(r.Errores);
    }

    private static async Task QuitarContabilizacionAsync(ISesionDatos s, int id)
    {
        await s.EjecutarAsync("DELETE FROM ContabilizacionesLineaExtracto WHERE IdLineaExtractoBancario = ?", id);
        // Una compra o venta de activo conciliada con la línea vuelve a estar pendiente, con su importe anterior (activos/activos-financieros
        // 2026-11-24 09:14), y la línea pierde las cuentas del activo: se vuelve a conciliar con «Compra/Venta de activo…».
        if (await ProConta.Activos.Financieros.ConciliacionOperacionesInversion.DesmarcarLineaAsync(s, id) > 0)
            await s.EjecutarAsync("UPDATE ImputacionesLineaExtractoBancario SET Estado = 'DESCARTADA' WHERE IdLineaExtractoBancario = ? AND Origen = ? AND Estado <> 'DESCARTADA'",
                id, ServicioActivosN43.OrigenActivo);
    }

    // ---------- lecturas ----------

    internal sealed record ImputacionLeida(int IdIdentidad, decimal ImporteFirmado, string? Concepto, int? IdCentro);

    internal sealed record LineaLeida(
        int Id, string IdSociedad, bool LoteRevertido, int? IdCuentaBancaria, string Ccc, DateTime FechaOperacion, DateTime FechaValor, string Sentido, decimal Importe,
        string? Documento, string? Concepto, int? IdAsiento, bool AsientoEsDeLaLinea, int? IdSociedadEjercicioAsiento, int? EjercicioAsiento,
        IReadOnlyList<ImputacionLeida> Imputaciones, string? ConceptoComun = null, string? Entidad = null, string? NombreCuentaBancaria = null);

    private sealed record EjercicioConciliacion(ContextoSociedadEjercicio Contexto, bool Cerrado, int? TrimestreActivo);

    private sealed record CuentaLeida(string Codigo, string Nombre, int? IdCentro);

    private Task<Dictionary<int, LineaLeida>> LeerLineasAsync(IReadOnlyCollection<int> ids) => bd.EjecutarAsync(async s =>
    {
        var r = new Dictionary<int, LineaLeida>();
        foreach (var bloque in ids.Distinct().Chunk(200))
        {
            var lista = string.Join(",", bloque.Select(i => i.ToString(CultureInfo.InvariantCulture)));
            var filas = await s.ConsultarAsync(
                "SELECT l.IdLineaExtractoBancario, lo.IdSociedad, lo.Estado, e.IdCuentaBancaria, e.Entidad, e.Oficina, e.Cuenta, l.FechaOperacion, l.FechaValor, l.Sentido, " +
                "l.Importe, l.Documento, l.ConceptoCompleto, l.ConceptoComun, cb.Nombre AS NombreCuentaBancaria " +
                "FROM ((LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
                "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria) " +
                $"LEFT JOIN CuentasBancarias AS cb ON e.IdCuentaBancaria = cb.IdCuentaBancaria WHERE l.IdLineaExtractoBancario IN ({lista})",
                f => (Id: f.Entero("IdLineaExtractoBancario"), Sociedad: (f.Texto("IdSociedad") ?? "").Trim(), Revertido: f.Texto("Estado") == ServicioImportacionN43.EstadoRevertido,
                    Cuenta: f.EnteroNulo("IdCuentaBancaria"), Ccc: $"{f.Texto("Entidad")} {f.Texto("Oficina")} {f.Texto("Cuenta")}",
                    Operacion: f.Fecha("FechaOperacion").Date, Valor: f.Fecha("FechaValor").Date, Sentido: (f.Texto("Sentido") ?? "").Trim(), Importe: f.Decimal("Importe"),
                    Documento: Limpio(f.Texto("Documento")), Concepto: Limpio(f.Texto("ConceptoCompleto")), Comun: Limpio(f.Texto("ConceptoComun")),
                    Entidad: Limpio(f.Texto("Entidad")), NombreBanco: Limpio(f.Texto("NombreCuentaBancaria"))));
            var imputaciones = (await s.ConsultarAsync(
                    "SELECT IdLineaExtractoBancario, IdIdentidadContable, ImporteFirmado, Concepto, IdCentroCoste FROM ImputacionesLineaExtractoBancario " +
                    $"WHERE Estado <> 'DESCARTADA' AND IdLineaExtractoBancario IN ({lista}) ORDER BY IdImputacionLineaExtractoBancario",
                    f => (Linea: f.Entero("IdLineaExtractoBancario"), Imp: new ImputacionLeida(f.Entero("IdIdentidadContable"), f.Decimal("ImporteFirmado"),
                        Limpio(f.Texto("Concepto")), f.EnteroNulo("IdCentroCoste")))))
                .ToLookup(x => x.Linea, x => x.Imp);
            var contabilizadas = (await s.ConsultarAsync(
                    "SELECT c.IdLineaExtractoBancario, c.IdAsiento, a.EsAutomatico, a.MotorPropietario, a.CodigoProceso, a.ClaveEjecucion, a.IdSociedadEjercicio, se.Ejercicio " +
                    "FROM (ContabilizacionesLineaExtracto AS c LEFT JOIN Asientos AS a ON c.IdAsiento = a.IdAsiento) " +
                    "LEFT JOIN SociedadesEjercicios AS se ON a.IdSociedadEjercicio = se.IdSociedadEjercicio " +
                    $"WHERE c.IdLineaExtractoBancario IN ({lista}) ORDER BY c.IdContabilizacionLineaExtracto DESC",
                    f => (Linea: f.Entero("IdLineaExtractoBancario"), Asiento: f.Entero("IdAsiento"),
                        Propio: !f.EsNulo("EsAutomatico") && f.Logico("EsAutomatico") && f.Texto("MotorPropietario") == MotorPropietario && f.Texto("CodigoProceso") == CodigoProceso
                            && f.Texto("ClaveEjecucion") == f.Entero("IdLineaExtractoBancario").ToString(CultureInfo.InvariantCulture),
                        Existe: !f.EsNulo("EsAutomatico"), Ej: f.EnteroNulo("IdSociedadEjercicio"),
                        Anio: int.TryParse((f.Texto("Ejercicio") ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : (int?)null)))
                .GroupBy(x => x.Linea).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Existe).First());
            foreach (var f in filas)
            {
                var c = contabilizadas.GetValueOrDefault(f.Id);
                r[f.Id] = new LineaLeida(f.Id, f.Sociedad, f.Revertido, f.Cuenta, f.Ccc, f.Operacion, f.Valor, f.Sentido, f.Importe, f.Documento, f.Concepto,
                    c.Linea == 0 || !c.Existe ? null : c.Asiento, c.Propio, c.Ej, c.Anio, imputaciones[f.Id].ToList(), f.Comun, f.Entidad, f.NombreBanco);
            }
        }
        return r;
    });

    private Task<EjercicioConciliacion?> EjercicioAsync(string idSociedad, int ejercicio) => bd.EjecutarAsync(async s =>
    {
        var f = await s.ConsultarPrimeroAsync(
            "SELECT IdSociedadEjercicio, EjercicioCerrado, TrimestreActivo FROM SociedadesEjercicios WHERE IdSociedad = ? AND Ejercicio = ?",
            x => (Id: x.Entero("IdSociedadEjercicio"), Cerrado: !x.EsNulo("EjercicioCerrado") && x.Logico("EjercicioCerrado"), Trimestre: x.EnteroNulo("TrimestreActivo")),
            idSociedad, ejercicio.ToString(CultureInfo.InvariantCulture));
        return f.Id == 0 ? null : new EjercicioConciliacion(new ContextoSociedadEjercicio(idSociedad, f.Id, ejercicio), f.Cerrado, f.Trimestre);
    });

    /// <summary>Identidad contable de la 572 configurada para la cuenta bancaria en la fecha del movimiento (o la vigente).</summary>
    private Task<int?> IdentidadBancoAsync(int idCuentaBancaria, DateTime fecha) => bd.EjecutarAsync(async s =>
    {
        var filas = await s.ConsultarAsync(
            "SELECT IdIdentidadContableBanco, FechaDesde, FechaHasta FROM ConfiguracionesContablesCuentaBancaria WHERE IdCuentaBancaria = ? ORDER BY FechaDesde DESC",
            f => (Id: f.Entero("IdIdentidadContableBanco"), Desde: f.FechaNula("FechaDesde"), Hasta: f.FechaNula("FechaHasta")), idCuentaBancaria);
        var enFecha = filas.FirstOrDefault(x => (x.Desde is null || x.Desde.Value.Date <= fecha) && (x.Hasta is null || x.Hasta.Value.Date >= fecha));
        if (enFecha.Id != 0) return (int?)enFecha.Id;
        var vigente = filas.FirstOrDefault(x => x.Hasta is null);
        return vigente.Id != 0 ? vigente.Id : null;
    });

    private Task<CuentaLeida?> CuentaAsync(ContextoSociedadEjercicio ctx, int idIdentidad) => bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
        "SELECT Codigo, Nombre, IdCentroCostePredeterminado FROM CuentasContables WHERE IdSociedadEjercicio = ? AND IdIdentidadContable = ? ORDER BY IdCuentaContable",
        f => (CuentaLeida?)new CuentaLeida((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim(), f.EnteroNulo("IdCentroCostePredeterminado")),
        ctx.IdSociedadEjercicio, idIdentidad));

    private Task<string?> UltimoCodigoAsync(int idIdentidad) => bd.EjecutarAsync(async s =>
        (await s.EscalarAsync("SELECT TOP 1 Codigo FROM CuentasContables WHERE IdIdentidadContable = ? ORDER BY IdSociedadEjercicio DESC", idIdentidad)) is string c ? c.Trim() : null);

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
