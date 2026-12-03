using ProConta.Mantenimiento.Atajos;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Controles;

namespace ProConta.Mantenimiento.UI.Atajos;

/// <summary>
/// Parámetros y tablas › General › «Atajos de teclado» (plataforma/atajos-de-teclado y plataforma/mantenimiento 2026-11-29 10:30): proveedor de
/// ámbito global con vista propia (<see cref="EditorAtajosVM"/>). Las teclas son comunes a todos los operadores y se guardan en AtajosTeclado.
/// Respeta MANTENIMIENTO.EDITAR y el perfil de consulta como los demás proveedores. También se abre desde la ayuda de teclado (F1).
/// </summary>
public sealed class ProveedorAtajosTeclado(IAlmacenAtajos almacen, CatalogoAtajos? catalogo = null) : ProveedorBase, IProveedorConVistaPropia
{
    public const string ClaveProveedor = "atajos";

    public override string Clave => ClaveProveedor;
    public override string Titulo => "Atajos de teclado";
    public override string Categoria => "General";
    public override string Finalidad =>
        "Las teclas de las operativas de todo el programa. Son comunes a todos los operadores y se aplican al guardar, sin salir de ProContaVF. " +
        "Los menús, los botones y sus tooltips muestran la tecla que haya aquí.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Compartido;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "atajo";
    public override IReadOnlyList<string> Sinonimos => ["atajos", "teclas", "teclado", "accesos directos", "shortcuts", "combinaciones", "f1", "ctrl"];
    public override IReadOnlyList<CampoMantenimiento> Campos => [];
    public override IReadOnlyList<ColumnaLista> Columnas => [];

    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);

    public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<RegistroMantenimiento>.Fallo(new Error("Atajos.VistaPropia", "Los atajos no se guardan desde esta lista.", null,
            "Los atajos de teclado tienen su propio editor.", "Cámbialos y guárdalos en el editor de atajos que se abre en esta misma pantalla.")));

    public IEditorMantenimiento CrearEditor(ContextoMantenimiento contexto, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar) =>
        new EditorAtajosVM(catalogo ?? CatalogoAtajos.Actual, almacen, avisar, preguntar);
}
