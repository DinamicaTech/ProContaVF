using System.Windows.Input;
using ProConta.Contabilidad.Plantillas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.Plantillas;

/// <summary>Una opción de una lista desplegable de la ficha, con su explicación.</summary>
public sealed record OpcionPlantillaCampo<T>(T Valor, string Texto, string Ayuda = "")
{
    public override string ToString() => Texto;
}

/// <summary>
/// Una plantilla en la lista del mantenimiento (maqueta v2): su grupo (Guías, Correcciones, De sistema), lo que necesita, los asientos hechos con
/// ella, la empresa si es de una sola, y su etiqueta (de serie, cambiada, propia, sistema), y «sin guardar» mientras su ficha tiene cambios.
/// </summary>
public sealed class FilaPlantillaVM : ModeloVista
{
    private PlantillaAsiento _plantilla;
    private bool _sinGuardar;
    private readonly string? _empresa;

    internal FilaPlantillaVM(PlantillaAsiento plantilla, int usos, bool cambiada, bool nueva = false, string? empresa = null)
    {
        _plantilla = plantilla;
        Usos = usos;
        Cambiada = cambiada;
        EsNueva = nueva;
        _empresa = empresa;
    }

    /// <summary>La plantilla guardada (o, en una nueva, la de partida).</summary>
    public PlantillaAsiento Plantilla => _plantilla;
    public int Id => _plantilla.IdPlantilla;
    public int Usos { get; private set; }
    public bool Cambiada { get; private set; }
    public bool EsNueva { get; private set; }
    public bool EsSistema => _plantilla.Tipo == TipoPlantilla.Sistema;
    public bool Activa => _plantilla.Activa;
    public bool Inactiva => !Activa;
    public string Nombre => _plantilla.Nombre.Length == 0 ? "Plantilla sin nombre" : _plantilla.Nombre;

    public string Grupo => EsSistema ? "De sistema" : _plantilla.Clase == ClasePlantilla.Guia ? "Guías" : "Correcciones";
    public int OrdenGrupo => EsSistema ? 3 : _plantilla.Clase == ClasePlantilla.Guia ? 1 : 2;
    public int Orden => _plantilla.Orden;

    public string Subtitulo =>
        (EsSistema ? $"Proceso «{_plantilla.ClaveProceso}»" : _plantilla.Clase == ClasePlantilla.Guia ? "Sin origen" : $"Sobre {AyudaFormulas.TextoOrigen(_plantilla.Origen).ToLowerInvariant()}") +
        (_plantilla.IdSociedad is null ? "" : " · " + (string.IsNullOrWhiteSpace(_empresa) ? $"empresa {_plantilla.IdSociedad}" : _empresa)) +
        " · " + Formatos.Plural(Usos, "asiento", "asientos") + (Activa ? "" : " · desactivada");

    /// <summary>sistema, de serie, cambiada o propia.</summary>
    public string Etiqueta => EsSistema ? "sistema" : _plantilla.EsDeSerie ? (Cambiada ? "cambiada" : "de serie") : "propia";
    public string AyudaEtiqueta => EsSistema ? "Solo la ejecuta su proceso; aquí se ve pero no se cambia"
        : _plantilla.EsDeSerie ? (Cambiada ? "Plantilla de serie que has cambiado: clic derecho › Volver a la versión de serie la deja como viene con el programa" : "Viene con el programa, tal cual")
        : "Creada por ti";

    public string AyudaFila => (string.IsNullOrWhiteSpace(_plantilla.Descripcion) ? Nombre : _plantilla.Descripcion) + (SinGuardar ? "\n\nTiene cambios sin guardar." : "");

    public bool SinGuardar { get => _sinGuardar; internal set { if (Fijar(ref _sinGuardar, value)) Avisar(nameof(AyudaFila)); } }

    internal void Actualizar(PlantillaAsiento plantilla, int? usos = null, bool? cambiada = null)
    {
        _plantilla = plantilla;
        if (usos is int u) Usos = u;
        if (cambiada is bool c) Cambiada = c;
        EsNueva = plantilla.IdPlantilla == 0;
        Avisar(nameof(Plantilla), nameof(Id), nameof(Usos), nameof(Cambiada), nameof(EsNueva), nameof(EsSistema), nameof(Activa), nameof(Inactiva), nameof(Nombre), nameof(Grupo),
            nameof(OrdenGrupo), nameof(Orden), nameof(Subtitulo), nameof(Etiqueta), nameof(AyudaEtiqueta), nameof(AyudaFila));
    }
}

/// <summary>Una fila de la tabla «Datos de entrada»: lo que la plantilla pide al usarla.</summary>
public sealed class DatoFichaVM : ModeloVista
{
    private readonly FichaPlantillaVM _ficha;
    private string _nombre;
    private string _etiqueta;
    private OpcionPlantillaCampo<TipoDato> _tipo;
    private string _valorPropuesto;
    private string _filtro;
    private bool _obligatorio;
    private string _ayuda;
    private readonly Dictionary<string, string> _errores = [];

    internal DatoFichaVM(FichaPlantillaVM ficha, DatoEntrada d)
    {
        _ficha = ficha;
        _nombre = d.Nombre;
        _etiqueta = d.Etiqueta;
        _tipo = FichaPlantillaVM.Tipos.First(t => t.Valor == d.Tipo);
        _valorPropuesto = d.ValorPropuesto ?? "";
        _filtro = d.FiltroCuenta ?? "";
        _obligatorio = d.Obligatorio;
        _ayuda = d.Ayuda ?? "";
    }

    /// <summary>Nombre para las fórmulas. Al confirmarlo (al salir de la celda), cambia también en todas las fórmulas que lo usan.</summary>
    public string Nombre
    {
        get => _nombre;
        set
        {
            var nuevo = (value ?? "").Trim();
            var viejo = _nombre;
            if (!Fijar(ref _nombre, nuevo)) return;
            _ficha.DatoRenombrado(this, viejo, nuevo);
        }
    }

    public string Etiqueta { get => _etiqueta; set { if (Fijar(ref _etiqueta, value ?? "")) _ficha.DatoCambiado(this); } }
    public IReadOnlyList<OpcionPlantillaCampo<TipoDato>> Tipos => FichaPlantillaVM.Tipos;
    public OpcionPlantillaCampo<TipoDato> Tipo
    {
        get => _tipo;
        set { if (value is not null && Fijar(ref _tipo, value)) { Avisar(nameof(EsCuenta)); _ficha.DatoCambiado(this, estructura: true); } }
    }
    public bool EsCuenta => _tipo.Valor == TipoDato.Cuenta;
    public string ValorPropuesto { get => _valorPropuesto; set { if (Fijar(ref _valorPropuesto, value ?? "")) _ficha.DatoCambiado(this); } }
    public string FiltroCuenta { get => _filtro; set { if (Fijar(ref _filtro, (value ?? "").Trim())) _ficha.DatoCambiado(this); } }
    public bool Obligatorio { get => _obligatorio; set { if (Fijar(ref _obligatorio, value)) _ficha.DatoCambiado(this); } }
    public string Ayuda { get => _ayuda; set { if (Fijar(ref _ayuda, value ?? "")) _ficha.DatoCambiado(this); } }
    public bool SoloLectura => _ficha.SoloLectura;
    public bool Editable => !_ficha.SoloLectura;

    public DatoEntrada Construir(int orden) => new(_nombre.Trim(), _etiqueta.Trim().Length == 0 ? _nombre.Trim() : _etiqueta.Trim(), _tipo.Valor,
        Nulo(_valorPropuesto), EsCuenta ? Nulo(_filtro) : null, Nulo(_ayuda), _obligatorio, orden);

    // ---------- errores por campo (borde rojo y tooltip) ----------
    public string? ErrorNombre => _errores.GetValueOrDefault("Nombre");
    public string? ErrorValorPropuesto => _errores.GetValueOrDefault("ValorPropuesto");
    public string? ErrorFiltroCuenta => _errores.GetValueOrDefault("FiltroCuenta");
    public string? ErrorEtiqueta => _errores.GetValueOrDefault("Etiqueta");

    internal void PonerErrores(IEnumerable<ProblemaPlantilla> problemas)
    {
        _errores.Clear();
        foreach (var p in problemas.Where(p => p.Campo is not null && p.Bloquea)) _errores.TryAdd(p.Campo!, p.Mensaje);
        Avisar(nameof(ErrorNombre), nameof(ErrorValorPropuesto), nameof(ErrorFiltroCuenta), nameof(ErrorEtiqueta));
    }

    /// <summary>Pone una fórmula sin pasar por el aviso de cambio (al renombrar un dato o aplicar una sugerencia).</summary>
    internal void FijarValorPropuesto(string? formula) { _valorPropuesto = formula ?? ""; Avisar(nameof(ValorPropuesto)); }

    private static string? Nulo(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>Una línea de la plantilla: un apunte de uno de sus asientos, con fórmulas.</summary>
public sealed class LineaFichaVM : ModeloVista
{
    private readonly FichaPlantillaVM _ficha;
    private int _numeroAsiento;
    private string _cuenta, _lado, _importe, _concepto, _centro, _condicion;
    private bool _porCadaApunte;
    private int _posicion;
    private readonly Dictionary<string, string> _errores = [];

    internal LineaFichaVM(FichaPlantillaVM ficha, LineaPlantilla l)
    {
        _ficha = ficha;
        _numeroAsiento = l.NumeroAsiento;
        _cuenta = l.Cuenta;
        _lado = l.Lado.Trim().ToUpperInvariant() is "DEBE" ? "D" : l.Lado.Trim().ToUpperInvariant() is "HABER" ? "H" : l.Lado.Trim();
        if (ComprobadorPlantillas.LadosFijos.Contains(_lado.ToUpperInvariant())) _lado = _lado.ToUpperInvariant();
        _importe = l.Importe;
        _concepto = l.Concepto ?? "";
        _centro = l.Centro ?? "";
        _condicion = l.Condicion ?? "";
        _porCadaApunte = l.PorCadaApunte;
    }

    public int NumeroAsiento { get => _numeroAsiento; internal set { if (Fijar(ref _numeroAsiento, value)) Avisar(nameof(TituloAsiento)); } }
    /// <summary>«Asiento 1», «Asiento 2»…: agrupa las líneas en la tabla.</summary>
    public string TituloAsiento => $"Asiento {_numeroAsiento}";
    /// <summary>Número de la línea dentro de su asiento.</summary>
    public int Posicion { get => _posicion; internal set => Fijar(ref _posicion, value); }

    public string Cuenta { get => _cuenta; set => Poner(ref _cuenta, value); }
    public string Importe { get => _importe; set => Poner(ref _importe, value); }
    public string Concepto { get => _concepto; set => Poner(ref _concepto, value); }
    public string Centro { get => _centro; set => Poner(ref _centro, value); }
    public string Condicion { get => _condicion; set => Poner(ref _condicion, value); }
    public bool PorCadaApunte { get => _porCadaApunte; set { if (Fijar(ref _porCadaApunte, value)) _ficha.LineaCambiada(); } }

    /// <summary>Lado: D, H, SIGNO, MISMO o CONTRARIO (o una fórmula, que se conserva como una opción más).</summary>
    public string Lado { get => _lado; set { if (value is not null && Fijar(ref _lado, value)) { Avisar(nameof(OpcionesLado)); _ficha.LineaCambiada(); } } }

    public IReadOnlyList<OpcionPlantillaCampo<string>> OpcionesLado
    {
        get
        {
            var fijas = _ficha.ParteDeOrigen ? FichaPlantillaVM.Lados : FichaPlantillaVM.Lados.Where(l => l.Valor is not ("MISMO" or "CONTRARIO")).ToList();
            return fijas.Any(l => l.Valor == _lado) ? fijas : [.. fijas, new(_lado, $"Fórmula: {_lado}", "El lado sale de esta fórmula; elige otro de la lista para fijarlo")];
        }
    }

    public bool SoloLectura => _ficha.SoloLectura;
    public bool Editable => !_ficha.SoloLectura;

    public LineaPlantilla Construir(int orden) => new(_numeroAsiento, orden, _cuenta.Trim(), _lado.Trim(), _importe.Trim(), Nulo(_concepto), Nulo(_centro), Nulo(_condicion),
        _porCadaApunte && _ficha.PermitePorCadaApunte);

    public LineaFichaVM Copia() => new(_ficha, Construir(0));

    // ---------- errores por campo ----------
    public string? ErrorCuenta => _errores.GetValueOrDefault("Cuenta");
    public string? ErrorLado => _errores.GetValueOrDefault("Lado");
    public string? ErrorImporte => _errores.GetValueOrDefault("Importe");
    public string? ErrorConcepto => _errores.GetValueOrDefault("Concepto");
    public string? ErrorCentro => _errores.GetValueOrDefault("Centro");
    public string? ErrorCondicion => _errores.GetValueOrDefault("Condicion");
    public bool HayError => _errores.Count > 0;

    internal void PonerErrores(IEnumerable<ProblemaPlantilla> problemas)
    {
        _errores.Clear();
        foreach (var p in problemas.Where(p => p.Campo is not null && p.Bloquea)) _errores.TryAdd(p.Campo!, p.Mensaje);
        Avisar(nameof(ErrorCuenta), nameof(ErrorLado), nameof(ErrorImporte), nameof(ErrorConcepto), nameof(ErrorCentro), nameof(ErrorCondicion), nameof(HayError));
    }

    /// <summary>Pone la fórmula de un campo sin pasar por el aviso de cambio (renombrar un dato, aplicar una sugerencia).</summary>
    internal void FijarCampo(string campo, string? formula)
    {
        var v = formula ?? "";
        switch (campo)
        {
            case "Cuenta": _cuenta = v; break;
            case "Lado": _lado = v; break;
            case "Importe": _importe = v; break;
            case "Concepto": _concepto = v; break;
            case "Centro": _centro = v; break;
            case "Condicion": _condicion = v; break;
            default: return;
        }
        Avisar(campo, nameof(OpcionesLado));
    }

    internal void RefrescarOrigen() => Avisar(nameof(OpcionesLado), nameof(SoloLectura));

    private void Poner(ref string campo, string? valor, [System.Runtime.CompilerServices.CallerMemberName] string? nombre = null)
    {
        if (Fijar(ref campo, valor ?? "", nombre)) _ficha.LineaCambiada();
    }

    private static string? Nulo(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>Un apunte del asiento de origen del ejemplo.</summary>
public sealed class ApunteEjemploVM : ModeloVista
{
    private readonly FichaPlantillaVM _ficha;
    private string _debe, _haber;

    internal ApunteEjemploVM(FichaPlantillaVM ficha, ApunteEjemplo apunte)
    {
        _ficha = ficha;
        Apunte = apunte;
        _debe = apunte.Debe == 0m ? "" : Formatos.Numero(apunte.Debe);
        _haber = apunte.Haber == 0m ? "" : Formatos.Numero(apunte.Haber);
    }

    internal ApunteEjemplo Apunte { get; }

    /// <summary>El apunte que se tendría seleccionado en el Mayor (solo uno).</summary>
    public bool EsOrigen
    {
        get => _ficha.ApunteOrigenEjemplo == this;
        set { if (value) _ficha.ApunteOrigenEjemplo = this; }
    }

    public string Cuenta
    {
        get => Apunte.Cuenta;
        set
        {
            var nuevo = (value ?? "").Trim();
            if (nuevo == Apunte.Cuenta) return;
            var nombre = _ficha.NombreCuentaEjemplo(Apunte.Cuenta);
            Apunte.Cuenta = nuevo;
            if (nombre is not null && _ficha.NombreCuentaEjemplo(nuevo) is null) _ficha.PonerNombreCuentaEjemplo(nuevo, nombre);
            Avisar(nameof(Cuenta), nameof(NombreCuenta));
            _ficha.EjemploCambiado();
        }
    }

    public string NombreCuenta
    {
        get => _ficha.NombreCuentaEjemplo(Apunte.Cuenta) ?? "";
        set { _ficha.PonerNombreCuentaEjemplo(Apunte.Cuenta, value); Avisar(); _ficha.EjemploCambiado(); }
    }

    public string Debe { get => _debe; set { if (Fijar(ref _debe, value ?? "")) { Apunte.Debe = Leer(_debe); _ficha.EjemploCambiado(); } } }
    public string Haber { get => _haber; set { if (Fijar(ref _haber, value ?? "")) { Apunte.Haber = Leer(_haber); _ficha.EjemploCambiado(); } } }
    public string Concepto { get => Apunte.Concepto ?? ""; set { Apunte.Concepto = value; Avisar(); _ficha.EjemploCambiado(); } }
    public string Documento { get => Apunte.Documento ?? ""; set { Apunte.Documento = value; Avisar(); _ficha.EjemploCambiado(); } }
    public bool SoloLectura => _ficha.SoloLectura;
    public bool Editable => !_ficha.SoloLectura;

    internal void RefrescarOrigen() => Avisar(nameof(EsOrigen));

    internal static decimal Leer(string texto) => Formatos.LeerImporte(texto, out var d) ? d : 0m;
}

/// <summary>El valor de ejemplo de un dato de entrada (con el nombre ficticio de la cuenta si es de tipo cuenta).</summary>
public sealed class ValorDatoVM : ModeloVista
{
    private readonly FichaPlantillaVM _ficha;

    internal ValorDatoVM(FichaPlantillaVM ficha, DatoEntrada dato)
    {
        _ficha = ficha;
        Dato = dato;
    }

    internal DatoEntrada Dato { get; }
    public string Etiqueta => string.IsNullOrWhiteSpace(Dato.Etiqueta) ? Dato.Nombre : Dato.Etiqueta;
    public string Ayuda => string.IsNullOrWhiteSpace(Dato.Ayuda) ? $"Valor de ejemplo de «{Dato.Nombre}»" : Dato.Ayuda!;
    public bool EsCuenta => Dato.Tipo == TipoDato.Cuenta;
    public string Propuesto => string.IsNullOrWhiteSpace(Dato.ValorPropuesto) ? "" : $"vacío: se usa el propuesto, {Dato.ValorPropuesto}";

    public string Valor
    {
        get => _ficha.ValorDatoEjemplo(Dato.Nombre) ?? "";
        set { _ficha.PonerValorDatoEjemplo(Dato.Nombre, value); Avisar(nameof(Valor), nameof(NombreCuenta)); }
    }

    public string NombreCuenta
    {
        get => _ficha.NombreCuentaEjemplo(Valor) ?? "";
        set { if (Valor.Trim().Length == 0) return; _ficha.PonerNombreCuentaEjemplo(Valor, value); Avisar(); _ficha.EjemploCambiado(); }
    }

    public bool SoloLectura => _ficha.SoloLectura;
    public bool Editable => !_ficha.SoloLectura;
}

/// <summary>Una línea de un asiento de la vista previa.</summary>
public sealed record LineaPreviaVM(string Cuenta, string Nombre, bool SeCrea, decimal Debe, decimal Haber, string Concepto, string Centro)
{
    public string TextoDebe => Debe == 0m ? "" : Formatos.Numero(Debe);
    public string TextoHaber => Haber == 0m ? "" : Formatos.Numero(Haber);
}

/// <summary>Un asiento de la vista previa, con sus totales y si cuadra.</summary>
public sealed record AsientoPrevioVM(int Numero, DateTime Fecha, string Descripcion, IReadOnlyList<LineaPreviaVM> Lineas)
{
    public string Titulo => $"Asiento {Numero}";
    public string TextoFecha => Formatos.Fecha(Fecha);
    public decimal TotalDebe => Lineas.Sum(l => l.Debe);
    public decimal TotalHaber => Lineas.Sum(l => l.Haber);
    public string TextoTotalDebe => Formatos.Numero(TotalDebe);
    public string TextoTotalHaber => Formatos.Numero(TotalHaber);
    public bool Cuadra => TotalDebe == TotalHaber;
    public string TextoCuadra => Cuadra ? "Cuadra" : "No cuadra";
    public bool HayCentro => Lineas.Any(l => l.Centro.Length > 0);
}

/// <summary>Un error o aviso de la vista previa, con el botón que lo arregla si un nombre está mal escrito.</summary>
public sealed class ProblemaVM(ProblemaPlantilla problema, Action<ProblemaPlantilla> arreglar, Action<ProblemaPlantilla> ir)
{
    public ProblemaPlantilla Problema { get; } = problema;
    public string Donde => Problema.Donde;
    public string Mensaje => Problema.Mensaje;
    public bool EsAviso => Problema.EsAviso;
    public bool TieneArreglo => Problema.TieneArreglo;
    public string TextoArreglo => $"Cambiar a «{Problema.Sugerencia}»";
    public string AyudaArreglo => $"Cambia la fórmula a «{Problema.FormulaCorregida}»";
    public ICommand ArreglarCommand { get; } = new ComandoDelegado(() => arreglar(problema));
    public ICommand IrCommand { get; } = new ComandoDelegado(() => ir(problema));
}
