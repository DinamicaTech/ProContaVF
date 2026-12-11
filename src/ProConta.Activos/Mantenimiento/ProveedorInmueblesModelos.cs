using System.Globalization;
using ProConta.Activos.Gestion;
using ProConta.Contabilidad.Modelos;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;

namespace ProConta.Activos.Mantenimiento;

/// <summary>
/// Situación y dirección de los inmuebles para el 180 y el 347 (ActivosInmuebles, esquema 72): los activos de tipo inmueble de la empresa,
/// propios y ajenos, con su referencia catastral, la situación (1 a 4, como la pide el 180) y la dirección estructurada como la piden los
/// diseños de la AEAT. No da de alta ni de baja activos: eso se hace en Activos.
/// </summary>
/// <param name="catastro">Servicio libre del Catastro para «Rellenar desde el Catastro» (sin él, la acción no sale).</param>
public sealed class ProveedorInmueblesModelos(IBaseDatos bd, IConsultaCatastro? catastro = null) : ProveedorBase
{
    public override string Clave => "inmueblesmodelos";
    public override string Titulo => "Inmuebles para los modelos (180 y 347)";
    public override string Categoria => ProveedoresActivos.Categoria;
    public override string Finalidad =>
        "Situación, referencia catastral y dirección de cada inmueble como las piden el 180 (los que se alquilan con retención) y el registro de inmuebles del 347 (los locales que se alquilan a terceros).";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "inmueble";
    public override IReadOnlyList<string> Sinonimos => ["180", "347", "catastro", "referencia catastral", "direccion", "local", "inmueble", "alquiler"];

    public static readonly IReadOnlyList<OpcionCampo> Situaciones =
    [
        new((byte)1, "1 · Con referencia catastral, fuera del País Vasco y Navarra"), new((byte)2, "2 · Con referencia catastral, en el País Vasco"),
        new((byte)3, "3 · Con referencia catastral, en Navarra"), new((byte)4, "4 · Sin referencia catastral"),
    ];

    private static IReadOnlyList<OpcionCampo> Opciones(IReadOnlyList<CodigoDireccion> lista) => [.. lista.Select(c => new OpcionCampo(c.Codigo, c.Texto))];

    /// <summary>El valor de un campo como se guarda: en los tres desplegables, el código de lo elegido o escrito («Avenida» → AVDA).</summary>
    private static string? Valor(RegistroMantenimiento r, string campo) => campo switch
    {
        "TipoVia" => CodigosDireccion.Codigo(CodigosDireccion.TiposVia, r.Texto(campo)),
        "TipoNumeracion" => CodigosDireccion.Codigo(CodigosDireccion.TiposNumeracion, r.Texto(campo)),
        "CalificadorNumero" => CodigosDireccion.Codigo(CodigosDireccion.Calificadores, r.Texto(campo)),
        _ => r.Texto(campo),
    };

    private const string CampoMunicipio = "MunicipioTabla";
    private static readonly Lazy<IReadOnlyList<OpcionCampo>> _municipios = new(() => [.. TablasDomicilios.Municipios.Select(m => new OpcionCampo(m.Codigo, m.Texto))]);
    private static IReadOnlyList<OpcionCampo> OpcionesMunicipio => _municipios.Value;

    /// <summary>Lo que enseña el desplegable del municipio: su código si está en la tabla; si no, lo guardado tal cual.</summary>
    private static string? MunicipioGuardado(string? codigo, string? nombre) =>
        TablasDomicilios.MunicipioDe(codigo) is { } m ? m.Codigo
            : !string.IsNullOrWhiteSpace(codigo) ? $"{codigo.Trim()} · {nombre?.Trim()}".TrimEnd(' ', '·') : string.IsNullOrWhiteSpace(nombre) ? null : nombre.Trim();

    /// <summary>
    /// La dirección del registro como se va a guardar: los desplegables convertidos en códigos y el municipio elegido (código y nombre). Lo guardado que no
    /// está en la tabla se conserva mientras no se cambie.
    /// </summary>
    internal static DomicilioInmueble Domicilio(RegistroMantenimiento r)
    {
        var d = DomicilioInmueble.Desde(c => Valor(r, c));
        var escrito = r.Texto(CampoMunicipio);
        if (string.Equals(escrito?.Trim(), MunicipioGuardado(r.Texto("CodigoMunicipio"), r.Texto("Municipio")), StringComparison.Ordinal)) return d;
        if (MunicipioInmueble.Resolver(escrito, MunicipioInmueble.ProvinciaDe(d.CodigoPostal) ?? d.CodigoProvincia) is { } m)
            return d with { CodigoMunicipio = m.Codigo, Municipio = MunicipioInmueble.Nombre(m) };
        return d with { CodigoMunicipio = null, Municipio = DomicilioInmueble.Normal(escrito) };
    }

    private static readonly string[] Textos =
        ["TipoVia", "NombreVia", "TipoNumeracion", "NumeroCasa", "CalificadorNumero", "Bloque", "Portal", "Escalera", "Planta", "Puerta", "Complemento", "Localidad", "Municipio",
         "CodigoMunicipio", "CodigoProvincia", "CodigoPostal"];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Activo", "Inmueble") { SoloLectura = true, Ancho = "l", Ayuda = "El activo (Activos). Los ajenos son los que alquila la empresa." },
        new("ReferenciaCatastral", "Referencia catastral", TipoCampo.Codigo) { Longitud = 20, Ancho = "m", Ayuda = "Veinte caracteres, como en el recibo del IBI. También se ve en la ficha del activo." },
        new("SituacionInmueble", "Situación", TipoCampo.Lista) { Opciones = Situaciones, Ancho = "l",
            Ayuda = "La del 180. El 347 usa sus propias claves y el programa las traduce (País Vasco y Navarra van juntas; sin referencia es la 3)." },
        // Desplegables con los códigos de la AEAT que también admiten otro texto (activos/ficha-de-activo 2026-12-10 18:37); se guarda el código.
        new("TipoVia", "Tipo de vía", TipoCampo.ListaAbierta) { Opciones = Opciones(CodigosDireccion.TiposVia), Ancho = "m", Ayuda = "Código del INE del tipo de vía." },
        new("NombreVia", "Nombre de la vía") { Longitud = 50, Ancho = "l", Ayuda = "Nombre de la calle, avenida…, sin el tipo de vía." },
        new("TipoNumeracion", "Tipo de numeración", TipoCampo.ListaAbierta) { Opciones = Opciones(CodigosDireccion.TiposNumeracion), Ancho = "s", Ayuda = "NUM (número), KM. (punto kilométrico) o S/N." },
        new("NumeroCasa", "Número", TipoCampo.Codigo) { Longitud = 5, Ancho = "xs", Ayuda = "Número de casa o punto kilométrico." },
        new("CalificadorNumero", "Calificador", TipoCampo.ListaAbierta) { Opciones = Opciones(CodigosDireccion.Calificadores), Ancho = "s", Ayuda = "BIS, DUP, MOD, ANT… Vacío si no tiene. Con numeración KM., los metros." },
        new("Bloque", "Bloque", TipoCampo.Codigo) { Longitud = 3, Ancho = "xs", Ayuda = "Vacío si no tiene." },
        new("Portal", "Portal", TipoCampo.Codigo) { Longitud = 3, Ancho = "xs", Ayuda = "Vacío si no tiene." },
        new("Escalera", "Escalera", TipoCampo.Codigo) { Longitud = 3, Ancho = "xs", Ayuda = "Vacía si no tiene." },
        new("Planta", "Planta", TipoCampo.Codigo) { Longitud = 3, Ancho = "xs", Ayuda = "Planta o piso: BJ, 01, AT…" },
        new("Puerta", "Puerta", TipoCampo.Codigo) { Longitud = 3, Ancho = "xs", Ayuda = "Vacía si no tiene." },
        new("Complemento", "Complemento") { Longitud = 40, Ancho = "l", Ayuda = "Urbanización, centro comercial, local…" },
        new("Localidad", "Localidad") { Longitud = 30, Ancho = "m", Ayuda = "Solo si es distinta del municipio." },
        new("CodigoPostal", "Código postal", TipoCampo.Codigo) { Longitud = 5, Ancho = "xs",
            Ayuda = "Cinco cifras. Al guardar, sus dos primeras dan la provincia y, si es seguro, el municipio. También se ve y se cambia en la ficha del activo, apartado Dirección." },
        // El municipio se elige de la tabla oficial de la AEAT (código del INE y nombre) y se guardan los dos (activos/ficha-de-activo 2026-12-10 18:41).
        new(CampoMunicipio, "Municipio", TipoCampo.ListaAbierta) { Opciones = OpcionesMunicipio, Ancho = "l",
            Ayuda = "Elige el municipio de la lista oficial o escribe su código del INE (las dos primeras cifras son la provincia); se guardan su código y su nombre. Vacío, al guardar se propone si es seguro." },
        new("CodigoMunicipio", "Código del municipio (INE)", TipoCampo.Codigo) { SoloLectura = true, Ancho = "xs", Ayuda = "Sale del municipio elegido." },
        new("CodigoProvincia", "Código de la provincia", TipoCampo.Codigo) { SoloLectura = true, Ancho = "xs", Ayuda = "Sale de las dos primeras cifras del código postal." },
    ];

    public const string AccionCatastro = "rellenar-catastro";

    public override IReadOnlyList<AccionMantenimiento> Acciones => catastro is null ? [] :
    [
        new(AccionCatastro, "Rellenar desde el Catastro",
            "Consulta la referencia catastral en la Sede del Catastro y rellena los datos de la dirección que están vacíos, después de enseñarte lo que dice. Los que ya tienen algo no los cambia.",
            Modifica: true, ConPropuesta: true),
    ];

    /// <summary>
    /// «Rellenar desde el Catastro» (activos/ficha-de-activo 2026-12-10 19:42): enseña lo que tienes y lo que dice el Catastro y propone rellenar solo lo
    /// vacío; lo que ya tiene algo y el Catastro dice distinto se enseña, pero no se cambia (aquí no hay casillas: se cambia a mano o en la ficha del activo).
    /// </summary>
    public override async Task<Resultado<ResultadoAccion>> ProponerAsync(string accion, RegistroMantenimiento r, ContextoMantenimiento c)
    {
        if (accion != AccionCatastro) return await base.ProponerAsync(accion, r, c);
        var consulta = await ConsultarCatastroAsync(r);
        if (!consulta.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(consulta.Errores);
        var (dato, cambios) = consulta.Valor;
        var detalle = cambios.Select(x => x.Marcado ? $"{x.Rotulo}: (vacío) → {x.Catastro}" : $"{x.Rotulo}: tienes «{x.Actual}»; el Catastro dice «{x.Catastro}» (no lo cambio)").ToList();
        if (!cambios.Any(x => x.Marcado))
            return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(cambios.Count == 0
                ? $"El Catastro dice de {dato.Referencia} lo mismo que ya tienes: {dato.Descripcion}. No hay nada que rellenar."
                : $"El Catastro dice de {dato.Referencia}: {dato.Descripcion}. No hay datos vacíos que rellenar; lo que dice distinto te lo dejo abajo por si quieres cambiarlo a mano.",
                null, detalle.Count == 0 ? null : detalle) { NadaQueHacer = true });
        var n = cambios.Count(x => x.Marcado);
        return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(
            $"El Catastro dice de {dato.Referencia}: {dato.Descripcion}. Voy a rellenar {n} {(n == 1 ? "dato vacío" : "datos vacíos")} con lo del Catastro; los que ya tienen algo no los cambio. ¿Confirmas?",
            null, detalle));
    }

    public override async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento r, ContextoMantenimiento c)
    {
        if (accion != AccionCatastro) return await base.EjecutarAsync(accion, r, c);
        var consulta = await ConsultarCatastroAsync(r);
        if (!consulta.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(consulta.Errores);
        var (dato, cambios) = consulta.Valor;
        var aceptados = cambios.Where(x => x.Marcado).Select(x => x.Campo).ToList();
        if (aceptados.Count == 0) return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion("No había datos vacíos que rellenar.", r.Clave));
        var d = ComparacionCatastro.Aplicar(Domicilio(r).Normalizada(), dato, aceptados);
        var nuevo = new RegistroMantenimiento(r.Clave, r.Valores);
        foreach (var (columna, valor) in DomicilioInmueble.Columnas.Zip(d.Valores)) nuevo[columna.Columna] = valor;
        nuevo[CampoMunicipio] = MunicipioGuardado(d.CodigoMunicipio, d.Municipio);
        var guardado = await GuardarAsync(nuevo, c);
        if (!guardado.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(guardado.Errores);
        return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion($"He rellenado {aceptados.Count} {(aceptados.Count == 1 ? "dato" : "datos")} con lo que dice el Catastro.", r.Clave));
    }

    private async Task<Resultado<(InmuebleCatastro Dato, IReadOnlyList<CambioCatastro> Cambios)>> ConsultarCatastroAsync(RegistroMantenimiento r)
    {
        var referencia = r.Texto("ReferenciaCatastral");
        if (catastro is null || string.IsNullOrWhiteSpace(referencia))
            return Resultado<(InmuebleCatastro, IReadOnlyList<CambioCatastro>)>.Fallo(new Error("Inmuebles.SinReferencia", "Este inmueble no tiene referencia catastral.", TituloRegistro(r), null,
                "Escribe la referencia catastral, guarda y vuelve a pedirlo."));
        var q = await catastro.ConsultarAsync(referencia);
        if (!q.EsCorrecto) return Resultado<(InmuebleCatastro, IReadOnlyList<CambioCatastro>)>.Fallo(q.Errores);
        return Resultado<(InmuebleCatastro, IReadOnlyList<CambioCatastro>)>.Correcto((q.Valor, ComparacionCatastro.Comparar(Domicilio(r).Normalizada(), q.Valor)));
    }

    public override IReadOnlyList<ColumnaLista> Columnas => [new("Activo", "Inmueble"), new("ReferenciaCatastral", "Referencia catastral", 170), new("Falta", "Falta", 220)];

    public override string TituloRegistro(RegistroMantenimiento r) => r.Texto("Activo") ?? "Inmueble";

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) => await bd.EjecutarAsync(async s =>
        await s.ConsultarAsync(
            "SELECT a.IdActivo, a.Codigo, a.Nombre, a.EsAjeno, i.IdActivo AS ConFicha, i.ReferenciaCatastral, i.SituacionInmueble, " + string.Join(", ", Textos.Select(t => "i." + t)) + " " +
            "FROM (Activos AS a INNER JOIN TiposActivo AS t ON a.IdTipoActivo = t.IdTipoActivo) LEFT JOIN ActivosInmuebles AS i ON a.IdActivo = i.IdActivo " +
            "WHERE a.IdSociedad = ? AND t.Categoria = 'INMUEBLE' ORDER BY a.Codigo",
            f =>
            {
                var v = new Dictionary<string, object?>
                {
                    ["Activo"] = $"{f.Texto("Codigo")?.Trim()} · {f.Texto("Nombre")?.Trim()}{(f.Logico("EsAjeno") ? " (ajeno)" : "")}",
                    ["ReferenciaCatastral"] = f.Texto("ReferenciaCatastral")?.Trim(),
                    ["SituacionInmueble"] = f.Valor("SituacionInmueble") is null or DBNull ? null : Convert.ToByte(f.Valor("SituacionInmueble"), CultureInfo.InvariantCulture),
                };
                foreach (var t in Textos) v[t] = f.Texto(t)?.Trim();
                v[CampoMunicipio] = MunicipioGuardado(v["CodigoMunicipio"] as string, v["Municipio"] as string);
                var falta = new List<string>();
                if (v["SituacionInmueble"] is null) falta.Add("situación");
                if (string.IsNullOrWhiteSpace(v["NombreVia"] as string)) falta.Add("dirección");
                if (string.IsNullOrWhiteSpace(v["CodigoMunicipio"] as string) || string.IsNullOrWhiteSpace(v["CodigoProvincia"] as string)) falta.Add("municipio y provincia");
                v["Falta"] = falta.Count == 0 ? "" : "Falta " + string.Join(", ", falta);
                return new RegistroMantenimiento(f.Entero("IdActivo"), v);
            }, c.Trabajo.IdSociedad));

    public override IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento r)
    {
        var e = new List<ErrorCampo>(base.Validar(r));
        // Las mismas comprobaciones que el apartado Dirección de la ficha del activo.
        foreach (var (columna, texto) in Domicilio(r).Validar())
        {
            var campo = columna switch { "Municipio" or "CodigoMunicipio" => CampoMunicipio, "CodigoProvincia" => "CodigoPostal", var x => x };
            if (!e.Any(x => x.Campo == campo)) e.Add(new ErrorCampo(campo, texto));
        }
        if (r["SituacionInmueble"] is not null && Convert.ToInt32(r["SituacionInmueble"], CultureInfo.InvariantCulture) is >= 1 and <= 3 && string.IsNullOrWhiteSpace(r.Texto("ReferenciaCatastral")))
            e.Add(new ErrorCampo("ReferenciaCatastral", "Con las situaciones 1 a 3 hace falta la referencia catastral; si no la tiene, elige la situación 4."));
        return e;
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var id = Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture);
        static object? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().ToUpperInvariant();
        var valores = new List<object?>
        {
            Vacio(r.Texto("ReferenciaCatastral")),
            r["SituacionInmueble"] is null ? null : Convert.ToByte(r["SituacionInmueble"], CultureInfo.InvariantCulture),
        };
        var hecho = await bd.EjecutarAsync(async s =>
        {
            // La provincia del código postal y, sin código de municipio, el que se propone si es seguro: lo mismo que en la ficha del activo.
            var d = Domicilio(r).Normalizada();
            d = MunicipioInmueble.Completar(d, await MunicipioInmueble.ConocidosAsync(s, d.CodigoPostal, id));
            valores.AddRange(Textos.Select(t => (object?)d.Valores[DomicilioInmueble.Columnas.ToList().FindIndex(x => x.Columna == t)]));
            var existe = await s.EscalarAsync("SELECT COUNT(*) FROM Activos WHERE IdActivo = ? AND IdSociedad = ?", id, c.Trabajo.IdSociedad);
            if (Convert.ToInt32(existe, CultureInfo.InvariantCulture) == 0) return false;
            var conFicha = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ActivosInmuebles WHERE IdActivo = ?", id), CultureInfo.InvariantCulture) > 0;
            var columnas = new[] { "ReferenciaCatastral", "SituacionInmueble" }.Concat(Textos).ToList();
            if (conFicha)
                await s.EjecutarAsync($"UPDATE ActivosInmuebles SET {string.Join(", ", columnas.Select(x => x + " = ?"))} WHERE IdActivo = ?", [.. valores, id]);
            else
                await s.EjecutarAsync($"INSERT INTO ActivosInmuebles ({string.Join(", ", columnas)}, IdActivo) VALUES ({string.Join(", ", columnas.Select(_ => "?"))}, ?)", [.. valores, id]);
            return true;
        });
        if (!hecho) return Resultado<RegistroMantenimiento>.Fallo(new Error("Inmuebles.NoExiste", "El activo ya no existe en esta empresa.", null, null, "Actualiza la lista."));
        var guardado = (await ListarAsync(c)).First(x => Convert.ToInt32(x.Clave, CultureInfo.InvariantCulture) == id);
        return Resultado<RegistroMantenimiento>.Correcto(guardado);
    }
}
