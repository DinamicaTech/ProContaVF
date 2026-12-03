using System.ComponentModel;
using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.CentrosCoste;

/// <summary>
/// Parámetros y tablas › Contabilidad e IVA › «Centros de coste» (contabilidad/centros-coste/mantenimiento 2026-12-02 19:42): la pantalla
/// del árbol y la ficha (<see cref="CentrosCosteVM"/>) como vista propia de la pantalla genérica de mantenimiento, igual que Atajos de teclado
/// o Reglas de venta. Los datos, las reglas y el permiso propio (MAESTROS.CENTROS_COSTE) son los del servicio de centros de coste.
/// </summary>
public sealed class ProveedorCentrosCoste(ContextoCentrosCoste contexto, IDialogosCentrosCoste dialogos) : ProveedorBase, IProveedorConVistaPropia
{
    public const string ClaveProveedor = "centroscoste";

    public override string Clave => ClaveProveedor;
    public override string Titulo => "Centros de coste";
    public override string Categoria => "Contabilidad e IVA";
    public override string Finalidad =>
        "El árbol de centros de coste de la empresa: crear, editar, mover a otro padre (con recodificación), dar de baja, reactivar y eliminar. " +
        "Cada centro tiene su actividad de IVA propia o la hereda de su padre, y la ficha dice dónde se usa.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    /// <summary>La vista tiene su propio «Nuevo centro…»: el «Nuevo…» genérico no se enseña.</summary>
    public override bool PermiteAlta => false;
    /// <summary>Se da de baja y se elimina desde el clic derecho de la propia vista.</summary>
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "centro de coste";
    public override IReadOnlyList<string> Sinonimos => ["centros", "centro de coste", "centros de coste", "departamentos", "proyectos", "analítica", "imputación"];
    public override IReadOnlyList<CampoMantenimiento> Campos => [];
    public override IReadOnlyList<ColumnaLista> Columnas => [];

    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);

    public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<RegistroMantenimiento>.Fallo(new Error("CentrosCoste.VistaPropia", "No he guardado el centro de coste por esta vía.", null, "Los centros de coste se guardan desde su propia pantalla, no desde el formulario genérico.", "Haz el cambio en Parámetros y tablas › Contabilidad e IVA › Centros de coste y guárdalo allí con Ctrl+G.")));

    public IEditorMantenimiento CrearEditor(ContextoMantenimiento mantenimiento, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar) =>
        new EditorCentrosCosteVM(new CentrosCosteVM(
            contexto with { IdSociedad = mantenimiento.Trabajo.IdSociedad, RazonSocial = mantenimiento.RazonSocial, Avisar = avisar }, dialogos) { EnParametros = true });
}

/// <summary>Adapta <see cref="CentrosCosteVM"/> al editor de vista propia de Parámetros y tablas: Ctrl+G, cambios sin guardar y descartar.</summary>
public sealed class EditorCentrosCosteVM : IEditorMantenimiento
{
    private readonly CentrosCosteVM _vm;

    public EditorCentrosCosteVM(CentrosCosteVM vm)
    {
        _vm = vm;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CentrosCosteVM.TieneCambios))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TieneCambios)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TextoCambios)));
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public CentrosCosteVM Pantalla => _vm;
    public object Vista => _vm.Vista;
    public bool TieneCambios => _vm.TieneCambios;
    public string TextoCambios => _vm.TieneCambios ? "La ficha tiene cambios sin guardar" : "Sin cambios";
    public IReadOnlyList<string> DescribirCambios() => _vm.DescribirCambios();

    /// <summary>El permiso propio de centros de coste lo comprueba el servicio en cada operación; el de Parámetros y tablas no lo cambia.</summary>
    public Task CargarAsync(bool soloLectura) => _vm.CargarAsync();

    public Task<bool> GuardarAsync() => _vm.GuardarAsync();
    public void Descartar() => _vm.Descartar();
}
