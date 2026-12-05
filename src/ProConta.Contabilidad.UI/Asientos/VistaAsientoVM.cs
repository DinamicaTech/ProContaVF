using System.Windows.Input;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.ListaAsientos;
using ProConta.Contabilidad.Mayor;
using ProConta.Contabilidad.UI.Diario;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;

namespace ProConta.Contabilidad.UI.Asientos;

/// <summary>Cómo se tiñe un dato del pie de la vista del asiento.</summary>
public enum TonoDatoAsiento { Normal, Apagado, Ok, Aviso, Error }

/// <summary>Un apunte en su lado (Debe o Haber): la subcuenta y su nombre arriba, el concepto debajo y el importe a la derecha.</summary>
public sealed record ApunteVistaAsiento(int Orden, string Cuenta, string Nombre, string Concepto, string? Documento, decimal Valor)
{
    public string Importe => Formatos.Numero(Valor);
    public string Ayuda => $"Apunte {Orden} · {Cuenta} {Nombre}\n{Concepto}" + (Documento is { Length: > 0 } d ? $"\nDocumento {d}" : "");
}

/// <summary>Un dato del pie: etiqueta apagada, valor en tinta y, si lo tiene, un enlace (p. ej. «ver el lote»).</summary>
public sealed record DatoPieAsiento(string Etiqueta, string Valor, string? Ayuda = null, TonoDatoAsiento Tono = TonoDatoAsiento.Normal, string? TextoAccion = null, ICommand? Accion = null)
{
    public bool TieneEtiqueta => Etiqueta.Length > 0;
    public bool TieneAccion => Accion is not null;
}

/// <summary>
/// La vista común de un asiento, «Debe y Haber enfrentados» (contabilidad/pantalla-de-asientos 2026-12-05 09:28 y 09:34): la usan el panel
/// del asiento elegido de la pantalla Asientos y la ventana «Ver asiento». Es de solo lectura; las acciones son las de la pantalla que la enseña.
/// </summary>
public sealed class VistaAsientoVM
{
    private VistaAsientoVM(int id, string tipo, string? origenTipo, string descripcion, DateTime fecha, IEnumerable<ApunteVistaAsiento> debe, IEnumerable<ApunteVistaAsiento> haber)
    {
        IdAsiento = id;
        Tipo = tipo;
        ColorTipo = origenTipo ?? "";
        Descripcion = descripcion;
        Fecha = Formatos.Fecha(fecha);
        Debe = debe.ToList();
        Haber = haber.ToList();
        var td = Debe.Sum(x => x.Valor);
        var th = Haber.Sum(x => x.Valor);
        TotalDebe = Formatos.Numero(td);
        TotalHaber = Formatos.Numero(th);
        Cuadrado = td == th;
    }

    public int IdAsiento { get; }
    public string Titulo => $"Asiento {IdAsiento}";
    /// <summary>Texto de la pastilla: el proceso o el origen.</summary>
    public string Tipo { get; }
    /// <summary>Origen del Diario que da el color a la pastilla (Ventas, Compras, Bancos, Nóminas, Manual…).</summary>
    public string ColorTipo { get; }
    public string Descripcion { get; }
    public string Fecha { get; }
    public IReadOnlyList<ApunteVistaAsiento> Debe { get; }
    public IReadOnlyList<ApunteVistaAsiento> Haber { get; }
    public string TotalDebe { get; }
    public string TotalHaber { get; }
    public bool Cuadrado { get; }
    /// <summary>Avisos en rojo bajo la cabecera (marcado para revisar, fecha en otro trimestre).</summary>
    public IReadOnlyList<string> Avisos { get; private init; } = [];
    /// <summary>Bloqueo por periodo (ejercicio o trimestre cerrado), en una nota informativa.</summary>
    public string? Bloqueo { get; private init; }
    public bool HayBloqueo => Bloqueo is not null;
    public IReadOnlyList<DatoPieAsiento> Pie { get; private init; } = [];

    /// <summary>Doble clic en un apunte: la pantalla decide qué hace con su subcuenta (la ventana «Ver asiento» abre su mayor).</summary>
    public ICommand? AbrirCuenta { get; init; }

    /// <summary>La vista de un asiento del Diario con su historial de cambios (del más reciente al más antiguo).</summary>
    public static VistaAsientoVM De(AsientoDiario a, IReadOnlyList<CambioFichaDiario> cambios, Action? verLote = null)
    {
        static ApunteVistaAsiento Apunte(ApunteDiario p, decimal valor) => new(p.Orden, p.Cuenta, p.NombreCuenta, p.Concepto, p.Documento, valor);
        var avisos = new List<string>();
        if (a.Revision == EstadoRevision.ParaRevisar)
            avisos.Add($"⚑ {a.ParaRevisarPor} lo marcó para revisar" + (a.ParaRevisarEl is { } p ? $" el {FechaHora(p)}" : "") + (a.NotaParaRevisar is { } n ? $": «{n}»." : "."));
        if (CalculadoraAsientos.FechaEnOtroTrimestre(a))
            avisos.Add($"Grabado el {(a.GrabadoEl is { } g ? Formatos.Fecha(g) : "—")} con fecha contable del {Formatos.Fecha(a.Fecha)}, que es de un trimestre anterior. "
                       + "Comprueba que no afecta a un modelo ya presentado.");

        var pie = new List<DatoPieAsiento> { Cuadre(a.TotalDebe, a.TotalHaber) };
        // El origen de un automático ya dice su lote (proceso y ejecución): «ver el lote» va junto a él.
        var conLote = CalculadoraAsientos.Lote(a) is { Length: > 0 } && verLote is not null;
        pie.Add(new("Origen", a.Referencia ?? ("Hecho a mano" + (a.Plantilla is { } pl ? $" con la plantilla «{pl}»" : "")),
            a.EsAutomatico ? "Módulo, proceso y ejecución (lote) que grabaron el asiento" : null, TonoDatoAsiento.Normal,
            conLote ? "ver el lote" : null, conLote ? new ComandoDelegado(verLote!) : null));
        pie.Add(new("Grabado", (a.GrabadoEl is { } gr ? FechaHora(gr) : "—") + (a.OperadorCreacion is { Length: > 0 } o ? $" · {o}" : "")));
        pie.Add(Revision(a));
        if (a.CorregidoAMano) pie.Add(new("", "✎ corregido a mano", "Asiento automático con cuentas o importes corregidos a mano"));
        if (a.Notas is { } notas) pie.Add(new("Notas", notas));
        if (UltimoCambio(cambios, a.ModificadoEl, a.OperadorModificacion) is { } u) pie.Add(u);

        return new VistaAsientoVM(a.IdAsiento, CalculadoraAsientos.Tipo(a), a.Origen, a.Descripcion, a.Fecha,
            a.Apuntes.Where(x => x.Debe != 0).Select(x => Apunte(x, x.Debe)), a.Apuntes.Where(x => x.Haber != 0).Select(x => Apunte(x, x.Haber)))
        {
            Avisos = avisos,
            Bloqueo = a.BloqueoPeriodo is { } b ? "🔒 " + b : null,
            Pie = pie,
        };
    }

    /// <summary>
    /// La vista de un asiento leído por el Mayor (ventana «Ver asiento»): con <see cref="AsientoMayor.Completo"/>, la misma que en la pantalla
    /// Asientos; sin él (fuentes de prueba o asiento no contabilizado), con lo que trae el Mayor.
    /// </summary>
    public static VistaAsientoVM De(AsientoMayor a, IReadOnlyList<CambioFichaDiario> cambios, ICommand? abrirCuenta = null)
    {
        if (a.Completo is { } completo)
        {
            var v = De(completo, cambios);
            return new VistaAsientoVM(v.IdAsiento, v.Tipo, v.ColorTipo, v.Descripcion, completo.Fecha, v.Debe, v.Haber)
            {
                Avisos = v.Avisos, Bloqueo = v.Bloqueo, Pie = v.Pie, AbrirCuenta = abrirCuenta,
            };
        }
        static ApunteVistaAsiento Apunte(LineaAsientoMayor l, decimal valor) => new(l.Orden, l.Cuenta, l.NombreCuenta, l.Concepto, l.Documento, valor);
        var pie = new List<DatoPieAsiento> { Cuadre(a.TotalDebe, a.TotalHaber), new("Origen", a.EsAutomatico ? a.Origen ?? "Proceso automático" : "Hecho a mano") };
        if (a.GrabadoEl is { } g) pie.Add(new("Grabado", FechaHora(g) + (a.GrabadoPor is { Length: > 0 } o ? $" · {o}" : "")));
        if (!string.IsNullOrWhiteSpace(a.Notas)) pie.Add(new("Notas", a.Notas.Trim()));
        if (UltimoCambio(cambios, a.ModificadoEl, a.ModificadoPor) is { } u) pie.Add(u);
        return new VistaAsientoVM(a.IdAsiento, a.TextoTipo, a.EsAutomatico ? "" : OrigenesDiario.Manual, a.Descripcion, a.Fecha,
            a.Lineas.Where(l => l.Debe != 0).Select(l => Apunte(l, l.Debe)), a.Lineas.Where(l => l.Haber != 0).Select(l => Apunte(l, l.Haber)))
        {
            Pie = pie, AbrirCuenta = abrirCuenta,
        };
    }

    private static string FechaHora(DateTime f) => f.ToString("dd/MM/yyyy HH:mm", Formatos.Cultura);

    private static DatoPieAsiento Cuadre(decimal debe, decimal haber) => debe == haber
        ? new("", "✓ Cuadrado", "El total del Debe es igual al del Haber", TonoDatoAsiento.Ok)
        : new("", $"Descuadre de {Formatos.Importe(debe - haber)}", "El total del Debe no es igual al del Haber", TonoDatoAsiento.Error);

    private static DatoPieAsiento Revision(AsientoDiario a) => a.Revision switch
    {
        EstadoRevision.Revisado => new("", $"✓ Revisado {(a.RevisadoEl is { } r ? FechaHora(r) : "")} · {a.RevisadoPor}".Replace("  ", " "), CalculadoraAsientos.TextoRevision(a), TonoDatoAsiento.Ok),
        EstadoRevision.ParaRevisar => new("", "⚑ Para revisar", CalculadoraAsientos.TextoRevision(a), TonoDatoAsiento.Aviso),
        EstadoRevision.RevisadoDeEntrada => new("", "No necesita revisión", "Automático que nadie ha tocado: cuenta como revisado de entrada", TonoDatoAsiento.Apagado),
        _ => new("", "Sin revisar", CalculadoraAsientos.TextoRevision(a)),
    };

    /// <summary>El cambio más reciente, con todos los cambios en su ayuda; sin historial, la última modificación si la hay.</summary>
    private static DatoPieAsiento? UltimoCambio(IReadOnlyList<CambioFichaDiario> cambios, DateTime? modificadoEl, string? modificadoPor)
    {
        if (cambios.Count > 1 || cambios.Count == 1 && cambios[0].Texto != "Alta del asiento")
        {
            var u = cambios.MaxBy(c => c.FechaHora)!;
            var todos = string.Join("\n", cambios.OrderByDescending(c => c.FechaHora).Select(c => $"{c.Cuando} · {c.Operador} · {c.Texto}"));
            return new("Último cambio", $"{u.Texto} · {u.Cuando}" + (u.Operador.Length > 0 ? $" · {u.Operador}" : ""), "Cambios del asiento:\n" + todos);
        }
        return modificadoEl is { } m ? new("Modificado", FechaHora(m) + (modificadoPor is { Length: > 0 } o ? $" · {o}" : "")) : null;
    }
}
