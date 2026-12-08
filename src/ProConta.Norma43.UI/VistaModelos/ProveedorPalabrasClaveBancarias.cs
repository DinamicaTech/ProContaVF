using System.ComponentModel;
using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Norma43.UI.Vistas;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>
/// Parámetros y tablas › Cobros y pagos › «Palabras clave bancarias» (norma43/asignacion-cuentas/mantenimiento): la lista con lo que hace cada
/// palabra clave (líneas asignadas, pendientes, variabilidad, solapes) como vista propia de la pantalla genérica, igual que Centros de coste.
/// Los cambios se guardan al momento desde los diálogos de la propia vista; no hay nada pendiente de Ctrl+G.
/// </summary>
public sealed class ProveedorPalabrasClaveBancarias(Func<ContextoMantenimiento, Action<string>, PalabrasClaveBancariasVM> crear) : ProveedorBase, IProveedorConVistaPropia
{
    public const string ClaveProveedor = "palabrasclavebancarias";

    public override string Clave => ClaveProveedor;
    public override string Titulo => "Palabras clave bancarias";
    public override string Categoria => "Cobros y pagos";
    public override string Finalidad =>
        "Las reglas que dan la cuenta de destino a los movimientos del banco (Norma 43): cuántas líneas asignó cada una, con cuántas encaja hoy, " +
        "si sus conceptos son variados o se solapa con otra. Desde aquí se corrigen, se aplican a las pendientes, se desactivan y se borran; " +
        "se crean desde una línea en Líneas N43.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    /// <summary>Se crean desde una línea en Líneas N43 (seleccionando el trozo del concepto): el «Nuevo…» genérico no se enseña.</summary>
    public override bool PermiteAlta => false;
    /// <summary>Se desactivan y se borran desde el clic derecho de la propia vista.</summary>
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "palabra clave";
    public override IReadOnlyList<string> Sinonimos =>
        ["clave", "claves", "palabras clave", "palabra clave", "N43", "norma 43", "norma43", "bancos", "banco", "reglas", "asignación de cuentas", "conceptos"];
    public override IReadOnlyList<CampoMantenimiento> Campos => [];
    public override IReadOnlyList<ColumnaLista> Columnas => [];

    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);

    public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<RegistroMantenimiento>.Fallo(new Error("PalabrasClave.VistaPropia", "No he guardado la palabra clave por esta vía.", null,
            "Las palabras clave se guardan desde su propia pantalla, no desde el formulario genérico.",
            "Haz el cambio en Parámetros y tablas › Cobros y pagos › Palabras clave bancarias con «Corregir…» (F2).")));

    public IEditorMantenimiento CrearEditor(ContextoMantenimiento mantenimiento, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar)
    {
        var vm = crear(mantenimiento, avisar);
        vm.Vista ??= new VistaPalabrasClaveBancarias { DataContext = vm };
        return new EditorPalabrasClaveBancarias(vm);
    }
}

/// <summary>Adapta <see cref="PalabrasClaveBancariasVM"/> al editor de vista propia: cada acción se guarda al momento, así que nunca hay cambios pendientes.</summary>
public sealed class EditorPalabrasClaveBancarias(PalabrasClaveBancariasVM vm) : IEditorMantenimiento
{
    public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }

    public PalabrasClaveBancariasVM Pantalla => vm;
    public object Vista => vm.Vista!;
    public bool TieneCambios => false;
    public string TextoCambios => "Los cambios se guardan al momento";
    public IReadOnlyList<string> DescribirCambios() => [];

    /// <summary>Sin permiso de edición de Parámetros y tablas se ve todo, pero corregir, aplicar, activar y borrar quedan en gris con el motivo.</summary>
    public Task CargarAsync(bool soloLectura)
    {
        vm.SoloLectura = soloLectura;
        return vm.CargarAsync();
    }

    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
}
