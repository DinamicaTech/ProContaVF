using System.Windows;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento.Atajos;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;

namespace ProConta.App;

/// <summary>
/// Atajos de teclado en el contenedor (plataforma/atajos-de-teclado y plataforma/contenedor 2026-11-29 10:30): el catálogo con lo que publica cada
/// módulo, las teclas personalizadas de la tabla AtajosTeclado, la escucha única de la ventana, Ctrl+Tab y Ctrl+Mayús+Tab para cambiar de pestaña
/// y la ayuda de teclado (F1) con el enlace «Cambiar atajos…».
/// </summary>
public partial class VentanaPrincipal
{
    private ICommand? _pestanaSiguiente, _pestanaAnterior, _ayudaTeclado, _buscarAcciones;

    /// <summary>Pasa a la pestaña de la derecha (la última vuelve a la primera).</summary>
    public ICommand PestanaSiguienteCommand => _pestanaSiguiente ??= new ComandoDelegado(() => CambiarPestana(1), () => _area?.Lista.Count > 1);

    /// <summary>Pasa a la pestaña de la izquierda (la primera vuelve a la última).</summary>
    public ICommand PestanaAnteriorCommand => _pestanaAnterior ??= new ComandoDelegado(() => CambiarPestana(-1), () => _area?.Lista.Count > 1);

    /// <summary>Ayuda de teclado de la pestaña activa (F1).</summary>
    public ICommand AyudaTecladoCommand => _ayudaTeclado ??= new ComandoDelegado(MostrarAyudaTeclado);

    /// <summary>Búsqueda de pantallas y acciones: la tecla está reservada pero la búsqueda aún no existe.</summary>
    public ICommand BuscarAccionesCommand => _buscarAcciones ??= new ComandoDelegado(() => { }, () => false);

    /// <summary>Las operativas que publica cada módulo al arrancar.</summary>
    internal static IEnumerable<Operativa> OperativasPublicadas() =>
    [
        .. OperativasPlataforma.Todas,
        .. OperativasImportarContaSol.Todas,
        .. ProConta.Mantenimiento.UI.Atajos.OperativasMantenimiento.Todas,
        .. ProConta.Contabilidad.UI.Atajos.OperativasContabilidad.Todas,
        .. ProConta.Norma43.UI.Atajos.OperativasNorma43.Todas,
        .. ProConta.Compras.UI.Atajos.OperativasCompras.Todas,
        .. ProConta.Terceros.UI.Atajos.OperativasTerceros.Todas,
        .. ProConta.Facturacion.UI.Atajos.OperativasFacturacion.Todas,
        .. ProConta.Correo.UI.Atajos.OperativasCorreo.Todas,
        .. ProConta.Activos.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Compras.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Contabilidad.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Correo.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Documentos.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Facturacion.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Inicio.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Nominas.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Norma43.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Tareas.UI.Atajos.OperativasSinTecla.Todas,
        .. ProConta.Terceros.UI.Atajos.OperativasSinTecla.Todas,
    ];

    /// <summary>Publica el catálogo, escucha las teclas en la ventana y aplica las teclas guardadas (sin esperar: hasta leerlas valen las de por defecto).</summary>
    private void IniciarAtajos(IBaseDatos bd)
    {
        CatalogoAtajos.Actual.Registrar(OperativasPublicadas());
        EscuchaAtajos.Instalar(this, () => _area?.Activa?.Vista as DependencyObject, Avisar);
        CatalogoAtajos.Actual.Cambiado += AlCambiarAtajos;
        Closed += (_, _) => CatalogoAtajos.Actual.Cambiado -= AlCambiarAtajos;
        _ = AplicarAtajosGuardadosAsync(new RepositorioAtajosTeclado(bd));
    }

    private void AlCambiarAtajos(object? sender, EventArgs e)
    {
        // Las ayudas de las pestañas llevan la tecla de cerrar.
        foreach (var p in _area.Lista) p.Refrescar();
        // Los accesos rápidos llevan su tecla en el tooltip.
        _accesos?.RefrescarTeclas();
    }

    private async Task AplicarAtajosGuardadosAsync(RepositorioAtajosTeclado repositorio)
    {
        try
        {
            CatalogoAtajos.Actual.Aplicar(await repositorio.LeerAsync());
        }
        catch (Exception ex) when (ex is ExcepcionDatos or InvalidOperationException)
        {
            Avisar(ErrorDeExcepcion.Texto(ex, "No he podido leer los atajos de teclado cambiados: de momento valen las teclas por defecto.", "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                "Ábrelos en Parámetros y tablas › General › Atajos de teclado para volver a intentarlo."));
        }
    }

    private void CambiarPestana(int sentido)
    {
        var lista = _area.Lista;
        if (lista.Count < 2) return;
        var i = lista.IndexOf(lista.FirstOrDefault(p => p.Activa)!);
        var siguiente = lista[((i < 0 ? 0 : i) + sentido + lista.Count) % lista.Count];
        siguiente.ActivarCommand.Execute(null);
        if (siguiente.Pantalla.Vista is UIElement vista) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => vista.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));
    }

    private void MostrarAyudaTeclado()
    {
        var activa = _area.Activa;
        var ids = EscuchaAtajos.Enlazados(activa?.Vista as DependencyObject).Select(a => a.Id);
        var dialogo = new DialogoAyudaTeclado(DialogoAyudaTeclado.Grupos(CatalogoAtajos.Actual, activa?.Titulo, ids), puedeCambiar: true) { Owner = this };
        dialogo.ShowDialog();
        if (dialogo.CambiarAtajos) AbrirParametros(ProConta.Mantenimiento.UI.Atajos.ProveedorAtajosTeclado.ClaveProveedor);
    }
}
