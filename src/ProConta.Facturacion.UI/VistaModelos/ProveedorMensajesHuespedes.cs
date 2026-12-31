using System.ComponentModel;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.UI.Vistas;
using ProConta.Facturacion.Ventas;
using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// Parámetros y tablas › Integraciones › Avaibook, pestaña «Mensajes a huéspedes» (facturacion/reservas/mensajes-a-huespedes, propietario 2026-12-31:
/// es parametrización, no uso diario, y va como pestaña de la ficha de Avaibook para no añadir otra entrada). Vista propia: la misma pantalla que
/// estuvo en Ventas › Avaibook › Mensajes (<see cref="MensajesHuespedesVM"/>).
/// </summary>
public sealed class ProveedorMensajesHuespedes(IBaseDatos bd, Func<string, bool> copiar, Action<string> abrirWeb) : ProveedorBase, IProveedorConVistaPropia
{
    public const string ClaveProveedor = "mensajeshuespedes";

    /// <summary>Dónde está la pantalla, para los avisos.</summary>
    public const string Donde = "Parámetros y tablas › Integraciones › Avaibook › «Mensajes a huéspedes»";

    public override string Clave => ClaveProveedor;
    public override string Titulo => "Avaibook · Mensajes a huéspedes";
    public override string Categoria => "Integraciones";
    public override string Finalidad =>
        "Los mensajes que recibe el huésped desde que reserva hasta que se va. Los de Avaibook se escriben aquí, por piso e idioma, y se pegan en sus plantillas; " +
        "los que envía ProContaVF se cambian aquí.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "mensaje";
    public override IReadOnlyList<string> Sinonimos => ["avaibook", "mensajes", "huéspedes", "plantillas", "bienvenida", "idiomas", "traducciones", "wifi", "caja de llaves"];
    public override IReadOnlyList<CampoMantenimiento> Campos => [];
    public override IReadOnlyList<ColumnaLista> Columnas => [];

    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);

    public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<RegistroMantenimiento>.Fallo(new Error("MensajesHuespedes.VistaPropia", "Los mensajes a huéspedes no se guardan desde esta lista.", null,
            "Tienen su propia pantalla.", $"Cámbialos en {Donde}.")));

    public IEditorMantenimiento CrearEditor(ContextoMantenimiento contexto, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar) =>
        new EditorMensajesHuespedes(bd, contexto, avisar, preguntar, copiar, abrirWeb);
}

/// <summary>Editor de la pestaña «Mensajes a huéspedes»: los textos se guardan solos al cambiar de mensaje, idioma, piso o pestaña, así que nunca deja cambios pendientes.</summary>
public sealed class EditorMensajesHuespedes : ModeloVista, IEditorMantenimiento
{
    private readonly IBaseDatos _bd;
    private readonly string _idSociedad;
    private readonly MensajesHuespedesVM _vm;
    private readonly VistaMensajesHuespedes _vista;
    private IReadOnlyList<PisoMensajeVM> _pisos = [];
    private bool _soloLectura;

    public EditorMensajesHuespedes(IBaseDatos bd, ContextoMantenimiento contexto, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar,
        Func<string, bool> copiar, Action<string> abrirWeb)
    {
        _bd = bd;
        _idSociedad = contexto.Trabajo.IdSociedad;
        var servicio = new ServicioMensajesHuespedes(bd);
        _vm = new MensajesHuespedesVM(new ContextoMensajesHuespedes(() => servicio, () => !_soloLectura, _idSociedad, () => _pisos, contexto.Actor.Nombre, avisar, copiar, abrirWeb,
            (titulo, mensaje, pasos) => preguntar(titulo, mensaje, pasos, [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true)]))
        {
            Confirmar = (titulo, mensaje, accion) => preguntar(titulo, mensaje, null,
                [new OpcionMensaje("Cancelar", "Lo deja como está", Cancelar: true), new OpcionMensaje(accion, mensaje, Principal: true)]) == 1,
        });
        _vista = new VistaMensajesHuespedes { DataContext = _vm };
    }

    public object Vista => _vista;
    public bool TieneCambios => false;
    public string TextoCambios => "Sin cambios";
    public IReadOnlyList<string> DescribirCambios() => [];

    public async Task CargarAsync(bool soloLectura)
    {
        _soloLectura = soloLectura;
        // Los pisos con plantilla propia: los activos de los alojamientos de Avaibook en uso.
        _pisos = await _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT DISTINCT a.IdActivo, t.Nombre FROM AlojamientosAvaibook AS a INNER JOIN Activos AS t ON t.IdActivo = a.IdActivo WHERE a.Activo = True AND a.IdSociedad = ?",
            f => new PisoMensajeVM(f.Entero("IdActivo"), f.Texto("Nombre")?.Trim() is { Length: > 0 } n ? n : $"Activo {f.Entero("IdActivo")}"), _idSociedad));
        await _vm.AlMostrar();
    }

    public Task<bool> GuardarAsync()
    {
        _vm.AlOcultar();
        return Task.FromResult(true);
    }

    public void Descartar() { }
}
