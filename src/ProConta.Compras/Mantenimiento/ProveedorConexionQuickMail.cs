using System.Globalization;
using ProConta.Compras.FacturasCorreo;
using ProConta.Compras.Integraciones;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;

namespace ProConta.Compras.Mantenimiento;

/// <summary>
/// Parámetros › Integraciones › «Eudora QuickMail» (integraciones/eudora-quickmail 2026-12-07; regla «Integraciones»): la dirección del MCP de solo
/// lectura de QuickMail, su token (cifrado con <see cref="SecretoProtegido"/>, no se vuelve a enseñar), las cuentas en las que «Facturas en el correo»
/// busca facturas, el tamaño máximo de los PDF y los remitentes excluidos. Por sociedad, como AWS y PayPal. «Probar la conexión» hace initialize y
/// list_accounts, y deja las cuentas de QuickMail como casillas en la ficha.
/// </summary>
public sealed class ProveedorConexionQuickMail(IBaseDatos bd, Func<string, string, ClienteMcpQuickMail>? crearCliente = null)
    : ProveedorBase, IConEstadoConexion
{
    internal const string PrefijoCuenta = "Cuenta:";
    private IReadOnlyList<CuentaQuickMail> _cuentas = [];

    public const string ClaveProveedor = "conexionquickmail";
    public override string Clave => ClaveProveedor;
    public override string Titulo => "Eudora QuickMail";
    public override string Categoria => "Integraciones";
    public override string Finalidad =>
        "Conexión con el correo de Eudora QuickMail (solo lectura) para «Facturas en el correo»: busca en las cuentas marcadas los PDF del ejercicio que no están en Facturas de compra.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "conexión";
    public override bool SoloApartados => true;
    public override IReadOnlyList<string> Sinonimos => ["quickmail", "eudora", "correo", "mcp", "token", "facturas en el correo", "barrido", "remitentes"];
    public override IReadOnlyList<AccionMantenimiento> Acciones =>
        [new("probar", "Probar la conexión",
            "Pide a QuickMail sus cuentas con la dirección y el token guardados y las pone abajo para que marques las que se revisan. No lee ningún correo. Guarda antes los cambios.")];

    public override IReadOnlyList<GrupoCampos> Grupos =>
    [
        new("con", "Conexión") { Descripcion = "QuickMail tiene que estar abierto, con «Acceso web privado» activado. El token da lectura de todas sus cuentas: ProContaVF solo consulta las marcadas." },
        new("cuentas", "Cuentas que se revisan")
        {
            Descripcion = _cuentas.Count == 0
                ? "Guarda la dirección y el token y pulsa «Probar la conexión»: aparecerán aquí las cuentas de QuickMail para marcar las que reciben facturas."
                : "Marca las cuentas donde llegan facturas de proveedores; las personales conviene dejarlas fuera. «Probar la conexión» refresca la lista.",
            Acciones = ["probar"],
        },
        new("barrido", "Barrido"),
    ];

    /// <summary>Lo que da QuickMail en Herramientas › Acceso web privado.</summary>
    public static IReadOnlyList<ApartadoExplicacion> ComoConectar { get; } =
    [
        new("Qué necesitas", "Eudora QuickMail abierto en este equipo, con Herramientas › Acceso web privado activado. ProContaVF solo lee: no mueve, borra ni marca como leído ningún correo."),
        new("1. Dirección", "En QuickMail, Herramientas › Acceso web privado › «Copiar dirección MCP local (solo lectura)» y pégala aquí. Normalmente es http://127.0.0.1:48937/mcp."),
        new("2. Token", "En el mismo sitio, «Copiar token de lectura MCP» y pégalo en «Token de lectura». Se guarda cifrado y no se vuelve a mostrar. Si lo rotas en QuickMail, pega aquí el nuevo."),
        new("3. Cuentas", "Guarda y pulsa «Probar la conexión»: salen las cuentas de QuickMail. Marca las que reciben facturas de proveedores y guarda."),
    ];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Direccion", "Dirección del MCP", TipoCampo.Texto) { Grupo = "con", Longitud = 255, Ancho = "l", Obligatorio = true, Explicacion = ComoConectar, Sinonimos = ["dirección", "url", "mcp"],
            Ayuda = "Dirección local del servidor MCP de QuickMail; termina en /mcp. La da QuickMail en Herramientas › Acceso web privado › «Copiar dirección MCP local (solo lectura)»." },
        new("Token", "Token de lectura", TipoCampo.Secreto) { Grupo = "con", Longitud = 255, Ancho = "l", Explicacion = ComoConectar, Sinonimos = ["token", "clave", "bearer"],
            Ayuda = "Lo da QuickMail en Herramientas › Acceso web privado › «Copiar token de lectura MCP». Se guarda cifrado y no se vuelve a enseñar. Déjalo vacío para conservar el guardado." },
        new("EstadoToken", "Token guardado") { Grupo = "con", SoloLectura = true, Ancho = "m", Ayuda = "Dice si hay un token de QuickMail guardado, sin mostrarlo. Se cambia en «Token de lectura»." },
        .. _cuentas.Select(c => new CampoMantenimiento(PrefijoCuenta + c.Id, c.Texto, TipoCampo.Logico)
        {
            Grupo = "cuentas", Ancho = "m",
            Ayuda = $"Marcada, «Facturas en el correo» busca PDF en la cuenta {c.Texto} de QuickMail{(c.Nombre.Length > 0 && c.Nombre != c.Correo ? $" ({c.Nombre})" : "")}.",
        }),
        new("TamanoMaximoMiB", "Tamaño máximo del PDF (MiB)", TipoCampo.Entero) { Grupo = "barrido", Ancho = "xs", Minimo = 1, Maximo = 100, NuevaFila = true,
            Ayuda = "Los PDF mayores no se comparan: QuickMail solo entrega el fichero completo hasta ese tamaño cuando no está en el disco. Vacío: 5." },
        new("RemitentesExcluidos", "Remitentes excluidos", TipoCampo.TextoLargo) { Grupo = "barrido", Ancho = "f", NuevaFila = true, Sinonimos = ["remitentes", "excluidos", "publicidad"],
            Ayuda = "Direcciones cuyos PDF no se proponen, una por línea. Se añaden al descartar con «No proponer más PDF de este remitente»; borra una línea para volver a proponerlos." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("Direccion", "Dirección")];

    public override string TituloRegistro(RegistroMantenimiento r) => "Conexión con Eudora QuickMail";

    public string AccionProbar => "probar";

    public EstadoConexion EstadoGuardado(RegistroMantenimiento r)
    {
        var estado = r.Texto("EstadoToken");
        if (estado == "No")
            return new(NivelConexion.Neutro, "Sin token", "Pega la dirección y el token de lectura que da QuickMail en Herramientas › Acceso web privado (haz clic en la etiqueta para ver cómo) y guarda.");
        if (estado != "Sí")
            return new(NivelConexion.Fallida, "El token no se puede usar", "El token guardado no se puede leer en este equipo: pégalo de nuevo en «Token de lectura» y guarda.");
        var marcadas = _cuentas.Count(c => r.Logico(PrefijoCuenta + c.Id));
        var cuentas = _cuentas.Count == 0 ? "Sin cuentas: pulsa «Probar la conexión»." : $"{_cuentas.Count} cuentas, {marcadas} revisadas.";
        return new(NivelConexion.SinProbar, "Dirección y token guardados", $"{r.Texto("Direccion")} · {cuentas} Sin probar desde que se abrió el programa: pulsa «Probar la conexión».");
    }

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) => [await LeerAsync(c.Trabajo.IdSociedad)];

    public override async Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) => await LeerAsync(c.Trabajo.IdSociedad);

    private async Task<RegistroMantenimiento> LeerAsync(string idSociedad)
    {
        var (con, existe) = await bd.EjecutarAsync(s => RepositorioConexionQuickMail.LeerAsync(s, idSociedad));
        // Las cuentas conocidas y las revisadas que ya no da QuickMail (para no perderlas sin querer).
        _cuentas = [.. con.CuentasConocidas, .. con.CuentasRevisadas.Where(id => con.CuentasConocidas.All(k => k.Id != id)).Select(id => new CuentaQuickMail(id, "", id + " (ya no la da QuickMail)"))];
        var valores = new Dictionary<string, object?>
        {
            ["Direccion"] = con.Direccion, ["Token"] = null,
            ["EstadoToken"] = con.Token is not null ? "Sí" : con.TokenIlegible ? "No se puede leer: pégalo de nuevo" : "No",
            ["TamanoMaximoMiB"] = con.TamanoMaximoMiB,
            ["RemitentesExcluidos"] = con.RemitentesExcluidos.Count == 0 ? null : string.Join(Environment.NewLine, con.RemitentesExcluidos),
        };
        foreach (var cu in _cuentas) valores[PrefijoCuenta + cu.Id] = con.CuentasRevisadas.Contains(cu.Id);
        return new RegistroMantenimiento(existe ? idSociedad : null, valores);
    }

    public override IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento r)
    {
        var errores = ValidacionGenerica.Validar(Campos, r).ToList();
        if (r.Texto("Direccion") is { } d)
        {
            if (!Uri.TryCreate(d, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                errores.Add(new("Direccion", $"«Dirección del MCP» no es una dirección web: cópiala de QuickMail (Herramientas › Acceso web privado); normalmente es {ClienteMcpQuickMail.DireccionPorDefecto}."));
            else if (!uri.AbsolutePath.TrimEnd('/').EndsWith("/mcp", StringComparison.OrdinalIgnoreCase))
                errores.Add(new("Direccion", $"La dirección del MCP de QuickMail termina en /mcp: por ejemplo {ClienteMcpQuickMail.DireccionPorDefecto}."));
        }
        if (r["Token"] is string t && t.Trim().Any(char.IsWhiteSpace))
            errores.Add(new("Token", "El token no lleva espacios: cópialo de nuevo con «Copiar token de lectura MCP» en QuickMail."));
        foreach (var linea in Remitentes(r.Texto("RemitentesExcluidos")).Where(x => !x.Contains('@')))
            errores.Add(new("RemitentesExcluidos", $"«{linea}» no es una dirección de correo: escribe una dirección por línea (por ejemplo ofertas@tienda.es)."));
        return errores;
    }

    internal static IReadOnlyList<string> Remitentes(string? texto) =>
        (texto ?? "").Split(['\r', '\n', ';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => ClienteMcpQuickMail.Direccion(x)).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToList();

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var sociedad = c.Trabajo.IdSociedad;
        var token = (r["Token"] as string)?.Trim();
        var revisadas = _cuentas.Where(cu => r.Logico(PrefijoCuenta + cu.Id)).Select(cu => cu.Id).ToList();
        var remitentes = Remitentes(r.Texto("RemitentesExcluidos"));
        var tamano = r.Entero("TamanoMaximoMiB");
        await bd.EnTransaccionAsync(async s =>
        {
            var existe = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {RepositorioConexionQuickMail.Tabla} WHERE IdSociedad = ?", sociedad), CultureInfo.InvariantCulture) > 0;
            if (!existe) await s.EjecutarAsync($"INSERT INTO {RepositorioConexionQuickMail.Tabla} (IdSociedad) VALUES (?)", sociedad);
            await s.EjecutarAsync($"UPDATE {RepositorioConexionQuickMail.Tabla} SET Direccion = ?, CuentasRevisadas = ?, TamanoMaximoMiB = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdSociedad = ?",
                r.Texto("Direccion"), RepositorioConexionQuickMail.AJson(revisadas), tamano, DateTime.Now, c.Actor.Nombre, sociedad);
            // Un token nuevo sustituye al anterior; vacío, se conserva.
            if (!string.IsNullOrEmpty(token))
                await s.EjecutarAsync($"UPDATE {RepositorioConexionQuickMail.Tabla} SET TokenProtegido = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(token), sociedad);
            var actuales = await RepositorioConexionQuickMail.RemitentesAsync(s, sociedad);
            foreach (var quitar in actuales.Except(remitentes))
                await s.EjecutarAsync($"DELETE FROM {RepositorioConexionQuickMail.TablaRemitentes} WHERE IdSociedad = ? AND Remitente = ?", sociedad, quitar);
            foreach (var poner in remitentes.Except(actuales))
                await s.EjecutarAsync($"INSERT INTO {RepositorioConexionQuickMail.TablaRemitentes} (IdSociedad, Remitente, Motivo, FechaHora, Operador) VALUES (?, ?, ?, ?, ?)",
                    sociedad, poner.Length > 255 ? poner[..255] : poner, "Añadido en Integraciones", DateTime.Now, c.Actor.Nombre);
            return true;
        });
        return Resultado<RegistroMantenimiento>.Correcto(await LeerAsync(sociedad));
    }

    public override async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c)
    {
        if (accion != "probar") return await base.EjecutarAsync(accion, registro, c);
        var sociedad = c.Trabajo.IdSociedad;
        var (con, _) = await bd.EjecutarAsync(s => RepositorioConexionQuickMail.LeerAsync(s, sociedad));
        if (con.Token is null)
            return Resultado<ResultadoAccion>.Fallo(new Error("QuickMail.SinToken",
                con.TokenIlegible ? "No puedo leer el token de QuickMail guardado en este equipo." : "No hay token de QuickMail guardado.", Titulo, null,
                "Copia el token en QuickMail (Herramientas › Acceso web privado › «Copiar token de lectura MCP»), pégalo en «Token de lectura», guarda y vuelve a probar."));
        try
        {
            var cliente = (crearCliente ?? ((d, t) => new ClienteMcpQuickMail(d, t)))(con.Direccion, con.Token);
            var servidor = await cliente.IniciarAsync();
            var cuentas = await cliente.CuentasAsync();
            await bd.EjecutarAsync(async s => { await RepositorioConexionQuickMail.GuardarCuentasConocidasAsync(s, sociedad, cuentas); return true; });
            var revisadas = cuentas.Count(cu => con.CuentasRevisadas.Contains(cu.Id));
            return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(
                $"{servidor} · {cuentas.Count} cuentas, {revisadas} revisadas." + (revisadas == 0 ? " Marca abajo las que reciben facturas y guarda." : ""),
                Detalle: cuentas.Select(cu => (con.CuentasRevisadas.Contains(cu.Id) ? "Revisada: " : "Sin revisar: ") + cu.Texto).ToList()));
        }
        catch (Exception ex) when (ex is ExcepcionQuickMail or ArgumentException)
        {
            return Resultado<ResultadoAccion>.Fallo(ErroresQuickMail.Explicar(ex, Titulo));
        }
    }
}
