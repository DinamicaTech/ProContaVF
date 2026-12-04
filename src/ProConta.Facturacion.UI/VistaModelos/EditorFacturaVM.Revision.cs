using System.Globalization;
using System.Windows.Input;
using ProConta.Facturacion.Programadas.Revision;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Línea de la programada en el apartado «Revisión IPC/IRAV» de la ficha: su marca «Revisa».</summary>
public sealed class LineaRevisaVM(EditorFacturaVM editor, LineaFacturaVM linea) : ModeloVista
{
    public string Concepto => string.IsNullOrWhiteSpace(linea.Datos.Nombre) ? "(sin concepto)" : linea.Datos.Nombre;
    public string Precio => Formatos.Importe(linea.Datos.PrecioUnitario);
    public bool EsSuplido => linea.Datos.EsSuplido;
    public bool Editable => editor.Editable && !EsSuplido;
    public string Ayuda => EsSuplido ? "Los suplidos nunca se revisan" : "Marcada, la línea sube (o baja) con el índice en cada revisión; desmarcada, conserva su precio";
    public bool Revisa
    {
        get => linea.Datos.RevisaIndice && !EsSuplido;
        set
        {
            if (!Editable || value == linea.Datos.RevisaIndice) return;
            linea.Datos.RevisaIndice = value;
            Avisar();
            editor.RevisionCambiada();
        }
    }
}

/// <summary>
/// Apartado «Revisión IPC/IRAV» de la ficha de una programada (facturacion/contratos 2026-12-04 19:12): índice (con la sugerencia
/// del programa), mes y año de la próxima revisión, cómo se avisa, la marca «Revisa» de cada línea y las revisiones anteriores.
/// </summary>
public sealed partial class EditorFacturaVM
{
    private string _proximaRevision = "";
    private (string Indice, string Motivo)? _sugerencia;
    private IReadOnlyList<string> _historialRevisiones = [];

    public ICommand UsarSugerenciaCommand { get; }
    public ICommand AbrirRevisionesCommand { get; }

    public bool HayRevisionRenta => EsProgramada && _s.Revisiones is not null;

    public IReadOnlyList<string> OpcionesIndice { get; } = ["Sin revisión", IndicesRevision.Ipc, IndicesRevision.Irav];

    public int IndiceRevisionElegido
    {
        get => _p?.IndiceRevision switch { IndicesRevision.Ipc => 1, IndicesRevision.Irav => 2, _ => 0 };
        set
        {
            if (_p is null || !Editable || value == IndiceRevisionElegido || value is < 0 or > 2) return;
            _p.IndiceRevision = value == 0 ? null : OpcionesIndice[value];
            // Con índice y sin fecha, se propone el aniversario de la fecha de inicio: el día 1 de su mes, la próxima vez que llegue.
            if (_p.IndiceRevision is not null && _p.FechaProximaRevision is null && _p.FechaInicio is DateTime inicio)
            {
                _p.FechaProximaRevision = CalculoRevision.ProximaRevisionDesdeReferencia(inicio.Month.ToString("00", CultureInfo.InvariantCulture), DateTime.Today);
                _proximaRevision = TextoMesAnio(_p.FechaProximaRevision);
                QuitarError(nameof(ProximaRevision));
            }
            ValidarRevision();
            RevisionCambiada();
        }
    }

    /// <summary>Mes y año de la próxima revisión (mm/aaaa); siempre el día 1.</summary>
    public string ProximaRevision
    {
        get => _proximaRevision;
        set
        {
            _proximaRevision = value ?? "";
            if (_p is null) return;
            var texto = _proximaRevision.Trim();
            if (texto.Length == 0) { _p.FechaProximaRevision = null; QuitarError(nameof(ProximaRevision)); }
            else if (LeerMesAnio(texto) is DateTime d) { _p.FechaProximaRevision = d; QuitarError(nameof(ProximaRevision)); }
            else PonerError(nameof(ProximaRevision), "Escribe el mes y el año de la próxima revisión como mm/aaaa (por ejemplo 02/2027); siempre es el día 1.");
            ValidarRevision();
            RevisionCambiada();
        }
    }

    public bool AvisoCorreo
    {
        get => _p?.AvisoRevision != FormasAviso.Mano;
        set { if (_p is null || !value || _p.AvisoRevision == FormasAviso.Correo) return; _p.AvisoRevision = FormasAviso.Correo; RevisionCambiada(); }
    }

    public bool AvisoMano
    {
        get => _p?.AvisoRevision == FormasAviso.Mano;
        set { if (_p is null || !value || _p.AvisoRevision == FormasAviso.Mano) return; _p.AvisoRevision = FormasAviso.Mano; RevisionCambiada(); }
    }

    public string? TextoSugerencia => _sugerencia is { } s ? $"Sugerido: {s.Indice}. {s.Motivo}" : null;

    public string TextoRevision
    {
        get
        {
            if (_p?.IndiceRevision is null) return "Sin índice, la renta no se revisa. Elige IPC o IRAV para que el programa prepare la revisión cada año.";
            if (_p.FechaProximaRevision is not DateTime d) return "Falta la próxima revisión: escribe su mes y año.";
            return $"Se prepara 50 días antes ({Formatos.Fecha(d.AddDays(-CalculoRevision.DiasPreparacion))}); avisar antes del {Formatos.Fecha(CalculoRevision.AvisarAntesDel(d))}. " +
                   "El incremento se aplica solo en la primera factura con periodo desde esa fecha, se avise como se avise. Al aplicarlo, la próxima revisión pasa al año siguiente.";
        }
    }

    public IReadOnlyList<LineaRevisaVM> LineasRevisa => Lineas.Select(l => new LineaRevisaVM(this, l)).ToList();

    public IReadOnlyList<string> HistorialRevisiones => _historialRevisiones;
    public bool HayHistorialRevisiones => _historialRevisiones.Count > 0;

    private void CargarCamposRevision()
    {
        _proximaRevision = TextoMesAnio(_p?.FechaProximaRevision);
        QuitarError(nameof(ProximaRevision));
    }

    private static string TextoMesAnio(DateTime? d) => d is DateTime x ? x.ToString("MM/yyyy", CultureInfo.InvariantCulture) : "";

    /// <summary>«02/2027», «2/2027» o una fecha completa: el día 1 de ese mes.</summary>
    internal static DateTime? LeerMesAnio(string texto)
    {
        var partes = texto.Split(['/', '-', '.'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 3 && Texto.LeerFecha(texto, out var f) && f is DateTime completa) return CalculoRevision.DiaUno(completa);
        if (partes.Length == 2 && int.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var mes) && mes is >= 1 and <= 12
            && int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var anio) && anio is >= 2000 and <= 2100)
            return new DateTime(anio, mes, 1);
        return null;
    }

    private void ValidarRevision()
    {
        if (_p?.IndiceRevision is not null && _p.FechaProximaRevision is null && _proximaRevision.Trim().Length == 0)
            PonerError(nameof(ProximaRevision), "Con índice hace falta la próxima revisión: escribe su mes y año (mm/aaaa).");
        else if (_p?.IndiceRevision is null && _proximaRevision.Trim().Length == 0) QuitarError(nameof(ProximaRevision));
    }

    private void UsarSugerencia()
    {
        if (_sugerencia is not { } s) return;
        IndiceRevisionElegido = OpcionesIndice.ToList().IndexOf(s.Indice);
    }

    /// <summary>Un dato de la revisión ha cambiado: se refrescan sus textos y se marca la ficha con cambios.</summary>
    internal void RevisionCambiada()
    {
        AvisarRevision();
        Cambio();
    }

    private void AvisarRevision()
    {
        Avisar(nameof(IndiceRevisionElegido), nameof(ProximaRevision), nameof(AvisoCorreo), nameof(AvisoMano), nameof(TextoRevision), nameof(TextoSugerencia),
            nameof(LineasRevisa), nameof(HistorialRevisiones), nameof(HayHistorialRevisiones), nameof(HayRevisionRenta));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Sugerencia de índice y revisiones anteriores de la programada (no se guardan: se leen al abrirla).</summary>
    private async Task CargarRevisionAsync()
    {
        _sugerencia = null;
        _historialRevisiones = [];
        if (_p is null || _s.Revisiones is null) { AvisarRevision(); return; }
        try
        {
            _sugerencia = await _s.Revisiones.SugerirIndiceAsync(_p);
            if (!_p.EsNueva)
                _historialRevisiones = (await _s.Revisiones.DeProgramadaAsync(_p.IdFacturaProgramada)).Select(f =>
                {
                    var r = f.Revision;
                    var cifras = r.Estado == EstadosRevision.Aplazada ? "aplazada un año"
                        : $"{r.Indice} {(r.MesIndice is DateTime m ? CalculoRevision.TextoMes(m) + " " : "")}{(r.Porcentaje is decimal p ? CalculoRevision.TextoPorcentaje(p) : "sin porcentaje")} · " +
                          $"{Formatos.Importe(f.RentaActual)} → {Formatos.Importe(f.RentaNueva)}";
                    var aviso = r.FechaAviso is DateTime a ? $" · avisada el {Formatos.Fecha(a)}" : "";
                    return $"{Formatos.Fecha(r.FechaEfecto)} · {f.TextoEstado} · {cifras}{aviso}{(f.FacturaAplicada is { } fa ? " · " + fa : "")}";
                }).ToList();
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            // La sugerencia y el historial son informativos: si fallan, la ficha sigue con el resto.
        }
        AvisarRevision();
    }
}
