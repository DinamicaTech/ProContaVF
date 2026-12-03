using ProConta.Contabilidad.Plantillas;
using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.Plantillas;

/// <summary>
/// Parámetros y tablas › Contabilidad e IVA › «Plantillas de asiento» (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44):
/// proveedor con vista propia (<see cref="EditorPlantillasVM"/>). Comunes a todas las empresas y las propias de la de trabajo; escribir exige
/// MANTENIMIENTO.EDITAR. «Editar esta plantilla…» del asiento manual y del asistente de corrección llega aquí con <see cref="PedirPlantilla"/>.
/// </summary>
public sealed class ProveedorPlantillasAsiento(IAlmacenPlantillas almacen, IDialogosPlantillas dialogos, AccionesPlantillas? acciones = null)
    : ProveedorBase, IProveedorConVistaPropia
{
    public const string ClaveProveedor = "plantillasasiento";

    private EditorPlantillasVM? _editor;
    private int? _pendiente;

    public override string Clave => ClaveProveedor;
    public override string Titulo => "Plantillas de asiento";
    public override string Categoria => "Contabilidad e IVA";
    public override string Finalidad =>
        "Las guías del asiento manual y las correcciones del Mayor: qué datos piden, qué asientos proponen y un ejemplo con su vista previa. " +
        "Las de sistema (la nómina) solo se ven.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Compartido;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "plantilla";
    public override IReadOnlyList<string> Sinonimos =>
        ["plantillas", "plantilla de asiento", "asientos tipo", "asiento tipo", "guías", "correcciones", "anular asiento", "fórmulas", "asistente de corrección"];
    public override IReadOnlyList<CampoMantenimiento> Campos => [];
    public override IReadOnlyList<ColumnaLista> Columnas => [];

    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);

    public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<RegistroMantenimiento>.Fallo(new Error("Plantillas.VistaPropia", "No he guardado la plantilla por esta vía.", null, "Las plantillas de asiento se guardan desde su propia pantalla, no desde el formulario genérico.", "Haz el cambio en Parámetros y tablas › Contabilidad e IVA › Plantillas de asiento y guárdalo allí.")));

    public IEditorMantenimiento CrearEditor(ContextoMantenimiento contexto, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar)
    {
        _editor = new EditorPlantillasVM(almacen, contexto, avisar, preguntar, dialogos, acciones);
        if (_pendiente is int id) { _pendiente = null; _ = _editor.ElegirPorIdAsync(id); }
        return _editor;
    }

    /// <summary>Al abrir el mantenimiento (o si ya está abierto), deja elegida esta plantilla.</summary>
    public void PedirPlantilla(int idPlantilla)
    {
        if (_editor is null) _pendiente = idPlantilla;
        else _ = _editor.ElegirPorIdAsync(idPlantilla);
    }
}
