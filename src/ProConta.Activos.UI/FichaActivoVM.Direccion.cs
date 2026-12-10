using ProConta.Activos.Gestion;
using ProConta.Contabilidad.Modelos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Modelos;
using ProConta.Nucleo.Resultados;
using System.Windows.Input;
using ProConta.UI.Base.Comandos;

namespace ProConta.Activos.UI;

/// <summary>
/// Apartado Dirección de la ficha de un inmueble (activos/ficha-de-activo 2026-12-10 18:32 y 18:37): la dirección estructurada de ActivosInmuebles, la
/// misma que se edita en Parámetros y tablas › «Inmuebles para los modelos (180 y 347)». Tipo de vía, tipo de numeración y calificador son desplegables
/// con los códigos de la AEAT que también admiten otro texto, para no perder lo que ya hubiera guardado.
/// </summary>
public sealed partial class FichaActivoVM
{
    private string _tipoVia = "", _nombreVia = "", _tipoNumeracion = "", _numeroCasa = "", _calificador = "", _bloque = "", _portal = "", _escalera = "",
        _planta = "", _puerta = "", _complemento = "", _localidad = "", _municipio = "", _codigoMunicipio = "", _codigoProvincia = "", _codigoPostal = "", _municipioTexto = "";
    private string? _focoPendiente;

    public static IReadOnlyList<string> OpcionesTipoVia { get; } = [.. CodigosDireccion.TiposVia.Select(c => c.Texto)];
    public static IReadOnlyList<string> OpcionesTipoNumeracion { get; } = [.. CodigosDireccion.TiposNumeracion.Select(c => c.Texto)];
    public static IReadOnlyList<string> OpcionesCalificador { get; } = [.. CodigosDireccion.Calificadores.Select(c => c.Texto)];

    public string TipoVia { get => _tipoVia; set => EditarCodigo(ref _tipoVia, value, CodigosDireccion.TiposVia); }
    public string NombreVia { get => _nombreVia; set => Editar(ref _nombreVia, value ?? ""); }
    public string TipoNumeracion { get => _tipoNumeracion; set => EditarCodigo(ref _tipoNumeracion, value, CodigosDireccion.TiposNumeracion); }
    public string NumeroCasa { get => _numeroCasa; set => Editar(ref _numeroCasa, value ?? ""); }
    public string Calificador { get => _calificador; set => EditarCodigo(ref _calificador, value, CodigosDireccion.Calificadores); }
    public string Bloque { get => _bloque; set => Editar(ref _bloque, value ?? ""); }
    public string Portal { get => _portal; set => Editar(ref _portal, value ?? ""); }
    public string Escalera { get => _escalera; set => Editar(ref _escalera, value ?? ""); }
    public string Planta { get => _planta; set => Editar(ref _planta, value ?? ""); }
    public string Puerta { get => _puerta; set => Editar(ref _puerta, value ?? ""); }
    public string Complemento { get => _complemento; set => Editar(ref _complemento, value ?? ""); }
    public string Localidad { get => _localidad; set => Editar(ref _localidad, value ?? ""); }
    public string CodigoMunicipio => _codigoMunicipio;
    public string CodigoProvincia => _codigoProvincia;
    public string NombreProvincia => TablasDomicilios.Provincia(_codigoProvincia) is { } n ? n : "";

    /// <summary>La provincia sale de las dos primeras cifras del código postal, y la lista de municipios se filtra por ella.</summary>
    public string CodigoPostal
    {
        get => _codigoPostal;
        set
        {
            if (!Editar(ref _codigoPostal, value ?? "")) return;
            if (MunicipioInmueble.ProvinciaDe(_codigoPostal) is { } p && p != _codigoProvincia)
            {
                _codigoProvincia = p;
                Avisar(nameof(CodigoProvincia), nameof(NombreProvincia), nameof(OpcionesMunicipio));
            }
            if (!_cargando) _ = ProponerMunicipioAsync();
        }
    }

    /// <summary>Municipios de la provincia (todos si aún no hay provincia), como «08056 · CASTELLDEFELS».</summary>
    public IReadOnlyList<string> OpcionesMunicipio => [.. TablasDomicilios.MunicipiosDe(_codigoProvincia).Select(m => m.Texto)];

    /// <summary>
    /// El municipio elegido o escrito: al elegir uno de la lista (o escribir su código o un nombre que solo tiene un municipio de la provincia) se
    /// guardan a la vez su código del INE y su nombre; si no se reconoce, se guarda lo escrito como nombre, sin código.
    /// </summary>
    public string MunicipioTexto
    {
        get => _municipioTexto;
        set
        {
            if (!Editar(ref _municipioTexto, value ?? "")) return;
            if (_cargando) return;
            if (MunicipioInmueble.Resolver(_municipioTexto, _codigoProvincia) is { } m) PonerMunicipio(m);
            else { _municipio = _municipioTexto.Trim(); _codigoMunicipio = ""; Avisar(nameof(CodigoMunicipio)); Revalidar(); }
        }
    }

    public string Municipio => _municipio;

    private void PonerMunicipio(Municipio m)
    {
        _municipio = MunicipioInmueble.Nombre(m);
        _codigoMunicipio = m.Codigo;
        if (_codigoProvincia.Length == 0) { _codigoProvincia = m.Provincia; Avisar(nameof(CodigoProvincia), nameof(NombreProvincia), nameof(OpcionesMunicipio)); }
        Fijar(ref _municipioTexto, m.Texto, nameof(MunicipioTexto));
        Avisar(nameof(CodigoMunicipio), nameof(Municipio));
        Revalidar(); Cambio();
    }

    /// <summary>
    /// Sin código de municipio, propone el seguro al escribir el código postal: el de los demás inmuebles con ese código postal si todos dicen el mismo,
    /// o el que coincide con el nombre ya escrito. Si no, se elige en la lista de la provincia.
    /// </summary>
    private async Task ProponerMunicipioAsync()
    {
        if (_codigoMunicipio.Length > 0 || MunicipioInmueble.ProvinciaDe(_codigoPostal) is null) return;
        var cp = _codigoPostal;
        IReadOnlyList<string> conocidos;
        try { conocidos = await _modulo.Contexto.Servicio.MunicipiosConocidosAsync(cp, IdActivo); }
        catch (Exception) { conocidos = []; }
        if (cp != _codigoPostal || _codigoMunicipio.Length > 0) return;
        if (MunicipioInmueble.Proponer(cp, _municipio, conocidos) is { } m) PonerMunicipio(m);
    }

    /// <summary>Lo escrito en un desplegable se enseña como la opción que es («avenida» → «AVDA · Avenida»); lo que no está en la lista, tal cual.</summary>
    private void EditarCodigo(ref string campo, string? valor, IReadOnlyList<CodigoDireccion> lista, [System.Runtime.CompilerServices.CallerMemberName] string? propiedad = null)
    {
        var texto = valor ?? "";
        if (CodigosDireccion.Codigo(lista, texto) is { } codigo && lista.Any(c => c.Codigo == codigo)) texto = CodigosDireccion.Texto(lista, codigo);
        Editar(ref campo, texto, propiedad);
    }

    private ICommand? _rellenarCatastro;
    private bool _consultandoCatastro;

    /// <summary>
    /// «Rellenar desde el Catastro» (activos/ficha-de-activo 2026-12-10 19:42): consulta el servicio libre del Catastro con la referencia catastral y
    /// enseña «lo que tienes → lo que dice el Catastro»; solo rellena en la ficha lo que el operador acepta (por defecto, lo vacío) y no guarda nada.
    /// </summary>
    public ICommand RellenarCatastroCommand => _rellenarCatastro ??= new ComandoDelegado(() => _ = RellenarCatastroAsync(),
        () => !_consultandoCatastro && EsInmueble && !string.IsNullOrWhiteSpace(Referencia) && _modulo.Contexto.Servicio.Catastro is not null);

    public bool ConsultandoCatastro { get => _consultandoCatastro; private set => Fijar(ref _consultandoCatastro, value, nameof(ConsultandoCatastro)); }

    private async Task RellenarCatastroAsync()
    {
        if (_modulo.Contexto.Servicio.Catastro is not { } catastro || string.IsNullOrWhiteSpace(Referencia)) return;
        const string titulo = "Rellenar desde el Catastro";
        ConsultandoCatastro = true;
        Resultado<InmuebleCatastro> r;
        try { r = await catastro.ConsultarAsync(Referencia); }
        finally { ConsultandoCatastro = false; }
        if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores(titulo, r.Errores, "La dirección se puede seguir escribiendo a mano."); return; }
        var actual = LeerDireccion();
        var cambios = ComparacionCatastro.Comparar(actual, r.Valor, SuperficieConstruida, conSuperficie: true);
        if (cambios.Count == 0)
        {
            _modulo.Dialogos.Preguntar(titulo, "El Catastro dice lo mismo que ya tiene la ficha: no hay nada que rellenar.", [r.Valor.Descripcion],
                new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
            return;
        }
        var elegidos = _modulo.Dialogos.ElegirDatosCatastro(titulo,
            $"El Catastro dice de {r.Valor.Referencia}: {r.Valor.Descripcion}. Marca lo que quieres pasar a la ficha; están marcados los datos que tienes vacíos. " +
            "No se guarda nada hasta que pulses Guardar.", cambios);
        if (elegidos is null || elegidos.Count == 0) return;
        var nueva = ComparacionCatastro.Aplicar(actual, r.Valor, elegidos);
        PonerDireccion(nueva);
        if (elegidos.Contains(ComparacionCatastro.Superficie) && r.Valor.SuperficieConstruida is { } sup) SuperficieConstruida = TextoImporte(sup);
        Cambio();
        _modulo.Contexto.Avisar($"He rellenado {elegidos.Count} {(elegidos.Count == 1 ? "dato" : "datos")} del Catastro; revisa y pulsa Guardar.");
    }

    /// <summary>La vista pone el cursor en este campo (nombre de la propiedad) cuando se lo pide la ficha.</summary>
    public event Action<string>? EnfocarCampo;

    /// <summary>
    /// Lleva al campo de un dato que falta (desde «Faltan» de un contrato): el apartado Datos y el campo. <paramref name="dato"/> es el campo del
    /// contrato (Direccion, Municipio, SuperficieUtil…). Si la ficha aún se está leyendo, lo hace al terminar.
    /// </summary>
    public void IrADato(string? dato)
    {
        if (CampoDeDato(dato) is not { } campo) return;
        Apartado = ApartadoFicha.Datos;
        if (Estado != EstadoVista.Contenido) { _focoPendiente = campo; return; }
        EnfocarCampo?.Invoke(campo);
    }

    /// <summary>Tras leer la ficha, el foco que se pidió mientras se leía.</summary>
    private void FocoPendiente()
    {
        if (_focoPendiente is not { } c) return;
        _focoPendiente = null;
        EnfocarCampo?.Invoke(c);
    }

    /// <summary>Propiedad de la ficha que guarda un dato que pide el contrato.</summary>
    internal static string? CampoDeDato(string? dato) => dato switch
    {
        null or "" => null,
        "Direccion" => nameof(NombreVia),
        "Municipio" => nameof(MunicipioTexto),
        "ReferenciaCatastral" => nameof(Referencia),
        "SuperficieUtil" => nameof(SuperficieUtil),
        "SuperficieConstruida" => nameof(SuperficieConstruida),
        "CedulaHabitabilidad" => nameof(Cedula),
        "CertificadoEnergetico" => nameof(Certificado),
        "LetraConsumo" => nameof(LetraConsumo),
        "LetraEmisiones" => nameof(LetraEmisiones),
        _ => null,
    };

    private void PonerDireccion(DomicilioInmueble? d)
    {
        d ??= new DomicilioInmueble();
        TipoVia = CodigosDireccion.Texto(CodigosDireccion.TiposVia, d.TipoVia);
        NombreVia = d.NombreVia ?? "";
        TipoNumeracion = CodigosDireccion.Texto(CodigosDireccion.TiposNumeracion, d.TipoNumeracion);
        NumeroCasa = d.NumeroCasa ?? "";
        Calificador = CodigosDireccion.Texto(CodigosDireccion.Calificadores, d.CalificadorNumero);
        Bloque = d.Bloque ?? ""; Portal = d.Portal ?? ""; Escalera = d.Escalera ?? ""; Planta = d.Planta ?? ""; Puerta = d.Puerta ?? "";
        Complemento = d.Complemento ?? ""; Localidad = d.Localidad ?? "";
        _municipio = d.Municipio ?? ""; _codigoMunicipio = d.CodigoMunicipio ?? ""; _codigoProvincia = d.CodigoProvincia ?? "";
        CodigoPostal = d.CodigoPostal ?? "";
        // Lo guardado que no está en la tabla se enseña tal cual («99999 · NOMBRE» o solo el nombre) y se conserva mientras no se cambie.
        MunicipioTexto = TablasDomicilios.MunicipioDe(_codigoMunicipio) is { } m ? m.Texto
            : _codigoMunicipio.Length > 0 ? $"{_codigoMunicipio} · {_municipio}".TrimEnd(' ', '·') : _municipio;
        Avisar(nameof(CodigoMunicipio), nameof(CodigoProvincia), nameof(NombreProvincia), nameof(Municipio), nameof(OpcionesMunicipio));
    }

    /// <summary>La dirección escrita, con los códigos de los desplegables (lo elegido o lo escrito: «AVDA · Avenida», «avda» o «Avenida» son AVDA).</summary>
    private DomicilioInmueble LeerDireccion() => new(
        CodigosDireccion.Codigo(CodigosDireccion.TiposVia, _tipoVia), Vacio(_nombreVia), CodigosDireccion.Codigo(CodigosDireccion.TiposNumeracion, _tipoNumeracion),
        Vacio(_numeroCasa), CodigosDireccion.Codigo(CodigosDireccion.Calificadores, _calificador), Vacio(_bloque), Vacio(_portal), Vacio(_escalera), Vacio(_planta),
        Vacio(_puerta), Vacio(_complemento), Vacio(_localidad), Vacio(_municipio), Vacio(_codigoMunicipio), Vacio(_codigoProvincia), Vacio(_codigoPostal));

    /// <summary>Campo de la ficha de un error de la dirección («Inmueble.Direccion.NumeroCasa» → NumeroCasa).</summary>
    private static string? CampoDireccion(string campo) => campo.StartsWith("Inmueble.Direccion.", StringComparison.Ordinal)
        ? campo["Inmueble.Direccion.".Length..] switch
        {
            "CalificadorNumero" => nameof(Calificador), "Municipio" or "CodigoMunicipio" => nameof(MunicipioTexto), "CodigoProvincia" => nameof(CodigoPostal), var c => c,
        }
        : null;
}
