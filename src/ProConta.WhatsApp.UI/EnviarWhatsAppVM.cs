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
    private bool _ventanaAbierta;
    private string _textoVentana = "";
    private bool _sinPlantilla;
    private string _pie = "";
    private int _comprobacion;
    private readonly string? _firma;

    internal EnviarWhatsAppVM(ModuloWhatsApp modulo, int? idTercero, string nombre, IReadOnlyList<MovilWhatsApp> moviles, IReadOnlyList<PlantillaWhatsApp> plantillas, string? movil,
        DocumentoWhatsApp? documento = null, string? firma = null)
    {
        _modulo = modulo;
        _firma = firma;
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

    // ---------- documento sin plantilla dentro de las 24 horas (E7c) ----------

    /// <summary>Con documento y la ventana de 24 horas abierta para el móvil elegido: se puede mandar sin plantilla.</summary>
    public bool PuedeSinPlantilla => HayDocumento && _ventanaAbierta;

    /// <summary>«Puedes escribirle durante 3 h…» o por qué solo vale una plantilla, para el móvil elegido.</summary>
    public string TextoVentana { get => _textoVentana; private set => Fijar(ref _textoVentana, value); }

    /// <summary>Manda el documento sin plantilla (solo dentro de las 24 horas), con un texto al pie opcional.</summary>
    public bool SinPlantilla
    {
        get => _sinPlantilla && PuedeSinPlantilla;
        set { if (Fijar(ref _sinPlantilla, value)) { Avisar(nameof(ConPlantilla)); Refrescar(); } }
    }

    public bool ConPlantilla => !SinPlantilla;

    /// <summary>Texto al pie del documento cuando va sin plantilla.</summary>
    public string Pie { get => _pie; set { if (Fijar(ref _pie, value ?? "")) Refrescar(); } }

    /// <summary>
    /// Con documento, ninguna plantilla aprobada lo admite y la ventana de 24 horas está cerrada: por qué no se puede y cómo arreglarlo.
    /// </summary>
    public string? AvisoSinPlantillaDocumento => HayDocumento && !_ventanaAbierta && !_opciones.Any(o => o.Enviable)
        ? "No hay ninguna plantilla aprobada con cabecera «Documento» y han pasado más de 24 h desde el último mensaje de este móvil (o no ha escrito nunca). " +
          "Crea la plantilla envio_documento en Configuración › Parámetros y tablas › Integraciones › WhatsApp › pestaña «Plantillas» y espera a que Meta la apruebe, " +
          "o pide al cliente que te escriba: durante 24 horas podrás mandarle el documento sin plantilla."
        : null;

    private async Task ComprobarVentanaAsync()
    {
        var vez = ++_comprobacion;
        var movil = _movil?.Movil;
        DateTime? ultimo = null;
        if (HayDocumento && movil is not null)
        {
            try { ultimo = await _modulo.Contexto.Servicio.UltimoRecibidoAsync(_modulo.Contexto.IdSociedad, movil); }
            catch (Exception) { ultimo = null; } // Solo es una ayuda: si no se puede leer, se ofrece la plantilla como siempre.
        }
        if (vez != _comprobacion) return;
        var ahora = DateTime.Now;
        var antes = _ventanaAbierta;
        _ventanaAbierta = movil is not null && Ventana24h.Restante(ultimo, ahora) is not null;
        TextoVentana = HayDocumento && movil is not null ? Ventana24h.Texto(ultimo, ahora) : "";
        // Al abrirse la ventana se propone sin plantilla: no hace falta tener envio_documento aprobada.
        if (_ventanaAbierta && !antes) _sinPlantilla = true;
        Avisar(nameof(PuedeSinPlantilla), nameof(SinPlantilla), nameof(ConPlantilla), nameof(AvisoSinPlantillaDocumento));
        Refrescar();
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
    public string? MotivoNoEnviable => SinPlantilla ? null : PlantillaElegida?.MotivoNoEnviablePara(HayDocumento);
    public string Categoria => PlantillaElegida is { } p ? $"Categoría {TextoCategoria(p.Categoria)} · {PlantillaWhatsApp.TextoEstado(p.Estado)}" : "";

    public string IdiomaSugerido => PlantillaWhatsApp.TextoIdioma(PlantillaWhatsApp.IdiomaParaMovil(_movil?.Movil));
    public string AyudaIdioma => $"Para este móvil se proponen primero las plantillas en {IdiomaSugerido} (+34 español, +49/+43 alemán, +33 francés, +39 italiano; otro prefijo, inglés).";

    /// <summary>El mensaje tal como lo verá el cliente, con lo escrito en los huecos.</summary>
    public string VistaPrevia => SinPlantilla && Documento is { } doc
        ? $"📄 {doc.NombreFichero}" + (string.IsNullOrWhiteSpace(_pie) ? "" : "\n" + _pie.Trim())
        : PlantillaElegida?.Componer(Valores(), Documento?.NombreFichero) ?? "";

    public string? Error { get => _error; private set { if (Fijar(ref _error, value)) Avisar(nameof(HayError)); } }
    public bool HayError => !string.IsNullOrWhiteSpace(_error);

    public bool Enviando { get => _enviando; private set { if (Fijar(ref _enviando, value)) Avisar(nameof(PuedeEnviar)); } }

    public bool PuedeEnviar => !_enviando && _movil is not null && (SinPlantilla ? _pie.Length <= 1024 : PlantillaElegida is { } p && p.MotivoNoEnviablePara(HayDocumento) is null && p.HuecosVacios(Valores()).Count == 0);

    public string AyudaEnviar => _movil is null ? "Elige el móvil"
        : SinPlantilla ? (_pie.Length > 1024 ? $"El texto al pie tiene {_pie.Length} caracteres y WhatsApp admite 1024" : $"Envía {Documento!.NombreFichero} a {_movil.Valor} por WhatsApp, sin plantilla")
        : PlantillaElegida is null ? "Elige una plantilla"
        : MotivoNoEnviable is { } m ? m
        : PlantillaElegida.HuecosVacios(Valores()) is { Count: > 0 } v ? $"Rellena {(v.Count == 1 ? "el hueco" : "los huecos")}: {string.Join(", ", v.Select(h => h.Rotulo))}"
        : Documento is { } d ? $"Envía {d.NombreFichero} a {_movil.Valor} por WhatsApp" : $"Envía la plantilla a {_movil.Valor} por WhatsApp";

    public ICommand EnviarCommand { get; }
    public ICommand LeerPlantillasCommand { get; }

    /// <summary>Se ha enviado: la ventana se cierra.</summary>
    public event EventHandler? Enviado;

    internal IReadOnlyDictionary<string, string> Valores() => Huecos.ToDictionary(h => h.Hueco.Clave, h => h.Valor, StringComparer.Ordinal);

    private void Refrescar() => Avisar(nameof(VistaPrevia), nameof(PuedeEnviar), nameof(AyudaEnviar), nameof(MotivoNoEnviable));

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
        Avisar(nameof(HayPlantillas), nameof(IdiomaSugerido), nameof(AyudaIdioma), nameof(AvisoSinPlantillaDocumento));
        Refrescar();
        _ = ComprobarVentanaAsync();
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
        if (!PuedeEnviar || _movil is null) return;
        if (SinPlantilla && Documento is { } doc)
        {
            Enviando = true;
            Error = null;
            try
            {
                var l = await _modulo.Contexto.Servicio.EnviarDocumentoLibreAsync(_modulo.Contexto.IdSociedad, IdTercero, _movil.Movil, doc, _pie, _modulo.Contexto.Operador);
                if (l.EsCorrecto) { Enviado?.Invoke(this, EventArgs.Empty); return; }
                var apuntadoLibre = l.Errores[0].Codigo is "WhatsApp.ErrorMeta" or "WhatsApp.SinConexion" or "WhatsApp.SinIdMensaje" or "WhatsApp.SinIdFichero";
                if (apuntadoLibre) await _modulo.RefrescarAsync(IdTercero);
                _modulo.Dialogos.MostrarErrores("No se ha enviado el WhatsApp", l.Errores, apuntadoLibre ? "Queda apuntado como fallido en la conversación." : null);
            }
            finally { Enviando = false; }
            return;
        }
        if (PlantillaElegida is not { } plantilla) return;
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
        // El hueco «Firma» (o uno llamado firma/empresa) lleva la firma de la ficha de WhatsApp si la hay (propietario 2027-01-01 13:07).
        var esFirma = h.Nombre.Equals("firma", StringComparison.OrdinalIgnoreCase) || h.Nombre.Equals("empresa", StringComparison.OrdinalIgnoreCase)
            || _plantilla is { } o && h.Parte == ParteHueco.Cuerpo && CatalogoPlantillasWhatsApp.PosicionFirma(o.Plantilla.Nombre) is int p && h.Nombre == (p + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (esFirma && !string.IsNullOrWhiteSpace(_firma)) return _firma.Trim();
        if (esFirma && Documento?.Sugerencias is { } sf)
            foreach (var (clave, valor) in sf)
                if (clave.Equals("empresa", StringComparison.OrdinalIgnoreCase) || clave.Equals("firma", StringComparison.OrdinalIgnoreCase)) return valor;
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
