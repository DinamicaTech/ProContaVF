using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Busqueda;
using ProConta.UI.Base.Controles;

namespace ProConta.Facturacion.UI.ReglasVenta;

/// <summary>
/// Parámetros y tablas › Facturación › «Reglas de venta» con su ficha propia (facturacion/reservas 2026-11-29 17:35, «Derived from usabilidad»;
/// maqueta v2 en sources/maquetas/ReglasVenta): lista agrupada por origen, frase que resume la regla y cuatro apartados. Los datos, las
/// validaciones y el guardado siguen siendo los del proveedor de la tabla (<c>ProveedorReglasVenta</c>), al que delega todo; solo cambia la
/// presentación. «Nueva regla…» va en la cabecera de la propia vista, así que el botón genérico «Nuevo…» se oculta.
/// </summary>
public sealed class ProveedorReglasVentaConVista(IProveedorMantenimiento reglas, ISelectorTerceros terceros) : IProveedorMantenimiento, IProveedorConVistaPropia
{
    public IProveedorMantenimiento Original => reglas;
    public string Clave => reglas.Clave;
    public string Titulo => reglas.Titulo;
    public string Categoria => reglas.Categoria;
    public string Finalidad =>
        "Cómo se factura lo que llega de cada origen (Airbnb, Booking, reservas directas): concepto, IVA, cliente y agrupación. " +
        "Se aplican al facturar, así que un cambio vale para todo lo que aún esté pendiente.";
    public AmbitoMantenimiento Ambito => reglas.Ambito;
    public Cardinalidad Cardinalidad => reglas.Cardinalidad;
    /// <summary>La vista tiene su propio «Nueva regla…»: el «Nuevo…» genérico no se enseña.</summary>
    public bool PermiteAlta => false;
    /// <summary>Se borra desde el clic derecho de la propia vista.</summary>
    public bool PermiteBaja => false;
    public string? MotivoSoloConsulta => reglas.MotivoSoloConsulta;
    public string NombreRegistro => reglas.NombreRegistro;
    public IReadOnlyList<string> Sinonimos => reglas.Sinonimos;
    public IReadOnlyList<GrupoCampos> Grupos => reglas.Grupos;
    public IReadOnlyList<CampoMantenimiento> Campos => reglas.Campos;
    public IReadOnlyList<ColumnaLista> Columnas => reglas.Columnas;
    public IReadOnlyList<AccionMantenimiento> Acciones => reglas.Acciones;
    public Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => reglas.ListarAsync(contexto);
    public Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento contexto) => reglas.NuevoAsync(contexto);
    public IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento registro) => reglas.Validar(registro);
    public Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) => reglas.GuardarAsync(registro, contexto);
    public Task<Resultado> EliminarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) => reglas.EliminarAsync(registro, contexto);
    public Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento contexto) => reglas.EjecutarAsync(accion, registro, contexto);
    public Task<Resultado<ResultadoAccion>> ProponerAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento contexto) => reglas.ProponerAsync(accion, registro, contexto);
    public string TituloRegistro(RegistroMantenimiento registro) => reglas.TituloRegistro(registro);
    public string? SubtituloRegistro(RegistroMantenimiento registro) => reglas.SubtituloRegistro(registro);
    public ContextoSociedadEjercicio? EjercicioDeCuentas(RegistroMantenimiento registro, ContextoMantenimiento contexto) => reglas.EjercicioDeCuentas(registro, contexto);
    public bool SoloApartados => reglas.SoloApartados;
    public string? TextoPie(RegistroMantenimiento registro) => reglas.TextoPie(registro);

    public IEditorMantenimiento CrearEditor(ContextoMantenimiento contexto, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar) =>
        new EditorReglasVentaVM(reglas, contexto, avisar, preguntar) { ElegirTercero = terceros.Elegir };
}
