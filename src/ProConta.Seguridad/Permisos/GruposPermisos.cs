using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Seguridad.Permisos;

/// <summary>Acción protegida tal como la ve el operador en Configuración › Grupos y permisos.</summary>
public sealed record AccionProtegida(string Codigo, string Nombre, string Area, string Descripcion);

/// <summary>
/// Catálogo de las acciones protegidas, por áreas (seguridad/pantallas/grupos-y-permisos). Una acción nueva en <see cref="Acciones"/>
/// se añade también aquí, para que se pueda asignar desde la pantalla.
/// </summary>
public static class CatalogoAcciones
{
    public static IReadOnlyList<string> Areas { get; } = ["Facturas", "Contabilidad", "Datos maestros", "Modelos tributarios", "Documentos", "Seguridad", "Configuración"];

    public static IReadOnlyList<AccionProtegida> Todas { get; } =
    [
        new(Acciones.FacturasEditar, "Editar facturas", "Facturas", "Crear y modificar borradores de facturas de venta y de compra"),
        new(Acciones.FacturasValidar, "Validar facturas", "Facturas", "Validar un borrador: le da número y lo contabiliza"),
        new(Acciones.FacturasRectificar, "Rectificar facturas", "Facturas", "Emitir facturas rectificativas de facturas validadas"),
        new(Acciones.VeriFactuProduccion, "Pasar una empresa a Producción en VeriFactu", "Facturas", "Desde entonces sus facturas se envían a la AEAT con validez fiscal; también devolverla a Pruebas si aún no ha enviado nada"),
        new(Acciones.TrimestreCambiar, "Cambiar el trimestre activo", "Contabilidad", "Cambiar el trimestre en el que se trabaja"),
        new(Acciones.LiquidacionIva, "Liquidar el IVA", "Contabilidad", "Liquidar el IVA de un trimestre y deshacerlo; cierra el trimestre"),
        new(Acciones.Amortizacion, "Amortizar los activos", "Contabilidad", "Confirmar y deshacer la amortización de un periodo"),
        new(Acciones.FacturasPendientes, "Contabilizar las facturas pendientes de recibir", "Contabilidad", "Provisión del 31/12 y su reversión"),
        new(Acciones.CentimosResiduales, "Saldar los céntimos residuales", "Contabilidad", "Asientos de redondeo del 31/12"),
        new(Acciones.ImpuestoSociedades, "Contabilizar el Impuesto sobre Sociedades", "Contabilidad", "Gasto por impuesto y saldo de las 473"),
        new(Acciones.CierreEjercicio, "Cerrar y reabrir el ejercicio", "Contabilidad", "Regularización, cierre, apertura del siguiente y reapertura"),
        new(Acciones.CierreMensual, "Revisar el cierre mensual", "Contabilidad", "Contabilidad › Cierre mensual: marcar un mes como revisado, quitar la marca y dar por bueno un punto con una nota"),
        new(Acciones.Dividendos, "Repartir dividendos", "Contabilidad", "Repartir, corregir y deshacer un reparto de dividendos"),
        new(Acciones.MantenimientoEditar, "Editar Parámetros y tablas", "Datos maestros", "Modificar parámetros, series, conceptos, formas de pago…"),
        new(Acciones.Activos, "Ver y modificar los activos", "Datos maestros", "Listado, ficha, alta y subcuentas de los activos"),
        new(Acciones.CentrosCoste, "Ver y modificar los centros de coste", "Datos maestros", "Crear, editar, mover, dar de baja, reactivar y eliminar centros de coste"),
        new(Acciones.TercerosEliminarFusionar, "Eliminar y fusionar terceros", "Datos maestros", "Eliminar fichas que nada usa y fusionar una ficha repetida en la buena"),
        new(Acciones.ModelosVer, "Ver los modelos tributarios", "Modelos tributarios", "Borradores, ficheros, justificantes y consulta a la AEAT"),
        new(Acciones.ModelosPresentar, "Presentar modelos a la AEAT", "Modelos tributarios", "Presentar modelos y complementarias con el certificado"),
        new(Acciones.Certificados, "Certificados para terceros", "Modelos tributarios", "Generar, ver y enviar por correo los certificados anuales de retenciones, la relación de los inquilinos y el 347"),
        new(Acciones.ImpuestoTuristico, "Impuesto turístico de Cataluña", "Modelos tributarios", "Ver el informe del semestre, exportarlo y marcarlo como presentado en el modelo 950"),
        new(Acciones.Documentos, "Gestionar documentos", "Documentos", "Añadir, archivar, vincular, versionar y eliminar documentos"),
        new(Acciones.Operadores, "Gestionar operadores, grupos y permisos", "Seguridad", "El rol de operador en Terceros, sus grupos y contraseñas, y la pantalla Grupos y permisos"),
        new(Acciones.Automatizaciones, "Gestionar las automatizaciones", "Configuración", "Configuración › Automatizaciones: nivel y horario de lo que ProContaVF hace solo, ejecutarlo ahora, revisar lo preparado y crear la tarea de Windows"),
    ];

    public static AccionProtegida? Buscar(string codigo) => Todas.FirstOrDefault(a => string.Equals(a.Codigo, codigo, StringComparison.OrdinalIgnoreCase));

    /// <summary>Nombre de la acción para el operador (el código si no está en el catálogo).</summary>
    public static string Nombre(string codigo) => Buscar(codigo)?.Nombre ?? codigo;
}

/// <summary>Grupo tal como se edita. Un grupo nuevo, aún sin grabar, tiene un <see cref="Id"/> negativo.</summary>
public sealed record GrupoEdicion(int Id, string Codigo, string Nombre, string? Descripcion, bool Activo)
{
    /// <summary>Grupo técnico: el programa lo reconoce por su código (ADMINISTRADORES) y no se desactiva.</summary>
    public bool Tecnico => string.Equals(Codigo, ServicioOperadores.GrupoAdministradores, StringComparison.OrdinalIgnoreCase);
    public bool EsNuevo => Id < 0;
}

/// <summary>Operador con su tercero, para la pestaña Operadores de un grupo.</summary>
public sealed record OperadorEdicion(int IdOperador, string Nombre, int IdTercero, string NombreTercero, bool Activo);

/// <summary>Sociedad que se puede asignar a un grupo.</summary>
public sealed record SociedadEdicion(string IdSociedad, string Nombre, string Nif);

/// <summary>
/// Foto de los grupos y de sus asignaciones: acciones (PermisosAccionesGrupo), sociedades (AccesoSociedadesGrupo) y miembros
/// (OperadoresGrupos). Es inmutable: cada cambio de la pantalla produce una foto nueva.
/// </summary>
public sealed record EstadoPermisos(
    IReadOnlyList<GrupoEdicion> Grupos,
    IReadOnlySet<(string Accion, int Grupo)> Permisos,
    IReadOnlySet<(string Sociedad, int Grupo)> Accesos,
    IReadOnlySet<(int Operador, int Grupo)> Miembros)
{
    public GrupoEdicion? Grupo(int id) => Grupos.FirstOrDefault(g => g.Id == id);
    public GrupoEdicion? Administradores => Grupos.FirstOrDefault(g => g.Tecnico);
    private bool Activo(int idGrupo) => Grupo(idGrupo)?.Activo == true;

    /// <summary>Grupos activos del operador.</summary>
    public IReadOnlyList<int> GruposActivos(int idOperador) => Miembros.Where(m => m.Operador == idOperador && Activo(m.Grupo)).Select(m => m.Grupo).ToList();

    /// <summary>Miembro activo del grupo ADMINISTRADORES activo (el operador también tiene que estar activo).</summary>
    public bool EsAdministrador(OperadorEdicion op) => op.Activo && Administradores is { Activo: true } a && Miembros.Contains((op.IdOperador, a.Id));

    /// <summary>
    /// La regla común de <see cref="AutorizadorAccionesAccess"/> sobre esta foto: sin grupos, el respaldo de la acción o cualquier operador
    /// (SEGURIDAD.OPERADORES: solo los administradores); con alguno, los grupos activos que la tienen.
    /// </summary>
    public bool Puede(OperadorEdicion op, string accion)
    {
        if (!op.Activo) return false;
        var filas = Permisos.Where(p => string.Equals(p.Accion, accion, StringComparison.OrdinalIgnoreCase)).ToList();
        if (filas.Count == 0)
        {
            if (Acciones.SoloAdministradores(accion)) return EsAdministrador(op);
            return Acciones.Respaldo(accion) is not { } r || Puede(op, r);
        }
        var grupos = GruposActivos(op.IdOperador);
        return filas.Any(f => grupos.Contains(f.Grupo));
    }

    /// <summary>Política del ámbito de sociedades: sin ninguna asignación, todos entran en todas; con alguna, las de sus grupos activos.</summary>
    public bool Entra(OperadorEdicion op, string sociedad)
    {
        if (!op.Activo) return false;
        if (Accesos.Count == 0) return true;
        var grupos = GruposActivos(op.IdOperador);
        return Accesos.Any(a => string.Equals(a.Sociedad, sociedad, StringComparison.OrdinalIgnoreCase) && grupos.Contains(a.Grupo));
    }

    /// <summary>Quién puede la acción, en palabras («Cualquier operador», «Administradores, Contabilidad», «Como «Liquidar el IVA»: …»).</summary>
    public QuienPuede Quien(string accion)
    {
        var filas = Permisos.Where(p => string.Equals(p.Accion, accion, StringComparison.OrdinalIgnoreCase)).Select(p => p.Grupo).ToList();
        if (filas.Count == 0)
        {
            if (Acciones.SoloAdministradores(accion))
                return new(TipoQuien.Grupos, "Solo Administradores (sin configurar)");
            if (Acciones.Respaldo(accion) is { } r)
            {
                var q = Quien(r);
                return new(q.Tipo, $"Como «{CatalogoAcciones.Nombre(r)}»: {(q.Tipo == TipoQuien.Todos ? "cualquier operador" : q.Texto)}");
            }
            return new(TipoQuien.Todos, "Cualquier operador");
        }
        var activos = Grupos.Where(g => g.Activo && filas.Contains(g.Id)).Select(g => g.Nombre).Order(StringComparer.Create(CultureInfo.GetCultureInfo("es-ES"), true)).ToList();
        return activos.Count > 0 ? new(TipoQuien.Grupos, string.Join(", ", activos)) : new(TipoQuien.Nadie, "Nadie: solo la tienen grupos inactivos");
    }

    /// <summary>Quién entra en la sociedad, en palabras.</summary>
    public QuienPuede QuienEntra(string sociedad)
    {
        if (Accesos.Count == 0) return new(TipoQuien.Todos, "Todos (sin configurar)");
        var grupos = Accesos.Where(a => string.Equals(a.Sociedad, sociedad, StringComparison.OrdinalIgnoreCase)).Select(a => a.Grupo).ToHashSet();
        var activos = Grupos.Where(g => g.Activo && grupos.Contains(g.Id)).Select(g => g.Nombre).Order(StringComparer.Create(CultureInfo.GetCultureInfo("es-ES"), true)).ToList();
        return activos.Count > 0 ? new(TipoQuien.Grupos, string.Join(", ", activos)) : new(TipoQuien.Nadie, "Nadie");
    }
}

public enum TipoQuien { Todos, Grupos, Nadie }

/// <summary>Respuesta a «quién la puede ahora»: el tipo sirve para el color (verde para todos, rojo para nadie).</summary>
public sealed record QuienPuede(TipoQuien Tipo, string Texto);

/// <summary>Lo que cambia para un operador activo al guardar: una acción o una sociedad que gana o pierde.</summary>
public sealed record Consecuencia(string Que, string Antes, string Despues, IReadOnlyList<string> Pierden, IReadOnlyList<string> Ganan);

/// <summary>
/// Reglas de Configuración › Grupos y permisos (seguridad/pantallas/grupos-y-permisos), sin BD: lo que se comprueba antes de guardar,
/// las consecuencias para los operadores activos y la lista de cambios. Las usan la pantalla (en vivo) y el servicio (al grabar, con
/// la BD tal como está en ese momento).
/// </summary>
public static class ReglasGruposPermisos
{
    public const int LargoCodigo = 50;
    public const int LargoNombre = 100;
    public const int LargoDescripcion = 255;
    private static readonly Regex CodigoValido = new("^[A-Z0-9_]+$", RegexOptions.CultureInvariant);

    /// <summary>Código propuesto a partir del nombre: mayúsculas sin acentos, con «_» entre palabras.</summary>
    public static string CodigoDe(string nombre)
    {
        var sinAcentos = new string((nombre ?? "").Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        var codigo = Regex.Replace(sinAcentos.ToUpperInvariant(), "[^A-Z0-9]+", "_").Trim('_');
        return codigo.Length > LargoCodigo ? codigo[..LargoCodigo] : codigo;
    }

    /// <summary>
    /// Errores que impiden guardar <paramref name="nuevo"/> respecto a <paramref name="original"/>: nombres y códigos, el grupo técnico,
    /// y que la seguridad siga gestionable (alguien activo con SEGURIDAD.OPERADORES, el propio actor incluido, y algún administrador activo).
    /// </summary>
    public static IReadOnlyList<Error> Comprobar(EstadoPermisos original, EstadoPermisos nuevo, IReadOnlyList<OperadorEdicion> operadores, int idOperadorActor)
    {
        var errores = new List<Error>();
        var cultura = StringComparer.Create(CultureInfo.GetCultureInfo("es-ES"), true);
        foreach (var g in nuevo.Grupos)
        {
            var nombre = g.Nombre?.Trim() ?? "";
            if (nombre.Length == 0)
                errores.Add(new("Seguridad.GrupoSinNombre", "Hay un grupo sin nombre.", g.Codigo, null, "Escribe su nombre en el campo «Nombre»."));
            else if (nombre.Length > LargoNombre)
                errores.Add(new("Seguridad.GrupoNombreLargo", $"El nombre del grupo «{nombre[..30]}…» es demasiado largo.", g.Codigo, $"Caben {LargoNombre} caracteres.", "Acórtalo."));
            if ((g.Descripcion?.Length ?? 0) > LargoDescripcion)
                errores.Add(new("Seguridad.GrupoDescripcionLarga", $"La descripción del grupo «{nombre}» es demasiado larga.", g.Codigo, $"Caben {LargoDescripcion} caracteres.", "Acórtala."));
            if (g.EsNuevo && (g.Codigo.Length is 0 or > LargoCodigo || !CodigoValido.IsMatch(g.Codigo)))
                errores.Add(new("Seguridad.GrupoCodigoNoValido", $"El código «{g.Codigo}» del grupo «{nombre}» no vale.", g.Codigo,
                    $"Solo admite letras mayúsculas sin acentos, números y «_», hasta {LargoCodigo} caracteres.", $"Usa, por ejemplo, {CodigoDe(nombre)}."));
            var original_ = original.Grupo(g.Id);
            if (original_ is not null && !string.Equals(original_.Codigo, g.Codigo, StringComparison.Ordinal))
                errores.Add(new("Seguridad.GrupoCodigoFijo", $"El código del grupo «{nombre}» no se puede cambiar.", original_.Codigo,
                    "El programa reconoce los grupos por su código.", "Cambia el nombre, que es lo que ven los operadores."));
            if (g.Tecnico && !g.Activo)
                errores.Add(new("Seguridad.AdministradoresInactivo", "El grupo Administradores no se puede desactivar.", g.Codigo,
                    "Es el grupo técnico que gestiona la seguridad cuando nadie más tiene el permiso.", "Déjalo activo; si quieres quitarle permisos, desmarca sus acciones."));
        }
        foreach (var rep in nuevo.Grupos.GroupBy(g => g.Nombre?.Trim() ?? "", cultura).Where(x => x.Key.Length > 0 && x.Count() > 1))
            errores.Add(new("Seguridad.GrupoNombreRepetido", $"Hay {rep.Count()} grupos llamados «{rep.Key}».", null, "Cada grupo necesita un nombre propio para distinguirlo.", "Cambia el nombre de uno de ellos."));
        foreach (var rep in nuevo.Grupos.GroupBy(g => g.Codigo, StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1))
            errores.Add(new("Seguridad.GrupoCodigoRepetido", $"El código {rep.Key} está repetido.", null, "El código identifica el grupo.", $"Ponle otro al grupo nuevo, por ejemplo {rep.Key}_2."));

        var activos = operadores.Where(o => o.Activo).ToList();
        var actor = operadores.FirstOrDefault(o => o.IdOperador == idOperadorActor);
        if (!activos.Any(o => nuevo.Puede(o, Acciones.Operadores)))
            errores.Add(new("Seguridad.SinGestorSeguridad", "Nadie podría gestionar operadores, grupos y permisos.", null,
                "Con estos cambios ningún operador activo tendría «Gestionar operadores, grupos y permisos», y nadie podría volver a esta pantalla.",
                "Da esa acción a Administradores (o a un grupo activo con operadores activos)."));
        else if (actor is not null && original.Puede(actor, Acciones.Operadores) && !nuevo.Puede(actor, Acciones.Operadores))
            errores.Add(new("Seguridad.QuitarsePermisoSeguridad", "Te quitarías a ti mismo el permiso de seguridad.", null,
                $"Con estos cambios tú ({actor.Nombre}) dejarías de poder gestionar operadores, grupos y permisos.",
                "Si es lo que quieres, que lo haga otro operador que tenga el permiso. Si no, da la acción a un grupo tuyo."));
        if (nuevo.Administradores is { } adm && original.Administradores is { } admO)
        {
            if (actor is not null && original.Miembros.Contains((actor.IdOperador, admO.Id)) && !nuevo.Miembros.Contains((actor.IdOperador, adm.Id)))
                errores.Add(new("Seguridad.QuitarseAdministrador", "No puedes quitarte a ti mismo del grupo de administradores.", null,
                    "Perderías el permiso para gestionar operadores.", "Pídeselo a otro administrador."));
            if (activos.Any(original.EsAdministrador) && !activos.Any(nuevo.EsAdministrador))
                errores.Add(new("Seguridad.UltimoAdministrador", "No puedo dejar ProContaVF sin ningún administrador activo.", null,
                    "El grupo Administradores se quedaría sin ningún operador activo.", "Deja en el grupo al menos un operador activo."));
        }
        return errores;
    }

    /// <summary>Lo que cambia para los operadores activos: cada acción y cada sociedad con quién la pierde y quién la gana.</summary>
    public static IReadOnlyList<Consecuencia> Consecuencias(EstadoPermisos original, EstadoPermisos nuevo, IReadOnlyList<OperadorEdicion> operadores, IReadOnlyList<SociedadEdicion> sociedades)
    {
        var activos = operadores.Where(o => o.Activo).ToList();
        var r = new List<Consecuencia>();
        foreach (var a in CatalogoAcciones.Todas)
        {
            var antes = activos.Where(o => original.Puede(o, a.Codigo)).Select(o => o.Nombre).ToList();
            var ahora = activos.Where(o => nuevo.Puede(o, a.Codigo)).Select(o => o.Nombre).ToList();
            var pierden = antes.Except(ahora).ToList();
            var ganan = ahora.Except(antes).ToList();
            if (pierden.Count + ganan.Count > 0) r.Add(new(a.Nombre, original.Quien(a.Codigo).Texto, nuevo.Quien(a.Codigo).Texto, pierden, ganan));
        }
        foreach (var s in sociedades)
        {
            var antes = activos.Where(o => original.Entra(o, s.IdSociedad)).Select(o => o.Nombre).ToList();
            var ahora = activos.Where(o => nuevo.Entra(o, s.IdSociedad)).Select(o => o.Nombre).ToList();
            var pierden = antes.Except(ahora).ToList();
            var ganan = ahora.Except(antes).ToList();
            if (pierden.Count + ganan.Count > 0) r.Add(new($"Entrar en {s.Nombre}", original.QuienEntra(s.IdSociedad).Texto, nuevo.QuienEntra(s.IdSociedad).Texto, pierden, ganan));
        }
        return r;
    }

    /// <summary>Avisos que no impiden guardar: acciones que nadie podrá hacer y operadores sin ninguna sociedad.</summary>
    public static IReadOnlyList<string> Avisos(EstadoPermisos nuevo, IReadOnlyList<OperadorEdicion> operadores, IReadOnlyList<SociedadEdicion> sociedades)
    {
        var r = new List<string>();
        foreach (var a in CatalogoAcciones.Todas.Where(a => nuevo.Quien(a.Codigo).Tipo == TipoQuien.Nadie))
            r.Add($"Nadie podrá «{a.Nombre}»: solo la tienen grupos inactivos.");
        if (sociedades.Count > 0)
            foreach (var o in operadores.Where(o => o.Activo && !sociedades.Any(s => nuevo.Entra(o, s.IdSociedad))))
                r.Add($"{o.Nombre} no podrá entrar en ninguna sociedad.");
        return r;
    }

    /// <summary>Los cambios en frases cortas («grupo nuevo «Consulta»», «3 permisos de acción»…), para el pie y el aviso de cerrar.</summary>
    public static IReadOnlyList<string> Cambios(EstadoPermisos original, EstadoPermisos nuevo)
    {
        var r = new List<string>();
        foreach (var g in nuevo.Grupos)
        {
            var o = original.Grupo(g.Id);
            if (o is null) { r.Add($"grupo nuevo «{g.Nombre}»"); continue; }
            if (o.Nombre != g.Nombre || (o.Descripcion ?? "") != (g.Descripcion ?? "")) r.Add($"datos de «{g.Nombre}»");
            if (o.Activo != g.Activo) r.Add($"{(g.Activo ? "activar" : "desactivar")} «{g.Nombre}»");
        }
        static int Dif<T>(IReadOnlySet<T> a, IReadOnlySet<T> b) => a.Count(x => !b.Contains(x)) + b.Count(x => !a.Contains(x));
        var p = Dif(original.Permisos, nuevo.Permisos);
        var s = Dif(original.Accesos, nuevo.Accesos);
        var m = Dif(original.Miembros, nuevo.Miembros);
        if (p > 0) r.Add(p == 1 ? "1 permiso de acción" : $"{p} permisos de acción");
        if (s > 0) r.Add(s == 1 ? "1 acceso a sociedades" : $"{s} accesos a sociedades");
        if (m > 0) r.Add(m == 1 ? "1 cambio de miembros" : $"{m} cambios de miembros");
        return r;
    }

    /// <summary>El grupo tiene cambios sin guardar (sus datos o cualquiera de sus asignaciones).</summary>
    public static bool GrupoCambiado(EstadoPermisos original, EstadoPermisos nuevo, int idGrupo)
    {
        var o = original.Grupo(idGrupo);
        var g = nuevo.Grupo(idGrupo);
        if (o is null || g is null) return o != g;
        if (o.Nombre != g.Nombre || (o.Descripcion ?? "") != (g.Descripcion ?? "") || o.Activo != g.Activo) return true;
        return !original.Permisos.Where(x => x.Grupo == idGrupo).ToHashSet().SetEquals(nuevo.Permisos.Where(x => x.Grupo == idGrupo))
            || !original.Accesos.Where(x => x.Grupo == idGrupo).ToHashSet().SetEquals(nuevo.Accesos.Where(x => x.Grupo == idGrupo))
            || !original.Miembros.Where(x => x.Grupo == idGrupo).ToHashSet().SetEquals(nuevo.Miembros.Where(x => x.Grupo == idGrupo));
    }
}

/// <summary>Lo que la pantalla Grupos y permisos lee de la BD.</summary>
public sealed record DatosGruposPermisos(EstadoPermisos Estado, IReadOnlyList<OperadorEdicion> Operadores, IReadOnlyList<SociedadEdicion> Sociedades);

/// <summary>
/// Configuración › Grupos y permisos (seguridad/pantallas/grupos-y-permisos): lee los grupos con sus acciones, sociedades y miembros, y
/// guarda los cambios de la pantalla en una transacción. Solo quien puede gestionar operadores (SEGURIDAD.OPERADORES). Guarda la diferencia
/// entre lo que la pantalla leyó y lo que deja, sobre la BD tal como está al guardar, y vuelve a comprobar las reglas con ese resultado.
/// </summary>
public sealed class ServicioGruposPermisos(IBaseDatos bd, IReloj? reloj = null)
{
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    public Task<bool> PuedeGestionarAsync(int idOperador) => bd.EjecutarAsync(s => ServicioOperadores.PuedeGestionarAsync(s, idOperador));

    public Task<DatosGruposPermisos> LeerAsync() => bd.EjecutarAsync(LeerAsync);

    private static async Task<DatosGruposPermisos> LeerAsync(ISesionDatos s)
    {
        var cultura = StringComparer.Create(CultureInfo.GetCultureInfo("es-ES"), true);
        var estado = await EstadoAsync(s);
        var terceros = (await s.ConsultarAsync("SELECT t.IdTercero, t.Nombre FROM Terceros AS t INNER JOIN OperadoresSeguridad AS o ON t.IdTercero = o.IdTercero",
            f => (Id: f.Entero("IdTercero"), Nombre: f.Texto("Nombre") ?? ""))).ToDictionary(x => x.Id, x => x.Nombre);
        var operadores = (await ServicioOperadores.TodosAsync(s))
            .Select(o => new OperadorEdicion(o.IdOperador, o.Nombre, o.IdTercero, terceros.GetValueOrDefault(o.IdTercero, ""), o.Activo))
            .OrderBy(o => o.Nombre, cultura).ToList();
        var sociedades = await s.ConsultarAsync("SELECT IdSociedad, Nombre, CIF FROM Sociedades ORDER BY Nombre",
            f => new SociedadEdicion(f.Texto("IdSociedad") ?? "", f.Texto("Nombre") ?? "", f.Texto("CIF") ?? ""));
        return new DatosGruposPermisos(estado, operadores, sociedades);
    }

    private static async Task<EstadoPermisos> EstadoAsync(ISesionDatos s)
    {
        var cultura = StringComparer.Create(CultureInfo.GetCultureInfo("es-ES"), true);
        var grupos = (await s.ConsultarAsync("SELECT IdGrupoOperadores, Codigo, Nombre, Descripcion, Activo FROM GruposOperadores",
                f => new GrupoEdicion(f.Entero("IdGrupoOperadores"), f.Texto("Codigo") ?? "", f.Texto("Nombre") ?? f.Texto("Codigo") ?? "", f.Texto("Descripcion"), f.Logico("Activo"))))
            .OrderByDescending(g => g.Tecnico).ThenBy(g => g.Nombre, cultura).ToList();
        var permisos = (await s.ConsultarAsync("SELECT CodigoAccion, IdGrupoOperadores FROM PermisosAccionesGrupo",
            f => ((f.Texto("CodigoAccion") ?? "").Trim().ToUpperInvariant(), f.Entero("IdGrupoOperadores")))).ToHashSet();
        var accesos = (await s.ConsultarAsync("SELECT IdSociedad, IdGrupoOperadores FROM AccesoSociedadesGrupo",
            f => ((f.Texto("IdSociedad") ?? "").Trim(), f.Entero("IdGrupoOperadores")))).ToHashSet();
        var miembros = (await s.ConsultarAsync("SELECT IdOperador, IdGrupoOperadores FROM OperadoresGrupos",
            f => (f.Entero("IdOperador"), f.Entero("IdGrupoOperadores")))).ToHashSet();
        return new EstadoPermisos(grupos, permisos, accesos, miembros);
    }

    /// <summary>
    /// Guarda los cambios de <paramref name="original"/> (lo que leyó la pantalla) a <paramref name="nuevo"/>. Los grupos nuevos llevan Id negativo.
    /// Devuelve los errores de <see cref="ReglasGruposPermisos.Comprobar"/> si el resultado no se puede guardar; no graba nada en ese caso.
    /// </summary>
    public Task<Resultado> GuardarAsync(EstadoPermisos original, EstadoPermisos nuevo, int idOperadorActor, Actor actor) =>
        bd.EnTransaccionAsync(async s =>
        {
            if (!await ServicioOperadores.PuedeGestionarAsync(s, idOperadorActor))
                return Resultado.Fallo(new Error("Seguridad.SinPermisoOperadores", "No tienes permiso para gestionar grupos y permisos.", null,
                    "Esta pantalla es de quien tiene «Gestionar operadores, grupos y permisos» (SEGURIDAD.OPERADORES).", "Pídeselo a un administrador."));
            var datos = await LeerAsync(s);
            var actual = datos.Estado;

            // Aplica la diferencia de la pantalla sobre lo que hay ahora en la BD.
            var grupos = actual.Grupos.ToList();
            foreach (var g in nuevo.Grupos)
            {
                var o = original.Grupo(g.Id);
                var i = grupos.FindIndex(x => x.Id == g.Id);
                if (g.EsNuevo) grupos.Add(g with { Nombre = g.Nombre.Trim(), Descripcion = Vacio(g.Descripcion) });
                else if (i < 0)
                    return Resultado.Fallo(new Error("Seguridad.GrupoInexistente", $"El grupo «{g.Nombre}» ya no existe.", g.Codigo,
                        "Lo ha borrado alguien mientras lo editabas.", "Cierra la pestaña y vuelve a abrirla."));
                else if (o is not null && o != g)
                    grupos[i] = grupos[i] with { Nombre = g.Nombre.Trim(), Descripcion = Vacio(g.Descripcion), Activo = g.Activo, Codigo = g.Codigo };
            }
            static HashSet<T> Aplicar<T>(IReadOnlySet<T> actual, IReadOnlySet<T> antes, IReadOnlySet<T> despues)
            {
                var r = actual.ToHashSet();
                r.ExceptWith(antes.Where(x => !despues.Contains(x)));
                r.UnionWith(despues.Where(x => !antes.Contains(x)));
                return r;
            }
            var resultado = new EstadoPermisos(grupos, Aplicar(actual.Permisos, original.Permisos, nuevo.Permisos),
                Aplicar(actual.Accesos, original.Accesos, nuevo.Accesos), Aplicar(actual.Miembros, original.Miembros, nuevo.Miembros));

            var ids = resultado.Grupos.Select(g => g.Id).ToHashSet();
            var operadores = datos.Operadores.Select(o => o.IdOperador).ToHashSet();
            var sociedades = datos.Sociedades.Select(x => x.IdSociedad).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (resultado.Permisos.Any(p => !ids.Contains(p.Grupo)) || resultado.Accesos.Any(a => !ids.Contains(a.Grupo) || !sociedades.Contains(a.Sociedad))
                || resultado.Miembros.Any(m => !ids.Contains(m.Grupo) || !operadores.Contains(m.Operador)))
                return Resultado.Fallo(new Error("Seguridad.AsignacionHuerfana", "Algún grupo, sociedad u operador de los cambios ya no existe.", null,
                    "Alguien lo ha cambiado mientras editabas.", "Cierra la pestaña y vuelve a abrirla para ver los datos de ahora."));

            var errores = ReglasGruposPermisos.Comprobar(actual, resultado, datos.Operadores, idOperadorActor);
            if (errores.Count > 0) return Resultado.Fallo(errores);

            // Grabación: grupos nuevos (y su Id real), grupos cambiados y diferencias de las tres tablas.
            var mapa = new Dictionary<int, int>();
            foreach (var g in resultado.Grupos.Where(g => g.EsNuevo))
            {
                await s.EjecutarAsync("INSERT INTO GruposOperadores (Codigo, Nombre, Descripcion, Activo) VALUES (?, ?, ?, ?)",
                    g.Codigo, g.Nombre, (object?)g.Descripcion ?? DBNull.Value, g.Activo);
                mapa[g.Id] = await s.UltimoIdAsync();
                await AuditoriaSeguridad.RegistrarAsync(s, _reloj, "GRUPO_ALTA", null, actor.Nombre, "CORRECTO", $"{g.Codigo} ({g.Nombre})");
            }
            foreach (var g in resultado.Grupos.Where(g => !g.EsNuevo))
            {
                var a = actual.Grupo(g.Id)!;
                if (a == g) continue;
                await s.EjecutarAsync("UPDATE GruposOperadores SET Nombre = ?, Descripcion = ?, Activo = ? WHERE IdGrupoOperadores = ?",
                    g.Nombre, (object?)g.Descripcion ?? DBNull.Value, g.Activo, g.Id);
                var evento = a.Activo == g.Activo ? "GRUPO_CAMBIADO" : g.Activo ? "GRUPO_ACTIVADO" : "GRUPO_DESACTIVADO";
                await AuditoriaSeguridad.RegistrarAsync(s, _reloj, evento, null, actor.Nombre, "CORRECTO", $"{g.Codigo}: {a.Nombre} → {g.Nombre}");
            }
            int Id(int g) => mapa.GetValueOrDefault(g, g);

            var detalle = new List<string>();
            foreach (var p in actual.Permisos.Where(p => !resultado.Permisos.Contains(p)))
            {
                await s.EjecutarAsync("DELETE FROM PermisosAccionesGrupo WHERE CodigoAccion = ? AND IdGrupoOperadores = ?", p.Accion, p.Grupo);
                detalle.Add($"-{p.Accion}@{p.Grupo}");
            }
            foreach (var p in resultado.Permisos.Where(p => !actual.Permisos.Contains(p)))
            {
                await s.EjecutarAsync("INSERT INTO PermisosAccionesGrupo (CodigoAccion, IdGrupoOperadores) VALUES (?, ?)", p.Accion, Id(p.Grupo));
                detalle.Add($"+{p.Accion}@{Id(p.Grupo)}");
            }
            foreach (var a in actual.Accesos.Where(a => !resultado.Accesos.Contains(a)))
            {
                await s.EjecutarAsync("DELETE FROM AccesoSociedadesGrupo WHERE IdSociedad = ? AND IdGrupoOperadores = ?", a.Sociedad, a.Grupo);
                detalle.Add($"-{a.Sociedad}@{a.Grupo}");
            }
            foreach (var a in resultado.Accesos.Where(a => !actual.Accesos.Contains(a)))
            {
                await s.EjecutarAsync("INSERT INTO AccesoSociedadesGrupo (IdGrupoOperadores, IdSociedad) VALUES (?, ?)", Id(a.Grupo), a.Sociedad);
                detalle.Add($"+{a.Sociedad}@{Id(a.Grupo)}");
            }
            foreach (var m in actual.Miembros.Where(m => !resultado.Miembros.Contains(m)))
            {
                await s.EjecutarAsync("DELETE FROM OperadoresGrupos WHERE IdOperador = ? AND IdGrupoOperadores = ?", m.Operador, m.Grupo);
                detalle.Add($"-op{m.Operador}@{m.Grupo}");
            }
            foreach (var m in resultado.Miembros.Where(m => !actual.Miembros.Contains(m)))
            {
                await s.EjecutarAsync("INSERT INTO OperadoresGrupos (IdOperador, IdGrupoOperadores) VALUES (?, ?)", m.Operador, Id(m.Grupo));
                detalle.Add($"+op{m.Operador}@{Id(m.Grupo)}");
            }
            // La auditoría guarda hasta 255 caracteres por evento: los cambios se reparten en varios eventos si hace falta.
            foreach (var trozo in Trozos(detalle, 250))
                await AuditoriaSeguridad.RegistrarAsync(s, _reloj, "PERMISOS_GRUPOS", null, actor.Nombre, "CORRECTO", trozo);
            return Resultado.Correcto();
        });

    private static string? Vacio(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();

    private static IEnumerable<string> Trozos(IEnumerable<string> partes, int largo)
    {
        var actual = "";
        foreach (var p in partes)
        {
            if (actual.Length > 0 && actual.Length + 1 + p.Length > largo) { yield return actual; actual = ""; }
            actual = actual.Length == 0 ? p : $"{actual} {p}";
        }
        if (actual.Length > 0) yield return actual;
    }
}
