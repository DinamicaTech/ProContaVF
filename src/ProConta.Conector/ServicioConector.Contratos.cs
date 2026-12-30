using System.Collections.Concurrent;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Contratos;
using ProConta.Facturacion.Programadas;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.Sociedades;
using ProConta.Terceros;

namespace ProConta.Conector;

/// <summary>
/// Contratos ya firmados y datos de terceros (facturacion/contratos/generacion/generar-contratos-a-partir-de-pdf): Claude lee el contrato, el
/// conector valida sin grabar y, con el OK del operador, da de alta el contrato «Firmado», lo enlaza con su programada y adjunta el PDF firmado,
/// siempre con los servicios del programa (ServicioContratos y el repositorio de terceros), nunca con SQL propio.
/// </summary>
public sealed partial class ServicioConector
{
    private readonly ConcurrentDictionary<int, PropuestaContrato> _contratos = new();
    private readonly ConcurrentDictionary<int, PropuestaTercero> _terceros = new();
    private readonly ConcurrentDictionary<int, PropuestaAltaTercero> _altas = new();

    private ServicioContratos Contratos => new(_bd, new ServicioProgramadas(_bd, new ServicioSociedadesAccess(_bd), null!));

    // ───────────── Lectura ─────────────

    public async Task<IReadOnlyList<TerceroConector>> BuscarTercerosAsync(string texto, int maximo = 20)
    {
        var repo = new RepositorioTercerosAccess(_bd);
        var lista = new List<TerceroConector>();
        foreach (var r in await repo.BuscarAsync(texto, Math.Clamp(maximo, 1, 50)))
            if (await repo.ObtenerAsync(r.IdTercero) is { } t) lista.Add(Conector(t));
        return lista;
    }

    public async Task<Resultado<TerceroConector>> VerTerceroAsync(int idTercero) =>
        await new RepositorioTercerosAccess(_bd).ObtenerAsync(idTercero) is { } t ? Resultado<TerceroConector>.Correcto(Conector(t)) : Resultado<TerceroConector>.Fallo(TerceroNoExiste(idTercero));

    public async Task<IReadOnlyList<ActivoConector>> BuscarActivosAsync(string idSociedad, string? texto)
    {
        var plano = Plano(texto);
        var filas = await _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT a.IdActivo, a.Codigo, a.Nombre, a.AliasActivo, a.FechaBaja, t.Codigo AS Tipo FROM Activos AS a INNER JOIN TiposActivo AS t ON a.IdTipoActivo = t.IdTipoActivo " +
            "WHERE a.IdSociedad = ? ORDER BY a.Nombre",
            f => new ActivoConector(f.Entero("IdActivo"), (f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim(), f.Texto("AliasActivo")?.Trim(),
                (f.Texto("Tipo") ?? "").Trim(), f.FechaNula("FechaBaja") is null), (idSociedad ?? "").Trim()));
        return filas.Where(a => plano.Length == 0 || Plano($"{a.Codigo} {a.Nombre} {a.Alias}").Contains(plano, StringComparison.Ordinal)).Take(50).ToList();
    }

    /// <summary>Tipos de contrato, formas de pago, gastos que se pueden poner a cargo del arrendatario y los contratos de la sociedad.</summary>
    public async Task<DatosContratosConector> DatosContratosAsync(string idSociedad)
    {
        var servicio = Contratos;
        var biblioteca = await servicio.BibliotecaAsync();
        var formas = await servicio.FormasPagoAsync();
        var contratos = await servicio.ListarAsync((idSociedad ?? "").Trim());
        return new DatosContratosConector(
            biblioteca.Tipos.Where(t => !t.EsBaja).Select(t => new TipoContratoConector(t.Codigo, t.Nombre, t.DuracionAnios, t.MesesObligado, t.DiasPreaviso, t.DiasAvisoNoProrroga,
                t.Indice, t.ConIva, t.FianzaMensualidades, t.GarantiaMensualidades, t.ConceptosArrendatario)).ToList(),
            formas.Select(f => new FormaPagoConector(f.Id, f.Descripcion, f.Sepa)).ToList(),
            ConceptoGasto.Todos.Select(g => g.Codigo).ToList(),
            contratos.Select(c => new ContratoListado(c.Id, c.Rotulo, c.Tipo, c.Arrendatarios, c.Activo, c.FechaInicio, c.FechaVencimiento, c.Renta, c.TextoEstado, c.Programada)).ToList());
    }

    /// <summary>Programadas de la sociedad, primero las del activo (y de los terceros) indicados; con la que ya está enlazada con otro contrato.</summary>
    public async Task<IReadOnlyList<ProgramadaElegible>> ProgramadasAsync(string idSociedad, int? idActivo, IReadOnlyList<int>? terceros, int maximo = 20)
    {
        var c = new ContratoAlquiler { IdSociedad = (idSociedad ?? "").Trim(), IdActivo = idActivo };
        foreach (var t in terceros ?? []) c.Personas.Add(new PersonaContrato(PapelesContrato.Arrendatario, t));
        return (await Contratos.ProgramadasElegiblesAsync(c)).Take(Math.Clamp(maximo, 1, 100)).ToList();
    }

    public async Task<Resultado<ContratoConector>> VerContratoAsync(int id)
    {
        var servicio = Contratos;
        var c = await servicio.CargarAsync(id);
        if (c is null) return Resultado<ContratoConector>.Fallo(new Error("Conector.ContratoNoExiste", $"No existe el contrato {ContratoAlquiler.RotuloDe(id)}.", null, null, "Míralos con «datos_contratos»."));
        var tipo = (await servicio.BibliotecaAsync()).Tipo(c.IdTipoContrato);
        var documentos = await new ProConta.Documentos.ServicioDocumentos(_bd, _operador).DeAsync(c.IdSociedad, new(ProConta.Documentos.TiposEntidad.Contrato, c.Id, null, c.Rotulo));
        return Resultado<ContratoConector>.Correcto(new ContratoConector(c.Id, c.Rotulo, c.IdSociedad, tipo?.Codigo, c.Estado, c.IdActivo,
            c.Personas.Select(p => new PersonaConector(p.Papel, p.IdTercero, p.IdTerceroRepresentante)).ToList(), c.LugarFirma, c.FechaFirma, c.FechaInicio, c.DuracionAnios, c.FechaVencimiento,
            c.MesesObligado, c.DiasPreaviso, c.DiasAvisoNoProrroga, c.Renta, c.FormaDePago, c.Indice, c.FianzaMensualidades, c.GarantiaMensualidades, c.ConceptosArrendatario,
            c.Ocupantes, c.Juzgado, c.Actividad, c.Notas, c.IdFacturaProgramada, documentos.Select(d => d.Vigente?.RutaCompleta).OfType<string>().ToList()));
    }

    // ───────────── Contrato firmado: proponer y grabar ─────────────

    /// <summary>
    /// Valida un contrato ya firmado sin grabar nada: los datos con las reglas de la ficha, el tipo, el activo, los firmantes, la programada (libre y
    /// de la sociedad) y el PDF firmado. Devuelve la propuesta numerada con lo que se grabaría y los avisos (p. ej. otro contrato vigente del activo).
    /// </summary>
    public async Task<Resultado<PropuestaContrato>> ProponerContratoAsync(PeticionContrato p)
    {
        var errores = new List<Error>();
        Error E(string codigo, string mensaje, string? causa, string accion) => new(codigo, mensaje, "Contrato propuesto", causa, accion);
        var servicio = Contratos;
        var biblioteca = await servicio.BibliotecaAsync();
        var tipo = biblioteca.Tipo(p.Tipo ?? "");
        if (tipo is null || tipo.EsBaja)
            return Resultado<PropuestaContrato>.Fallo(E("Conector.TipoContrato", $"No existe el tipo de contrato «{p.Tipo}».", null,
                $"Los tipos de alta son: {string.Join(", ", biblioteca.Tipos.Where(t => !t.EsBaja).Select(t => t.Codigo))}."));
        var idSociedad = (p.IdSociedad ?? "").Trim();
        if (!(await SociedadesAsync()).Any(s => s.IdSociedad == idSociedad))
            return Resultado<PropuestaContrato>.Fallo(E("Conector.SinSociedad", $"No existe la sociedad «{idSociedad}».", null, "Consulta las sociedades con «sociedades»."));

        var c = new ContratoAlquiler { IdSociedad = idSociedad };
        var formas = await servicio.FormasPagoAsync();
        c.AplicarTipo(tipo, ServicioContratos.FormaPorDefecto(formas, tipo.ClaseFormaPago));
        c.IdActivo = p.IdActivo;
        c.LugarFirma = p.LugarFirma?.Trim();
        c.FechaFirma = p.FechaFirma?.Date;
        c.FechaInicio = p.FechaInicio?.Date;
        if (p.DuracionAnios is int d) c.DuracionAnios = d;
        if (p.MesesObligado is int mo) c.MesesObligado = mo;
        if (p.DiasPreaviso is int dp) c.DiasPreaviso = dp;
        if (p.DiasAvisoNoProrroga is int dn) c.DiasAvisoNoProrroga = dn;
        c.Renta = p.Renta;
        if (p.FormaDePago is byte fp)
        {
            if (formas.All(f => f.Id != fp)) errores.Add(E("Conector.FormaPago", $"No existe la forma de pago {fp}.", null, "Elige una de «datos_contratos»."));
            c.FormaDePago = fp;
        }
        if (p.Indice is { } ind)
        {
            var i = ind.Trim().ToUpperInvariant();
            if (i is not (IndicesContrato.Irav or IndicesContrato.Ipc or "" or "NINGUNO")) errores.Add(E("Conector.Indice", $"El índice «{ind}» no existe.", null, "Usa IRAV, IPC o vacío (sin revisión)."));
            c.Indice = i == "NINGUNO" ? IndicesContrato.Ninguno : i;
        }
        if (p.FianzaMensualidades is int fm) c.FianzaMensualidades = fm;
        if (p.GarantiaMensualidades is int gm) c.GarantiaMensualidades = gm;
        if (p.GastosArrendatario is { } gastos)
        {
            var codigos = ConceptoGasto.Todos.Select(g => g.Codigo).ToList();
            foreach (var g in gastos.Where(g => !codigos.Contains(g, StringComparer.OrdinalIgnoreCase)))
                errores.Add(E("Conector.Gasto", $"El gasto «{g}» no existe.", null, $"Los gastos son: {string.Join(", ", codigos)}."));
            c.ConceptosArrendatario = codigos.Where(x => gastos.Contains(x, StringComparer.OrdinalIgnoreCase)).ToList();
        }
        c.Ocupantes = p.Ocupantes;
        c.Juzgado = p.Juzgado?.Trim();
        c.Actividad = p.Actividad?.Trim();
        c.Notas = string.Join(Environment.NewLine, new[] { p.Notas?.Trim(), $"Contrato firmado incorporado desde su PDF · {MarcaAsistente}" }.Where(x => !string.IsNullOrEmpty(x)));
        c.CrearProgramada = false;

        if (c.FechaFirma is null) errores.Add(E("Conector.SinFirma", "Falta la fecha de firma.", "Un contrato firmado tiene su fecha de firma.", "Pon la fecha del encabezado del contrato."));
        if (c.FechaInicio is null) errores.Add(E("Conector.SinInicio", "Falta la fecha de inicio.", null, "Pon la fecha en que empieza el alquiler."));
        if (c.Renta is null) errores.Add(E("Conector.SinRenta", "Falta la renta mensual.", null, "Pon la renta del contrato firmado (la de la firma, no la actualizada)."));

        // Activo de la sociedad.
        if (c.IdActivo is int ida && (await BuscarActivosAsync(idSociedad, null)).All(a => a.IdActivo != ida))
            errores.Add(E("Conector.ActivoNoExiste", $"El activo {ida} no existe en la sociedad {idSociedad}.", null, "Búscalo con «buscar_activos»."));

        // Firmantes: terceros que existen; el representante, una persona física.
        var repo = new RepositorioTercerosAccess(_bd);
        var nombres = new Dictionary<int, string>();
        foreach (var (papel, lista) in new[] { (PapelesContrato.Arrendatario, p.Arrendatarios), (PapelesContrato.Avalista, p.Avalistas ?? []) })
            foreach (var f in lista)
            {
                var t = await repo.ObtenerAsync(f.IdTercero);
                if (t is null) { errores.Add(TerceroNoExiste(f.IdTercero)); continue; }
                nombres[t.IdTercero] = t.Nombre;
                if (f.IdRepresentante is int idr)
                {
                    var r = await repo.ObtenerAsync(idr);
                    if (r is null) errores.Add(TerceroNoExiste(idr));
                    else if (r.TipoPersona != TipoPersona.Fisica) errores.Add(E("Conector.Representante", $"{r.Nombre} no es una persona física.", "Por una empresa firma una persona.", "Elige como representante a la persona que firma."));
                    else nombres[r.IdTercero] = r.Nombre;
                }
                c.Personas.Add(new PersonaContrato(papel, t.IdTercero, f.IdRepresentante));
            }
        if (!c.Arrendatarios.Any()) errores.Add(E("Conector.SinArrendatarios", "El contrato no tiene arrendatarios.", null, "Añade los terceros que firman como parte arrendataria."));
        errores.AddRange(ServicioContratos.Validar(c));

        // Programada: libre y de la sociedad.
        ProgramadaElegible? programada = null;
        if (p.IdProgramada is int idp)
        {
            programada = (await servicio.ProgramadasElegiblesAsync(c)).FirstOrDefault(x => x.Id == idp);
            if (programada is null) errores.Add(E("Conector.ProgramadaNoExiste", $"No encuentro la factura programada {FacturaProgramada.RotuloDe(idp)} en la sociedad {idSociedad}.", null, "Búscala con «programadas»."));
            else if (programada.IdContratoEnlazado is int otro)
                errores.Add(E("Conector.ProgramadaEnlazada", $"La programada {programada.Rotulo} ya es del contrato {ContratoAlquiler.RotuloDe(otro)}.", null, "Elige otra o deja el contrato sin programada."));
        }

        // PDF firmado.
        string? pdf = null;
        if (!string.IsNullOrWhiteSpace(p.RutaPdfFirmado))
        {
            if (ServicioContratos.ComprobarPdf(p.RutaPdfFirmado.Trim(), "Contrato propuesto", out _) is { } ep) errores.Add(ep);
            else pdf = Path.GetFullPath(p.RutaPdfFirmado.Trim());
        }
        if (errores.Count > 0) return Resultado<PropuestaContrato>.Fallo(errores);

        var avisos = new List<string>();
        if (pdf is null) avisos.Add("Sin PDF firmado: el contrato quedará en Borrador hasta que se adjunte.");
        if (programada is null) avisos.Add("Sin factura programada enlazada: no se crea ninguna.");
        else if (programada.Importe != c.Renta) avisos.Add($"La programada {programada.Rotulo} factura {programada.Importe:0.00} € y la renta del contrato es {c.Renta:0.00} €: es normal si se ha revisado la renta; la programada no se toca.");
        var nombreActivo = c.IdActivo is int ia ? (await BuscarActivosAsync(idSociedad, null)).FirstOrDefault(a => a.IdActivo == ia)?.Nombre : null;
        foreach (var x in (await servicio.ListarAsync(idSociedad)).Where(x => !x.EsBaja && !x.EstaDeBaja && nombreActivo is not null && x.Activo == nombreActivo))
            avisos.Add($"El activo ya tiene el contrato {x.Rotulo} ({x.TextoEstado}, {x.Arrendatarios}).");

        // Domicilio de los arrendatarios personas: el del activo (propietario 2026-12-30, opción a). Las empresas conservan su domicilio fiscal.
        var domicilios = new List<PropuestaTercero>();
        if (p.DomicilioDelActivo != false && c.IdActivo is int idActivoDom)
        {
            if (await servicio.DomicilioDelActivoAsync(idActivoDom) is not { } dom)
                avisos.Add("El activo no tiene dirección en su ficha: los domicilios de los arrendatarios no se cambian.");
            else
                foreach (var a in c.Arrendatarios.Select(x => x.IdTercero).Distinct())
                {
                    var t = await repo.ObtenerAsync(a);
                    if (t is null || t.TipoPersona != TipoPersona.Fisica) continue;
                    var cambio = await ProponerCambioTerceroAsync(new PeticionCambioTercero(a, "Domicilio del activo del contrato firmado",
                        Direccion: dom.Direccion, CodigoPostal: dom.CodigoPostal ?? "", Poblacion: dom.Poblacion ?? "", Provincia: dom.Provincia ?? "", Pais: dom.Pais), registrar: false);
                    if (cambio.EsCorrecto) domicilios.Add(cambio.Valor);
                    else if (cambio.Errores.All(e => e.Codigo != "Conector.SinCambios"))
                        avisos.Add($"No puedo poner el domicilio del activo a {t.Nombre}: {string.Join(" ", cambio.Errores.Select(e => e.TextoOperador()))}");
                }
        }

        var numero = Interlocked.Increment(ref _ultimaPropuesta);
        var propuesta = new PropuestaContrato(numero, p, tipo.Nombre, c.FechaVencimiento, programada?.Texto, pdf,
            c.Personas.Select(x => $"{(x.Papel == PapelesContrato.Avalista ? "Avalista" : "Arrendatario")}: {nombres.GetValueOrDefault(x.IdTercero, x.IdTercero.ToString())}" +
                (x.IdTerceroRepresentante is int r ? $" (firma {nombres.GetValueOrDefault(r, r.ToString())})" : "")).ToList(), avisos)
        {
            Contrato = c,
            Domicilios = domicilios.Select(x => new DomicilioPropuesto(x.Peticion.IdTercero, nombres.GetValueOrDefault(x.Peticion.IdTercero, ""), x.Cambios)).ToList(),
            CambiosDomicilio = domicilios,
        };
        _contratos[numero] = propuesta;
        return Resultado<PropuestaContrato>.Correcto(propuesta);
    }

    /// <summary>
    /// Graba una propuesta de contrato: lo guarda sin crear programada, lo enlaza con la programada y adjunta el PDF firmado (queda «Firmado»).
    /// Son tres pasos del servicio de contratos; si falla uno después de guardar, el contrato queda guardado y el resultado dice qué falta.
    /// </summary>
    public async Task<Resultado<ContratoGrabado>> GrabarContratoAsync(int numeroPropuesta)
    {
        if (!_contratos.TryGetValue(numeroPropuesta, out var propuesta))
            return Resultado<ContratoGrabado>.Fallo(new Error("Conector.PropuestaNoExiste", $"No existe la propuesta de contrato {numeroPropuesta}.", null,
                "Las propuestas solo duran mientras Claude Desktop tiene abierto el conector.", "Vuelve a proponerlo con «proponer_contrato»."));
        if (propuesta.Grabado is int ya)
            return Resultado<ContratoGrabado>.Fallo(new Error("Conector.PropuestaGrabada", $"La propuesta {numeroPropuesta} ya está grabada como {ContratoAlquiler.RotuloDe(ya)}.", null, null, "No hace falta grabarla otra vez."));
        var servicio = Contratos;
        // Primero los domicilios: así el contrato y sus documentos ya salen con ellos. Un fallo no impide grabar el contrato; queda en «Pendiente».
        var pendiente = new List<string>();
        foreach (var d in propuesta.CambiosDomicilio)
        {
            var g = await GrabarCambioAsync(d);
            if (!g.EsCorrecto) pendiente.Add($"No se ha cambiado el domicilio del tercero {d.Peticion.IdTercero}: " + string.Join(" ", g.Errores.Select(x => x.TextoOperador())));
        }
        var ejercicio = (await SociedadesAsync()).First(s => s.IdSociedad == propuesta.Contrato!.IdSociedad).Ejercicios.Select(e => e.Ejercicio).DefaultIfEmpty(_hoy().Year)
            .OrderBy(e => Math.Abs(e - _hoy().Year)).First();
        var ctx = await ContextoAsync(propuesta.Contrato!.IdSociedad, ejercicio);
        if (!ctx.EsCorrecto) return Resultado<ContratoGrabado>.Fallo(ctx.Errores);

        var guardado = await servicio.GuardarAsync(propuesta.Contrato.Clonar(), Actor, ctx.Valor);
        if (!guardado.EsCorrecto) return Resultado<ContratoGrabado>.Fallo(guardado.Errores);
        var c = guardado.Valor.Contrato;
        _contratos[numeroPropuesta] = propuesta with { Grabado = c.Id };
        if (propuesta.Peticion.IdProgramada is int idp)
        {
            var e = await servicio.EnlazarProgramadaAsync(c.Id, idp, c.Version, Actor);
            if (!e.EsCorrecto) pendiente.Add("No se ha enlazado la programada: " + string.Join(" ", e.Errores.Select(x => x.TextoOperador())));
        }
        string? ruta = null;
        if (propuesta.RutaPdf is { } pdf)
        {
            var a = await servicio.AdjuntarFirmadoAsync(c.Id, pdf, Actor);
            if (a.EsCorrecto) ruta = a.Valor;
            else pendiente.Add("No se ha adjuntado el PDF firmado: " + string.Join(" ", a.Errores.Select(x => x.TextoOperador())));
        }
        var final = await servicio.CargarAsync(c.Id) ?? c;
        return Resultado<ContratoGrabado>.Correcto(new ContratoGrabado(final.Id, final.Rotulo, final.Estado, final.IdFacturaProgramada, ruta, pendiente));
    }

    // ───────────── Datos de un tercero: proponer y grabar ─────────────

    /// <summary>
    /// Valida un cambio en la identidad o el contacto de un tercero sin grabarlo: lo que no se pasa no cambia, y un texto vacío borra el teléfono o
    /// el email. Valida con las reglas de la ficha del tercero (NIF español si es NIF, DNI o NIE).
    /// </summary>
    public async Task<Resultado<PropuestaTercero>> ProponerCambioTerceroAsync(PeticionCambioTercero p, bool registrar = true)
    {
        if (string.IsNullOrWhiteSpace(p.Motivo) || p.Motivo.Trim().Length < 5)
            return Resultado<PropuestaTercero>.Fallo(new Error("Conector.SinMotivo", "Falta el motivo del cambio.", null, "El operador tiene que saber por qué se cambia la ficha.", "Escribe por qué se cambia (p. ej. «el nombre del contrato firmado»)."));
        var t = await new RepositorioTercerosAccess(_bd).ObtenerAsync(p.IdTercero);
        if (t is null) return Resultado<PropuestaTercero>.Fallo(TerceroNoExiste(p.IdTercero));
        var antes = Conector(t);
        Aplicar(t, p);
        var validacion = t.Validar(antes.Nif);
        if (!validacion.EsCorrecto) return Resultado<PropuestaTercero>.Fallo(validacion.Errores);
        t.Nombre = t.NombreCalculado();
        var despues = Conector(t);
        var cambios = Cambios(antes, despues);
        if (cambios.Count == 0)
            return Resultado<PropuestaTercero>.Fallo(new Error("Conector.SinCambios", $"Los datos de {antes.Nombre} ya son esos.", null, null, "No hace falta cambiar nada."));
        // Los que van dentro de una propuesta de contrato no llevan número propio: se graban con ella.
        var numero = registrar ? Interlocked.Increment(ref _ultimaPropuesta) : 0;
        var propuesta = new PropuestaTercero(numero, p, t.Version, cambios);
        // Los domicilios de una propuesta de contrato van dentro de ella: solo se graban con grabar_propuesta_contrato.
        if (registrar) _terceros[numero] = propuesta;
        return Resultado<PropuestaTercero>.Correcto(propuesta);
    }

    /// <summary>Graba un cambio de tercero propuesto, si la ficha no ha cambiado desde la propuesta; queda en su historial con el operador y el asistente.</summary>
    public async Task<Resultado<TerceroConector>> GrabarCambioTerceroAsync(int numeroPropuesta)
    {
        if (!_terceros.TryGetValue(numeroPropuesta, out var propuesta))
            return Resultado<TerceroConector>.Fallo(new Error("Conector.PropuestaNoExiste", $"No existe la propuesta de cambio de tercero {numeroPropuesta}.", null,
                "Las propuestas solo duran mientras Claude Desktop tiene abierto el conector.", "Vuelve a proponerlo con «proponer_cambio_tercero»."));
        if (propuesta.Grabada) return Resultado<TerceroConector>.Fallo(new Error("Conector.PropuestaGrabada", $"La propuesta {numeroPropuesta} ya está grabada.", null, null, "No hace falta grabarla otra vez."));
        var r = await GrabarCambioAsync(propuesta);
        if (r.EsCorrecto) _terceros[numeroPropuesta] = propuesta with { Grabada = true };
        return r;
    }

    private async Task<Resultado<TerceroConector>> GrabarCambioAsync(PropuestaTercero propuesta)
    {
        var numeroPropuesta = propuesta.Numero;
        var repo = new RepositorioTercerosAccess(_bd);
        var t = await repo.ObtenerAsync(propuesta.Peticion.IdTercero);
        if (t is null) return Resultado<TerceroConector>.Fallo(TerceroNoExiste(propuesta.Peticion.IdTercero));
        if (t.Version != propuesta.Version)
            return Resultado<TerceroConector>.Fallo(new Error("Conector.TerceroCambiado", $"La ficha de {t.Nombre} ha cambiado desde la propuesta {numeroPropuesta}.", null,
                "Alguien la ha modificado después.", "Vuelve a leerla con «ver_tercero» y propón el cambio de nuevo."));
        Aplicar(t, propuesta.Peticion);
        var r = await repo.GuardarAsync(t, Actor);
        if (!r.EsCorrecto) return Resultado<TerceroConector>.Fallo(r.Errores);
        return Resultado<TerceroConector>.Correcto(Conector(r.Valor));
    }

    // ───────────── Alta de un tercero: proponer y grabar ─────────────

    /// <summary>
    /// Valida el alta de un tercero sin grabarla (generar-contratos-a-partir-de-pdf 2026-12-30: un arrendatario del contrato que no está en ProConta).
    /// Usa las reglas de la ficha del tercero y rechaza un NIF que ya tiene otro tercero. El tercero nace sin roles.
    /// </summary>
    public async Task<Resultado<PropuestaAltaTercero>> ProponerAltaTerceroAsync(PeticionAltaTercero p)
    {
        Error E(string codigo, string mensaje, string? causa, string accion) => new(codigo, mensaje, "Alta de tercero propuesta", causa, accion);
        if (string.IsNullOrWhiteSpace(p.Motivo) || p.Motivo.Trim().Length < 5)
            return Resultado<PropuestaAltaTercero>.Fallo(E("Conector.SinMotivo", "Falta el motivo del alta.", "El operador tiene que saber por qué se da de alta.", "Escribe por qué (p. ej. «arrendatario del contrato firmado»)."));
        if (!Enum.TryParse<TipoPersona>((p.TipoPersona ?? "").Trim(), true, out var tipo))
            return Resultado<PropuestaAltaTercero>.Fallo(E("Conector.TipoPersona", $"El tipo de persona «{p.TipoPersona}» no existe.", null,
                $"Usa {string.Join(", ", Enum.GetNames<TipoPersona>())}."));
        var t = new Tercero { TipoPersona = tipo };
        Aplicar(t, new PeticionCambioTercero(0, p.Motivo, p.NombrePersona, p.PrimerApellido, p.SegundoApellido, p.RazonSocial, p.Nif, p.TipoIdentificacion, p.Telefono, p.Email,
            p.Direccion, p.CodigoPostal, p.Poblacion, p.Provincia, p.Pais));
        var validacion = t.Validar(null);
        if (!validacion.EsCorrecto) return Resultado<PropuestaAltaTercero>.Fallo(validacion.Errores);
        t.Nombre = t.NombreCalculado();
        if (string.IsNullOrWhiteSpace(t.Nombre))
            return Resultado<PropuestaAltaTercero>.Fallo(E("Conector.SinNombre", "Falta el nombre del tercero.", null, "Pon el nombre y los apellidos, o la razón social."));
        if (t.Nif is { } nif && await NifRepetidoAsync(nif) is { } otro)
            return Resultado<PropuestaAltaTercero>.Fallo(E("Conector.NifRepetido", $"El NIF {nif} ya es de {otro.Nombre} (tercero {otro.IdTercero}).", null,
                "Usa ese tercero y, si hace falta, corrígelo con «proponer_cambio_tercero»."));
        var datos = Cambios(Conector(new Tercero()), Conector(t));
        var numero = Interlocked.Increment(ref _ultimaPropuesta);
        var propuesta = new PropuestaAltaTercero(numero, p, datos);
        _altas[numero] = propuesta;
        return Resultado<PropuestaAltaTercero>.Correcto(propuesta);
    }

    /// <summary>Graba un alta propuesta, si nadie ha dado de alta el mismo NIF entretanto; queda en el historial del tercero con el operador y el asistente.</summary>
    public async Task<Resultado<TerceroConector>> GrabarAltaTerceroAsync(int numeroPropuesta)
    {
        if (!_altas.TryGetValue(numeroPropuesta, out var propuesta))
            return Resultado<TerceroConector>.Fallo(new Error("Conector.PropuestaNoExiste", $"No existe la propuesta de alta de tercero {numeroPropuesta}.", null,
                "Las propuestas solo duran mientras Claude Desktop tiene abierto el conector.", "Vuelve a proponerla con «proponer_alta_tercero»."));
        if (propuesta.Grabado is int ya)
            return Resultado<TerceroConector>.Fallo(new Error("Conector.PropuestaGrabada", $"La propuesta {numeroPropuesta} ya está grabada como tercero {ya}.", null, null, "No hace falta grabarla otra vez."));
        var p = propuesta.Peticion;
        var t = new Tercero { TipoPersona = Enum.Parse<TipoPersona>(p.TipoPersona!.Trim(), true) };
        Aplicar(t, new PeticionCambioTercero(0, p.Motivo, p.NombrePersona, p.PrimerApellido, p.SegundoApellido, p.RazonSocial, p.Nif, p.TipoIdentificacion, p.Telefono, p.Email,
            p.Direccion, p.CodigoPostal, p.Poblacion, p.Provincia, p.Pais));
        if (t.Nif is { } nif && await NifRepetidoAsync(nif) is { } otro)
            return Resultado<TerceroConector>.Fallo(new Error("Conector.NifRepetido", $"El NIF {nif} ya es de {otro.Nombre} (tercero {otro.IdTercero}).", null,
                "Alguien lo ha dado de alta después de la propuesta.", "Usa ese tercero."));
        var r = await new RepositorioTercerosAccess(_bd).GuardarAsync(t, Actor);
        if (!r.EsCorrecto) return Resultado<TerceroConector>.Fallo(r.Errores);
        _altas[numeroPropuesta] = propuesta with { Grabado = r.Valor.IdTercero };
        return Resultado<TerceroConector>.Correcto(Conector(r.Valor));
    }

    private async Task<TerceroConector?> NifRepetidoAsync(string nif)
    {
        var limpio = nif.Trim().ToUpperInvariant();
        return (await BuscarTercerosAsync(limpio, 50)).FirstOrDefault(x => string.Equals(x.Nif?.Trim(), limpio, StringComparison.OrdinalIgnoreCase));
    }

    // ───────────── Apoyo ─────────────

    private static void Aplicar(Tercero t, PeticionCambioTercero p)
    {
        static string? Valor(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        if (p.NombrePersona is not null) t.NombrePersona = Valor(p.NombrePersona);
        if (p.PrimerApellido is not null) t.PrimerApellido = Valor(p.PrimerApellido);
        if (p.SegundoApellido is not null) t.SegundoApellido = Valor(p.SegundoApellido);
        if (p.RazonSocial is not null) t.RazonSocial = Valor(p.RazonSocial);
        if (p.Nif is not null) t.Nif = Valor(p.Nif)?.ToUpperInvariant();
        if (p.TipoIdentificacion is not null) t.TipoIdentificacion = Valor(p.TipoIdentificacion)?.ToUpperInvariant();
        if (p.Telefono is not null) t.Telefono = Valor(p.Telefono);
        if (p.Email is not null) t.Email = Valor(p.Email);
        if (p.Direccion is not null) t.Direccion = Valor(p.Direccion);
        if (p.CodigoPostal is not null) t.CodigoPostal = Valor(p.CodigoPostal);
        if (p.Poblacion is not null) t.Poblacion = Valor(p.Poblacion);
        if (p.Provincia is not null) t.Provincia = Valor(p.Provincia);
        if (p.Pais is not null) t.Pais = Valor(p.Pais);
    }

    private static IReadOnlyList<CambioCampo> Cambios(TerceroConector a, TerceroConector b) => new[]
    {
        ("Nombre", a.Nombre, b.Nombre), ("Nombre de la persona", a.NombrePersona, b.NombrePersona), ("Primer apellido", a.PrimerApellido, b.PrimerApellido),
        ("Segundo apellido", a.SegundoApellido, b.SegundoApellido), ("Razón social", a.RazonSocial, b.RazonSocial), ("NIF", a.Nif, b.Nif),
        ("Tipo de identificación", a.TipoIdentificacion, b.TipoIdentificacion), ("Teléfono", a.Telefono, b.Telefono), ("Email", a.Email, b.Email),
        ("Dirección", a.Direccion, b.Direccion), ("Código postal", a.CodigoPostal, b.CodigoPostal), ("Población", a.Poblacion, b.Poblacion),
        ("Provincia", a.Provincia, b.Provincia), ("País", a.Pais, b.Pais),
    }.Where(x => !string.Equals(x.Item2 ?? "", x.Item3 ?? "", StringComparison.Ordinal)).Select(x => new CambioCampo(x.Item1, x.Item2, x.Item3)).ToList();

    private static TerceroConector Conector(Tercero t) => new(t.IdTercero, t.TipoPersona?.ToString(), t.Nombre, t.NombrePersona, t.PrimerApellido, t.SegundoApellido,
        t.RazonSocial, t.Nif, t.TipoIdentificacion, t.Telefono, t.Email, t.Activo, t.Roles.Cliente is not null, t.Direccion, t.CodigoPostal, t.Poblacion, t.Provincia, t.Pais);

    private static string Plano(string? s) => ProConta.Contabilidad.Cuentas.BuscadorCuentas.Plano(s);

    private static Error TerceroNoExiste(int id) => new("Conector.TerceroNoExiste", $"No existe el tercero {id}.", null, null, "Búscalo con «buscar_terceros» por nombre o NIF.");
}

public sealed record TerceroConector(int IdTercero, string? TipoPersona, string Nombre, string? NombrePersona, string? PrimerApellido, string? SegundoApellido,
    string? RazonSocial, string? Nif, string? TipoIdentificacion, string? Telefono, string? Email, bool Activo, bool EsCliente,
    string? Direccion = null, string? CodigoPostal = null, string? Poblacion = null, string? Provincia = null, string? Pais = null);
public sealed record ActivoConector(int IdActivo, string Codigo, string Nombre, string? Alias, string Tipo, bool EnUso);
public sealed record TipoContratoConector(string Codigo, string Nombre, int DuracionAnios, int MesesObligado, int DiasPreaviso, int DiasAvisoNoProrroga, string Indice,
    bool ConIva, int FianzaMensualidades, int GarantiaMensualidades, IReadOnlyList<string> GastosArrendatario);
public sealed record FormaPagoConector(byte Id, string Descripcion, bool Sepa);
public sealed record ContratoListado(int Id, string Rotulo, string Tipo, string Arrendatarios, string Activo, DateTime? Inicio, DateTime? Vencimiento, decimal? Renta, string Estado, string Programada);
public sealed record DatosContratosConector(IReadOnlyList<TipoContratoConector> Tipos, IReadOnlyList<FormaPagoConector> FormasPago, IReadOnlyList<string> GastosArrendatario,
    IReadOnlyList<ContratoListado> Contratos);
public sealed record PersonaConector(string Papel, int IdTercero, int? IdRepresentante);
public sealed record ContratoConector(int Id, string Rotulo, string IdSociedad, string? Tipo, string Estado, int? IdActivo, IReadOnlyList<PersonaConector> Personas,
    string? LugarFirma, DateTime? FechaFirma, DateTime? FechaInicio, int? DuracionAnios, DateTime? FechaVencimiento, int? MesesObligado, int? DiasPreaviso,
    int? DiasAvisoNoProrroga, decimal? Renta, byte? FormaDePago, string Indice, int FianzaMensualidades, int GarantiaMensualidades, IReadOnlyList<string> GastosArrendatario,
    int? Ocupantes, string? Juzgado, string? Actividad, string? Notas, int? IdProgramada, IReadOnlyList<string> Documentos);

/// <summary>Firmante pedido: el tercero y, si es una empresa, la persona que firma por ella.</summary>
public sealed record FirmantePedido(int IdTercero, int? IdRepresentante = null);

public sealed record PeticionContrato(string IdSociedad, string Tipo, int? IdActivo, IReadOnlyList<FirmantePedido> Arrendatarios, IReadOnlyList<FirmantePedido>? Avalistas,
    string? LugarFirma, DateTime? FechaFirma, DateTime? FechaInicio, int? DuracionAnios, int? MesesObligado, int? DiasPreaviso, int? DiasAvisoNoProrroga,
    decimal? Renta, byte? FormaDePago, string? Indice, int? FianzaMensualidades, int? GarantiaMensualidades, IReadOnlyList<string>? GastosArrendatario,
    int? Ocupantes, string? Juzgado, string? Actividad, string? Notas, int? IdProgramada, string? RutaPdfFirmado, bool? DomicilioDelActivo = null);

/// <summary>Cambio de domicilio de un arrendatario que va con la propuesta de contrato.</summary>
public sealed record DomicilioPropuesto(int IdTercero, string Nombre, IReadOnlyList<CambioCampo> Cambios);

public sealed record PropuestaContrato(int Numero, PeticionContrato Peticion, string Tipo, DateTime? Vencimiento, string? Programada, string? RutaPdf,
    IReadOnlyList<string> Firmantes, IReadOnlyList<string> Avisos)
{
    [System.Text.Json.Serialization.JsonIgnore] public ContratoAlquiler? Contrato { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public int? Grabado { get; init; }
    public IReadOnlyList<DomicilioPropuesto> Domicilios { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<PropuestaTercero> CambiosDomicilio { get; init; } = [];
}

public sealed record ContratoGrabado(int Id, string Rotulo, string Estado, int? IdProgramada, string? PdfFirmado, IReadOnlyList<string> Pendiente);

public sealed record PeticionCambioTercero(int IdTercero, string Motivo, string? NombrePersona = null, string? PrimerApellido = null, string? SegundoApellido = null,
    string? RazonSocial = null, string? Nif = null, string? TipoIdentificacion = null, string? Telefono = null, string? Email = null,
    string? Direccion = null, string? CodigoPostal = null, string? Poblacion = null, string? Provincia = null, string? Pais = null);

public sealed record CambioCampo(string Campo, string? Antes, string? Despues);

public sealed record PeticionAltaTercero(string Motivo, string? TipoPersona, string? NombrePersona = null, string? PrimerApellido = null, string? SegundoApellido = null,
    string? RazonSocial = null, string? Nif = null, string? TipoIdentificacion = null, string? Telefono = null, string? Email = null,
    string? Direccion = null, string? CodigoPostal = null, string? Poblacion = null, string? Provincia = null, string? Pais = null);

public sealed record PropuestaAltaTercero(int Numero, PeticionAltaTercero Peticion, IReadOnlyList<CambioCampo> Datos)
{
    [System.Text.Json.Serialization.JsonIgnore] public int? Grabado { get; init; }
}

public sealed record PropuestaTercero(int Numero, PeticionCambioTercero Peticion, int Version, IReadOnlyList<CambioCampo> Cambios)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool Grabada { get; init; }
}
