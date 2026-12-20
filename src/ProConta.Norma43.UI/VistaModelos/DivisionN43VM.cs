using System.Collections.ObjectModel;
using ProConta.Norma43.Lineas;
using ProConta.Norma43.Remesas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>
/// Diálogo «Dividir línea» de Líneas N43 (norma43/dividir-linea): una fila por parte con su importe y sus notas. Empieza con dos partes; la última
/// propone lo que falta para llegar al movimiento mientras no se escriba en ella. Solo deja dividir si hay dos partes o más, todas con importe válido y
/// notas que caben, y suman el movimiento al céntimo.
/// </summary>
public sealed class DivisionN43VM : ModeloVista
{
    private bool _calculando;

    public DivisionN43VM(LineaN43 linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        Linea = linea;
        Filas = [];
        AnadirCommand = new ComandoDelegado(Anadir, () => Filas.Count < ServicioRemesasN43.MaximoPartes);
        Filas.Add(new FilaDivisionN43VM(this, 1));
        Filas.Add(new FilaDivisionN43VM(this, 2));
        Recalcular();
    }

    public LineaN43 Linea { get; }
    public ObservableCollection<FilaDivisionN43VM> Filas { get; }
    public ComandoDelegado AnadirCommand { get; }

    public string Titulo => $"{(Linea.EsCargo ? "Cargo" : "Abono")} del {Formatos.Fecha(Linea.FechaOperacion)} · {Formatos.Importe(Linea.Importe)} · {Linea.NombreBanco}";
    public string Concepto => Linea.Concepto ?? "";
    public string Explicacion =>
        "Reparte el movimiento en dos o más partes, cada una con su importe y unas notas para reconocerla después (por ejemplo, el proveedor de cada factura de Amazon). " +
        "La última parte propone lo que falta. Al dividir, el movimiento del banco va a la 555 de divisiones de su banco y cada parte queda como una línea más, sin cuenta: " +
        "ponle su cuenta o enlázala con su factura con «Buscar por importe». Se deshace con «Deshacer división».";

    public bool Cuadra => Filas.Count >= 2 && Filas.All(f => f.Valida) && Filas.Sum(f => f.Importe) == Linea.Importe;

    public string Cuadre
    {
        get
        {
            if (Filas.Count < 2) return "Hacen falta dos partes como mínimo.";
            if (Filas.FirstOrDefault(f => !f.ImporteValido) is { } mal) return $"La parte {mal.Numero} no tiene un importe válido: escríbelo como 1.234,56 (mayor que cero).";
            if (Filas.FirstOrDefault(f => !f.NotasValidas) is { } larga) return $"Las notas de la parte {larga.Numero} pasan de {ServicioLineasN43.MaximoNotas} caracteres.";
            var texto = ReglasRemesasN43.TextoCuadre(Linea.Importe, Filas.Select(f => f.Importe).ToList());
            return Cuadra ? $"{texto} Se dividirá en {Filas.Count} partes." : texto;
        }
    }

    public IReadOnlyList<ParteDivisionN43> Partes() => Filas.Select(f => new ParteDivisionN43(f.Importe, f.Notas)).ToList();

    /// <summary>Añade una parte al final, que propone lo que falta; la que era la última se queda con su importe.</summary>
    public void Anadir()
    {
        if (Filas.Count >= ServicioRemesasN43.MaximoPartes) return;
        foreach (var f in Filas) f.Fija = true;
        Filas.Add(new FilaDivisionN43VM(this, Filas.Count + 1));
        Recalcular();
    }

    /// <summary>Quita una parte (quedan al menos dos) y renumera las demás.</summary>
    public void Quitar(FilaDivisionN43VM fila)
    {
        if (Filas.Count <= 2 || !Filas.Remove(fila)) return;
        for (var i = 0; i < Filas.Count; i++) Filas[i].Numero = i + 1;
        Recalcular();
    }

    /// <summary>La última parte, si no se ha escrito en ella, propone lo que falta (vacía si no falta nada).</summary>
    internal void Recalcular()
    {
        if (_calculando) return;
        _calculando = true;
        var ultima = Filas[^1];
        if (!ultima.Fija)
        {
            var resto = Linea.Importe - Filas.Take(Filas.Count - 1).Sum(f => f.ImporteValido ? f.Importe : 0m);
            ultima.Proponer(resto > 0m ? Formatos.Numero(resto) : "");
        }
        _calculando = false;
        Avisar(nameof(Cuadra), nameof(Cuadre));
    }
}

/// <summary>Una parte del diálogo «Dividir línea»: su número, su importe y sus notas.</summary>
public sealed class FilaDivisionN43VM : ModeloVista
{
    private readonly DivisionN43VM _padre;
    private int _numero;
    private string _importeTexto = "";
    private string _notas = "";

    public FilaDivisionN43VM(DivisionN43VM padre, int numero)
    {
        _padre = padre;
        _numero = numero;
        QuitarCommand = new ComandoDelegado(() => _padre.Quitar(this), () => _padre.Filas.Count > 2);
    }

    public ComandoDelegado QuitarCommand { get; }

    /// <summary>Se ha escrito en ella (o ya no es la última): no se le propone lo que falta.</summary>
    internal bool Fija { get; set; }

    public int Numero
    {
        get => _numero;
        set { if (Fijar(ref _numero, value)) Avisar(nameof(Rotulo)); }
    }

    public string Rotulo => $"Parte {_numero}";

    public string ImporteTexto
    {
        get => _importeTexto;
        set
        {
            if (!Fijar(ref _importeTexto, value ?? "")) return;
            Fija = true;
            Avisar(nameof(ImporteValido));
            _padre.Recalcular();
        }
    }

    public string Notas
    {
        get => _notas;
        set { if (Fijar(ref _notas, value ?? "")) { Avisar(nameof(NotasValidas)); _padre.Recalcular(); } }
    }

    /// <summary>Importe propuesto por el diálogo (no cuenta como escrito por el operador).</summary>
    internal void Proponer(string texto)
    {
        if (_importeTexto == texto) return;
        _importeTexto = texto;
        Avisar(nameof(ImporteTexto), nameof(ImporteValido));
    }

    public bool ImporteValido => Formatos.LeerImporte(_importeTexto, out var i) && i > 0m && decimal.Round(i, 2) == i;
    public decimal Importe => Formatos.LeerImporte(_importeTexto, out var i) ? i : 0m;
    public bool NotasValidas => _notas.Trim().Length <= ServicioLineasN43.MaximoNotas;
    public bool Valida => ImporteValido && NotasValidas;
}
