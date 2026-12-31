using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Modelos;

namespace ProConta.WhatsApp.UI;

/// <summary>Un hueco de la plantilla elegida, con su valor y el ejemplo que se dio a Meta.</summary>
public sealed class HuecoVM : ModeloVista
{
    private readonly Action _cambiado;
    private string _valor = "";

    internal HuecoVM(HuecoPlantilla hueco, Action cambiado)
    {
        Hueco = hueco;
        _cambiado = cambiado;
    }

    internal HuecoPlantilla Hueco { get; }
    public string Rotulo => Hueco.Rotulo;
    public string Ayuda => Hueco.Ejemplo is { Length: > 0 } e ? $"Lo que va en {{{{{Hueco.Nombre}}}}}; por ejemplo: {e}" : $"Lo que va en {{{{{Hueco.Nombre}}}}} de la plantilla";
    public string Ejemplo => Hueco.Ejemplo is { Length: > 0 } e ? $"p. ej. {e}" : "";
    public string Valor { get => _valor; set { if (Fijar(ref _valor, value ?? "")) _cambiado(); } }
}

/// <summary>Una plantilla en la lista de la ventana, con su aviso si no se puede mandar.</summary>
public sealed record OpcionPlantilla(PlantillaWhatsApp Plantilla, bool DelIdioma, bool ConDocumento = false)
{
    public string? Motivo => Plantilla.MotivoNoEnviablePara(ConDocumento);
    public string Texto => Plantilla.Descripcion + (Motivo is null ? "" : ConDocumento && Plantilla.Aprobada ? " · sin cabecera de documento" : " · no disponible");
    public bool Enviable => Motivo is null;
    public override string ToString() => Texto;
}

/// <summary>
/// Ventana «Enviar WhatsApp…» (integraciones/whatsapp E2): el móvil (de los que tienen la casilla WhatsApp), la plantilla aprobada (primero las
/// del idioma del móvil: español si es +34, inglés si no), sus huecos y la vista previa del mensaje como lo verá el cliente.
/// </summary>
public sealed class EnviarWhatsAppVM : ModeloVista
{
    private readonly ModuloWhatsApp _modulo;
    private IReadOnlyList<PlantillaWhatsApp> _plantillas;
    private MovilWhatsApp? _movil;
    private OpcionPlantilla? _plantilla;
    private IReadOnlyList<OpcionPlantilla> _opciones = [];
    private bool _enviando;
    private string? _error;

    internal EnviarWhatsAppVM(ModuloWhatsApp modulo, int? idTercero, string nombre, IReadOnlyList<MovilWhatsApp> moviles, IReadOnlyList<PlantillaWhatsApp> plantillas, string? movil,
        DocumentoWhatsApp? documento = null)
    {
        _modulo = modulo;
        Documento = documento;
        _plantillas = plantillas;
        IdTercero = idTercero;
        Nombre = nombre;
        Moviles = moviles;
        var normalizado = ClienteWhatsApp.NormalizarMovil(movil);
        _movil = moviles.FirstOrDefault(m => m.Movil == normalizado) ?? moviles.FirstOrDefault();
        EnviarCommand = new ComandoDelegado(() => _ = EnviarAsync(), () => PuedeEnviar);
        LeerPlantillasCommand = new ComandoDelegado(() => _ = LeerPlantillasAsync(), () => !_enviando);
        RehacerOpciones();
    }

    /// <summary>El tercero al que se escribe; null si es un móvil sin tercero (desde la pantalla de WhatsApp).</summary>
    public int? IdTercero { get; }
    public string Nombre { get; }
    public string TituloVentana => Documento is { } d ? $"Enviar {d.Descripcion} por WhatsApp a {Nombre}" : $"Enviar WhatsApp a {Nombre}";

    /// <summary>El PDF que va en la cabecera de la plantilla (factura, contrato, certificado…); null en un mensaje sin documento (E4).</summary>
    public DocumentoWhatsApp? Documento { get; }
    public bool HayDocumento => Documento is not null;
    public string TextoDocumento => Documento is { } d ? $"{d.NombreFichero} · {TamanoLegible(d.Contenido.Length)}" : "";
    public string AyudaDocumento => "Va en la cabecera de la plantilla: solo sirven las plantillas aprobadas con cabecera «Documento». El cliente lo verá como un PDF que puede abrir y guardar.";
    public IReadOnlyList<MovilWhatsApp> Moviles { get; }

    public MovilWhatsApp? MovilElegido
    {
        get => _movil;
        set { if (Fijar(ref _movil, value)) RehacerOpciones(); }
    }

    public IReadOnlyList<OpcionPlantilla> Plantillas { get => _opciones; private set => Fijar(ref _opciones, value); }

    public OpcionPlantilla? OpcionElegida
    {
        get => _plantilla;
        set
        {
            if (!Fijar(ref _plantilla, value)) return;
            Huecos.Clear();
            foreach (var h in value?.Plantilla.Huecos ?? []) Huecos.Add(new HuecoVM(h, Refrescar) { Valor = Sugerencia(h) });
            Error = null;
            Avisar(nameof(PlantillaElegida), nameof(HayHuecos), nameof(MotivoNoEnviable), nameof(Categoria));
            Refrescar();
        }
    }

    public PlantillaWhatsApp? PlantillaElegida => _plantilla?.Plantilla;
    public ObservableCollection<HuecoVM> Huecos { get; } = [];
    public bool HayHuecos => Huecos.Count > 0;
    public bool HayPlantillas => _opciones.Count > 0;
    public string? MotivoNoEnviable => PlantillaElegida?.MotivoNoEnviablePara(HayDocumento);
    public string Categoria => PlantillaElegida is { } p ? $"Categoría {TextoCategoria(p.Categoria)} · {PlantillaWhatsApp.TextoEstado(p.Estado)}" : "";

    public string IdiomaSugerido => PlantillaWhatsApp.TextoIdioma(PlantillaWhatsApp.IdiomaParaMovil(_movil?.Movil));
    public string AyudaIdioma => $"Para este móvil se proponen primero las plantillas en {IdiomaSugerido} (+34 español, +49/+43 alemán, +33 francés, +39 italiano; otro prefijo, inglés).";

    /// <summary>El mensaje tal como lo verá el cliente, con lo escrito en los huecos.</summary>
    public string VistaPrevia => PlantillaElegida?.Componer(Valores(), Documento?.NombreFichero) ?? "";

    public string? Error { get => _error; private set { if (Fijar(ref _error, value)) Avisar(nameof(HayError)); } }
    public bool HayError => !string.IsNullOrWhiteSpace(_error);

    public bool Enviando { get => _enviando; private set { if (Fijar(ref _enviando, value)) Avisar(nameof(PuedeEnviar)); } }

    public bool PuedeEnviar => !_enviando && _movil is not null && PlantillaElegida is { } p && p.MotivoNoEnviablePara(HayDocumento) is null && p.HuecosVacios(Valores()).Count == 0;

    public string AyudaEnviar => _movil is null ? "Elige el móvil"
        : PlantillaElegida is null ? "Elige una plantilla"
        : MotivoNoEnviable is { } m ? m
        : PlantillaElegida.HuecosVacios(Valores()) is { Count: > 0 } v ? $"Rellena {(v.Count == 1 ? "el hueco" : "los huecos")}: {string.Join(", ", v.Select(h => h.Rotulo))}"
        : Documento is { } d ? $"Envía {d.NombreFichero} a {_movil.Valor} por WhatsApp" : $"Envía la plantilla a {_movil.Valor} por WhatsApp";

    public ICommand EnviarCommand { get; }
    public ICommand LeerPlantillasCommand { get; }

    /// <summary>Se ha enviado: la ventana se cierra.</summary>
    public event EventHandler? Enviado;

    internal IReadOnlyDictionary<string, string> Valores() => Huecos.ToDictionary(h => h.Hueco.Clave, h => h.Valor, StringComparer.Ordinal);

    private void Refrescar() => Avisar(nameof(VistaPrevia), nameof(PuedeEnviar), nameof(AyudaEnviar));

    private void RehacerOpciones()
    {
        var idioma = PlantillaWhatsApp.IdiomaParaMovil(_movil?.Movil);
        var anterior = PlantillaElegida;
        Plantillas = _plantillas
            .Where(p => !string.Equals(p.Estado, "DELETED", StringComparison.OrdinalIgnoreCase) && !string.Equals(p.Estado, "PENDING_DELETION", StringComparison.OrdinalIgnoreCase))
            .Select(p => new OpcionPlantilla(p, p.EsDelIdioma(idioma), HayDocumento))
            .OrderByDescending(o => o.Enviable).ThenByDescending(o => o.DelIdioma).ThenBy(o => o.Plantilla.Nombre, StringComparer.CurrentCulture).ThenBy(o => o.Plantilla.Idioma)
            .ToList();
        OpcionElegida = (anterior is null ? null : Plantillas.FirstOrDefault(o => o.Plantilla.Nombre == anterior.Nombre && o.Plantilla.EsDelIdioma(idioma)))
            ?? Plantillas.FirstOrDefault(o => o.Enviable && o.DelIdioma) ?? Plantillas.FirstOrDefault(o => o.Enviable);
        Avisar(nameof(HayPlantillas), nameof(IdiomaSugerido), nameof(AyudaIdioma));
        Refrescar();
    }

    private async Task LeerPlantillasAsync()
    {
        Enviando = true;
        try
        {
            var r = await _modulo.Contexto.Servicio.ActualizarPlantillasAsync(_modulo.Contexto.IdSociedad);
            if (!r.EsCorrecto) { Error = r.Errores[0].Mensaje + (r.Errores[0].AccionCorrectora is { } a ? " " + a : ""); return; }
            _plantillas = r.Valor;
            Error = null;
            RehacerOpciones();
        }
        finally { Enviando = false; }
    }

    internal async Task EnviarAsync()
    {
        if (!PuedeEnviar || _movil is null || PlantillaElegida is not { } plantilla) return;
        Enviando = true;
        Error = null;
        try
        {
            var r = await _modulo.Contexto.Servicio.EnviarPlantillaAsync(_modulo.Contexto.IdSociedad, IdTercero, _movil.Movil, plantilla, Valores(), _modulo.Contexto.Operador,
                documento: Documento);
            if (r.EsCorrecto) { Enviado?.Invoke(this, EventArgs.Empty); return; }
            var apuntado = r.Errores[0].Codigo is "WhatsApp.ErrorMeta" or "WhatsApp.SinConexion" or "WhatsApp.SinIdMensaje";
            if (apuntado) await _modulo.RefrescarAsync(IdTercero);
            _modulo.Dialogos.MostrarErrores("No se ha enviado el WhatsApp", r.Errores, apuntado ? "Queda apuntado como fallido en la conversación." : null);
        }
        finally { Enviando = false; }
    }

    /// <summary>Valor propuesto para un hueco: lo que da el documento con ese nombre (nombre, numero, importe…) o el nombre del tercero.</summary>
    private string Sugerencia(HuecoPlantilla h)
    {
        if (Documento?.Sugerencias is { } s)
            foreach (var (clave, valor) in s)
                if (string.Equals(clave, h.Nombre, StringComparison.OrdinalIgnoreCase)) return valor;
        return h.Nombre.Equals("nombre", StringComparison.OrdinalIgnoreCase) || h.Nombre.Equals("cliente", StringComparison.OrdinalIgnoreCase) ? Nombre : "";
    }

    internal static string TamanoLegible(long bytes) => bytes < 1024 * 1024
        ? $"{Math.Max(1, bytes / 1024)} KB" : $"{bytes / (1024.0 * 1024):0.0} MB".Replace('.', ',');

    private static string TextoCategoria(string c) => c.ToUpperInvariant() switch
    {
        "UTILITY" => "utilidad", "MARKETING" => "marketing", "AUTHENTICATION" => "autenticación", _ => c.ToLowerInvariant(),
    };
}
