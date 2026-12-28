using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Informes;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Contratos;

/// <summary>Activo que se puede elegir para un contrato del tipo.</summary>
public sealed record ActivoElegible(int Id, string Nombre, string? Direccion)
{
    public string Rotulo => string.IsNullOrWhiteSpace(Direccion) ? Nombre : $"{Nombre} · {Direccion}";
    public override string ToString() => Rotulo;
}

/// <summary>Tercero que se puede añadir como arrendatario, avalista o representante.</summary>
public sealed record TerceroElegible(int Id, string Nombre, string? Nif, bool EsEmpresa, bool EsCliente)
{
    public string Rotulo => string.IsNullOrWhiteSpace(Nif) ? Nombre : $"{Nombre} · {Nif}";
    public override string ToString() => Rotulo;
}

/// <summary>Forma de pago de la tabla FormasPago, con su clase para las cláusulas.</summary>
public sealed record FormaPagoContrato(byte Id, string Descripcion, bool Sepa)
{
    public string Clase => Sepa ? ClasesFormaPago.Recibo : ClasesFormaPago.Transferencia;
    public override string ToString() => Descripcion;
}

/// <summary>Resultado de guardar: el contrato como ha quedado y, si se ha intentado crear la programada, qué ha pasado.</summary>
public sealed record ContratoGuardado(ContratoAlquiler Contrato, string? AvisoProgramada);

/// <summary>Documento generado: los ficheros (PDF y/o Word) guardados en el gestor documental.</summary>
public sealed record ContratoGenerado(IReadOnlyList<string> Rutas, bool Borrador, int Faltan);

/// <summary>
/// Contratos de alquiler (facturacion/contratos): alta y edición, documento (PDF y Word, al gestor documental, con el texto exacto guardado en el
/// contrato) y la factura programada mensual que nace con el contrato.
/// </summary>
public sealed partial class ServicioContratos
{
    private readonly IBaseDatos _bd;
    private readonly ServicioProgramadas _programadas;
    private readonly IAutorizadorAcciones _autorizador;
    private readonly IReloj _reloj;

    public ServicioContratos(IBaseDatos bd, ServicioProgramadas programadas, IAutorizadorAcciones? autorizador = null, IReloj? reloj = null)
    {
        _bd = bd;
        _programadas = programadas;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
        _reloj = reloj ?? RelojSistema.Instancia;
    }

    /// <summary>Convierte el HTML del contrato en PDF (en la aplicación, el motor de WebView2; en las pruebas, uno simulado).</summary>
    public Func<string, byte[]>? HtmlAPdf { get; set; }

    public Task<BibliotecaContratos> BibliotecaAsync() => _bd.EjecutarAsync(RepositorioContratos.BibliotecaAsync);

    public Task<IReadOnlyList<ResumenContrato>> ListarAsync(string idSociedad) => _bd.EjecutarAsync(s => RepositorioContratos.ListarAsync(s, idSociedad));

    public Task<ContratoAlquiler?> CargarAsync(int id) => _bd.EjecutarAsync(s => RepositorioContratos.CargarAsync(s, id));

    public Task<IReadOnlyList<FormaPagoContrato>> FormasPagoAsync() => _bd.EjecutarAsync(async s => (IReadOnlyList<FormaPagoContrato>)(await s.ConsultarAsync(
        "SELECT Id, Descripcion, SEPA FROM FormasPago ORDER BY Descripcion", f => new FormaPagoContrato((byte)f.Entero("Id"), (f.Texto("Descripcion") ?? "").Trim(), f.Logico("SEPA"))))
        .DistinctBy(x => x.Id).ToList());

    /// <summary>La forma de pago por defecto de una clase: la primera SEPA que se llame «Recibo…» para recibo; la primera «Transferencia…» para transferencia.</summary>
    public static byte? FormaPorDefecto(IReadOnlyList<FormaPagoContrato> formas, string clase)
    {
        var sepa = clase == ClasesFormaPago.Recibo;
        var candidatas = formas.Where(f => f.Sepa == sepa).ToList();
        var palabra = sepa ? "recibo" : "transf";
        return (candidatas.FirstOrDefault(f => f.Descripcion.Contains(palabra, StringComparison.OrdinalIgnoreCase)) ?? candidatas.FirstOrDefault())?.Id;
    }

    /// <summary>Activos de la sociedad (propios y en uso) de los tipos de activo del tipo de contrato; el del contrato aunque ya no lo sea.</summary>
    public Task<IReadOnlyList<ActivoElegible>> ActivosAsync(string idSociedad, TipoContrato tipo, int? incluir = null) => _bd.EjecutarAsync<IReadOnlyList<ActivoElegible>>(async s =>
    {
        var filas = await s.ConsultarAsync(
            "SELECT a.IdActivo, a.Nombre, a.FechaBaja, a.EsAjeno, t.Codigo, i.TipoVia, i.NombreVia, i.NumeroCasa, i.Bloque, i.Portal, i.Escalera, i.Planta, i.Puerta, i.Complemento " +
            "FROM (Activos AS a INNER JOIN TiposActivo AS t ON a.IdTipoActivo = t.IdTipoActivo) LEFT JOIN ActivosInmuebles AS i ON a.IdActivo = i.IdActivo " +
            "WHERE a.IdSociedad = ? ORDER BY a.Nombre",
            f => (Id: f.Entero("IdActivo"), Nombre: (f.Texto("Nombre") ?? "").Trim(), Uso: f.FechaNula("FechaBaja") is null && !f.Logico("EsAjeno"),
                Tipo: (f.Texto("Codigo") ?? "").Trim(), Dir: Direccion(f)), idSociedad);
        return filas.Where(x => x.Id == incluir || (x.Uso && (tipo.TiposActivo.Count == 0 || tipo.TiposActivo.Contains(x.Tipo, StringComparer.OrdinalIgnoreCase))))
            .Select(x => new ActivoElegible(x.Id, x.Nombre, x.Dir)).ToList();
    });

    /// <summary>Terceros activos, con si son empresa y si tienen el rol de cliente.</summary>
    public Task<IReadOnlyList<TerceroElegible>> TercerosAsync() => _bd.EjecutarAsync<IReadOnlyList<TerceroElegible>>(async s =>
    {
        var clientes = (await s.ConsultarAsync("SELECT DISTINCT IdTercero FROM Clientes", f => f.Entero("IdTercero"))).ToHashSet();
        return (await s.ConsultarAsync("SELECT IdTercero, Nombre, NIF, TipoPersona FROM Terceros WHERE Activo = True ORDER BY Nombre",
            f => new TerceroElegible(f.Entero("IdTercero"), (f.Texto("Nombre") ?? "").Trim(), f.Texto("NIF")?.Trim(), EsEmpresa(f.Texto("TipoPersona")), false)))
            .Select(t => t with { EsCliente = clientes.Contains(t.Id) }).ToList();
    });

    /// <summary>Personas relacionadas con la empresa como administrador o representante, vigentes, para proponer quién firma por ella.</summary>
    public Task<IReadOnlyList<int>> RepresentantesAsync(int idEmpresa) => _bd.EjecutarAsync<IReadOnlyList<int>>(async s => (await s.ConsultarAsync(
        "SELECT c.IdTercero FROM RelacionesContactos AS r INNER JOIN Contactos AS c ON r.IdContacto = c.IdContacto " +
        "WHERE r.IdTerceroOrganizacion = ? AND r.FechaFin IS NULL AND (r.TipoRelacion = 'Representante' OR r.TipoRelacion = 'Administrador')",
        f => f.Entero("IdTercero"), idEmpresa)).Distinct().ToList());

    /// <summary>
    /// Contrato nuevo del tipo, sin guardar: los valores por defecto del tipo, la firma hoy en la población fiscal de la sociedad y el inicio el día 1
    /// del mes siguiente.
    /// </summary>
    public async Task<ContratoAlquiler> NuevoAsync(string idSociedad, TipoContrato tipo)
    {
        var formas = await FormasPagoAsync();
        var hoy = _reloj.Ahora.Date;
        var lugar = await _bd.EjecutarAsync(s => s.EscalarAsync("SELECT PoblacionFiscal FROM Sociedades WHERE IdSociedad = ?", idSociedad)) as string;
        var c = new ContratoAlquiler { IdSociedad = idSociedad, FechaFirma = hoy, FechaInicio = new DateTime(hoy.Year, hoy.Month, 1).AddMonths(1), LugarFirma = lugar?.Trim() };
        c.AplicarTipo(tipo, FormaPorDefecto(formas, tipo.ClaseFormaPago));
        return c;
    }

    // ---------- datos para el documento ----------

    /// <summary>Todo lo que el documento toma de la sociedad, del activo y de los terceros.</summary>
    public Task<DatosContrato> DatosAsync(ContratoAlquiler c, TipoContrato tipo, int idSociedadEjercicio) => _bd.EjecutarAsync(async s =>
    {
        var soc = await s.ConsultarPrimeroAsync(
            "SELECT Nombre, CIF, DireccionFiscal, CodigoPostalFiscal, PoblacionFiscal, ProvinciaFiscal, Telefono, IbanDomiciliacion FROM Sociedades WHERE IdSociedad = ?",
            f => (Nombre: (f.Texto("Nombre") ?? "").Trim(), Nif: f.Texto("CIF")?.Trim(), Dom: Domicilio(f.Texto("DireccionFiscal"), f.Texto("CodigoPostalFiscal"), f.Texto("PoblacionFiscal"), f.Texto("ProvinciaFiscal")),
                Tel: f.Texto("Telefono")?.Trim(), Iban: FormatoIban(f.Texto("IbanDomiciliacion"))), c.IdSociedad);
        var email = await s.EscalarAsync("SELECT TOP 1 Direccion FROM CuentasCorreo WHERE IdSociedadEjercicio = ? AND Activa = True ORDER BY IdCuentaCorreo", idSociedadEjercicio) as string;
        var firmante = await s.ConsultarPrimeroAsync(
            "SELECT t.IdTercero, t.Nombre, t.NIF FROM (EmpleadosSociedad AS es INNER JOIN Empleados AS em ON es.IdEmpleado = em.IdEmpleado) " +
            "INNER JOIN Terceros AS t ON em.IdTercero = t.IdTercero WHERE es.IdSociedad = ? AND es.Activo = True AND es.Administrador = True ORDER BY t.Nombre",
            f => new PersonaFirma(f.Entero("IdTercero"), (f.Texto("Nombre") ?? "").Trim(), f.Texto("NIF")?.Trim()), c.IdSociedad);
        var sociedad = new SociedadContrato(soc.Nombre ?? c.IdSociedad, soc.Nif, soc.Dom, soc.Tel, email?.Trim(), soc.Iban, firmante);

        ActivoContrato? activo = null;
        if (c.IdActivo is int ida)
            activo = await s.ConsultarPrimeroAsync(
                "SELECT a.IdActivo AS IdDelActivo, a.Nombre AS NombreDelActivo, i.* FROM Activos AS a LEFT JOIN ActivosInmuebles AS i ON a.IdActivo = i.IdActivo WHERE a.IdActivo = ?",
                f =>
                {
                    var municipio = Limpio(f.Texto("Municipio")) ?? Limpio(f.Texto("Localidad"));
                    var poblacion = municipio is null ? null : string.Join(" ", new[] { Limpio(f.Texto("CodigoPostal")), municipio }.Where(x => x is not null));
                    return new ActivoContrato(f.Entero("IdDelActivo"), (f.Texto("NombreDelActivo") ?? "").Trim(), Direccion(f), poblacion, municipio, Limpio(f.Texto("ReferenciaCatastral")),
                        f.DecimalNulo("SuperficieUtil"), f.DecimalNulo("SuperficieConstruida"), Limpio(f.Texto("CedulaHabitabilidad")), Limpio(f.Texto("CertificadoEnergetico")),
                        Limpio(f.Texto("LetraConsumo")), Limpio(f.Texto("LetraEmisiones")));
                }, ida);

        var ids = c.Personas.SelectMany(p => new[] { (int?)p.IdTercero, p.IdTerceroRepresentante }).OfType<int>().Distinct().ToList();
        var terceros = new Dictionary<int, TerceroContrato>();
        foreach (var id in ids)
        {
            var t = await s.ConsultarPrimeroAsync(
                "SELECT IdTercero, Nombre, NIF, TipoPersona, Direccion, CodigoPostal, Poblacion, Provincia, Telefono, Email FROM Terceros WHERE IdTercero = ?",
                f => new TerceroContrato(f.Entero("IdTercero"), (f.Texto("Nombre") ?? "").Trim(), Limpio(f.Texto("NIF")), EsEmpresa(f.Texto("TipoPersona")),
                    Domicilio(f.Texto("Direccion"), f.Texto("CodigoPostal"), f.Texto("Poblacion"), f.Texto("Provincia")), Limpio(f.Texto("Telefono")), Limpio(f.Texto("Email")), null), id);
            if (t is null) continue;
            var iban = await s.EscalarAsync("SELECT TOP 1 IBAN FROM Clientes WHERE IdTercero = ? AND IBAN IS NOT NULL ORDER BY Activo, IdCliente", id) as string;
            var correo = t.Email ?? await s.EscalarAsync("SELECT TOP 1 Valor FROM DatosContacto WHERE IdTercero = ? AND Tipo = 'EMAIL' AND Activo = True ORDER BY EnvioFacturas, IdDatoContacto", id) as string;
            var tel = t.Telefono ?? await s.EscalarAsync("SELECT TOP 1 Valor FROM DatosContacto WHERE IdTercero = ? AND Tipo = 'TELEFONO' AND Activo = True ORDER BY IdDatoContacto", id) as string;
            var telefonos = (await s.ConsultarAsync("SELECT Valor, Etiqueta FROM DatosContacto WHERE IdTercero = ? AND Tipo = 'TELEFONO' AND Activo = True ORDER BY IdDatoContacto",
                f => (Valor: f.Texto("Valor"), Etiqueta: f.Texto("Etiqueta")), id)).ToList();
            terceros[id] = t with { Iban = FormatoIban(iban), Email = Limpio(correo), Telefono = Limpio(tel), Movil = Movil(t.Telefono, telefonos) };
        }

        string? clase = null;
        if (c.FormaDePago is byte fp)
            clase = await s.EscalarAsync("SELECT SEPA FROM FormasPago WHERE Id = ?", fp) is bool sepa ? (sepa ? ClasesFormaPago.Recibo : ClasesFormaPago.Transferencia) : null;
        // En un acuerdo de baja, el contrato que termina: sus fechas salen en «Exponen».
        var origen = c.Baja is { IdContratoOrigen: > 0 } baja ? await RepositorioContratos.CargarAsync(s, baja.IdContratoOrigen) : null;
        return new DatosContrato(tipo, sociedad, activo, terceros, clase, origen);
    });

    /// <summary>Compone el documento con los datos actuales (vista previa y generación).</summary>
    public async Task<(DocumentoContrato Documento, DatosContrato Datos)> ComponerAsync(ContratoAlquiler c, BibliotecaContratos biblioteca, int idSociedadEjercicio)
    {
        var tipo = biblioteca.Tipo(c.IdTipoContrato) ?? throw new InvalidOperationException("El tipo de contrato ya no existe.");
        var datos = await DatosAsync(c, tipo, idSociedadEjercicio);
        return (ComposicionContrato.Componer(c, biblioteca, datos), datos);
    }

    // ---------- guardar ----------

    /// <summary>Lo que impide guardar el contrato (lo que solo falta para el documento no lo impide: sale en «Faltan»).</summary>
    public static IReadOnlyList<Error> Validar(ContratoAlquiler c)
    {
        var r = new List<Error>();
        Error E(string codigo, string mensaje, string accion) => new(codigo, mensaje, c.Rotulo, null, accion);
        if (c.IdTipoContrato == 0) r.Add(E("Contratos.SinTipo", "Falta el tipo de contrato.", "Elige «Alquiler de vivienda» o «Alquiler de local» arriba a la derecha."));
        if (c.Renta is decimal rr && rr < 0) r.Add(E("Contratos.RentaNegativa", $"La renta mensual no puede ser negativa ({TextosContrato.Cifra(rr)} €).", "Escribe la renta en positivo."));
        if (c.DuracionAnios is int d && d is < 1 or > 50) r.Add(E("Contratos.Duracion", $"La duración tiene que ir de 1 a 50 años y es {d}.", "Corrige la duración en Datos › Fechas y duración."));
        foreach (var (v, n) in new[] { (c.MesesObligado, "Obligado cumplimiento (meses)"), (c.DiasPreaviso, "Preaviso de renuncia (días)"), (c.DiasAvisoNoProrroga, "Aviso de no prórroga (días)"), (c.Ocupantes, "Número máximo de ocupantes") })
            if (v is int x && (x < 0 || x > 999)) r.Add(E("Contratos.Valor", $"«{n}» tiene que ir de 0 a 999 y es {x}.", "Corrige el valor en la pestaña Datos."));
        if (c.FianzaMensualidades is < 0 or > 12 || c.GarantiaMensualidades is < 0 or > 12)
            r.Add(E("Contratos.Mensualidades", "La fianza y la garantía van de 0 a 12 mensualidades.", "Corrige las mensualidades en Datos › Fianza y garantías."));
        if (c.PorcentajeIva is < 0 or > 100 || c.PorcentajeRetencion is < 0 or > 100)
            r.Add(E("Contratos.Porcentaje", "El IVA y la retención son porcentajes de 0 a 100.", "Corrige el porcentaje en Datos › Renta y pago."));
        var repetidos = c.Personas.GroupBy(p => p.IdTercero).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (repetidos.Count > 0) r.Add(E("Contratos.PersonaRepetida", "Un mismo tercero aparece dos veces en el contrato (como arrendatario y avalista, o repetido).", "Quita el repetido de Arrendatarios o de Avalistas."));
        if (c.LugarFirma?.Trim().Length > 100) r.Add(E("Contratos.Largo", "El lugar de firma no puede pasar de 100 caracteres.", "Acórtalo."));
        if (c.Actividad?.Trim().Length > 200) r.Add(E("Contratos.Largo", "La actividad no puede pasar de 200 caracteres.", "Acórtala."));
        if (c.Juzgado?.Trim().Length > 100) r.Add(E("Contratos.Largo", "Los juzgados no pueden pasar de 100 caracteres.", "Acórtalo."));
        if (c.Baja is { } baja) r.AddRange(ValidarBaja(c, baja));
        return r;
    }

    /// <summary>
    /// Guarda el contrato (alta o modificación, con concurrencia optimista). La primera vez que se guarda con «Crear la factura programada»
    /// marcado y sin programada, la crea (mensual, día 1, desde el inicio) y la enlaza; nunca crea una segunda.
    /// </summary>
    public async Task<Resultado<ContratoGuardado>> GuardarAsync(ContratoAlquiler contrato, Actor actor, ContextoSociedadEjercicio contexto)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<ContratoGuardado>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para editar contratos.", contrato.Rotulo,
                "Los contratos se editan con el permiso de editar facturas.", "Pídeselo a quien administra los permisos (Configuración › Grupos y permisos)."));
        var errores = Validar(contrato);
        if (errores.Count > 0) return Resultado<ContratoGuardado>.Fallo(errores);
        var c = contrato.Clonar();
        if (c.Baja is not null && await ImpideGuardarBajaAsync(c) is { } impide) return Resultado<ContratoGuardado>.Fallo(impide);
        try
        {
            var ahora = _reloj.Ahora;
            await _bd.EnTransaccionAsync(async s =>
            {
                if (c.EsNuevo) await RepositorioContratos.InsertarAsync(s, c, ahora, actor.Nombre);
                else await RepositorioContratos.ActualizarAsync(s, c, ahora, actor.Nombre);
                return 0;
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<ContratoGuardado>.Fallo(ex is ConflictoConcurrenciaException
                ? new Error("Contratos.Conflicto", "No he guardado el contrato porque otra persona lo ha cambiado mientras lo editabas.", c.Rotulo,
                    "La versión del contrato ya no es la que leíste al abrirlo.", "Cierra la ficha sin guardar, vuelve a abrir el contrato y repite tus cambios.")
                : ex.Error);
        }

        string? aviso = null;
        if (c.CrearProgramada && !c.EsBaja && c.IdFacturaProgramada is null) aviso = await CrearProgramadaAsync(c, actor, contexto);
        var guardado = await CargarAsync(c.Id) ?? c;
        return Resultado<ContratoGuardado>.Correcto(new ContratoGuardado(guardado, aviso));
    }

    /// <summary>
    /// Crea la programada del contrato y la enlaza. Si no se puede dejar activa (el arrendatario no es cliente, falta la renta…) se guarda pausada
    /// y el aviso dice qué completar en ella. Devuelve el texto para el operador.
    /// </summary>
    internal async Task<string?> CrearProgramadaAsync(ContratoAlquiler c, Actor actor, ContextoSociedadEjercicio contexto)
    {
        // Si otra pantalla ya la creó (dos guardados seguidos), no se crea otra.
        var actual = await _bd.EjecutarAsync(s => s.EscalarAsync("SELECT IdFacturaProgramada FROM ContratosAlquiler WHERE IdContratoAlquiler = ?", c.Id));
        if (actual is int ya) { c.IdFacturaProgramada = ya; return null; }

        var nueva = await _programadas.NuevaAsync(contexto);
        if (!nueva.EsCorrecto) return "No he podido crear la factura programada: " + nueva.Error!.TextoOperador();
        var p = nueva.Valor;
        var biblioteca = await BibliotecaAsync();
        var tipo = biblioteca.Tipo(c.IdTipoContrato);
        var arrendatario = c.Arrendatarios.FirstOrDefault();
        var idCliente = arrendatario is null ? null
            : await _bd.EjecutarAsync(s => s.EscalarAsync("SELECT MIN(IdCliente) FROM Clientes WHERE IdTercero = ?", arrendatario.IdTercero)) is int ic ? ic : (int?)null;
        var activos = await ReglasActivoLinea.ListarAsync(_bd, contexto);
        var activo = activos.FirstOrDefault(a => a.IdActivo == c.IdActivo);

        var f = p.Plantilla;
        f.IdCliente = idCliente;
        f.FormaDePago = c.FormaDePago ?? f.FormaDePago;
        f.TipoRetencion = c.ConIva ? c.PorcentajeRetencion : 0m;
        f.Descripcion = $"Alquiler de {tipo?.ElInmueble ?? "el inmueble"} {activo?.Nombre ?? ""} del {MarcadoresPeriodo.Inicio} al {MarcadoresPeriodo.Fin}".Replace("de el ", "del ").Replace("  ", " ");
        // Primera cuota (propietario 2026-12-10 10:12): si el contrato no empieza el día 1, la programada nace con la primera cuota prorrateada y su
        // periodo (del inicio al fin de ese mes), se genera esa primera factura en borrador y la programada pasa a la renta mensual normal, con la
        // próxima emisión el día 1 del mes siguiente. Si empieza el día 1, la programada nace ya con la renta normal y su primera factura (la del mes
        // de inicio) también se genera en borrador: así todo contrato nuevo deja su primera factura preparada y la programada sigue con el mes siguiente.
        var prorrata = c.PrimeraCuotaProrrateada && c.PrimeraCuota is not null;
        var linea = new LineaFacturaVenta
        {
            Nombre = "Alquiler",
            Descripcion = prorrata ? DescripcionPrimeraCuota(c) : $"Renta mensual ({c.Rotulo})",
            Cantidad = 1m,
            PrecioUnitario = (prorrata ? c.PrimeraCuota : c.Renta) ?? 0m,
            TipoIva = c.ConIva ? c.PorcentajeIva : 0m,
            CausaExencion = c.ConIva ? null : "E1",
            CalificacionOperacion = "S1",
            RevisaIndice = !string.IsNullOrEmpty(c.Indice),
        };
        ReglasActivoLinea.Elegir(linea, activo);
        f.AnadirLinea(linea);
        p.Periodicidad = Periodicidad.Mensual;
        p.FechaInicio = c.FechaInicio?.Date;
        p.IndiceRevision = string.IsNullOrEmpty(c.Indice) ? null : c.Indice;
        p.FechaProximaRevision = c.FechaPrimeraRevision;
        if (prorrata)
        {
            // Sin día de emisión, la primera emisión es la propia fecha de inicio, y su periodo, del inicio al fin de mes.
            p.DiaEmision = null;
            f.FechaInicioValidez = c.FechaInicio!.Value.Date;
            f.FechaFinValidez = c.FinPrimeraCuota;
        }
        else
        {
            p.DiaEmision = 1;
            ServicioProgramadas.ProponerPeriodo(p);
        }
        p.Activa = true;

        var anotacion = $"Creada desde el contrato {c.Rotulo}";
        var r = await _programadas.GuardarAsync(p, actor, anotacion);
        string aviso;
        var activa = r.Guardada;
        if (activa) aviso = $"He creado la factura programada {r.Programada!.Rotulo}: mensual, el día 1.";
        else
        {
            var motivos = r.Incidencias.Select(i => i.Mensaje).Distinct().ToList();
            p.Activa = false;
            r = await _programadas.GuardarAsync(p, actor, anotacion);
            if (!r.Guardada)
                return "No he podido crear la factura programada: " + string.Join(" ", r.Incidencias.Select(i => i.Mensaje).Distinct()) +
                       " El contrato sí está guardado; vuelve a guardarlo cuando lo hayas corregido y la crearé entonces.";
            aviso = $"He creado la factura programada {r.Programada!.Rotulo}, pero pausada, porque no se puede activar todavía: {string.Join(" ", motivos)} " +
                    "Complétala en Facturación › Facturas programadas y reanúdala.";
        }
        var idp = r.Programada!.IdFacturaProgramada;
        await _bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ContratosAlquiler SET IdFacturaProgramada = ? WHERE IdContratoAlquiler = ? AND IdFacturaProgramada IS NULL", idp, c.Id));
        c.IdFacturaProgramada = idp;

        // Primera factura en borrador (solo si la programada está activa: una pausada no genera).
        string? generada = null;
        string? problema = activa ? null : "la programada está pausada";
        if (activa)
        {
            var lote = await _programadas.GenerarAsync(contexto, c.FechaInicio!.Value.Date, [idp], actor);
            if (!lote.EsCorrecto) problema = string.Join(" ", lote.Errores.Select(e => e.Mensaje));
            else if (lote.Valor.Facturas.FirstOrDefault() is { } fg) generada = fg.Rotulo;
            else problema = string.Join(" ", lote.Valor.Incidencias);
        }
        if (generada is not null)
            aviso += $" He generado en borrador su primera factura ({generada}{(prorrata ? $", primera cuota de {TextosContrato.Cifra(c.PrimeraCuota!.Value)} € por {c.DiasPrimeraCuota} días" : "")}).";

        if (prorrata)
        {
            // La programada pasa a la renta normal. Con la primera factura hecha, sigue el mes siguiente (inicio en el día 1 del mes de inicio, ya
            // con un vencimiento generado); sin ella, empieza directamente el día 1 del mes siguiente y la primera cuota queda por hacer a mano.
            var q = (await _programadas.ObtenerAsync(idp))!;
            var mes = new DateTime(c.FechaInicio!.Value.Year, c.FechaInicio.Value.Month, 1);
            q.FechaInicio = generada is not null ? mes : mes.AddMonths(1);
            q.DiaEmision = 1;
            foreach (var l in q.Plantilla.Lineas.Where(l => l.Descripcion == DescripcionPrimeraCuota(c)))
            {
                l.PrecioUnitario = c.Renta ?? 0m;
                l.Descripcion = $"Renta mensual ({c.Rotulo})";
            }
            ServicioProgramadas.ProponerPeriodo(q);
            var normal = await _programadas.GuardarAsync(q, actor, "Pasa a la renta mensual normal después de la primera cuota");
            if (!normal.Guardada)
                aviso += " No he podido pasar la programada a la renta mensual normal: " + string.Join(" ", normal.Incidencias.Select(i => i.Mensaje).Distinct()) +
                         " Cámbiala a mano en Facturación › Facturas programadas.";
            else aviso += $" Las cuotas siguientes, de {TextosContrato.Cifra(c.Renta ?? 0m)} €, se emiten desde el 01/{mes.AddMonths(1):MM/yyyy}.";
            if (generada is null)
                aviso += $" La primera cuota ({TextosContrato.Cifra(c.PrimeraCuota!.Value)} €, del {c.FechaInicio:dd/MM/yyyy} al {c.FinPrimeraCuota:dd/MM/yyyy}) no se ha generado " +
                         $"porque {problema}: hazla a mano en Ventas › Facturas.";
        }
        else if (generada is null && activa)
            aviso += $" No he podido generar su primera factura ({problema}); se generará con las demás en Facturas programadas.";
        return aviso;
    }

    /// <summary>Texto de la línea de la primera cuota: «Primera cuota: 19 de 31 días (C-0001)».</summary>
    private static string DescripcionPrimeraCuota(ContratoAlquiler c) =>
        $"Primera cuota: {c.DiasPrimeraCuota} de {DateTime.DaysInMonth(c.FechaInicio!.Value.Year, c.FechaInicio.Value.Month)} días ({c.Rotulo})";

    /// <summary>Elimina el contrato. Su factura programada, sus documentos y sus tareas (ya sin vínculo) se quedan: se eliminan desde sus pantallas.</summary>
    public async Task<Resultado> EliminarAsync(int id, int versionLeida)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para eliminar contratos.", ContratoAlquiler.RotuloDe(id), null,
                "Pídeselo a quien administra los permisos."));
        if (await ImpideEliminarAsync(id) is { } impide) return Resultado.Fallo(impide);
        try
        {
            await _bd.EnTransaccionAsync(async s =>
            {
                await s.EjecutarAsync("UPDATE Tareas SET IdContratoAlquiler = NULL, Version = Version + 1 WHERE IdContratoAlquiler = ?", id);
                await s.EjecutarAsync("DELETE FROM ContratosAlquilerPersonas WHERE IdContratoAlquiler = ?", id);
                await s.EjecutarAsync("DELETE FROM ContratosAlquilerClausulas WHERE IdContratoAlquiler = ?", id);
                await s.EjecutarAsync("DELETE FROM ContratosAlquilerClausulasPropias WHERE IdContratoAlquiler = ?", id);
                await s.ActualizarConVersionAsync("DELETE FROM ContratosAlquiler WHERE IdContratoAlquiler = ? AND Version = ?", ContratoAlquiler.RotuloDe(id), id, versionLeida);
                return 0;
            });
            return Resultado.Correcto();
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado.Fallo(ex.Error);
        }
    }

    // ---------- documento ----------

    /// <summary>
    /// Genera el documento del contrato guardado con los datos actuales: PDF, Word o los dos, al gestor documental (vinculados al contrato, a los
    /// arrendatarios, a los avalistas y al activo). El contrato guarda el texto exacto generado. Con datos pendientes sale con la marca «BORRADOR».
    /// </summary>
    public async Task<Resultado<ContratoGenerado>> GenerarAsync(int id, FormatoContrato formato, Actor actor, ContextoSociedadEjercicio contexto)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<ContratoGenerado>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para generar contratos.", ContratoAlquiler.RotuloDe(id), null,
                "Pídeselo a quien administra los permisos."));
        var c = await CargarAsync(id);
        if (c is null) return Resultado<ContratoGenerado>.Fallo(new Error("Contratos.NoExiste", "El contrato ya no existe.", ContratoAlquiler.RotuloDe(id), "Otro operador lo ha eliminado.", "Actualiza el listado."));
        var biblioteca = await BibliotecaAsync();
        var (doc, datos) = await ComponerAsync(c, biblioteca, contexto.IdSociedadEjercicio);

        var conPdf = formato is FormatoContrato.Pdf or FormatoContrato.PdfYWord;
        var conWord = formato is FormatoContrato.Word or FormatoContrato.PdfYWord;
        if (conPdf && HtmlAPdf is null)
            return Resultado<ContratoGenerado>.Fallo(new Error("Contratos.SinMotorPdf", "No puedo generar el PDF en este equipo.", c.Rotulo, "Falta el motor de PDF.", "Genera el contrato en Word."));

        var nombreBase = NombreFichero(c, datos);
        var titulo = $"{(c.Baja is { } b ? $"Baja del contrato {ContratoAlquiler.RotuloDe(b.IdContratoOrigen)}" : $"Contrato {c.Rotulo}")} · {string.Join(", ", c.Arrendatarios.Select(p => datos.Tercero(p.IdTercero)?.Nombre).OfType<string>())}".TrimEnd(' ', '·');
        var vinculos = new List<ProConta.Documentos.Vinculo> { new(ProConta.Documentos.TiposEntidad.Contrato, c.Id, null, titulo) };
        // El acuerdo de baja también se ve desde el contrato que termina.
        if (c.Baja is { } deBaja) vinculos.Add(new(ProConta.Documentos.TiposEntidad.Contrato, deBaja.IdContratoOrigen, null, titulo));
        foreach (var p in c.Personas)
            if (datos.Tercero(p.IdTercero) is { } t) vinculos.Add(new(ProConta.Documentos.TiposEntidad.Tercero, t.Id, null, t.Nombre));
        if (datos.Activo is { } a) vinculos.Add(new(ProConta.Documentos.TiposEntidad.Activo, a.Id, null, a.Nombre));

        var rutas = new List<string>();
        int? idDocumento = null;
        try
        {
            var documentos = new ProConta.Documentos.ServicioDocumentos(_bd, actor.Nombre, _reloj);
            var ficheros = new List<(string Extension, Func<byte[]> Generar)>();
            if (conPdf) ficheros.Add(("pdf", () => HtmlAPdf!(SalidaContrato.Html(doc))));
            if (conWord) ficheros.Add(("docx", () => SalidaContrato.Word(doc)));
            foreach (var (ext, generar) in ficheros)
            {
                var bytes = await Task.Run(generar);
                var g = await documentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(
                    c.IdSociedad, "CONTRATO", titulo, "Contratos", $"{nombreBase}.{ext}", c.FechaFirma?.Date ?? _reloj.Ahora.Date, (c.FechaFirma ?? _reloj.Ahora).Year,
                    "CONTRATO", vinculos, Motivo: doc.EsBorrador ? "Generado como borrador (faltan datos)" : c.EsBaja ? "Acuerdo de baja generado" : "Contrato generado", VersionSiMismoNombre: true), bytes);
                if (!g.EsCorrecto) return Resultado<ContratoGenerado>.Fallo(g.Errores);
                rutas.Add(g.Valor.RutaCompleta);
                idDocumento ??= g.Valor.IdDocumento;
            }
        }
        catch (ErrorMotorPdf ex)
        {
            return Resultado<ContratoGenerado>.Fallo(new Error("Contratos.PdfSinMotor", $"No he podido generar el PDF de {c.Rotulo}.", c.Rotulo,
                "El PDF se genera con el componente WebView2 de Microsoft Edge, y en este equipo falta o no ha arrancado.",
                "Cierra y vuelve a abrir el programa; si se repite, instala WebView2 desde " + ConversorHtmlPdf.UrlInstalador + ", o genera el contrato en Word.",
                ErrorDeExcepcion.Tecnico(ex)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Resultado<ContratoGenerado>.Fallo(ErrorDeExcepcion.Explicar(ex, "Contratos.NoGuardado", $"No he podido guardar el documento de {c.Rotulo}.",
                "El fichero está abierto en otro programa, o la carpeta de documentos de la empresa no está disponible.",
                "Cierra el documento si lo tienes abierto, comprueba la carpeta de documentos en Configuración › Parámetros y tablas › Empresas y repite.", c.Rotulo));
        }

        var ahora = _reloj.Ahora;
        // Un contrato ya de baja sigue de baja aunque se vuelva a generar su documento, y uno firmado sigue firmado: su documento es el PDF firmado.
        if (c.Estado == EstadosContrato.Firmado)
        {
            await _bd.EjecutarAsync(s => s.EjecutarAsync(
                "UPDATE ContratosAlquiler SET DocumentoGenerado = ?, FechaGeneracion = ?, OperadorGeneracion = ?, GeneradoComoBorrador = ?, Version = Version + 1 WHERE IdContratoAlquiler = ?",
                doc.ComoJson(), _reloj.Ahora, actor.Nombre, doc.EsBorrador, c.Id));
            return Resultado<ContratoGenerado>.Correcto(new ContratoGenerado(rutas, doc.EsBorrador, doc.Faltan.Count));
        }
        var estado = c.EstaDeBaja ? EstadosContrato.Baja : doc.EsBorrador ? EstadosContrato.Borrador : EstadosContrato.Generado;
        await _bd.EjecutarAsync(s => s.EjecutarAsync(
            "UPDATE ContratosAlquiler SET DocumentoGenerado = ?, FechaGeneracion = ?, OperadorGeneracion = ?, GeneradoComoBorrador = ?, IdDocumento = ?, Estado = ?, " +
            "FechaVencimiento = ?, Version = Version + 1 WHERE IdContratoAlquiler = ?",
            doc.ComoJson(), ahora, actor.Nombre, doc.EsBorrador, idDocumento, estado, c.FechaVencimiento, c.Id));
        return Resultado<ContratoGenerado>.Correcto(new ContratoGenerado(rutas, doc.EsBorrador, doc.Faltan.Count));
    }

    /// <summary>Correos de los arrendatarios (su ficha y sus datos de contacto activos) para enviarles el contrato.</summary>
    public Task<IReadOnlyList<string>> CorreosArrendatariosAsync(ContratoAlquiler c) => _bd.EjecutarAsync<IReadOnlyList<string>>(async s =>
    {
        var r = new List<string>();
        foreach (var p in c.Arrendatarios)
        {
            if (await s.EscalarAsync("SELECT Email FROM Terceros WHERE IdTercero = ?", p.IdTercero) is string e && e.Contains('@')) r.Add(e.Trim());
            r.AddRange((await s.ConsultarAsync("SELECT Valor FROM DatosContacto WHERE IdTercero = ? AND Tipo = 'EMAIL' AND Activo = True", f => (f.Texto("Valor") ?? "").Trim(), p.IdTercero))
                .Where(x => x.Contains('@')));
        }
        return r.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    });

    /// <summary>Rutas completas de los ficheros generados del contrato (la versión vigente de cada uno; PDF y Word si se generaron los dos).</summary>
    public async Task<IReadOnlyList<string>> FicherosGeneradosAsync(ContratoAlquiler c, string operador)
    {
        var docs = await new ProConta.Documentos.ServicioDocumentos(_bd, operador, _reloj).DeAsync(c.IdSociedad, new(ProConta.Documentos.TiposEntidad.Contrato, c.Id, null, c.Rotulo));
        return docs.Where(d => d.Tipo == "CONTRATO" && d.Vigente is not null).OrderByDescending(d => d.FechaAlta)
            .Select(d => d.Vigente!.RutaCompleta).Where(File.Exists).ToList();
    }

    // ---------- utilidades ----------

    private static string NombreFichero(ContratoAlquiler c, DatosContrato d)
    {
        var quien = d.Tercero(c.Arrendatarios.FirstOrDefault()?.IdTercero)?.Nombre ?? "sin arrendatario";
        var limpio = new string(quien.Where(ch => !Path.GetInvalidFileNameChars().Contains(ch)).ToArray()).Trim();
        if (limpio.Length > 60) limpio = limpio[..60].Trim();
        return c.Baja is { } b ? $"Baja contrato {b.IdContratoOrigen:0000} {limpio}" : $"Contrato {c.Id:0000} {limpio}";
    }

    private static bool EsEmpresa(string? tipoPersona) => string.Equals(tipoPersona?.Trim(), "JURIDICA", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Móvil del tercero para las notificaciones (propietario 2026-12-10 10:12): el teléfono de contacto etiquetado «móvil» o, si no, el primero
    /// (de la ficha o de sus datos de contacto) que empieza por 6 o 7 tras quitar el prefijo 34; si no tiene ninguno, null.
    /// </summary>
    internal static string? Movil(string? telefonoFicha, IEnumerable<(string? Valor, string? Etiqueta)> contactos)
    {
        var lista = contactos.ToList();
        if (lista.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Valor) && (x.Etiqueta ?? "").Replace("ó", "o").Contains("movil", StringComparison.OrdinalIgnoreCase)) is { Valor: { } m })
            return m.Trim();
        foreach (var v in new[] { telefonoFicha }.Concat(lista.Select(x => x.Valor)))
        {
            var digitos = new string((v ?? "").Where(char.IsDigit).ToArray());
            if (digitos.StartsWith("0034", StringComparison.Ordinal)) digitos = digitos[4..];
            else if (digitos.Length == 11 && digitos.StartsWith("34", StringComparison.Ordinal)) digitos = digitos[2..];
            if (digitos.Length == 9 && digitos[0] is '6' or '7') return v!.Trim();
        }
        return null;
    }

    private static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? FormatoIban(string? iban)
    {
        var x = new string((iban ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (x.Length == 0) return null;
        return string.Join(" ", Enumerable.Range(0, (x.Length + 3) / 4).Select(i => x.Substring(i * 4, Math.Min(4, x.Length - i * 4))));
    }

    internal static string? Domicilio(string? direccion, string? cp, string? poblacion, string? provincia)
    {
        var d = Limpio(direccion);
        if (d is null) return null;
        var lugar = string.Join(" ", new[] { Limpio(cp), Limpio(poblacion) }.OfType<string>());
        var r = lugar.Length > 0 ? $"{d}, {lugar}" : d;
        if (Limpio(provincia) is { } p && !string.Equals(p, Limpio(poblacion), StringComparison.OrdinalIgnoreCase)) r += $" ({p})";
        return r;
    }

    /// <summary>Dirección del inmueble desde los campos del activo: «Calle Mayor, 5, escalera B, planta 2, puerta 1».</summary>
    internal static string? Direccion(IFilaDatos f)
    {
        var via = Limpio(f.Texto("NombreVia"));
        if (via is null) return null;
        var tipo = Limpio(f.Texto("TipoVia"));
        // El nombre del tipo de vía sale de la tabla oficial de la AEAT, la misma de los desplegables de la dirección (activos/ficha-de-activo 2026-12-10 18:37).
        var r = (tipo is null ? "" : ProConta.Contabilidad.Modelos.CodigosDireccion.NombreTipoVia(tipo) + " ") + via;
        if (Limpio(f.Texto("NumeroCasa")) is { } n) r += ", " + n;
        foreach (var (campo, texto) in new[] { ("Bloque", "bloque"), ("Portal", "portal"), ("Escalera", "escalera"), ("Planta", "planta"), ("Puerta", "puerta") })
            if (Limpio(f.Texto(campo)) is { } v) r += $", {texto} {v}";
        if (Limpio(f.Texto("Complemento")) is { } comp) r += ", " + comp;
        return r;
    }
}
