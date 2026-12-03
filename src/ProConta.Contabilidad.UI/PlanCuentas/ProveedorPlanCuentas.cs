using System.ComponentModel;
using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.PlanCuentas;

/// <summary>
/// Parámetros y tablas › Contabilidad e IVA › «Plan de cuentas» (contabilidad/cuenta-contable/mantenimiento 2026-12-02 19:51): el árbol y la ficha
/// (<see cref="PlanCuentasVM"/>) como vista propia de la pantalla genérica de mantenimiento, igual que Centros de coste. Trabaja sobre el ejercicio de trabajo
/// y usa el permiso de editar Parámetros y tablas: sin él, solo consulta.
/// </summary>
public sealed class ProveedorPlanCuentas(ContextoPlanCuentas contexto, IDialogosPlanCuentas dialogos) : ProveedorBase, IProveedorConVistaPropia
{
    public const string ClaveProveedor = "plancuentas";

    public override string Clave => ClaveProveedor;
    public override string Titulo => "Plan de cuentas";
    public override string Categoria => "Contabilidad e IVA";
    public override string Finalidad =>
        "El plan de cuentas del ejercicio de trabajo en árbol, con su saldo, sus apuntes y su último apunte: dar de alta cuentas, cambiar nombre, descripción y centro " +
        "de coste, dar de baja, reactivar, eliminar las que no se usan desde hace 5 años, y cambiar el código de una subcuenta o fusionarla con otra.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Ejercicio;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    /// <summary>La vista tiene su propio «Nueva cuenta…»: el «Nuevo…» genérico no se enseña.</summary>
    public override bool PermiteAlta => false;
    /// <summary>Se da de baja y se elimina desde el clic derecho de la propia vista.</summary>
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "cuenta";
    public override IReadOnlyList<string> Sinonimos => ["cuentas", "subcuentas", "plan contable", "plan general contable", "PGC", "cuenta contable", "fusionar cuentas", "cambiar código"];
    public override IReadOnlyList<CampoMantenimiento> Campos => [];
    public override IReadOnlyList<ColumnaLista> Columnas => [];

    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);

    public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<RegistroMantenimiento>.Fallo(new Error("PlanCuentas.VistaPropia", "No he guardado la cuenta por esta vía.", null, "El plan de cuentas se guarda desde su propia pantalla, no desde el formulario genérico.", "Haz el cambio en Parámetros y tablas › Contabilidad e IVA › Plan de cuentas y guárdalo allí.")));

    public IEditorMantenimiento CrearEditor(ContextoMantenimiento mantenimiento, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar) =>
        new EditorPlanCuentasVM(new PlanCuentasVM(
            contexto with { Trabajo = mantenimiento.Trabajo, RazonSocial = mantenimiento.RazonSocial, Actor = mantenimiento.Actor, Avisar = avisar }, dialogos) { EnParametros = true });
}

/// <summary>Adapta <see cref="PlanCuentasVM"/> al editor de vista propia de Parámetros y tablas: Ctrl+G, cambios sin guardar, descartar y solo consulta.</summary>
public sealed class EditorPlanCuentasVM : IEditorMantenimiento
{
    private readonly PlanCuentasVM _vm;

    public EditorPlanCuentasVM(PlanCuentasVM vm)
    {
        _vm = vm;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(PlanCuentasVM.TieneCambios))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TieneCambios)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TextoCambios)));
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public PlanCuentasVM Pantalla => _vm;
    public object Vista => _vm.Vista;
    public bool TieneCambios => _vm.TieneCambios;
    public string TextoCambios => _vm.TieneCambios ? "La ficha tiene cambios sin guardar" : "Sin cambios";
    public IReadOnlyList<string> DescribirCambios() => _vm.DescribirCambios();

    /// <summary>Sin el permiso de editar Parámetros y tablas, la vista es de solo consulta (2026-12-02 19:51).</summary>
    public Task CargarAsync(bool soloLectura) => _vm.CargarAsync(soloLectura);

    public Task<bool> GuardarAsync() => _vm.GuardarAsync();
    public void Descartar() => _vm.Descartar();
}
