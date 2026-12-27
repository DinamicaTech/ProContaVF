using ProConta.Correo;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;
using ProConta.Terceros.Contactos;

namespace ProConta.Facturacion.Programadas.Revision;

/// <summary>
/// Revisión anual de la renta con el IPC o el IRAV (facturacion/contratos 2026-12-04 19:12): consulta del índice al INE una vez al
/// día, preparación de las revisiones de los próximos 50 días, avisos (correo o a mano) y las acciones de aplazar y modificar. La
/// aplicación de la renta nueva la hace la generación de programadas (<see cref="ServicioProgramadas"/>). Permiso: FACTURAS.EDITAR.
/// </summary>
public sealed class ServicioRevisionesRenta
{
    /// <summary>Tipo de origen de los correos de aviso en el registro de correo.</summary>
    public const string OrigenCorreo = "RevisionRenta";

    private readonly IBaseDatos _bd;
    private readonly ServicioFacturas _facturas;
    private readonly IAutorizadorAcciones _autorizador;
    private readonly IReloj _reloj;
    private readonly IClienteIndices? _indices;

    public ServicioRevisionesRenta(IBaseDatos bd, ServicioFacturas facturas, IAutorizadorAcciones? autorizador = null, IReloj? reloj = null, IClienteIndices? indices = null)
    {
        _bd = bd;
        _facturas = facturas;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
        _reloj = reloj ?? RelojSistema.Instancia;
        _indices = indices;
    }

    private DateTime Hoy => _reloj.Ahora.Date;

    private static Error SinPermiso() => new("Seguridad.SinPermiso", "No tienes permiso para tramitar las revisiones de renta.", null,
        "Hace falta el permiso «Editar facturas» (FACTURAS.EDITAR).", "Pídeselo a quien administra los permisos.");

    // ---------- índices del INE ----------

    /// <summary>Últimos índices guardados (sin consultar al INE).</summary>
    public Task<EstadoIndices> IndicesAsync() => _bd.EjecutarAsync(async s =>
        new EstadoIndices(await RepositorioRevisiones.UltimoIndiceAsync(s, IndicesRevision.Ipc), await RepositorioRevisiones.UltimoIndiceAsync(s, IndicesRevision.Irav),
            await RepositorioRevisiones.UltimaConsultaAsync(s), null));

    /// <summary>
    /// Consulta al INE el último IPC e IRAV y los guarda. Sin <paramref name="forzar"/>, solo si hoy no se ha consultado ya. Si el INE
    /// falla, devuelve lo guardado con el error: la pantalla deja escribir el porcentaje a mano.
    /// </summary>
    public async Task<EstadoIndices> ConsultarIndicesAsync(bool forzar, CancellationToken c = default)
    {
        var ultima = await _bd.EjecutarAsync(RepositorioRevisiones.UltimaConsultaAsync, c);
        if (_indices is null || (!forzar && ultima?.Date == Hoy)) return await IndicesAsync();
        var errores = new List<string>();
        foreach (var indice in IndicesRevision.Todos)
        {
            try
            {
                var dato = await _indices.UltimoAsync(indice, c);
                if (dato is null) { errores.Add($"el INE no ha devuelto ningún dato del {indice}"); continue; }
                await _bd.EjecutarAsync(async s => { await RepositorioRevisiones.GuardarIndiceAsync(s, dato, _reloj.Ahora); return 0; }, c);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                errores.Add($"no he podido leer el {indice} del INE ({ex switch { HttpRequestException => "su servicio no responde", TaskCanceledException => "ha tardado demasiado en responder", _ => "ha devuelto datos que no entiendo" }})");
            }
        }
        var estado = await IndicesAsync();
        return errores.Count == 0 ? estado : estado with { Error = string.Join("; ", errores) + "." };
    }

    /// <summary>
    /// Lo que hace el programa al abrirse, en segundo plano: consulta el INE (una vez al día) y prepara las revisiones. Nunca lanza:
    /// devuelve el texto del problema para el registro de errores.
    /// </summary>
    public async Task<string?> AlAbrirAsync(string idSociedad, Actor actor, CancellationToken c = default)
    {
        try
        {
            var estado = await ConsultarIndicesAsync(false, c);
            await PrepararAsync(idSociedad, actor);
            return estado.Error;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ErrorDeExcepcion.Texto(ex, "No he podido preparar las revisiones IPC/IRAV al abrir el programa.",
                "Ha fallado la consulta al INE o la lectura de las programadas.", "Abre Facturación › Revisiones IPC/IRAV y pulsa «Volver a consultar»; si se repite, avisa a quien te da soporte con «Copiar».");
        }
    }

    // ---------- preparar y listar ----------

    /// <summary>
    /// Prepara (POR_AVISAR) la revisión de cada programada activa con índice cuya próxima revisión cae en los próximos 50 días, sin
    /// duplicar las ya preparadas. A las pendientes les pone el último índice publicado (si no se ha escrito a mano y aún no se ha
    /// avisado) y recalcula sus líneas con los precios actuales; marca como avisadas las que ya tienen su correo aceptado.
    /// Devuelve cuántas ha creado.
    /// </summary>
    public Task<int> PrepararAsync(string idSociedad, Actor actor) => _bd.EnTransaccionAsync(async s =>
    {
        var ahora = _reloj.Ahora;
        var limite = Hoy.AddDays(CalculoRevision.DiasPreparacion);
        var programadas = (await RepositorioProgramadas.ListarAsync(s, idSociedad)).ToDictionary(p => p.IdFacturaProgramada);
        var existentes = await RepositorioRevisiones.DeSociedadAsync(s, idSociedad);
        var creadas = 0;
        foreach (var p in programadas.Values.Where(p => p.Activa && IndicesRevision.Normalizar(p.IndiceRevision) is not null && p.FechaProximaRevision is DateTime f && f.Date <= limite))
            if (!existentes.Any(r => r.IdFacturaProgramada == p.IdFacturaProgramada && r.FechaRevision == p.FechaProximaRevision!.Value.Date))
            {
                await RepositorioRevisiones.AsegurarAsync(s, p, actor.Nombre, ahora);
                creadas++;
            }

        var ultimos = new Dictionary<string, DatoIndice?>();
        foreach (var r in existentes.Where(r => r.Pendiente))
        {
            if (!programadas.TryGetValue(r.IdFacturaProgramada, out var p)) continue;
            var antes = (r.Indice, r.MesIndice, r.Porcentaje, r.FormaAviso, Lineas: string.Join("|", r.Lineas));
            if (r.Estado == EstadosRevision.PorAvisar)
            {
                if (IndicesRevision.Normalizar(p.IndiceRevision) is { } indice && !r.PorcentajeManual) r.Indice = indice;
                r.FormaAviso = p.AvisoRevision == FormasAviso.Mano ? FormasAviso.Mano : FormasAviso.Correo;
                if (!r.PorcentajeManual)
                {
                    if (!ultimos.TryGetValue(r.Indice, out var dato)) ultimos[r.Indice] = dato = await RepositorioRevisiones.UltimoIndiceAsync(s, r.Indice);
                    if (dato is not null && (r.MesIndice is null || dato.Mes > r.MesIndice || r.Porcentaje != dato.Porcentaje))
                    {
                        r.MesIndice = dato.Mes;
                        r.Porcentaje = dato.Porcentaje;
                        r.Anotar(ahora, actor.Nombre, $"Toma el {LectorIne.Texto(dato)}.");
                    }
                }
            }
            RepositorioRevisiones.RecalcularLineas(r, p);
            if (antes != (r.Indice, r.MesIndice, r.Porcentaje, r.FormaAviso, string.Join("|", r.Lineas)))
                await RepositorioRevisiones.ActualizarAsync(s, r, RepositorioRevisiones.Rotulo(r));
        }
        await RegistrarCorreosAsync(s, existentes.Where(r => r.Estado == EstadosRevision.PorAvisar && r.FormaAviso == FormasAviso.Correo), ahora);
        return creadas;
    });

    /// <summary>Marca como avisadas las revisiones por avisar cuyo correo de aviso ya ha aceptado el servidor.</summary>
    private static async Task RegistrarCorreosAsync(ISesionDatos s, IEnumerable<RevisionRenta> revisiones, DateTime ahora)
    {
        foreach (var r in revisiones)
        {
            var m = await s.ConsultarPrimeroAsync(
                "SELECT TOP 1 m.IdMensajeCorreo, m.FechaCreacion, m.Operador FROM MensajesCorreo AS m WHERE m.TipoOrigen = ? AND m.IdOrigen = ? AND m.Estado IN (?, ?) " +
                "AND m.FechaCreacion >= ? ORDER BY m.IdMensajeCorreo DESC",
                f => (Id: f.Entero("IdMensajeCorreo"), Fecha: f.Fecha("FechaCreacion"), Operador: f.Texto("Operador") ?? ""),
                OrigenCorreo, r.IdRevisionRenta, nameof(EstadoMensaje.Aceptado), nameof(EstadoMensaje.AceptadoEnParte), r.FechaAlta.Date);
            if (m.Id == 0) continue;
            var destinos = await s.ConsultarAsync("SELECT Direccion FROM DestinatariosMensajeCorreo WHERE IdMensajeCorreo = ?", f => f.Texto("Direccion") ?? "", m.Id);
            r.Estado = EstadosRevision.Avisada;
            r.FechaAviso = m.Fecha;
            r.MedioAviso = "Correo a " + string.Join(", ", destinos);
            r.IdMensajeCorreo = m.Id;
            r.Anotar(ahora, m.Operador, $"Avisada por correo (mensaje {m.Id}).");
            await RepositorioRevisiones.ActualizarAsync(s, r, RepositorioRevisiones.Rotulo(r));
        }
    }

    /// <summary>Las revisiones de la empresa, con su programada calculada: las pendientes con los precios actuales; las demás, con los guardados.</summary>
    public Task<IReadOnlyList<FilaRevision>> ListarAsync(string idSociedad) => _bd.EjecutarAsync(async s =>
    {
        var programadas = (await RepositorioProgramadas.ListarAsync(s, idSociedad)).ToDictionary(p => p.IdFacturaProgramada);
        var revisiones = await RepositorioRevisiones.DeSociedadAsync(s, idSociedad);
        var clientes = await ClientesAsync(s);
        var activos = await ActivosAsync(s, idSociedad);
        var facturas = await FacturasAplicadasAsync(s, revisiones);
        return (IReadOnlyList<FilaRevision>)revisiones.Select(r => Fila(r, programadas.GetValueOrDefault(r.IdFacturaProgramada), clientes, activos, facturas)).ToList();
    });

    /// <summary>Revisiones de una programada, la más reciente primero (historial de la ficha).</summary>
    public Task<IReadOnlyList<FilaRevision>> DeProgramadaAsync(int idProgramada) => _bd.EjecutarAsync(async s =>
    {
        var p = await RepositorioProgramadas.CargarAsync(s, idProgramada);
        var clientes = await ClientesAsync(s);
        var activos = await ActivosAsync(s, null);
        var revisiones = await RepositorioRevisiones.DeProgramadaAsync(s, idProgramada);
        var facturas = await FacturasAplicadasAsync(s, revisiones);
        return (IReadOnlyList<FilaRevision>)revisiones.OrderByDescending(r => r.FechaRevision).Select(r => Fila(r, p, clientes, activos, facturas)).ToList();
    });

    private static async Task<IReadOnlyDictionary<int, string>> FacturasAplicadasAsync(ISesionDatos s, IEnumerable<RevisionRenta> revisiones)
    {
        var r = new Dictionary<int, string>();
        foreach (var id in revisiones.Select(x => x.IdFacturaAplicada).OfType<int>().Distinct())
            r[id] = await s.EscalarAsync("SELECT NumeroFactura FROM Facturas WHERE IdFactura = ?", id) as string ?? FacturaVenta.RotuloBorrador(id);
        return r;
    }

    private FilaRevision Fila(RevisionRenta r, FacturaProgramada? p, IReadOnlyDictionary<int, string> clientes, IReadOnlyDictionary<int, string> activos,
        IReadOnlyDictionary<int, string> facturas)
    {
        IReadOnlyList<LineaRevision> lineas;
        if (p is not null && r.Pendiente)
            lineas = CalculoRevision.Lineas(p.Plantilla.Lineas, r.Porcentaje, RepositorioRevisiones.Marcas(r));
        else
            lineas = r.Lineas.Select(l =>
            {
                var actual = p?.Plantilla.Lineas.FirstOrDefault(x => x.NumeroLinea == l.NumeroLinea);
                decimal Base(decimal precio) => actual is null ? precio : CalculoRevision.Base(actual, precio);
                return new LineaRevision(l.NumeroLinea, l.Concepto, l.Revisa, actual?.EsSuplido ?? false, actual?.Cantidad ?? 1m, l.PrecioAnterior, l.PrecioNuevo,
                    Base(l.PrecioAnterior), Base(l.PrecioNuevo), actual?.TipoIva ?? 0m);
            }).ToList();
        var (actualRenta, nueva) = CalculoRevision.Rentas(lineas);
        var cliente = p?.Plantilla.IdCliente is int idc && clientes.TryGetValue(idc, out var n) ? n : "";
        return new FilaRevision(r, FacturaProgramada.RotuloDe(r.IdFacturaProgramada), cliente, Inmueble(p, activos), p?.Activa ?? false, lineas, actualRenta, nueva,
            CalculoRevision.AvisarAntesDel(r.FechaEfecto), CalculoRevision.FueraDePlazo(r.Estado, r.FechaEfecto, Hoy), p,
            r.IdFacturaAplicada is int f && facturas.TryGetValue(f, out var numero) ? numero : null);
    }

    /// <summary>Lo que se alquila: el activo de una línea de la programada o, si no tiene, su descripción.</summary>
    public static string Inmueble(FacturaProgramada? p, IReadOnlyDictionary<int, string> activos)
    {
        if (p is null) return "";
        foreach (var l in p.Plantilla.Lineas.Where(l => !l.EsSuplido))
            if (l.IdActivo is int ia && activos.TryGetValue(ia, out var nombre) && !string.IsNullOrWhiteSpace(nombre)) return nombre.Trim();
        var d = !string.IsNullOrWhiteSpace(p.Plantilla.DescripcionAbreviada) ? p.Plantilla.DescripcionAbreviada! : p.Plantilla.Descripcion ?? "";
        return MarcadoresPeriodo.Sustituir(d, null, null).Trim();
    }

    private static async Task<IReadOnlyDictionary<int, string>> ClientesAsync(ISesionDatos s) =>
        (await s.ConsultarAsync("SELECT c.IdCliente, t.Nombre FROM Clientes AS c INNER JOIN Terceros AS t ON c.IdTercero = t.IdTercero",
            f => (f.Entero("IdCliente"), f.Texto("Nombre") ?? ""))).GroupBy(c => c.Item1).ToDictionary(g => g.Key, g => g.First().Item2);

    private static async Task<IReadOnlyDictionary<int, string>> ActivosAsync(ISesionDatos s, string? idSociedad) =>
        (idSociedad is null
            ? await s.ConsultarAsync("SELECT IdActivo, Nombre FROM Activos", f => (f.Entero("IdActivo"), f.Texto("Nombre") ?? ""))
            : await s.ConsultarAsync("SELECT IdActivo, Nombre FROM Activos WHERE IdSociedad = ?", f => (f.Entero("IdActivo"), f.Texto("Nombre") ?? ""), idSociedad))
        .ToDictionary(a => a.Item1, a => a.Item2);

    /// <summary>Resumen para la tarjeta de Inicio.</summary>
    public async Task<ResumenRevisiones> ResumenAsync(string idSociedad)
    {
        var revisiones = await _bd.EjecutarAsync(s => RepositorioRevisiones.DeSociedadAsync(s, idSociedad));
        var porAvisar = revisiones.Where(r => r.Estado == EstadosRevision.PorAvisar).ToList();
        return new ResumenRevisiones(porAvisar.Count, porAvisar.Count(r => CalculoRevision.FueraDePlazo(r.Estado, r.FechaEfecto, Hoy)),
            porAvisar.Count == 0 ? null : porAvisar.Min(r => CalculoRevision.AvisarAntesDel(r.FechaEfecto)),
            porAvisar.Count + revisiones.Count(r => r.Estado == EstadosRevision.Avisada && r.FechaEfecto <= Hoy.AddDays(CalculoRevision.DiasPreparacion)));
    }

    // ---------- índice sugerido ----------

    /// <summary>Índice sugerido para la programada y por qué (no se guarda: lo decide el operador).</summary>
    public async Task<(string Indice, string Motivo)?> SugerirIndiceAsync(FacturaProgramada p)
    {
        var anterior = p.Plantilla.IdCliente is int idc && await _bd.EjecutarAsync(async s =>
            Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Facturas WHERE IdCliente = ? AND FechaFactura < ?", idc, CalculoRevision.InicioIrav)) > 0);
        return CalculoRevision.SugerirIndice(p.Plantilla.Lineas, anterior);
    }

    // ---------- avisos ----------

    /// <summary>Asunto, cuerpo y texto corto del aviso de una revisión, con la plantilla de la empresa.</summary>
    public async Task<Resultado<(string Asunto, string Cuerpo, string TextoCorto)>> TextosAsync(string idSociedad, int idRevision)
    {
        var fila = (await ListarAsync(idSociedad)).FirstOrDefault(f => f.IdRevisionRenta == idRevision);
        if (fila is null) return Resultado<(string, string, string)>.Fallo(NoExiste(idRevision));
        var plantilla = await PlantillaAviso.LeerAsync(_bd, idSociedad);
        var empresa = await _bd.EjecutarAsync(s => s.EscalarAsync("SELECT Nombre FROM Sociedades WHERE IdSociedad = ?", idSociedad)) as string ?? "";
        var r = fila.Revision;
        var valores = PlantillaAviso.Valores(fila.Cliente, fila.Inmueble, r.Indice, r.MesIndice, r.Porcentaje, fila.RentaActual, fila.RentaNueva, r.FechaEfecto, empresa.Trim());
        return Resultado<(string, string, string)>.Correcto((PlantillaAviso.Rellenar(plantilla.Asunto, valores), PlantillaAviso.Rellenar(plantilla.Cuerpo, valores),
            PlantillaAviso.Rellenar(plantilla.TextoCorto, valores)));
    }

    /// <summary>
    /// Correo de aviso de una revisión para el servicio común de correo: a los emails del cliente marcados para facturas. Solo las que
    /// se avisan por correo y no están aplicadas ni aplazadas; sin porcentaje no se avisa.
    /// </summary>
    public async Task<Resultado<MensajeNuevo>> PrepararCorreoAsync(string idSociedad, int idSociedadEjercicio, int idRevision)
    {
        var fila = (await ListarAsync(idSociedad)).FirstOrDefault(f => f.IdRevisionRenta == idRevision);
        if (fila is null) return Resultado<MensajeNuevo>.Fallo(NoExiste(idRevision));
        var r = fila.Revision;
        var rotulo = $"{fila.Cliente} · {fila.Inmueble}";
        if (r.FormaAviso != FormasAviso.Correo)
            return Resultado<MensajeNuevo>.Fallo(new Error("Revisiones.AvisoAMano", $"{rotulo}: se avisa a mano, no por correo.", rotulo,
                "En su programada, «Cómo se avisa» es «A mano».", "Usa «Copiar el texto» y «Marcar como avisado a mano…», o cambia «Cómo se avisa» en la programada."));
        if (!r.Pendiente)
            return Resultado<MensajeNuevo>.Fallo(new Error("Revisiones.NoPendiente", $"{rotulo}: la revisión está {r.TextoEstado.ToLowerInvariant()}.", rotulo,
                "Solo se avisan las revisiones por avisar o ya avisadas que aún no se han aplicado.", "No hace falta enviar nada."));
        if (r.Porcentaje is null)
            return Resultado<MensajeNuevo>.Fallo(new Error("Revisiones.SinPorcentaje", $"{rotulo}: aún no hay porcentaje del {r.Indice}.", rotulo,
                "El INE no lo ha publicado o no se ha podido consultar.", "Pulsa «Volver a consultar» o escribe el porcentaje con «Modificar incremento…»."));
        var programada = await _bd.EjecutarAsync(s => RepositorioProgramadas.CargarAsync(s, r.IdFacturaProgramada));
        var destinatarios = new List<Destinatario>();
        Error? aviso = null;
        if (programada?.Plantilla.IdCliente is int idCliente && await _facturas.TerceroDeClienteAsync(idCliente) is { } tercero)
        {
            var d = ResolutorDestinatarios.Resolver(tercero.DatosContacto, FinalidadEnvio.Facturas, rotulo);
            destinatarios.AddRange(d.Emails.Select(e => new Destinatario(TipoDestinatario.Para, e, fila.Cliente)));
            aviso = d.Incidencia;
        }
        if (destinatarios.Count == 0)
            return Resultado<MensajeNuevo>.Fallo(aviso ?? new Error("Contactos.SinEmail", $"{rotulo}: el cliente no tiene email.", rotulo, "No hay a quién enviar el aviso.",
                "Añade un email en la ficha del cliente (pestaña Contacto) marcado para el envío de facturas, o avisa a mano."));
        var textos = await TextosAsync(idSociedad, idRevision);
        if (!textos.EsCorrecto) return Resultado<MensajeNuevo>.Fallo(textos.Errores);
        var (asunto, cuerpo, _) = textos.Valor;
        return Resultado<MensajeNuevo>.Correcto(new MensajeNuevo
        {
            IdSociedadEjercicio = idSociedadEjercicio,
            TipoCorreo = TiposCorreo.Otro,
            TipoOrigen = OrigenCorreo,
            IdOrigen = idRevision,
            ReferenciaOrigen = $"Revisión {r.Indice} · {rotulo}",
            Destinatarios = destinatarios,
            Asunto = asunto,
            CuerpoHtml = ServicioPlantillasCorreo.HtmlDeTexto(cuerpo),
            CuerpoTexto = cuerpo,
        });
    }

    /// <summary>Plantilla de WhatsApp de la subida (integraciones/whatsapp E4b): huecos cliente, inmueble, índice, porcentaje, fecha de efecto, renta nueva, renta actual y empresa.</summary>
    public const string PlantillaWhatsApp = "aviso_revision_renta";

    /// <summary>El canal de los clientes de las revisiones dadas: id de revisión → canal (sin cliente con ficha de tercero no sale).</summary>
    public async Task<IReadOnlyDictionary<int, Avisos.CanalAvisoCliente>> CanalesAsync(IReadOnlyCollection<int> idsRevision) => await _bd.EjecutarAsync(async s =>
    {
        var r = new Dictionary<int, Avisos.CanalAvisoCliente>();
        foreach (var id in idsRevision)
        {
            if (await RepositorioRevisiones.CargarAsync(s, id) is not { } rev) continue;
            if ((await RepositorioProgramadas.CargarAsync(s, rev.IdFacturaProgramada))?.Plantilla.IdCliente is not int idCliente) continue;
            if ((await Avisos.CanalesAvisoClientes.DeClientesAsync(s, [idCliente])).TryGetValue(idCliente, out var c)) r[id] = c;
        }
        return (IReadOnlyDictionary<int, Avisos.CanalAvisoCliente>)r;
    });

    /// <summary>
    /// Los valores del aviso por WhatsApp de una revisión, en el orden de los huecos de <see cref="PlantillaWhatsApp"/>, con las mismas
    /// comprobaciones que el correo (que se avise por el canal del cliente, que esté pendiente y que tenga porcentaje).
    /// </summary>
    public async Task<Resultado<IReadOnlyList<string>>> ValoresWhatsAppAsync(string idSociedad, int idRevision)
    {
        var fila = (await ListarAsync(idSociedad)).FirstOrDefault(f => f.IdRevisionRenta == idRevision);
        if (fila is null) return Resultado<IReadOnlyList<string>>.Fallo(NoExiste(idRevision));
        var r = fila.Revision;
        var rotulo = $"{fila.Cliente} · {fila.Inmueble}";
        if (r.FormaAviso != FormasAviso.Correo)
            return Resultado<IReadOnlyList<string>>.Fallo(new Error("Revisiones.AvisoAMano", $"{rotulo}: se avisa a mano.", rotulo,
                "En su programada, «Cómo se avisa» es «A mano».", "Usa «Copiar el texto» y «Marcar como avisado a mano…», o cambia «Cómo se avisa» en la programada."));
        if (!r.Pendiente)
            return Resultado<IReadOnlyList<string>>.Fallo(new Error("Revisiones.NoPendiente", $"{rotulo}: la revisión está {r.TextoEstado.ToLowerInvariant()}.", rotulo,
                "Solo se avisan las revisiones por avisar o ya avisadas que aún no se han aplicado.", "No hace falta enviar nada."));
        if (r.Porcentaje is null)
            return Resultado<IReadOnlyList<string>>.Fallo(new Error("Revisiones.SinPorcentaje", $"{rotulo}: aún no hay porcentaje del {r.Indice}.", rotulo,
                "El INE no lo ha publicado o no se ha podido consultar.", "Pulsa «Volver a consultar» o escribe el porcentaje con «Modificar incremento…»."));
        var empresa = await _bd.EjecutarAsync(s => s.EscalarAsync("SELECT Nombre FROM Sociedades WHERE IdSociedad = ?", idSociedad)) as string ?? "";
        var v = PlantillaAviso.Valores(fila.Cliente, fila.Inmueble, r.Indice, r.MesIndice, r.Porcentaje, fila.RentaActual, fila.RentaNueva, r.FechaEfecto, empresa.Trim());
        return Resultado<IReadOnlyList<string>>.Correcto(
            [v["CLIENTE"], v["INMUEBLE"], v["INDICE"], v["PORCENTAJE"], v["FECHAEFECTO"], v["RENTANUEVA"], v["RENTAACTUAL"], v["EMPRESA"]]);
    }

    /// <summary>Después de mandar el aviso por WhatsApp: la marca como avisada con la fecha y el móvil.</summary>
    public Task<Resultado<ResultadoRevisiones>> RegistrarWhatsAppAsync(int idRevision, string medio, Actor actor) =>
        AccionAsync([idRevision], actor, async (s, r, p, ahora, res) =>
        {
            if (r.Estado == EstadosRevision.PorAvisar) r.Estado = EstadosRevision.Avisada;
            r.FechaAviso = ahora;
            r.MedioAviso = medio;
            r.IdMensajeCorreo = null;
            r.Anotar(ahora, actor.Nombre, $"Avisada por {medio}.");
            await Task.CompletedTask;
            return true;
        });

    /// <summary>Después de enviar el lote de avisos: marca como avisadas las que el servidor ya ha aceptado. Devuelve cuántas.</summary>
    public Task<int> RegistrarCorreosEnviadosAsync(IReadOnlyCollection<int> ids) => _bd.EnTransaccionAsync(async s =>
    {
        var revisiones = new List<RevisionRenta>();
        foreach (var id in ids)
            if (await RepositorioRevisiones.CargarAsync(s, id) is { Estado: EstadosRevision.PorAvisar } r) revisiones.Add(r);
        await RegistrarCorreosAsync(s, revisiones, _reloj.Ahora);
        return revisiones.Count(r => r.Estado == EstadosRevision.Avisada);
    });

    /// <summary>Marca como avisadas a mano (o anota el aviso de una ya aplicada sin avisar): fecha y, si se da, el medio.</summary>
    public Task<Resultado<ResultadoRevisiones>> MarcarAvisadaAsync(IReadOnlyCollection<int> ids, DateTime fecha, string? medio, Actor actor) =>
        AccionAsync(ids, actor, async (s, r, p, ahora, res) =>
        {
            if (r.Estado == EstadosRevision.Aplazada) { res.Incidencias.Add($"{RepositorioRevisiones.Rotulo(r)}: está aplazada; no hace falta avisar."); return false; }
            if (r.Estado == EstadosRevision.PorAvisar) r.Estado = EstadosRevision.Avisada;
            r.FechaAviso = fecha.Date;
            r.MedioAviso = string.IsNullOrWhiteSpace(medio) ? "A mano" : medio.Trim();
            r.Anotar(ahora, actor.Nombre, $"Avisada a mano el {fecha:dd/MM/yyyy} ({r.MedioAviso}).");
            await Task.CompletedTask;
            return true;
        });

    // ---------- aplazar y modificar ----------

    /// <summary>
    /// Aplaza un año: este año no se revisa (APLAZADA) y la próxima revisión pasa al año siguiente. Si ya estaba aplicada, la programada
    /// vuelve a los precios anteriores y se devuelven las facturas ya emitidas con el precio nuevo (no se rectifican).
    /// </summary>
    public Task<Resultado<ResultadoRevisiones>> AplazarUnAnioAsync(IReadOnlyCollection<int> ids, Actor actor) =>
        AccionAsync(ids, actor, async (s, r, p, ahora, res) =>
        {
            if (r.Estado == EstadosRevision.Aplazada) { res.Incidencias.Add($"{RepositorioRevisiones.Rotulo(r)}: ya está aplazada."); return false; }
            if (r.Estado == EstadosRevision.Aplicada) res.Facturas.AddRange(await RepositorioRevisiones.DesaplicarAsync(s, r, p, actor, ahora));
            r.Estado = EstadosRevision.Aplazada;
            var siguiente = r.FechaRevision.AddYears(1);
            if (p.FechaProximaRevision is null || p.FechaProximaRevision.Value.Date <= siguiente) p.FechaProximaRevision = siguiente;
            r.Anotar(ahora, actor.Nombre, $"Aplazada un año: la próxima revisión es la de {CalculoRevision.TextoMes(siguiente)}.");
            p.Anotar(ahora, actor.Nombre, $"Aplaza un año la revisión {r.Indice} del {r.FechaRevision:dd/MM/yyyy}");
            return true;
        });

    /// <summary>
    /// Aplaza un mes la fecha de efecto (el año siguiente vuelve al mes de siempre). Si ya estaba aplicada, la desaplica: vuelve a
    /// pendiente y se aplicará en la factura del mes nuevo. Devuelve en YaAvisadas las que ya se habían avisado, para ofrecer reenviar.
    /// </summary>
    public Task<Resultado<ResultadoRevisiones>> AplazarUnMesAsync(IReadOnlyCollection<int> ids, Actor actor) =>
        AccionAsync(ids, actor, async (s, r, p, ahora, res) =>
        {
            if (r.Estado == EstadosRevision.Aplazada) { res.Incidencias.Add($"{RepositorioRevisiones.Rotulo(r)}: está aplazada un año."); return false; }
            if (r.Estado == EstadosRevision.Aplicada)
            {
                res.Facturas.AddRange(await RepositorioRevisiones.DesaplicarAsync(s, r, p, actor, ahora));
                r.Estado = r.FechaAviso is null ? EstadosRevision.PorAvisar : EstadosRevision.Avisada;
                p.FechaProximaRevision = r.FechaRevision;
            }
            r.FechaEfecto = r.FechaEfecto.AddMonths(1);
            if (r.FechaAviso is not null) res.Avisadas.Add(r.IdRevisionRenta);
            r.Anotar(ahora, actor.Nombre, $"Aplazada un mes: la renta nueva vale desde el {r.FechaEfecto:dd/MM/yyyy}.");
            p.Anotar(ahora, actor.Nombre, $"Aplaza un mes la revisión {r.Indice}: efecto desde el {r.FechaEfecto:dd/MM/yyyy}");
            return true;
        });

    /// <summary>
    /// Cambia el porcentaje (queda como escrito a mano) y recalcula desde los precios anteriores. Si ya estaba aplicada, cambia los precios
    /// de la programada y devuelve las facturas emitidas con el precio de antes; en YaAvisadas, las avisadas, para ofrecer reenviar.
    /// </summary>
    public Task<Resultado<ResultadoRevisiones>> ModificarIncrementoAsync(IReadOnlyCollection<int> ids, decimal porcentaje, Actor actor) =>
        AccionAsync(ids, actor, async (s, r, p, ahora, res) =>
        {
            if (r.Estado == EstadosRevision.Aplazada) { res.Incidencias.Add($"{RepositorioRevisiones.Rotulo(r)}: está aplazada un año."); return false; }
            var anterior = r.Porcentaje;
            r.Porcentaje = porcentaje;
            r.PorcentajeManual = true;
            r.MesIndice = null;
            if (r.Estado == EstadosRevision.Aplicada)
            {
                var nuevas = new List<LineaRevisionGuardada>();
                foreach (var l in r.Lineas)
                {
                    var precio = l.Revisa ? CalculoRevision.NuevoPrecio(l.PrecioAnterior, porcentaje) : l.PrecioAnterior;
                    if (l.Revisa && p.Plantilla.Lineas.FirstOrDefault(x => x.NumeroLinea == l.NumeroLinea) is { } actual && actual.PrecioUnitario == l.PrecioNuevo)
                        await RepositorioRevisiones.CambiarPrecioAsync(s, p, l.NumeroLinea, precio);
                    nuevas.Add(l with { PrecioNuevo = precio });
                }
                r.Lineas.Clear();
                r.Lineas.AddRange(nuevas);
                res.Facturas.AddRange(await RepositorioRevisiones.FacturasDesdeAsync(s, p.IdFacturaProgramada, r.IdFacturaAplicada));
                p.Anotar(ahora, actor.Nombre, $"Cambia el incremento de la revisión {r.Indice} aplicada a {CalculoRevision.TextoPorcentaje(porcentaje)}");
            }
            else RepositorioRevisiones.RecalcularLineas(r, p);
            if (r.FechaAviso is not null) res.Avisadas.Add(r.IdRevisionRenta);
            r.Anotar(ahora, actor.Nombre, $"Incremento cambiado a mano de {(anterior is decimal a ? CalculoRevision.TextoPorcentaje(a) : "sin porcentaje")} a {CalculoRevision.TextoPorcentaje(porcentaje)}.");
            return true;
        });

    /// <summary>Cambia la marca «Revisa» de una línea solo para esta revisión (pendiente).</summary>
    public Task<Resultado<ResultadoRevisiones>> CambiarRevisaAsync(int idRevision, int numeroLinea, bool revisa, Actor actor) =>
        AccionAsync([idRevision], actor, async (s, r, p, ahora, res) =>
        {
            if (!r.Pendiente) { res.Incidencias.Add($"{RepositorioRevisiones.Rotulo(r)}: ya está {r.TextoEstado.ToLowerInvariant()}; para cambiar sus importes usa «Modificar incremento…»."); return false; }
            var i = r.Lineas.FindIndex(l => l.NumeroLinea == numeroLinea);
            if (i < 0) { res.Incidencias.Add($"{RepositorioRevisiones.Rotulo(r)}: la línea {numeroLinea} ya no existe en la programada."); return false; }
            if (p.Plantilla.Lineas.FirstOrDefault(l => l.NumeroLinea == numeroLinea) is { EsSuplido: true })
            { res.Incidencias.Add("Los suplidos nunca se revisan."); return false; }
            r.Lineas[i] = r.Lineas[i] with { Revisa = revisa };
            RepositorioRevisiones.RecalcularLineas(r, p);
            r.Anotar(ahora, actor.Nombre, $"Línea {numeroLinea} {(revisa ? "se revisa" : "no se revisa")} en esta revisión.");
            await Task.CompletedTask;
            return true;
        });

    /// <summary>
    /// Revisión vigente de cada programada para las acciones desde Facturas programadas: la pendiente de su próxima revisión (la crea si
    /// la programada tiene índice y no está preparada aún) o, si no, la última aplicada. Las que no tienen devuelven incidencia.
    /// </summary>
    public Task<(IReadOnlyList<int> Ids, IReadOnlyList<string> Incidencias)> VigentesAsync(IReadOnlyCollection<int> idsProgramadas, Actor actor) =>
        _bd.EnTransaccionAsync(async s =>
        {
            var ids = new List<int>();
            var incidencias = new List<string>();
            foreach (var idp in idsProgramadas)
            {
                var p = await RepositorioProgramadas.CargarAsync(s, idp);
                if (p is null) { incidencias.Add($"{FacturaProgramada.RotuloDe(idp)}: ya no existe."); continue; }
                var revisiones = await RepositorioRevisiones.DeProgramadaAsync(s, idp);
                var vigente = revisiones.Where(r => r.Pendiente).OrderBy(r => r.FechaRevision).FirstOrDefault();
                if (vigente is null && p.FechaProximaRevision is DateTime proxima && proxima.Date <= Hoy.AddDays(CalculoRevision.DiasPreparacion))
                    vigente = await RepositorioRevisiones.AsegurarAsync(s, p, actor.Nombre, _reloj.Ahora);
                vigente ??= revisiones.OrderByDescending(r => r.FechaRevision).FirstOrDefault();
                if (vigente is null)
                {
                    incidencias.Add(IndicesRevision.Normalizar(p.IndiceRevision) is null
                        ? $"{p.Rotulo}: no tiene revisión IPC/IRAV; elige el índice y la próxima revisión en su ficha."
                        : $"{p.Rotulo}: su próxima revisión ({p.FechaProximaRevision:dd/MM/yyyy}) aún no está preparada; se prepara 50 días antes.");
                    continue;
                }
                ids.Add(vigente.IdRevisionRenta);
            }
            return ((IReadOnlyList<int>)ids, (IReadOnlyList<string>)incidencias);
        });

    // ---------- común ----------

    private sealed class Acumulado
    {
        public List<string> Facturas { get; } = [];
        public List<string> Incidencias { get; } = [];
        public List<int> Avisadas { get; } = [];
    }

    /// <summary>
    /// Aplica una acción a cada revisión en su propia transacción (una que falla no impide las demás): carga la revisión y su
    /// programada, ejecuta y guarda las dos con concurrencia optimista.
    /// </summary>
    private async Task<Resultado<ResultadoRevisiones>> AccionAsync(IReadOnlyCollection<int> ids, Actor actor,
        Func<ISesionDatos, RevisionRenta, FacturaProgramada, DateTime, Acumulado, Task<bool>> accion)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return Resultado<ResultadoRevisiones>.Fallo(SinPermiso());
        if (ids.Count == 0)
            return Resultado<ResultadoRevisiones>.Fallo(new Error("Revisiones.SinSeleccion", "No hay ninguna revisión elegida.", null, null, "Selecciona una o varias en la lista."));
        var acumulado = new Acumulado();
        var cambiadas = 0;
        foreach (var id in ids.Distinct())
        {
            try
            {
                var hecho = await _bd.EnTransaccionAsync(async s =>
                {
                    var r = await RepositorioRevisiones.CargarAsync(s, id);
                    if (r is null) { acumulado.Incidencias.Add(NoExiste(id).Mensaje); return false; }
                    var p = await RepositorioProgramadas.CargarAsync(s, r.IdFacturaProgramada);
                    if (p is null) { acumulado.Incidencias.Add($"{FacturaProgramada.RotuloDe(r.IdFacturaProgramada)}: la programada ya no existe."); return false; }
                    var ahora = _reloj.Ahora;
                    var version = p.Version;
                    var historial = p.Historial;
                    var proxima = p.FechaProximaRevision;
                    var precios = p.Plantilla.Lineas.Select(l => l.PrecioUnitario).ToList();
                    r.Operador = actor.Nombre;
                    if (!await accion(s, r, p, ahora, acumulado)) return false;
                    await RepositorioRevisiones.ActualizarAsync(s, r, RepositorioRevisiones.Rotulo(r));
                    if (p.Historial != historial || p.FechaProximaRevision != proxima || !precios.SequenceEqual(p.Plantilla.Lineas.Select(l => l.PrecioUnitario)))
                    {
                        p.Version = version;
                        await RepositorioRevisiones.GuardarProgramadaAsync(s, p);
                    }
                    return true;
                });
                if (hecho) cambiadas++;
            }
            catch (ConflictoConcurrenciaException)
            {
                acumulado.Incidencias.Add($"La revisión {id}: otro operador la ha cambiado a la vez; actualiza la lista y repítelo.");
            }
        }
        return Resultado<ResultadoRevisiones>.Correcto(new ResultadoRevisiones(cambiadas, acumulado.Facturas.Distinct().ToList(), acumulado.Incidencias, acumulado.Avisadas));
    }

    private static Error NoExiste(int id) => new("Revisiones.NoExiste", $"La revisión {id} ya no existe.", null, "Otro operador ha borrado su programada.", "Actualiza la lista.");
}
