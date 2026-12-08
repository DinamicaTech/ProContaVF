using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Lineas;
using ProConta.Nucleo.Contexto;
using ProConta.UI.Base.Modelos;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>
/// «Corregir…» de la pantalla de palabras clave (norma43/asignacion-cuentas/mantenimiento): aquí no hay concepto del que seleccionar el texto,
/// así que se escribe a mano. Mientras se escribe dice con cuántas líneas encajaría (sin cuenta, con otra cuenta, ya con esta) y deja verlas,
/// para no guardar una regla demasiado amplia. Guardar no cambia ninguna línea: luego la pantalla pregunta a cuáles aplicarla.
/// </summary>
public sealed class CorregirPalabraN43VM : ModeloVista
{
    public const string Cualquiera = "Cualquiera";
    public const string CargosYAbonos = "Cargos y abonos";
    public const string Cargos = "Solo cargos";
    public const string Abonos = "Solo abonos";
    /// <summary>Con más líneas con otra cuenta que esto, el recuento avisa de que la palabra puede ser demasiado genérica.</summary>
    public const int AvisoOtras = 20;

    private readonly ServicioLineasN43 _servicio;
    private readonly IDialogosLineasN43 _dialogos;
    private readonly ContextoSociedadEjercicio _trabajo;
    private readonly PalabrasClaveBancariasVM? _pantalla;
    private InstantaneaLineasN43? _lineas;
    private EncajePalabraN43? _encaje;
    private string _palabra;
    private string _palabra2;
    private string _banco;
    private string _movimientos;
    private CuentaElegidaN43? _cuenta;
    private string? _error;

    public CorregirPalabraN43VM(ServicioLineasN43 servicio, IDialogosLineasN43 dialogos, ContextoSociedadEjercicio trabajo, ResumenPalabraN43 original,
        IReadOnlyList<string> bancos, PalabrasClaveBancariasVM? pantalla = null)
    {
        _servicio = servicio;
        _dialogos = dialogos;
        _trabajo = trabajo;
        _pantalla = pantalla;
        Original = original;
        _palabra = original.PalabraClave;
        _palabra2 = original.PalabraClave2 ?? "";
        _banco = original.Entidad ?? Cualquiera;
        _movimientos = ReglasPalabrasClave.SentidoDeLinea(original.Sentido) switch { "D" => Cargos, "H" => Abonos, _ => CargosYAbonos };
        _cuenta = original.IdIdentidadContable is int id ? new CuentaElegidaN43(id, original.Cuenta ?? "", original.NombreCuenta ?? "") : null;
        Bancos = [Cualquiera, .. bancos.Union(original.Entidad is { } e ? [e] : []).Order(StringComparer.Ordinal)];
    }

    public ResumenPalabraN43 Original { get; }
    public string Titulo => $"Corregir la palabra clave {Original.Texto}";
    public IReadOnlyList<string> Bancos { get; }
    public IReadOnlyList<string> OpcionesMovimientos { get; } = [CargosYAbonos, Cargos, Abonos];

    public string Palabra { get => _palabra; set { if (Fijar(ref _palabra, value ?? "")) Cambio(); } }
    public string Palabra2 { get => _palabra2; set { if (Fijar(ref _palabra2, value ?? "")) Cambio(); } }
    public string Banco { get => _banco; set { if (Fijar(ref _banco, value ?? Cualquiera)) Cambio(); } }
    public string Movimientos { get => _movimientos; set { if (Fijar(ref _movimientos, value ?? CargosYAbonos)) Cambio(); } }
    public CuentaElegidaN43? Cuenta { get => _cuenta; private set { if (Fijar(ref _cuenta, value)) { Avisar(nameof(TextoCuenta)); Cambio(); } } }
    public string TextoCuenta => _cuenta?.Texto ?? (Original.EsRemesa ? "Remesa: puede ir sin cuenta" : Original.EsDevolucion ? "Recibo devuelto: puede ir sin cuenta" : "Sin elegir");
    public string? Error { get => _error; private set { if (Fijar(ref _error, value)) Avisar(nameof(HayError)); } }
    public bool HayError => _error is not null;

    /// <summary>Con cuántas líneas encajaría lo escrito ahora; null mientras se leen las líneas.</summary>
    public string? Recuento => _encaje?.Texto;
    public bool RecuentoAlto => _encaje is { ConOtra.Count: > AvisoOtras };
    public string? AvisoRecuento => RecuentoAlto ? "Encaja con muchas líneas que tienen otra cuenta: puede ser demasiado genérica." : null;
    public bool PuedeVerEncajes => _encaje is { Total: > 0 } && _pantalla is not null;

    public bool Guardada { get; private set; }
    public string? Mensaje { get; private set; }
    /// <summary>Si al guardar cambió la cuenta: la pantalla ofrece «Aplicar a todas» sus líneas.</summary>
    public PalabraCuentaCambiadaN43? CuentaCambiada { get; private set; }

    /// <summary>Lo que se guardaría.</summary>
    public EdicionPalabraClaveN43 Edicion => new(Original.Id, _banco == Cualquiera ? null : _banco,
        // Convenio de PalabrasClaveBancarias: el sentido es el de la 572 (H para los cargos de la línea, D para los abonos).
        _movimientos switch { Cargos => ServicioConciliacionN43.Abono, Abonos => ServicioConciliacionN43.Cargo, _ => null },
        _palabra.Trim(), _palabra2.Trim().Length == 0 ? null : _palabra2.Trim(), _cuenta?.IdIdentidadContable, Original.Especial);

    public async Task CargarAsync()
    {
        _lineas = await _servicio.InstantaneaAsync(_trabajo.IdSociedad);
        Recontar();
    }

    private void Cambio()
    {
        Error = null;
        Recontar();
    }

    /// <summary>Recuento en vivo con las líneas leídas al abrir (no vuelve a la BD en cada tecla).</summary>
    private void Recontar()
    {
        if (_lineas is null) return;
        var e = Edicion;
        _encaje = ReglasPalabrasClave.Trozos(e.PalabraClave).Count == 0 ? EncajePalabraN43.Ninguno
            : _lineas.Encajes(new PalabraClaveN43(e.Id ?? 0, e.Entidad, e.Sentido, e.PalabraClave, e.PalabraClave2, e.IdIdentidadContable, e.Especial));
        Avisar(nameof(Recuento), nameof(RecuentoAlto), nameof(AvisoRecuento), nameof(PuedeVerEncajes));
    }

    public void ElegirCuenta()
    {
        var c = _dialogos.ElegirCuenta(_trabajo, $"Cuenta de la palabra clave «{(_palabra.Length > 0 ? _palabra : Original.PalabraClave)}»", _cuenta?.Codigo);
        if (c is not null) Cuenta = c;
    }

    public async Task VerEncajesAsync()
    {
        if (_encaje is not { Total: > 0 } e || _pantalla is null) return;
        await _pantalla.VerEncajesAsync(e, Palabra2.Trim().Length > 0 ? $"«{Palabra.Trim()}» y «{Palabra2.Trim()}»" : $"«{Palabra.Trim()}»");
    }

    public async Task<bool> GuardarAsync()
    {
        if (ServicioLineasN43.ValidarPalabra(Edicion) is { } v) { Error = v.TextoOperador(); return false; }
        var r = await _servicio.GuardarPalabraAsync(_trabajo.IdSociedad, Edicion);
        if (!r.EsCorrecto) { Error = string.Join(" ", r.Errores.Select(x => x.TextoOperador())); return false; }
        Guardada = true;
        var texto = Palabra2.Trim().Length > 0 ? $"«{Palabra.Trim()}» y «{Palabra2.Trim()}»" : $"«{Palabra.Trim()}»";
        if (_cuenta is { } nueva && nueva.IdIdentidadContable != Original.IdIdentidadContable)
            CuentaCambiada = new PalabraCuentaCambiadaN43(Original.Id, texto, nueva.Codigo, nueva.Nombre);
        Mensaje = "Palabra clave corregida. " + (_encaje?.Texto ?? "");
        return true;
    }
}
