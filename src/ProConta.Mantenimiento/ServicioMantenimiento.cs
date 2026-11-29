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
        (OrganizacionParametros.Sitio(p.Clave)?.Hijas ?? []).Select(h => (h, Proveedor(h.Clave))).Where(x => x.Item2 is not null).Select(x => (x.h, x.Item2!)).ToList();

    /// <summary>
    /// Mantenimiento en cuya ficha se ve este (si es una tabla hija o un uno a uno) o desde cuyo campo se llega a él (si solo se llega por
    /// referencia); null si tiene entrada propia.
    /// </summary>
    public IProveedorMantenimiento? PadreDe(IProveedorMantenimiento p)
    {
        foreach (var s in OrganizacionParametros.Sitios)
            if (s.Hijas.Any(h => h.Clave == p.Clave) && Proveedor(s.Clave) is { } padre) return padre;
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
            else if (!p.PermiteBaja) fallos.Add(new(r, [new Error("Mantenimiento.SinBaja", $"En {p.Titulo} no se borran registros.")]));
        }
        foreach (var r in cambiadas)
        {
            if (await Bloqueo(p, r, r.EsNuevo ? "crear" : "cambiar") is Error e) { fallos.Add(new(r, [e])); continue; }
            if (r.EsNuevo && !p.PermiteAlta) { fallos.Add(new(r, [new Error("Mantenimiento.SinAlta", $"En {p.Titulo} no se crean registros.")])); continue; }
            var errores = p.Validar(r).Where(x => campoIgnorado is null || !string.Equals(x.Campo, campoIgnorado, StringComparison.OrdinalIgnoreCase)).ToList();
            if (errores.Count > 0) fallos.Add(new(r, errores.Select(x => new Error("Mantenimiento.Campo", x.Mensaje, x.Campo)).ToList()));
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
        if (r.EsNuevo && !p.PermiteAlta && p.Cardinalidad != Cardinalidad.Unico) return Resultado<RegistroMantenimiento>.Fallo(new Error("Mantenimiento.SinAlta", $"En {p.Titulo} no se crean registros."));
        var errores = p.Validar(r);
        if (errores.Count > 0)
            return Resultado<RegistroMantenimiento>.Fallo(errores.Select(e => new Error("Mantenimiento.Campo", e.Mensaje, e.Campo)));
        return await p.GuardarAsync(r, c);
    }

    public async Task<Resultado> EliminarAsync(IProveedorMantenimiento p, RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var bloqueo = await Bloqueo(p, r, "borrar");
        if (bloqueo is not null) return Resultado.Fallo(bloqueo);
        if (!p.PermiteBaja) return Resultado.Fallo(new Error("Mantenimiento.SinBaja", $"En {p.Titulo} no se borran registros."));
        return await p.EliminarAsync(r, c);
    }

    public async Task<Resultado<ResultadoAccion>> EjecutarAsync(IProveedorMantenimiento p, string accion, RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var a = p.Acciones.FirstOrDefault(x => x.Clave == accion);
        if (a is null) return Resultado<ResultadoAccion>.Fallo(new Error("Mantenimiento.AccionDesconocida", $"La acción «{accion}» no existe en {p.Titulo}."));
        if (a.Modifica && await Bloqueo(p, r, a.Texto.ToLowerInvariant()) is Error e) return Resultado<ResultadoAccion>.Fallo(e);
        return await p.EjecutarAsync(accion, r, c);
    }

    /// <summary>Propuesta de una acción (qué hará, sin cambiar nada), con las mismas comprobaciones que al ejecutarla.</summary>
    public async Task<Resultado<ResultadoAccion>> ProponerAsync(IProveedorMantenimiento p, string accion, RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var a = p.Acciones.FirstOrDefault(x => x.Clave == accion);
        if (a is null) return Resultado<ResultadoAccion>.Fallo(new Error("Mantenimiento.AccionDesconocida", $"La acción «{accion}» no existe en {p.Titulo}."));
        if (a.Modifica && await Bloqueo(p, r, a.Texto.ToLowerInvariant()) is Error e) return Resultado<ResultadoAccion>.Fallo(e);
        return await p.ProponerAsync(accion, r, c);
    }

    private async Task<Error?> Bloqueo(IProveedorMantenimiento p, RegistroMantenimiento r, string verbo)
    {
        if (p.MotivoSoloConsulta is string m) return new Error("Mantenimiento.SoloConsulta", m, p.Titulo);
        if (!await puedeEditar())
            return new Error("Seguridad.SinPermiso", $"No tienes permiso para {verbo} en los mantenimientos: tu perfil es de consulta.", p.Titulo,
                null, "Pídeselo a quien administra los permisos.");
        if (r.MotivoSoloLectura is string ml && verbo != "crear") return new Error("Mantenimiento.SoloLectura", ml, p.TituloRegistro(r));
        return null;
    }

    public static string Plano(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var d = texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(d.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
    }
}

/// <summary>Configuración general (tabla Configuracion, una sola fila con IdConfiguracion = 1; dueño: plataforma/mantenimiento).</summary>
public sealed class ProveedorConfiguracionGeneral(IBaseDatos bd) : ProveedorTablaAccess(bd, "general", "Configuración general", "General",
    "Identificación del sistema informático, ubicaciones de trabajo y correo de incidencias.", AmbitoMantenimiento.Compartido, "configuración",
    "Configuracion", "IdConfiguracion", ClaveNueva.Escrita,
    [
        new("SistemaInformaticoNombreRazon", "Nombre o razón social del productor") { Ayuda = "Quién ha desarrollado el programa de facturación. Se declara a la AEAT en cada registro de VeriFactu.", Grupo = "sis", Longitud = 120, Ancho = "l" },
        new("SistemaInformaticoNIF", "NIF del productor", TipoCampo.Codigo) { Ayuda = "NIF de quien ha desarrollado el programa de facturación; va en cada registro de VeriFactu.", Grupo = "sis", Longitud = 9, Ancho = "s", Sinonimos = ["nif"] },
        new("SistemaInformaticoNombre", "Nombre del sistema") { Ayuda = "Nombre del programa de facturación tal como se declara a la AEAT (por ejemplo ProContaVF).", Grupo = "sis", Longitud = 30 },
        new("SistemaId", "Id del sistema", TipoCampo.Codigo) { Ayuda = "Código de dos caracteres que el productor asigna al programa de facturación y que se declara en VeriFactu.", Grupo = "sis", Longitud = 2, Ancho = "xs" },
        new("SistemaInformaticoVersion", "Versión") { Ayuda = "Versión instalada del programa de facturación que se declara a la AEAT en VeriFactu.", Grupo = "sis", Longitud = 50, Ancho = "s", Sinonimos = ["version"] },
        new("SistemaInformaticoNumeroInstalacion", "Número de instalación") { Grupo = "sis", Longitud = 100, Ayuda = "Identificador estable y único de esta instalación. No se regenera ni se reutiliza en otra instalación." },
        new("SistemaInformaticoTipoUsoPosibleSoloVerifactu", "Tipo de uso posible solo VeriFactu", TipoCampo.Lista) { Ayuda = "Se declara a la AEAT: S si el programa solo puede funcionar en modo VeriFactu; N si también admite el modo no VeriFactu.", Grupo = "sis", Opciones = [new("S", "S · solo VeriFactu"), new("N", "N · también no VeriFactu")], Ancho = "s" },
        new("SistemaInformaticoTipoUsoPosibleMultiOT", "Tipo de uso posible multi-OT", TipoCampo.Lista) { Ayuda = "Se declara a la AEAT: S si el programa factura para varias empresas (obligados tributarios); N si solo para una.", Grupo = "sis", Opciones = [new("S", "S · varios obligados"), new("N", "N · un solo obligado")], Ancho = "s" },
        new("RutaDatosVeriFactu", "Carpeta de datos de VeriFactu", TipoCampo.Ruta) { Ayuda = "Carpeta raíz donde se guardan los registros de VeriFactu; dentro se crean Inbox, Outbox, Blockchains, Invoices y Log.", Grupo = "ubi", Longitud = 255, Ancho = "l" },
        new("EndpointIPC", "Dirección del servicio IPC") { Ayuda = "Dirección web oficial del INE de la que se lee el IPC interanual para actualizar rentas.", Grupo = "ubi", Longitud = 255, Ancho = "l", Sinonimos = ["endpoint", "url"] },
        new("EndpointIRAV", "Dirección del servicio IRAV") { Ayuda = "Dirección web oficial del INE de la que se lee el índice de referencia de arrendamientos de vivienda (IRAV).", Grupo = "ubi", Longitud = 255, Ancho = "l", Sinonimos = ["endpoint", "url"] },
        new("UrlDatosFiscalesIS", "Página de los datos fiscales del IS") { Grupo = "ubi", Longitud = 255, Ancho = "l", Sinonimos = ["datos fiscales", "sede", "aeat", "url", "sociedades"],
            Ayuda = "Página de la Sede de la AEAT con el enlace a la consulta de datos fiscales del Impuesto sobre Sociedades (hace falta certificado). La abre el botón de la pantalla del impuesto. Vacía: " + "https://sede.agenciatributaria.gob.es/Sede/ayuda/consultas-informaticas/impuesto-sobre-sociedades-ayuda-tecnica/consulta-datos-fiscales-sociedades.html" + "." },
        new("EmailIncidencias", "Correo para incidencias", TipoCampo.Email) { Grupo = "ubi", Longitud = 255, Ancho = "l", Sinonimos = ["email", "correo"], Ayuda = "Recibe los resúmenes de incidencias de los procesos. Vacío: no se envían avisos." },
        new("CorreoDesviarA", "Desviar todo el correo a", TipoCampo.Email) { Grupo = "ubi", Longitud = 254, Ancho = "l", Sinonimos = ["pruebas", "desvio", "correo", "email"],
            Ayuda = "Solo para una BD de pruebas: con una dirección, todo correo que envíe ProContaVF sale únicamente a ella, con los destinatarios reales anotados. Vacío, el correo va a sus destinatarios." },
        new("OcultarListaOperadoresAcceso", "Ocultar la lista de operadores al entrar", TipoCampo.Logico) { Ayuda = "Marcado, la ventana de entrada no muestra los operadores existentes: cada uno escribe su nombre.", Grupo = "ubi" },
        new("VeriFactuActivo", "Activar VeriFactu", TipoCampo.Logico) { Grupo = "sis", Sinonimos = ["verifactu", "aeat"], Ayuda = "Desactivado, las facturas se validan sin comunicarse a la AEAT y sin QR. Las validadas así no se envían después. VeriFactu aún no está disponible en esta versión: activado, validar se detiene y lo explica." },
        new("UmbralCuadreMayor", "Umbral para reiniciar el cuadre del Mayor", TipoCampo.Importe) { Grupo = "con", Ancho = "s", Sinonimos = ["cuadre", "mayor", "umbral", "tolerancia"],
            Ayuda = "Contabilidad › Reiniciar el cuadre del Mayor marca como cuadradas las subcuentas del ejercicio de trabajo con un saldo de hasta este importe, positivo o negativo, y quita la casilla a las demás. Vacío: 0,05 €." },
        new("FechaModificacion", "Modificado el", TipoCampo.Fecha) { Ayuda = "Fecha del último cambio guardado en esta configuración. Se rellena sola.", Grupo = "ubi", SoloLectura = true },
        new("OperadorModificacion", "Modificado por") { Ayuda = "Operador que guardó el último cambio de esta configuración. Se rellena solo.", Grupo = "ubi", SoloLectura = true },
    ],
    [])
{
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override IReadOnlyList<string> Sinonimos => ["sistema informatico", "nif", "version", "instalacion", "incidencias", "endpoint", "cuadre"];
    public override IReadOnlyList<GrupoCampos> Grupos => [new("sis", "Identificación del sistema"), new("ubi", "Ubicaciones e integraciones"), new("con", "Contabilidad")];
    public override string TituloRegistro(RegistroMantenimiento r) => "Configuración general";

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
        registro["FechaModificacion"] = DateTime.Now;
        registro["OperadorModificacion"] = contexto.Actor.Nombre.Length > 30 ? contexto.Actor.Nombre[..30] : contexto.Actor.Nombre;
        var r = await base.GuardarAsync(registro, contexto);
        if (r.EsCorrecto) await _bd2.EjecutarAsync(s => s.EjecutarAsync("UPDATE Configuracion SET FechaModificacion = ?, OperadorModificacion = ? WHERE IdConfiguracion = 1",
            registro["FechaModificacion"], registro["OperadorModificacion"]));
        return r.EsCorrecto ? Resultado<RegistroMantenimiento>.Correcto((await ListarAsync(contexto)).First()) : r;
    }

    private readonly IBaseDatos _bd2 = bd;
}
