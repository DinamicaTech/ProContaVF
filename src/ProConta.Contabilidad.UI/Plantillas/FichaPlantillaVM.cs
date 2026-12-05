using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using ProConta.Contabilidad.Plantillas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.Plantillas;

/// <summary>
/// La ficha de una plantilla en edición (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44): pestañas General, Datos de entrada,
/// Líneas y Ejemplo, la ayuda de fórmulas y la vista previa siempre visible, que se recalcula al escribir (con un pequeño retardo) con
/// <see cref="ComprobadorPlantillas.Comprobar"/>. No toca la BD: guardar lo hace el editor con <see cref="Construir"/>.
/// </summary>
public sealed class FichaPlantillaVM : ModeloVista
{
    internal static readonly IReadOnlyList<OpcionPlantillaCampo<TipoDato>> Tipos =
    [
        new(TipoDato.Importe, "Importe", "Un número con decimales"),
        new(TipoDato.Cuenta, "Cuenta", "Una subcuenta, con buscador (y su filtro)"),
        new(TipoDato.Texto, "Texto", "Un texto libre (p. ej. el concepto)"),
        new(TipoDato.Fecha, "Fecha", "Una fecha dd/mm/aaaa"),
    ];

    internal static readonly IReadOnlyList<OpcionPlantillaCampo<string>> Lados =
    [
        new("D", "Debe", "Siempre al Debe"),
        new("H", "Haber", "Siempre al Haber"),
        new("SIGNO", "Por signo", "Al Debe si el importe es negativo y al Haber si es positivo (se anota sin signo)"),
        new("MISMO", "Mismo", "Al mismo lado que el apunte de origen"),
        new("CONTRARIO", "Contrario", "Al lado contrario que el apunte de origen"),
    ];

    private static readonly IReadOnlyList<OpcionPlantillaCampo<ClasePlantilla>> _clases =
    [
        new(ClasePlantilla.Guia, "Guía", "Se elige en el asiento manual: explica un asiento y lo propone con los datos que pide"),
        new(ClasePlantilla.Correccion, "Corrección", "Se elige en el asistente de corrección del Mayor: parte de un asiento, un apunte o una subcuenta"),
    ];

    private static readonly IReadOnlyList<OpcionPlantillaCampo<OrigenPlantilla>> _origenesCorreccion =
    [
        new(OrigenPlantilla.Apunte, "Apunte", "Parte del apunte elegido en el Mayor (su cuenta, lado, importe, concepto…)"),
        new(OrigenPlantilla.Asiento, "Asiento", "Parte del asiento entero del apunte elegido: puede repetir sus apuntes (anular, rehacer)"),
        new(OrigenPlantilla.Subcuenta, "Subcuenta", "Parte de una subcuenta con su saldo y su saldo de apertura"),
    ];

    private static readonly IReadOnlyList<OpcionPlantillaCampo<Contabilidad.Plantillas.ReglaFecha>> _reglasFecha =
    [
        new(Contabilidad.Plantillas.ReglaFecha.TrimestreActivo, "Trimestre activo", "El primer día del trimestre activo (o la fecha del origen si es posterior)"),
        new(Contabilidad.Plantillas.ReglaFecha.FechaOrigen, "Fecha del origen", "La fecha del asiento de origen"),
    ];

    private PlantillaAsiento _original;
    private PlantillaAsiento _base = null!;
    private readonly EjemploEditable _ejemplo;
    private string _nombre, _descripcion, _motivo;
    private OpcionPlantillaCampo<ClasePlantilla> _clase;
    private OpcionPlantillaCampo<OrigenPlantilla> _origen;
    private OpcionPlantillaCampo<Contabilidad.Plantillas.ReglaFecha> _reglaFecha;
    private bool _agrupar, _activa;
    private string _orden;
    private OpcionPlantillaCampo<string?> _empresa;
    private PestanaPlantilla _pestana = PestanaPlantilla.General;
    private DatoFichaVM? _datoSeleccionado;
    private LineaFichaVM? _lineaSeleccionada;
    private ApunteEjemploVM? _apunteOrigen;
    private ApunteEjemploVM? _apunteSeleccionado;
    private string _fechaEjemplo, _saldo, _saldoApertura;
    private ComprobacionPlantilla? _comprobacion;
    private bool _comprobando, _cargando;
    private int _version;
    private string? _aviso;
    private bool _tieneCambios;

    public FichaPlantillaVM(PlantillaAsiento plantilla, TimeSpan retardoVistaPrevia, bool puedeEditar = true, string? idSociedad = null, string? razonSocial = null,
        bool puedeEditarSistema = false)
    {
        _cargando = true;
        _original = plantilla;
        RetardoVistaPrevia = retardoVistaPrevia;
        // Las de sistema solo las cambia un administrador (contabilidad/plantillas-asiento/mantenimiento 2026-12-04 19:31).
        SoloLectura = (plantilla.Tipo == TipoPlantilla.Sistema && !puedeEditarSistema) || !puedeEditar;
        EsSistema = plantilla.Tipo == TipoPlantilla.Sistema;
        _nombre = plantilla.Nombre;
        _descripcion = plantilla.Descripcion ?? "";
        _motivo = plantilla.MotivoPropuesto ?? "";
        _clase = Clases.FirstOrDefault(c => c.Valor == plantilla.Clase) ?? new(plantilla.Clase, plantilla.Clase.ToString());
        _origen = OpcionOrigen(plantilla.Origen);
        _reglaFecha = _reglasFecha.First(r => r.Valor == plantilla.ReglaFecha);
        _agrupar = plantilla.AgruparPorCuenta;
        _orden = plantilla.Orden.ToString(Formatos.Cultura);
        Empresas = [new(null, "Todas", "Se ofrece en todas las empresas"), new(idSociedad ?? plantilla.IdSociedad ?? "", razonSocial ?? "Solo esta empresa", "Se ofrece solo en esta empresa")];
        _empresa = plantilla.IdSociedad is null ? Empresas[0] : Empresas[1];
        _activa = plantilla.Activa;
        Datos = new(plantilla.Datos.OrderBy(d => d.Orden).Select(d => new DatoFichaVM(this, d)));
        Lineas = new(plantilla.Lineas.OrderBy(l => l.NumeroAsiento).ThenBy(l => l.Orden).Select(l => new LineaFichaVM(this, l)));
        VistaLineas = new ListCollectionView(Lineas);
        VistaLineas.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LineaFichaVM.TituloAsiento)));
        Numerar();

        _ejemplo = EjemploEditable.Leer(plantilla.Ejemplo);
        _fechaEjemplo = _ejemplo.FechaAsiento is { } f ? Formatos.Fecha(f) : "";
        _saldo = Formatos.Numero(_ejemplo.Saldo);
        _saldoApertura = Formatos.Numero(_ejemplo.SaldoApertura);
        ApuntesEjemplo = new(_ejemplo.Apuntes.Select(a => new ApunteEjemploVM(this, a)));
        _apunteOrigen = ApuntesEjemplo.ElementAtOrDefault(_ejemplo.ApunteOrigen - 1);
        ValoresDatos = [];
        RehacerValoresDatos();

        // Comandos de datos
        AnadirDatoCommand = new ComandoDelegado(AnadirDato, () => !SoloLectura);
        QuitarDatoCommand = new ComandoDelegado(QuitarDato, () => !SoloLectura && DatoSeleccionado is not null);
        SubirDatoCommand = new ComandoDelegado(() => MoverDato(-1), () => !SoloLectura && DatoSeleccionado is { } d && Datos.IndexOf(d) > 0);
        BajarDatoCommand = new ComandoDelegado(() => MoverDato(1), () => !SoloLectura && DatoSeleccionado is { } d && Datos.IndexOf(d) < Datos.Count - 1);
        // Comandos de líneas
        AnadirLineaCommand = new ComandoDelegado(AnadirLinea, () => !SoloLectura);
        AnadirAsientoCommand = new ComandoDelegado(AnadirAsiento, () => !SoloLectura);
        InsertarEncimaCommand = new ComandoDelegado(InsertarEncima, HayLinea);
        DuplicarLineaCommand = new ComandoDelegado(DuplicarLinea, HayLinea);
        SubirLineaCommand = new ComandoDelegado(() => MoverLinea(-1), () => HayLinea() && PuedeMover(-1));
        BajarLineaCommand = new ComandoDelegado(() => MoverLinea(1), () => HayLinea() && PuedeMover(1));
        PasarANuevoAsientoCommand = new ComandoDelegado(() => PasarAAsiento(NumeroAsientos + 1), HayLinea);
        QuitarLineaCommand = new ComandoDelegado(QuitarLinea, HayLinea);
        // Ejemplo
        AnadirApunteEjemploCommand = new ComandoDelegado(AnadirApunteEjemplo, () => !SoloLectura && TieneAsientoEjemplo);
        QuitarApunteEjemploCommand = new ComandoDelegado(QuitarApunteEjemplo, () => !SoloLectura && ApunteEjemploSeleccionado is not null);
        CopiarDeAsientoRealCommand = new ComandoDelegado(() => CopiarDeAsientoRealPedido?.Invoke(this), () => !SoloLectura && TieneAsientoEjemplo);
        IrAPestanaCommand = new ComandoDelegado(o => { if (o is PestanaPlantilla p) Pestana = p; });

        _cargando = false;
        _tieneCambios = EsNueva;
        _base = Construir();
        RecalcularAhora();
    }

    // ================= Estado general =================

    /// <summary>Retardo de la vista previa al escribir (cero en las pruebas: se recalcula en el momento).</summary>
    public TimeSpan RetardoVistaPrevia { get; }
    public PlantillaAsiento Original => _original;
    public int IdPlantilla => _original.IdPlantilla;
    public bool EsNueva => _original.IdPlantilla == 0;
    public bool EsSistema { get; }
    public bool SoloLectura { get; }

    /// <summary>Una plantilla de sistema que el administrador puede cambiar: se avisa de que su proceso contabilizará con lo que guarde.</summary>
    public bool EsSistemaEditable => EsSistema && !SoloLectura;
    public string AvisoSistemaEditable => $"Plantilla de sistema: la ejecuta el proceso «{_original.ClaveProceso}», que contabilizará con lo que guardes. " +
        "Puedes cambiarla porque eres administrador; su clase, su proceso y su empresa no se cambian, y no se desactiva ni se elimina." +
        (_original.EsDeSerie ? " «Volver a la versión de serie» deshace tus cambios." : "");

    /// <summary>La vista previa con el ejemplo: en todas menos en una de sistema que no se puede cambiar (ahí, solo su descripción).</summary>
    public bool MuestraVistaPrevia => !EsSistema || !SoloLectura;

    /// <summary>Clase y empresa: no se cambian en una de sistema (la ligan a su proceso).</summary>
    public bool PuedeElegirClase => !SoloLectura && !EsSistema;
    public bool PuedeElegirEmpresa => !SoloLectura && !EsSistema;
    public bool Editable => !SoloLectura;
    public bool EsDeSerie => _original.EsDeSerie;

    /// <summary>La ficha difiere de lo guardado (o es nueva).</summary>
    public bool TieneCambios { get => _tieneCambios; private set { if (Fijar(ref _tieneCambios, value)) CambiosAlterados?.Invoke(this); } }

    /// <summary>Al cambiar <see cref="TieneCambios"/> (la lista marca la fila «sin guardar»).</summary>
    public event Action<FichaPlantillaVM>? CambiosAlterados;

    /// <summary>Al pulsar «Copiar de un asiento real…» (el editor abre el buscador de asientos).</summary>
    public event Action<FichaPlantillaVM>? CopiarDeAsientoRealPedido;

    /// <summary>Mensaje breve tras una acción (p. ej. «Cambiado en 3 fórmulas»).</summary>
    public string? Aviso { get => _aviso; set { if (Fijar(ref _aviso, value)) Avisar(nameof(HayAviso)); } }
    public bool HayAviso => !string.IsNullOrEmpty(_aviso);

    public string TextoSoloLectura => EsSistema
        ? $"Plantilla de sistema: la ejecuta su proceso ({_original.ClaveProceso}). Solo un administrador puede cambiarla."
        : "Tu perfil no puede cambiar las plantillas de asiento (hace falta el permiso MANTENIMIENTO.EDITAR).";

    public PestanaPlantilla Pestana { get => _pestana; set { if (Fijar(ref _pestana, value)) Avisar(nameof(IndicePestana)); } }
    public int IndicePestana { get => (int)_pestana; set => Pestana = (PestanaPlantilla)Math.Clamp(value, 0, 3); }

    // ================= General =================

    public string Nombre { get => _nombre; set { if (Fijar(ref _nombre, value ?? "")) { Avisar(nameof(Titulo)); Cambio(); } } }
    public string Titulo => _nombre.Trim().Length == 0 ? "Plantilla nueva" : _nombre.Trim();
    public string Descripcion { get => _descripcion; set { if (Fijar(ref _descripcion, value ?? "")) Cambio(); } }
    public string MotivoPropuesto { get => _motivo; set { if (Fijar(ref _motivo, value ?? "")) Cambio(); } }
    public bool AgruparPorCuenta { get => _agrupar; set { if (Fijar(ref _agrupar, value)) Cambio(); } }
    public bool Activa { get => _activa; set { if (Fijar(ref _activa, value)) Cambio(); } }

    /// <summary>Orden en la lista (de menor a mayor).</summary>
    public string Orden { get => _orden; set { if (Fijar(ref _orden, value ?? "")) Cambio(); } }

    /// <summary>En qué empresas se ofrece: todas o solo la de trabajo.</summary>
    public IReadOnlyList<OpcionPlantillaCampo<string?>> Empresas { get; }
    public OpcionPlantillaCampo<string?> Empresa { get => _empresa; set { if (value is not null && Fijar(ref _empresa, value)) Cambio(); } }

    public IReadOnlyList<OpcionPlantillaCampo<ClasePlantilla>> Clases => _clases.Any(c => c.Valor == _original.Clase)
        ? _clases : [.. _clases, new(_original.Clase, _original.Clase == ClasePlantilla.Proceso ? "Proceso" : "Asistente", "Solo la cambia el programa")];

    public OpcionPlantillaCampo<ClasePlantilla> Clase
    {
        get => _clase;
        set
        {
            if (value is null || !Fijar(ref _clase, value)) return;
            if (value.Valor == ClasePlantilla.Guia) _origen = OpcionOrigen(OrigenPlantilla.Ninguno);
            else if (_origen.Valor == OrigenPlantilla.Ninguno) _origen = _origenesCorreccion[0];
            OrigenCambiado();
        }
    }

    public bool EsGuia => _clase.Valor == ClasePlantilla.Guia;
    public bool PuedeElegirOrigen => !SoloLectura && !EsSistema && _clase.Valor == ClasePlantilla.Correccion;

    public IReadOnlyList<OpcionPlantillaCampo<OrigenPlantilla>> Origenes => _clase.Valor == ClasePlantilla.Correccion ? _origenesCorreccion : [_origen];

    public OpcionPlantillaCampo<OrigenPlantilla> Origen
    {
        get => _origen;
        set { if (value is not null && Fijar(ref _origen, value)) OrigenCambiado(); }
    }

    public IReadOnlyList<OpcionPlantillaCampo<Contabilidad.Plantillas.ReglaFecha>> ReglasFecha => _reglasFecha;
    public OpcionPlantillaCampo<Contabilidad.Plantillas.ReglaFecha> ReglaFecha { get => _reglaFecha; set { if (value is not null && Fijar(ref _reglaFecha, value)) Cambio(); } }
    public bool ParteDeOrigen => _origen.Valor is OrigenPlantilla.Asiento or OrigenPlantilla.Apunte;
    public bool PermitePorCadaApunte => ParteDeOrigen;

    /// <summary>Dónde la verá el usuario («Se ofrece en…»).</summary>
    public string SeOfreceEn => EsSistema
        ? $"No se ofrece: la ejecuta el proceso «{_original.ClaveProceso}»."
        : _clase.Valor switch
        {
            ClasePlantilla.Guia => "Asiento manual › Plantilla (lista de guías).",
            ClasePlantilla.Correccion => _origen.Valor switch
            {
                OrigenPlantilla.Subcuenta => "Mayor › clic derecho en la subcuenta › Corregir con una plantilla… (asistente de corrección).",
                OrigenPlantilla.Asiento => "Mayor › clic derecho en un apunte › Corregir con una plantilla…, sobre su asiento entero.",
                _ => "Mayor › clic derecho en un apunte › Corregir con una plantilla… (asistente de corrección).",
            },
            _ => "Solo la ofrece el programa.",
        } + (_activa ? "" : " Desactivada: no se ofrece hasta que la actives.");

    private void OrigenCambiado()
    {
        if (!ParteDeOrigen && _reglaFecha.Valor == Contabilidad.Plantillas.ReglaFecha.FechaOrigen) _reglaFecha = _reglasFecha[0];
        if (!_cargando) _ejemplo.PrepararPara(_origen.Valor);
        if (!ParteDeOrigen)
            foreach (var l in Lineas)
            {
                if (l.PorCadaApunte) l.PorCadaApunte = false;
                if (l.Lado is "MISMO") l.FijarCampo("Lado", "D");
                if (l.Lado is "CONTRARIO") l.FijarCampo("Lado", "H");
            }
        foreach (var l in Lineas) l.RefrescarOrigen();
        RehacerApuntesEjemplo();
        Avisar(nameof(Clase), nameof(Origen), nameof(Origenes), nameof(EsGuia), nameof(PuedeElegirOrigen), nameof(ReglaFecha), nameof(ParteDeOrigen), nameof(PermitePorCadaApunte),
            nameof(CamposOrigen), nameof(TextoCamposOrigen), nameof(TieneAsientoEjemplo), nameof(TieneSubcuentaEjemplo), nameof(SinOrigenEjemplo), nameof(Subcuenta), nameof(NombreSubcuenta));
        Cambio();
    }

    private OpcionPlantillaCampo<OrigenPlantilla> OpcionOrigen(OrigenPlantilla o) =>
        _origenesCorreccion.FirstOrDefault(x => x.Valor == o) ?? new(o, AyudaFormulas.TextoOrigen(o), o == OrigenPlantilla.Ninguno ? "Una guía no parte de nada: solo de sus datos" : "Lo fija su proceso");

    // ================= Datos de entrada =================

    public ObservableCollection<DatoFichaVM> Datos { get; }
    public DatoFichaVM? DatoSeleccionado { get => _datoSeleccionado; set => Fijar(ref _datoSeleccionado, value); }
    public ICommand AnadirDatoCommand { get; }
    public ICommand QuitarDatoCommand { get; }
    public ICommand SubirDatoCommand { get; }
    public ICommand BajarDatoCommand { get; }

    private void AnadirDato()
    {
        var n = 1;
        while (Datos.Any(d => string.Equals(d.Nombre, $"Dato{n}", StringComparison.OrdinalIgnoreCase))) n++;
        var d = new DatoFichaVM(this, new DatoEntrada($"Dato{n}", $"Dato {n}", TipoDato.Importe));
        Datos.Add(d);
        DatoSeleccionado = d;
        DatosAlterados();
    }

    private void QuitarDato()
    {
        if (DatoSeleccionado is not { } d) return;
        var i = Datos.IndexOf(d);
        Datos.Remove(d);
        DatoSeleccionado = Datos.ElementAtOrDefault(Math.Min(i, Datos.Count - 1));
        DatosAlterados();
    }

    private void MoverDato(int paso)
    {
        if (DatoSeleccionado is not { } d) return;
        var i = Datos.IndexOf(d);
        var j = i + paso;
        if (j < 0 || j >= Datos.Count) return;
        Datos.Move(i, j);
        DatosAlterados();
    }

    private void DatosAlterados()
    {
        RehacerValoresDatos();
        Avisar(nameof(AyudaDatos));
        Cambio();
    }

    internal void DatoCambiado(DatoFichaVM dato, bool estructura = false)
    {
        if (estructura) RehacerValoresDatos();
        Cambio();
    }

    /// <summary>
    /// Renombrar un dato cambia también todas las fórmulas que lo usan y su valor en el ejemplo, salvo que el nombre nuevo no sea válido o choque
    /// con otro nombre conocido (otro dato o un campo del origen): entonces solo cambia el dato, y la comprobación lo marca.
    /// </summary>
    internal void DatoRenombrado(DatoFichaVM dato, string viejo, string nuevo)
    {
        var otros = Datos.Where(d => d != dato).Select(d => d.Nombre).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var cambios = 0;
        if (viejo.Length > 0 && ComprobadorPlantillas.NombreValido.IsMatch(viejo) && ComprobadorPlantillas.NombreValido.IsMatch(nuevo)
            && !otros.Contains(viejo) && !otros.Contains(nuevo) && !AyudaFormulas.NombresDelOrigen(_origen.Valor).Contains(nuevo)
            && !string.Equals(viejo, nuevo, StringComparison.OrdinalIgnoreCase))
        {
            string R(string f) { var (t, n) = Formula.Renombrar(f, viejo, nuevo); cambios += n; return t; }
            foreach (var d in Datos)
                if (d.ValorPropuesto.Length > 0) { var t = R(d.ValorPropuesto); if (t != d.ValorPropuesto) d.FijarValorPropuesto(t); }
            foreach (var l in Lineas)
                foreach (var campo in new[] { "Cuenta", "Lado", "Importe", "Concepto", "Centro", "Condicion" })
                {
                    if (campo == "Lado" && ComprobadorPlantillas.LadosFijos.Contains(l.Lado.Trim().ToUpperInvariant())) continue;
                    var f = ValorLinea(l, campo);
                    if (f.Length == 0) continue;
                    var t = R(f);
                    if (t != f) l.FijarCampo(campo, t);
                }
            _ejemplo.RenombrarDato(viejo, nuevo);
            Aviso = cambios == 0 ? $"«{viejo}» ahora se llama «{nuevo}»." : $"«{viejo}» ahora se llama «{nuevo}»: cambiado también en {Formatos.Plural(cambios, "fórmula", "fórmulas")}.";
        }
        DatosAlterados();
    }

    // ================= Líneas =================

    public ObservableCollection<LineaFichaVM> Lineas { get; }
    /// <summary>Las líneas agrupadas por asiento.</summary>
    public ListCollectionView VistaLineas { get; }
    public LineaFichaVM? LineaSeleccionada
    {
        get => _lineaSeleccionada;
        set { if (Fijar(ref _lineaSeleccionada, value)) Avisar(nameof(OtrosAsientos)); }
    }

    public int NumeroAsientos => Lineas.Count == 0 ? 0 : Lineas.Max(l => l.NumeroAsiento);

    /// <summary>Los asientos a los que se puede pasar la línea seleccionada (menú «Pasar al asiento…»).</summary>
    public IReadOnlyList<OpcionAsiento> OtrosAsientos =>
        Enumerable.Range(1, NumeroAsientos).Where(n => n != _lineaSeleccionada?.NumeroAsiento)
            .Select(n => new OpcionAsiento(n, $"Al asiento {n}", new ComandoDelegado(() => PasarAAsiento(n), HayLinea))).ToList();

    public ICommand AnadirLineaCommand { get; }
    public ICommand AnadirAsientoCommand { get; }
    public ICommand InsertarEncimaCommand { get; }
    public ICommand DuplicarLineaCommand { get; }
    public ICommand SubirLineaCommand { get; }
    public ICommand BajarLineaCommand { get; }
    public ICommand PasarANuevoAsientoCommand { get; }
    public ICommand QuitarLineaCommand { get; }

    private bool HayLinea() => !SoloLectura && _lineaSeleccionada is not null;

    private LineaFichaVM NuevaLinea(int asiento, string lado) => new(this, new LineaPlantilla(asiento, 0, "", lado, "", "\"\""));

    private void AnadirLinea()
    {
        var asiento = _lineaSeleccionada?.NumeroAsiento ?? Math.Max(1, NumeroAsientos);
        var ultima = Lineas.LastOrDefault(l => l.NumeroAsiento == asiento);
        var lado = ultima?.Lado == "D" ? "H" : "D";
        var nueva = NuevaLinea(asiento, lado);
        Lineas.Insert(ultima is null ? Lineas.Count : Lineas.IndexOf(ultima) + 1, nueva);
        LineasAlteradas(nueva);
    }

    private void AnadirAsiento()
    {
        var n = NumeroAsientos + 1;
        Lineas.Add(NuevaLinea(n, "D"));
        var h = NuevaLinea(n, "H");
        Lineas.Add(h);
        LineasAlteradas(Lineas[^2]);
    }

    private void InsertarEncima()
    {
        if (_lineaSeleccionada is not { } l) return;
        var nueva = NuevaLinea(l.NumeroAsiento, "D");
        Lineas.Insert(Lineas.IndexOf(l), nueva);
        LineasAlteradas(nueva);
    }

    private void DuplicarLinea()
    {
        if (_lineaSeleccionada is not { } l) return;
        var copia = l.Copia();
        Lineas.Insert(Lineas.IndexOf(l) + 1, copia);
        LineasAlteradas(copia);
    }

    private bool PuedeMover(int paso)
    {
        if (_lineaSeleccionada is not { } l) return false;
        var j = Lineas.IndexOf(l) + paso;
        return j >= 0 && j < Lineas.Count && Lineas[j].NumeroAsiento == l.NumeroAsiento;
    }

    private void MoverLinea(int paso)
    {
        if (_lineaSeleccionada is not { } l || !PuedeMover(paso)) return;
        var i = Lineas.IndexOf(l);
        Lineas.Move(i, i + paso);
        LineasAlteradas(l);
    }

    /// <summary>Pasa la línea seleccionada al final del asiento <paramref name="numero"/> (uno nuevo si es el siguiente al último).</summary>
    public void PasarAAsiento(int numero)
    {
        if (_lineaSeleccionada is not { } l || numero == l.NumeroAsiento || numero < 1) return;
        Lineas.Remove(l);
        l.NumeroAsiento = numero;
        var ultima = Lineas.LastOrDefault(x => x.NumeroAsiento == numero);
        var antes = Lineas.Where(x => x.NumeroAsiento < numero).Select(Lineas.IndexOf).DefaultIfEmpty(-1).Max();
        Lineas.Insert(ultima is not null ? Lineas.IndexOf(ultima) + 1 : antes + 1, l);
        LineasAlteradas(l);
    }

    private void QuitarLinea()
    {
        if (_lineaSeleccionada is not { } l) return;
        var i = Lineas.IndexOf(l);
        Lineas.Remove(l);
        LineasAlteradas(Lineas.ElementAtOrDefault(Math.Min(i, Lineas.Count - 1)));
    }

    private void LineasAlteradas(LineaFichaVM? seleccionar)
    {
        Numerar();
        VistaLineas.Refresh();
        LineaSeleccionada = seleccionar;
        Avisar(nameof(NumeroAsientos), nameof(OtrosAsientos));
        Cambio();
    }

    /// <summary>Asientos 1, 2… sin huecos (en el orden en que aparecen) y posición de cada línea dentro de su asiento.</summary>
    private void Numerar()
    {
        var numeros = Lineas.Select(l => l.NumeroAsiento).Distinct().Order().ToList();
        foreach (var l in Lineas) l.NumeroAsiento = numeros.IndexOf(l.NumeroAsiento) + 1;
        // Ordenadas por asiento, conservando el orden dentro de cada uno.
        var ordenadas = Lineas.Select((l, i) => (l, i)).OrderBy(x => x.l.NumeroAsiento).ThenBy(x => x.i).Select(x => x.l).ToList();
        for (var i = 0; i < ordenadas.Count; i++)
            if (!ReferenceEquals(Lineas[i], ordenadas[i])) Lineas.Move(Lineas.IndexOf(ordenadas[i]), i);
        foreach (var g in Lineas.GroupBy(l => l.NumeroAsiento))
        {
            var k = 1;
            foreach (var l in g) l.Posicion = k++;
        }
    }

    internal void LineaCambiada() => Cambio();

    private static string ValorLinea(LineaFichaVM l, string campo) => campo switch
    {
        "Cuenta" => l.Cuenta, "Lado" => l.Lado, "Importe" => l.Importe, "Concepto" => l.Concepto, "Centro" => l.Centro, "Condicion" => l.Condicion, _ => "",
    };

    // ================= Ejemplo =================

    public bool TieneAsientoEjemplo => ParteDeOrigen;
    public bool TieneSubcuentaEjemplo => _origen.Valor == OrigenPlantilla.Subcuenta;
    public bool SinOrigenEjemplo => !TieneAsientoEjemplo && !TieneSubcuentaEjemplo;
    public bool EsDeProceso => _origen.Valor == OrigenPlantilla.Proceso;

    public ObservableCollection<ApunteEjemploVM> ApuntesEjemplo { get; }
    public ApunteEjemploVM? ApunteEjemploSeleccionado { get => _apunteSeleccionado; set => Fijar(ref _apunteSeleccionado, value); }
    public ObservableCollection<ValorDatoVM> ValoresDatos { get; }
    public bool HayValoresDatos => ValoresDatos.Count > 0;

    public ICommand AnadirApunteEjemploCommand { get; }
    public ICommand QuitarApunteEjemploCommand { get; }
    public ICommand CopiarDeAsientoRealCommand { get; }
    public ICommand IrAPestanaCommand { get; }

    /// <summary>El apunte del ejemplo que se tendría seleccionado en el Mayor.</summary>
    public ApunteEjemploVM? ApunteOrigenEjemplo
    {
        get => _apunteOrigen;
        set
        {
            if (value is null || !Fijar(ref _apunteOrigen, value)) return;
            _ejemplo.ApunteOrigen = ApuntesEjemplo.IndexOf(value) + 1;
            foreach (var a in ApuntesEjemplo) a.RefrescarOrigen();
            EjemploCambiado();
        }
    }

    public string FechaAsientoEjemplo
    {
        get => _fechaEjemplo;
        set
        {
            if (!Fijar(ref _fechaEjemplo, value ?? "")) return;
            if (DateTime.TryParseExact(_fechaEjemplo.Trim(), ["dd/MM/yyyy", "d/M/yyyy"], Formatos.Cultura, System.Globalization.DateTimeStyles.None, out var f)) _ejemplo.FechaAsiento = f;
            EjemploCambiado();
        }
    }

    public string DescripcionAsientoEjemplo { get => _ejemplo.DescripcionAsiento; set { _ejemplo.DescripcionAsiento = value ?? ""; Avisar(); EjemploCambiado(); } }

    public string Subcuenta
    {
        get => _ejemplo.Subcuenta;
        set
        {
            var nuevo = (value ?? "").Trim();
            if (nuevo == _ejemplo.Subcuenta) return;
            var nombre = _ejemplo.NombreCuenta(_ejemplo.Subcuenta);
            _ejemplo.Subcuenta = nuevo;
            if (nombre is not null && _ejemplo.NombreCuenta(nuevo) is null) _ejemplo.PonerNombreCuenta(nuevo, nombre);
            Avisar(nameof(Subcuenta), nameof(NombreSubcuenta));
            EjemploCambiado();
        }
    }

    public string NombreSubcuenta { get => _ejemplo.NombreCuenta(_ejemplo.Subcuenta) ?? ""; set { _ejemplo.PonerNombreCuenta(_ejemplo.Subcuenta, value); Avisar(); EjemploCambiado(); } }
    public string Saldo { get => _saldo; set { if (Fijar(ref _saldo, value ?? "")) { _ejemplo.Saldo = ApunteEjemploVM.Leer(_saldo); EjemploCambiado(); } } }
    public string SaldoApertura { get => _saldoApertura; set { if (Fijar(ref _saldoApertura, value ?? "")) { _ejemplo.SaldoApertura = ApunteEjemploVM.Leer(_saldoApertura); EjemploCambiado(); } } }

    public string EjercicioEjemplo
    {
        get => _ejemplo.Ejercicio.ToString(Formatos.Cultura);
        set { if (int.TryParse(value, out var e) && e is > 1900 and < 3000) { _ejemplo.Ejercicio = e; EjemploCambiado(); } Avisar(); }
    }

    public string CuentaCuadres { get => _ejemplo.CuentaCuadres ?? ""; set { _ejemplo.CuentaCuadres = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Avisar(); EjemploCambiado(); } }
    public string CuentaTesoreria { get => _ejemplo.CuentaTesoreria ?? ""; set { _ejemplo.CuentaTesoreria = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Avisar(); EjemploCambiado(); } }

    internal string? NombreCuentaEjemplo(string? codigo) => _ejemplo.NombreCuenta(codigo);
    internal void PonerNombreCuentaEjemplo(string? codigo, string? nombre) => _ejemplo.PonerNombreCuenta(codigo, nombre);
    internal string? ValorDatoEjemplo(string nombre) => _ejemplo.Datos.GetValueOrDefault(nombre);
    internal void PonerValorDatoEjemplo(string nombre, string? valor)
    {
        _ejemplo.Datos[nombre] = string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        EjemploCambiado();
    }

    private void AnadirApunteEjemplo()
    {
        var a = new ApunteEjemplo { Concepto = _ejemplo.Apuntes.LastOrDefault()?.Concepto, Documento = _ejemplo.Apuntes.LastOrDefault()?.Documento };
        _ejemplo.Apuntes.Add(a);
        var vm = new ApunteEjemploVM(this, a);
        ApuntesEjemplo.Add(vm);
        ApunteEjemploSeleccionado = vm;
        EjemploCambiado();
    }

    private void QuitarApunteEjemplo()
    {
        if (_apunteSeleccionado is not { } a) return;
        var i = ApuntesEjemplo.IndexOf(a);
        _ejemplo.Apuntes.Remove(a.Apunte);
        ApuntesEjemplo.Remove(a);
        if (_apunteOrigen == a) _apunteOrigen = ApuntesEjemplo.ElementAtOrDefault(Math.Min(i, ApuntesEjemplo.Count - 1));
        _ejemplo.ApunteOrigen = _apunteOrigen is null ? 1 : ApuntesEjemplo.IndexOf(_apunteOrigen) + 1;
        foreach (var x in ApuntesEjemplo) x.RefrescarOrigen();
        ApunteEjemploSeleccionado = ApuntesEjemplo.ElementAtOrDefault(Math.Min(i, ApuntesEjemplo.Count - 1));
        EjemploCambiado();
    }

    /// <summary>Pone en el ejemplo un asiento real (lo trae el editor con el servicio).</summary>
    public void PonerEjemploDe(PlantillaAsiento conEjemplo)
    {
        var nuevo = EjemploEditable.Leer(conEjemplo.Ejemplo);
        _ejemplo.CopiarAsiento(nuevo.FechaAsiento ?? DateTime.Today, nuevo.DescripcionAsiento, nuevo.Apuntes, nuevo.Cuentas, nuevo.ApunteOrigen);
        _fechaEjemplo = _ejemplo.FechaAsiento is { } f ? Formatos.Fecha(f) : "";
        RehacerApuntesEjemplo();
        Avisar(nameof(FechaAsientoEjemplo), nameof(DescripcionAsientoEjemplo));
        Aviso = "Asiento copiado en el ejemplo: elige el apunte de origen y retócalo si hace falta.";
        EjemploCambiado();
    }

    private void RehacerApuntesEjemplo()
    {
        ApuntesEjemplo.Clear();
        foreach (var a in _ejemplo.Apuntes) ApuntesEjemplo.Add(new ApunteEjemploVM(this, a));
        _apunteOrigen = ApuntesEjemplo.ElementAtOrDefault(_ejemplo.ApunteOrigen - 1);
        _fechaEjemplo = _ejemplo.FechaAsiento is { } f ? Formatos.Fecha(f) : _fechaEjemplo;
        _saldo = Formatos.Numero(_ejemplo.Saldo);
        _saldoApertura = Formatos.Numero(_ejemplo.SaldoApertura);
        Avisar(nameof(ApunteOrigenEjemplo), nameof(FechaAsientoEjemplo), nameof(DescripcionAsientoEjemplo), nameof(Saldo), nameof(SaldoApertura), nameof(CuentaCuadres), nameof(CuentaTesoreria));
    }

    private void RehacerValoresDatos()
    {
        ValoresDatos.Clear();
        foreach (var (d, i) in Datos.Select((d, i) => (d, i)))
            if (d.Nombre.Length > 0) ValoresDatos.Add(new ValorDatoVM(this, d.Construir(i + 1)));
        Avisar(nameof(HayValoresDatos));
    }

    internal void EjemploCambiado() => Cambio();

    // ================= Ayuda de fórmulas =================

    public IReadOnlyList<ElementoAyuda> CamposOrigen => AyudaFormulas.CamposOrigen(_origen.Valor);
    public string TextoCamposOrigen => _origen.Valor switch
    {
        OrigenPlantilla.Ninguno => "Una guía no tiene campos de origen: usa sus datos de entrada.",
        OrigenPlantilla.Proceso => "Los campos los pone su proceso.",
        _ => $"Del {AyudaFormulas.TextoOrigen(_origen.Valor).ToLowerInvariant()} de origen" + (ParteDeOrigen ? " (también con «Origen.» delante: Origen.Importe)" : ""),
    };
    public IReadOnlyList<ElementoAyuda> AyudaEmpresa => AyudaFormulas.Empresa;
    public IReadOnlyList<ElementoAyuda> Funciones => AyudaFormulas.Funciones;
    public IReadOnlyList<ElementoAyuda> Operadores => AyudaFormulas.Operadores;
    public IReadOnlyList<ElementoAyuda> AyudaDatos =>
        Datos.Where(d => d.Nombre.Length > 0).Select(d => new ElementoAyuda(d.Nombre, $"Dato de entrada: {(d.Etiqueta.Length > 0 ? d.Etiqueta : d.Nombre)}")).ToList();

    // ================= Vista previa y comprobación =================

    public ObservableCollection<AsientoPrevioVM> AsientosPrevios { get; } = [];
    public ObservableCollection<ProblemaVM> Problemas { get; } = [];
    public bool HayVistaPrevia => AsientosPrevios.Count > 0;
    public bool HayProblemas => Problemas.Count > 0;
    public bool Comprobando { get => _comprobando; private set => Fijar(ref _comprobando, value); }
    public ComprobacionPlantilla? Comprobacion => _comprobacion;
    public int NumeroErrores => _comprobacion?.Errores.Count ?? 0;
    public bool SePuedeGuardar => !SoloLectura && _comprobacion is { SePuedeGuardar: true };

    public string EstadoVistaPrevia => _comprobacion is null ? ""
        : NumeroErrores > 0 ? $"{Formatos.Plural(NumeroErrores, "error", "errores")}: no se puede guardar"
        : AsientosPrevios.All(a => a.Cuadra) && HayVistaPrevia ? "Con el ejemplo, cuadra"
        : HayVistaPrevia ? "No cuadra" : "Sin vista previa";

    public bool EstadoCorrecto => NumeroErrores == 0 && HayVistaPrevia && AsientosPrevios.All(a => a.Cuadra);

    public string CuentasNuevas => _comprobacion?.VistaPrevia is { } v && v.CuentasNuevas.Count > 0
        ? "Se crearían: " + string.Join(", ", v.CuentasNuevas.Select(c => $"{c.Codigo} {c.Nombre}")) : "";

    public int ErroresGeneral => Contar(PestanaPlantilla.General);
    public int ErroresDatos => Contar(PestanaPlantilla.Datos);
    public int ErroresLineas => Contar(PestanaPlantilla.Lineas);
    public int ErroresEjemplo => Contar(PestanaPlantilla.Ejemplo);
    public string TituloGeneral => Titular("General", ErroresGeneral);
    public string TituloDatos => Titular($"Datos de entrada ({Datos.Count})", ErroresDatos);
    public string TituloLineas => Titular($"Líneas ({Lineas.Count})", ErroresLineas);
    public string TituloEjemplo => Titular("Ejemplo", ErroresEjemplo);

    private int Contar(PestanaPlantilla p) => _comprobacion?.Errores.Count(e => e.Pestana == p) ?? 0;
    private static string Titular(string t, int n) => n == 0 ? t : $"{t} · {n} ⚠";

    // ----- errores de la pestaña General, para el borde rojo -----
    public string? ErrorNombre => ErrorGeneral("Nombre");
    public string? ErrorOrigen => ErrorGeneral("Origen") ?? ErrorGeneral("Clase");
    public string? ErrorReglaFecha => ErrorGeneral("ReglaFecha");
    public string? ErrorMotivo => ErrorGeneral("MotivoPropuesto");
    private string? ErrorGeneral(string campo) => _comprobacion?.Errores.FirstOrDefault(e => e.Pestana == PestanaPlantilla.General && e.Campo == campo)?.Mensaje;

    /// <summary>Cualquier cambio: marca si hay cambios y programa la vista previa (con el retardo).</summary>
    private void Cambio()
    {
        if (_cargando) return;
        Aviso = Aviso is { } a && a.Contains("ahora se llama", StringComparison.Ordinal) ? a : null;
        TieneCambios = EsNueva || !CatalogoSerie.MismoContenido(_base, Construir());
        Avisar(nameof(SeOfreceEn), nameof(TituloDatos), nameof(TituloLineas));
        Programar();
    }

    private async void Programar()
    {
        var version = ++_version;
        if (RetardoVistaPrevia <= TimeSpan.Zero) { RecalcularAhora(); return; }
        Comprobando = true;
        await Task.Delay(RetardoVistaPrevia);
        if (version != _version) return;
        RecalcularAhora();
    }

    /// <summary>Comprueba la plantilla tal como está y rehace la vista previa y los errores (sin esperar al retardo).</summary>
    public void RecalcularAhora()
    {
        _version++;
        Comprobando = false;
        var p = Construir();
        _comprobacion = ComprobadorPlantillas.Comprobar(p);

        AsientosPrevios.Clear();
        if (_comprobacion.VistaPrevia is { } v)
        {
            var nombres = _comprobacion.Ejemplo?.Entorno.Cuentas;
            foreach (var a in v.Asientos)
                AsientosPrevios.Add(new AsientoPrevioVM(a.NumeroAsiento, a.Fecha, a.Descripcion, a.Apuntes.Select(x => new LineaPreviaVM(x.Cuenta,
                    x.NombreCuentaNueva ?? (nombres is not null && nombres.TryGetValue(x.Cuenta, out var n) ? n : ""), x.NombreCuentaNueva is not null,
                    x.Debe, x.Haber, x.Concepto ?? "", x.CentroTexto ?? (x.IdCentroCoste is int c ? c.ToString(Formatos.Cultura) : ""))).ToList()));
        }

        Problemas.Clear();
        foreach (var pr in _comprobacion.Problemas.OrderBy(x => x.EsAviso).ThenBy(x => x.Pestana))
            Problemas.Add(new ProblemaVM(pr, Arreglar, IrA));

        for (var i = 0; i < Datos.Count; i++)
            Datos[i].PonerErrores(_comprobacion.Problemas.Where(x => x.Pestana == PestanaPlantilla.Datos && x.Indice == i));
        for (var i = 0; i < Lineas.Count; i++)
            Lineas[i].PonerErrores(_comprobacion.Problemas.Where(x => x.Pestana == PestanaPlantilla.Lineas && x.Indice == i));

        Avisar(nameof(HayVistaPrevia), nameof(HayProblemas), nameof(Comprobacion), nameof(NumeroErrores), nameof(SePuedeGuardar), nameof(EstadoVistaPrevia), nameof(EstadoCorrecto),
            nameof(CuentasNuevas), nameof(ErroresGeneral), nameof(ErroresDatos), nameof(ErroresLineas), nameof(ErroresEjemplo), nameof(TituloGeneral), nameof(TituloDatos),
            nameof(TituloLineas), nameof(TituloEjemplo), nameof(ErrorNombre), nameof(ErrorOrigen), nameof(ErrorReglaFecha), nameof(ErrorMotivo));
        Recalculada?.Invoke();
    }

    /// <summary>Tras cada recálculo de la vista previa.</summary>
    public event Action? Recalculada;

    /// <summary>Aplica la fórmula corregida de un problema con un nombre mal escrito («Cambiar a …»).</summary>
    public void Arreglar(ProblemaPlantilla p)
    {
        if (SoloLectura || p.FormulaCorregida is not { } formula || p.Indice is not int i || p.Campo is not { } campo) return;
        if (p.Pestana == PestanaPlantilla.Datos && i < Datos.Count && campo == "ValorPropuesto") Datos[i].FijarValorPropuesto(formula);
        else if (p.Pestana == PestanaPlantilla.Lineas && i < Lineas.Count) Lineas[i].FijarCampo(campo, formula);
        else return;
        Cambio();
    }

    /// <summary>Lleva a la pestaña y a la fila del problema.</summary>
    public void IrA(ProblemaPlantilla p)
    {
        Pestana = p.Pestana;
        if (p.Indice is not int i) return;
        if (p.Pestana == PestanaPlantilla.Datos && i < Datos.Count) DatoSeleccionado = Datos[i];
        if (p.Pestana == PestanaPlantilla.Lineas && i < Lineas.Count) LineaSeleccionada = Lineas[i];
    }

    // ================= Construir =================

    /// <summary>La plantilla tal como está en la ficha.</summary>
    public PlantillaAsiento Construir()
    {
        var datos = Datos.Select((d, i) => d.Construir(i + 1)).ToList();
        // En el orden de la colección, que siempre está ordenada por asiento (los índices de los errores son los de esta lista).
        var lineas = Lineas.Select(l => l.Construir(l.Posicion)).ToList();
        return _original with
        {
            Nombre = _nombre.Trim(),
            Descripcion = _descripcion.Trim(),
            MotivoPropuesto = string.IsNullOrWhiteSpace(_motivo) ? null : _motivo.Trim(),
            Clase = _clase.Valor,
            Origen = _origen.Valor,
            ReglaFecha = _reglaFecha.Valor,
            AgruparPorCuenta = _agrupar,
            Orden = int.TryParse(_orden.Trim(), out var orden) && orden > 0 ? orden : _original.Orden,
            IdSociedad = _empresa.Valor,
            Activa = _activa,
            Datos = datos,
            Lineas = lineas,
            // Lo que el editor no toca del ejemplo (los registros de un proceso) se conserva al escribirlo.
            Ejemplo = SoloLectura ? _original.Ejemplo : _ejemplo.Json(_origen.Valor, datos.Select(d => d.Nombre)),
        };
    }

    /// <summary>Tras guardar: la guardada pasa a ser el original (sin cambios).</summary>
    public void Guardada(PlantillaAsiento guardada)
    {
        _original = guardada;
        Avisar(nameof(Original), nameof(IdPlantilla), nameof(EsNueva), nameof(EsDeSerie));
        _base = Construir();
        TieneCambios = false;
    }
}

/// <summary>Un asiento al que pasar una línea (menú contextual).</summary>
public sealed record OpcionAsiento(int Numero, string Texto, ICommand Comando);
