namespace ProConta.Nucleo.Ficheros;

/// <summary>
/// Las dos raíces de las rutas de documentos (plataforma/configuracion/raices-documentos): la carpeta de documentos de la empresa
/// (Sociedades.RutaDocumentos, ya completa) y la carpeta del NAS (Configuracion.RutaNas), tal como las guarda la BD y, si este equipo
/// las ve en otro sitio, tal como las indica su configuración local («Carpetas en este equipo»).
/// </summary>
public sealed record RaicesDocumentos(string? DocumentosBd, string? NasBd, string? DocumentosLocal = null, string? NasLocal = null)
{
    public static readonly RaicesDocumentos Ninguna = new(null, null);

    /// <summary>Carpeta de documentos en este equipo: la local si la hay; si no, la de la BD.</summary>
    public string? Documentos => RaicesFicheros.Limpia(DocumentosLocal) ?? RaicesFicheros.Limpia(DocumentosBd);

    /// <summary>Carpeta del NAS en este equipo: la local si la hay; si no, la de la BD.</summary>
    public string? Nas => RaicesFicheros.Limpia(NasLocal) ?? RaicesFicheros.Limpia(NasBd);
}

/// <summary>
/// Rutas de documentos guardadas en la BD relativas a dos raíces (plataforma/configuracion/raices-documentos), para que otro puesto encuentre los
/// ficheros aunque vea esas carpetas en otro sitio. Una ruta guardada puede ser:
/// <list type="bullet">
/// <item><c>%DOCUMENTOS%\2026\FacturasVenta\x.pdf</c>: dentro de la carpeta de documentos de la empresa;</item>
/// <item><c>%NAS%\2026\Proveedores\x.pdf</c>: dentro de la carpeta del NAS;</item>
/// <item>una ruta completa (fuera de las dos raíces, o anterior a la conversión): se usa tal cual, pero si empieza por una raíz tal como la
/// guarda la BD y este equipo la ve en otro sitio, se traduce;</item>
/// <item>una ruta relativa sin marca: la entiende quien la lee, como hasta ahora (el gestor documental y el correo, dentro de la carpeta de
/// documentos; los PDF de compra del ERP, dentro de la carpeta de compras del ejercicio).</item>
/// </list>
/// El programa lo configura al entrar (<see cref="Configurar"/>); sin configurar (pruebas automáticas, herramientas) las marcas no se resuelven
/// y nada se traduce ni se convierte.
/// </summary>
public static class RaicesFicheros
{
    /// <summary>Marca de la carpeta de documentos de la empresa al principio de una ruta guardada.</summary>
    public const string MarcaDocumentos = "%DOCUMENTOS%";

    /// <summary>Marca de la carpeta del NAS al principio de una ruta guardada.</summary>
    public const string MarcaNas = "%NAS%";

    private static RaicesDocumentos _actuales = RaicesDocumentos.Ninguna;

    /// <summary>Raíces con las que trabaja el programa.</summary>
    public static RaicesDocumentos Actuales => _actuales;

    /// <summary>Fija las raíces de la BD abierta y las de la configuración local del equipo; null las olvida.</summary>
    public static void Configurar(RaicesDocumentos? raices) => _actuales = raices ?? RaicesDocumentos.Ninguna;

    /// <summary>Ruta completa, en este equipo, de una ruta guardada (ver la clase). Vacía si no hay ruta.</summary>
    public static string Completa(string? guardada) => Completa(_actuales, guardada);

    /// <inheritdoc cref="Completa(string?)"/>
    public static string Completa(RaicesDocumentos raices, string? guardada)
    {
        var t = (guardada ?? "").Trim();
        if (t.Length == 0) return t;
        if (Marca(t) is { } marca)
        {
            var raiz = marca == MarcaDocumentos ? raices.Documentos : raices.Nas;
            if (raiz is null) return t; // sin la raíz no se puede resolver: quien la use dirá que no encuentra el fichero
            var resto = Separadores(t[marca.Length..].TrimStart('\\', '/'));
            return resto.Length == 0 ? raiz : Path.Combine(raiz, resto);
        }
        return Path.IsPathFullyQualified(t) ? EnEsteEquipo(raices, t) : t;
    }

    /// <summary>Como <see cref="Completa(string?)"/>, pero null si no hay ruta (para los campos que admiten nulos).</summary>
    public static string? CompletaONula(string? guardada) => Completa(guardada) is { Length: > 0 } r ? r : null;

    /// <summary>
    /// Cómo se guarda en la BD una ruta: con su marca si está dentro de una raíz (tal como la ve este equipo o tal como la guarda la BD);
    /// si no, tal cual (las relativas y las que ya llevan marca no cambian).
    /// </summary>
    public static string ParaGuardar(string? ruta) => ParaGuardar(_actuales, ruta);

    /// <inheritdoc cref="ParaGuardar(string?)"/>
    public static string ParaGuardar(RaicesDocumentos raices, string? ruta)
    {
        var t = (ruta ?? "").Trim();
        if (t.Length == 0 || Marca(t) is not null || !Path.IsPathFullyQualified(t)) return t;
        string? mejorMarca = null, mejorRaiz = null;
        foreach (var (marca, raiz) in new[]
                 {
                     (MarcaDocumentos, Limpia(raices.DocumentosLocal)), (MarcaDocumentos, Limpia(raices.DocumentosBd)),
                     (MarcaNas, Limpia(raices.NasLocal)), (MarcaNas, Limpia(raices.NasBd)),
                 })
            if (raiz is not null && Dentro(t, raiz) && (mejorRaiz is null || raiz.Length > mejorRaiz.Length))
                (mejorMarca, mejorRaiz) = (marca, raiz);
        if (mejorRaiz is null) return t;
        var resto = t[mejorRaiz.Length..].TrimStart('\\', '/');
        return resto.Length == 0 ? mejorMarca! : mejorMarca + "\\" + resto;
    }

    /// <summary>
    /// Una ruta completa tal como la ve este equipo: si empieza por una raíz tal como la guarda la BD y la configuración local la sitúa en otro
    /// sitio, se cambia ese principio; si no, tal cual.
    /// </summary>
    public static string EnEsteEquipo(string ruta) => EnEsteEquipo(_actuales, ruta);

    /// <inheritdoc cref="EnEsteEquipo(string)"/>
    public static string EnEsteEquipo(RaicesDocumentos raices, string ruta)
    {
        var t = (ruta ?? "").Trim();
        if (t.Length == 0) return t;
        string? origen = null, destino = null;
        foreach (var (bd, local) in new[] { (Limpia(raices.DocumentosBd), Limpia(raices.DocumentosLocal)), (Limpia(raices.NasBd), Limpia(raices.NasLocal)) })
            if (bd is not null && local is not null && !string.Equals(bd, local, StringComparison.OrdinalIgnoreCase) && Dentro(t, bd)
                && (origen is null || bd.Length > origen.Length))
                (origen, destino) = (bd, local);
        if (origen is null) return t;
        var resto = Separadores(t[origen.Length..].TrimStart('\\', '/'));
        return resto.Length == 0 ? destino! : Path.Combine(destino!, resto);
    }

    /// <summary>
    /// Carpeta de documentos de la empresa en este equipo a partir de Sociedades.RutaDocumentos: la ruta completa tal cual, o la relativa dentro de la
    /// carpeta de la BD, y después traducida con <see cref="EnEsteEquipo(string)"/>.
    /// </summary>
    public static string RaizDocumentos(string rutaDocumentos, string rutaBd) => EnEsteEquipo(RaizDocumentosBd(rutaDocumentos, rutaBd));

    /// <summary>Carpeta de documentos tal como la guarda la BD: la ruta completa tal cual, o la relativa dentro de la carpeta de la BD.</summary>
    public static string RaizDocumentosBd(string rutaDocumentos, string rutaBd)
    {
        var ruta = rutaDocumentos.Trim();
        return Path.IsPathFullyQualified(ruta) ? ruta : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(rutaBd)) ?? string.Empty, ruta));
    }

    /// <summary>¿Lleva la ruta una de las dos marcas?</summary>
    public static bool TieneMarca(string? ruta) => Marca((ruta ?? "").Trim()) is not null;

    private static string? Marca(string t)
    {
        foreach (var marca in new[] { MarcaDocumentos, MarcaNas })
            if (t.StartsWith(marca, StringComparison.OrdinalIgnoreCase) && (t.Length == marca.Length || t[marca.Length] is '\\' or '/'))
                return marca;
        return null;
    }

    /// <summary>¿Es <paramref name="ruta"/> la carpeta <paramref name="raiz"/> o está dentro de ella? Sin distinguir mayúsculas ni el tipo de barra.</summary>
    public static bool Dentro(string ruta, string raiz)
    {
        var r = raiz.TrimEnd('\\', '/');
        if (r.Length == 0 || !ruta.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return false;
        return ruta.Length == r.Length || ruta[r.Length] is '\\' or '/';
    }

    /// <summary>Las barras de la ruta guardada, las del sistema (en Windows no cambia nada: admite las dos).</summary>
    private static string Separadores(string resto) =>
        Path.DirectorySeparatorChar == '\\' ? resto : resto.Replace('\\', Path.DirectorySeparatorChar);

    /// <summary>La raíz sin espacios ni barra final; null si está vacía.</summary>
    internal static string? Limpia(string? raiz)
    {
        var t = (raiz ?? "").Trim();
        if (t.Length == 0) return null;
        var sinBarra = t.TrimEnd('\\', '/');
        // «C:\» y «\\» se quedan como están: quitarles la barra cambiaría su significado.
        return sinBarra.Length == 0 || sinBarra.EndsWith(':') ? t : sinBarra;
    }
}
