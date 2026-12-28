using ProConta.Inicio.CierreMensual;
using ProConta.Inicio.Salud;
using ProConta.Nucleo.Auditoria;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Inicio.UI.CierreMensual;

/// <summary>
/// Lo que necesita la pantalla Cierre mensual (contabilidad/procesos/cierre-mensual): el servicio, la sociedad y el ejercicio de trabajo, quién
/// trabaja y cómo abrir la pantalla de cada punto (las mismas acciones que la Salud de Inicio, más las que llevan el periodo).
/// </summary>
public sealed record ContextoCierreMensual(ServicioCierreMensual Servicio, string IdSociedad, int Ejercicio, string RazonSocial, Actor Actor, AccionesInicio Acciones,
    Action<string> Avisar)
{
    /// <summary>Contabilidad › Liquidación de IVA en un trimestre (1 a 4).</summary>
    public Action<int>? AbrirLiquidacionTrimestre { get; init; }

    /// <summary>Contabilidad › Diario con esos asientos («Ver en el Diario» de un mes cambiado tras revisar).</summary>
    public Func<IReadOnlyList<int>, Task>? VerEnDiario { get; init; }

    /// <summary>Activa la pestaña Inicio (el punto «Sin avisos graves de Salud»).</summary>
    public Action? AbrirSalud { get; init; }
}

/// <summary>Diálogos del cierre mensual (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosCierreMensual : IDialogosBase
{
    /// <summary>Pide el motivo para dar por bueno un punto; null si se cancela.</summary>
    string? PedirNota(string titulo, string explicacion);
}

/// <summary>La pestaña Contabilidad › Cierre mensual (una sola) dentro del contenedor.</summary>
public sealed class ModuloCierreMensual(ContextoCierreMensual contexto, IAnfitrionPestanas anfitrion, IDialogosCierreMensual dialogos)
{
    private PantallaCierreMensualVM? _pantalla;

    internal ContextoCierreMensual Contexto => contexto;
    internal IDialogosCierreMensual Dialogos => dialogos;

    /// <summary>Abre (o activa) la pantalla y vuelve a calcular la lista; con un mes (1 a 12), lo deja elegido (la línea de Inicio).</summary>
    public void Abrir(int? mes = null)
    {
        if (_pantalla is null)
        {
            _pantalla = new PantallaCierreMensualVM(this);
            anfitrion.Abrir(_pantalla);
        }
        else anfitrion.Activar(_pantalla);
        if (mes is >= 1 and <= 12) _pantalla.Elegir(mes.Value);
        _ = _pantalla.CargarAsync();
    }

    internal void PantallaCerrada() => _pantalla = null;

    /// <summary>La acción que abre la pantalla de un punto en un mes; null si no hay pantalla que abrir.</summary>
    internal Action? Accion(PuntoMes p)
    {
        var d = p.Pantalla;
        if (p.Definicion.Punto == PuntoCierre.Salud) return contexto.AbrirSalud;
        if (d.Pantalla == PantallaSalud.LiquidacionIva && contexto.AbrirLiquidacionTrimestre is { } liq && int.TryParse(d.Periodo, out var q)) return () => liq(q);
        return SaludVM.AccionDe(contexto.Acciones, d);
    }
}
