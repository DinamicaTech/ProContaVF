using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Conceptos;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// Proveedores de Parámetros y tablas para las ventas por facturar (facturacion/reservas): Orígenes de venta y Reglas de
/// venta en Facturación, y la conexión y los alojamientos de Avaibook en Integraciones.
/// </summary>
public static class ProveedoresVentas
{
    /// <param name="nuki">Servicio de Nuki (integraciones/nuki); null, sin «Nuki · Conexión» ni «Nuki · Cerraduras».</param>
    public static IEnumerable<IProveedorMantenimiento> Todos(IBaseDatos bd, ServicioVentas ventas, IClienteAvaibook avaibook, ServicioNuki? nuki = null) =>
    [
        new ProveedorOrigenesVenta(bd, ventas),
        new ProveedorReglasVenta(bd, ventas),
        new ProveedorAlojamientosAvaibook(bd, ventas),
        new ProveedorConexionAvaibook(bd, avaibook),
        new ProveedorConexionWebHuespedes(bd),
        new ProveedorImpuestoTuristico(bd),
        new ProveedorTarifasImpuestoTuristico(bd),
        .. nuki is null ? Array.Empty<IProveedorMantenimiento>() : [new ProveedorConexionNuki(bd, nuki), new ProveedorCerradurasNuki(bd, ventas), new ProveedorTercerosWhatsAppNuki(bd)],
    ];

    internal static readonly IReadOnlyList<OpcionCampo> Causas =
    [
        new(null, "Sujeta (con el IVA de la casilla siguiente)"), new("E1", "E1 · Exenta por el artículo 20 (alquiler sin servicios de hostelería)"), new("E2", "E2 · Exenta por el artículo 21"),
        new("E3", "E3 · Exenta por el artículo 22"), new("E4", "E4 · Exenta por los artículos 23 y 24"), new("E5", "E5 · Exenta por el artículo 25"), new("E6", "E6 · Exenta por otros"),
    ];
}

/// <summary>Orígenes de venta de la empresa y los textos con que se reconocen al importar.</summary>
public sealed class ProveedorOrigenesVenta : ProveedorTablaAccess
{
    private readonly ServicioVentas _ventas;

    public ProveedorOrigenesVenta(IBaseDatos bd, ServicioVentas ventas) : base(bd, "origenesventa", "Orígenes de venta", "Facturación",
        "De dónde llegan las ventas por facturar (Airbnb, Booking, directas…). El concepto, el IVA y el cliente de cada origen están en Reglas de venta.", AmbitoMantenimiento.Sociedad, "origen",
        "OrigenesVenta", "IdOrigenVenta", ClaveNueva.Autonumerica,
        [
            new("Codigo", "Código", TipoCampo.Codigo) { Obligatorio = true, Longitud = 20, Ancho = "s", Ayuda = "Código corto del origen (AIRBNB, BOOKING, DIRECTA). Único en la empresa." },
            new("Nombre", "Nombre") { Obligatorio = true, Longitud = 60, Ancho = "m", Ayuda = "Nombre que se ve en las ventas y en la descripción de sus facturas («Airbnb · enero 2026 · …»)." },
            new("TextosImportacion", "Textos al importar") { Longitud = 255, Ancho = "l",
                Ayuda = "Cómo llega este origen en la importación de Avaibook (su partnerName), separados por punto y coma: por ejemplo «Booking.com;Booking»." },
            new("EsDirecta", "Reservas directas", TipoCampo.Logico) { Ayuda = "Marcado, recibe las reservas de Avaibook que no vienen de un portal (alta propia, motor de reservas)." },
            new("Activo", "Activo", TipoCampo.Logico) { Ayuda = "Solo los activos se ofrecen en las ventas y reconocen reservas al importar." },
        ],
        [new("Codigo", "Código", 90), new("Nombre", "Nombre"), new("TextosImportacion", "Textos al importar"), new("Activo", "Activo", 56)])
    {
        _ventas = ventas;
        ColumnaAmbito = "IdSociedad";
        Orden = "Nombre";
        Alias = ["origen", "canal", "plataforma", "airbnb", "booking", "reservas", "ventas por facturar"];
        Usos = [new("VentasPorFacturar", "IdOrigenVenta", "ventas por facturar"), new("ReglasVenta", "IdOrigenVenta", "reglas de venta")];
        Titular = r => r.EsNuevo ? "Nuevo origen de venta" : r.Texto("Nombre") ?? "Origen sin nombre";
        Subtitular = r => r.Texto("Codigo");
        AntesDeGuardar = async (s, r, c) =>
            Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM OrigenesVenta WHERE IdSociedad = ? AND Codigo = ? AND IdOrigenVenta <> ?", c.Trabajo.IdSociedad,
                (r.Texto("Codigo") ?? "").Trim(), r.Clave is null ? -1 : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture) > 0
                ? new Error("Origenes.Repetido", $"Ya hay un origen con el código {r.Texto("Codigo")}.", null, null, "Usa otro código.")
                : null;
    }

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        await _ventas.OrigenesAsync(c.Trabajo.IdSociedad);
        return await base.ListarAsync(c);
    }

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?> { ["Activo"] = true, ["EsDirecta"] = false }));
}

/// <summary>
/// Reglas de venta de la empresa (facturacion/reservas 2026-11-14 14:20): para cada origen y activo relacionado, el concepto,
/// el IVA y el cliente con que se facturan sus ventas. Se aplican al facturar, así que cambiar una regla vale para todo lo
/// que aún esté pendiente.
/// </summary>
public sealed class ProveedorReglasVenta : ProveedorTablaAccess
{
    private readonly ServicioVentas _ventas;
    private IReadOnlyList<OpcionCampo> _origenes = [];
    private IReadOnlyList<OpcionCampo> _activos = [];
    private IReadOnlyList<OpcionCampo> _conceptos = [];
    private IReadOnlyList<OpcionCampo> _clientes = [];
    private IReadOnlyList<OpcionCampo> _acreedores = [];

    public ProveedorReglasVenta(IBaseDatos bd, ServicioVentas ventas) : base(bd, "reglasventa", "Reglas de venta", "Facturación",
        "Concepto, IVA y cliente con que se facturan las ventas de cada origen y activo (por ejemplo, las reservas de Airbnb de un piso). Se aplican al facturar.",
        AmbitoMantenimiento.Sociedad, "regla", "ReglasVenta", "IdReglaVenta", ClaveNueva.Autonumerica, [], [])
    {
        _ventas = ventas;
        ColumnaAmbito = "IdSociedad";
        Orden = "IdOrigenVenta, IdActivo";
        Alias = ["regla", "iva", "concepto", "cliente por defecto", "airbnb", "booking", "reservas", "ventas por facturar", "exento", "10"];
        Titular = r => r.EsNuevo ? "Nueva regla de venta"
            : $"{Texto(_origenes, r["IdOrigenVenta"]) ?? "Origen"} · {(r["IdActivo"] is null ? "todos los activos" : Texto(_activos, r["IdActivo"]) ?? "activo")}";
        Subtitular = r => r["CausaExencion"] is string c && c.Length > 0 ? $"Exenta {c}" : r.Decimal("TipoIva") is decimal t ? $"IVA {t.ToString("0.##", CultureInfo.CurrentCulture)} %" : "IVA del concepto";
        Reglas = r =>
        {
            var e = new List<ErrorCampo>();
            if (r["CausaExencion"] is string c && c.Length > 0 && r.Decimal("TipoIva") is > 0m)
                e.Add(new("TipoIva", "Una regla exenta no lleva IVA: deja el porcentaje vacío o elige «Sujeta»."));
            if (r.Decimal("TipoIva") is decimal t && (t < 0m || t > 100m)) e.Add(new("TipoIva", "El IVA debe estar entre 0 y 100."));
            return e;
        };
        AntesDeGuardar = async (s, r, c) =>
        {
            var id = r.Clave is null ? -1 : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture);
            var origen = r.Entero("IdOrigenVenta") ?? 0;
            var repetidas = r.Entero("IdActivo") is int activo
                ? await s.EscalarAsync("SELECT COUNT(*) FROM ReglasVenta WHERE IdSociedad = ? AND IdOrigenVenta = ? AND IdActivo = ? AND IdReglaVenta <> ?", c.Trabajo.IdSociedad, origen, activo, id)
                : await s.EscalarAsync("SELECT COUNT(*) FROM ReglasVenta WHERE IdSociedad = ? AND IdOrigenVenta = ? AND IdActivo IS NULL AND IdReglaVenta <> ?", c.Trabajo.IdSociedad, origen, id);
            return Convert.ToInt32(repetidas, CultureInfo.InvariantCulture) > 0
                ? new Error("Reglas.Repetida", "Ya hay una regla para ese origen y ese activo.", null, null, "Abre esa regla en la lista y cámbiala.")
                : null;
        };
    }

    private static string? Texto(IReadOnlyList<OpcionCampo> opciones, object? valor) =>
        valor is null ? null : opciones.FirstOrDefault(o => o.Valor is not null && Convert.ToInt32(o.Valor, CultureInfo.InvariantCulture) == Convert.ToInt32(valor, CultureInfo.InvariantCulture))?.Texto;

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("IdOrigenVenta", "Origen", TipoCampo.Lista) { Obligatorio = true, Opciones = _origenes, Ancho = "m", Ayuda = "Origen de las ventas a las que se aplica la regla (Airbnb, Booking, Directa…)." },
        new("IdActivo", "Activo relacionado", TipoCampo.Lista) { Opciones = _activos, Ancho = "l",
            Ayuda = "Activo (piso) de las ventas a las que se aplica. «Todos los activos» vale para los del origen que no tengan una regla propia." },
        new("IdConcepto", "Concepto", TipoCampo.Lista) { Opciones = _conceptos, Ancho = "l", Ayuda = "Concepto de la línea de factura: da el nombre y la cuenta de venta (por ejemplo «Alquiler piso turístico»)." },
        new("CausaExencion", "Tratamiento del IVA", TipoCampo.Lista) { Opciones = ProveedoresVentas.Causas, Ancho = "l",
            Ayuda = "E1 mientras el alquiler turístico esté exento. Cuando pase a llevar IVA, elige «Sujeta» y escribe el porcentaje: vale para todo lo que se facture desde entonces." },
        new("TipoIva", "IVA (%)", TipoCampo.Porcentaje) { Ancho = "xs", Ayuda = "IVA de la línea si es «Sujeta» (por ejemplo 10). El importe de la venta es lo que paga el huésped, IVA incluido. Vacío, el IVA del concepto." },
        new("IdCliente", "Cliente al que se factura", TipoCampo.Lista) { Opciones = _clientes, Ancho = "l",
            Ayuda = "Cliente por defecto de esas ventas (la plataforma). Una venta puede llevar otro si el huésped pide la factura a su nombre. Con «Factura nominal al huésped», el cliente cuya 430 comparten todos los huéspedes (por ejemplo «Clientes varios Airbnb»)." },
        new("FacturaAlHuesped", "Factura nominal al huésped", TipoCampo.Logico) { Grupo = "fac",
            Ayuda = "Marcado, cada reserva se factura a nombre de su huésped (una factura por reserva): el huésped se da de alta como cliente con el nombre, el email y el teléfono de Avaibook y la 430 del cliente de la regla. Con NIF sale factura completa; sin NIF, simplificada, sea cual sea el importe. Si te da el NIF, escríbelo en su ficha y sus facturas nuevas saldrán completas." },
        new("IdAcreedor", "Acreedor de la plataforma", TipoCampo.Lista) { Opciones = _acreedores, Ancho = "l",
            Ayuda = "Acreedor que factura la comisión de la plataforma (por ejemplo Airbnb). Su comisión se compensa contra la 430 del cliente de la regla. Déjalo vacío si cliente y acreedor son el mismo tercero." },
        new("Agrupar", "Agrupar ventas", TipoCampo.Lista) { Obligatorio = true, Grupo = "fac", Opciones = Agrupaciones, Ancho = "m",
            Ayuda = "Cada cuánto junta «Facturar todo» las ventas en una factura, por su fecha de entrada: semanas de lunes a domingo, quincenas (1–15 y 16–fin de mes), meses, trimestres o años naturales. «No agrupar» hace una factura por venta." },
        new("SepararPorActivo", "Separar facturas por activo", TipoCampo.Logico) { Grupo = "fac",
            Ayuda = "Marcado, una factura por activo relacionado en cada periodo. Sin marcar, una sola factura del origen con las ventas de todos sus activos (en una regla general del origen)." },
        new("AlFacturar", "Al facturar", TipoCampo.Lista) { Obligatorio = true, Grupo = "fac", Opciones = AlFacturarOpciones, Ancho = "m",
            Ayuda = "«Borrador» deja las facturas sin número para revisarlas y validarlas desde Facturas. «Facturar y exportar» las numera, las valida y genera su asiento al momento." },
        new("Activa", "Activa", TipoCampo.Logico) { Ayuda = "Sin marcar, la regla no se aplica." },
    ];

    public override IReadOnlyList<GrupoCampos> Grupos => [new("fac", "Cómo se facturan")];

    private static readonly IReadOnlyList<OpcionCampo> Agrupaciones = AgrupacionVentas.Todas.Select(a => new OpcionCampo(a.Codigo, a.Texto)).ToList();
    private static readonly IReadOnlyList<OpcionCampo> AlFacturarOpciones = [new(ReglaVenta.Borrador, "Borrador"), new(ReglaVenta.Validar, "Facturar y exportar")];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("IdOrigenVenta", "Origen", 110), new("IdActivo", "Activo relacionado"), new("CausaExencion", "Exención", 80), new("TipoIva", "IVA", 56, true),
        new("Agrupar", "Agrupar", 100), new("FacturaAlHuesped", "Al huésped", 80), new("AlFacturar", "Al facturar", 110), new("Activa", "Activa", 56)];

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        _origenes = (await _ventas.OrigenesAsync(c.Trabajo.IdSociedad)).Select(o => new OpcionCampo(o.IdOrigenVenta, o.Nombre)).ToList();
        _activos = [new OpcionCampo(null, "Todos los activos"), .. (await _ventas.ActivosAsync(c.Trabajo.IdSociedad)).Select(a => new OpcionCampo(a.IdActivo, a.Nombre))];
        _conceptos = [new OpcionCampo(null, "Sin concepto"), .. (await _ventas.Conceptos.ListarAsync(c.Trabajo, soloActivos: true))
            .Select(x => new OpcionCampo(x.IdConcepto, x.CuentaVenta is null ? x.Nombre : $"{x.Nombre} ({x.CuentaVenta})"))];
        _clientes = [new OpcionCampo(null, "Sin cliente (cada venta lleva el suyo)"), .. (await _ventas.NombresClientesAsync()).OrderBy(x => x.Value, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new OpcionCampo(x.Key, $"{x.Value} ({x.Key})"))];
        _acreedores = [new OpcionCampo(null, "El mismo tercero que el cliente"), .. (await _ventas.NombresProveedoresAsync()).OrderBy(x => x.Value, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new OpcionCampo(x.Key, $"{x.Value} ({x.Key})"))];
        return await base.ListarAsync(c);
    }

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?>
        {
            ["Activa"] = true, ["CausaExencion"] = "E1", ["Agrupar"] = AgrupacionVentas.Mensual, ["SepararPorActivo"] = true, ["AlFacturar"] = ReglaVenta.Borrador, ["FacturaAlHuesped"] = false,
        }));
}

/// <summary>Alojamientos de Avaibook de la empresa y el activo relacionado de sus reservas.</summary>
public sealed class ProveedorAlojamientosAvaibook : ProveedorTablaAccess
{
    private readonly ServicioVentas _ventas;
    private IReadOnlyList<OpcionCampo> _activos = [];

    public ProveedorAlojamientosAvaibook(IBaseDatos bd, ServicioVentas ventas) : base(bd, "alojamientosavaibook", "Avaibook · Alojamientos", "Integraciones",
        "Cada alojamiento de Avaibook con el activo de la empresa al que corresponden sus reservas: así la importación sabe de qué piso es cada una.", AmbitoMantenimiento.Sociedad, "alojamiento",
        "AlojamientosAvaibook", "IdAlojamientoAvaibook", ClaveNueva.Autonumerica, [], [])
    {
        _ventas = ventas;
        ColumnaAmbito = "IdSociedad";
        Orden = "Nombre";
        Alias = ["avaibook", "alojamiento", "piso", "apartamento", "reservas", "activo relacionado"];
        Titular = r => r.EsNuevo ? "Nuevo alojamiento de Avaibook" : r.Texto("Nombre") ?? $"Alojamiento {r.Texto("IdExterno")}";
        Subtitular = r => r.Texto("IdExterno") is string id ? $"Id de Avaibook {id}" : null;
        Reglas = r => r.Logico("Activo") && r["IdActivo"] is null
            ? [new ErrorCampo("IdActivo", "Elige el activo relacionado para importar sus reservas; si el alojamiento no se usa, desmarca «Importar sus reservas».")]
            : [];
        AntesDeGuardar = async (s, r, c) =>
            Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM AlojamientosAvaibook WHERE IdSociedad = ? AND IdExterno = ? AND IdAlojamientoAvaibook <> ?", c.Trabajo.IdSociedad,
                (r.Texto("IdExterno") ?? "").Trim(), r.Clave is null ? -1 : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture) > 0
                ? new Error("Alojamientos.Repetido", $"El alojamiento {r.Texto("IdExterno")} de Avaibook ya está en la lista.", null, null, "Ábrelo en la lista.")
                : null;
    }

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("IdExterno", "Id de Avaibook", TipoCampo.Codigo) { Obligatorio = true, SoloAlta = true, Longitud = 40, Ancho = "s",
            Ayuda = "Número del alojamiento en Avaibook (accommodationId). Lo rellena la importación al encontrar un alojamiento nuevo." },
        new("Nombre", "Nombre en Avaibook") { Longitud = 255, Ancho = "l", Ayuda = "Nombre del anuncio en Avaibook, para reconocerlo." },
        new("IdActivo", "Activo relacionado", TipoCampo.Lista) { Opciones = _activos, Ancho = "l",
            Ayuda = "Activo de la empresa al que corresponden sus reservas: agrupa las facturas (una por activo y mes), decide la regla de venta y da el centro de coste de la línea." },
        new("Activo", "Importar sus reservas", TipoCampo.Logico) { Ayuda = "Sin marcar, sus reservas no se importan (por ejemplo, un anuncio de prueba o que ya no se usa)." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("IdExterno", "Id", 90), new("Nombre", "Nombre en Avaibook"), new("IdActivo", "Activo relacionado"), new("Activo", "Importar", 70)];

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        _activos = [new OpcionCampo(null, "Sin asignar"), .. (await _ventas.ActivosAsync(c.Trabajo.IdSociedad)).Select(a => new OpcionCampo(a.IdActivo, a.Nombre))];
        return await base.ListarAsync(c);
    }

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?> { ["Activo"] = true }));
}

/// <summary>Conexión de la empresa con la API de propietario de Avaibook: dirección y token (cifrado).</summary>
public sealed class ProveedorConexionAvaibook(IBaseDatos bd, IClienteAvaibook avaibook) : ProveedorBase, IConEstadoConexion
{
    private const string Tabla = "ConexionesAvaibook";

    public override string Clave => "conexionavaibook";
    public override string Titulo => "Avaibook · Conexión";
    public override string Categoria => "Integraciones";
    public override string Finalidad => "Token de la API de Avaibook con que se importan las reservas como ventas por facturar.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "conexión";
    public override IReadOnlyList<string> Sinonimos => ["avaibook", "api", "token", "reservas", "importar"];
    public override IReadOnlyList<AccionMantenimiento> Acciones =>
        [new("probar", "Probar la conexión", "Pide a Avaibook las reservas con entrada en los próximos 30 días, sin importar nada. Guarda antes los cambios.", Modifica: false)];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Activa", "Conexión activa", TipoCampo.Logico) { Ayuda = "Desactivada, no se puede importar de Avaibook." },
        new("Direccion", "Dirección de la API") { Obligatorio = true, Longitud = 255, Ancho = "l",
            Ayuda = "La de producción es https://api.avaibook.com/api/owner/. La de api.avaibook.biz es el entorno de pruebas, sin tus alojamientos." },
        new("Token", "Token", TipoCampo.Secreto) { Longitud = 200, Ancho = "l", Sinonimos = ["clave", "api key", "owner"],
            Ayuda = "La clave «owner» de app.avaibook.com › API. Se guarda cifrada y no se vuelve a mostrar. Déjalo vacío para conservar el guardado." },
        new("EstadoToken", "Token guardado") { SoloLectura = true, Ancho = "m", Ayuda = "Dice si hay un token guardado, sin mostrarlo." },
        new("ImportarDesde", "Importar entradas desde", TipoCampo.Fecha) { Ancho = "s",
            Ayuda = "Primera fecha de entrada que se importa. Las reservas anteriores vienen del ERP; si alguna coincide, se reconoce y no se duplica." },
        new("UltimaImportacion", "Última importación") { SoloLectura = true, Ancho = "l", Ayuda = "Cuándo y quién importó por última vez, y su resumen." },
        new("WebReservas", "Web de reservas") { Longitud = 255, Ancho = "l", Sinonimos = ["exportar reservas", "exportar viajeros", "ficheros"],
            Ayuda = "Página de la web de Avaibook con los botones «Exportar reservas» y «Exportar viajeros». La abre «Importar ficheros de Avaibook…»; vacía, se usa " +
                    ImportadorFicherosAvaibook.WebReservasPorDefecto + "." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("Direccion", "Dirección")];

    public override string TituloRegistro(RegistroMantenimiento r) => "Conexión con Avaibook";

    public string AccionProbar => "probar";

    /// <summary>
    /// Estado de la conexión según lo guardado, con la última importación (plataforma/mantenimiento/estado-conexion-integraciones 2026-11-29 16:52, respuesta
    /// 2a del propietario: también en Avaibook, como en la maqueta).
    /// </summary>
    public EstadoConexion EstadoGuardado(RegistroMantenimiento r)
    {
        var importacion = $"Última importación: {(r.Texto("UltimaImportacion") ?? "Nunca").TrimEnd('.', ' ')}.";

        if (!r.Logico("Activa")) return new(NivelConexion.Neutro, "Desactivada", $"No se puede importar de Avaibook mientras «Conexión activa» esté sin marcar. {importacion}");
        return r.Texto("EstadoToken") switch
        {
            "No" or null => new(NivelConexion.Neutro, "Sin token", "Pega la clave «owner» de app.avaibook.com › API en «Token» y guarda."),
            "Sí" => new(NivelConexion.SinProbar, "Token guardado", $"{importacion} Sin probar desde que se abrió el programa: pulsa «Probar la conexión»."),
            _ => new(NivelConexion.Fallida, "El token no se puede usar", "El token guardado no se puede leer en este equipo: pégalo de nuevo en «Token» y guarda."),
        };
    }


    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) =>
        [await LeerAsync(c.Trabajo.IdSociedad) ?? await NuevoAsync(c)];

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?>
        {
            ["Activa"] = true, ["Direccion"] = ClienteAvaibookHttp.DireccionProduccion, ["Token"] = null, ["EstadoToken"] = "No",
            ["ImportarDesde"] = new DateTime(DateTime.Today.Year, 1, 1), ["UltimaImportacion"] = "Nunca", ["WebReservas"] = ImportadorFicherosAvaibook.WebReservasPorDefecto,
        }));

    private Task<RegistroMantenimiento?> LeerAsync(string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            $"SELECT IdSociedad, Activa, Direccion, SecretoProtegido, ImportarDesde, UltimaImportacion, OperadorUltimaImportacion, ResumenUltimaImportacion, WebReservas FROM {Tabla} WHERE IdSociedad = ?", f =>
            {
                var secreto = f.Texto("SecretoProtegido");
                return new RegistroMantenimiento((f.Texto("IdSociedad") ?? "").Trim(), new Dictionary<string, object?>
                {
                    ["Activa"] = f.Logico("Activa"), ["Direccion"] = f.Texto("Direccion"), ["Token"] = null,
                    ["EstadoToken"] = string.IsNullOrWhiteSpace(secreto) ? "No" : SecretoProtegido.Desproteger(secreto) is null ? "No se puede leer: escríbelo de nuevo" : "Sí",
                    ["ImportarDesde"] = f.FechaNula("ImportarDesde"),
                    ["UltimaImportacion"] = f.FechaNula("UltimaImportacion") is DateTime u
                        ? $"{u:dd/MM/yyyy HH:mm} · {f.Texto("OperadorUltimaImportacion")} · {f.Texto("ResumenUltimaImportacion")}" : "Nunca",
                    ["WebReservas"] = f.Texto("WebReservas") ?? ImportadorFicherosAvaibook.WebReservasPorDefecto,
                });
            }, idSociedad));

    public override IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento r)
    {
        var errores = ValidacionGenerica.Validar(Campos, r).ToList();
        if (r.Logico("Activa") && r.Texto("Token") is null && r.Texto("EstadoToken") != "Sí")
            errores.Add(new("Token", "Falta el token de Avaibook (o el guardado no se puede leer): pega la clave «owner» de app.avaibook.com › API."));
        if (r.Texto("Direccion") is string d && !Uri.TryCreate(d, UriKind.Absolute, out var u) | (u is not null && u.Scheme != Uri.UriSchemeHttps))
            errores.Add(new("Direccion", "La dirección debe ser una URL https, como https://api.avaibook.com/api/owner/."));
        if (r.Texto("WebReservas") is { Length: > 0 } w && !(Uri.TryCreate(w, UriKind.Absolute, out var web) && web.Scheme == Uri.UriSchemeHttps))
            errores.Add(new("WebReservas", "La web de reservas debe ser una URL https, como " + ImportadorFicherosAvaibook.WebReservasPorDefecto + "."));
        return errores;
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var sociedad = c.Trabajo.IdSociedad;
        var token = (r["Token"] as string)?.Trim();
        await bd.EnTransaccionAsync(async s =>
        {
            var existe = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {Tabla} WHERE IdSociedad = ?", sociedad), CultureInfo.InvariantCulture) > 0;
            if (!existe)
                await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad, Activa, Direccion) VALUES (?, ?, ?)", sociedad, r.Logico("Activa"), r.Texto("Direccion"));
            await s.EjecutarAsync($"UPDATE {Tabla} SET Activa = ?, Direccion = ?, ImportarDesde = ?, WebReservas = ? WHERE IdSociedad = ?",
                r.Logico("Activa"), r.Texto("Direccion"), r["ImportarDesde"] as DateTime?, string.IsNullOrWhiteSpace(r.Texto("WebReservas")) ? null : r.Texto("WebReservas")!.Trim(), sociedad);
            // Con un token nuevo, sustituye al guardado; vacío, se conserva.
            if (!string.IsNullOrEmpty(token))
                await s.EjecutarAsync($"UPDATE {Tabla} SET SecretoProtegido = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(token), sociedad);
            return true;
        });
        return Resultado<RegistroMantenimiento>.Correcto((await LeerAsync(sociedad))!);
    }

    public override async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c)
    {
        if (accion != "probar") return await base.EjecutarAsync(accion, registro, c);
        var fila = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync($"SELECT Direccion, SecretoProtegido FROM {Tabla} WHERE IdSociedad = ?",
            f => (Direccion: f.Texto("Direccion"), Token: SecretoProtegido.Desproteger(f.Texto("SecretoProtegido"))), c.Trabajo.IdSociedad));
        if (fila.Direccion is null || string.IsNullOrWhiteSpace(fila.Token))
            return Resultado<ResultadoAccion>.Fallo(new Error("Avaibook.SinToken", "Aún no hay token guardado.", Titulo, null, "Pega el token, guarda y vuelve a probar."));
        var hoy = DateTime.Today;
        var r = await avaibook.ReservasAsync(fila.Direccion, fila.Token, hoy, hoy.AddDays(30));
        if (!r.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(r.Errores);
        var alojamientos = r.Valor.Select(x => x.AccommodationId).Distinct().Count();
        return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(r.Valor.Count == 0
            ? "Avaibook acepta el token, pero no hay reservas con entrada en los próximos 30 días. Si esperabas alguna, comprueba que la dirección es la de producción."
            : $"Conexión correcta: {r.Valor.Count} {(r.Valor.Count == 1 ? "reserva" : "reservas")} con entrada en los próximos 30 días en {alojamientos} {(alojamientos == 1 ? "alojamiento" : "alojamientos")}."));
    }
}

/// <summary>
/// Parámetros › Integraciones › «Web de huéspedes · Conexión» (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped, entrega 2; regla
/// «Integraciones»): la dirección de la web donde el huésped paga la tasa turística, la clave con que se firman los enlaces (la misma que
/// CLAVE_ENLACES del Worker de Cloudflare, cifrada como los demás secretos), los días antes de la entrada para el envío automático, el IVA que la
/// web suma a la tasa y el texto del mensaje al huésped.
/// </summary>
public sealed class ProveedorConexionWebHuespedes(IBaseDatos bd) : ProveedorBase
{
    private const string Tabla = ServicioWebHuespedes.Tabla;

    public override string Clave => "conexionwebhuespedes";
    public override string Titulo => "Web de huéspedes · Conexión";
    public override string Categoria => "Integraciones";
    public override string Finalidad => "Dirección y clave de la web donde el huésped paga la tasa turística con PayPal, y el mensaje con su enlace de cobro.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "conexión";
    public override IReadOnlyList<string> Sinonimos => ["web de huéspedes", "tasa turística", "impuesto turístico", "enlace de cobro", "paypal", "cloudflare", "huésped"];

    /// <summary>Cómo se monta la web y de dónde sale la clave.</summary>
    public static IReadOnlyList<ApartadoExplicacion> ComoConfigurar { get; } =
    [
        new("Qué es", "Una página pública (un Worker de Cloudflare publicado desde el repositorio privado DinamicaTech/web-huespedes) donde el huésped ve su reserva, " +
            "dice cuántos adultos y menores son y paga la tasa turística con PayPal. El programa le manda un enlace firmado con los datos de la reserva."),
        new("Dirección", "La del Worker: su subdominio (por ejemplo https://tasa.dinamica.tech/) o, mientras no lo tenga, la de workers.dev."),
        new("Clave de los enlaces", "La misma cadena que el secreto CLAVE_ENLACES del Worker (Cloudflare › Worker › Configuración › Variables y secretos). " +
            "Si no coinciden, la web dirá que el enlace no es válido."),
        new("Cobros", "Lo que paga el huésped entra en la cuenta PayPal. «Descargar PayPal…» en Bancos lo reconoce y lo apunta en la venta, sin facturar ni contabilizar."),
    ];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Activa", "Conexión activa", TipoCampo.Logico) { Ayuda = "Desactivada, Ventas › Avaibook no ofrece copiar ni enviar el enlace de cobro." },
        new("Direccion", "Dirección de la web") { Obligatorio = true, Longitud = 255, Ancho = "l", Sinonimos = ["url", "subdominio", "worker"], Explicacion = ComoConfigurar,
            Ayuda = "Dirección https de la web de huéspedes, por ejemplo https://tasa.dinamica.tech/. Haz clic en la etiqueta para ver cómo se monta." },
        new("Clave", "Clave de los enlaces", TipoCampo.Secreto) { Longitud = 200, Ancho = "l", Sinonimos = ["clave", "secreto", "CLAVE_ENLACES", "firma"], Explicacion = ComoConfigurar,
            Ayuda = "La misma que el secreto CLAVE_ENLACES del Worker en Cloudflare: con ella se firma cada enlace. Se guarda cifrada y no se vuelve a mostrar. Déjala vacía para conservar la guardada." },
        new("EstadoClave", "Clave guardada") { SoloLectura = true, Ancho = "m", Ayuda = "Dice si hay una clave de enlaces guardada, sin mostrarla. Se cambia en «Clave de los enlaces»." },
        new("DiasAntes", "Enviar días antes de la entrada", TipoCampo.Entero) { Obligatorio = true, Minimo = -1, Maximo = 60, Ancho = "xs", NuevaFila = true, Sinonimos = ["días", "envío automático"],
            Ayuda = "Cuántos días antes de la entrada se enviará el enlace solo, cuando exista el envío automático (0: el mismo día; −1: el día después de llegar). De momento solo se guarda." },
        new("TipoIva", "IVA de la tasa (%)", TipoCampo.Entero) { Obligatorio = true, Minimo = 0, Maximo = 50, Ancho = "xs", Sinonimos = ["iva", "10"],
            Ayuda = "IVA que la web suma a la tasa turística (10 %). Va en cada enlace, así que un cambio vale para los enlaces que se copien o envíen después." },
        new("TextoMensaje", "Texto del mensaje", TipoCampo.TextoLargo) { Longitud = ServicioWebHuespedes.LongitudMaximaMensaje, Ancho = "f", NuevaFila = true,
            Sinonimos = ["mensaje", "plantilla", "chat"],
            Ayuda = "Mensaje que recibe el huésped en el chat de la reserva. Usa {enlace}, {huesped}, {piso}, {entrada} y {salida}; si no pones {enlace}, va al final. " +
                    "Vacío: un texto en inglés y en castellano. Avaibook admite hasta 3.200 caracteres." },
        new("Plazas", "Plazas de cada piso", TipoCampo.Entero) { Obligatorio = true, Minimo = 1, Maximo = 30, Ancho = "xs", NuevaFila = true, Sinonimos = ["plazas", "capacidad", "camas"],
            Ayuda = "Personas que caben en cada piso: al confirmar las personas, la web no deja pasar de aquí. Un bebé con cuna no ocupa plaza." },
        new("Cunas", "Cunas de cada piso", TipoCampo.Entero) { Obligatorio = true, Minimo = 0, Maximo = 5, Ancho = "xs", Sinonimos = ["cuna", "bebé"],
            Ayuda = "Cunas disponibles: con un bebé, la web ofrece «Necesitamos cuna» y ese bebé no ocupa plaza. 0: no se ofrece." },
        new("AdmiteMascotas", "Se admiten mascotas", TipoCampo.Logico) { Sinonimos = ["mascotas", "perros", "gatos"],
            Ayuda = "Si los pisos admiten mascotas: la web deja indicarlas y enseña sus normas (ni sofá ni camas, sin ruido). Sin marcar, dice que no se admiten." },
        new("UltimoCambio", "Último cambio") { SoloLectura = true, Ancho = "f", NuevaFila = true, Ayuda = "Cuándo y quién guardó la conexión por última vez." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("Direccion", "Dirección")];

    public override string TituloRegistro(RegistroMantenimiento r) => "Conexión con la web de huéspedes";

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) =>
        [await LeerAsync(c.Trabajo.IdSociedad) ?? await NuevoAsync(c)];

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?>
        {
            ["Activa"] = true, ["Direccion"] = null, ["Clave"] = null, ["EstadoClave"] = "No", ["DiasAntes"] = 0,
            ["TipoIva"] = ServicioWebHuespedes.TipoIvaPorDefecto, ["TextoMensaje"] = null, ["UltimoCambio"] = "Nunca",
            ["Plazas"] = ServicioWebHuespedes.PlazasPorDefecto, ["Cunas"] = 1, ["AdmiteMascotas"] = true,
        }));

    private Task<RegistroMantenimiento?> LeerAsync(string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            $"SELECT IdSociedad, Activa, Direccion, ClaveProtegida, DiasAntes, TextoMensaje, TipoIva, Plazas, Cunas, SinMascotas, FechaModificacion, OperadorModificacion FROM {Tabla} WHERE IdSociedad = ?", f =>
            {
                var clave = f.Texto("ClaveProtegida");
                return new RegistroMantenimiento((f.Texto("IdSociedad") ?? "").Trim(), new Dictionary<string, object?>
                {
                    ["Activa"] = f.Logico("Activa"), ["Direccion"] = f.Texto("Direccion"), ["Clave"] = null,
                    ["EstadoClave"] = string.IsNullOrWhiteSpace(clave) ? "No" : SecretoProtegido.Desproteger(clave) is null ? "No se puede leer: escríbela de nuevo" : "Sí",
                    ["DiasAntes"] = f.EnteroNulo("DiasAntes") ?? 0, ["TipoIva"] = f.EnteroNulo("TipoIva") ?? ServicioWebHuespedes.TipoIvaPorDefecto,
                    ["TextoMensaje"] = f.Texto("TextoMensaje"),
                    ["Plazas"] = f.EnteroNulo("Plazas") ?? ServicioWebHuespedes.PlazasPorDefecto, ["Cunas"] = f.EnteroNulo("Cunas") ?? 1, ["AdmiteMascotas"] = !f.Logico("SinMascotas"),
                    ["UltimoCambio"] = f.FechaNula("FechaModificacion") is DateTime u ? $"{u.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)} · {f.Texto("OperadorModificacion")}" : "Nunca",
                });
            }, idSociedad));

    public override IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento r)
    {
        var errores = ValidacionGenerica.Validar(Campos, r).ToList();
        if (r.Texto("Direccion") is string d && !(Uri.TryCreate(d.Trim(), UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(u.Query)))
            errores.Add(new("Direccion", "La dirección debe ser una URL https sin «?», como https://tasa.dinamica.tech/."));
        if (r.Logico("Activa") && r.Texto("Clave") is null && r.Texto("EstadoClave") != "Sí")
            errores.Add(new("Clave", "Falta la clave de los enlaces (o la guardada no se puede leer): copia la de CLAVE_ENLACES del Worker en Cloudflare."));
        if (r.Texto("Clave") is { } k && k.Trim().Length < 16)
            errores.Add(new("Clave", "La clave de los enlaces es demasiado corta: usa la misma cadena larga y aleatoria que CLAVE_ENLACES del Worker (al menos 16 caracteres)."));
        if (r.Texto("TextoMensaje") is { Length: > ServicioWebHuespedes.LongitudMaximaMensaje - 300 })
            errores.Add(new("TextoMensaje", $"El mensaje es demasiado largo: con el enlace no cabría en los {ServicioWebHuespedes.LongitudMaximaMensaje} caracteres de Avaibook. Acórtalo."));
        return errores;
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var sociedad = c.Trabajo.IdSociedad;
        var clave = (r["Clave"] as string)?.Trim();
        var direccion = r.Texto("Direccion")?.Trim();
        if (direccion is not null && !direccion.EndsWith('/')) direccion += "/";
        var ahora = DateTime.Now;
        ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerSecond));
        await bd.EnTransaccionAsync(async s =>
        {
            var existe = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {Tabla} WHERE IdSociedad = ?", sociedad), CultureInfo.InvariantCulture) > 0;
            if (!existe)
                await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad, Activa, DiasAntes, TipoIva) VALUES (?, ?, ?, ?)", sociedad, r.Logico("Activa"), 0, ServicioWebHuespedes.TipoIvaPorDefecto);
            await s.EjecutarAsync($"UPDATE {Tabla} SET Activa = ?, Direccion = ?, DiasAntes = ?, TipoIva = ?, TextoMensaje = ?, Plazas = ?, Cunas = ?, SinMascotas = ?, " +
                                  "FechaModificacion = ?, OperadorModificacion = ? WHERE IdSociedad = ?",
                r.Logico("Activa"), direccion, Convert.ToInt32(r["DiasAntes"] ?? 0, CultureInfo.InvariantCulture),
                Convert.ToInt32(r["TipoIva"] ?? ServicioWebHuespedes.TipoIvaPorDefecto, CultureInfo.InvariantCulture),
                string.IsNullOrWhiteSpace(r.Texto("TextoMensaje")) ? null : r.Texto("TextoMensaje")!.Trim(),
                Convert.ToInt32(r["Plazas"] ?? ServicioWebHuespedes.PlazasPorDefecto, CultureInfo.InvariantCulture), Convert.ToInt32(r["Cunas"] ?? 1, CultureInfo.InvariantCulture),
                !r.Logico("AdmiteMascotas"), ahora, c.Actor.Nombre, sociedad);
            // Con una clave nueva, sustituye a la guardada; vacía, se conserva.
            if (!string.IsNullOrEmpty(clave))
                await s.EjecutarAsync($"UPDATE {Tabla} SET ClaveProtegida = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(clave), sociedad);
            return true;
        });
        return Resultado<RegistroMantenimiento>.Correcto((await LeerAsync(sociedad))!);
    }
}

/// <summary>
/// Parámetros del impuesto turístico de Cataluña (facturacion/reservas/impuesto-turistico 2026-12-14): el tope de noches por estancia y la edad
/// hasta la que se está exento, en la fila única de Configuracion. Las tarifas van dentro, como tabla hija.
/// </summary>
public sealed class ProveedorImpuestoTuristico(IBaseDatos bd) : ProveedorTablaAccess(bd, "impuestoturistico", "Impuesto turístico", "Modelos tributarios",
    "Cómo se calcula el impuesto sobre las estancias turísticas de Cataluña (modelo 950): tope de noches, edad exenta y tarifas por municipio y fecha.",
    AmbitoMantenimiento.Compartido, "parámetros", "Configuracion", "IdConfiguracion", ClaveNueva.Escrita,
    [
        new("ImpuestoTuristicoTopeNoches", "Tope de noches por estancia", TipoCampo.Entero) { Obligatorio = true, Minimo = 1, Maximo = 365, Ancho = "xs", Sinonimos = ["noches", "tope", "máximo"],
            Ayuda = "Noches que pagan como mucho en cada estancia (la ley catalana fija 7): una reserva de 10 noches paga 7. Vale para todos los semestres que se calculen." },
        new("ImpuestoTuristicoEdadExenta", "Exentos los menores de", TipoCampo.Entero) { Obligatorio = true, Minimo = 0, Maximo = 99, Ancho = "xs", Sinonimos = ["menores", "edad", "niños"],
            Ayuda = "Edad, en años cumplidos el día de entrada, por debajo de la cual el huésped no paga (la ley fija 17: pagan los de 17 años o más). Se usa al leer el fichero de viajeros." },
    ],
    [])
{
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override IReadOnlyList<string> Sinonimos => ["impuesto turístico", "tasa turística", "950", "IEET", "ATC", "Generalitat", "estancias"];
    public override string TituloRegistro(RegistroMantenimiento r) => "Impuesto turístico de Cataluña";
}

/// <summary>
/// Tarifas del impuesto turístico por municipio, tipo de establecimiento y fecha de inicio (facturacion/reservas/impuesto-turistico 2026-12-14): cada
/// reserva usa la vigente el día de entrada en el municipio de su piso. Se edita dentro de «Impuesto turístico».
/// </summary>
public sealed class ProveedorTarifasImpuestoTuristico : ProveedorTablaAccess
{
    public ProveedorTarifasImpuestoTuristico(IBaseDatos bd) : base(bd, "impuestoturisticotarifas", "Impuesto turístico · Tarifas", "Modelos tributarios",
        "Tarifa general de la Generalitat y recargo del ayuntamiento, por persona y noche, desde cada fecha.", AmbitoMantenimiento.Compartido, "tarifa",
        "ImpuestoTuristicoTarifas", "IdImpuestoTuristicoTarifa", ClaveNueva.Autonumerica,
        [
            new("Municipio", "Municipio") { Obligatorio = true, Longitud = 100, Ancho = "m",
                Ayuda = "Municipio del piso, como está en su dirección (Activos › ficha › Dirección); da igual mayúsculas o acentos." },
            new("TipoEstablecimiento", "Tipo de establecimiento", TipoCampo.Codigo) { Obligatorio = true, Longitud = 10, Ancho = "xs",
                Ayuda = "Tipo según la ley: ET4 es la vivienda de uso turístico (HUT), la de los pisos. Guarda el código para cuando haya otros tipos." },
            new("Desde", "Desde", TipoCampo.Fecha) { Obligatorio = true, Ancho = "s",
                Ayuda = "Primer día de entrada al que se aplica. Vale hasta el día antes de la siguiente tarifa del mismo municipio y tipo." },
            new("TarifaGeneral", "Tarifa general", TipoCampo.Importe) { Obligatorio = true, Minimo = 0, Ancho = "s",
                Ayuda = "Euros por persona sujeta y noche que fija la Generalitat para ese tipo de establecimiento." },
            new("RecargoMunicipal", "Recargo municipal", TipoCampo.Importe) { Obligatorio = true, Minimo = 0, Ancho = "s",
                Ayuda = "Euros por persona y noche que añade el ayuntamiento (0 si no tiene recargo). Se declara aparte en el modelo 950." },
            new("Fuente", "Fuente") { Longitud = 255, Ancho = "l", Ayuda = "De dónde sale la tarifa (ley, ordenanza, web de la ATC), para comprobarla." },
        ],
        [new("Municipio", "Municipio"), new("TipoEstablecimiento", "Tipo", 60), new("Desde", "Desde", 90), new("TarifaGeneral", "General", 80), new("RecargoMunicipal", "Recargo", 80), new("Fuente", "Fuente")])
    {
        Orden = "Municipio, Desde";
        Alias = ["impuesto turístico", "tarifa", "recargo", "municipio", "950"];
        Titular = r => r.EsNuevo ? "Nueva tarifa" : $"{r.Texto("Municipio")} · desde {(r["Desde"] as DateTime?)?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
        AntesDeGuardar = async (s, r, c) =>
            r["Desde"] is DateTime d && Convert.ToInt32(await s.EscalarAsync(
                "SELECT COUNT(*) FROM ImpuestoTuristicoTarifas WHERE Municipio = ? AND TipoEstablecimiento = ? AND Desde = ? AND IdImpuestoTuristicoTarifa <> ?",
                (r.Texto("Municipio") ?? "").Trim(), (r.Texto("TipoEstablecimiento") ?? "").Trim(), d.Date,
                r.Clave is null ? -1 : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture) > 0
                ? new Error("ImpuestoTuristico.TarifaRepetida", $"Ya hay una tarifa de {r.Texto("Municipio")} ({r.Texto("TipoEstablecimiento")}) desde el {d:dd/MM/yyyy}.", null, null,
                    "Abre esa tarifa y cámbiala, o pon otra fecha.")
                : null;
    }

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?> { ["TipoEstablecimiento"] = "ET4", ["RecargoMunicipal"] = 0m }));
}
