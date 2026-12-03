using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Asientos;

/// <summary>
/// Parámetros y tablas › Contabilidad e IVA › «Cuentas fiscales del trimestre» (contabilidad/asientos 2026-11-29 10:30): enseña, de solo consulta,
/// las cuentas fiscales que bloquean un trimestre cerrado (<see cref="ReglasAsiento.DetalleCuentasFiscalesTrimestre"/>), con su modelo,
/// el motivo, su nombre y sus subcuentas en el plan del ejercicio de trabajo y el trimestre activo. La lista la fija el programa: no se edita.
/// </summary>
public sealed class ProveedorCuentasFiscales(IBaseDatos bd) : ProveedorBase
{
    public const string ClaveMantenimiento = "cuentasfiscales";

    public override string Clave => ClaveMantenimiento;
    public override string Titulo => "Cuentas fiscales del trimestre";
    public override string Categoria => "Catálogos";
    public override string Finalidad =>
        "Las cuentas que bloquean un trimestre cerrado: un asiento fechado antes del trimestre activo que lleve alguna de ellas no se crea, cambia ni borra, " +
        "y en sus apuntes no se cambia directamente la subcuenta. Se corrige con un contra-asiento en el trimestre activo.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Ejercicio;
    public override string NombreRegistro => "cuenta fiscal";
    public override string? MotivoSoloConsulta =>
        "la lista la fija el programa, porque cambiarla exige revisar qué declaraciones presentadas afecta.";
    public override IReadOnlyList<string> Sinonimos => ["fiscal", "trimestre cerrado", "bloqueo", "303", "111", "115", "472", "477", "4751", "640", "iva", "retenciones"];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Prefijo", "Prefijo", TipoCampo.Codigo) { SoloLectura = true, Ancho = "xs",
            Ayuda = "Principio del código de cuenta: toda subcuenta que empieza así es fiscal (4751 incluye la 4751000, la 4751001…)." },
        new("Cuenta", "Cuenta") { SoloLectura = true, Ancho = "l",
            Ayuda = "Nombre de la cuenta con ese código exacto en el plan del ejercicio de trabajo; vacío si el plan no la tiene." },
        new("Modelos", "Modelo", TipoCampo.Codigo) { SoloLectura = true, Ancho = "s",
            Ayuda = "La declaración trimestral que recoge lo que pasa por esta cuenta y que ya puede estar presentada." },
        new("Motivo", "Por qué es fiscal", TipoCampo.TextoLargo) { SoloLectura = true, Ancho = "f",
            Ayuda = "Qué parte de la declaración sale de esta cuenta, y por eso no se toca en un trimestre cerrado." },
        new("Trimestre", "Trimestre activo", TipoCampo.TextoLargo) { SoloLectura = true, Ancho = "f",
            Ayuda = "El trimestre activo del ejercicio de trabajo (Parámetros y tablas › Ejercicios): los asientos con estas cuentas fechados antes de él están bloqueados." },
        new("Subcuentas", "Subcuentas en este ejercicio", TipoCampo.TextoLargo) { SoloLectura = true, Ancho = "f",
            Ayuda = "Las subcuentas del plan del ejercicio de trabajo que empiezan por el prefijo: las que quedan bloqueadas en un trimestre cerrado." },
    ];

    /// <summary>La lista es estrecha: el motivo va solo en la ficha, para que el nombre de la cuenta se lea entero.</summary>
    public override IReadOnlyList<ColumnaLista> Columnas =>
        [new("Prefijo", "Prefijo", 60), new("Cuenta", "Cuenta"), new("Modelos", "Modelo", 75)];

    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) => bd.EjecutarAsync(async s =>
    {
        var plan = await s.ConsultarAsync("SELECT Codigo, Nombre FROM CuentasContables WHERE IdSociedadEjercicio = ? ORDER BY Codigo",
            f => new CuentaPlan(f.Texto("Codigo")?.Trim() ?? "", f.Texto("Nombre")?.Trim() ?? ""), c.Trabajo.IdSociedadEjercicio);
        var valor = await s.EscalarAsync("SELECT TrimestreActivo FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?", c.Trabajo.IdSociedadEjercicio);
        int? activo = valor is null or DBNull ? null : Convert.ToInt32(valor, CultureInfo.InvariantCulture);
        return Filas(plan, activo, c.Trabajo.Ejercicio);
    });

    /// <summary>
    /// Una fila por cuenta fiscal del trimestre, en el orden de <see cref="ReglasAsiento.DetalleCuentasFiscalesTrimestre"/>, con el nombre y las
    /// subcuentas de <paramref name="plan"/> y el texto del trimestre activo (<paramref name="trimestreActivo"/>, 1 a 4; otro valor: sin configurar).
    /// </summary>
    public static IReadOnlyList<RegistroMantenimiento> Filas(IReadOnlyList<CuentaPlan> plan, int? trimestreActivo, int ejercicio)
    {
        var trimestre = TextoTrimestre(trimestreActivo, ejercicio);
        return ReglasAsiento.DetalleCuentasFiscalesTrimestre.Select(f =>
        {
            var subcuentas = plan.Where(p => p.Codigo.Length > f.Prefijo.Length && p.Codigo.StartsWith(f.Prefijo, StringComparison.Ordinal)
                && p.Codigo.Length >= 7).ToList();
            return new RegistroMantenimiento(f.Prefijo, new Dictionary<string, object?>
            {
                ["Prefijo"] = f.Prefijo,
                ["Cuenta"] = plan.FirstOrDefault(p => p.Codigo == f.Prefijo)?.Nombre,
                ["Modelos"] = f.Modelos,
                ["Motivo"] = f.Motivo,
                ["Trimestre"] = trimestre,
                ["Subcuentas"] = subcuentas.Count == 0
                    ? $"El plan del ejercicio {ejercicio} no tiene subcuentas {f.Prefijo}."
                    : string.Join(Environment.NewLine, subcuentas.Select(p => $"{p.Codigo}  {p.Nombre}")),
            });
        }).ToList();
    }

    /// <summary>Qué bloquea el trimestre activo del ejercicio, como lo aplica el motor de asientos.</summary>
    public static string TextoTrimestre(int? trimestreActivo, int ejercicio) => trimestreActivo is int t and >= 1 and <= 4
        ? t == 1
            ? $"1.º trimestre de {ejercicio}: ningún trimestre del ejercicio está cerrado todavía."
            : $"{t}.º trimestre de {ejercicio}: están bloqueados los asientos con estas cuentas fechados antes del {TrimestreContable.Inicio(ejercicio, t):dd/MM/yyyy}."
        : $"El ejercicio {ejercicio} no tiene trimestre activo: no se bloquea nada. Se configura en Parámetros y tablas › Ejercicios.";

    public override string TituloRegistro(RegistroMantenimiento r) => $"{r.Texto("Prefijo")} · {r.Texto("Cuenta") ?? "(sin cuenta en el plan)"}";

    public override string? SubtituloRegistro(RegistroMantenimiento r) => $"Modelo {r.Texto("Modelos")}";

    public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<RegistroMantenimiento>.Fallo(new Error("CuentasFiscales.SoloConsulta",
            "Las cuentas fiscales del trimestre no se cambian desde aquí: " + MotivoSoloConsulta, registro.Texto("Prefijo"), null,
            "No hace falta guardar nada: la lista es solo de consulta. Si crees que falta o sobra una cuenta, copia este aviso y pásalo a quien te da soporte.")));
}
