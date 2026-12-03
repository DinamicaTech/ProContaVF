using ProConta.Nucleo.Seguridad;
using System.Globalization;
using ProConta.Compras.Facturas;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Compras.Integraciones;
using ProConta.Compras.Reconocimiento;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Mantenimiento;

/// <summary>Mantenimientos de compras para la pantalla genérica (plataforma/mantenimiento).</summary>
public static class ProveedoresCompras
{
    public static IReadOnlyList<IProveedorMantenimiento> Todos(IBaseDatos bd) =>
        [new ProveedorTextosClaveCompra(new CatalogoTextosClaveCompra(bd)), new ProveedorReconocimientoCompra(bd), new ProveedorConexionAws(bd),
         new ProveedorActividades(bd), new ProveedorCambiosDeduccion(bd), new ProveedorActividadCentros(bd)];
}

/// <summary>
/// Actividades a efectos de IVA de la empresa (Actividades, contabilidad/procesos 2026-11-08; en el ERP, CategoriasIVA): si
/// su IVA soportado es deducible y la serie de cuentas 472 a la que va. La tabla es de contabilidad; el mantenimiento se
/// publica aquí porque compras es quien la usa al exportar.
/// </summary>
public sealed class ProveedorActividades : ProveedorTablaAccess
{
    public ProveedorActividades(IBaseDatos bd) : base(bd, "actividades", "Actividades (IVA)", "Catálogos",
        "Actividades de la empresa a efectos de IVA: si su IVA soportado es deducible y a qué serie de la 472 va. Cada centro de coste puede tener la suya.",
        AmbitoMantenimiento.Sociedad, "actividad", "Actividades", "IdActividad", ClaveNueva.Autonumerica,
        [
            new("Codigo", "Código", TipoCampo.Codigo) { Ayuda = "Código corto de la actividad (por ejemplo ALQTUR), el que se ve en las listas y en los centros de coste.", Obligatorio = true, Longitud = 10, Ancho = "s" },
            new("Nombre", "Nombre") { Obligatorio = true, Longitud = 100, Ancho = "l", Ayuda = "Por ejemplo «Alquileres turísticos»." },
            new("Deducible", "IVA soportado deducible", TipoCampo.Lista) { Obligatorio = true, Ancho = "m", Sinonimos = ["deducible", "prorrata", "exento"],
                Opciones = [new OpcionCampo((byte)2, "100 % deducible"), new OpcionCampo((byte)1, "Por prorrata"), new OpcionCampo((byte)0, "No deducible")],
                Ayuda = "No deducible: el IVA de sus compras va al gasto. Por prorrata: por ahora se deduce entero en la 472 de la actividad; la regularización (4729) se hará al cierre. " +
                    "Si la deducción cambia desde una fecha, aquí va la de antes del cambio y el cambio se da de alta en Contabilidad e IVA › Actividades (IVA), en la tabla «Cambios de deducción» de su ficha." },
            new("SerieCuentaIva", "Serie de la 472", TipoCampo.Codigo) { Longitud = 4, Ancho = "xs", Sinonimos = ["472", "4725", "4726", "4727", "4728"],
                Ayuda = "Cuatro cifras, por ejemplo 4728. El IVA va a la serie con la terminación de la cuenta general (4720021 → 4728021; intracomunitario x121 y x221, inversión del sujeto pasivo x321, importación x421). Su IVA repercutido va a la 477 con el 2 cambiado por el 7 (4728 → 4778). Vacía: las cuentas generales del ejercicio." },
            new("Activa", "Activa", TipoCampo.Logico) { Ayuda = "Una actividad inactiva no se aplica: sus centros usan las cuentas generales." },
            new("BonificacionIS", "Bonificación IS por alquiler de viviendas", TipoCampo.Logico) { Sinonimos = ["sociedades", "bonificacion", "viviendas"],
                Ayuda = "Sus rentas tienen la bonificación del Impuesto sobre Sociedades por alquiler de viviendas: sus ingresos − los gastos de sus centros − los gastos generales imputados proponen la bonificación " +
                    "en Contabilidad › Impuesto sobre Sociedades. El porcentaje va en Parámetros y tablas › Ejercicios. Normalmente, solo el alquiler de viviendas (no el turístico)." },
            new("Clave390", "Clave de actividad (390)", TipoCampo.Codigo) { Longitud = 3, Ancho = "xs", Sinonimos = ["390", "clave", "a01", "a03", "estadisticos"],
                Ayuda = "Clave de la actividad en los datos estadísticos del 390: A01 empresarial (por ejemplo, alquileres), A03 profesional, A04 agrícola… Vacía: la actividad no va al 390." },
            new("EpigrafeIae", "Epígrafe del IAE (390)", TipoCampo.Codigo) { Longitud = 10, Ancho = "xs", Sinonimos = ["iae", "epigrafe", "390"],
                Ayuda = "Epígrafe del IAE de la actividad para el 390, por ejemplo 8612 (alquiler de locales) o 845. Las actividades con la misma clave y epígrafe van una sola vez." },
            new("Cnae", "CNAE (390)", TipoCampo.Codigo) { Longitud = 4, Ancho = "xs", Sinonimos = ["cnae", "390", "prorrata"],
                Ayuda = "CNAE de la actividad (cuatro cifras). El 390 lo usa en la prorrata. Vacío: el de la empresa (Empresas › CNAE)." },
            new("Orden390", "Orden en el 390", TipoCampo.Entero) { Ancho = "xs", Minimo = 1, Maximo = 99, Sinonimos = ["390", "principal"],
                Ayuda = "Orden de la actividad en la página 1 del 390: la de menor orden es la principal (el 390 admite seis)." },
            new(CampoCalendario, "Deducción por fechas", TipoCampo.TextoLargo) { SoloLectura = true, Ancho = "f",
                Ayuda = "La deducción que se aplica según la fecha de la factura: la de arriba hasta el primer cambio y, desde cada cambio, la suya. Los cambios se dan de alta en Contabilidad e IVA › Actividades (IVA), en la tabla «Cambios de deducción» de su ficha." },
            new(CampoSubcuentas, "Subcuentas de IVA en este ejercicio", TipoCampo.TextoLargo) { SoloLectura = true, Ancho = "f",
                Ayuda = "Las subcuentas del ejercicio de trabajo de la serie (472…) y de su 477 (el 2 cambiado por el 7): las que ya había y las que se crean al contabilizar." },
        ],
        [new("Codigo", "Código", 70), new("Nombre", "Nombre"), new("SerieCuentaIva", "Serie", 60), new("Activa", "Activa", 60)])
    {
        _bd = bd;
        ColumnaAmbito = "IdSociedad";
        Orden = "Codigo";
        Usos = [new UsoRegistro("CentrosCoste", "IdActividad", "centros de coste")];
        Alias = ["actividad", "categoria de iva", "prorrata", "deducible", "472"];
        Titular = r => r.EsNuevo ? "Nueva actividad" : $"{r.Texto("Codigo")} · {r.Texto("Nombre")}";
        Reglas = r => r.Texto("SerieCuentaIva") is { } serie && (serie.Length != 4 || !serie.StartsWith("472", StringComparison.Ordinal) || !serie.All(char.IsAsciiDigit))
            ? [new ErrorCampo("SerieCuentaIva", "La serie son cuatro cifras que empiezan por 472, por ejemplo 4728.")] : [];
        AntesDeGuardar = async (s, r, c) =>
        {
            var repetidas = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Actividades WHERE IdSociedad = ? AND Codigo = ? AND IdActividad <> ?",
                c.Trabajo.IdSociedad, r.Texto("Codigo") ?? "", r.Clave is null ? -1 : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
            return repetidas > 0 ? new Error("Actividades.Repetida", $"Ya hay una actividad con el código {r.Texto("Codigo")}.", null, null, "Usa otro código.") : null;
        };
    }

    private const string CampoSubcuentas = "Subcuentas";
    private const string CampoCalendario = "Calendario";

    private readonly IBaseDatos _bd;

    /// <summary>Lista las actividades con las subcuentas de su serie en el ejercicio de trabajo (propietario 2026-11-08 09:34).</summary>
    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) => _bd.EjecutarAsync(async s =>
    {
        var filas = await s.ConsultarAsync(
            "SELECT IdActividad, Codigo, Nombre, Deducible, SerieCuentaIva, Activa FROM Actividades WHERE IdSociedad = ? ORDER BY Codigo",
            f => new RegistroMantenimiento(f.Entero("IdActividad"), new Dictionary<string, object?>
            {
                ["Codigo"] = f.Texto("Codigo")?.Trim(), ["Nombre"] = f.Texto("Nombre")?.Trim(),
                ["Deducible"] = f.EsNulo("Deducible") ? null : Convert.ToByte(f.Valor("Deducible"), CultureInfo.InvariantCulture),
                ["SerieCuentaIva"] = f.Texto("SerieCuentaIva")?.Trim(), ["Activa"] = f.Logico("Activa"),
            }), c.Trabajo.IdSociedad);
        var cambios = await LectorActividadesIva.CambiosAsync(s, c.Trabajo.IdSociedad);
        foreach (var r in filas)
        {
            r[CampoCalendario] = LectorActividadesIva.Calendario(r["Deducible"] is byte d ? d : (byte)2,
                cambios.GetValueOrDefault(Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture)) ?? []);
            if (r.Texto("SerieCuentaIva") is not { Length: 4 } serie)
            {
                r[CampoSubcuentas] = "Sin serie: usa las cuentas de IVA generales del ejercicio.";
                continue;
            }
            // La 477 de la actividad es su serie con el 2 cambiado por el 7 (4728 → 4778).
            var repercutido = "477" + serie[3];
            var cuentas = await s.ConsultarAsync(
                "SELECT Codigo, Nombre FROM CuentasContables WHERE IdSociedadEjercicio = ? AND (Codigo LIKE ? OR Codigo LIKE ?) AND Codigo <> ? AND Codigo <> ? ORDER BY Codigo",
                f => $"{f.Texto("Codigo")?.Trim()}  {f.Texto("Nombre")?.Trim()}", c.Trabajo.IdSociedadEjercicio, serie + "%", repercutido + "%", serie, repercutido);
            r[CampoSubcuentas] = cuentas.Count == 0 ? $"Aún no hay subcuentas {serie} ni {repercutido} en este ejercicio: se crean al contabilizar." : string.Join(Environment.NewLine, cuentas);
        }
        return (IReadOnlyList<RegistroMantenimiento>)filas;
    });

    public override async Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento contexto)
    {
        var r = await base.NuevoAsync(contexto);
        r["Deducible"] = (byte)2;
        r["Activa"] = true;
        return r;
    }
}

/// <summary>
/// Cambios de deducción de las actividades desde una fecha (ActividadesDeduccion, contabilidad/procesos/cambio-deduccion-actividad
/// 2026-11-15): desde FechaDesde la actividad deduce como dice el cambio; cada factura se clasifica por su fecha. Caso que lo
/// origina: el alquiler turístico, 100 % deducible desde el 1/12/2026.
/// </summary>
public sealed class ProveedorCambiosDeduccion(IBaseDatos bd) : ProveedorBase
{
    private IReadOnlyList<OpcionCampo> _actividades = [];

    public override string Clave => "cambiosdeduccion";
    public override string Titulo => "Cambios de deducción de las actividades";
    public override string Categoria => "Catálogos";
    public override string Finalidad => "Desde qué fecha cambia la deducción del IVA soportado de una actividad. Cada factura se clasifica con la deducción vigente en su fecha.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override string NombreRegistro => "cambio de deducción";
    public override IReadOnlyList<string> Sinonimos => ["deducible", "deducción", "prorrata", "actividad", "fecha de corte", "turístico", "10 %"];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("IdActividad", "Actividad", TipoCampo.Lista) { Obligatorio = true, Opciones = _actividades, Ancho = "l",
            Ayuda = "La actividad de IVA que cambia. Antes de su primer cambio vale la deducción de su ficha (Contabilidad e IVA › Actividades (IVA))." },
        new("FechaDesde", "Desde", TipoCampo.Fecha) { Obligatorio = true, Ancho = "s",
            Ayuda = "Primer día de la deducción nueva. Las facturas con fecha igual o posterior usan esta deducción, aunque se contabilicen en otra fecha." },
        new("Deducible", "Deducción desde esa fecha", TipoCampo.Lista) { Obligatorio = true, Ancho = "m", Sinonimos = ["deducible", "prorrata", "exento"],
            Opciones = [new OpcionCampo((byte)2, "100 % deducible"), new OpcionCampo((byte)1, "Por prorrata"), new OpcionCampo((byte)0, "No deducible")],
            Ayuda = "Cómo deduce la actividad desde esa fecha. Las facturas de compra ya contabilizadas no cambian: si alguna es de esa fecha o posterior, descontabilízala y vuelve a contabilizarla." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("Actividad", "Actividad"), new("Desde", "Desde", 90), new("Deduccion", "Deducción", 130)];

    public override string TituloRegistro(RegistroMantenimiento r) => r.EsNuevo ? "Nuevo cambio de deducción" : $"{r.Texto("Actividad")} · desde el {r.Texto("Desde")}";

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        var (actividades, filas) = await bd.EjecutarAsync(async s =>
        {
            var a = await s.ConsultarAsync("SELECT IdActividad, Codigo, Nombre, Activa FROM Actividades WHERE IdSociedad = ? ORDER BY Codigo",
                f => (Id: f.Entero("IdActividad"), Texto: $"{f.Texto("Codigo")?.Trim()} · {f.Texto("Nombre")?.Trim()}{(f.Logico("Activa") ? "" : " (inactiva)")}"),
                c.Trabajo.IdSociedad);
            var d = await s.ConsultarAsync(
                "SELECT d.IdActividadDeduccion, d.IdActividad, d.FechaDesde, d.Deducible FROM ActividadesDeduccion AS d INNER JOIN Actividades AS a ON d.IdActividad = a.IdActividad " +
                "WHERE a.IdSociedad = ? ORDER BY a.Codigo, d.FechaDesde",
                f => (Id: f.Entero("IdActividadDeduccion"), Actividad: f.Entero("IdActividad"), Desde: f.Fecha("FechaDesde").Date,
                    Deducible: Convert.ToByte(f.Valor("Deducible"), CultureInfo.InvariantCulture)), c.Trabajo.IdSociedad);
            return (a, d);
        });
        _actividades = [.. actividades.Select(x => new OpcionCampo(x.Id, x.Texto))];
        var textos = actividades.ToDictionary(x => x.Id, x => x.Texto);
        return [.. filas.Select(f => new RegistroMantenimiento(f.Id, new Dictionary<string, object?>
        {
            ["IdActividad"] = f.Actividad, ["FechaDesde"] = f.Desde, ["Deducible"] = f.Deducible,
            ["Actividad"] = textos.GetValueOrDefault(f.Actividad, ""), ["Desde"] = f.Desde.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            ["Deduccion"] = LectorActividadesIva.TextoDeducible(f.Deducible),
        }))];
    }

    public override async Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento contexto)
    {
        if (_actividades.Count == 0) await ListarAsync(contexto);
        var r = await base.NuevoAsync(contexto);
        r["Deducible"] = (byte)2;
        return r;
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        if (r.Entero("IdActividad") is not int actividad || r["FechaDesde"] is not DateTime desde || r["Deducible"] is null)
            return Resultado<RegistroMantenimiento>.Fallo(new Error("CambiosDeduccion.Incompleto", "Falta la actividad, la fecha o la deducción.", null, null, "Complétalas y vuelve a guardar."));
        var deducible = Convert.ToByte(r["Deducible"], CultureInfo.InvariantCulture);
        int? id = r.EsNuevo ? null : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture);
        try
        {
            var guardado = await bd.EnTransaccionAsync(async s =>
            {
                var deLaSociedad = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Actividades WHERE IdActividad = ? AND IdSociedad = ?", actividad, c.Trabajo.IdSociedad), CultureInfo.InvariantCulture);
                if (deLaSociedad == 0)
                    throw new ExcepcionDatos(new Error("CambiosDeduccion.SinActividad", "La actividad ya no existe en esta empresa.", null, null, "Actualiza la lista y elige otra."));
                var repetidos = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ActividadesDeduccion WHERE IdActividad = ? AND FechaDesde = ? AND IdActividadDeduccion <> ?",
                    actividad, desde.Date, id ?? -1), CultureInfo.InvariantCulture);
                if (repetidos > 0)
                    throw new ExcepcionDatos(new Error("CambiosDeduccion.Repetido", $"Esa actividad ya tiene un cambio de deducción desde el {desde:dd/MM/yyyy}.", "FechaDesde", null,
                        "Abre ese cambio y modifícalo, o usa otra fecha."));
                if (id is int existente)
                {
                    var n = await s.EjecutarAsync("UPDATE ActividadesDeduccion SET IdActividad = ?, FechaDesde = ?, Deducible = ? WHERE IdActividadDeduccion = ?", actividad, desde.Date, deducible, existente);
                    if (n == 0) throw new ExcepcionDatos(new Error("CambiosDeduccion.NoExiste", "El cambio de deducción ya no existe: otro operador lo ha borrado.", null, null, "Actualiza la lista."));
                    return existente;
                }
                await s.EjecutarAsync("INSERT INTO ActividadesDeduccion (IdActividad, FechaDesde, Deducible) VALUES (?, ?, ?)", actividad, desde.Date, deducible);
                return Convert.ToInt32(await s.UltimoIdAsync(), CultureInfo.InvariantCulture);
            });
            var registro = (await ListarAsync(c)).First(x => Convert.ToInt32(x.Clave, CultureInfo.InvariantCulture) == guardado);
            return Resultado<RegistroMantenimiento>.Correcto(registro);
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<RegistroMantenimiento>.Fallo(ex.Error);
        }
    }

    public override async Task<Resultado> EliminarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var id = Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture);
        var borrados = await bd.EjecutarAsync(async s =>
        {
            var deLaSociedad = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ActividadesDeduccion AS d INNER JOIN Actividades AS a ON d.IdActividad = a.IdActividad " +
                "WHERE d.IdActividadDeduccion = ? AND a.IdSociedad = ?", id, c.Trabajo.IdSociedad), CultureInfo.InvariantCulture);
            return deLaSociedad == 0 ? 0 : await s.EjecutarAsync("DELETE FROM ActividadesDeduccion WHERE IdActividadDeduccion = ?", id);
        });
        return borrados > 0 ? Resultado.Correcto()
            : Resultado.Fallo(new Error("CambiosDeduccion.NoExiste", "El cambio de deducción ya no existe en esta empresa: otro operador lo ha borrado.", null, null, "Actualiza la lista."));
    }
}

/// <summary>
/// Actividad de cada centro de coste de la empresa (CentrosCoste.IdActividad, contabilidad/procesos 2026-11-08): la heredan
/// los centros que cuelgan de él y no tienen otra. No da de alta ni borra centros: solo asigna la actividad.
/// </summary>
public sealed class ProveedorActividadCentros(IBaseDatos bd) : ProveedorBase
{
    private IReadOnlyList<OpcionCampo> _actividades = [];

    public override string Clave => "actividadcentros";
    public override string Titulo => "Actividad de los centros de coste";
    public override string Categoria => "Catálogos";
    public override string Finalidad => "Qué actividad (a efectos de IVA) tiene cada centro de coste. Los centros sin actividad propia usan la del centro del que cuelgan.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "centro de coste";
    public override IReadOnlyList<string> Sinonimos => ["centro de coste", "departamento", "actividad", "472", "prorrata"];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Ruta", "Centro de coste", TipoCampo.Codigo) { Ayuda = "Código completo del centro de coste, con los de los que cuelga. Los centros se crean en Contabilidad.", SoloLectura = true, Ancho = "m" },
        new("Nombre", "Nombre") { Ayuda = "Nombre del centro de coste. Se cambia en Contabilidad.", SoloLectura = true, Ancho = "l" },
        new("IdActividad", "Actividad", TipoCampo.Referencia) { Referencia = "actividades", Opciones = _actividades, Ancho = "l",
            Ayuda = "Vacía: la del centro del que cuelga (o, si ninguno la tiene, las cuentas de IVA generales del ejercicio)." },
        new("Aplica", "Actividad que se aplica") { Ayuda = "La actividad que se usa de verdad: la propia o, si no tiene, la heredada del centro del que cuelga. Se calcula sola.", SoloLectura = true, Ancho = "l" },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("Ruta", "Centro", 110), new("Nombre", "Nombre"), new("Aplica", "Actividad que se aplica")];

    public override string TituloRegistro(RegistroMantenimiento r) => $"{r.Texto("Ruta")} · {r.Texto("Nombre")}";

    private sealed record Fila(int Id, int? Padre, string Ruta, string Nombre, int? IdActividad);

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        var (actividades, centros) = await bd.EjecutarAsync(async s =>
        {
            var a = await s.ConsultarAsync("SELECT IdActividad, Codigo, Nombre, Activa FROM Actividades WHERE IdSociedad = ? ORDER BY Codigo",
                f => (Id: f.Entero("IdActividad"), Texto: $"{f.Texto("Codigo")?.Trim()} · {f.Texto("Nombre")?.Trim()}{(f.Logico("Activa") ? "" : " (inactiva)")}"),
                c.Trabajo.IdSociedad);
            var cc = await s.ConsultarAsync("SELECT IdCentroCoste, IdCentroCostePadre, RutaJerarquica, Nombre, IdActividad FROM CentrosCoste WHERE IdSociedad = ? ORDER BY RutaOrden",
                f => new Fila(f.Entero("IdCentroCoste"), f.EnteroNulo("IdCentroCostePadre"), f.Texto("RutaJerarquica") ?? "", f.Texto("Nombre") ?? "", f.EnteroNulo("IdActividad")),
                c.Trabajo.IdSociedad);
            return (a, cc);
        });
        _actividades = [new OpcionCampo(null, "La del centro del que cuelga"), .. actividades.Select(x => new OpcionCampo(x.Id, x.Texto))];
        var textos = actividades.ToDictionary(x => x.Id, x => x.Texto);
        var porId = centros.ToDictionary(x => x.Id);
        string Aplica(Fila f)
        {
            for (var (actual, nivel) = (f, 0); nivel < 20; nivel++)
            {
                if (actual.IdActividad is int id && textos.TryGetValue(id, out var t))
                    return ReferenceEquals(actual, f) ? t : $"{t} (de {actual.Ruta})";
                if (actual.Padre is not int p || !porId.TryGetValue(p, out var padre)) break;
                actual = padre;
            }
            return "Sin actividad: cuentas generales";
        }
        return [.. centros.Select(f => new RegistroMantenimiento(f.Id, new Dictionary<string, object?>
        {
            ["Ruta"] = f.Ruta, ["Nombre"] = f.Nombre, ["IdActividad"] = f.IdActividad, ["Aplica"] = Aplica(f),
        }))];
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var id = Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture);
        var actividad = r.Entero("IdActividad");
        var filas = await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CentrosCoste SET IdActividad = ? WHERE IdCentroCoste = ? AND IdSociedad = ?",
            actividad, id, c.Trabajo.IdSociedad));
        if (filas == 0) return Resultado<RegistroMantenimiento>.Fallo(new Error("CentrosCoste.NoExiste", "El centro de coste ya no existe en esta empresa.", null, null, "Actualiza la lista."));
        var guardado = (await ListarAsync(c)).First(x => Convert.ToInt32(x.Clave, CultureInfo.InvariantCulture) == id);
        return Resultado<RegistroMantenimiento>.Correcto(guardado);
    }
}


/// <summary>
/// Textos clave de compras de la empresa de trabajo (TextosClaveCompra, compras/pantallas 2026-11-06 17:02): el texto que se
/// busca en el contenido y la ruta de los PDF y la cuenta de gasto y el centro de coste que asigna.
/// </summary>
public sealed class ProveedorTextosClaveCompra(CatalogoTextosClaveCompra catalogo) : ProveedorBase
{
    private IReadOnlyList<OpcionCampo> _centros = [];

    public override string Clave => "textosclavecompra";
    public override string Titulo => "Textos clave de compras";
    public override string Categoria => "Catálogos";
    public override string Finalidad => "Textos que, si aparecen en el contenido o la ruta de un PDF de compra, le asignan una cuenta de gasto, un centro de coste o los dos.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override string NombreRegistro => "texto clave";
    public override IReadOnlyList<string> Sinonimos => ["texto clave", "palabra clave", "cuenta de gasto", "centro de coste", "departamento", "compras"];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Texto", "Texto clave") { Obligatorio = true, Longitud = ReglasTextosClave.LongitudMaxima, Ancho = "l",
            Ayuda = "Se busca sin distinguir mayúsculas ni acentos. Si coinciden varios textos, gana el más largo; si empatan, no se asigna nada y la factura avisa." },
        new("Cuenta", "Cuenta de gasto", TipoCampo.Cuenta) { Longitud = 30, Ancho = "s", Sinonimos = ["cuenta", "gasto", "6"], GruposCuenta = Facturas.FacturaCompra.GruposCuentaGasto,
            Ayuda = "Subcuenta del ejercicio de trabajo. Se guarda su identidad contable, así vale en los demás ejercicios aunque cambie el código. Vacía, el texto no asigna cuenta." },
        new("NombreCuenta", "Nombre de la cuenta") { Ayuda = "Nombre de la cuenta de gasto en el ejercicio de trabajo, para comprobar que es la buena. Se rellena solo.", SoloLectura = true, Ancho = "l" },
        new("IdCentroCoste", "Centro de coste", TipoCampo.Lista) { Opciones = _centros, Ancho = "l", Ayuda = "Vacío, el texto no asigna centro de coste." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("Texto", "Texto clave"), new("Cuenta", "Cuenta", 90), new("NombreCuenta", "Nombre de la cuenta"), new("Centro", "Centro de coste")];

    public override string TituloRegistro(RegistroMantenimiento r) => r.EsNuevo ? "Nuevo texto clave" : r.Texto("Texto") ?? "Texto clave sin texto";

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        _centros = [new OpcionCampo(null, "Sin centro de coste"), .. (await catalogo.CentrosAsync(c.Trabajo.IdSociedad)).Select(x => new OpcionCampo(x.Id, x.Texto))];
        return (await catalogo.ListarAsync(c.Trabajo)).Select(AsRegistro).ToList();
    }

    private static RegistroMantenimiento AsRegistro(TextoClaveCompra x) => new(x.IdTextoClave, new Dictionary<string, object?>
    {
        ["Texto"] = x.Texto, ["Cuenta"] = x.Cuenta,
        ["NombreCuenta"] = x.Cuenta is null ? null : x.CuentaEnEjercicio ? x.NombreCuenta : $"{x.NombreCuenta} (no existe en este ejercicio)",
        ["IdCentroCoste"] = x.IdCentroCoste, ["Centro"] = x.NombreCentro,
    });

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        int? id = r.Clave is null ? null : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture);
        var g = await catalogo.GuardarAsync(c.Trabajo, id, r.Texto("Texto") ?? "", r.Texto("Cuenta"), r.Entero("IdCentroCoste"));
        if (!g.EsCorrecto) return Resultado<RegistroMantenimiento>.Fallo(g.Errores);
        var guardado = (await catalogo.ListarAsync(c.Trabajo)).First(x => x.IdTextoClave == g.Valor);
        return Resultado<RegistroMantenimiento>.Correcto(AsRegistro(guardado));
    }

    public override Task<Resultado> EliminarAsync(RegistroMantenimiento r, ContextoMantenimiento c) =>
        catalogo.EliminarAsync(c.Trabajo, Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture));
}

/// <summary>
/// Parámetros del reconocimiento de facturas de compra de la empresa de trabajo (ConfiguracionReconocimientoFacturasCompra,
/// compras/reconocimiento 2026-11-07): activo, VIES y OCR. Las claves de AWS del OCR están en Integraciones › «AWS»
/// (<see cref="ProveedorConexionAws"/>, plataforma/mantenimiento/conexion-aws 2026-11-24); aquí solo se dice si hay.
/// </summary>
public sealed class ProveedorReconocimientoCompra(IBaseDatos bd, Func<CredencialesOcr?, CancellationToken, Task<(bool Correcta, string Mensaje)>>? probar = null) : ProveedorBase
{
    private const string Tabla = "ConfiguracionReconocimientoFacturasCompra";

    public override string Clave => "reconocimientocompra";
    public override string Titulo => "Reconocimiento de facturas de compra";
    public override string Categoria => "Compras";
    public override string Finalidad => "Cómo se leen los PDF de compra de la empresa: si se reconocen y si se usa el OCR para los escaneados. Las claves de AWS del OCR están en Integraciones › «AWS».";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "configuración del reconocimiento";
    public override IReadOnlyList<string> Sinonimos => ["ocr", "textract", "aws", "amazon", "escaneado", "credenciales", "vies", "reconocimiento"];
    public override IReadOnlyList<GrupoCampos> Grupos => [new("rec", "Reconocimiento"), new("ocr", "OCR (Amazon Textract)")];
    public override IReadOnlyList<AccionMantenimiento> Acciones =>
        [
            new("probarclaves", "Probar el OCR", "Manda a Amazon Textract una página de prueba con las claves de Integraciones › «AWS» (o, sin ellas, con el perfil de AWS de este equipo) y dice si la lee. Cuesta lo que una página de OCR.", Modifica: false),
        ];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Activo", "Reconocer los PDF de compra", TipoCampo.Logico) { Ayuda = "Marcado, los PDF de compra se leen solos y se proponen como facturas recibidas; sin marcar, se rellenan a mano.", Grupo = "rec" },
        new("SociedadTieneVies", "La empresa está en el VIES", TipoCampo.Logico) { Ayuda = "Marcado, la empresa está dada de alta en el censo VIES y sus compras a otros países de la UE se tratan como intracomunitarias.", Grupo = "rec", Sinonimos = ["vies", "intracomunitario"] },
        new("UmbralAceptacion", "Confianza mínima para aceptar", TipoCampo.Decimal) { Grupo = "rec", Obligatorio = true, Minimo = 0m, Maximo = 1m, Ancho = "s",
            Ayuda = "Entre 0 y 1. Por debajo, la factura queda para revisar." },
        new("UmbralDiscrepanciaImporte", "Descuadre de importes admitido", TipoCampo.Importe) { Grupo = "rec", Obligatorio = true, Minimo = 0m, Ancho = "s",
            Ayuda = "Diferencia máxima entre base + IVA − retención y el total para darla por cuadrada." },
        new("UsarTextract", "Usar OCR en los PDF escaneados", TipoCampo.Logico) { Grupo = "ocr", Sinonimos = ["ocr", "textract"],
            Ayuda = "Los PDF sin texto se leen con Amazon Textract (tiene coste por página). Sin marcar, esos PDF se rellenan a mano." },
        new("ConexionAws", "Claves de AWS") { Grupo = "ocr", SoloLectura = true, Ancho = "l", Sinonimos = ["aws", "credenciales", "claves"],
            Ayuda = "Si la empresa tiene guardadas las claves de AWS del OCR. Se cambian en Parámetros y tablas › Integraciones › «AWS»." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("ConexionAws", "Claves de AWS")];

    public override string TituloRegistro(RegistroMantenimiento r) => "Reconocimiento de facturas de compra";

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        var r = await LeerAsync(c.Trabajo.IdSociedad) ?? await NuevoAsync(c);
        r["ConexionAws"] = await EstadoConexionAwsAsync(c.Trabajo.IdSociedad);
        return [r];
    }

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento contexto) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?>
        {
            ["Activo"] = true, ["SociedadTieneVies"] = false, ["UsarTextract"] = false, ["UmbralAceptacion"] = 0.9m, ["UmbralDiscrepanciaImporte"] = 0.02m,
            ["ConexionAws"] = null,
        }));

    /// <summary>Lo que se ve en «Claves de AWS»: si hay claves en Integraciones › «AWS» y si valen.</summary>
    private async Task<string> EstadoConexionAwsAsync(string idSociedad)
    {
        var (credenciales, motivo) = await bd.EjecutarAsync(s => ProveedorConexionAws.CredencialesAsync(s, idSociedad));
        return credenciales is not null ? $"Guardadas ({credenciales.ClaveAcceso}, {credenciales.Region}) en Integraciones › «AWS»"
            : motivo is not null ? $"No valen: {motivo}"
            : "No hay: cada equipo usa su perfil de AWS. Se guardan en Integraciones › «AWS»";
    }

    private Task<RegistroMantenimiento?> LeerAsync(string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            $"SELECT IdConfiguracion, Activo, SociedadTieneVies, UsarTextract, UmbralAceptacion, UmbralDiscrepanciaImporte FROM {Tabla} WHERE IdSociedad = ?",
            r => new RegistroMantenimiento(r.Entero("IdConfiguracion"), new Dictionary<string, object?>
            {
                ["Activo"] = r.Logico("Activo"), ["SociedadTieneVies"] = r.Logico("SociedadTieneVies"), ["UsarTextract"] = r.Logico("UsarTextract"),
                ["UmbralAceptacion"] = r.Decimal("UmbralAceptacion"), ["UmbralDiscrepanciaImporte"] = r.Decimal("UmbralDiscrepanciaImporte"),
                ["ConexionAws"] = null,
            }), idSociedad));

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var idSociedad = c.Trabajo.IdSociedad;
        await bd.EjecutarAsync(async s =>
        {
            var existe = await s.ConsultarPrimeroAsync($"SELECT IdConfiguracion FROM {Tabla} WHERE IdSociedad = ?", f => (int?)f.Entero("IdConfiguracion"), idSociedad);
            if (existe is null)
                await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad, Activo, SociedadTieneVies, UsarTextract, UmbralAceptacion, UmbralDiscrepanciaImporte, Version) VALUES (?, ?, ?, ?, ?, ?, 1)",
                    idSociedad, r.Logico("Activo"), r.Logico("SociedadTieneVies"), r.Logico("UsarTextract"), r.Decimal("UmbralAceptacion") ?? 0.9m, r.Decimal("UmbralDiscrepanciaImporte") ?? 0.02m);
            await s.EjecutarAsync($"UPDATE {Tabla} SET Activo = ?, SociedadTieneVies = ?, UsarTextract = ?, UmbralAceptacion = ?, UmbralDiscrepanciaImporte = ?, " +
                "Version = Version + 1 WHERE IdSociedad = ?",
                r.Logico("Activo"), r.Logico("SociedadTieneVies"), r.Logico("UsarTextract"), r.Decimal("UmbralAceptacion") ?? 0.9m, r.Decimal("UmbralDiscrepanciaImporte") ?? 0.02m,
                idSociedad);
            return true;
        });
        var guardado = (await LeerAsync(idSociedad))!;
        guardado["ConexionAws"] = await EstadoConexionAwsAsync(idSociedad);
        return Resultado<RegistroMantenimiento>.Correcto(guardado);
    }

    public override async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c)
    {
        if (accion == "probarclaves") return await ProveedorConexionAws.ProbarAsync(bd, c.Trabajo.IdSociedad, probar, Titulo);
        return await base.EjecutarAsync(accion, registro, c);
    }
}

/// <summary>Un certificado del almacén de Windows que puede usar la empresa (con clave privada).</summary>
public sealed record CertificadoEquipo(string Huella, string Titular, string? Nif, DateTime Caduca)
{
    public string Texto => $"{Titular}{(Nif is null ? "" : $" · {Nif}")} · caduca el {Caduca:dd/MM/yyyy}";
}

/// <summary>
/// Certificado de cada empresa (VeriFactuConfiguracion.CertificateThumbprint, compras/pantallas 2026-11-07), arriba en su ficha
/// de Parámetros y tablas › Empresas (plataforma/mantenimiento 2026-11-29): se elige en un desplegable entre los instalados en
/// Windows con clave privada y sin caducar, y se guarda su huella. Lo usan la consulta del NIF en la AEAT (alta de proveedores),
/// la presentación de modelos y VeriFactu. Junto a él va el entorno de VeriFactu de la empresa (facturacion/verifactu 2026-11-30 10:26). Cada equipo que lo use debe tenerlo instalado; con el mismo
/// certificado, la huella es la misma.
/// </summary>
public sealed class ComplementoCertificadoEmpresa(IBaseDatos bd, string grupo, string? antes = null, Func<IReadOnlyList<CertificadoEquipo>>? certificados = null,
    Func<string, string, CancellationToken, Task<Proveedores.ResultadoNifAeat>>? consultar = null) : IComplementoMantenimiento
{
    private const string Titulo = "Certificado de la empresa";
    private IReadOnlyList<OpcionCampo> _opciones = [new(null, "Sin certificado")];

    public IReadOnlyList<string> Sinonimos => ["certificado", "aeat", "firma", "verifactu", "vnif", "huella"];
    public string? Antes => antes;
    public IReadOnlyList<AccionMantenimiento> Acciones =>
        [new("probaraeat", "Probar el certificado con la AEAT", "Consulta en la AEAT el NIF de esta empresa con su certificado guardado y dice si responde. Guarda antes los cambios.", Modifica: false)];

    public IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Huella", "Certificado digital", TipoCampo.Lista)
        {
            Grupo = grupo, NuevaFila = true, Opciones = _opciones, Ancho = "l", Sinonimos = Sinonimos,
            Ayuda = "Certificado con el que esta empresa consulta la AEAT, presenta los modelos y envía a VeriFactu. Salen los instalados en Windows " +
                "(del equipo o de tu usuario) con clave privada y sin caducar. Si no sale, instálalo en este equipo (doble clic en el .pfx) y vuelve a abrir esta pantalla. " +
                "Para comprobarlo, guarda y pulsa «Probar el certificado con la AEAT».",
        },
        new("HuellaGuardada", "Huella del certificado", TipoCampo.Codigo)
        {
            Grupo = grupo, SoloLectura = true, Ancho = "l", Sinonimos = ["huella"], AccionJunto = "probaraeat",
            Ayuda = "Huella del certificado que usa ahora la empresa, para comprobar cuál es. Cambia al guardar otro en «Certificado digital».",
        },
        new("Entorno", "Entorno de VeriFactu", TipoCampo.Lista)
        {
            Grupo = grupo, NuevaFila = true, Ancho = "m", Sinonimos = ["verifactu", "entorno", "pruebas", "producción", "aeat"],
            Opciones = [new("PRUEBAS", "Pruebas (no tiene validez fiscal)"), new("PRODUCCION", "Producción (facturas reales)")],
            Ayuda = "A qué entorno de la AEAT envía esta empresa sus facturas cuando VeriFactu está activado en Configuración general. " +
                "En una copia de pruebas de la base de datos siempre se envía a Pruebas, elijas lo que elijas. En la base de datos real, " +
                "una empresa en Pruebas no puede enviar: pásala a Producción cuando vaya a emitir de verdad.",
        },
    ];

    public async Task CompletarAsync(IReadOnlyList<RegistroMantenimiento> registros, ContextoMantenimiento contexto)
    {
        var instalados = (certificados ?? AlmacenCertificados.CertificadosEquipo)();
        var guardadas = await HuellasAsync();
        var entornos = await EntornosAsync();
        var opciones = new List<OpcionCampo> { new(null, "Sin certificado") };
        opciones.AddRange(instalados.Select(x => new OpcionCampo(x.Huella, x.Texto)));
        foreach (var h in guardadas.Values.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
            if (instalados.All(x => !string.Equals(x.Huella, h, StringComparison.OrdinalIgnoreCase)))
                opciones.Add(new OpcionCampo(h, $"No instalado en este equipo (huella {h})"));
        _opciones = opciones;
        foreach (var r in registros)
        {
            var huella = r.Clave is not null && guardadas.TryGetValue(Convert.ToString(r.Clave, CultureInfo.InvariantCulture)!, out var g) ? g : null;
            r["Huella"] = huella is null ? null : opciones.FirstOrDefault(o => string.Equals(o.Valor as string, huella, StringComparison.OrdinalIgnoreCase))?.Valor;
            r["HuellaGuardada"] = huella;
            r["Entorno"] = r.Clave is not null && entornos.TryGetValue(Convert.ToString(r.Clave, CultureInfo.InvariantCulture)!, out var e) ? e : "PRUEBAS";
        }
    }

    /// <summary>Huella guardada de cada sociedad que tiene fila en VeriFactuConfiguracion (null si está vacía).</summary>
    private Task<Dictionary<string, string?>> HuellasAsync() =>
        bd.EjecutarAsync(async s =>
        {
            var filas = await s.ConsultarAsync("SELECT IdSociedad, CertificateThumbprint FROM VeriFactuConfiguracion",
                f => (Id: f.Texto("IdSociedad") ?? "", Huella: f.Texto("CertificateThumbprint")?.Replace(" ", "").Trim()));
            var r = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var (id, huella) in filas) r[id] = string.IsNullOrWhiteSpace(huella) ? null : huella.ToUpperInvariant();
            return r;
        });

    /// <summary>Entorno de VeriFactu de cada sociedad con fila en VeriFactuConfiguracion: PRODUCCION o PRUEBAS (el vacío cuenta como pruebas).</summary>
    private Task<Dictionary<string, string>> EntornosAsync() =>
        bd.EjecutarAsync(async s =>
        {
            var filas = await s.ConsultarAsync("SELECT IdSociedad, Entorno FROM VeriFactuConfiguracion",
                f => (Id: f.Texto("IdSociedad") ?? "", Entorno: f.Texto("Entorno")));
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (id, entorno) in filas) r[id] = Entorno(entorno);
            return r;
        });

    private static string Entorno(string? valor) => string.Equals(valor?.Trim(), "PRODUCCION", StringComparison.OrdinalIgnoreCase) ? "PRODUCCION" : "PRUEBAS";

    public async Task<Resultado> GuardarAsync(object clave, RegistroMantenimiento registro, ContextoMantenimiento contexto)
    {
        var id = Convert.ToString(clave, CultureInfo.InvariantCulture)!;
        var huella = registro.Texto("Huella");
        var entorno = Entorno(registro.Texto("Entorno"));
        var actual = (await HuellasAsync()).TryGetValue(id, out var h) ? (Existe: true, Huella: h) : (Existe: false, Huella: null);
        var entornoActual = (await EntornosAsync()).TryGetValue(id, out var ea) ? ea : "PRUEBAS";
        if (string.Equals(actual.Huella, huella, StringComparison.OrdinalIgnoreCase) && entorno == entornoActual && (actual.Existe || huella is null)) return Resultado.Correcto();
        try
        {
            await bd.EjecutarAsync(async s =>
            {
                // El número de serie se quita: manda la huella elegida aquí.
                if (actual.Existe)
                {
                    if (!string.Equals(actual.Huella, huella, StringComparison.OrdinalIgnoreCase))
                        await s.EjecutarAsync("UPDATE VeriFactuConfiguracion SET CertificateThumbprint = ?, CertificateSerial = Null WHERE IdSociedad = ?", huella, id);
                    await s.EjecutarAsync("UPDATE VeriFactuConfiguracion SET Entorno = ? WHERE IdSociedad = ?", entorno, id);
                }
                else
                {
                    // La clave de la maestra no siempre es autonumérica: la siguiente libre vale en los dos casos.
                    var siguiente = Convert.ToInt32(await s.EscalarAsync("SELECT IIf(MAX(IdVeriFactuConfiguracion) Is Null, 0, MAX(IdVeriFactuConfiguracion)) + 1 FROM VeriFactuConfiguracion"), CultureInfo.InvariantCulture);
                    await s.EjecutarAsync("INSERT INTO VeriFactuConfiguracion (IdVeriFactuConfiguracion, IdSociedad, CertificateThumbprint, Entorno) VALUES (?, ?, ?, ?)", siguiente, id, huella, entorno);
                }
                return true;
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado.Fallo(ErrorDeExcepcion.Explicar(ex, "Certificado.Guardar", "Los datos de la empresa se han guardado, pero el certificado y el entorno de VeriFactu no.",
                "No he podido escribir la configuración de VeriFactu de esta empresa en la base de datos.",
                "Vuelve a elegir el certificado y el entorno y guarda otra vez; si se repite, pulsa «Copiar» y pásaselo a quien te da soporte.", Titulo));
        }
        return Resultado.Correcto();
    }

    public async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c)
    {
        if (registro.Clave is not { } clave)
            return Resultado<ResultadoAccion>.Fallo(new Error("Certificado.SinGuardar", "No puedo probar el certificado de una empresa que aún no está guardada.", Titulo,
                "La prueba usa el certificado guardado de la empresa.", "Guarda antes la empresa y su certificado y vuelve a pulsar «Probar el certificado con la AEAT»."));
        var id = Convert.ToString(clave, CultureInfo.InvariantCulture)!;
        var nif = await bd.EjecutarAsync(s => s.EscalarAsync("SELECT CIF FROM Sociedades WHERE IdSociedad = ?", id)) as string;
        if (string.IsNullOrWhiteSpace(nif))
            return Resultado<ResultadoAccion>.Fallo(new Error("Certificado.SinNif", "La empresa no tiene NIF.", Titulo,
                "La prueba consulta en la AEAT el NIF de la empresa con su certificado.", "Escríbelo en el campo «CIF» de la empresa, guarda y vuelve a probar."));
        Proveedores.ResultadoNifAeat r;
        try
        {
            r = consultar is not null ? await consultar(id, nif.Trim(), CancellationToken.None)
                : await new Integraciones.ConsultaNifAeatVNif(bd).ConsultarAsync(id, nif.Trim(), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Security.Cryptography.CryptographicException)
        {
            r = Proveedores.ResultadoNifAeat.SinConsultar(ex is System.Security.Cryptography.CryptographicException
                ? "No he podido usar el certificado elegido para conectar con la AEAT."
                : "No he podido conectar con la AEAT: no hay conexión a internet o la AEAT no ha respondido a tiempo.");
        }
        if (r.Identificado) return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion($"La AEAT responde con este certificado: el NIF {nif.Trim()} es de {r.RazonSocial}."));
        return r.Consultado
            ? Resultado<ResultadoAccion>.Correcto(new ResultadoAccion($"La AEAT responde con este certificado, pero no identifica el NIF {nif.Trim()}: {r.Motivo}"))
            : Resultado<ResultadoAccion>.Fallo(new Error("Certificado.SinAeat", r.Motivo ?? "No he podido consultar la AEAT.", Titulo, null,
                "Comprueba que hay conexión a internet y que el certificado elegido está instalado en este equipo con su clave privada y no ha caducado; luego vuelve a probar."));
    }
}

/// <summary>Lectura del almacén de certificados de Windows y del sujeto de un certificado.</summary>
public static class AlmacenCertificados
{
    /// <summary>Certificados con clave privada y sin caducar del almacén personal del equipo y del usuario.</summary>
    public static IReadOnlyList<CertificadoEquipo> CertificadosEquipo()
    {
        var lista = new Dictionary<string, CertificadoEquipo>(StringComparer.OrdinalIgnoreCase);
        foreach (var ubicacion in new[] { System.Security.Cryptography.X509Certificates.StoreLocation.CurrentUser, System.Security.Cryptography.X509Certificates.StoreLocation.LocalMachine })
        {
            using var almacen = new System.Security.Cryptography.X509Certificates.X509Store(System.Security.Cryptography.X509Certificates.StoreName.My, ubicacion);
            try { almacen.Open(System.Security.Cryptography.X509Certificates.OpenFlags.ReadOnly | System.Security.Cryptography.X509Certificates.OpenFlags.OpenExistingOnly); }
            catch (System.Security.Cryptography.CryptographicException) { continue; }
            foreach (var x in almacen.Certificates)
            {
                using (x)
                {
                    if (!x.HasPrivateKey || x.NotAfter < DateTime.Now || lista.ContainsKey(x.Thumbprint)) continue;
                    lista[x.Thumbprint] = new CertificadoEquipo(x.Thumbprint.ToUpperInvariant(), Titular(x.Subject), NifDe(x.Subject), x.NotAfter);
                }
            }
        }
        return lista.Values.OrderBy(c => c.Titular, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>El nombre del titular (CN, o la organización) del sujeto del certificado.</summary>
    internal static string Titular(string sujeto)
    {
        string? Valor(string clave) => System.Text.RegularExpressions.Regex.Match(sujeto, $@"(?:^|,\s*){clave}=(""[^""]*""|[^,]*)") is { Success: true } m ? m.Groups[1].Value.Trim('"', ' ') : null;
        return Valor("CN") ?? Valor("O") ?? sujeto;
    }

    /// <summary>NIF del sujeto: el identificador de organización (VATES-…) o el número de serie (IDCES-…).</summary>
    internal static string? NifDe(string sujeto)
    {
        var m = System.Text.RegularExpressions.Regex.Match(sujeto, @"(?:OID\.2\.5\.4\.97|organizationIdentifier)=VATES-([A-Z0-9]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
        m = System.Text.RegularExpressions.Regex.Match(sujeto, @"SERIALNUMBER=(?:IDCES-)?([A-Z0-9]{9})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
    }
}
