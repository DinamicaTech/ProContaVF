using System.Globalization;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Modelos;
using ProConta.Contabilidad.Presentacion;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Certificados;

/// <summary>
/// Cómo está cada tipo para lo que se genere ahora: si sale definitivo, el estado de su modelo en palabras (lo que se ve en la lista de tipos)
/// y el aviso de la franja de la pantalla.
/// </summary>
public sealed record EstadoTipoCertificado(TipoCertificado Tipo, bool SaleDefinitivo, string TextoModelo, string Aviso);

/// <summary>
/// Un documento en la lista: lo calculado hoy y lo guardado al generarlo (CertificadosTerceros). <paramref name="YaNoSale"/>: se generó, pero
/// hoy el tercero ya no está en el modelo (sus importes, los guardados).
/// </summary>
public sealed record FilaCertificado(Certificado Calculado, EstadoCertificado Estado, int? IdCertificadoTercero, int? IdDocumento, DateTime? FechaGeneracion,
    bool Definitivo, DateTime? FechaEnvio, string? EnviadoA, bool YaNoSale, DateTime? FechaFirma = null, string? Firmante = null)
{
    /// <summary>Si el PDF vigente está firmado electrónicamente (firma-digital-pdf).</summary>
    public bool Firmado => FechaFirma is not null;
    public TipoCertificado Tipo => Calculado.Tipo;
    public bool Generado => IdCertificadoTercero is not null && IdDocumento is not null;
}

/// <summary>La lista del ejercicio: todas las filas y el estado de cada tipo.</summary>
public sealed record ListaCertificados(int Ejercicio, IReadOnlyList<FilaCertificado> Filas, IReadOnlyDictionary<TipoCertificado, EstadoTipoCertificado> Tipos)
{
    /// <summary>Los que «Generar los pendientes» genera: sin generar, borradores que ahora saldrían definitivos y desactualizados.</summary>
    public IReadOnlyList<FilaCertificado> Pendientes => [.. Filas.Where(f => !f.YaNoSale && f.Tipo != TipoCertificado.Empadronamiento && (f.Estado is EstadoCertificado.SinGenerar or EstadoCertificado.Desactualizado
        || (f.Estado == EstadoCertificado.Borrador && Tipos[f.Tipo].SaleDefinitivo)))];
}

/// <summary>Un documento recién generado: su fila, el documento y la ruta del PDF.</summary>
public sealed record CertificadoGenerado(int IdCertificadoTercero, int IdDocumento, string RutaCompleta, bool Definitivo, bool Firmado = false);

/// <summary>Un arrendatario de un contrato de alquiler vigente en el año, para su certificado de empadronamiento.</summary>
public sealed record ArrendatarioEmpadronamiento(int IdContrato, string Contrato, string Inmueble, int IdTercero, string Nombre, string Nif, decimal Renta);

/// <summary>
/// Los certificados de empadronamiento salen de los contratos de alquiler (facturacion/contratos/certificado-empadronamiento), que están en
/// Facturación: la pantalla los lista, los ve y los genera a través de esto.
/// </summary>
public interface IFuenteEmpadronamiento
{
    /// <summary>Los arrendatarios de los contratos de alta vigentes en algún momento del ejercicio (no de baja), con su inmueble.</summary>
    Task<IReadOnlyList<ArrendatarioEmpadronamiento>> ArrendatariosAsync(ContextoSociedadEjercicio ctx, CancellationToken c = default);
    /// <summary>El HTML del certificado tal como saldría hoy (vista previa), aunque le falten datos.</summary>
    Task<string> HtmlAsync(int idContrato, ContextoSociedadEjercicio ctx);
    /// <summary>Genera el PDF, lo guarda en Documentos (versión nueva del mismo documento) y devuelve su documento y su ruta.</summary>
    Task<Resultado<(int IdDocumento, string Ruta)>> GenerarAsync(int idContrato, ContextoSociedadEjercicio ctx, Actor actor);
}

/// <summary>Las direcciones de un tercero para estos envíos, o por qué no hay (sin email, o varios sin marcar).</summary>
public sealed record DestinoCertificados(int IdTercero, IReadOnlyList<string> Para, string? Motivo)
{
    public bool TieneEmail => Para.Count > 0;
}

/// <summary>Adjunto de un correo de certificados.</summary>
public sealed record AdjuntoCertificado(string Nombre, byte[] Pdf);

/// <summary>
/// Un correo preparado para un tercero, con solo sus documentos: lo que el programa convierte en un mensaje del lote de correo. El origen de cada
/// documento es su fila de CertificadosTerceros (<see cref="ServicioCertificados.OrigenCorreo"/>).
/// </summary>
public sealed record CorreoCertificados(int IdTercero, string Nombre, IReadOnlyList<string> Para, string Asunto, string Texto, IReadOnlyList<AdjuntoCertificado> Adjuntos,
    IReadOnlyList<(int IdCertificadoTercero, string Referencia)> Origenes, bool ConBorradores);

/// <summary>
/// Certificados para terceros (contabilidad/modelos-tributarios/certificados): los seis documentos anuales sin cálculo propio. Los de retenciones y
/// el 347 usan los registros por tercero de los modelos 190, 180, 193 y 347; la relación de los inquilinos, las facturas de venta validadas del año de
/// las actividades marcadas (Actividades.RelacionInquilinos). Generar hace el PDF de una página, lo guarda en Documentos (tipo «Certificado»,
/// carpeta «año\Certificados», vinculado al tercero, al ejercicio y a la empresa; volver a generarlo es una versión nueva) y lo anota en
/// CertificadosTerceros con la huella de sus importes. Sale definitivo cuando su modelo está presentado con el mismo total (la relación, cuando
/// ha terminado el año); si no, con la marca BORRADOR.
/// </summary>
public sealed class ServicioCertificados
{
    /// <summary>Tipo de origen de los correos de certificados (MensajesCorreo.TipoOrigen y OrigenesMensajeCorreo): su fila de CertificadosTerceros.</summary>
    public const string OrigenCorreo = "CERTIFICADO";
    /// <summary>Tipo de documento del gestor documental.</summary>
    public const string TipoDocumento = "CERTIFICADO";

    /// <summary>Frase que se añade al texto del correo de los que llevan algún borrador.</summary>
    public const string FraseBorrador = "Tiene carácter de borrador hasta la presentación de las declaraciones anuales; le enviaremos la definitiva entonces.";

    private readonly IBaseDatos _bd;
    private readonly IReloj _reloj;
    private readonly ServicioResumenRetenciones _resumen;
    private readonly Servicio193 _s193;
    private readonly Servicio347 _s347;

    public ServicioCertificados(IBaseDatos bd, ServicioTgvi tgvi, IReloj? reloj = null)
    {
        _bd = bd;
        _reloj = reloj ?? RelojSistema.Instancia;
        _resumen = new ServicioResumenRetenciones(bd, tgvi, reloj);
        _s193 = new Servicio193(bd, tgvi, reloj);
        _s347 = new Servicio347(bd, tgvi, reloj);
        Firma = new FirmaCertificados(bd, reloj);
    }

    public DateTime Hoy => _reloj.Ahora.Date;

    /// <summary>La firma electrónica de los certificados (firma-digital-pdf); en las pruebas, con un certificado de prueba.</summary>
    public FirmaCertificados Firma { get; init; } = null!;

    /// <summary>De dónde salen los certificados de empadronamiento (los contratos de Facturación); null: el tipo sale vacío.</summary>
    public IFuenteEmpadronamiento? Empadronamiento { get; init; }

    // ---------- lista ----------

    /// <summary>Los documentos del ejercicio con su estado, y el estado de cada tipo. Recalcula los cuatro modelos y las facturas de los inquilinos.</summary>
    public async Task<ListaCertificados> ListarAsync(ContextoSociedadEjercicio ctx, CancellationToken c = default)
    {
        var terceros = await TercerosAsync(c);
        var calculados = new List<Certificado>();
        var tipos = new Dictionary<TipoCertificado, EstadoTipoCertificado>();

        var d190 = await _resumen.Calcular190Async(ctx, null, c);
        var (desde, hasta) = ServicioResumenRetenciones.Plazo(ctx.Ejercicio);
        var e190 = await _resumen.EstadoAnualAsync(ctx, Modelo190.Modelo, desde, hasta, d190.Percepciones.Count, d190.TotalRetenciones, c);
        calculados.AddRange(De190(d190, terceros));
        tipos[TipoCertificado.Trabajo] = EstadoDeModelo(TipoCertificado.Trabajo, "190", e190, ctx.Ejercicio);
        tipos[TipoCertificado.Profesionales] = EstadoDeModelo(TipoCertificado.Profesionales, "190", e190, ctx.Ejercicio);

        var d180 = await _resumen.Calcular180Async(ctx, c);
        var e180 = await _resumen.EstadoAnualAsync(ctx, Modelo180.Modelo, desde, hasta, d180.Arrendadores.Count, d180.TotalRetenciones, c);
        calculados.AddRange(De180(d180, terceros));
        tipos[TipoCertificado.Alquileres] = EstadoDeModelo(TipoCertificado.Alquileres, "180", e180, ctx.Ejercicio);

        var d193 = await _s193.CalcularAsync(ctx, c);
        var (d193d, d193h) = Servicio193.Plazo(ctx.Ejercicio);
        var e193 = await _resumen.EstadoAnualAsync(ctx, Servicio193.Modelo, d193d, d193h, d193.Perceptores.Count, d193.TotalRetenciones, c);
        calculados.AddRange(De193(d193, terceros));
        tipos[TipoCertificado.Dividendos] = EstadoDeModelo(TipoCertificado.Dividendos, "193", e193, ctx.Ejercicio);

        var d347 = await _s347.CalcularAsync(ctx, c);
        var (d347d, d347h) = Servicio347.Plazo(ctx.Ejercicio);
        var e347 = await _resumen.EstadoAnualAsync(ctx, Servicio347.Modelo, d347d, d347h, d347.Declarados.Count, d347.Total, c);
        calculados.AddRange(De347(d347, terceros));
        tipos[TipoCertificado.Operaciones347] = EstadoDeModelo(TipoCertificado.Operaciones347, "347", e347, ctx.Ejercicio);

        calculados.AddRange(await InquilinosAsync(ctx, terceros, c));
        if (Empadronamiento is not null)
            foreach (var a in await Empadronamiento.ArrendatariosAsync(ctx, c))
                calculados.Add(new Certificado(TipoCertificado.Empadronamiento, Modelo347.Nif(a.Nif), a.IdContrato.ToString(CultureInfo.InvariantCulture), a.Nombre, a.IdTercero,
                    $"{a.Contrato} · {a.Inmueble}", a.Renta, null, [], []));
        tipos[TipoCertificado.Empadronamiento] = new EstadoTipoCertificado(TipoCertificado.Empadronamiento, true, "Sin modelo · se genera al pedirlo",
            "Certificado de alquiler para que el arrendatario se empadrone en la vivienda: sale definitivo con la fecha del día, con todos los arrendatarios del contrato. " +
            "No entra en «Generar los pendientes»: se genera cuando lo pide el arrendatario.");
        // En los otros tipos, el NIF del perceptor o del inquilino que falta o no es correcto también se marca (los modelos no cambian).
        for (var i = 0; i < calculados.Count; i++)
            if (calculados[i].Tipo != TipoCertificado.Operaciones347 && Certificado.ProblemaDe(calculados[i].Nif) is var p && p != ProblemaNif.Ninguno)
                calculados[i] = calculados[i] with { ProblemaNif = p };
        var cerrado = Hoy > new DateTime(ctx.Ejercicio, 12, 31);
        tipos[TipoCertificado.Inquilinos] = new EstadoTipoCertificado(TipoCertificado.Inquilinos, cerrado,
            cerrado ? "Sin modelo · ejercicio terminado" : "Sin modelo · ejercicio en curso",
            cerrado ? $"Ejercicio {ctx.Ejercicio} terminado: las relaciones se generan como definitivas."
                : $"El ejercicio {ctx.Ejercicio} no ha terminado: la relación recoge lo facturado hasta hoy y sale marcada como BORRADOR.");

        var guardados = await GuardadosAsync(ctx, c);
        var filas = new List<FilaCertificado>();
        foreach (var cal in calculados.OrderBy(x => x.Tipo).ThenBy(x => x.Nombre, StringComparer.CurrentCultureIgnoreCase))
        {
            if (!guardados.Remove((cal.Tipo, cal.Nif, cal.Clave), out var g)) { filas.Add(new FilaCertificado(cal, EstadoCertificado.SinGenerar, null, null, null, false, null, null, false)); continue; }
            var estado = g.IdDocumento is null ? EstadoCertificado.SinGenerar
                : g.Huella != cal.Huella ? EstadoCertificado.Desactualizado
                : g.Definitivo ? EstadoCertificado.Definitivo : EstadoCertificado.Borrador;
            filas.Add(new FilaCertificado(cal, estado, g.Id, g.IdDocumento, g.Fecha, g.Definitivo, g.FechaEnvio, g.EnviadoA, false, g.FechaFirma, g.Firmante));
        }
        // Generados que hoy ya no salen (el tercero dejó de estar en el modelo): se ven con sus importes guardados y como desactualizados.
        foreach (var ((tipo, nif, clave), g) in guardados)
        {
            var huerfano = new Certificado(tipo, nif, clave, g.Nombre, g.IdTercero, tipo == TipoCertificado.Empadronamiento ? "El contrato ya no está vigente o ya no es su arrendatario"
                : "Ya no sale en " + (DefinicionCertificado.De(tipo).Modelo is { } m ? $"el modelo {m}" : "las facturas del año"),
                g.Importe, g.Retencion, [], []);
            filas.Add(new FilaCertificado(huerfano, EstadoCertificado.Desactualizado, g.Id, g.IdDocumento, g.Fecha, g.Definitivo, g.FechaEnvio, g.EnviadoA, true, g.FechaFirma, g.Firmante));
        }
        return new ListaCertificados(ctx.Ejercicio, filas, tipos);
    }

    private static EstadoTipoCertificado EstadoDeModelo(TipoCertificado tipo, string modelo, PeriodoInformativa p, int ejercicio)
    {
        var plazo = $"del {p.Desde:d 'de' MMMM} al {p.Hasta.ToString("d 'de' MMMM 'de' yyyy", CultureInfo.GetCultureInfo("es-ES"))}";
        var definitivo = p.Estado is Estado303.Presentado or Estado303.Complementaria;
        var texto = p.Estado switch
        {
            Estado303.Presentado or Estado303.Complementaria => $"Modelo {modelo} presentado" + (p.Ultima is { } u ? $" el {u.FechaHora:dd/MM/yyyy}" : ""),
            Estado303.Desactualizado => $"Modelo {modelo} presentado con otro total",
            _ => $"Modelo {modelo} sin presentar",
        };
        var aviso = p.Estado switch
        {
            Estado303.Presentado or Estado303.Complementaria =>
                $"El modelo {modelo} de {ejercicio} está presentado: los certificados se generan como definitivos, con los mismos importes del modelo.",
            Estado303.Desactualizado =>
                $"El modelo {modelo} de {ejercicio} se presentó con un total distinto del de hoy: los certificados salen marcados como BORRADOR hasta que se presente la sustitutiva.",
            _ => $"El modelo {modelo} de {ejercicio} no está presentado (plazo {plazo}): los certificados se pueden generar y enviar, pero salen marcados como BORRADOR.",
        };
        return new EstadoTipoCertificado(tipo, definitivo, texto, aviso);
    }

    // ---------- de cada modelo ----------

    /// <summary>Claves del 190 que van al certificado del trabajo (A a E) y al de profesionales (F, G y H); las demás no tienen certificado aquí.</summary>
    public static TipoCertificado? TipoDe190(char clave) => clave switch
    {
        >= 'A' and <= 'E' => TipoCertificado.Trabajo,
        'F' or 'G' or 'H' => TipoCertificado.Profesionales,
        _ => null,
    };

    internal static IEnumerable<Certificado> De190(Declaracion190 d, IReadOnlyDictionary<string, TerceroCertificado> terceros)
    {
        foreach (var g in d.Percepciones.Where(p => TipoDe190(p.Clave) is not null).GroupBy(p => (Tipo: TipoDe190(p.Clave)!.Value, Nif: Modelo347.Nif(p.Perceptor.Nif))))
        {
            var lineas = new List<LineaCertificado>();
            var documentos = new List<DetalleCertificado>();
            foreach (var p in g.OrderBy(p => p.Clave).ThenBy(p => p.Subclave))
            {
                var clave = $"clave {p.Clave}{(string.IsNullOrWhiteSpace(p.Subclave) ? "" : " " + p.Subclave)}";
                var concepto = g.Key.Tipo == TipoCertificado.Trabajo
                    ? (p.Clave == 'E' ? "Retribuciones de administrador" : "Rendimientos del trabajo")
                    : "Rendimientos de actividades profesionales";
                if (p.Dinerario != 0m || p.Retenciones != 0m) lineas.Add(new LineaCertificado($"{concepto} dinerarios ({clave})", p.Dinerario, p.Retenciones));
                if (p.Especie != 0m || p.IngresosCuenta != 0m) lineas.Add(new LineaCertificado($"{concepto} en especie e ingreso a cuenta ({clave})", p.Especie, p.IngresosCuenta));
                var grupo = $"{char.ToUpperInvariant(clave[0])}{clave[1..]} · {concepto}";
                documentos.AddRange((p.Documentos ?? []).Select(x => DetalleDe(grupo, x)));
            }
            var t = terceros.GetValueOrDefault(g.Key.Nif);
            var claves = string.Join(", ", g.Select(p => p.Clave).Distinct().Order());
            var detalle = g.Key.Tipo == TipoCertificado.Trabajo
                ? (g.All(p => p.Clave == 'E') ? "Administrador" : g.Any(p => p.Clave == 'E') ? "Empleado y administrador" : "Empleado") + $" · clave {claves}"
                : $"Profesional · clave {claves}";
            yield return new Certificado(g.Key.Tipo, g.Key.Nif, "", t?.Nombre ?? g.First().Perceptor.Nombre, t?.IdTercero, detalle,
                lineas.Sum(l => l.Importe), lineas.Sum(l => l.Retencion ?? 0m), lineas, [], documentos);
        }
    }

    /// <summary>
    /// Una nómina o factura del 111 o del 115 como línea del detalle: el texto del documento sin «Factura » ni la fecha (que va en su columna: la de
    /// la nómina o la factura) y el trimestre en el que cuenta en el modelo trimestral (el de su asiento).
    /// </summary>
    internal static DetalleCertificado DetalleDe(string grupo, PercepcionRetencion p)
    {
        var texto = p.Documento.Trim();
        DateTime? fecha = p.Fecha;
        var i = texto.LastIndexOf(" del ", StringComparison.Ordinal);
        if (i > 0 && DateTime.TryParseExact(texto[(i + 5)..], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
        {
            fecha = f;
            texto = texto[..i].Trim();
        }
        if (texto.StartsWith("Factura ", StringComparison.Ordinal)) texto = texto[8..].Trim();
        decimal? pct = p.Dinerario != 0m && p.Retencion != 0m ? decimal.Round(p.Retencion * 100m / p.Dinerario, 2, MidpointRounding.AwayFromZero) : null;
        return new DetalleCertificado(grupo, fecha, DocumentoCertificado.Trimestre(p.Fecha), texto.Length > 0 ? texto : "Sin número", p.Dinerario, p.Retencion, pct,
            p.Especie, p.IngresoCuenta);
    }

    internal static IEnumerable<Certificado> De180(Declaracion180 d, IReadOnlyDictionary<string, TerceroCertificado> terceros)
    {
        foreach (var g in d.Arrendadores.GroupBy(a => Modelo347.Nif(a.Arrendador.Nif)))
        {
            var lineas = g.Select(a => new LineaCertificado("Alquiler" + (a.Inmueble is { } i ? $" de {Inmueble(i.Activo)}" : ""), a.Base, a.Retenciones)).ToList();
            var documentos = g.SelectMany(a => a.Documentos ?? []).Select(x => DetalleDe("", x)).ToList();
            var t = terceros.GetValueOrDefault(g.Key);
            var inmuebles = g.Count(a => a.Inmueble is not null);
            yield return new Certificado(TipoCertificado.Alquileres, g.Key, "", t?.Nombre ?? g.First().Arrendador.Nombre, t?.IdTercero,
                inmuebles == 1 ? "Arrendador · " + Inmueble(g.First(a => a.Inmueble is not null).Inmueble!.Activo) : inmuebles > 1 ? $"Arrendador · {inmuebles} inmuebles" : "Arrendador",
                lineas.Sum(l => l.Importe), lineas.Sum(l => l.Retencion ?? 0m), lineas, [], documentos);
        }
    }

    /// <summary>El 180 nombra el inmueble «Código · Nombre»: en el documento, el nombre.</summary>
    private static string Inmueble(string activo) => activo.Split(" · ", 2) is { Length: 2 } p ? p[1].Trim() : activo.Trim();

    internal static IEnumerable<Certificado> De193(Declaracion193 d, IReadOnlyDictionary<string, TerceroCertificado> terceros)
    {
        foreach (var g in d.Perceptores.GroupBy(p => Modelo347.Nif(p.Socio.Nif)))
        {
            var lineas = g.OrderBy(p => p.Fecha).Select(p => new LineaCertificado(
                "Dividendos" + (p.Fecha is DateTime f ? $" pagados el {f:dd/MM/yyyy}" : "") + (p.Porcentaje != 0m ? $" (retención {p.Porcentaje.ToString("0.##", CultureInfo.GetCultureInfo("es-ES"))} %)" : ""),
                p.Base, p.Retencion)).ToList();
            var documentos = g.OrderBy(p => p.Fecha).Select(p => new DetalleCertificado("", p.Fecha, p.Fecha is DateTime f ? DocumentoCertificado.Trimestre(f) : 0,
                string.IsNullOrWhiteSpace(p.Origen) ? "Reparto de dividendos" : char.ToUpper(p.Origen.Trim()[0], CultureInfo.GetCultureInfo("es-ES")) + p.Origen.Trim()[1..], p.Base, p.Retencion, p.Porcentaje != 0m ? p.Porcentaje : null)).ToList();
            var t = terceros.GetValueOrDefault(g.Key);
            yield return new Certificado(TipoCertificado.Dividendos, g.Key, "", t?.Nombre ?? g.First().Socio.Nombre, t?.IdTercero, "Socio",
                lineas.Sum(l => l.Importe), lineas.Sum(l => l.Retencion ?? 0m), lineas, [], documentos);
        }
    }

    internal static IEnumerable<Certificado> De347(Declaracion347 d, IReadOnlyDictionary<string, TerceroCertificado> terceros)
    {
        var incompletos = (d.NifIncompletos ?? []).Select(x => (x, Problema: ProblemaNif.Incompleto));
        var noValidos = (d.NifNoValidos ?? []).Select(x => (x, Problema: x.Nif.Length == 0 ? ProblemaNif.Sin : ProblemaNif.Incorrecto));
        foreach (var g in d.Declarados.Select(x => (x, Problema: ProblemaNif.Ninguno)).Concat(incompletos).Concat(noValidos)
                     .GroupBy(p => (Nif: Modelo347.Nif(p.x.Nif), p.x.Clave, p.Problema, Nombre: p.x.Nif.Length == 0 ? p.x.Nombre : ""), p => p.x))
        {
            var trimestres = Enumerable.Range(0, 4).Select(q => g.Sum(x => x.Trimestres.Count > q ? x.Trimestres[q] : 0m)).ToList();
            var lineas = trimestres.Select((v, q) => new LineaCertificado($"{q + 1}.º trimestre", v, null)).ToList();
            // Con un local alquilado el 347 lleva dos registros del mismo tercero y los dos guardan todas sus facturas: una vez cada una.
            var documentos = g.SelectMany(x => x.Facturas ?? []).Distinct()
                .Select(f => new DetalleCertificado("", f.Fecha, f.Trimestre, f.Documento, f.Importe, null, Base: f.Base, Iva: f.Cuota)).ToList();
            var t = terceros.GetValueOrDefault(g.Key.Nif);
            var clave = g.Key.Clave.ToString();
            yield return new Certificado(TipoCertificado.Operaciones347, g.Key.Nif, clave, t?.Nombre ?? g.First().Nombre, t?.IdTercero,
                (clave == "B" ? "Ventas" : "Compras") + $" · clave {clave}" + (g.Key.Problema == ProblemaNif.Incompleto ? $" · NIF sin la letra (sería {Modelo347.NifSinLetra(g.Key.Nif)})" : ""),
                trimestres.Sum(), null, lineas, [], documentos)
            {
                ProblemaNif = g.Key.Problema,
                // Sin código postal en la ficha el 347 no sabe su provincia (los de fuera de España llevan la suya, 99).
                SinCodigoPostal = g.Key.Problema == ProblemaNif.Ninguno && g.Any(x => x.Provincia == "00"),
            };
        }
    }

    // ---------- inquilinos ----------

    /// <summary>
    /// Las facturas de venta validadas (o rectificadas: la rectificativa también entra, en negativo) del ejercicio con alguna línea de un centro cuya
    /// actividad está marcada para la relación (la del centro o la del más cercano por encima; si la línea no tiene centro, la del centro de su
    /// activo). De la factura entra lo de esas líneas: si son todas, sus totales; si no, su base, su IVA y la parte de la retención en proporción.
    /// </summary>
    private async Task<IReadOnlyList<Certificado>> InquilinosAsync(ContextoSociedadEjercicio ctx, IReadOnlyDictionary<string, TerceroCertificado> terceros, CancellationToken c)
    {
        var porId = terceros.Values.DistinctBy(t => t.IdTercero).ToDictionary(t => t.IdTercero);
        var (lineas, marcados, centrosActivo) = await _bd.EjecutarAsync(async s =>
        {
            var esquema = s.LeerEsquema();
            if (!esquema.ExisteColumna("Actividades", "RelacionInquilinos"))
                return ((IReadOnlyList<LineaVenta>)[], (IReadOnlySet<int>)new HashSet<int>(), (IReadOnlyDictionary<int, int>)new Dictionary<int, int>());
            var centros = await s.ConsultarAsync(
                "SELECT c.IdCentroCoste, c.IdCentroCostePadre, a.Codigo, a.Nombre, a.Activa, a.RelacionInquilinos FROM CentrosCoste AS c " +
                "LEFT JOIN Actividades AS a ON c.IdActividad = a.IdActividad WHERE c.IdSociedad = ?",
                f => (Id: f.Entero("IdCentroCoste"), Padre: f.EnteroNulo("IdCentroCostePadre"),
                    Propia: f.Texto("Codigo") is { } codigo && !f.EsNulo("Activa") && f.Logico("Activa")
                        ? new ActividadIva(codigo.Trim(), (f.Texto("Nombre") ?? codigo).Trim(), 0, !f.EsNulo("RelacionInquilinos") && f.Logico("RelacionInquilinos") ? "R" : null)
                        : null),
                ctx.IdSociedad);
            var resueltos = LectorActividadesIva.ResolverHerencia(centros.Select(x => (x.Id, x.Padre, x.Propia)));
            IReadOnlySet<int> marcados = resueltos.Where(x => x.Value.Serie == "R").Select(x => x.Key).ToHashSet();
            if (marcados.Count == 0) return ((IReadOnlyList<LineaVenta>)[], marcados, (IReadOnlyDictionary<int, int>)new Dictionary<int, int>());
            var activos = esquema.ExisteColumna("Activos", "IdCentroCoste")
                ? (await s.ConsultarAsync("SELECT IdActivo, IdCentroCoste FROM Activos WHERE IdSociedad = ? AND IdCentroCoste Is Not Null",
                    f => (Id: f.Entero("IdActivo"), Centro: f.Entero("IdCentroCoste")), ctx.IdSociedad)).ToDictionary(x => x.Id, x => x.Centro)
                : [];
            var filas = await s.ConsultarAsync(
                "SELECT f.IdFactura, f.NumeroFactura, f.FechaFactura, f.Descripcion, f.CIF, f.Nombre, f.RazonSocial, f.BaseImponible, f.IVA, f.Retencion, cl.IdTercero, " +
                "l.BaseImponible AS LBase, l.CuotaIVA AS LIva, l.IdCentroCoste AS LCentro, l.IdActivo AS LActivo, l.EsSuplido, l.Descripcion AS LDescripcion " +
                "FROM (Facturas AS f INNER JOIN LineasFactura AS l ON l.IdFactura = f.IdFactura) LEFT JOIN Clientes AS cl ON f.IdCliente = cl.IdCliente " +
                "WHERE f.IdSociedadEjercicio = ? AND f.EstadoFactura IN (1, 2) ORDER BY f.FechaFactura, f.NumeroFactura, l.NumeroLinea",
                f => new LineaVenta(f.Entero("IdFactura"), (f.Texto("NumeroFactura") ?? "").Trim(), f.FechaNula("FechaFactura") ?? new DateTime(ctx.Ejercicio, 1, 1),
                    f.Texto("Descripcion")?.Trim(), f.Texto("CIF"), (f.Texto("RazonSocial") is { Length: > 0 } rs ? rs : f.Texto("Nombre"))?.Trim(),
                    f.DecimalNulo("BaseImponible") ?? 0m, f.DecimalNulo("IVA") ?? 0m, f.DecimalNulo("Retencion") ?? 0m, f.EnteroNulo("IdTercero"),
                    f.DecimalNulo("LBase") ?? 0m, f.DecimalNulo("LIva"), f.EnteroNulo("LCentro"), f.EnteroNulo("LActivo"), !f.EsNulo("EsSuplido") && f.Logico("EsSuplido"),
                    f.Texto("LDescripcion")?.Trim()),
                ctx.IdSociedadEjercicio);
            return ((IReadOnlyList<LineaVenta>)filas, marcados, (IReadOnlyDictionary<int, int>)activos);
        }, c);

        bool Marcada(LineaVenta l) => (l.Centro ?? (l.Activo is int a && centrosActivo.TryGetValue(a, out var ca) ? ca : null)) is int centro && marcados.Contains(centro);

        var facturas = new List<(int? IdTercero, string Nif, string Nombre, FacturaInquilino Factura)>();
        foreach (var g in lineas.GroupBy(l => l.IdFactura))
        {
            var todas = g.Where(l => !l.Suplido).ToList();
            var suyas = todas.Where(Marcada).ToList();
            if (suyas.Count == 0) continue;
            var f = g.First();
            FacturaInquilino fi;
            if (suyas.Count == todas.Count)
                fi = new FacturaInquilino(f.IdFactura, f.Numero, f.Fecha, f.Descripcion ?? suyas[0].DescripcionLinea ?? "", f.Base, f.Iva, f.Retencion);
            else
            {
                var b = suyas.Sum(l => l.LBase);
                var iva = suyas.All(l => l.LIva is not null) ? suyas.Sum(l => l.LIva!.Value) : f.Base == 0m ? 0m : decimal.Round(f.Iva * b / f.Base, 2, MidpointRounding.AwayFromZero);
                var ret = f.Base == 0m ? 0m : decimal.Round(f.Retencion * b / f.Base, 2, MidpointRounding.AwayFromZero);
                fi = new FacturaInquilino(f.IdFactura, f.Numero, f.Fecha, suyas[0].DescripcionLinea ?? f.Descripcion ?? "", b, iva, ret);
            }
            // Solo las facturas que llevan retención (propietario 2026-12-14 08:26): es la relación de lo retenido al inquilino.
            if (fi.Retencion == 0m) continue;
            var t = f.IdTercero is int it ? porId.GetValueOrDefault(it) : null;
            var nif = t?.Nif ?? Modelo347.Nif(f.Cif);
            t ??= terceros.GetValueOrDefault(nif);
            facturas.Add((t?.IdTercero, nif, t?.Nombre ?? f.NombreFactura ?? nif, fi));
        }
        return [.. facturas.GroupBy(x => x.IdTercero is int id ? $"T{id}" : $"N{x.Nif}").Select(g =>
        {
            var lista = g.Select(x => x.Factura).OrderBy(x => x.Fecha).ThenBy(x => x.Numero, StringComparer.Ordinal).ToList();
            var primero = g.First();
            return new Certificado(TipoCertificado.Inquilinos, primero.Nif, "", primero.Nombre, primero.IdTercero,
                $"Inquilino · {lista.Count} {(lista.Count == 1 ? "factura" : "facturas")}", lista.Sum(x => x.Base), lista.Sum(x => x.Retencion), [], lista);
        })];
    }

    private sealed record LineaVenta(int IdFactura, string Numero, DateTime Fecha, string? Descripcion, string? Cif, string? NombreFactura, decimal Base, decimal Iva, decimal Retencion,
        int? IdTercero, decimal LBase, decimal? LIva, int? Centro, int? Activo, bool Suplido, string? DescripcionLinea);

    /// <summary>Nombre de las actividades activas marcadas para la relación de los inquilinos (lo que dice el aviso de la pantalla).</summary>
    public Task<IReadOnlyList<string>> ActividadesMarcadasAsync(string idSociedad) => _bd.EjecutarAsync<IReadOnlyList<string>>(async s =>
        !s.LeerEsquema().ExisteColumna("Actividades", "RelacionInquilinos") ? []
            : await s.ConsultarAsync("SELECT Nombre, Codigo FROM Actividades WHERE IdSociedad = ? AND RelacionInquilinos = True AND Activa = True ORDER BY Codigo",
                f => (f.Texto("Nombre") ?? f.Texto("Codigo") ?? "").Trim(), idSociedad));

    // ---------- terceros y emisor ----------

    /// <summary>Un tercero de la ficha, por su NIF normalizado.</summary>
    public sealed record TerceroCertificado(int IdTercero, string Nif, string Nombre, string? Direccion, string? Poblacion);

    /// <summary>
    /// Los terceros por NIF normalizado: con varios del mismo NIF, el activo de número más bajo. El nombre, la razón social en las personas
    /// jurídicas y el nombre en las físicas.
    /// </summary>
    private Task<IReadOnlyDictionary<string, TerceroCertificado>> TercerosAsync(CancellationToken c) => _bd.EjecutarAsync<IReadOnlyDictionary<string, TerceroCertificado>>(async s =>
    {
        var filas = await s.ConsultarAsync(
            "SELECT IdTercero, NIF, TipoPersona, Nombre, RazonSocial, Direccion, CodigoPostal, Poblacion, Activo FROM Terceros WHERE NIF Is Not Null ORDER BY IdTercero",
            f =>
            {
                var juridica = (f.Texto("TipoPersona") ?? "").Trim().StartsWith('J');
                var nombre = (juridica ? f.Texto("RazonSocial") is { Length: > 0 } r ? r : f.Texto("Nombre") : f.Texto("Nombre") is { Length: > 0 } n ? n : f.Texto("RazonSocial")) ?? "";
                var poblacion = string.Join(" ", new[] { f.Texto("CodigoPostal")?.Trim(), f.Texto("Poblacion")?.Trim() }.Where(x => !string.IsNullOrWhiteSpace(x)));
                return (Activo: f.EsNulo("Activo") || f.Logico("Activo"),
                    T: new TerceroCertificado(f.Entero("IdTercero"), Modelo347.Nif(f.Texto("NIF")), nombre.Trim(), f.Texto("Direccion")?.Trim(), poblacion.Length > 0 ? poblacion : null));
            });
        var r = new Dictionary<string, TerceroCertificado>(StringComparer.Ordinal);
        foreach (var x in filas.Where(x => x.T.Nif.Length > 0).OrderByDescending(x => x.Activo).ThenBy(x => x.T.IdTercero))
            r.TryAdd(x.T.Nif, x.T);
        return r;
    }, c);

    private Task<TerceroCertificado?> TerceroAsync(int idTercero) => _bd.EjecutarAsync(async s =>
        await s.ConsultarPrimeroAsync("SELECT IdTercero, NIF, TipoPersona, Nombre, RazonSocial, Direccion, CodigoPostal, Poblacion FROM Terceros WHERE IdTercero = ?",
            f =>
            {
                var juridica = (f.Texto("TipoPersona") ?? "").Trim().StartsWith('J');
                var nombre = (juridica ? f.Texto("RazonSocial") is { Length: > 0 } r ? r : f.Texto("Nombre") : f.Texto("Nombre") is { Length: > 0 } n ? n : f.Texto("RazonSocial")) ?? "";
                var poblacion = string.Join(" ", new[] { f.Texto("CodigoPostal")?.Trim(), f.Texto("Poblacion")?.Trim() }.Where(x => !string.IsNullOrWhiteSpace(x)));
                return new TerceroCertificado(f.Entero("IdTercero"), Modelo347.Nif(f.Texto("NIF")), nombre.Trim(), f.Texto("Direccion")?.Trim(), poblacion.Length > 0 ? poblacion : null);
            }, idTercero));

    /// <summary>La sociedad y quien firma: el administrador activo de su ficha (CargosSociedad), el de alta más reciente.</summary>
    public Task<EmisorCertificado> EmisorAsync(string idSociedad) => _bd.EjecutarAsync(async s =>
    {
        var soc = await s.ConsultarPrimeroAsync("SELECT Nombre, CIF, DireccionFiscal, CodigoPostalFiscal, PoblacionFiscal FROM Sociedades WHERE IdSociedad = ?",
            f => (Nombre: (f.Texto("Nombre") ?? idSociedad).Trim(), Cif: (f.Texto("CIF") ?? "").Trim(), Direccion: f.Texto("DireccionFiscal")?.Trim(),
                Cp: f.Texto("CodigoPostalFiscal")?.Trim(), Poblacion: f.Texto("PoblacionFiscal")?.Trim()), idSociedad);
        var admin = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 t.Nombre, t.RazonSocial, t.NIF FROM CargosSociedad AS c INNER JOIN Terceros AS t ON c.IdTercero = t.IdTercero " +
            "WHERE c.IdSociedad = ? AND c.Cargo = 'ADMINISTRADOR' AND c.Activo = True ORDER BY c.FechaDesde DESC, c.IdCargoSociedad DESC",
            f => (Nombre: (f.Texto("Nombre") is { Length: > 0 } n ? n : f.Texto("RazonSocial"))?.Trim(), Nif: f.Texto("NIF")?.Trim()), idSociedad);
        return new EmisorCertificado(soc.Nombre ?? idSociedad, soc.Cif ?? "", soc.Direccion,
            string.Join(" ", new[] { soc.Cp, soc.Poblacion }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } p ? p : null,
            admin.Nombre, admin.Nif);
    });

    // ---------- guardados ----------

    private sealed record Guardado(int Id, int? IdTercero, string Nombre, bool Definitivo, DateTime Fecha, decimal Importe, decimal? Retencion, string Huella, int? IdDocumento,
        DateTime? FechaEnvio, string? EnviadoA, DateTime? FechaFirma, string? Firmante);

    private async Task<Dictionary<(TipoCertificado, string, string), Guardado>> GuardadosAsync(ContextoSociedadEjercicio ctx, CancellationToken c)
    {
        var filas = await _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdCertificadoTercero, Tipo, Nif, Clave, IdTercero, Nombre, Definitivo, FechaGeneracion, Importe, Retencion, Huella, IdDocumento, FechaEnvio, EnviadoA, FechaFirma, Firmante " +
            "FROM CertificadosTerceros WHERE IdSociedadEjercicio = ?",
            f => (Clave: ((TipoCertificado)Convert.ToByte(f.Valor("Tipo"), CultureInfo.InvariantCulture), (f.Texto("Nif") ?? "").Trim(), (f.Texto("Clave") ?? "").Trim()),
                G: new Guardado(f.Entero("IdCertificadoTercero"), f.EnteroNulo("IdTercero"), (f.Texto("Nombre") ?? "").Trim(), f.Logico("Definitivo"), f.Fecha("FechaGeneracion"),
                    f.Decimal("Importe"), f.DecimalNulo("Retencion"), (f.Texto("Huella") ?? "").Trim(), f.EnteroNulo("IdDocumento"), f.FechaNula("FechaEnvio"), f.Texto("EnviadoA"),
                    f.FechaNula("FechaFirma"), f.Texto("Firmante")?.Trim())),
            ctx.IdSociedadEjercicio), c);
        return filas.ToDictionary(x => x.Clave, x => x.G);
    }

    // ---------- generar ----------

    /// <summary>El HTML del documento tal como saldría ahora (la vista previa del que no se ha generado).</summary>
    public async Task<string> HtmlAsync(ContextoSociedadEjercicio ctx, Certificado c, bool definitivo) =>
        c.Tipo == TipoCertificado.Empadronamiento
            ? await (Empadronamiento ?? throw new InvalidOperationException("Los certificados de empadronamiento no están disponibles en este equipo.")).HtmlAsync(IdContrato(c), ctx)
            : DocumentoCertificado.Html(c, ctx.Ejercicio, await EmisorAsync(ctx.IdSociedad), await DestinatarioAsync(c), Hoy, !definitivo);

    private static int IdContrato(Certificado c) => int.Parse(c.Clave, CultureInfo.InvariantCulture);

    private async Task<DestinatarioCertificado> DestinatarioAsync(Certificado c) =>
        c.IdTercero is int id && await TerceroAsync(id) is { } t
            ? new DestinatarioCertificado(t.Nombre.Length > 0 ? t.Nombre : c.Nombre, t.Nif.Length > 0 ? t.Nif : c.Nif, t.Direccion, t.Poblacion)
            : new DestinatarioCertificado(c.Nombre, c.Nif, null, null);

    /// <summary>
    /// Genera el PDF de una fila con los importes de la lista y lo guarda en Documentos (una versión nueva si ya tenía); anota en CertificadosTerceros
    /// la fecha, si es definitivo, los importes y su huella, y deja el envío en blanco (lo enviado era el documento anterior).
    /// </summary>
    public async Task<Resultado<CertificadoGenerado>> GenerarAsync(ContextoSociedadEjercicio ctx, ListaCertificados lista, FilaCertificado fila, Func<string, byte[]> htmlAPdf,
        Actor actor, CancellationToken c = default)
    {
        var cal = fila.Calculado;
        var registro = $"{cal.Definicion.Documento} de {cal.Nombre} ({cal.Nif})";
        if (fila.YaNoSale)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Certificados.YaNoSale", "Este tercero ya no sale en el modelo: no hay nada que generar.", registro,
                "Lo generado antes tenía importes que hoy ya no están en el modelo.", "Revisa el modelo en Contabilidad › Modelos tributarios; si el documento ya no vale, márcalo como anulado en Documentos."));
        if (cal.Tipo == TipoCertificado.Empadronamiento) return await GenerarEmpadronamientoAsync(ctx, lista, fila, actor, c);
        var definitivo = lista.Tipos[cal.Tipo].SaleDefinitivo;
        byte[] pdf;
        try
        {
            var html = await HtmlAsync(ctx, cal, definitivo);
            pdf = await Task.Run(() => htmlAPdf(html), c);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Resultado<CertificadoGenerado>.Fallo(new Error("Certificados.Pdf", "No he podido generar el PDF.", registro, "Ha fallado la conversión del certificado a PDF.",
                "Vuelve a intentarlo; si se repite, copia el detalle y avisa a soporte.", ex.ToString()));
        }
        var emisor = await EmisorAsync(ctx.IdSociedad);
        // Firma electrónica (firma-digital-pdf): solo los definitivos de los tipos que certifican, y si la empresa lo tiene activado. Si no se
        // puede firmar, no se guarda: con la casilla marcada se espera el documento firmado.
        PdfFirmado? firma = null;
        if (definitivo && FirmaCertificados.SeFirma(cal.Tipo) && await Firma.AlGenerarAsync(ctx.IdSociedad))
        {
            var f = await Firma.FirmarAsync(ctx.IdSociedad, cal.Tipo, pdf, registro, FirmaCertificados.Lugar(emisor.Poblacion));
            if (!f.EsCorrecto)
                return Resultado<CertificadoGenerado>.Fallo(f.Error! with
                {
                    Mensaje = "No lo he generado porque no he podido firmarlo. " + f.Error!.Mensaje,
                    AccionCorrectora = f.Error.AccionCorrectora + " Si lo quieres sin firma, desmarca «Firmar los certificados al generarlos» en la ficha de la empresa.",
                });
            firma = f.Valor;
            pdf = firma.Pdf;
        }
        var documentos = new ProConta.Documentos.ServicioDocumentos(_bd, actor.Nombre, _reloj);
        var vinculos = new List<ProConta.Documentos.Vinculo>();
        if (cal.IdTercero is int idTercero) vinculos.Add(new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Tercero, idTercero, null, cal.Nombre));
        vinculos.Add(new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Ejercicio, ctx.IdSociedadEjercicio, null, $"Ejercicio {ctx.Ejercicio.ToString(CultureInfo.InvariantCulture)}"));
        vinculos.Add(ProConta.Documentos.ServicioDocumentos.Empresa(ctx.IdSociedad, emisor.Nombre));
        var solicitud = new ProConta.Documentos.SolicitudDocumento(ctx.IdSociedad, TipoDocumento, DocumentoCertificado.Titulo(cal, ctx.Ejercicio),
            Path.Combine(ctx.Ejercicio.ToString(CultureInfo.InvariantCulture), "Certificados"), DocumentoCertificado.NombreFichero(cal, ctx.Ejercicio), Hoy, ctx.Ejercicio, "CERTIFICADOS",
            vinculos, NuevaVersionDe: fila.IdDocumento, Motivo: definitivo ? (firma is null ? "Definitivo" : "Definitivo firmado") : "Borrador", VersionSiMismoNombre: fila.IdDocumento is null);
        var guardado = await documentos.GuardarAsync(solicitud, pdf, c);
        if (!guardado.EsCorrecto) return Resultado<CertificadoGenerado>.Fallo(guardado.Errores);
        var ahora = _reloj.Ahora;
        var id = await _bd.EjecutarAsync(async s =>
        {
            var previo = await s.EscalarAsync("SELECT IdCertificadoTercero FROM CertificadosTerceros WHERE IdSociedadEjercicio = ? AND Tipo = ? AND Nif = ? AND Clave = ?",
                ctx.IdSociedadEjercicio, (byte)cal.Tipo, cal.Nif, cal.Clave);
            if (previo is null or DBNull)
            {
                await s.EjecutarAsync(
                    "INSERT INTO CertificadosTerceros (IdSociedadEjercicio, Tipo, Nif, Clave, IdTercero, Nombre, Definitivo, FechaGeneracion, Operador, Importe, Retencion, Huella, IdDocumento) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    ctx.IdSociedadEjercicio, (byte)cal.Tipo, cal.Nif, cal.Clave, cal.IdTercero, Recortar(cal.Nombre, 150), definitivo, ahora, Recortar(actor.Nombre, 30),
                    cal.Importe, cal.Retencion, cal.Huella, guardado.Valor.IdDocumento);
                return await s.UltimoIdAsync();
            }
            var idPrevio = Convert.ToInt32(previo, CultureInfo.InvariantCulture);
            await s.EjecutarAsync(
                "UPDATE CertificadosTerceros SET IdTercero = ?, Nombre = ?, Definitivo = ?, FechaGeneracion = ?, Operador = ?, Importe = ?, Retencion = ?, Huella = ?, IdDocumento = ?, " +
                "FechaEnvio = Null, IdMensajeCorreo = Null, EnviadoA = Null WHERE IdCertificadoTercero = ?",
                cal.IdTercero, Recortar(cal.Nombre, 150), definitivo, ahora, Recortar(actor.Nombre, 30), cal.Importe, cal.Retencion, cal.Huella, guardado.Valor.IdDocumento, idPrevio);
            return idPrevio;
        }, c);
        await _bd.EjecutarAsync(async s => { await FirmaCertificados.AnotarAsync(s, guardado.Valor.IdDocumento, firma?.Fecha, firma?.Firmante); return true; }, c);
        return Resultado<CertificadoGenerado>.Correcto(new CertificadoGenerado(id, guardado.Valor.IdDocumento, Completa(guardado.Valor.RutaCompleta), definitivo, firma is not null));
    }

    /// <summary>
    /// El certificado de empadronamiento lo genera Facturación (uno por contrato, con todos sus arrendatarios); aquí se anota en CertificadosTerceros
    /// para cada arrendatario del contrato que sale en la lista, con el mismo documento.
    /// </summary>
    private async Task<Resultado<CertificadoGenerado>> GenerarEmpadronamientoAsync(ContextoSociedadEjercicio ctx, ListaCertificados lista, FilaCertificado fila, Actor actor,
        CancellationToken c)
    {
        var cal = fila.Calculado;
        if (Empadronamiento is null)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Certificados.SinEmpadronamiento", "Los certificados de empadronamiento no están disponibles.", cal.Nombre,
                "El programa no ha cargado los contratos de alquiler.", "Cierra y vuelve a abrir el programa."));
        var g = await Empadronamiento.GenerarAsync(IdContrato(cal), ctx, actor);
        if (!g.EsCorrecto) return Resultado<CertificadoGenerado>.Fallo(g.Errores);
        var ahora = _reloj.Ahora;
        var mismos = lista.Filas.Where(f => f.Tipo == TipoCertificado.Empadronamiento && f.Calculado.Clave == cal.Clave && !f.YaNoSale).Select(f => f.Calculado).ToList();
        if (!mismos.Any(x => x.Nif == cal.Nif)) mismos.Add(cal);
        var id = await _bd.EjecutarAsync(async s =>
        {
            var propio = 0;
            foreach (var x in mismos)
            {
                var previo = await s.EscalarAsync("SELECT IdCertificadoTercero FROM CertificadosTerceros WHERE IdSociedadEjercicio = ? AND Tipo = ? AND Nif = ? AND Clave = ?",
                    ctx.IdSociedadEjercicio, (byte)x.Tipo, x.Nif, x.Clave);
                int idFila;
                if (previo is null or DBNull)
                {
                    await s.EjecutarAsync(
                        "INSERT INTO CertificadosTerceros (IdSociedadEjercicio, Tipo, Nif, Clave, IdTercero, Nombre, Definitivo, FechaGeneracion, Operador, Importe, Retencion, Huella, IdDocumento) " +
                        "VALUES (?, ?, ?, ?, ?, ?, True, ?, ?, ?, Null, ?, ?)",
                        ctx.IdSociedadEjercicio, (byte)x.Tipo, x.Nif, x.Clave, x.IdTercero, Recortar(x.Nombre, 150), ahora, Recortar(actor.Nombre, 30), x.Importe, x.Huella, g.Valor.IdDocumento);
                    idFila = await s.UltimoIdAsync();
                }
                else
                {
                    idFila = Convert.ToInt32(previo, CultureInfo.InvariantCulture);
                    await s.EjecutarAsync(
                        "UPDATE CertificadosTerceros SET IdTercero = ?, Nombre = ?, Definitivo = True, FechaGeneracion = ?, Operador = ?, Importe = ?, Retencion = Null, Huella = ?, IdDocumento = ?, " +
                        "FechaEnvio = Null, IdMensajeCorreo = Null, EnviadoA = Null WHERE IdCertificadoTercero = ?",
                        x.IdTercero, Recortar(x.Nombre, 150), ahora, Recortar(actor.Nombre, 30), x.Importe, x.Huella, g.Valor.IdDocumento, idFila);
                }
                if (x.Nif == cal.Nif) propio = idFila;
            }
            return propio;
        }, c);
        // Lo firma Facturación al generarlo, si la empresa lo tiene activado: se anota lo que diga el PDF guardado.
        var ruta = Completa(g.Valor.Ruta);
        var leida = File.Exists(ruta) ? FirmaPdf.Leer(await File.ReadAllBytesAsync(ruta, c)) : null;
        await _bd.EjecutarAsync(async s => { await FirmaCertificados.AnotarAsync(s, g.Valor.IdDocumento, leida is null ? null : leida.Fecha ?? ahora, leida?.Firmante); return true; }, c);
        return Resultado<CertificadoGenerado>.Correcto(new CertificadoGenerado(id, g.Valor.IdDocumento, ruta, true, leida is not null));
    }

    /// <summary>
    /// «Firmar» (firma-digital-pdf): firma electrónicamente el PDF vigente de un certificado definitivo ya generado y lo guarda como versión nueva del
    /// mismo documento; anota la fecha y el firmante en todos los certificados con ese documento (los arrendatarios del mismo contrato). No cambia la
    /// fecha de envío. No firma borradores, desactualizados, los tipos que no certifican ni lo que ya está firmado.
    /// </summary>
    public async Task<Resultado<CertificadoGenerado>> FirmarAsync(ContextoSociedadEjercicio ctx, FilaCertificado fila, Actor actor, CancellationToken c = default)
    {
        var cal = fila.Calculado;
        var registro = $"{cal.Definicion.Documento} de {cal.Nombre} ({cal.Nif})";
        if (!FirmaCertificados.SeFirma(cal.Tipo))
            return Resultado<CertificadoGenerado>.Fallo(new Error("Firma.TipoSinFirma", "Este documento no se firma.", registro,
                "Solo se firman los certificados de retenciones y el de empadronamiento: la relación de facturas de los inquilinos y las operaciones del 347 no certifican nada.",
                "Envíalo tal cual."));
        if (!fila.Generado)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Firma.SinGenerar", "Este certificado aún no está generado.", registro, "Solo se firma un PDF que ya existe.",
                "Genéralo antes; si la empresa tiene marcada «Firmar los certificados al generarlos», saldrá ya firmado."));
        if (fila.YaNoSale || fila.Estado == EstadoCertificado.Desactualizado)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Firma.Desactualizado", "No lo firmo: el certificado está desactualizado.", registro,
                "Sus importes ya no son los de hoy; firmarlo certificaría unos datos que han cambiado.", "Vuelve a generarlo y fírmalo después."));
        if (!fila.Definitivo)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Firma.Borrador", "No lo firmo: es un borrador.", registro,
                "Los borradores nunca se firman: el modelo del que sale aún no está presentado.", "Cuando presentes el modelo, vuelve a generarlo como definitivo y fírmalo."));
        var docs = new ProConta.Documentos.ServicioDocumentos(_bd, actor.Nombre, _reloj);
        var vigente = (await docs.VersionesAsync(fila.IdDocumento!.Value)).FirstOrDefault();
        var ruta = vigente is null ? null : Completa(vigente.RutaCompleta);
        if (ruta is null || !File.Exists(ruta))
            return Resultado<CertificadoGenerado>.Fallo(new Error("Certificados.SinFichero", "No encuentro el PDF del documento.", registro,
                ruta is null ? "El documento no tiene ninguna versión guardada." : $"No está el fichero {ruta}.", "Vuelve a generarlo; saldrá firmado si la empresa lo tiene activado, o fírmalo después."));
        byte[] pdf;
        try { pdf = await File.ReadAllBytesAsync(ruta, c); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Resultado<CertificadoGenerado>.Fallo(ErrorDeExcepcion.Explicar(ex, "Firma.NoLeido", "No he podido leer el PDF para firmarlo.",
                "El fichero está abierto en otro programa o la carpeta de documentos no está disponible.", "Cierra el PDF si lo tienes abierto y vuelve a firmar.", registro));
        }
        var emisor = await EmisorAsync(ctx.IdSociedad);
        var f = await Firma.FirmarAsync(ctx.IdSociedad, cal.Tipo, pdf, registro, FirmaCertificados.Lugar(emisor.Poblacion));
        if (!f.EsCorrecto) return Resultado<CertificadoGenerado>.Fallo(f.Errores);
        var doc = await docs.LeerAsync(fila.IdDocumento.Value);
        var g = await docs.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(ctx.IdSociedad, doc?.Tipo ?? TipoDocumento, doc?.Titulo ?? DocumentoCertificado.Titulo(cal, ctx.Ejercicio),
            Path.GetDirectoryName(ruta)!, Path.GetFileName(ruta), doc?.FechaDocumento ?? Hoy, doc?.Ejercicio ?? ctx.Ejercicio, "CERTIFICADOS", [],
            NuevaVersionDe: fila.IdDocumento, Motivo: "Firmado electrónicamente"), f.Valor.Pdf, c);
        if (!g.EsCorrecto) return Resultado<CertificadoGenerado>.Fallo(g.Errores);
        await _bd.EjecutarAsync(async s => { await FirmaCertificados.AnotarAsync(s, g.Valor.IdDocumento, f.Valor.Fecha, f.Valor.Firmante); return true; }, c);
        return Resultado<CertificadoGenerado>.Correcto(new CertificadoGenerado(fila.IdCertificadoTercero!.Value, g.Valor.IdDocumento, Completa(g.Valor.RutaCompleta), true, true));
    }

    /// <summary>Ruta del PDF vigente de un documento generado (la última versión), o null si no está.</summary>
    public async Task<string?> RutaAsync(int idDocumento)
    {
        var v = (await new ProConta.Documentos.ServicioDocumentos(_bd, "").VersionesAsync(idDocumento)).FirstOrDefault();
        return v is null ? null : Completa(v.RutaCompleta);
    }

    /// <summary>Sin carpeta de documentos en la empresa, el gestor devuelve la ruta relativa: los productores guardan junto a la BD.</summary>
    private string Completa(string ruta) => Path.IsPathFullyQualified(ruta) ? ruta
        : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_bd.Ruta)) ?? Path.GetTempPath(), ruta);

    private static string? Recortar(string? texto, int largo) => texto is null ? null : texto.Length <= largo ? texto : texto[..largo];

    // ---------- correo ----------

    /// <summary>
    /// A quién se envía en cada tercero, con la regla de los envíos administrativos de la ficha: los emails activos marcados para ellos; si no hay
    /// ninguno marcado, el único activo; con varios sin marcar o ninguno, no se envía y se dice por qué.
    /// </summary>
    public Task<IReadOnlyDictionary<int, DestinoCertificados>> DestinosAsync(IEnumerable<int> idsTercero) => _bd.EjecutarAsync<IReadOnlyDictionary<int, DestinoCertificados>>(async s =>
    {
        var r = new Dictionary<int, DestinoCertificados>();
        foreach (var id in idsTercero.Distinct())
        {
            var datos = await s.ConsultarAsync("SELECT Valor, Activo, EnviosAdministrativos FROM DatosContacto WHERE IdTercero = ? AND Tipo = 'EMAIL'",
                f => (Valor: (f.Texto("Valor") ?? "").Trim(), Activo: !f.EsNulo("Activo") && f.Logico("Activo"), Marcado: !f.EsNulo("EnviosAdministrativos") && f.Logico("EnviosAdministrativos")), id);
            var activos = datos.Where(d => d.Activo && d.Valor.Length > 0).ToList();
            var marcados = activos.Where(d => d.Marcado).Select(d => d.Valor).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var distintos = activos.Select(d => d.Valor).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            r[id] = marcados.Count > 0 ? new DestinoCertificados(id, marcados, null)
                : distintos.Count == 1 ? new DestinoCertificados(id, distintos, null)
                : distintos.Count == 0 ? new DestinoCertificados(id, [], "Sin email en su ficha")
                : new DestinoCertificados(id, [], $"Tiene {distintos.Count} emails y ninguno marcado para envíos administrativos");
        }
        return r;
    });

    /// <summary>Asunto y texto propuestos cuando solo van certificados de empadronamiento.</summary>
    public static (string Asunto, string Texto) PlantillaEmpadronamiento(string sociedad) =>
        ($"Certificado de empadronamiento · {sociedad}",
            $"Buenos días:\n\nAdjuntamos el certificado de alquiler para el empadronamiento en la vivienda. Lo podéis presentar en el ayuntamiento junto con vuestra documentación.\n\nUn saludo,\n{sociedad}");

    /// <summary>Asunto y texto propuestos: los del 347 si todo lo elegido es del 347 (piden confirmar los importes); si no, los de los certificados.</summary>
    public static (string Asunto, string Texto) Plantilla(bool solo347, int ejercicio, string sociedad) => solo347
        ? ($"Operaciones con terceros {ejercicio} (modelo 347): confirmación de importes",
            $"Buenos días:\n\nAdjuntamos el importe de las operaciones del ejercicio {ejercicio} que declararemos en el modelo 347. Les agradecemos que lo contrasten con sus datos " +
            $"y nos confirmen que coincide, o nos indiquen su importe por trimestre.\n\nUn saludo,\n{sociedad}")
        : ($"Certificados del ejercicio {ejercicio} · {sociedad}",
            $"Buenos días:\n\nAdjuntamos la documentación del ejercicio {ejercicio} que le corresponde.\n\nUn saludo,\n{sociedad}");

    /// <summary>
    /// Prepara el correo de un tercero con sus documentos: genera antes los que no lo están (o están desactualizados) y adjunta el PDF vigente de
    /// cada uno. Si alguno va como borrador, el texto lo dice (<see cref="FraseBorrador"/>, tras el primer párrafo).
    /// </summary>
    public async Task<Resultado<CorreoCertificados>> PrepararCorreoAsync(ContextoSociedadEjercicio ctx, ListaCertificados lista, IReadOnlyList<FilaCertificado> filas,
        DestinoCertificados destino, string asunto, string texto, Func<string, byte[]> htmlAPdf, Actor actor, CancellationToken c = default)
    {
        var nombre = filas[0].Calculado.Nombre;
        if (!destino.TieneEmail)
            return Resultado<CorreoCertificados>.Fallo(new Error("Certificados.SinEmail", $"{nombre} no tiene a quién enviárselo.", nombre, destino.Motivo,
                "Añade o marca su email en la ficha del tercero (pestaña Contacto) y repite el envío."));
        var adjuntos = new List<AdjuntoCertificado>();
        var origenes = new List<(int, string)>();
        var borradores = false;
        foreach (var f in filas)
        {
            int idCert, idDoc;
            bool definitivo;
            if (f.YaNoSale) continue;
            if (!f.Generado || f.Estado == EstadoCertificado.Desactualizado)
            {
                var g = await GenerarAsync(ctx, lista, f, htmlAPdf, actor, c);
                if (!g.EsCorrecto) return Resultado<CorreoCertificados>.Fallo(g.Errores);
                (idCert, idDoc, definitivo) = (g.Valor.IdCertificadoTercero, g.Valor.IdDocumento, g.Valor.Definitivo);
            }
            else (idCert, idDoc, definitivo) = (f.IdCertificadoTercero!.Value, f.IdDocumento!.Value, f.Definitivo);
            var ruta = await RutaAsync(idDoc);
            if (ruta is null || !File.Exists(ruta))
                return Resultado<CorreoCertificados>.Fallo(new Error("Certificados.SinFichero", "No encuentro el PDF del documento.", $"{f.Calculado.Definicion.Documento} de {nombre}",
                    ruta is null ? "El documento no tiene ninguna versión guardada." : $"No está el fichero {ruta}.", "Vuelve a generarlo y repite el envío."));
            adjuntos.Add(new AdjuntoCertificado(Path.GetFileName(ruta), await File.ReadAllBytesAsync(ruta, c)));
            origenes.Add((idCert, $"{f.Calculado.Definicion.Documento} {ctx.Ejercicio} · {nombre}"));
            borradores |= !definitivo;
        }
        if (adjuntos.Count == 0)
            return Resultado<CorreoCertificados>.Fallo(new Error("Certificados.NadaQueEnviar", $"No hay nada que enviar a {nombre}.", nombre, "Sus documentos ya no salen en los modelos.",
                "Actualiza la lista y elige otros documentos."));
        var cuerpo = texto;
        if (borradores && !cuerpo.Contains(FraseBorrador, StringComparison.Ordinal))
        {
            var corte = cuerpo.IndexOf("\n\n", cuerpo.IndexOf("\n\n", StringComparison.Ordinal) is var i and >= 0 ? i + 2 : 0, StringComparison.Ordinal);
            cuerpo = corte >= 0 ? cuerpo[..corte] + " " + FraseBorrador + cuerpo[corte..] : cuerpo + "\n\n" + FraseBorrador;
        }
        return Resultado<CorreoCertificados>.Correcto(new CorreoCertificados(destino.IdTercero, nombre, destino.Para, asunto, cuerpo, adjuntos, origenes, borradores));
    }

    /// <summary>Anota los envíos que el servidor ha aceptado después (los que se quedaron en la cola) de los documentos generados y sin enviar del ejercicio.</summary>
    public async Task<int> RegistrarPendientesAsync(ContextoSociedadEjercicio ctx, CancellationToken c = default)
    {
        var ids = await _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdCertificadoTercero FROM CertificadosTerceros WHERE IdSociedadEjercicio = ? AND FechaEnvio Is Null AND IdDocumento Is Not Null",
            f => f.Entero("IdCertificadoTercero"), ctx.IdSociedadEjercicio), c);
        return ids.Count == 0 ? 0 : await RegistrarEnviosAsync(ids, c);
    }

    /// <summary>
    /// Anota el envío de los documentos cuyo correo ya ha aceptado el servidor (estado Aceptado o AceptadoEnParte, desde que se generaron): la fecha,
    /// el mensaje y a quién. Devuelve cuántos ha anotado.
    /// </summary>
    public Task<int> RegistrarEnviosAsync(IEnumerable<int> idsCertificado, CancellationToken c = default) => _bd.EjecutarAsync(async s =>
    {
        var n = 0;
        foreach (var id in idsCertificado.Distinct())
        {
            var generado = await s.EscalarAsync("SELECT FechaGeneracion FROM CertificadosTerceros WHERE IdCertificadoTercero = ?", id);
            if (generado is not DateTime desde) continue;
            // Los mensajes de este documento: el suyo propio o, con varios documentos en un correo, por sus orígenes.
            var candidatos = (await s.ConsultarAsync("SELECT IdMensajeCorreo FROM MensajesCorreo WHERE TipoOrigen = ? AND IdOrigen = ?", f => f.Entero("IdMensajeCorreo"), OrigenCorreo, id))
                .Concat(await s.ConsultarAsync("SELECT IdMensajeCorreo FROM OrigenesMensajeCorreo WHERE TipoOrigen = ? AND IdOrigen = ?", f => f.Entero("IdMensajeCorreo"), OrigenCorreo, id))
                .Distinct().OrderDescending().ToList();
            (int Id, DateTime Fecha) m = default;
            foreach (var idMensaje in candidatos)
            {
                var x = await s.ConsultarPrimeroAsync("SELECT Estado, FechaCreacion FROM MensajesCorreo WHERE IdMensajeCorreo = ?",
                    f => (Estado: (f.Texto("Estado") ?? "").Trim(), Fecha: f.Fecha("FechaCreacion")), idMensaje);
                if (x.Estado is "Aceptado" or "AceptadoEnParte" && x.Fecha >= desde.AddSeconds(-1)) { m = (idMensaje, x.Fecha); break; }
            }
            if (m.Id == 0) continue;
            var para = await s.ConsultarAsync("SELECT Direccion FROM DestinatariosMensajeCorreo WHERE IdMensajeCorreo = ?", f => (f.Texto("Direccion") ?? "").Trim(), m.Id);
            n += await s.EjecutarAsync("UPDATE CertificadosTerceros SET FechaEnvio = ?, IdMensajeCorreo = ?, EnviadoA = ? WHERE IdCertificadoTercero = ?",
                m.Fecha, m.Id, Recortar(string.Join(", ", para), 255), id);
        }
        return n;
    }, c);
}
