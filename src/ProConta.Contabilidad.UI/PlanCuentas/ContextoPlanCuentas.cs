using ProConta.Contabilidad.Cuentas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.PlanCuentas;

/// <summary>Contexto de la pantalla del plan de cuentas (Parámetros y tablas › Contabilidad e IVA) y lo que abre fuera de ella (lo conecta el contenedor).</summary>
public sealed record ContextoPlanCuentas(IMantenimientoPlanCuentas Servicio, ContextoSociedadEjercicio Trabajo, string RazonSocial, Actor Actor, Action<string> Avisar)
{
    /// <summary>Abre el Mayor de esas subcuentas en el ejercicio de trabajo.</summary>
    public Action<IReadOnlyList<string>>? AbrirMayor { get; init; }
}

/// <summary>Diálogos de la pantalla (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosPlanCuentas
{
    /// <summary>«Nueva cuenta…» y «Nueva subcuenta aquí…»: true si se ha dado de alta (el VM guarda la cuenta).</summary>
    bool Nueva(NuevaCuentaVM nueva);

    /// <summary>«Cambiar código…» (o fusionar): true si se ha hecho algo (el VM guarda el resultado).</summary>
    bool CambiarCodigo(CambioCodigoVM cambio);

    /// <summary>«Dar de baja…» y «Eliminar…»: true si se ha hecho (el VM guarda el resultado).</summary>
    bool Evaluacion(EvaluacionCuentasVM evaluacion);

    /// <summary>Devuelve el índice de la opción elegida.</summary>
    int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones);

    void Error(string titulo, string mensaje, IReadOnlyList<string>? detalles = null);
}
