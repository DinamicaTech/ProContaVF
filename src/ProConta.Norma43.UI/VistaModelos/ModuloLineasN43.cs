using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Busqueda;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Lineas;
using ProConta.UI.Base.Contenedor;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>Líneas N43 dentro del contenedor (norma43/pantallas): una sola pestaña por sesión.</summary>
public sealed class ModuloLineasN43(ConsultaLineasN43 consulta, ServicioLineasN43 servicio, ServicioConciliacionN43 conciliacion, AsignadorCuentasN43 asignador,
    ContextoLineasN43 contexto, IAnfitrionPestanas anfitrion, IDialogosLineasN43 dialogos, BusquedaPorImporteN43? busqueda = null,
    Remesas.ServicioRemesasN43? remesas = null, Remesas.IAjustesRemesaN43? ajustes = null,
    Similares.ConsultaSimilaresN43? similares = null, ServicioActivosN43? activos = null,
    Plataformas.ServicioCobrosPlataformasN43? plataformas = null)
{
    private LineasN43VM? _lineas;

    public void Abrir()
    {
        if (_lineas is not null)
        {
            anfitrion.Activar(_lineas);
            _ = _lineas.CargarAsync();
            return;
        }
        _lineas = new LineasN43VM(consulta, servicio, conciliacion, asignador, dialogos, contexto, () => _lineas = null, busqueda, remesas, ajustes, similares, activos, plataformas);
        anfitrion.Abrir(_lineas);
        _ = _lineas.IniciarAsync();
    }

    /// <summary>
    /// Abre (o activa) Líneas N43 con unas líneas seleccionadas y la primera en el detalle: «Ir a la línea N43» de un asiento
    /// (contabilidad/asientos 2026-11-30). Lee antes esas líneas para saber su ejercicio y carga solo ese (norma43/pantallas 2026-12-11 10:40):
    /// leer todos los años era lento.
    /// </summary>
    public async Task AbrirLineasAsync(IReadOnlyList<int> ids)
    {
        var anios = await EjerciciosDeAsync(ids);
        if (_lineas is not null)
        {
            anfitrion.Activar(_lineas);
            await _lineas.IrALineasAsync(ids, anios, releer: true);
            return;
        }
        _lineas = new LineasN43VM(consulta, servicio, conciliacion, asignador, dialogos, contexto, () => _lineas = null, busqueda, remesas, ajustes, similares, activos, plataformas);
        anfitrion.Abrir(_lineas);
        await _lineas.IniciarAsync(anios);
        await _lineas.IrALineasAsync(ids, anios);
    }

    /// <summary>
    /// Los ejercicios de esas líneas, o null si no se han podido leer: entonces la pantalla vuelve a lo de antes (marca todos los ejercicios
    /// si la línea no está entre las leídas).
    /// </summary>
    private async Task<IReadOnlyCollection<int>?> EjerciciosDeAsync(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return null;
        try
        {
            var anios = (await consulta.LineasAsync(contexto.Trabajo.IdSociedad, null, ids)).Select(l => l.Ejercicio).Distinct().ToList();
            return anios.Count == 0 ? null : anios;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Abre Líneas N43 con esas líneas seleccionadas y lanza su «Buscar por importe…» («Buscar por importe…» de Compras › Facturas pendientes desde
    /// el banco, compras/facturas-pendientes-desde-banco).
    /// </summary>
    public async Task BuscarPorImporteAsync(IReadOnlyList<int> ids)
    {
        await AbrirLineasAsync(ids);
        if (_lineas is not null) await _lineas.BuscarPorImporteAsync();
    }

    /// <summary>
    /// La pantalla «Palabras clave bancarias» de Parámetros y tablas (norma43/asignacion-cuentas/mantenimiento), con los mismos servicios y
    /// diálogos que Líneas N43; «Ver las líneas» abre Líneas N43 con ellas seleccionadas.
    /// </summary>
    public PalabrasClaveBancariasVM CrearPalabrasClave(ProConta.Nucleo.Contexto.ContextoSociedadEjercicio trabajo, ProConta.Nucleo.Auditoria.Actor actor, Action<string> avisar) =>
        new(servicio, asignador, conciliacion, consulta, dialogos, new ContextoPalabrasClaveN43(trabajo, actor, avisar) { VerLineas = AbrirLineasAsync });
}
