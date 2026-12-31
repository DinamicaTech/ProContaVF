using System.Globalization;
using System.Text;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Mantenimiento;

/// <summary>Resultado de la búsqueda Ctrl+F: un mantenimiento o uno de sus campos.</summary>
public sealed record ResultadoBusqueda(IProveedorMantenimiento Proveedor, CampoMantenimiento? Campo, string Texto, string Ruta);

/// <summary>Una fila que no se ha podido guardar o borrar, con sus errores (por campo cuando se sabe).</summary>
public sealed record FalloFila(RegistroMantenimiento Registro, IReadOnlyList<Error> Errores);

/// <summary>Resultado de guardar una tabla: cuántas filas se guardaron y borraron, las que fallaron y lo que devolvió cada guardado.</summary>
public sealed record ResultadoFilas(int Guardadas, int Borradas, IReadOnlyList<FalloFila> Fallos,
    IReadOnlyList<(RegistroMantenimiento Antes, RegistroMantenimiento Despues)> Resultados, bool Validado)
{
    public bool EsCorrecto => Fallos.Count == 0;
}

/// <summary>
/// Servicio de la pantalla genérica (plataforma/mantenimiento): catálogo de proveedores, búsqueda, y guardar, borrar y
/// acciones con la comprobación de permiso (MANTENIMIENTO.EDITAR) y de validación en el servicio, no solo en la pantalla.
/// </summary>
public sealed class ServicioMantenimiento(IEnumerable<IProveedorMantenimiento> proveedores, Func<Task<bool>> puedeEditar)
{
    /// <summary>Las áreas de la navegación, en su orden (plataforma/mantenimiento 2026-11-29 14:20: maqueta de Parámetros y tablas v2).</summary>
    public static IReadOnlyList<string> Categorias => OrganizacionParametros.Areas;

    public IReadOnlyList<IProveedorMantenimiento> Proveedores { get; } = OrganizacionParametros.Componer(proveedores);

    public Task<bool> PuedeEditarAsync() => puedeEditar();

    public IProveedorMantenimiento? Proveedor(string clave) => Proveedores.FirstOrDefault(p => p.Clave == clave);

    /// <summary>Área de la navegación del mantenimiento: la de la organización de la pantalla, la de la ficha que lo contiene o, si no, su categoría.</summary>
    public string AreaDe(IProveedorMantenimiento p) => OrganizacionParametros.Sitio(p.Clave)?.Area ?? (PadreDe(p) is { } padre && padre != p ? AreaDe(padre) : p.Categoria);

    /// <summary>Título con el que sale en la navegación y en la cabecera.</summary>
    public string TituloDe(IProveedorMantenimiento p) => OrganizacionParametros.Sitio(p.Clave)?.Titulo ?? p.Titulo;

    /// <summary>Patrón «tabla editable»: se escribe en la propia tabla y se guarda todo junto (solo para mantenimientos 1:N).</summary>
    public bool EnTabla(IProveedorMantenimiento p) => p.Cardinalidad == Cardinalidad.Lista && OrganizacionParametros.Sitio(p.Clave)?.EnTabla == true;

    /// <summary>Las tablas hijas que se editan dentro de la ficha del mantenimiento, con su proveedor (solo las que existen).</summary>
    public IReadOnlyList<(TablaHija Hija, IProveedorMantenimiento Proveedor)> HijasDe(IProveedorMantenimiento p) =>
        (OrganizacionParametros.Sitio(p.Clave)?.Hijas ?? [])
            // Las pestañas que son tablas se cargan y se guardan como una hija más; la pantalla las pinta en su pestaña.
            .Concat((OrganizacionParametros.Sitio(p.Clave)?.Pestanas ?? []).Where(x => x.Tabla).Select(x => new TablaHija(x.Clave, x.Titulo, null, x.Ayuda)))
            .Select(h => (h, Proveedor(h.Clave))).Where(x => x.Item2 is not null).Select(x => (x.h, x.Item2!)).ToList();

    /// <summary>Los mantenimientos con vista propia que se ven como pestañas de la ficha de este, con su proveedor (solo los que existen).</summary>
    public IReadOnlyList<(PestanaFicha Pestana, IProveedorMantenimiento Proveedor)> PestanasDe(IProveedorMantenimiento p) =>
        (OrganizacionParametros.Sitio(p.Clave)?.Pestanas ?? []).Select(x => (x, Proveedor(x.Clave))).Where(x => x.Item2 is not null).Select(x => (x.x, x.Item2!)).ToList();

    /// <summary>
    /// Mantenimiento en cuya ficha se ve este (si es una tabla hija o un uno a uno) o desde cuyo campo se llega a él (si solo se llega por
    /// referencia); null si tiene entrada propia.
    /// </summary>
    public IProveedorMantenimiento? PadreDe(IProveedorMantenimiento p)
    {
        foreach (var s in OrganizacionParametros.Sitios)
            if ((s.Hijas.Any(h => h.Clave == p.Clave) || s.Pestanas.Any(h => h.Clave == p.Clave)) && Proveedor(s.Clave) is { } padre) return padre;
        foreach (var (extra, principal, _) in OrganizacionParametros.UnoAUno)
            if (extra == p.Clave && Proveedor(principal) is ProveedorConComplemento { } fundido) return fundido;
        if (OrganizacionParametros.SoloPorReferencia.Contains(p.Clave))
            return Proveedores.FirstOrDefault(o => o != p && o.Campos.Any(c => c.Tipo == TipoCampo.Referencia && c.Referencia == p.Clave));
        return null;
    }

    /// <summary>Si el mantenimiento tiene entrada propia en la navegación (los hijos, los uno a uno y los de solo referencia, no).</summary>
    public bool EnNavegacion(IProveedorMantenimiento p) => PadreDe(p) is null;

    /// <summary>
    /// Navegación de la pantalla: las áreas en el orden de <see cref="Categorias"/> y, al final, las que no están en la lista, para que
    /// ningún mantenimiento se quede sin entrada (usabilidad 2026-11-29). Dentro de cada área, en el orden de la organización y después
    /// los que no están en ella, en el orden de registro. Las tablas hijas no tienen entrada: se editan en la ficha de su padre.
    /// </summary>
    public IReadOnlyList<(string Categoria, IReadOnlyList<IProveedorMantenimiento> Proveedores)> Navegacion()
    {
        var visibles = Proveedores.Where(EnNavegacion).ToList();
        var orden = Categorias.Concat(visibles.Select(AreaDe).Where(c => !Categorias.Contains(c)).Distinct());
        var r = new List<(string, IReadOnlyList<IProveedorMantenimiento>)>();
        foreach (var area in orden)
        {
            var deArea = visibles.Where(p => AreaDe(p) == area)
                .OrderBy(p => OrganizacionParametros.Sitio(p.Clave) is { } s ? OrganizacionParametros.Sitios.ToList().IndexOf(s) : int.MaxValue)
                .ThenBy(p => visibles.IndexOf(p)).ToList();
            if (deArea.Count == 0) continue;
            r.Add((area, deArea));
        }
        return r;
    }

    /// <summary>
    /// Guarda de una vez las filas de una tabla editable o de una tabla hija (plataforma/mantenimiento 2026-11-29 14:20, «un Guardar para
    /// todo»). Primero valida todas (permiso, solo consulta y campos) y, si alguna tiene errores, no guarda nada y los devuelve por fila;
    /// después borra y guarda una a una. Un fallo al guardar no deshace las filas ya guardadas: se devuelve con su fila.
    /// <paramref name="campoIgnorado"/> es el campo que aún no tiene valor al validar (la clave de un padre nuevo).
    /// </summary>
    public async Task<ResultadoFilas> GuardarFilasAsync(IProveedorMantenimiento p, IReadOnlyList<RegistroMantenimiento> cambiadas, IReadOnlyList<RegistroMantenimiento> borradas,
        ContextoMantenimiento c, string? campoIgnorado = null, bool soloValidar = false)
    {
        var fallos = new List<FalloFila>();
        foreach (var r in borradas)
        {
            if (await Bloqueo(p, r, "borrar") is Error e) fallos.Add(new(r, [e]));
            else if (!p.PermiteBaja) fallos.Add(new(r, [SinBaja(p)]));
        }
        foreach (var r in cambiadas)
        {
            if (await Bloqueo(p, r, r.EsNuevo ? "crear" : "cambiar") is Error e) { fallos.Add(new(r, [e])); continue; }
            if (r.EsNuevo && !p.PermiteAlta) { fallos.Add(new(r, [SinAlta(p)])); continue; }
            var errores = p.Validar(r).Where(x => campoIgnorado is null || !string.Equals(x.Campo, campoIgnorado, StringComparison.OrdinalIgnoreCase)).ToList();
            if (errores.Count > 0) fallos.Add(new(r, errores.Select(ErrorDeCampo).ToList()));
        }
        if (fallos.Count > 0 || soloValidar) return new ResultadoFilas(0, 0, fallos, [], Validado: fallos.Count == 0);
        var borradasOk = 0;
        foreach (var r in borradas)
        {
            var b = await p.EliminarAsync(r, c);
            if (b.EsCorrecto) borradasOk++;
            else fallos.Add(new(r, b.Errores));
        }
        var guardadas = new List<(RegistroMantenimiento Antes, RegistroMantenimiento Despues)>();
        foreach (var r in cambiadas)
        {
            var g = await p.GuardarAsync(r, c);
            if (g.EsCorrecto) guardadas.Add((r, g.Valor));
            else fallos.Add(new(r, g.Errores));
        }
        return new ResultadoFilas(guardadas.Count, borradasOk, fallos, guardadas, Validado: true);
    }

    /// <summary>Busca por título, finalidad, sinónimos y etiquetas de campo, sin tildes ni mayúsculas.</summary>
    public IReadOnlyList<ResultadoBusqueda> Buscar(string texto, int maximo = 30)
    {
        var q = Plano(texto);
        if (q.Length == 0) return [];
        var r = new List<(int Peso, ResultadoBusqueda R)>();
        foreach (var p in Proveedores)
        {
            // Una tabla hija, un uno a uno o una tabla de solo referencia lleva a la ficha que la contiene (o desde la que se elige).
            var padre = PadreDe(p);
            var destino = padre ?? p;
            var titulo = padre is null ? TituloDe(p) : p.Titulo;
            var area = AreaDe(destino);
            var ruta = padre is null ? $"{area} › {TituloDe(p)}" : $"{area} › {TituloDe(padre)}";
            if (Plano(titulo).Contains(q)) r.Add((0, new(destino, null, titulo, padre is null ? area : ruta)));
            else if (p.Sinonimos.Any(s => Plano(s).Contains(q)) || Plano(p.Finalidad).Contains(q)) r.Add((1, new(destino, null, titulo, padre is null ? area : ruta)));
            foreach (var c in p.Campos.Where(c => Plano(c.Etiqueta).Contains(q) || c.Sinonimos.Any(s => Plano(s).Contains(q))))
                r.Add((2, new(destino, padre is null || destino.Campos.Contains(c) ? c : null, c.Etiqueta, padre is null ? ruta : $"{ruta} › {p.Titulo}")));
        }
        // Un mismo resultado puede salir dos veces (el uno a uno fundido y su original): se queda el primero.
        return r.OrderBy(x => x.Peso).ThenBy(x => x.R.Texto, StringComparer.CurrentCulture).Select(x => x.R)
            .DistinctBy(x => (x.Proveedor.Clave, x.Campo?.Clave, x.Texto)).Take(maximo).ToList();
    }

    public async Task<Resultado<RegistroMantenimiento>> GuardarAsync(IProveedorMantenimiento p, RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var bloqueo = await Bloqueo(p, r, r.EsNuevo ? "crear" : "cambiar");
        if (bloqueo is not null) return Resultado<RegistroMantenimiento>.Fallo(bloqueo);
        // Un parámetro único (fila sola) que aún no existe se crea al guardarlo por primera vez.
        if (r.EsNuevo && !p.PermiteAlta && p.Cardinalidad != Cardinalidad.Unico) return Resultado<RegistroMantenimiento>.Fallo(SinAlta(p));
        var errores = p.Validar(r);
        if (errores.Count > 0)
            return Resultado<RegistroMantenimiento>.Fallo(errores.Select(ErrorDeCampo));
        var guardado = await p.GuardarAsync(r, c);
        // Con otros datos, la última prueba de la conexión ya no dice nada de lo guardado.
        if (guardado.EsCorrecto) OlvidarPrueba(p, c);
        return guardado;
    }

    public async Task<Resultado> EliminarAsync(IProveedorMantenimiento p, RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var bloqueo = await Bloqueo(p, r, "borrar");
        if (bloqueo is not null) return Resultado.Fallo(bloqueo);
        if (!p.PermiteBaja) return Resultado.Fallo(SinBaja(p));
        return await p.EliminarAsync(r, c);
    }

    public async Task<Resultado<ResultadoAccion>> EjecutarAsync(IProveedorMantenimiento p, string accion, RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var a = p.Acciones.FirstOrDefault(x => x.Clave == accion);
        if (a is null) return Resultado<ResultadoAccion>.Fallo(AccionDesconocida(accion, p.Titulo));
        if (a.Modifica && await Bloqueo(p, r, a.Texto.ToLowerInvariant()) is Error e) return Resultado<ResultadoAccion>.Fallo(e);
        var resultado = await p.EjecutarAsync(accion, r, c);
        if (p is IConEstadoConexion conexion && accion == conexion.AccionProbar)
            _pruebas[ClavePrueba(p, c)] = new PruebaConexion(resultado.EsCorrecto,
                resultado.EsCorrecto ? resultado.Valor.Mensaje : resultado.Error?.Mensaje ?? "La prueba no ha ido bien.", DateTime.Now);
        else if (a.Modifica && resultado.EsCorrecto) OlvidarPrueba(p, c);
        return resultado;
    }

    // ---------- estado de la conexión (plataforma/mantenimiento/estado-conexion-integraciones 2026-11-29 16:52) ----------
    private sealed record PruebaConexion(bool Correcta, string Mensaje, DateTime Cuando);

    /// <summary>Última prueba de cada conexión mientras el programa está abierto (respuesta 1a del propietario: no se guarda en la BD).</summary>
    private readonly Dictionary<string, PruebaConexion> _pruebas = [];

    private static string ClavePrueba(IProveedorMantenimiento p, ContextoMantenimiento c) => p.Ambito switch
    {
        AmbitoMantenimiento.Sociedad => $"{p.Clave}|{c.Trabajo.IdSociedad}",
        AmbitoMantenimiento.Ejercicio => $"{p.Clave}|{c.Trabajo.IdSociedadEjercicio}",
        _ => p.Clave,
    };

    private void OlvidarPrueba(IProveedorMantenimiento p, ContextoMantenimiento c)
    {
        if (p is IConEstadoConexion) _pruebas.Remove(ClavePrueba(p, c));
    }

    /// <summary>
    /// Estado de la conexión del registro guardado de una integración: el que da el proveedor según lo guardado y, encima, si hay datos que probar,
    /// el resultado de la última prueba desde que se abrió el programa. Null si el mantenimiento no tiene estado de conexión.
    /// </summary>
    public EstadoConexion? EstadoConexion(IProveedorMantenimiento p, RegistroMantenimiento guardado, ContextoMantenimiento c)
    {
        if (p is not IConEstadoConexion conexion) return null;
        var estado = conexion.EstadoGuardado(guardado);
        if (estado.Nivel != NivelConexion.SinProbar || !_pruebas.TryGetValue(ClavePrueba(p, c), out var prueba)) return estado;
        var cuando = prueba.Cuando.Date == DateTime.Today ? $"hoy a las {prueba.Cuando:HH:mm}" : $"el {prueba.Cuando:dd/MM/yyyy} a las {prueba.Cuando:HH:mm}";
        return prueba.Correcta
            ? new EstadoConexion(NivelConexion.Correcta, "Conectado", $"Probada {cuando}: {prueba.Mensaje}")
            : new EstadoConexion(NivelConexion.Fallida, "La conexión falla", $"Probada {cuando}: {prueba.Mensaje}");
    }

    /// <summary>Propuesta de una acción (qué hará, sin cambiar nada), con las mismas comprobaciones que al ejecutarla.</summary>
    public async Task<Resultado<ResultadoAccion>> ProponerAsync(IProveedorMantenimiento p, string accion, RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var a = p.Acciones.FirstOrDefault(x => x.Clave == accion);
        if (a is null) return Resultado<ResultadoAccion>.Fallo(AccionDesconocida(accion, p.Titulo));
        if (a.Modifica && await Bloqueo(p, r, a.Texto.ToLowerInvariant()) is Error e) return Resultado<ResultadoAccion>.Fallo(e);
        return await p.ProponerAsync(accion, r, c);
    }

    private async Task<Error?> Bloqueo(IProveedorMantenimiento p, RegistroMantenimiento r, string verbo)
    {
        if (p.MotivoSoloConsulta is string m)
            return new Error("Mantenimiento.SoloConsulta", $"«{p.Titulo}» es de solo consulta: aquí no se puede {verbo}.", p.Titulo, m,
                "No hace falta cambiar nada en esta pantalla. Si crees que debe cambiarse, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.");
        if (!await puedeEditar())
            return new Error("Seguridad.SinPermiso", $"No tienes permiso para {verbo} en los mantenimientos: tu perfil es de consulta.", p.Titulo,
                "Tu usuario está en un grupo que solo puede consultar.",
                "Pide a quien administra los permisos que te dé el de edición en Configuración › Grupos y permisos.");
        if (r.MotivoSoloLectura is string ml && verbo != "crear")
            return new Error("Mantenimiento.SoloLectura", $"«{p.TituloRegistro(r)}» no se puede {verbo}.", p.TituloRegistro(r), ml,
                "Déjalo como está; si hay que corregirlo, hazlo donde indica la causa.");
        return null;
    }

    /// <summary>Error de un campo que no pasa la validación: el texto va al campo (borde rojo y ayuda) y, entero, al resumen.</summary>
    public static Error ErrorDeCampo(ErrorCampo e) =>
        new("Mantenimiento.Campo", e.Mensaje, e.Campo, null, "Corrige el campo marcado en rojo y vuelve a guardar.");

    public static Error SinAlta(IProveedorMantenimiento p) =>
        new("Mantenimiento.SinAlta", $"En «{p.Titulo}» no se crean registros.", p.Titulo,
            "Este mantenimiento solo deja cambiar los registros que ya existen.",
            "Quita la fila nueva (o descarta los cambios) y cambia uno de los registros de la lista.");

    public static Error SinBaja(IProveedorMantenimiento p) =>
        new("Mantenimiento.SinBaja", $"En «{p.Titulo}» no se borran registros.", p.Titulo,
            "Este mantenimiento no deja borrar sus registros.",
            "Descarta el borrado. Si lo que quieres es que no se use más, mira si tiene la casilla «Activo» y desmárcala.");

    public static Error AccionDesconocida(string accion, string titulo) =>
        new("Mantenimiento.AccionDesconocida", $"No encuentro la acción «{accion}» en «{titulo}».", titulo,
            "La pantalla ha pedido una acción que este mantenimiento no tiene; es un fallo del programa, no de tus datos.",
            "Cierra y vuelve a abrir la pantalla. Si sigue pasando, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.");

    public static string Plano(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var d = texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(d.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
    }
}

/// <summary>
/// Configuración general (tabla Configuracion, una sola fila con IdConfiguracion = 1; dueño: plataforma/mantenimiento). Por temas
/// (plataforma/mantenimiento/configuracion-general-temas 2026-11-29 16:52, maqueta de Parámetros y tablas): Contabilidad, Correo, Acceso, Servicios
/// externos y VeriFactu, con la identificación del sistema informático plegada al final; «Modificado el / por» va al pie.
/// </summary>
public sealed class ProveedorConfiguracionGeneral(IBaseDatos bd) : ProveedorTablaAccess(bd, "general", "Configuración general", "General",
    "Ajustes comunes a todas las empresas de esta base de datos: contabilidad, correo, acceso, servicios externos, VeriFactu e identificación del sistema informático.",
    AmbitoMantenimiento.Compartido, "configuración",
    "Configuracion", "IdConfiguracion", ClaveNueva.Escrita,
    [
        new("UmbralCuadreMayor", "Umbral para reiniciar el cuadre del Mayor", TipoCampo.Importe) { Grupo = "con", Ancho = "s", Sinonimos = ["cuadre", "mayor", "umbral", "tolerancia"],
            Ayuda = "Contabilidad › Reiniciar el cuadre del Mayor marca como cuadradas las subcuentas del ejercicio de trabajo con un saldo de hasta este importe, positivo o negativo, y quita la casilla a las demás. Vacío: 0,05 €." },
        new("RutaNas", "Carpeta del NAS", TipoCampo.Ruta)
        {
            Grupo = "doc", Longitud = 255, Ancho = "l", Sinonimos = ["nas", "synology", "carpeta", "raiz", "compras", "proveedores", "otro puesto"],
            Ayuda = "Carpeta del NAS tal como la ve este equipo (por ejemplo D:\\SynologyBox\\SynologyDrive), donde están las carpetas de compras de cada año. " +
                "Las rutas de documentos que cuelgan de ella se guardan relativas a ella, así que otro puesto las encuentra aunque vea el NAS en otro sitio: lo indica en Configuración › «Carpetas en este equipo». " +
                "La carpeta de documentos de cada empresa está en Empresas. Si la cambias, cierra y vuelve a abrir ProContaVF.",
        },
        new("EmailIncidencias", "Correo para incidencias", TipoCampo.Email) { Grupo = "cor", Longitud = 255, Ancho = "l", Sinonimos = ["email", "correo"], Ayuda = "Recibe los resúmenes de incidencias de los procesos. Vacío: no se envían avisos." },
        new("CorreoDesviarA", "Desviar todo el correo a", TipoCampo.Email) { Grupo = "cor", Longitud = 254, Ancho = "l", Sinonimos = ["pruebas", "desvio", "correo", "email"],
            Nota = "Solo para una base de datos de pruebas.",
            Ayuda = "Solo para una BD de pruebas: con una dirección, todo correo que envíe ProContaVF sale únicamente a ella, con los destinatarios reales anotados. Vacío, el correo va a sus destinatarios." },
        new("OcultarListaOperadoresAcceso", "Ocultar la lista de operadores al entrar", TipoCampo.Logico) { Ayuda = "Marcado, la ventana de entrada no muestra los operadores existentes: cada uno escribe su nombre.", Grupo = "acc",
            Sinonimos = ["operadores", "entrada", "login"] },
        new("ContrasenaObligatoria", "Contraseña obligatoria", TipoCampo.Logico) { Grupo = "acc", Sinonimos = ["contraseña", "password", "clave", "seguridad"],
            Ayuda = "Marcado, todo operador tiene que tener contraseña: quien no la tenga la pone al entrar, antes de elegir la sociedad. Desmarcado, la contraseña es opcional y vacía se entra sin ella." },
        new("ContrasenaLongitudMinima", "Longitud mínima de la contraseña", TipoCampo.Entero) { Grupo = "acc", Ancho = "xs", Minimo = 0, Maximo = 64,
            Sinonimos = ["contraseña", "password", "longitud", "caracteres"],
            Ayuda = "Caracteres mínimos de una contraseña (0 a 64; se recomienda 8 o más). 0: sin mínimo. Quien entre con una más corta la cambia al entrar." },
        new("ContrasenaTiposCaracter", "Tipos de carácter exigidos", TipoCampo.Entero) { Grupo = "acc", Ancho = "xs", Minimo = 0, Maximo = 4,
            Sinonimos = ["contraseña", "password", "complejidad", "mayúsculas", "números", "símbolos"],
            Ayuda = "Cuántos tipos distintos tiene que mezclar la contraseña (0 a 4) entre mayúsculas, minúsculas, números y símbolos. Se recomienda 2 como mucho: alarga antes la longitud. Quien entre con una que no cumpla la cambia al entrar." },
        new("EndpointIPC", "Servicio del IPC (INE)") { Ayuda = "Dirección web oficial del INE de la que se lee el IPC interanual para actualizar rentas. Vacío: la dirección oficial del INE.", Grupo = "ext", Longitud = 255, Ancho = "f", Sinonimos = ["endpoint", "url", "ipc"] },
        new("EndpointIRAV", "Servicio del IRAV (INE)") { Ayuda = "Dirección web oficial del INE de la que se lee el índice de referencia de arrendamientos de vivienda (IRAV). Vacío: la dirección oficial del INE.", Grupo = "ext", Longitud = 255, Ancho = "f", Sinonimos = ["endpoint", "url", "irav"] },
        new("UrlDatosFiscalesIS", "Datos fiscales del IS (AEAT)") { Grupo = "ext", Longitud = 255, Ancho = "f", Sinonimos = ["datos fiscales", "sede", "aeat", "url", "sociedades"],
            Marca = "Página de ayuda de la Sede de la AEAT", Nota = "La abre el botón de la pantalla del Impuesto sobre Sociedades.",
            Ayuda = "Página de la Sede de la AEAT con el enlace a la consulta de datos fiscales del Impuesto sobre Sociedades (hace falta certificado). La abre el botón de la pantalla del impuesto. Vacía: " + "https://sede.agenciatributaria.gob.es/Sede/ayuda/consultas-informaticas/impuesto-sobre-sociedades-ayuda-tecnica/consulta-datos-fiscales-sociedades.html" + "." },
        new("VeriFactuActivo", "Activar VeriFactu", TipoCampo.Logico) { Grupo = "vf", Sinonimos = ["verifactu", "aeat"], Nota = "Activado, cada factura se envía a la AEAT al validarla.",
            Ayuda = "Activado, validar numera la factura y la envía a la AEAT; solo cuando la acepta queda validada y se genera su asiento. Si no la acepta, queda pendiente de validar con su número y se reintenta con «Enviar a VeriFactu». " +
                "Desactivado, las facturas se validan sin comunicarse a la AEAT y sin QR; las validadas así no se envían después. Para enviar hace falta la carpeta de datos, la identificación del sistema y, en Empresas, el certificado y el entorno de cada empresa." },
        new("RutaDatosVeriFactu", "Carpeta de datos", TipoCampo.Ruta) { Ayuda = "Carpeta raíz donde se guardan los registros de VeriFactu y la cadena de huellas, compartida por todos los equipos (mejor en red). Dentro hay una subcarpeta para pruebas y otra para producción. Si se cambia, hay que cerrar y abrir ProContaVF.", Grupo = "vf", Longitud = 255, Ancho = "l",
            Sinonimos = ["verifactu", "carpeta"] },
        new("SistemaInformaticoNombreRazon", "Nombre o razón social del productor") { Ayuda = "Quién ha desarrollado el programa de facturación. Se declara a la AEAT en cada registro de VeriFactu.", Grupo = "sis", Longitud = 120, Ancho = "l" },
        new("SistemaInformaticoNIF", "NIF del productor", TipoCampo.Codigo) { Ayuda = "NIF de quien ha desarrollado el programa de facturación; va en cada registro de VeriFactu.", Grupo = "sis", Longitud = 9, Ancho = "s", Sinonimos = ["nif"] },
        new("SistemaInformaticoNombre", "Nombre del sistema") { Ayuda = "Nombre del programa de facturación tal como se declara a la AEAT (por ejemplo ProContaVF).", Grupo = "sis", Longitud = 30 },
        new("SistemaId", "Id del sistema", TipoCampo.Codigo) { Ayuda = "Código de dos caracteres que el productor asigna al programa de facturación y que se declara en VeriFactu.", Grupo = "sis", Longitud = 2, Ancho = "xs" },
        new("SistemaInformaticoVersion", "Versión") { Ayuda = "Versión instalada del programa de facturación que se declara a la AEAT en VeriFactu.", Grupo = "sis", Longitud = 50, Ancho = "s", Sinonimos = ["version"] },
        new("SistemaInformaticoNumeroInstalacion", "Número de instalación") { Grupo = "sis", Longitud = 100, Ayuda = "Identificador estable y único de esta instalación. No se regenera ni se reutiliza en otra instalación." },
        new("SistemaInformaticoTipoUsoPosibleSoloVerifactu", "Tipo de uso posible solo VeriFactu", TipoCampo.Lista) { Ayuda = "Se declara a la AEAT: S si el programa solo puede funcionar en modo VeriFactu; N si también admite el modo no VeriFactu.", Grupo = "sis", Opciones = [new("S", "S · solo VeriFactu"), new("N", "N · también no VeriFactu")], Ancho = "s" },
        new("SistemaInformaticoTipoUsoPosibleMultiOT", "Tipo de uso posible multi-OT", TipoCampo.Lista) { Ayuda = "Se declara a la AEAT: S si el programa factura para varias empresas (obligados tributarios); N si solo para una.", Grupo = "sis", Opciones = [new("S", "S · varios obligados"), new("N", "N · un solo obligado")], Ancho = "s" },
        new("FechaModificacion", "Modificado el", TipoCampo.Fecha) { Ayuda = "Fecha del último cambio guardado en esta configuración. Se rellena sola y se ve en el pie.", SoloLectura = true, Oculto = true },
        new("OperadorModificacion", "Modificado por") { Ayuda = "Operador que guardó el último cambio de esta configuración. Se rellena solo y se ve en el pie.", SoloLectura = true, Oculto = true },
    ],
    [])
{
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override IReadOnlyList<string> Sinonimos => ["nas", "sistema informatico", "nif", "version", "instalacion", "incidencias", "endpoint", "cuadre", "verifactu", "correo", "acceso"];

    public override IReadOnlyList<GrupoCampos> Grupos =>
    [
        new("con", "Contabilidad"),
        new("doc", "Carpetas de documentos") { Descripcion = "La carpeta de documentos de cada empresa está en Empresas; cada equipo puede ver las dos en otro sitio (Configuración › «Carpetas en este equipo»)." },
        new("cor", "Correo"),
        new("acc", "Acceso"),
        new("ext", "Servicios externos") { Descripcion = "Direcciones de las que el programa lee datos. Vacías, se usa la dirección oficial." },
        new("vf", "VeriFactu")
        {
            Descripcion = "Obligatorio cuando venza el último plazo de la factura electrónica (Real Decreto-ley 43/2026: hoy, el 6/10/2028). Desactivado, las facturas se validan sin comunicarse a la AEAT y sin QR.",
            Acciones = ["declaracion"],
        },
        new("sis", "Identificación del sistema informático") { Plegado = true, Resumen = ResumenSistema },
    ];

    public override bool SoloApartados => true;

    /// <summary>Una contraseña no puede mezclar más tipos de carácter que caracteres tiene (seguridad/permisos/politica-contrasenas).</summary>
    public override IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento r)
    {
        var errores = base.Validar(r).ToList();
        if (r.Entero("ContrasenaLongitudMinima") is int longitud and > 0 && r.Entero("ContrasenaTiposCaracter") is int tipos && tipos > longitud)
            errores.Add(new("ContrasenaTiposCaracter", $"Tipos de carácter exigidos: con una longitud mínima de {longitud} no se pueden exigir {tipos} tipos. Sube la longitud mínima a {tipos} o más, o baja los tipos a {longitud}."));
        return errores;
    }

    public override string TituloRegistro(RegistroMantenimiento r) => "Configuración general";

    /// <summary>Lo que se ve de la identificación del sistema sin desplegarla: «ProContaVF · versión 1.4 · instalación 0001 · productor B00000000».</summary>
    internal static string? ResumenSistema(RegistroMantenimiento r)
    {
        var partes = new[]
        {
            r.Texto("SistemaInformaticoNombre"),
            r.Texto("SistemaInformaticoVersion") is { } v ? $"versión {v}" : null,
            r.Texto("SistemaInformaticoNumeroInstalacion") is { } n ? $"instalación {n}" : null,
            r.Texto("SistemaInformaticoNIF") is { } nif ? $"productor {nif}" : null,
        }.Where(p => p is not null).ToList();
        return partes.Count == 0 ? "Sin rellenar" : string.Join(" · ", partes);
    }

    /// <summary>«Modificado el 27/11/2026 por Ronald», en el pie cuando no hay cambios.</summary>
    public override string? TextoPie(RegistroMantenimiento r) => r["FechaModificacion"] is DateTime f
        ? $"Modificado el {f:dd/MM/yyyy}{(r.Texto("OperadorModificacion") is { } o ? $" por {o}" : "")}" : null;

    /// <summary>La única fila; si aún no existe, un registro nuevo que se crea al guardar.</summary>
    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto)
    {
        var filas = await base.ListarAsync(contexto);
        return filas.Count > 0 ? [filas[0]] : [await NuevoAsync(contexto)];
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto)
    {
        if (registro.EsNuevo)
        {
            await _bd2.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO Configuracion (IdConfiguracion, OcultarListaOperadoresAcceso) VALUES (?, ?)", (byte)1, false));
            registro.Clave = (byte)1;
        }
        foreach (var campo in new[] { "ContrasenaLongitudMinima", "ContrasenaTiposCaracter" })
            registro[campo] ??= 0;
        registro["FechaModificacion"] = DateTime.Now;
        registro["OperadorModificacion"] = contexto.Actor.Nombre.Length > 30 ? contexto.Actor.Nombre[..30] : contexto.Actor.Nombre;
        var r = await base.GuardarAsync(registro, contexto);
        if (r.EsCorrecto) await _bd2.EjecutarAsync(s => s.EjecutarAsync("UPDATE Configuracion SET FechaModificacion = ?, OperadorModificacion = ? WHERE IdConfiguracion = 1",
            registro["FechaModificacion"], registro["OperadorModificacion"]));
        return r.EsCorrecto ? Resultado<RegistroMantenimiento>.Correcto((await ListarAsync(contexto)).First()) : r;
    }

    private readonly IBaseDatos _bd2 = bd;
}
