using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Contratos;

/// <summary>Domicilio de un inmueble con los campos de la ficha de un tercero.</summary>
public sealed record DomicilioActivo(string Direccion, string? CodigoPostal, string? Poblacion, string? Provincia, string Pais);

/// <summary>Factura programada que se puede enlazar con un contrato ya vigente.</summary>
public sealed record ProgramadaElegible(int Id, string Cliente, string? Nif, string? Descripcion, decimal Importe, DateTime? FechaInicio, bool Activa,
    IReadOnlyList<int> Activos, int? IdContratoEnlazado)
{
    public string Rotulo => Programadas.FacturaProgramada.RotuloDe(Id);
    public string Texto => $"{Rotulo} · {Cliente} · {TextosContrato.Cifra(Importe)} €{(Activa ? "" : " · pausada")}{(IdContratoEnlazado is int c ? $" · ya enlazada con {ContratoAlquiler.RotuloDe(c)}" : "")}";
    public override string ToString() => Texto;
}

/// <summary>
/// Contratos ya firmados fuera del programa (facturacion/contratos/generacion/generar-contratos-a-partir-de-pdf): se adjunta el PDF firmado, que
/// pasa a ser el documento del contrato, y se enlaza la factura programada que ya existía, sin crear otra ni la primera factura.
/// </summary>
public sealed partial class ServicioContratos
{
    /// <summary>
    /// Domicilio del inmueble para la ficha de un tercero (generar-contratos-a-partir-de-pdf 2026-12-30): dirección como en el contrato, código postal,
    /// municipio, nombre de la provincia y España. Null si el activo no tiene dirección.
    /// </summary>
    public Task<DomicilioActivo?> DomicilioDelActivoAsync(int idActivo) => _bd.EjecutarAsync(s => s.ConsultarPrimeroAsync<DomicilioActivo?>(
        "SELECT i.* FROM ActivosInmuebles AS i WHERE i.IdActivo = ?",
        f => Direccion(f) is { } dir
            ? new DomicilioActivo(dir, Limpio(f.Texto("CodigoPostal")), Limpio(f.Texto("Municipio")) ?? Limpio(f.Texto("Localidad")),
                ProConta.Contabilidad.Modelos.TablasDomicilios.Provincia(Limpio(f.Texto("CodigoProvincia"))), "724")
            : null, idActivo));

    /// <summary>Tamaño máximo del PDF firmado (un escaneo de un contrato largo cabe de sobra).</summary>
    public const long TamanoMaximoFirmado = 50L * 1024 * 1024;

    /// <summary>
    /// Programadas de la sociedad que se pueden enlazar con el contrato: primero las de sus arrendatarios o su activo. Incluye las ya enlazadas con
    /// otro contrato, marcadas, para que se vea por qué no se pueden elegir.
    /// </summary>
    public Task<IReadOnlyList<ProgramadaElegible>> ProgramadasElegiblesAsync(ContratoAlquiler c) => _bd.EjecutarAsync<IReadOnlyList<ProgramadaElegible>>(async s =>
    {
        var filas = await s.ConsultarAsync(
            "SELECT p.IdFacturaProgramada, p.FechaInicio, p.Activa, p.Descripcion, cl.IdTercero, t.Nombre, t.NIF " +
            "FROM ((FacturasProgramadas AS p INNER JOIN SociedadesEjercicios AS se ON p.IdSociedadEjercicio = se.IdSociedadEjercicio) " +
            "LEFT JOIN Clientes AS cl ON p.IdCliente = cl.IdCliente) LEFT JOIN Terceros AS t ON cl.IdTercero = t.IdTercero WHERE se.IdSociedad = ?",
            f => (Id: f.Entero("IdFacturaProgramada"), Inicio: f.FechaNula("FechaInicio"), Activa: f.Logico("Activa"), Descripcion: f.Texto("Descripcion")?.Trim(),
                IdTercero: f.EnteroNulo("IdTercero"), Nombre: (f.Texto("Nombre") ?? "(sin cliente)").Trim(), Nif: f.Texto("NIF")?.Trim()), c.IdSociedad);
        var lineas = (await s.ConsultarAsync(
            "SELECT l.IdFacturaProgramada, l.Cantidad, l.PrecioUnitario, l.IdActivo FROM (LineasFacturasProgramadas AS l INNER JOIN FacturasProgramadas AS p " +
            "ON l.IdFacturaProgramada = p.IdFacturaProgramada) INNER JOIN SociedadesEjercicios AS se ON p.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE se.IdSociedad = ?",
            f => (Id: f.Entero("IdFacturaProgramada"), Importe: (f.DecimalNulo("Cantidad") ?? 1m) * (f.DecimalNulo("PrecioUnitario") ?? 0m), Activo: f.EnteroNulo("IdActivo")), c.IdSociedad))
            .ToLookup(x => x.Id);
        var enlazadas = (await s.ConsultarAsync("SELECT IdContratoAlquiler, IdFacturaProgramada FROM ContratosAlquiler WHERE IdFacturaProgramada IS NOT NULL",
            f => (Contrato: f.Entero("IdContratoAlquiler"), Programada: f.Entero("IdFacturaProgramada")))).Where(x => x.Contrato != c.Id)
            .GroupBy(x => x.Programada).ToDictionary(g => g.Key, g => g.First().Contrato);
        var personas = c.Personas.Select(p => p.IdTercero).ToHashSet();
        return filas.Select(f => new ProgramadaElegible(f.Id, f.Nombre, f.Nif, f.Descripcion, Math.Round(lineas[f.Id].Sum(l => l.Importe), 2, MidpointRounding.AwayFromZero),
                f.Inicio, f.Activa, lineas[f.Id].Select(l => l.Activo).OfType<int>().Distinct().ToList(), enlazadas.TryGetValue(f.Id, out var otro) ? otro : null))
            .OrderByDescending(p => (p.Activos.Contains(c.IdActivo ?? -1) ? 2 : 0) + (filas.Any(f => f.Id == p.Id && f.IdTercero is int t && personas.Contains(t)) ? 1 : 0))
            .ThenByDescending(p => p.Activa).ThenBy(p => p.Cliente, StringComparer.CurrentCultureIgnoreCase).ToList();
    });

    /// <summary>
    /// Enlaza el contrato guardado con una factura programada que ya existe (la de un contrato vigente): no se crea otra ni la primera factura. La
    /// programada tiene que ser de la misma sociedad y no estar enlazada con otro contrato.
    /// </summary>
    public async Task<Resultado> EnlazarProgramadaAsync(int id, int idProgramada, int versionLeida, Actor actor)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado.Fallo(SinPermisoFirmado(id, "enlazar la factura programada de un contrato"));
        var c = await CargarAsync(id);
        if (c is null) return Resultado.Fallo(NoExiste(id));
        if (c.EsBaja) return Resultado.Fallo(new Error("Contratos.BajaSinProgramada", $"{c.Rotulo} es un acuerdo de baja y no lleva factura programada.", c.Rotulo,
            "La programada es la del contrato que termina.", "Enlaza la programada en ese contrato."));
        var elegibles = await ProgramadasElegiblesAsync(c);
        var p = elegibles.FirstOrDefault(x => x.Id == idProgramada);
        if (p is null) return Resultado.Fallo(new Error("Contratos.ProgramadaNoExiste", $"No encuentro la factura programada {Programadas.FacturaProgramada.RotuloDe(idProgramada)} en esta empresa.", c.Rotulo,
            "No existe o es de otra empresa.", "Elige una de la lista de «Enlazar con la programada…»."));
        if (p.IdContratoEnlazado is int otro) return Resultado.Fallo(new Error("Contratos.ProgramadaEnlazada", $"La factura programada {p.Rotulo} ya está enlazada con el contrato {ContratoAlquiler.RotuloDe(otro)}.", c.Rotulo,
            "Una programada solo puede ser de un contrato.", $"Elige otra, o quita antes el enlace desde {ContratoAlquiler.RotuloDe(otro)}."));
        try
        {
            await _bd.EjecutarAsync(async s =>
            {
                await s.ActualizarConVersionAsync(
                    "UPDATE ContratosAlquiler SET IdFacturaProgramada = ?, CrearProgramada = False, FechaModificacion = ?, OperadorModificacion = ?, Version = Version + 1 " +
                    "WHERE IdContratoAlquiler = ? AND Version = ?", c.Rotulo, idProgramada, _reloj.Ahora, actor.Nombre, id, versionLeida);
                return 0;
            });
            return Resultado.Correcto();
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado.Fallo(ex is ConflictoConcurrenciaException ? Conflicto(c.Rotulo) : ex.Error);
        }
    }

    /// <summary>
    /// Adjunta el contrato firmado (PDF): se guarda en Documentos (tipo Contrato, subcarpeta Contratos) vinculado al contrato, a cada firmante y al
    /// activo, pasa a ser el documento del contrato y el contrato queda «Firmado». Volver a adjuntarlo guarda una versión nueva del mismo documento.
    /// </summary>
    public async Task<Resultado<string>> AdjuntarFirmadoAsync(int id, string rutaPdf, Actor actor)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<string>.Fallo(SinPermisoFirmado(id, "adjuntar el contrato firmado"));
        var c = await CargarAsync(id);
        if (c is null) return Resultado<string>.Fallo(NoExiste(id));
        if (c.EsBaja) return Resultado<string>.Fallo(new Error("Contratos.FirmadoBaja", $"{c.Rotulo} es un acuerdo de baja.", c.Rotulo,
            "El acuerdo de baja firmado se registra con «Confirmar la baja».", "Abre el acuerdo y confirma la baja."));
        var error = ComprobarPdf(rutaPdf, c.Rotulo, out var bytes);
        if (error is not null) return Resultado<string>.Fallo(error);

        var biblioteca = await BibliotecaAsync();
        var tipo = biblioteca.Tipo(c.IdTipoContrato);
        if (tipo is null) return Resultado<string>.Fallo(new Error("Contratos.SinTipo", "El tipo del contrato ya no existe.", c.Rotulo, null, "Elige otro tipo en la ficha y guárdalo."));
        // El correo de la sociedad (que pide el ejercicio) no hace falta aquí.
        var datos = await DatosAsync(c, tipo, 0);
        var titulo = $"Contrato {c.Rotulo} firmado · {string.Join(", ", c.Arrendatarios.Select(p => datos.Tercero(p.IdTercero)?.Nombre).OfType<string>())}".TrimEnd(' ', '·');
        var vinculos = new List<ProConta.Documentos.Vinculo> { new(ProConta.Documentos.TiposEntidad.Contrato, c.Id, null, titulo) };
        foreach (var p in c.Personas)
            if (datos.Tercero(p.IdTercero) is { } t) vinculos.Add(new(ProConta.Documentos.TiposEntidad.Tercero, t.Id, null, t.Nombre));
        if (datos.Activo is { } a) vinculos.Add(new(ProConta.Documentos.TiposEntidad.Activo, a.Id, null, a.Nombre));

        ProConta.Documentos.DocumentoGuardado guardado;
        try
        {
            var documentos = new ProConta.Documentos.ServicioDocumentos(_bd, actor.Nombre, _reloj);
            var g = await documentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(
                c.IdSociedad, "CONTRATO", titulo, "Contratos", $"{NombreFichero(c, datos)} firmado.pdf", c.FechaFirma?.Date ?? _reloj.Ahora.Date, (c.FechaFirma ?? _reloj.Ahora).Year,
                "CONTRATO", vinculos, Motivo: "Contrato firmado adjuntado", VersionSiMismoNombre: true), bytes!);
            if (!g.EsCorrecto) return Resultado<string>.Fallo(g.Errores);
            guardado = g.Valor;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Resultado<string>.Fallo(ErrorDeExcepcion.Explicar(ex, "Contratos.FirmadoNoGuardado", $"No he podido guardar el contrato firmado de {c.Rotulo}.",
                "La carpeta de documentos de la empresa no está disponible o no deja escribir.",
                "Comprueba la carpeta de documentos en Configuración › Parámetros y tablas › Empresas y repite.", c.Rotulo));
        }

        // Un contrato ya de baja sigue de baja; si no, queda firmado. El PDF firmado es su documento (IdDocumento).
        var estado = c.EstaDeBaja ? EstadosContrato.Baja : EstadosContrato.Firmado;
        await _bd.EjecutarAsync(s => s.EjecutarAsync(
            "UPDATE ContratosAlquiler SET Estado = ?, IdDocumento = ?, FechaVencimiento = ?, FechaModificacion = ?, OperadorModificacion = ?, Version = Version + 1 WHERE IdContratoAlquiler = ?",
            estado, guardado.IdDocumento, c.FechaVencimiento, _reloj.Ahora, actor.Nombre, c.Id));
        return Resultado<string>.Correcto(guardado.RutaCompleta);
    }

    /// <summary>Comprueba que el fichero existe, es un PDF y no es demasiado grande; si vale, deja sus bytes.</summary>
    public static Error? ComprobarPdf(string ruta, string rotulo, out byte[]? bytes)
    {
        bytes = null;
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
            return new Error("Contratos.FirmadoNoEncontrado", $"No encuentro el fichero «{ruta}».", rotulo, "La ruta no existe o no es accesible desde este equipo.", "Elige el PDF firmado otra vez.");
        var info = new FileInfo(ruta);
        if (info.Length == 0 || info.Length > TamanoMaximoFirmado)
            return new Error("Contratos.FirmadoTamano", $"El fichero «{info.Name}» {(info.Length == 0 ? "está vacío" : $"ocupa {info.Length / 1024 / 1024} MB")}.", rotulo,
                $"El contrato firmado tiene que ser un PDF de hasta {TamanoMaximoFirmado / 1024 / 1024} MB.", "Escanéalo con menos resolución o elige el fichero correcto.");
        try { bytes = File.ReadAllBytes(ruta); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Error("Contratos.FirmadoNoLeido", $"No he podido leer «{info.Name}».", rotulo, "Está abierto en otro programa o no hay permiso para leerlo.", "Ciérralo y repite.");
        }
        if (bytes.Length < 5 || bytes[0] != '%' || bytes[1] != 'P' || bytes[2] != 'D' || bytes[3] != 'F')
        {
            bytes = null;
            return new Error("Contratos.FirmadoNoPdf", $"«{info.Name}» no es un PDF.", rotulo, "El contrato firmado se adjunta en PDF.", "Guárdalo o escanéalo como PDF y adjúntalo.");
        }
        return null;
    }

    private static Error SinPermisoFirmado(int id, string que) => new("Seguridad.SinPermiso", $"No tienes permiso para {que}.", ContratoAlquiler.RotuloDe(id),
        "Los contratos se editan con el permiso de editar facturas.", "Pídeselo a quien administra los permisos (Configuración › Grupos y permisos).");

    private static Error NoExiste(int id) => new("Contratos.NoExiste", "El contrato ya no existe.", ContratoAlquiler.RotuloDe(id), "Otro operador lo ha eliminado.", "Actualiza el listado.");

    private static Error Conflicto(string rotulo) => new("Contratos.Conflicto", "No he guardado el cambio porque otra persona ha cambiado el contrato mientras tanto.", rotulo,
        "La versión del contrato ya no es la que leíste.", "Vuelve a abrir el contrato y repite el cambio.");
}
