using ProConta.Organizacion.Geografia;
using ProConta.Terceros.UI.Logica;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Terceros.UI.VistaModelos;

/// <summary>
/// Terceros dentro del contenedor: abre la pestaña del buscador y las fichas, con un máximo de cinco (al abrir la
/// sexta se sustituye en su posición la abierta hace más tiempo sin cambios; si todas tienen cambios, se avisa).
/// </summary>
public sealed class ModuloTerceros
{
    private readonly ServiciosTerceros _s;
    private readonly IAnfitrionPestanas _anfitrion;
    private readonly IDialogos _dialogos;
    private readonly List<FichaTerceroVM> _fichas = [];
    private BuscadorTercerosVM? _buscador;
    private long _orden;
    private int _nuevas;
    private Task<CatalogoGeografico>? _geografia;

    public ModuloTerceros(ServiciosTerceros servicios, IAnfitrionPestanas anfitrion, IDialogos dialogos)
    {
        _anfitrion = anfitrion;
        _dialogos = dialogos;
        // El catálogo geográfico se carga una vez por sesión y lo comparten todas las fichas.
        _s = servicios with { Geografia = () => _geografia ??= servicios.Geografia() };
    }

    /// <summary>
    /// «Enviar email» de una dirección de la ficha (dirección, tercero y su nombre): lo conecta el contenedor con el
    /// compositor común de correo; null, el botón no está disponible.
    /// </summary>
    public Func<string, int, string, Task>? EnviarEmail { get; set; }

    /// <summary>
    /// Mayor embebido de la pestaña Contabilidad (contabilidad/mayor): crea el control con las subcuentas del tercero, cada una con su
    /// papel («Cliente», «Acreedor»…). Lo conecta el contenedor; null, la pestaña explica que el Mayor no está disponible.
    /// </summary>
    public Func<IReadOnlyList<(string Codigo, string Papel)>, object>? MayorEmbebido { get; set; }

    /// <summary>
    /// Convierte a PDF el HTML de una página A4 (mandato SEPA, terceros/roles/mandato-sepa): lo conecta el contenedor con el motor de
    /// informes; null, el botón «Mandato SEPA…» no está disponible.
    /// </summary>
    public Func<string, byte[]>? HtmlAPdf { get; set; }

    /// <summary>Abre un fichero generado (el PDF del mandato) con la aplicación del equipo.</summary>
    public Action<string>? AbrirFichero { get; set; }

    /// <summary>
    /// Pestaña Nóminas (nominas/pantallas): crea su contenido para el tercero si es empleado de la sociedad activa, o null (la
    /// pestaña no se ve). Lo conecta el contenedor.
    /// </summary>
    public Func<int, Task<object?>>? NominasEmbebidas { get; set; }

    /// <summary>
    /// Pestaña Ventas (terceros/pantallas 2026-12-01): crea su contenido para el tercero (su Id y su nombre) si es cliente, o null (la
    /// pestaña lo explica con un aviso y el acceso a Roles). Lo conecta el contenedor con facturación.
    /// </summary>
    public Func<int, string, Task<object?>>? VentasEmbebidas { get; set; }

    /// <summary>
    /// Pestaña Cobros (facturacion/cobros-cliente 2026-12-13): crea su contenido para el tercero (su Id y su nombre) si es cliente, o null (la
    /// pestaña lo explica con un aviso y el acceso a Roles). Lo conecta el contenedor con facturación.
    /// </summary>
    public Func<int, string, Task<object?>>? CobrosEmbebidos { get; set; }

    /// <summary>
    /// Pestaña Compras (terceros/pantallas 2026-12-01): crea su contenido para el tercero si es proveedor o acreedor de la sociedad de
    /// trabajo, o null (aviso y acceso a Roles). Lo conecta el contenedor con compras.
    /// </summary>
    public Func<int, string, Task<object?>>? ComprasEmbebidas { get; set; }

    /// <summary>
    /// Pestaña Documentos (documentos 2026-11-18): crea el panel del gestor documental para un tercero (su Id y su nombre). Lo conecta el
    /// contenedor; sin él, la pestaña dice que no está disponible.
    /// </summary>
    public Func<int, string, object>? DocumentosEmbebidos { get; set; }

    /// <summary>Pestaña Tareas (docs/tareas.md): crea el apartado de un tercero (su Id y su nombre), con su número en la pestaña. Lo conecta el contenedor.</summary>
    public Func<int, string, System.Windows.FrameworkElement>? TareasEmbebidas { get; set; }

    /// <summary>
    /// WhatsApp (integraciones/whatsapp E2), lo conecta el contenedor: si la sociedad de trabajo tiene la conexión activa (se ven la pestaña y el
    /// botón de enviar), la pestaña con el historial de un tercero (su Id y su nombre) y la ventana «Enviar WhatsApp…» (Id, nombre y móvil).
    /// </summary>
    public Func<Task<bool>>? WhatsAppDisponible { get; set; }
    public Func<int, string, System.Windows.FrameworkElement>? WhatsAppEmbebido { get; set; }
    public Func<int, string, string?, Task>? EnviarWhatsApp { get; set; }

    /// <summary>
    /// «Enviar mandato…» (integraciones/whatsapp E4b), lo conecta el contenedor: el aviso por WhatsApp sin ventana (plantilla mandato_sepa con el PDF)
    /// y el compositor de correo con el PDF adjunto. Sin ellos, el botón no se ve.
    /// </summary>
    public ProConta.UI.Base.Envios.IEnvioWhatsApp? EnvioWhatsApp { get; set; }
    public Func<CorreoConAdjunto, Task>? ComponerCorreoConAdjunto { get; set; }

    /// <summary>
    /// Rol «Operador ProConta» de la ficha (seguridad/pantallas 2026-11-24): lo conecta el contenedor con el servicio de operadores y el
    /// operador de la sesión; null, la ficha no muestra el rol.
    /// </summary>
    public IOperadoresFicha? Operadores { get; set; }

    public int NumeroFichas => _fichas.Count;

    public IReadOnlySet<int> IdsAbiertos() => _fichas.Where(f => f.Clave > 0).Select(f => f.Clave).ToHashSet();

    /// <summary>Abre (o activa) la pestaña del buscador de terceros.</summary>
    public void AbrirBuscador()
    {
        if (_buscador is not null)
        {
            _anfitrion.Activar(_buscador);
            _buscador.Refrescar();
            return;
        }
        _buscador = new BuscadorTercerosVM(_s, this, _dialogos);
        _anfitrion.Abrir(_buscador);
        _ = _buscador.BuscarAsync();
    }

    internal void BuscadorCerrado() => _buscador = null;

    public void AbrirFicha(int idTercero) => AbrirFicha(idTercero, null);

    /// <param name="pestana">Pestaña en la que se abre la ficha (null, la que tuviera).</param>
    public void AbrirFicha(int idTercero, PestanaFicha? pestana)
    {
        var ficha = Preparar(idTercero);
        if (ficha is null) return;
        if (pestana is { } p) ficha.PestanaActiva = (int)p;
        _ = ficha.CargarAsync(idTercero);
    }

    /// <param name="rol">«cliente», «proveedor», «contacto» o null (tercero sin rol).</param>
    public void NuevaFicha(string? rol)
    {
        var ficha = Preparar(null);
        if (ficha is not null) _ = ficha.NuevaAsync(rol is "cliente" or "proveedor" or "contacto" ? rol : null);
    }

    /// <summary>«Duplicar» del buscador (terceros/tercero 2026-12-26): ficha nueva, sin guardar, con los datos de la elegida.</summary>
    public void DuplicarFicha(int idOrigen)
    {
        var ficha = Preparar(null);
        if (ficha is not null) _ = ficha.DuplicarAsync(idOrigen);
    }

    private FichaTerceroVM? Preparar(int? idTercero)
    {
        var decision = GestorFichas.Decidir(_fichas.Select(f => new FichaAbierta(f.Clave, f.OrdenApertura, f.TieneCambios)).ToList(), idTercero);
        switch (decision.Accion)
        {
            case AccionApertura.Activar:
                _anfitrion.Activar(_fichas.First(f => f.Clave == decision.ClaveSustituida));
                return null;
            case AccionApertura.Rechazar:
                var masAntigua = _fichas.OrderBy(f => f.OrdenApertura).First();
                var opcion = _dialogos.Preguntar("Cinco fichas con cambios",
                    $"Ya tienes {GestorFichas.Maximo} fichas de terceros abiertas y todas tienen cambios sin guardar, así que no abro otra para no perder nada. " +
                    "Guarda o descarta los cambios de alguna y vuelve a intentarlo.",
                    _fichas.Select(f => $"{f.Titulo}: {f.TextoCambios}").ToList(),
                    new OpcionMensaje($"Ir a {masAntigua.Titulo}", "Muestra la ficha abierta hace más tiempo para que la guardes o la cierres", Principal: true),
                    new OpcionMensaje("Cerrar", "No abre la ficha", Cancelar: true));
                if (opcion == 0) _anfitrion.Activar(masAntigua);
                return null;
        }
        var ficha = new FichaTerceroVM(_s, this, _dialogos, idTercero ?? -(++_nuevas), ++_orden);
        var sustituida = decision.Accion == AccionApertura.Sustituir ? _fichas.First(f => f.Clave == decision.ClaveSustituida) : null;
        _fichas.Add(ficha);
        _anfitrion.Abrir(ficha, sustituida);
        if (sustituida is not null) Avisar($"He cerrado la ficha de {sustituida.Titulo}, la abierta hace más tiempo sin cambios, para no pasar de {GestorFichas.Maximo} fichas.");
        return ficha;
    }

    internal void FichaCerrada(FichaTerceroVM ficha) => _fichas.Remove(ficha);

    internal void FichaGuardada(FichaTerceroVM ficha)
    {
        _s.Buscador.Invalidar();
        _buscador?.Refrescar();
    }

    internal void Avisar(string texto) => _anfitrion.Avisar(texto);

    /// <summary>Eliminar y fusionar fichas (terceros/tercero 2026-11-30); null, el menú contextual no lo ofrece.</summary>
    internal BajasFusionesTerceros? BajasFusiones => _s.BajasFusiones;

    /// <summary>
    /// ¿Puede el operador eliminar y fusionar terceros? Lo conecta el contenedor con el permiso «Eliminar y fusionar terceros»; null, sí
    /// (el servicio lo vuelve a comprobar al hacerlo).
    /// </summary>
    public Func<Task<bool>>? PuedeEliminarOFusionar { get; set; }

    /// <summary>Títulos de las fichas abiertas de esos terceros que tienen cambios sin guardar.</summary>
    internal IReadOnlyList<string> FichasConCambios(IReadOnlyCollection<int> ids) =>
        _fichas.Where(f => ids.Contains(f.Clave) && f.TieneCambios).Select(f => f.Titulo).ToList();

    /// <summary>Cierra las fichas abiertas de esos terceros (sin cambios: comprobado antes) para que nadie edite una ficha eliminada.</summary>
    internal void CerrarFichas(IReadOnlyCollection<int> ids)
    {
        foreach (var f in _fichas.Where(f => ids.Contains(f.Clave)).ToList())
        {
            _anfitrion.Cerrar(f);
            _fichas.Remove(f);
        }
    }

    /// <summary>Se han eliminado o fusionado fichas: el buscador vuelve a leerlas.</summary>
    internal void TercerosCambiados()
    {
        _s.Buscador.Invalidar();
        _buscador?.Refrescar();
    }
}

/// <summary>Correo con un PDF adjunto que se abre en el compositor para revisarlo y enviarlo (el mandato SEPA, integraciones/whatsapp E4b).</summary>
public sealed record CorreoConAdjunto(int IdTercero, string Nombre, IReadOnlyList<string> Para, string Asunto, string Texto, string RutaAdjunto, string TipoOrigen, int? IdOrigen);
