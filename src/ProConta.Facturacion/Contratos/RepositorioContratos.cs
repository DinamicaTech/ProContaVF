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
                f.EnteroNulo("GarantiaMensualidades") ?? 0, ConceptoGasto.Leer(f.Texto("ConceptosArrendatario")), f.Entero("Orden")));
        var bloques = await s.ConsultarAsync("SELECT IdBloqueContrato, Codigo, Titulo, Orden FROM BloquesContrato ORDER BY Orden",
            f => new BloqueContrato(f.Entero("IdBloqueContrato"), (f.Texto("Codigo") ?? "").Trim(), f.Texto("Titulo") ?? "", f.Entero("Orden")));
        var clausulas = await s.ConsultarAsync(
            "SELECT * FROM ClausulasContrato WHERE EstaActiva = True ORDER BY IdBloqueContrato, Orden",
            f => new ClausulaBiblioteca(f.Entero("IdClausulaContrato"), (f.Texto("Codigo") ?? "").Trim(), f.Entero("IdBloqueContrato"),
                (f.Texto("Clase") ?? ClasesClausula.Fija).Trim().ToUpperInvariant(), f.Texto("Nombre") ?? "", f.Texto("Texto") ?? "", Lista(f.Texto("Tipos")),
                Nulo(f.Texto("Condicion")), f.Logico("MarcadaPorDefecto"), f.Entero("Orden")));
        return new BibliotecaContratos(tipos, bloques, clausulas);
    }

    private const string Columnas =
        "IdSociedad, IdTipoContrato, IdActivo, Estado, LugarFirma, FechaFirma, FechaInicio, DuracionAnios, FechaVencimiento, MesesObligado, DiasPreaviso, " +
        "DiasAvisoNoProrroga, Renta, FormaDePago, Indice, ConIva, PorcentajeIva, PorcentajeRetencion, ConceptosArrendatario, FianzaMensualidades, " +
        "GarantiaMensualidades, Actividad, Ocupantes, Juzgado, CrearProgramada, Notas";

    private static object?[] Valores(ContratoAlquiler c) =>
    [
        c.IdSociedad, c.IdTipoContrato, c.IdActivo, c.Estado, Nulo(c.LugarFirma), c.FechaFirma?.Date, c.FechaInicio?.Date, (short?)c.DuracionAnios,
        c.FechaVencimiento, (short?)c.MesesObligado, (short?)c.DiasPreaviso, (short?)c.DiasAvisoNoProrroga, c.Renta, c.FormaDePago, Nulo(c.Indice), c.ConIva,
        c.PorcentajeIva, c.PorcentajeRetencion, Nulo(ConceptoGasto.Escribir(c.ConceptosArrendatario)), (short)c.FianzaMensualidades, (short)c.GarantiaMensualidades,
        Nulo(c.Actividad), (short?)c.Ocupantes, Nulo(c.Juzgado), c.CrearProgramada, Nulo(c.Notas),
    ];

    public static async Task<int> InsertarAsync(ISesionDatos s, ContratoAlquiler c, DateTime ahora, string operador)
    {
        await s.EjecutarAsync(
            $"INSERT INTO ContratosAlquiler ({Columnas}, GeneradoComoBorrador, FechaAlta, OperadorAlta, Version) VALUES ({string.Join(", ", Enumerable.Repeat("?", 26))}, False, ?, ?, 0)",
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
    }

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
        }, id);
        if (c is null) return null;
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
            "c.FechaGeneracion, c.GeneradoComoBorrador FROM (ContratosAlquiler AS c INNER JOIN TiposContrato AS t ON c.IdTipoContrato = t.IdTipoContrato) " +
            "LEFT JOIN Activos AS a ON c.IdActivo = a.IdActivo WHERE c.IdSociedad = ? ORDER BY c.FechaInicio DESC, c.IdContratoAlquiler DESC",
            f => new ResumenContrato(f.Entero("IdContratoAlquiler"), f.Texto("Tipo") ?? "", "", f.Texto("Activo") ?? "", f.FechaNula("FechaInicio"),
                f.FechaNula("FechaVencimiento"), f.DecimalNulo("Renta"), (f.Texto("Estado") ?? "").Trim(), f.EnteroNulo("IdFacturaProgramada"),
                f.FechaNula("FechaGeneracion"), f.Logico("GeneradoComoBorrador")), idSociedad);
        var nombres = (await s.ConsultarAsync(
                "SELECT p.IdContratoAlquiler, t.Nombre FROM (ContratosAlquilerPersonas AS p INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero) " +
                "INNER JOIN ContratosAlquiler AS c ON p.IdContratoAlquiler = c.IdContratoAlquiler WHERE c.IdSociedad = ? AND p.Papel = ? ORDER BY p.IdContratoAlquiler, p.Orden",
                f => (f.Entero("IdContratoAlquiler"), (f.Texto("Nombre") ?? "").Trim()), idSociedad, PapelesContrato.Arrendatario))
            .GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => string.Join("; ", g.Select(x => x.Item2)));
        return filas.Select(r => r with { Arrendatarios = nombres.GetValueOrDefault(r.Id, "") }).ToList();
    }
}
