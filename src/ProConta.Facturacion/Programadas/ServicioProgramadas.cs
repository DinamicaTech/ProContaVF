using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas.Revision;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.Sociedades;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Programadas;

/// <summary>Resultado de guardar una programada: la guardada o, si no se ha guardado, por qué (con el campo que corregir).</summary>
public sealed record ResultadoProgramada(FacturaProgramada? Programada, IReadOnlyList<Incidencia> Incidencias)
{
    public bool Guardada => Programada is not null;
}

/// <summary>Programada con vencimientos pendientes hasta una fecha, para elegir cuáles generar.</summary>
public sealed record ProgramadaPendiente(FacturaProgramada Programada, string Cliente, IReadOnlyList<DateTime> Vencimientos, string? Problema = null)
{
    /// <summary>Se puede generar: no tiene ningún problema conocido antes de empezar el lote.</summary>
    public bool Generable => Problema is null;
}

/// <summary>Factura creada por un lote: su vencimiento y si se ha validado.</summary>
public sealed record FacturaGenerada(int IdFactura, string Programada, DateTime Vencimiento, string Rotulo, bool Validada, bool EnviarPorEmail = false, bool PendienteAeat = false);

/// <summary>
/// Resultado de un lote (RF-PRO-03, 04): lo creado y las incidencias de cada programada, que no detienen a las demás.
/// Una factura que no se ha podido validar queda como borrador y se valida después desde Facturas.
/// </summary>
/// <summary>
/// Última cuota de una programada cuyo contrato se da de baja a mitad de periodo (facturacion/contratos/baja-de-contrato 2026-12-23): la factura
/// del vencimiento pendiente se crea con el periodo recortado a <paramref name="Hasta"/> y cada línea al precio × <paramref name="Dias"/> /
/// <paramref name="DiasPeriodo"/>, redondeado al céntimo con el medio céntimo hacia arriba. Queda siempre en borrador, aunque la programada valide.
/// </summary>
public sealed record UltimaCuota(DateTime Hasta, int Dias, int DiasPeriodo, string Descripcion)
{
    public decimal Prorratear(decimal precio) => Math.Round(precio * Dias / DiasPeriodo, 2, MidpointRounding.AwayFromZero);
}

public sealed record ResultadoLote(int IdLote, IReadOnlyList<FacturaGenerada> Facturas, IReadOnlyList<string> Incidencias)
{
    public bool SinIncidencias => Incidencias.Count == 0;
}

/// <summary>
/// Servicio del ente FacturaProgramada (facturacion/programadas): alta, edición, duplicado y borrado de programadas,
/// y generación por lotes. Los permisos se comprueban aquí: FACTURAS.EDITAR para todo, y validar las generadas lo
/// comprueba el servicio de facturas con FACTURAS.VALIDAR.
/// </summary>
public sealed class ServicioProgramadas
{
    /// <summary>Tope de facturas de una programada en un mismo lote (atrasos), para que un error de fechas no cree cientos.</summary>
    public const int MaximoPorProgramada = 24;

    private readonly IBaseDatos _bd;
    private readonly IServicioSociedades _sociedades;
    private readonly ServicioFacturas _facturas;
    private readonly IAutorizadorAcciones _autorizador;
    private readonly IReloj _reloj;

    public ServicioProgramadas(IBaseDatos bd, IServicioSociedades sociedades, ServicioFacturas facturas, IAutorizadorAcciones? autorizador = null, IReloj? reloj = null)
    {
        _bd = bd;
        _sociedades = sociedades;
        _facturas = facturas;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
        _reloj = reloj ?? RelojSistema.Instancia;
    }

    public Task<FacturaProgramada?> ObtenerAsync(int id) => _bd.EjecutarAsync(s => RepositorioProgramadas.CargarAsync(s, id));

    public Task<IReadOnlyList<FacturaProgramada>> ListarAsync(string idSociedad) => _bd.EjecutarAsync(s => RepositorioProgramadas.ListarAsync(s, idSociedad));

    /// <summary>Facturas generadas por cada programada en un ejercicio (para el listado).</summary>
    public Task<IReadOnlyDictionary<int, int>> GeneradasEnEjercicioAsync(int idSociedadEjercicio) =>
        _bd.EjecutarAsync(async s =>
        {
            var filas = await s.ConsultarAsync("SELECT IdFacturaProgramada, COUNT(*) AS N FROM Facturas WHERE IdSociedadEjercicio = ? AND IdFacturaProgramada IS NOT NULL GROUP BY IdFacturaProgramada",
                f => (f.Entero("IdFacturaProgramada"), f.Entero("N")), idSociedadEjercicio);
            return (IReadOnlyDictionary<int, int>)filas.ToDictionary(x => x.Item1, x => x.Item2);
        });

    /// <summary>Nombre de cada cliente (el del tercero), para listados de programadas.</summary>
    public Task<IReadOnlyDictionary<int, string>> NombresClientesAsync() =>
        _bd.EjecutarAsync(async s =>
        {
            var clientes = await s.ConsultarAsync("SELECT c.IdCliente, t.Nombre FROM Clientes AS c INNER JOIN Terceros AS t ON c.IdTercero = t.IdTercero",
                f => (f.Entero("IdCliente"), f.Texto("Nombre") ?? ""));
            return (IReadOnlyDictionary<int, string>)clientes.GroupBy(c => c.Item1).ToDictionary(g => g.Key, g => g.First().Item2);
        });

    // ---------- alta y edición ----------

    /// <summary>
    /// Programada nueva sin guardar: la plantilla de un borrador nuevo del ejercicio de trabajo, mensual, desde hoy, con
    /// emisión el día 1 y como periodo de la primera factura el mes de su emisión. Nace activa.
    /// </summary>
    public async Task<Resultado<FacturaProgramada>> NuevaAsync(ContextoSociedadEjercicio contexto)
    {
        var b = await _facturas.NuevoBorradorAsync(contexto);
        if (!b.EsCorrecto) return Resultado<FacturaProgramada>.Fallo(b.Errores);
        return Resultado<FacturaProgramada>.Correcto(FacturaProgramada.DesdePlantilla(b.Valor, _reloj.Ahora));
    }

    /// <summary>Propone como periodo de la primera factura el mes completo de su emisión.</summary>
    public static void ProponerPeriodo(FacturaProgramada p)
    {
        if (p.Emision(0) is not { } e) return;
        var desde = new DateTime(e.Year, e.Month, 1);
        p.Plantilla.FechaInicioValidez = desde;
        p.Plantilla.FechaFinValidez = desde.AddMonths(Math.Max(1, p.Periodicidad.Meses)).AddDays(-1);
    }

    /// <summary>
    /// Programada nueva sin guardar a partir de una factura («Programar…»): copia cliente, condiciones, descripción y
    /// líneas (una rectificativa, en positivo y como F1), sin número ni fechas propias de la factura.
    /// </summary>
    public async Task<Resultado<FacturaProgramada>> DesdeFacturaAsync(int idFactura, ContextoSociedadEjercicio contexto)
    {
        var origen = await _facturas.ObtenerAsync(idFactura);
        if (origen is null) return Resultado<FacturaProgramada>.Fallo(new Error("Facturas.NoExiste", "La factura ya no existe.", FacturaVenta.RotuloBorrador(idFactura), "Otro operador la ha borrado.", "Actualiza el listado."));
        var nueva = await NuevaAsync(contexto);
        if (!nueva.EsCorrecto) return nueva;
        var p = nueva.Valor;
        var f = p.Plantilla;
        f.IdCliente = origen.IdCliente;
        f.Descripcion = origen.Descripcion;
        f.DescripcionAbreviada = origen.DescripcionAbreviada;
        f.NotasInternas = origen.NotasInternas;
        f.FormaDePago = origen.FormaDePago ?? f.FormaDePago;
        f.DiaDePago = origen.DiaDePago;
        f.TipoRetencion = origen.TipoRetencion;
        f.TipoFactura = origen.EsRectificativa ? "F1" : origen.TipoFactura;
        foreach (var l in origen.Lineas) f.AnadirLinea(LineasProgramada.DesdeLineaFactura(origen.EsRectificativa ? l.Copiar(invertir: true) : l));
        return Resultado<FacturaProgramada>.Correcto(p);
    }

    /// <summary>Todas las incidencias que impedirían guardar la programada tal como está, sin cambiar nada.</summary>
    public async Task<IReadOnlyList<Incidencia>> ComprobarAsync(FacturaProgramada p)
    {
        var r = new List<Incidencia>(p.Activa ? ReglasProgramada.ValidarParaActivar(p) : ReglasProgramada.ValidarProgramacion(p));
        var ejercicio = await _sociedades.ObtenerEjercicioAsync(p.IdSociedadEjercicio);
        if (ejercicio is null) { r.Add(new("Facturas.SinEjercicio", "El ejercicio de la programada no existe.")); return r; }
        var serie = await _bd.EjecutarAsync(s => RepositorioFacturas.SerieAsync(s, p.Plantilla.IdSerie));
        if (serie is null || serie.EsRectificativa)
            r.Add(new("Facturas.SerieNoValida", "Elige una serie normal: con ella se numerarán las facturas (en otro ejercicio, la del mismo prefijo o la predeterminada).", "IdSerie"));
        else if (await _sociedades.ObtenerEjercicioAsync(serie.IdSociedadEjercicio) is not { } es || es.IdSociedad != ejercicio.IdSociedad)
            r.Add(new("Facturas.SerieNoValida", "La serie elegida es de otra sociedad. Elige una de esta sociedad.", "IdSerie"));
        return r;
    }

    /// <summary>
    /// Guarda la programada (alta o modificación) con concurrencia optimista. Activa exige que esté completa, como para
    /// validar una factura; pausada solo exige que la programación tenga sentido. Cambiarla solo afecta a las facturas
    /// que se generen a partir de ahora.
    /// </summary>
    public async Task<ResultadoProgramada> GuardarAsync(FacturaProgramada programada, Actor actor, string? anotacion = null)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return new(null, [new("Seguridad.SinPermiso", "No tienes permiso para editar facturas programadas. Pídeselo a quien administra los permisos.")]);
        var incidencias = await ComprobarAsync(programada);
        if (incidencias.Count > 0) return new(null, incidencias);
        try
        {
            var id = await _bd.EnTransaccionAsync(async s =>
            {
                var p = programada.Clonar();
                foreach (var l in p.Plantilla.Lineas) l.Nombre = l.Nombre.Trim();
                var ahora = _reloj.Ahora;
                if (p.EsNueva)
                {
                    p.FechaAlta = ahora;
                    p.OperadorAlta = actor.Nombre;
                    p.Anotar(ahora, actor.Nombre, anotacion ?? "Programada creada");
                    return await RepositorioProgramadas.InsertarAsync(s, p);
                }
                var actual = await RepositorioProgramadas.CargarAsync(s, p.IdFacturaProgramada);
                if (actual is not null && actual.Activa != p.Activa) p.Anotar(ahora, actor.Nombre, p.Activa ? "Reanudada" : "Pausada");
                if (anotacion is not null) p.Anotar(ahora, actor.Nombre, anotacion);
                await RepositorioProgramadas.ActualizarAsync(s, p);
                return p.IdFacturaProgramada;
            });
            return new(await ObtenerAsync(id), []);
        }
        catch (ExcepcionDatos ex)
        {
            return new(null, [new(ex.Error.Codigo, ex.Error.Codigo == "Persistencia.Conflicto" || ex is ConflictoConcurrenciaException
                ? "Otro operador ha cambiado esta programada (o se ha generado una factura) después de abrirla. Vuelve a abrirla y repite el cambio."
                : ex.Error.TextoOperador())]);
        }
    }

    /// <summary>Pausa o reanuda una programada (Activa). Reanudar exige que esté completa.</summary>
    public async Task<ResultadoProgramada> CambiarActivaAsync(int id, bool activa, int versionLeida, Actor actor)
    {
        var p = await ObtenerAsync(id);
        if (p is null) return new(null, [new("Programadas.NoExiste", "La programada ya no existe: otro operador la ha borrado.")]);
        if (p.Version != versionLeida) return new(null, [new("Programadas.Conflicto", "Otro operador ha cambiado esta programada. Actualiza el listado y repite.")]);
        p.Activa = activa;
        return await GuardarAsync(p, actor);
    }

    /// <summary>
    /// Mueve la próxima emisión de una programada a <paramref name="nueva"/>, y las siguientes al mismo día (facturacion/programadas
    /// 2026-12-26 10:50). No cambia el periodo que factura cada emisión ni las facturas ya generadas; queda anotado en su historial.
    /// </summary>
    public async Task<ResultadoProgramada> CambiarProximaEmisionAsync(int id, DateTime nueva, int versionLeida, Actor actor)
    {
        var p = await ObtenerAsync(id);
        if (p is null) return new(null, [new("Programadas.NoExiste", "La programada ya no existe: otro operador la ha borrado.")]);
        if (p.Version != versionLeida) return new(null, [new("Programadas.Conflicto", "Otro operador ha cambiado esta programada. Actualiza el listado y repite.")]);
        var ultima = await _bd.EjecutarAsync(s => RepositorioProgramadas.UltimoVencimientoGeneradoAsync(s, id));
        if (ReglasProgramada.ProblemaProximaEmision(p, nueva, ultima) is { } problema)
            return new(null, [new("Programadas.ProximaEmision", problema, "FechaInicio")]);
        var antes = p.ProximaCalculada!.Value;
        if (antes == nueva.Date) return new(p, []);
        p.FijarProximaEmision(nueva);
        return await GuardarAsync(p, actor, $"Próxima emisión cambiada del {antes:dd/MM/yyyy} al {nueva.Date:dd/MM/yyyy}");
    }

    /// <summary>
    /// Duplica la programada (RF-PRO-06): conserva contenido, programación y preferencias, pero queda pausada, sin
    /// facturas generadas ni historial, para que nadie la genere antes de revisarla.
    /// </summary>
    public async Task<ResultadoProgramada> DuplicarAsync(int id, Actor actor)
    {
        var origen = await ObtenerAsync(id);
        if (origen is null) return new(null, [new("Programadas.NoExiste", "La programada ya no existe: otro operador la ha borrado.")]);
        var p = origen.Clonar();
        p.IdFacturaProgramada = 0;
        p.Version = 0;
        p.Activa = false;
        p.FacturasGeneradas = 0;
        p.FechaUltimaGeneracion = null;
        p.Historial = null;
        return await GuardarAsync(p, actor, $"Duplicado de {origen.Rotulo}: queda pausada hasta revisarla");
    }

    /// <summary>Borra una programada que no ha generado ninguna factura; si ya tiene facturas, se pausa en su lugar.</summary>
    public async Task<Resultado> EliminarAsync(int id, int versionLeida)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para eliminar facturas programadas.", FacturaProgramada.RotuloDe(id), null, "Pídeselo a quien administra los permisos."));
        try
        {
            return await _bd.EnTransaccionAsync(async s =>
            {
                var p = await RepositorioProgramadas.CargarAsync(s, id);
                if (p is null) return Resultado.Correcto();
                if (p.Version != versionLeida)
                    return Resultado.Fallo(new Error("Programadas.Conflicto", "Otro operador ha cambiado esta programada después de abrirla.", p.Rotulo, null, "Vuelve a abrirla y repite."));
                var facturas = await RepositorioProgramadas.FacturasDeAsync(s, id);
                if (facturas > 0)
                    return Resultado.Fallo(new Error("Programadas.ConFacturas", $"{p.Rotulo} ya ha generado {facturas} {(facturas == 1 ? "factura" : "facturas")} y no se puede eliminar: las facturas guardan de qué programada vienen.",
                        p.Rotulo, null, "Páusala para que no genere más («Pausar»)."));
                await RepositorioProgramadas.BorrarAsync(s, p);
                return Resultado.Correcto();
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado.Fallo(ex.Error);
        }
    }

    // ---------- generación ----------

    /// <summary>
    /// Programadas activas de la sociedad con vencimientos hasta <paramref name="hasta"/> (incluido), con esos
    /// vencimientos (como mucho <see cref="MaximoPorProgramada"/> cada una). Se comprueban contra el ejercicio de trabajo
    /// <paramref name="ejercicioTrabajo"/> (el del año de hoy si no se da), que es donde se generarán.
    /// </summary>
    public async Task<IReadOnlyList<ProgramadaPendiente>> PendientesAsync(string idSociedad, DateTime hasta, int? ejercicioTrabajo = null)
    {
        var lista = await ListarAsync(idSociedad);
        var nombres = await NombresClientesAsync();
        var ejercicios = await _sociedades.ListarEjerciciosAsync(idSociedad);
        var hoy = _reloj.Ahora.Date;
        var destino = ejercicioTrabajo ?? hoy.Year;
        var veriFactu = await _facturas.VeriFactuActivoAsync();
        return lista.Where(p => p.Activa)
            .Select(p => (Programada: p, Vencimientos: Vencimientos(p, hasta)))
            .Where(x => x.Vencimientos.Count > 0)
            .Select(x => new ProgramadaPendiente(x.Programada, x.Programada.Plantilla.IdCliente is int c && nombres.TryGetValue(c, out var n) ? n : "Sin cliente", x.Vencimientos,
                ProblemaPrevio(x.Programada, ejercicios, hoy, destino, veriFactu)))
            .OrderBy(x => x.Vencimientos[0]).ThenBy(x => x.Programada.IdFacturaProgramada)
            .ToList();
    }

    /// <summary>
    /// Lo que ya se sabe, antes de generar, que impedirá la primera factura de una programada (facturacion/pantallas
    /// 2026-11-15): está incompleta, o el ejercicio de trabajo no existe, está cerrado o, con VeriFactu, no es el del año
    /// de hoy. Son las mismas comprobaciones que hace el lote, para enseñarlas en el diálogo en lugar de después.
    /// </summary>
    private static string? ProblemaPrevio(FacturaProgramada p, IReadOnlyList<SociedadEjercicio> ejercicios, DateTime hoy, int destino, bool veriFactu)
    {
        var completa = ReglasProgramada.ValidarParaActivar(p);
        if (completa.Count > 0) return string.Join(" ", completa.Select(i => i.Mensaje));
        return ProblemaEjercicio(ejercicios, hoy, destino, veriFactu);
    }

    /// <summary>
    /// Por qué no se pueden generar facturas en el ejercicio de trabajo (facturacion/programadas 2026-12-03 13:51), o null:
    /// no existe, está cerrado o, con VeriFactu, no es el del año de hoy.
    /// </summary>
    private static string? ProblemaEjercicio(IReadOnlyList<SociedadEjercicio> ejercicios, DateTime hoy, int destino, bool veriFactu)
    {
        if (veriFactu && FechaEmisionFactura.ProblemaVeriFactu(hoy, destino) is { } otro) return otro;
        var ejercicio = ejercicios.FirstOrDefault(e => e.Ejercicio == destino);
        if (ejercicio is null) return $"La sociedad no tiene el ejercicio {destino}, el de trabajo, que es donde van las facturas. Créalo en Parámetros y tablas › Ejercicios y vuelve a generar.";
        if (ejercicio.Cerrado) return $"El ejercicio {destino} está cerrado y no admite facturas nuevas. Cambia al ejercicio en curso y genera allí.";
        return null;
    }

    /// <summary>Días a partir de los cuales un vencimiento futuro emitido por selección pide confirmación (facturacion/programadas 2026-12-03 19:35).</summary>
    public const int DiasAvisoVencimientoLejano = 15;

    /// <summary>
    /// Hasta qué fecha se emite una programada elegida por selección (facturacion/programadas 2026-12-03 19:35): lo vencido
    /// hasta hoy o, si no tiene nada vencido, su próximo vencimiento aunque sea futuro. Null si ya no le quedan vencimientos.
    /// </summary>
    public static DateTime? HastaSeleccion(FacturaProgramada p, DateTime hoy)
    {
        if (!p.ExisteVencimiento(p.FacturasGeneradas)) return null;
        var proximo = p.Emision(p.FacturasGeneradas)!.Value.Date;
        return proximo > hoy.Date ? proximo : hoy.Date;
    }

    /// <summary>
    /// Vencimientos de las programadas elegidas que «Generar las seleccionadas» emitirá con más de
    /// <see cref="DiasAvisoVencimientoLejano"/> días de adelanto, para avisar antes de emitirlas.
    /// </summary>
    public async Task<IReadOnlyList<ProgramadaPendiente>> VencimientosLejanosAsync(IReadOnlyList<int> ids)
    {
        var hoy = _reloj.Ahora.Date;
        var limite = hoy.AddDays(DiasAvisoVencimientoLejano);
        var nombres = await NombresClientesAsync();
        var r = new List<ProgramadaPendiente>();
        foreach (var id in ids.Distinct())
        {
            if (await ObtenerAsync(id) is not { Activa: true } p || HastaSeleccion(p, hoy) is not { } hasta) continue;
            var lejanos = Vencimientos(p, hasta).Where(d => d > limite).ToList();
            if (lejanos.Count > 0)
                r.Add(new ProgramadaPendiente(p, p.Plantilla.IdCliente is int c && nombres.TryGetValue(c, out var n) ? n : "Sin cliente", lejanos));
        }
        return r.OrderBy(x => x.Vencimientos[0]).ToList();
    }

    /// <summary>
    /// Vencimientos sin emitir hasta <paramref name="hasta"/> de las programadas activas de la sociedad, con su rótulo, contados igual que
    /// <see cref="PendientesAsync"/>: para la lista del cierre mensual (contabilidad/procesos/cierre-mensual 2026-12-26). Solo lee.
    /// </summary>
    public static Task<IReadOnlyList<(string Rotulo, DateTime Vencimiento)>> VencimientosSinEmitirAsync(IBaseDatos bd, string idSociedad, DateTime hasta) =>
        bd.EjecutarAsync<IReadOnlyList<(string Rotulo, DateTime Vencimiento)>>(async s =>
            (await RepositorioProgramadas.ListarAsync(s, idSociedad)).Where(p => p.Activa).SelectMany(p => Vencimientos(p, hasta).Select(v => (p.Rotulo, v))).ToList());

    private static IReadOnlyList<DateTime> Vencimientos(FacturaProgramada p, DateTime hasta)
    {
        var r = new List<DateTime>();
        for (var i = p.FacturasGeneradas; r.Count < MaximoPorProgramada && p.ExisteVencimiento(i) && p.Emision(i)!.Value <= hasta.Date; i++) r.Add(p.Emision(i)!.Value);
        return r;
    }

    /// <summary>
    /// Genera, en un lote de la sociedad de trabajo, las facturas de los vencimientos hasta <paramref name="hasta"/> de
    /// las programadas elegidas. Cada factura se crea y su programada avanza en una sola transacción (nunca una sin la
    /// otra); si otro proceso ya la avanzó, esa programada no genera nada y se informa. Un fallo en una programada se
    /// anota como incidencia y el lote sigue con las demás. Las programadas que validan pasan después cada factura por
    /// la validación normal (número, instantánea, paso fiscal y asiento); si no se puede validar, queda en borrador.
    /// <para><paramref name="avance"/> recibe, para el aviso de espera, el número de la programada (desde 1), su rótulo y el paso
    /// («Creando la factura», «Validando y esperando respuesta de la AEAT»).</para>
    /// </summary>
    public Task<Resultado<ResultadoLote>> GenerarAsync(ContextoSociedadEjercicio contexto, DateTime hasta, IReadOnlyList<int> ids, Actor actor,
        Action<int, string, string>? avance = null) =>
        GenerarLoteAsync(contexto, hasta, _ => hasta, ids, actor, avance);

    /// <summary>
    /// Genera en borrador solo el próximo vencimiento de una programada (el que haya hasta <paramref name="hasta"/>) como última cuota prorrateada
    /// de un contrato que se da de baja. No toca la plantilla: las cuotas ya emitidas y la programación siguen como estaban.
    /// </summary>
    public Task<Resultado<ResultadoLote>> GenerarUltimaCuotaAsync(ContextoSociedadEjercicio contexto, DateTime hasta, int id, UltimaCuota cuota, Actor actor) =>
        GenerarLoteAsync(contexto, hasta, _ => hasta, [id], actor, null, cuota);

    /// <summary>
    /// «Generar las seleccionadas» (facturacion/programadas 2026-12-03 19:35): emite sin más pasos las programadas elegidas,
    /// cada una con lo vencido hasta hoy o, si no tiene nada vencido, con su próximo vencimiento aunque sea futuro
    /// (<see cref="HastaSeleccion"/>). Por lo demás es el mismo lote que <see cref="GenerarAsync"/>.
    /// </summary>
    public async Task<Resultado<ResultadoLote>> GenerarSeleccionadasAsync(ContextoSociedadEjercicio contexto, IReadOnlyList<int> ids, Actor actor,
        Action<int, string, string>? avance = null)
    {
        var hoy = _reloj.Ahora.Date;
        var hastaLote = hoy;
        foreach (var id in ids.Distinct())
            if (await ObtenerAsync(id) is { } p && HastaSeleccion(p, hoy) is { } h && h > hastaLote) hastaLote = h;
        return await GenerarLoteAsync(contexto, hastaLote, p => HastaSeleccion(p, hoy) ?? hoy, ids, actor, avance);
    }

    private async Task<Resultado<ResultadoLote>> GenerarLoteAsync(ContextoSociedadEjercicio contexto, DateTime hasta, Func<FacturaProgramada, DateTime> hastaDe, IReadOnlyList<int> ids, Actor actor,
        Action<int, string, string>? avance, UltimaCuota? ultimaCuota = null)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<ResultadoLote>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para generar facturas programadas.", null, null, "Pídeselo a quien administra los permisos."));
        if (ids.Count == 0)
            return Resultado<ResultadoLote>.Fallo(new Error("Programadas.SinSeleccion", "No hay ninguna programada elegida.", null, null, "Marca las programadas que quieres generar."));
        var ejercicios = await _sociedades.ListarEjerciciosAsync(contexto.IdSociedad);
        var veriFactu = await _facturas.VeriFactuActivoAsync();
        var inicio = _reloj.Ahora;
        int idLote;
        try
        {
            idLote = await _bd.EjecutarAsync(s => RepositorioProgramadas.AbrirLoteAsync(s, contexto.IdSociedadEjercicio, hasta, ids.Count, actor.Nombre, inicio,
                $"{inicio:dd/MM/yyyy HH:mm} · {actor.Nombre} · Inicia el lote hasta el {hasta:dd/MM/yyyy} con {ids.Count} {(ids.Count == 1 ? "programada" : "programadas")}"));
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<ResultadoLote>.Fallo(ex.Error);
        }

        var generadas = new List<FacturaGenerada>();
        var incidencias = new List<string>();
        var numero = 0;
        foreach (var id in ids.Distinct())
        {
            numero++;
            var avanceProgramada = avance is null ? null : new Action<string, string>((rotulo, paso) => avance(numero, rotulo, paso));
            try
            {
                await GenerarProgramadaAsync(id, hastaDe, idLote, contexto.Ejercicio, ejercicios, veriFactu, actor, generadas, incidencias, avanceProgramada, ultimaCuota);
            }
            catch (Exception ex) when (ex is ExcepcionDatos or InvalidOperationException)
            {
                incidencias.Add($"{FacturaProgramada.RotuloDe(id)}: {(ex is ExcepcionDatos d ? d.Error.TextoOperador() : ErrorDeExcepcion.Texto(ex, "No he podido generar su factura.", "Ha fallado algo inesperado al crearla; las demás programadas siguen su curso.", "Actualiza la lista de Facturas programadas y vuelve a generar esta; si se repite, avisa a quien te da soporte."))}");
            }
        }

        var fin = _reloj.Ahora;
        var historial = $"{inicio:dd/MM/yyyy HH:mm} · {actor.Nombre} · Inicia el lote hasta el {hasta:dd/MM/yyyy} con {ids.Count} {(ids.Count == 1 ? "programada" : "programadas")}" + Environment.NewLine +
                        $"{fin:dd/MM/yyyy HH:mm} · {actor.Nombre} · Cierra el lote: {generadas.Count} {(generadas.Count == 1 ? "factura creada" : "facturas creadas")}, {incidencias.Count} {(incidencias.Count == 1 ? "incidencia" : "incidencias")}";
        try
        {
            await _bd.EjecutarAsync(async s => { await RepositorioProgramadas.CerrarLoteAsync(s, idLote, incidencias.Count == 0 ? "COMPLETADO" : "ERROR", generadas.Count,
                incidencias.Count == 0 ? null : string.Join(Environment.NewLine, incidencias), fin, historial); return 0; });
        }
        catch (ExcepcionDatos ex)
        {
            incidencias.Add($"No he podido cerrar el lote {idLote}: {ex.Error.TextoOperador()}");
        }
        return Resultado<ResultadoLote>.Correcto(new ResultadoLote(idLote, generadas, incidencias));
    }

    private async Task GenerarProgramadaAsync(int id, Func<FacturaProgramada, DateTime> hastaDe, int idLote, int destino, IReadOnlyList<SociedadEjercicio> ejercicios, bool veriFactu, Actor actor,
        List<FacturaGenerada> generadas, List<string> incidencias, Action<string, string>? avance = null, UltimaCuota? ultimaCuota = null)
    {
        var hasta = DateTime.MinValue;
        // Una última cuota es un solo vencimiento.
        for (var n = 0; n < (ultimaCuota is null ? MaximoPorProgramada : 1); n++)
        {
            var p = await ObtenerAsync(id);
            if (p is null) { incidencias.Add($"{FacturaProgramada.RotuloDe(id)}: ya no existe."); return; }
            if (n == 0 && !p.Activa) { incidencias.Add($"{p.Rotulo}: está pausada; reanúdala para generarla."); return; }
            if (!p.Activa) return;
            // El límite de cada programada se fija con su estado al empezar, para que emitir un vencimiento futuro no arrastre los siguientes.
            if (n == 0) hasta = hastaDe(p);
            var indice = p.FacturasGeneradas;
            if (!p.ExisteVencimiento(indice) || p.Emision(indice)!.Value > hasta.Date)
            {
                if (n == 0) incidencias.Add($"{p.Rotulo}: no tiene ningún vencimiento hasta el {hasta:dd/MM/yyyy} (quizá otro operador ya la ha generado).");
                return;
            }
            var completa = ReglasProgramada.ValidarParaActivar(p);
            if (completa.Count > 0) { incidencias.Add($"{p.Rotulo}: {string.Join(" ", completa.Select(i => i.Mensaje))}"); return; }

            var vencimiento = p.Emision(indice)!.Value;
            // La factura va al ejercicio de trabajo con la fecha que le toca en él (FechaEmisionFactura), nunca la del vencimiento: hoy si es
            // el del año en curso; una fecha futura bloquearía la validación de las de fechas anteriores (facturacion/programadas 2026-12-03 13:51).
            if (ProblemaEjercicio(ejercicios, _reloj.Ahora.Date, destino, veriFactu) is { } problema)
            {
                incidencias.Add($"{p.Rotulo}: {problema}");
                return;
            }
            var ejercicio = ejercicios.First(e => e.Ejercicio == destino);

            avance?.Invoke(p.Rotulo, "Creando la factura");
            Resultado<FacturaVenta> resultado;
            try
            {
                resultado = await _bd.EnTransaccionAsync(async s =>
                {
                    var serie = await RepositorioFacturas.SerieDestinoAsync(s, p.Plantilla.IdSerie, ejercicio.IdSociedadEjercicio, ejercicio.Ejercicio);
                    if (!serie.EsCorrecto) return Resultado<FacturaVenta>.Fallo(serie.Errores);
                    var fecha = FechaEmisionFactura.Calcular(_reloj.Ahora, destino, null, await RepositorioFacturas.UltimaFechaSerieAsync(s, serie.Valor.IdSerie), veriFactu);
                    var (desde, hastaPeriodo) = p.Periodo(indice);
                    if (ultimaCuota is not null) hastaPeriodo = ultimaCuota.Hasta.Date;
                    // Revisión IPC/IRAV (facturacion/contratos 2026-12-04 19:12): la primera factura con periodo desde la fecha de efecto ya
                    // lleva la renta nueva, se haya avisado o no; los precios de la programada cambian en esta misma transacción.
                    var revisadas = await RepositorioRevisiones.AplicarAntesDeGenerarAsync(s, p, desde ?? vencimiento, actor, _reloj.Ahora, incidencias);
                    var plantilla = p.Plantilla;
                    var ahora = _reloj.Ahora;
                    var f = new FacturaVenta
                    {
                        IdSociedadEjercicio = ejercicio.IdSociedadEjercicio,
                        IdSerie = serie.Valor.IdSerie,
                        IdCliente = plantilla.IdCliente,
                        IdContrato = p.IdContrato,
                        FechaFactura = fecha,
                        FechaInicioValidez = desde,
                        FechaFinValidez = hastaPeriodo,
                        FechaCreacion = ahora,
                        FormaDePago = plantilla.FormaDePago,
                        DiaDePago = plantilla.DiaDePago,
                        Descripcion = MarcadoresPeriodo.Sustituir(plantilla.Descripcion, desde, hastaPeriodo),
                        DescripcionAbreviada = ReglasFactura.Abreviada(MarcadoresPeriodo.Sustituir(plantilla.DescripcionAbreviada ?? "", desde, hastaPeriodo)),
                        NotasInternas = plantilla.NotasInternas,
                        TipoRetencion = plantilla.TipoRetencion,
                        TipoFactura = plantilla.TipoFactura
                    };
                    foreach (var l in plantilla.Lineas)
                    {
                        var copia = LineasProgramada.Copiar(l);
                        copia.Nombre = MarcadoresPeriodo.Sustituir(copia.Nombre, desde, hastaPeriodo);
                        copia.Descripcion = MarcadoresPeriodo.Sustituir(copia.Descripcion, desde, hastaPeriodo);
                        if (ultimaCuota is not null)
                        {
                            copia.PrecioUnitario = ultimaCuota.Prorratear(copia.PrecioUnitario);
                            copia.Descripcion = ultimaCuota.Descripcion;
                            copia.Recalcular();
                        }
                        f.AnadirLinea(copia);
                    }
                    f.Anotar(ahora, actor.Nombre, $"Generada por la programada {p.Rotulo}, vencimiento del {vencimiento:dd/MM/yyyy} (lote {idLote})" +
                        (ultimaCuota is null ? "" : $"; última cuota por la baja del contrato: {ultimaCuota.Dias} de {ultimaCuota.DiasPeriodo} días"));
                    var idFactura = await RepositorioFacturas.InsertarAsync(s, f);
                    await RepositorioProgramadas.MarcarOrigenAsync(s, idFactura, p.IdFacturaProgramada, idLote, vencimiento);
                    await RepositorioRevisiones.MarcarAplicadasAsync(s, revisadas, idFactura, f.Rotulo, actor, ahora);
                    p.Anotar(ahora, actor.Nombre, $"Genera {f.Rotulo} del vencimiento del {vencimiento:dd/MM/yyyy} (lote {idLote})");
                    p.FacturasGeneradas = indice + 1;
                    await RepositorioProgramadas.AvanzarAsync(s, p, indice, ahora);
                    return Resultado<FacturaVenta>.Correcto(f);
                });
            }
            catch (ConflictoConcurrenciaException)
            {
                resultado = Resultado<FacturaVenta>.Fallo(new Error("Programadas.Conflicto",
                    "otro proceso la ha cambiado o generado a la vez y no se ha creado nada.", null, null, "Actualiza la lista y vuelve a generar si hace falta."));
            }
            catch (UnicidadException)
            {
                resultado = Resultado<FacturaVenta>.Fallo(new Error("Programadas.Duplicada", $"ya existe la factura del vencimiento del {vencimiento:dd/MM/yyyy}; no se crea otra.", null, null,
                    "No hace falta hacer nada: esa factura ya está en Ventas › Facturas."));
            }

            if (!resultado.EsCorrecto)
            {
                incidencias.Add($"{p.Rotulo}: {string.Join(" ", resultado.Errores.Select(e => e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : "")))}");
                return;
            }

            var creada = resultado.Valor;
            var validada = false;
            if (p.AlGenerar == AlGenerar.Validar && ultimaCuota is null)
            {
                avance?.Invoke(p.Rotulo, veriFactu ? "Validando y esperando respuesta de la AEAT" : "Validando y contabilizando");
                var v = await _facturas.ValidarAsync(creada.IdFactura, creada.Version, actor);
                // Con VeriFactu, una factura numerada que la AEAT no ha aceptado sigue pendiente: no cuenta como validada ni se envía por correo,
                // y el lote sigue con las demás (facturacion/verifactu/recuperacion-rectificativas).
                validada = v.Validada && !v.PendienteAeat;
                if (v.PendienteAeat)
                {
                    incidencias.Add($"{p.Rotulo}: {v.MotivoPendiente}");
                    creada = v.Factura!;
                }
                else if (!v.Validada)
                    incidencias.Add($"{p.Rotulo}: {creada.Rotulo} creado pero no validado; queda como borrador para validarlo desde Facturas. {string.Join(" ", v.Incidencias.Select(i => i.Mensaje))}");
                else if (!v.Contabilizada)
                    incidencias.Add($"{p.Rotulo}: {v.Factura!.NumeroFactura} validada sin asiento. {string.Join(" ", (v.ErrorContabilizacion ?? []).Select(e => e.Mensaje))} Contabilízala desde Facturas.");
                if (validada) creada = v.Factura!;
            }
            generadas.Add(new FacturaGenerada(creada.IdFactura, p.Rotulo, vencimiento, creada.Rotulo, validada, p.EnviarPorEmail, creada.Estado == EstadoFactura.PendienteValidar));
        }
    }
}
