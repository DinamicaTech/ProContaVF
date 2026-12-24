using ProConta.Datos.Persistencia;

namespace ProConta.Facturacion.Contratos;

/// <summary>Lectura y escritura de los contratos de alquiler y de su biblioteca (facturacion/contratos).</summary>
internal static class RepositorioContratos
{
    private static string? Nulo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static IReadOnlyList<string> Lista(string? s) => (s ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static async Task<BibliotecaContratos> BibliotecaAsync(ISesionDatos s)
    {
        var tipos = await s.ConsultarAsync(
            "SELECT * FROM TiposContrato WHERE EstaActivo = True ORDER BY Orden, Nombre",
            f => new TipoContrato(f.Entero("IdTipoContrato"), (f.Texto("Codigo") ?? "").Trim(), f.Texto("Nombre") ?? "", f.Texto("Titulo") ?? "",
                f.Texto("ElInmueble") ?? "el inmueble", f.Texto("UsoManifiestan") ?? "", Lista(f.Texto("TiposActivo")),
                f.EnteroNulo("DuracionAnios") ?? 0, f.EnteroNulo("MesesObligado") ?? 0, f.EnteroNulo("DiasPreaviso") ?? 0, f.EnteroNulo("DiasAvisoNoProrroga") ?? 0,
                (f.Texto("ClaseFormaPago") ?? "").Trim().ToUpperInvariant(), (f.Texto("Indice") ?? "").Trim().ToUpperInvariant(), f.Logico("ConIva"),
                f.DecimalNulo("PorcentajeIva") ?? 0m, f.DecimalNulo("PorcentajeRetencion") ?? 0m, f.EnteroNulo("FianzaMensualidades") ?? 0,
                f.EnteroNulo("GarantiaMensualidades") ?? 0, ConceptoGasto.Leer(f.Texto("ConceptosArrendatario")), f.Entero("Orden"), f.Logico("EsBaja"),
                f.EnteroNulo("IdTipoBaja")));
        var bloques = await s.ConsultarAsync("SELECT IdBloqueContrato, IdTipoContrato, Codigo, Titulo, Orden, Especial FROM BloquesContrato ORDER BY IdTipoContrato, Orden",
            f => new BloqueContrato(f.Entero("IdBloqueContrato"), f.Entero("IdTipoContrato"), (f.Texto("Codigo") ?? "").Trim(), f.Texto("Titulo") ?? "", f.Entero("Orden"),
                Nulo(f.Texto("Especial"))?.ToUpperInvariant()));
        var clausulas = await s.ConsultarAsync(
            "SELECT * FROM ClausulasContrato WHERE EstaActiva = True ORDER BY IdBloqueContrato, Orden",
            f => new ClausulaBiblioteca(f.Entero("IdClausulaContrato"), (f.Texto("Codigo") ?? "").Trim(), f.Entero("IdBloqueContrato"),
                (f.Texto("Clase") ?? ClasesClausula.Fija).Trim().ToUpperInvariant(), f.Texto("Nombre") ?? "", f.Texto("Texto") ?? "",
                Nulo(f.Texto("Condicion")), f.Logico("MarcadaPorDefecto"), f.Entero("Orden")));
        return new BibliotecaContratos(tipos, bloques, clausulas);
    }

    // ---------- mantenimiento de tipos, secciones y cláusulas (propietario 2026-12-10 10:12 y 10:17) ----------

    /// <summary>Código libre dentro de su ámbito a partir de un texto: «Pactos particulares» → «pactos-particul», «pactos-particul2»…</summary>
    internal static string CodigoLibre(string texto, IEnumerable<string> usados, int maximo = 20)
    {
        var limpio = new string(Normalizar(texto).Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-');
        while (limpio.Contains("--", StringComparison.Ordinal)) limpio = limpio.Replace("--", "-", StringComparison.Ordinal);
        if (limpio.Length == 0) limpio = "x";
        var set = usados.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var baseCodigo = limpio.Length > maximo - 3 ? limpio[..(maximo - 3)].TrimEnd('-') : limpio;
        if (!set.Contains(baseCodigo)) return baseCodigo;
        for (var n = 2; ; n++) if (!set.Contains(baseCodigo + n)) return baseCodigo + n;
    }

    /// <summary>Texto sin acentos y en minúsculas, para comparar nombres de sección.</summary>
    internal static string Normalizar(string texto)
    {
        var d = (texto ?? "").Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string(d.Where(ch => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray())
            .Normalize(System.Text.NormalizationForm.FormC);
    }

    public static async Task<int> InsertarSeccionAsync(ISesionDatos s, int idTipo, string titulo, string? especial = null, int? orden = null)
    {
        var usados = await s.ConsultarAsync("SELECT Codigo FROM BloquesContrato WHERE IdTipoContrato = ?", f => (f.Texto("Codigo") ?? "").Trim(), idTipo);
        var o = orden ?? Convert.ToInt32(await s.EscalarAsync("SELECT MAX(Orden) FROM BloquesContrato WHERE IdTipoContrato = ?", idTipo) is { } m and not DBNull ? m : 0) + 1;
        await s.EjecutarAsync("INSERT INTO BloquesContrato (IdTipoContrato, Codigo, Titulo, Orden, Especial) VALUES (?, ?, ?, ?, ?)",
            idTipo, CodigoLibre(titulo, usados), titulo.Trim(), (short)o, especial);
        return await s.UltimoIdAsync();
    }

    public static async Task<int> InsertarClausulaAsync(ISesionDatos s, ClausulaBiblioteca c, string? codigo = null)
    {
        var usados = await s.ConsultarAsync("SELECT Codigo FROM ClausulasContrato WHERE IdBloqueContrato = ?", f => (f.Texto("Codigo") ?? "").Trim(), c.IdBloque);
        var orden = Convert.ToInt32(await s.EscalarAsync("SELECT MAX(Orden) FROM ClausulasContrato WHERE IdBloqueContrato = ?", c.IdBloque) is { } m and not DBNull ? m : 0) + 1;
        await s.EjecutarAsync(
            "INSERT INTO ClausulasContrato (Codigo, IdBloqueContrato, Clase, Nombre, Texto, Condicion, MarcadaPorDefecto, Orden, EstaActiva, Provisional) VALUES (?, ?, ?, ?, ?, ?, ?, ?, True, False)",
            codigo is not null && !usados.Contains(codigo, StringComparer.OrdinalIgnoreCase) ? codigo : CodigoLibre(c.Nombre, usados), c.IdBloque, c.Clase,
            Recortar(c.Nombre, 120), c.Texto, Nulo(c.Condicion), c.MarcadaPorDefecto, (short)(c.Orden > 0 && codigo is not null ? c.Orden : orden));
        return await s.UltimoIdAsync();
    }

    private static string Recortar(string? s, int n) => (s ?? "").Trim() is var t && t.Length > n ? t[..n] : (s ?? "").Trim();

    /// <summary>
    /// Copia de un tipo para un tipo nuevo: sus valores por defecto, todas sus secciones y cláusulas (activas), o solo las tres especiales vacías…
    /// Devuelve el Id del tipo nuevo. La copia es independiente: cambiarla no cambia el original.
    /// </summary>
    public static async Task<int> CrearTipoAsync(ISesionDatos s, string nombre, int? idBase, bool copiarClausulas)
    {
        var usados = await s.ConsultarAsync("SELECT Codigo FROM TiposContrato", f => (f.Texto("Codigo") ?? "").Trim());
        var codigo = CodigoLibre(nombre, usados);
        var orden = Convert.ToInt32(await s.EscalarAsync("SELECT MAX(Orden) FROM TiposContrato") is { } m and not DBNull ? m : 0) + 1;
        if (idBase is int b)
            await s.EjecutarAsync(
                "INSERT INTO TiposContrato (Codigo, Nombre, Titulo, ElInmueble, UsoManifiestan, TiposActivo, DuracionAnios, MesesObligado, DiasPreaviso, DiasAvisoNoProrroga, " +
                "ClaseFormaPago, Indice, ConIva, PorcentajeIva, PorcentajeRetencion, FianzaMensualidades, GarantiaMensualidades, ConceptosArrendatario, Orden, EstaActivo, EsBaja, IdTipoBaja) " +
                "SELECT ?, ?, Titulo, ElInmueble, UsoManifiestan, TiposActivo, DuracionAnios, MesesObligado, DiasPreaviso, DiasAvisoNoProrroga, ClaseFormaPago, Indice, ConIva, " +
                "PorcentajeIva, PorcentajeRetencion, FianzaMensualidades, GarantiaMensualidades, ConceptosArrendatario, ?, True, EsBaja, IdTipoBaja FROM TiposContrato WHERE IdTipoContrato = ?",
                codigo, Recortar(nombre, 60), (short)orden, b);
        else
            await s.EjecutarAsync(
                "INSERT INTO TiposContrato (Codigo, Nombre, Titulo, ElInmueble, UsoManifiestan, TiposActivo, DuracionAnios, MesesObligado, DiasPreaviso, DiasAvisoNoProrroga, " +
                "ClaseFormaPago, Indice, ConIva, PorcentajeIva, PorcentajeRetencion, FianzaMensualidades, GarantiaMensualidades, ConceptosArrendatario, Orden, EstaActivo) " +
                "VALUES (?, ?, ?, 'el objeto', '', '', 1, 0, 30, 30, 'TRANSFERENCIA', NULL, False, 0, 0, 0, 0, NULL, ?, True)",
                codigo, Recortar(nombre, 60), Recortar("Contrato de " + nombre.Trim().ToLowerInvariant(), 150), (short)orden);
        var id = await s.UltimoIdAsync();

        if (idBase is int origen && copiarClausulas)
        {
            var secciones = await s.ConsultarAsync("SELECT IdBloqueContrato, Codigo, Titulo, Orden, Especial FROM BloquesContrato WHERE IdTipoContrato = ? ORDER BY Orden",
                f => (Id: f.Entero("IdBloqueContrato"), Codigo: (f.Texto("Codigo") ?? "").Trim(), Titulo: f.Texto("Titulo") ?? "", Orden: f.Entero("Orden"), Especial: Nulo(f.Texto("Especial"))), origen);
            foreach (var sec in secciones)
            {
                await s.EjecutarAsync("INSERT INTO BloquesContrato (IdTipoContrato, Codigo, Titulo, Orden, Especial) VALUES (?, ?, ?, ?, ?)", id, sec.Codigo, sec.Titulo, (short)sec.Orden, sec.Especial);
                var nueva = await s.UltimoIdAsync();
                await s.EjecutarAsync(
                    "INSERT INTO ClausulasContrato (Codigo, IdBloqueContrato, Clase, Nombre, Texto, Condicion, MarcadaPorDefecto, Orden, EstaActiva, Provisional) " +
                    "SELECT Codigo, ?, Clase, Nombre, Texto, Condicion, MarcadaPorDefecto, Orden, True, Provisional FROM ClausulasContrato WHERE IdBloqueContrato = ? AND EstaActiva = True",
                    nueva, sec.Id);
            }
        }
        else
        {
            // Solo las tres del principio, con su texto de partida (título, partes y manifiestan) para que el documento no salga vacío.
            var titulo = await InsertarSeccionAsync(s, id, "Título", SeccionesEspeciales.Titulo, 0);
            var reunidos = await InsertarSeccionAsync(s, id, "Reunidos", SeccionesEspeciales.Reunidos, 0);
            var manifiestan = await InsertarSeccionAsync(s, id, "Manifiestan", SeccionesEspeciales.Manifiestan, 0);
            foreach (var (bloque, cod, nom, texto) in ClausulasIniciales(titulo, reunidos, manifiestan))
                await InsertarClausulaAsync(s, new ClausulaBiblioteca(0, cod, bloque, ClasesClausula.Fija, nom, texto, null, true, 0), cod);
        }
        return id;
    }

    /// <summary>Texto de partida de las tres secciones del principio en un tipo nuevo «solo con Título, Reunidos y Manifiestan».</summary>
    internal static IEnumerable<(int Bloque, string Codigo, string Nombre, string Texto)> ClausulasIniciales(int titulo, int reunidos, int manifiestan) =>
    [
        (titulo, "TIT-TITULO", "Título del contrato", "{TituloContrato}"),
        (titulo, "TIT-LUGAR", "Lugar y fecha de firma", "En {LugarFirma}, a {FechaFirmaLarga}."),
        (reunidos, "REU-ARRENDADOR", "La sociedad", "De una parte, {NombreArrendador}, con NIF {NifArrendador} y domicilio en {DomicilioArrendador}, representada por {FirmanteArrendador}, con {IdentidadFirmanteArrendador}."),
        (reunidos, "REU-FIRMANTE", "Cada firmante", "Y de otra parte, {Firmante.Comparecencia}."),
        (reunidos, "REU-AVALISTA", "Cada avalista", "Y {Avalista.Comparecencia}, en calidad de **avalista** (fiador solidario)."),
        (reunidos, "REU-CAPACIDAD", "Capacidad", "Las partes se reconocen capacidad legal para firmar este contrato."),
        (manifiestan, "MAN-ACUERDO", "Acuerdo", "Que ambas partes acuerdan firmar este contrato con las siguientes"),
    ];

    private const string Columnas =
        "IdSociedad, IdTipoContrato, IdActivo, Estado, LugarFirma, FechaFirma, FechaInicio, DuracionAnios, FechaVencimiento, MesesObligado, DiasPreaviso, " +
        "DiasAvisoNoProrroga, Renta, FormaDePago, Indice, ConIva, PorcentajeIva, PorcentajeRetencion, ConceptosArrendatario, FianzaMensualidades, " +
        "GarantiaMensualidades, Actividad, Ocupantes, Juzgado, CrearProgramada, Notas, IdContratoOrigen";

    private static object?[] Valores(ContratoAlquiler c) =>
    [
        c.IdSociedad, c.IdTipoContrato, c.IdActivo, c.Estado, Nulo(c.LugarFirma), c.FechaFirma?.Date, c.FechaInicio?.Date, (short?)c.DuracionAnios,
        c.FechaVencimiento, (short?)c.MesesObligado, (short?)c.DiasPreaviso, (short?)c.DiasAvisoNoProrroga, c.Renta, c.FormaDePago, Nulo(c.Indice), c.ConIva,
        c.PorcentajeIva, c.PorcentajeRetencion, Nulo(ConceptoGasto.Escribir(c.ConceptosArrendatario)), (short)c.FianzaMensualidades, (short)c.GarantiaMensualidades,
        Nulo(c.Actividad), (short?)c.Ocupantes, Nulo(c.Juzgado), c.CrearProgramada, Nulo(c.Notas), c.Baja?.IdContratoOrigen,
    ];

    public static async Task<int> InsertarAsync(ISesionDatos s, ContratoAlquiler c, DateTime ahora, string operador)
    {
        await s.EjecutarAsync(
            $"INSERT INTO ContratosAlquiler ({Columnas}, GeneradoComoBorrador, FechaAlta, OperadorAlta, Version) VALUES ({string.Join(", ", Enumerable.Repeat("?", 27))}, False, ?, ?, 0)",
            [.. Valores(c), ahora, operador]);
        c.Id = await s.UltimoIdAsync();
        c.Version = 0;
        c.FechaAlta = ahora;
        c.OperadorAlta = operador;
        await GuardarHijasAsync(s, c);
        return c.Id;
    }

    public static async Task ActualizarAsync(ISesionDatos s, ContratoAlquiler c, DateTime ahora, string operador)
    {
        var sets = string.Join(", ", Columnas.Split(',').Select(x => x.Trim() + " = ?"));
        await s.ActualizarConVersionAsync(
            $"UPDATE ContratosAlquiler SET {sets}, FechaModificacion = ?, OperadorModificacion = ?, Version = Version + 1 WHERE IdContratoAlquiler = ? AND Version = ?",
            c.Rotulo, [.. Valores(c), ahora, operador, c.Id, c.Version]);
        c.Version++;
        await s.EjecutarAsync("DELETE FROM ContratosAlquilerPersonas WHERE IdContratoAlquiler = ?", c.Id);
        await s.EjecutarAsync("DELETE FROM ContratosAlquilerClausulas WHERE IdContratoAlquiler = ?", c.Id);
        await s.EjecutarAsync("DELETE FROM ContratosAlquilerClausulasPropias WHERE IdContratoAlquiler = ?", c.Id);
        await GuardarHijasAsync(s, c);
    }

    private static async Task GuardarHijasAsync(ISesionDatos s, ContratoAlquiler c)
    {
        foreach (var papel in new[] { PapelesContrato.Arrendatario, PapelesContrato.Avalista })
        {
            short orden = 0;
            foreach (var p in c.Personas.Where(x => x.Papel == papel).DistinctBy(x => x.IdTercero))
                await s.EjecutarAsync("INSERT INTO ContratosAlquilerPersonas (IdContratoAlquiler, Papel, Orden, IdTercero, IdTerceroRepresentante) VALUES (?, ?, ?, ?, ?)",
                    c.Id, papel, ++orden, p.IdTercero, p.IdTerceroRepresentante);
        }
        foreach (var (id, marcada) in c.Marcadas)
            await s.EjecutarAsync("INSERT INTO ContratosAlquilerClausulas (IdContratoAlquiler, IdClausulaContrato, Marcada) VALUES (?, ?, ?)", c.Id, id, marcada);
        short o = 0;
        foreach (var p in c.Propias.Where(x => !string.IsNullOrWhiteSpace(x.Texto) || !string.IsNullOrWhiteSpace(x.Nombre)))
            await s.EjecutarAsync("INSERT INTO ContratosAlquilerClausulasPropias (IdContratoAlquiler, IdBloqueContrato, Orden, Nombre, Texto) VALUES (?, ?, ?, ?, ?)",
                c.Id, p.IdBloque, ++o, Nulo(p.Nombre), p.Texto ?? "");
        if (c.Baja is { } b) await GuardarBajaAsync(s, c.Id, b);
    }

    /// <summary>Los datos de la baja que edita la ficha; lo que deja la confirmación (fechas, programada, tarea) no se toca aquí.</summary>
    private static async Task GuardarBajaAsync(ISesionDatos s, int id, DatosBaja b)
    {
        object?[] valores =
        [
            b.FechaEfecto?.Date, b.Motivo, Nulo(b.MotivoTexto), b.ConContinuidad, b.ConDesperfectos, Nulo(b.Desperfectos), b.ImportePendiente, Nulo(b.ConceptoPendiente),
            b.ImporteFianza, b.DestinoFianza, b.ImporteRetenido, Nulo(b.MotivoRetencion), Nulo(b.IbanDevolucion), (short?)b.DiasDevolucion, b.UltimoMes,
        ];
        var existe = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ContratosAlquilerBajas WHERE IdContratoAlquiler = ?", id)) > 0;
        if (existe)
            await s.EjecutarAsync(
                "UPDATE ContratosAlquilerBajas SET FechaEfecto = ?, Motivo = ?, MotivoTexto = ?, ConContinuidad = ?, ConDesperfectos = ?, Desperfectos = ?, ImportePendiente = ?, " +
                "ConceptoPendiente = ?, ImporteFianza = ?, DestinoFianza = ?, ImporteRetenido = ?, MotivoRetencion = ?, IbanDevolucion = ?, DiasDevolucion = ?, UltimoMes = ? " +
                "WHERE IdContratoAlquiler = ?", [.. valores, id]);
        else
            await s.EjecutarAsync(
                "INSERT INTO ContratosAlquilerBajas (FechaEfecto, Motivo, MotivoTexto, ConContinuidad, ConDesperfectos, Desperfectos, ImportePendiente, ConceptoPendiente, ImporteFianza, " +
                "DestinoFianza, ImporteRetenido, MotivoRetencion, IbanDevolucion, DiasDevolucion, UltimoMes, ProgramadaPausadaPorBaja, IdContratoAlquiler) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, False, ?)", [.. valores, id]);
    }

    public static Task<DatosBaja?> CargarBajaAsync(ISesionDatos s, int id, int idOrigen) =>
        s.ConsultarPrimeroAsync("SELECT * FROM ContratosAlquilerBajas WHERE IdContratoAlquiler = ?", f => new DatosBaja
        {
            IdContratoOrigen = idOrigen,
            FechaEfecto = f.FechaNula("FechaEfecto"),
            Motivo = (f.Texto("Motivo") ?? "RENUNCIA").Trim().ToUpperInvariant(),
            MotivoTexto = f.Texto("MotivoTexto"),
            ConContinuidad = f.Logico("ConContinuidad"),
            ConDesperfectos = f.Logico("ConDesperfectos"),
            Desperfectos = f.Texto("Desperfectos"),
            ImportePendiente = f.DecimalNulo("ImportePendiente"),
            ConceptoPendiente = f.Texto("ConceptoPendiente"),
            ImporteFianza = f.DecimalNulo("ImporteFianza"),
            DestinoFianza = (f.Texto("DestinoFianza") ?? DestinosFianza.Devolucion).Trim().ToUpperInvariant(),
            ImporteRetenido = f.DecimalNulo("ImporteRetenido"),
            MotivoRetencion = f.Texto("MotivoRetencion"),
            IbanDevolucion = f.Texto("IbanDevolucion"),
            DiasDevolucion = f.EnteroNulo("DiasDevolucion"),
            UltimoMes = (f.Texto("UltimoMes") ?? UltimoMesBaja.Completo).Trim().ToUpperInvariant(),
            FechaConfirmacion = f.FechaNula("FechaConfirmacion"),
            OperadorConfirmacion = f.Texto("OperadorConfirmacion"),
            ProgramadaFechaFinAnterior = f.FechaNula("ProgramadaFechaFinAnterior"),
            ProgramadaPausadaPorBaja = f.Logico("ProgramadaPausadaPorBaja"),
            EstadoOrigenAnterior = f.Texto("EstadoOrigenAnterior")?.Trim(),
            IdTareaFianza = f.EnteroNulo("IdTareaFianza"),
            ResultadoConfirmacion = f.Texto("ResultadoConfirmacion"),
        }, id);

    public static async Task<ContratoAlquiler?> CargarAsync(ISesionDatos s, int id)
    {
        var c = await s.ConsultarPrimeroAsync("SELECT * FROM ContratosAlquiler WHERE IdContratoAlquiler = ?", f => new ContratoAlquiler
        {
            Id = f.Entero("IdContratoAlquiler"),
            IdSociedad = (f.Texto("IdSociedad") ?? "").Trim(),
            IdTipoContrato = f.Entero("IdTipoContrato"),
            IdActivo = f.EnteroNulo("IdActivo"),
            Estado = (f.Texto("Estado") ?? EstadosContrato.Borrador).Trim(),
            LugarFirma = f.Texto("LugarFirma"),
            FechaFirma = f.FechaNula("FechaFirma"),
            FechaInicio = f.FechaNula("FechaInicio"),
            DuracionAnios = f.EnteroNulo("DuracionAnios"),
            MesesObligado = f.EnteroNulo("MesesObligado"),
            DiasPreaviso = f.EnteroNulo("DiasPreaviso"),
            DiasAvisoNoProrroga = f.EnteroNulo("DiasAvisoNoProrroga"),
            Renta = f.DecimalNulo("Renta"),
            FormaDePago = f.EnteroNulo("FormaDePago") is int fp ? (byte)fp : null,
            Indice = (f.Texto("Indice") ?? "").Trim().ToUpperInvariant(),
            ConIva = f.Logico("ConIva"),
            PorcentajeIva = f.DecimalNulo("PorcentajeIva") ?? 0m,
            PorcentajeRetencion = f.DecimalNulo("PorcentajeRetencion") ?? 0m,
            ConceptosArrendatario = [.. ConceptoGasto.Leer(f.Texto("ConceptosArrendatario"))],
            FianzaMensualidades = f.EnteroNulo("FianzaMensualidades") ?? 0,
            GarantiaMensualidades = f.EnteroNulo("GarantiaMensualidades") ?? 0,
            Actividad = f.Texto("Actividad"),
            Ocupantes = f.EnteroNulo("Ocupantes"),
            Juzgado = f.Texto("Juzgado"),
            CrearProgramada = f.Logico("CrearProgramada"),
            IdFacturaProgramada = f.EnteroNulo("IdFacturaProgramada"),
            DocumentoGenerado = f.Texto("DocumentoGenerado"),
            FechaGeneracion = f.FechaNula("FechaGeneracion"),
            OperadorGeneracion = f.Texto("OperadorGeneracion"),
            GeneradoComoBorrador = f.Logico("GeneradoComoBorrador"),
            IdDocumento = f.EnteroNulo("IdDocumento"),
            Notas = f.Texto("Notas"),
            FechaAlta = f.FechaNula("FechaAlta"),
            OperadorAlta = f.Texto("OperadorAlta"),
            Version = f.Entero("Version"),
            FechaBaja = f.FechaNula("FechaBaja"),
            Baja = f.EnteroNulo("IdContratoOrigen") is int origen ? new DatosBaja { IdContratoOrigen = origen } : null,
        }, id);
        if (c is null) return null;
        if (c.Baja is { } vacia) c.Baja = await CargarBajaAsync(s, id, vacia.IdContratoOrigen) ?? vacia;
        c.Personas = [.. await s.ConsultarAsync("SELECT Papel, IdTercero, IdTerceroRepresentante FROM ContratosAlquilerPersonas WHERE IdContratoAlquiler = ? ORDER BY Papel DESC, Orden",
            f => new PersonaContrato((f.Texto("Papel") ?? "").Trim(), f.Entero("IdTercero"), f.EnteroNulo("IdTerceroRepresentante")), id)];
        c.Marcadas = (await s.ConsultarAsync("SELECT IdClausulaContrato, Marcada FROM ContratosAlquilerClausulas WHERE IdContratoAlquiler = ?",
            f => (f.Entero("IdClausulaContrato"), f.Logico("Marcada")), id)).ToDictionary(x => x.Item1, x => x.Item2);
        c.Propias = [.. await s.ConsultarAsync("SELECT IdBloqueContrato, Nombre, Texto FROM ContratosAlquilerClausulasPropias WHERE IdContratoAlquiler = ? ORDER BY Orden",
            f => new ClausulaPropia(f.Entero("IdBloqueContrato"), f.Texto("Nombre") ?? "", f.Texto("Texto") ?? ""), id)];
        return c;
    }

    public static async Task<IReadOnlyList<ResumenContrato>> ListarAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync(
            "SELECT c.IdContratoAlquiler, t.Nombre AS Tipo, a.Nombre AS Activo, c.FechaInicio, c.FechaVencimiento, c.Renta, c.Estado, c.IdFacturaProgramada, " +
            "c.FechaGeneracion, c.GeneradoComoBorrador, c.IdContratoOrigen, c.FechaBaja, b.FechaEfecto, b.FechaConfirmacion " +
            "FROM ((ContratosAlquiler AS c INNER JOIN TiposContrato AS t ON c.IdTipoContrato = t.IdTipoContrato) " +
            "LEFT JOIN Activos AS a ON c.IdActivo = a.IdActivo) LEFT JOIN ContratosAlquilerBajas AS b ON c.IdContratoAlquiler = b.IdContratoAlquiler " +
            "WHERE c.IdSociedad = ? ORDER BY c.FechaInicio DESC, c.IdContratoAlquiler DESC",
            f => new ResumenContrato(f.Entero("IdContratoAlquiler"), f.Texto("Tipo") ?? "", "", f.Texto("Activo") ?? "", f.FechaNula("FechaInicio"),
                f.FechaNula("FechaVencimiento"), f.DecimalNulo("Renta"), (f.Texto("Estado") ?? "").Trim(), f.EnteroNulo("IdFacturaProgramada"),
                f.FechaNula("FechaGeneracion"), f.Logico("GeneradoComoBorrador"), f.EnteroNulo("IdContratoOrigen"), f.FechaNula("FechaBaja"),
                f.FechaNula("FechaEfecto"), f.FechaNula("FechaConfirmacion") is not null), idSociedad);
        var nombres = (await s.ConsultarAsync(
                "SELECT p.IdContratoAlquiler, t.Nombre FROM (ContratosAlquilerPersonas AS p INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero) " +
                "INNER JOIN ContratosAlquiler AS c ON p.IdContratoAlquiler = c.IdContratoAlquiler WHERE c.IdSociedad = ? AND p.Papel = ? ORDER BY p.IdContratoAlquiler, p.Orden",
                f => (f.Entero("IdContratoAlquiler"), (f.Texto("Nombre") ?? "").Trim()), idSociedad, PapelesContrato.Arrendatario))
            .GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => string.Join("; ", g.Select(x => x.Item2)));
        var acuerdos = filas.Where(r => r.IdContratoOrigen is not null).GroupBy(r => r.IdContratoOrigen!.Value).ToDictionary(g => g.Key, g => g.Max(r => r.Id));
        return filas.Select(r => r with { Arrendatarios = nombres.GetValueOrDefault(r.Id, ""), IdAcuerdoBaja = acuerdos.TryGetValue(r.Id, out var ab) ? ab : null }).ToList();
    }
}
