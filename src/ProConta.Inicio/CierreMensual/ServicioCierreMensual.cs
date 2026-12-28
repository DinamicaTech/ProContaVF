using ProConta.Datos.Persistencia;
using ProConta.Inicio.Salud;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using static ProConta.Inicio.Salud.CalendarioFiscal;

namespace ProConta.Inicio.CierreMensual;

/// <summary>
/// Cierre mensual guiado (contabilidad/procesos/cierre-mensual 2026-12-26): calcula la lista de los 12 meses de un ejercicio con las lecturas de la
/// Salud de Inicio (las mismas revisiones y la misma fuente) y unas pocas propias, y guarda las marcas de revisado y las notas de los puntos dados por
/// buenos. «Revisado» es informativo: no bloquea nada (propietario 2026-12-26 10:46). De la contabilidad solo lee.
/// </summary>
public sealed class ServicioCierreMensual(IBaseDatos bd, IFuenteSalud fuente, Func<DateTime>? ahora = null)
{
    public const int MaximoNota = 200;

    private readonly AlmacenCierreMensualAccess _almacen = new(bd);

    public DateTime Ahora => (ahora ?? (() => DateTime.Now))();

    /// <summary>Las revisiones de la Salud de las que salen puntos de la lista, con el punto al que van sus errores.</summary>
    private static readonly (IRevisionSalud Revision, PuntoCierre Punto)[] Revisiones =
    [
        (new RevisionBancosSinAsiento(), PuntoCierre.Movimientos), (new RevisionNominas(), PuntoCierre.Nominas),
        (new RevisionAmortizaciones(), PuntoCierre.Amortizacion), (new RevisionPlazosIva(), PuntoCierre.Iva),
    ];

    /// <summary>Calcula la lista del ejercicio. Lo que no se puede leer sale en su punto como «No he podido comprobarlo», sin parar el resto.</summary>
    public Task<ListaCierreMensual> ListaAsync(string idSociedad, int ejercicio, CancellationToken c = default) => ListaAsync(idSociedad, ejercicio, null, c);

    /// <summary>
    /// Calcula la lista aprovechando una revisión de la Salud ya hecha (la de Inicio, pantalla-de-inicio 2026-12-28): sus filas de periodos dan los
    /// puntos de bancos conciliados, nóminas, amortización e IVA sin volver a revisarlos. Debe incluir esas cuatro revisiones; si alguna falta, se revisa aquí.
    /// </summary>
    public async Task<ListaCierreMensual> ListaAsync(string idSociedad, int ejercicio, InformeSalud? salud, CancellationToken c = default)
    {
        var hoy = Ahora.Date;
        var ejercicios = await fuente.EjerciciosAsync(idSociedad, c);
        var actual = ejercicios.FirstOrDefault(e => e.Ejercicio == ejercicio)
            ?? throw new InvalidOperationException($"La sociedad no tiene el ejercicio {ejercicio} en SociedadesEjercicios.");
        var ctx = new ContextoSalud(idSociedad, actual, ejercicios, hoy, new HashSet<string>(StringComparer.Ordinal));
        var contexto = new ContextoSociedadEjercicio(idSociedad, actual.IdSociedadEjercicio, ejercicio);
        var errores = new Dictionary<PuntoCierre, string>();
        var compartida = new FuenteSaludCompartida(fuente);

        async Task<T> Leer<T>(PuntoCierre punto, Func<Task<T>> lectura, T vacio)
        {
            try { return await lectura(); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errores[punto] = Explicar(ex);
                return vacio;
            }
        }

        var informe = salud is not null && Revisiones.All(x => salud.Revisiones.Any(r => r.Clave == x.Revision.Clave))
            ? salud
            : await new ServicioSalud(compartida, Revisiones.Select(r => r.Revision).ToList(), () => hoy).RevisarAsync(ctx, cancelacion: c);
        foreach (var r in informe.Revisiones.Where(r => r.Error is not null))
            if (Revisiones.FirstOrDefault(x => x.Revision.Clave == r.Clave) is { Revision: not null } x) errores[x.Punto] = "la revisión de la Salud ha fallado.";

        var bancos = await Leer(PuntoCierre.Extractos, () => _almacen.BancosAsync(contexto), []);
        var (tramos, _) = await Leer(PuntoCierre.Extractos,
            () => new ProConta.Norma43.Importacion.CarpetaBancosN43(bd, new ProConta.Norma43.Importacion.ServicioImportacionN43(bd)).ImportadosAsync(contexto, c),
            ((IReadOnlyList<ProConta.Norma43.Importacion.TramoExtractoN43>)[], (IReadOnlySet<int>)new HashSet<int>()));
        if (errores.TryGetValue(PuntoCierre.Extractos, out var errorBancos)) errores[PuntoCierre.Cuadre] = errorBancos;
        var saldos = await Leer(PuntoCierre.Cuadre, async () =>
        {
            var r = new Dictionary<(int, DateTime), decimal>();
            foreach (var (banco, fecha, _) in CalculoCierreMensual.Cortes(bancos, tramos, ejercicio))
            {
                var s = await compartida.SaldosAsync(actual, banco.Cuenta!, banco.Cuenta!, fecha, c);
                r[(banco.IdCuentaBancaria, fecha)] = s.TryGetValue(banco.Cuenta!, out var v) ? v : 0m;
            }
            return (IReadOnlyDictionary<(int, DateTime), decimal>)r;
        }, new Dictionary<(int, DateTime), decimal>());

        var (remesas, fechasRemesas) = await Leer(PuntoCierre.Remesas, async () =>
        {
            var pendientes = new List<PendienteCierre>();
            var fechas = new List<DateTime>();
            var lineas = await new ProConta.Norma43.Lineas.ConsultaLineasN43(bd).LineasAsync(idSociedad, [ejercicio]);
            foreach (var l in lineas.Where(l => l.Especial == ProConta.Norma43.Asignacion.ReglasPalabrasClave.EspecialRemesa && l.IdLineaOrigen is null))
            {
                fechas.Add(l.FechaOperacion);
                if (!l.Explotada) pendientes.Add(new PendienteCierre(l.FechaOperacion, $"cargo de remesa de {l.NombreBanco} del {Fecha(l.FechaOperacion)} sin explotar", l.Importe));
            }
            foreach (var r in await _almacen.RemesasSepaAsync(idSociedad, ejercicio, c))
            {
                fechas.Add(r.Fecha);
                if (r.Estado != ProConta.Facturacion.RemesasSepa.EstadosRemesaSepa.Cargada)
                    pendientes.Add(new PendienteCierre(r.Fecha, $"remesa SEPA {r.Numero} con cargo el {Fecha(r.Fecha)}: {Minus(ProConta.Facturacion.RemesasSepa.EstadosRemesaSepa.Texto(r.Estado))}", r.Importe));
            }
            return ((IReadOnlyList<PendienteCierre>)pendientes, (IReadOnlyList<DateTime>)fechas);
        }, ((IReadOnlyList<PendienteCierre>)[], (IReadOnlyList<DateTime>)[]));

        var compras = await Leer(PuntoCierre.Compras, async () => (IReadOnlyList<PendienteCierre>)(await compartida.FacturasCompraAsync(idSociedad, actual, c))
            .Where(f => !f.Contabilizada && !f.Duplicada && f.Fecha is not null)
            .Select(f => new PendienteCierre(f.Fecha!.Value, $"{f.Proveedor} {f.NumeroFactura}".Trim(), f.ImporteTotal)).ToList(), []);
        var recurrentes = await Leer(PuntoCierre.Recurrentes, async () => (IReadOnlyList<PendienteCierre>)(await compartida.FacturasRecurrentesPendientesAsync(idSociedad, hoy, c))
            .Where(f => !f.Descartada).Select(f => new PendienteCierre(f.FechaEsperada, $"{f.Proveedor} (esperada el {Fecha(f.FechaEsperada)})", f.ImporteEstimado)).ToList(), []);
        var programadas = await Leer(PuntoCierre.Programadas, async () => (IReadOnlyList<PendienteCierre>)(await ProConta.Facturacion.Programadas.ServicioProgramadas
                .VencimientosSinEmitirAsync(bd, idSociedad, new DateTime(ejercicio, 12, 31) < hoy ? new DateTime(ejercicio, 12, 31) : hoy))
            .Select(v => new PendienteCierre(v.Vencimiento, $"{v.Rotulo} del {Fecha(v.Vencimiento)}")).ToList(), []);
        var correos = await Leer(PuntoCierre.Programadas, async () => (IReadOnlyList<PendienteCierre>)(await _almacen.FacturasSinEnviarAsync(actual.IdSociedadEjercicio, c))
            .Select(f => new PendienteCierre(f.Fecha, f.Numero)).ToList(), []);
        var reservas = await Leer(PuntoCierre.Reservas, async () =>
        {
            // Las pendientes con fecha del mes son las de antes del día 1 del siguiente menos las de antes del día 1 del mes (mismo criterio que Inicio).
            var r = new Dictionary<int, VentasPendientes>();
            var anterior = await compartida.VentasPendientesAsync(idSociedad, new DateTime(ejercicio, 1, 1), c);
            for (var m = 1; m <= 12 && new DateTime(ejercicio, m, 1) <= hoy; m++)
            {
                var hasta = await compartida.VentasPendientesAsync(idSociedad, new DateTime(ejercicio, m, 1).AddMonths(1), c);
                r[m] = new VentasPendientes(hasta.Pendientes - anterior.Pendientes, hasta.ImportePendiente - anterior.ImportePendiente,
                    hasta.EnBorrador - anterior.EnBorrador, hasta.ImporteEnBorrador - anterior.ImporteEnBorrador);
                anterior = hasta;
            }
            return (IReadOnlyDictionary<int, VentasPendientes>)r;
        }, new Dictionary<int, VentasPendientes>());
        var comisiones = await Leer(PuntoCierre.Comisiones, async () => (IReadOnlyList<PendienteCierre>)(await compartida.ComisionesSinCompensarAsync(idSociedad, actual, c))
            .Where(x => x.Fecha is not null).Select(x => new PendienteCierre(x.Fecha!.Value, $"{x.Plataforma} {x.NumeroFactura}".Trim(), x.Importe)).ToList(), []);
        var descuadrados = await Leer(PuntoCierre.Salud, async () => (await compartida.CuadreDiarioAsync(actual, c)).Descuadrados, []);
        var bancosSalud = await Leer(PuntoCierre.Salud, () => compartida.BancosAsync(idSociedad, ctx, c), []);
        var modelos = await Leer(PuntoCierre.Modelos, () => compartida.ModelosAsync(idSociedad, c), ModelosInicio.PorDefecto);

        var revisiones = await _almacen.RevisionesAsync(idSociedad, ejercicio, c);
        var datos = new DatosCierreMensual(ejercicio, hoy)
        {
            Filas = informe.Periodos, Errores = errores, Bancos = bancos, Tramos = tramos, SaldosContables = saldos, Remesas = remesas, FechasRemesas = fechasRemesas,
            Compras = compras, Recurrentes = recurrentes, Programadas = programadas, Correos = correos, Reservas = reservas, Comisiones = comisiones,
            Descuadrados = descuadrados, BancosSalud = bancosSalud, Modelos = modelos,
            Notas = await _almacen.NotasAsync(idSociedad, ejercicio, c), Revisiones = revisiones,
            Cambios = revisiones.Count == 0 ? [] : await _almacen.CambiosAsync(actual.IdSociedadEjercicio, ejercicio, revisiones, c),
        };
        return CalculoCierreMensual.Calcular(idSociedad, datos);
    }

    /// <summary>Marca el mes como revisado (o lo vuelve a marcar tras un cambio). Solo si ha terminado y no le queda nada pendiente: lo comprueba de nuevo.</summary>
    public async Task<Resultado> MarcarRevisadoAsync(string idSociedad, int ejercicio, int mes, Actor actor, CancellationToken c = default)
    {
        var registro = $"Cierre de {RevisionPlazosIva.Mes(mes)} de {ejercicio}";
        try
        {
            var lista = await ListaAsync(idSociedad, ejercicio, c);
            if (lista.Meses[mes - 1].NoSePuedeMarcar is string motivo)
                return Resultado.Fallo(new Error("CierreMensual.NoSePuedeMarcar", $"No he marcado {RevisionPlazosIva.Mes(mes)} como revisado.", registro, motivo,
                    "Pulsa «Actualizar» para ver cómo está ahora la lista."));
            await _almacen.MarcarAsync(idSociedad, ejercicio, mes, actor.Nombre, Ahora);
            return Resultado.Correcto();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Resultado.Fallo(ErrorDeExcepcion.Explicar(ex, "CierreMensual.Marcar", $"No he podido marcar {RevisionPlazosIva.Mes(mes)} como revisado.",
                "La base de datos no ha aceptado el cambio.", "Pulsa «Actualizar» y vuelve a intentarlo; si sigue fallando, copia este mensaje y mira Configuración › Registro de errores.", registro));
        }
    }

    public async Task<Resultado> QuitarMarcaAsync(string idSociedad, int ejercicio, int mes)
    {
        var registro = $"Cierre de {RevisionPlazosIva.Mes(mes)} de {ejercicio}";
        try
        {
            await _almacen.QuitarMarcaAsync(idSociedad, ejercicio, mes);
            return Resultado.Correcto();
        }
        catch (Exception ex)
        {
            return Resultado.Fallo(ErrorDeExcepcion.Explicar(ex, "CierreMensual.QuitarMarca", $"No he podido quitar la marca de revisado de {RevisionPlazosIva.Mes(mes)}.",
                "La base de datos no ha aceptado el cambio.", "Pulsa «Actualizar» y vuelve a intentarlo; si sigue fallando, copia este mensaje y mira Configuración › Registro de errores.", registro));
        }
    }

    /// <summary>Comprueba la nota de un punto dado por bueno: obligatoria y de <see cref="MaximoNota"/> caracteres como mucho. Null si vale.</summary>
    public static string? ComprobarNota(string? nota) =>
        string.IsNullOrWhiteSpace(nota) ? "Escribe el motivo: es lo que explicará más adelante por qué este punto se dio por bueno sin estar hecho."
        : nota.Trim().Length > MaximoNota ? $"El motivo tiene {nota.Trim().Length} caracteres y caben {MaximoNota}: acórtalo."
        : null;

    /// <summary>Da por bueno un punto de un mes con su nota: solo vale para ese mes.</summary>
    public async Task<Resultado> DarPorBuenoAsync(string idSociedad, int ejercicio, int mes, PuntoCierre punto, string nota, Actor actor)
    {
        var def = CatalogoPuntosCierre.De(punto);
        var registro = $"{def.Titulo} · {RevisionPlazosIva.Mes(mes)} de {ejercicio}";
        if (ComprobarNota(nota) is string mal)
            return Resultado.Fallo(new Error("CierreMensual.Nota", "No he guardado la nota.", registro, mal, "Escribe el motivo en «Motivo» y pulsa «Dar por bueno»."));
        try
        {
            await _almacen.DarPorBuenoAsync(idSociedad, ejercicio, mes, def.Clave, nota.Trim(), actor.Nombre, Ahora);
            return Resultado.Correcto();
        }
        catch (Exception ex)
        {
            return Resultado.Fallo(ErrorDeExcepcion.Explicar(ex, "CierreMensual.DarPorBueno", "No he podido guardar la nota.",
                "La base de datos no ha aceptado el cambio.", "Pulsa «Actualizar» y vuelve a intentarlo; si sigue fallando, copia este mensaje y mira Configuración › Registro de errores.", registro));
        }
    }

    public async Task<Resultado> QuitarDadoPorBuenoAsync(string idSociedad, int ejercicio, int mes, PuntoCierre punto)
    {
        var def = CatalogoPuntosCierre.De(punto);
        var registro = $"{def.Titulo} · {RevisionPlazosIva.Mes(mes)} de {ejercicio}";
        try
        {
            await _almacen.QuitarDadoPorBuenoAsync(idSociedad, ejercicio, mes, def.Clave);
            return Resultado.Correcto();
        }
        catch (Exception ex)
        {
            return Resultado.Fallo(ErrorDeExcepcion.Explicar(ex, "CierreMensual.QuitarDadoPorBueno", "No he podido quitar el «dado por bueno».",
                "La base de datos no ha aceptado el cambio.", "Pulsa «Actualizar» y vuelve a intentarlo; si sigue fallando, copia este mensaje y mira Configuración › Registro de errores.", registro));
        }
    }

    private static string Minus(string s) => s.Length > 0 ? char.ToLowerInvariant(s[0]) + s[1..] : s;

    /// <summary>Por qué no se ha podido leer, para el detalle del punto.</summary>
    private static string Explicar(Exception ex) => ex is ExcepcionDatos d ? d.Error.Mensaje.TrimEnd('.') + "." : "la lectura ha fallado.";
}
