using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Migraciones pedidas por facturacion/reservas (ventas por facturar).</summary>
public static class MigracionesVentas
{
    /// <summary>
    /// Ventas por facturar (facturacion/reservas 2026-11-14): orígenes de venta por sociedad (con
    /// los textos con que llegan en las importaciones), las reglas de venta por origen y activo (concepto, IVA y cliente por defecto), las ventas sin factura (reservas de Avaibook, altas manuales y
    /// reservas del ERP ya facturadas), los alojamientos de Avaibook con su activo, y la conexión con Avaibook por
    /// sociedad (token cifrado). Solo crea tablas. No llevan relación con Sociedades: Access no admite más índices en esa tabla.
    /// </summary>
    public static Migracion VentasPorFacturar { get; } = new(
        "20261114_1200_VENTAS_POR_FACTURAR", 261114010,
        "Ventas por facturar: orígenes y reglas de venta, ventas, alojamientos de Avaibook y conexión con Avaibook.",
        "facturacion/reservas",
        new CrearTabla("OrigenesVenta",
            "CREATE TABLE OrigenesVenta (IdOrigenVenta COUNTER CONSTRAINT PK_OrigenesVenta PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, " +
            "Codigo TEXT(20) NOT NULL, Nombre TEXT(60) NOT NULL, " +
            "TextosImportacion TEXT(255), EsDirecta YESNO NOT NULL, Activo YESNO NOT NULL)"),
        new CrearIndice("OrigenesVenta", "UX_OrigenesVenta_SociedadCodigo",
            "CREATE UNIQUE INDEX UX_OrigenesVenta_SociedadCodigo ON OrigenesVenta (IdSociedad, Codigo)"),
        new CrearTabla("VentasPorFacturar",
            "CREATE TABLE VentasPorFacturar (IdVentaPorFacturar COUNTER CONSTRAINT PK_VentasPorFacturar PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, " +
            "IdOrigenVenta LONG NOT NULL CONSTRAINT FK_VentasPorFacturar_Origen REFERENCES OrigenesVenta (IdOrigenVenta), " +
            "IdCliente LONG CONSTRAINT FK_VentasPorFacturar_Cliente REFERENCES Clientes (IdCliente), " +
            "IdActivo LONG CONSTRAINT FK_VentasPorFacturar_Activo REFERENCES Activos (IdActivo), " +
            "IdConcepto LONG, FechaReferencia DATETIME NOT NULL, FechaFin DATETIME, Cantidad DECIMAL(12,4) NOT NULL, " +
            "Importe CURRENCY NOT NULL, Comision CURRENCY, TipoIva DECIMAL(8,4), CausaExencion TEXT(2), " +
            "Descripcion TEXT(255), Referencia TEXT(60), Titular TEXT(150), " +
            "Anulada YESNO NOT NULL, MotivoAnulacion TEXT(255), FacturadaFuera YESNO NOT NULL, IdFactura LONG, " +
            "Fuente TEXT(12) NOT NULL, IdExterno TEXT(80), Huella TEXT(64), Incidencia TEXT(255), Notas LONGTEXT, " +
            "FechaAlta DATETIME NOT NULL, OperadorAlta TEXT(100), FechaModificacion DATETIME, Version LONG NOT NULL)"),
        new CrearIndice("VentasPorFacturar", "IX_VentasPorFacturar_Externo",
            "CREATE INDEX IX_VentasPorFacturar_Externo ON VentasPorFacturar (IdSociedad, Fuente, IdExterno)"),
        new CrearIndice("VentasPorFacturar", "IX_VentasPorFacturar_Fecha",
            "CREATE INDEX IX_VentasPorFacturar_Fecha ON VentasPorFacturar (IdSociedad, FechaReferencia)"),
        new CrearIndice("VentasPorFacturar", "IX_VentasPorFacturar_Factura",
            "CREATE INDEX IX_VentasPorFacturar_Factura ON VentasPorFacturar (IdFactura)"),
        new CrearTabla("AlojamientosAvaibook",
            "CREATE TABLE AlojamientosAvaibook (IdAlojamientoAvaibook COUNTER CONSTRAINT PK_AlojamientosAvaibook PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, " +
            "IdExterno TEXT(40) NOT NULL, Nombre TEXT(255), " +
            "IdActivo LONG CONSTRAINT FK_AlojamientosAvaibook_Activo REFERENCES Activos (IdActivo), Activo YESNO NOT NULL)"),
        new CrearIndice("AlojamientosAvaibook", "UX_AlojamientosAvaibook_SociedadExterno",
            "CREATE UNIQUE INDEX UX_AlojamientosAvaibook_SociedadExterno ON AlojamientosAvaibook (IdSociedad, IdExterno)"),
        new CrearTabla("ReglasVenta",
            "CREATE TABLE ReglasVenta (IdReglaVenta COUNTER CONSTRAINT PK_ReglasVenta PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, " +
            "IdOrigenVenta LONG NOT NULL CONSTRAINT FK_ReglasVenta_Origen REFERENCES OrigenesVenta (IdOrigenVenta), " +
            "IdActivo LONG CONSTRAINT FK_ReglasVenta_Activo REFERENCES Activos (IdActivo), " +
            "IdConcepto LONG, CausaExencion TEXT(2), TipoIva DECIMAL(8,4), " +
            "IdCliente LONG CONSTRAINT FK_ReglasVenta_Cliente REFERENCES Clientes (IdCliente), Activa YESNO NOT NULL)"),
        new CrearIndice("ReglasVenta", "IX_ReglasVenta_OrigenActivo",
            "CREATE INDEX IX_ReglasVenta_OrigenActivo ON ReglasVenta (IdSociedad, IdOrigenVenta, IdActivo)"),
        new CrearTabla("ConexionesAvaibook",
            "CREATE TABLE ConexionesAvaibook (IdSociedad TEXT(3) NOT NULL CONSTRAINT PK_ConexionesAvaibook PRIMARY KEY, " +
            "Activa YESNO NOT NULL, Direccion TEXT(255) NOT NULL, SecretoProtegido LONGTEXT, ImportarDesde DATETIME, " +
            "UltimaImportacion DATETIME, OperadorUltimaImportacion TEXT(100), ResumenUltimaImportacion LONGTEXT)"))
    {
        Descripciones = Descripciones,
    };

    /// <summary>
    /// Cómo se facturan las ventas de cada regla (facturacion/reservas 2026-11-14 17:15): cada cuánto se agrupan en una factura
    /// (NO, SEMANAL, QUINCENAL, MENSUAL, TRIMESTRAL o ANUAL), si se separa una factura por activo y si «Facturar todo» deja
    /// borradores o facturas validadas y contabilizadas. Solo añade columnas, con lo que se hacía hasta ahora por defecto.
    /// </summary>
    public static Migracion ReglasVentaAgrupacion { get; } = new(
        "20261114_1715_REGLAS_VENTA_AGRUPACION", 261114020,
        "Reglas de venta: agrupación de las ventas en facturas, separación por activo y borrador o factura validada.",
        "facturacion/reservas",
        new AnadirColumnaObligatoria("ReglasVenta", "Agrupar", "TEXT(12)", "'MENSUAL'"),
        // Access deja a «No» las filas existentes al añadir un YESNO (nunca a null), así que el «Sí» por defecto se pone a mano en el mismo paso.
        new PasoPersonalizado(
            "Añadir ReglasVenta.SepararPorActivo (sí por defecto, también en las reglas que ya hay)",
            "ALTER TABLE [ReglasVenta] ADD COLUMN [SepararPorActivo] YESNO NOT NULL DEFAULT Yes; UPDATE [ReglasVenta] SET [SepararPorActivo] = True",
            (_, e) => Task.FromResult(e.ExisteColumna("ReglasVenta", "SepararPorActivo")),
            async (s, _) =>
            {
                await s.EjecutarAsync("ALTER TABLE [ReglasVenta] ADD COLUMN [SepararPorActivo] YESNO NOT NULL DEFAULT Yes");
                await s.EjecutarAsync("UPDATE [ReglasVenta] SET [SepararPorActivo] = True");
            }),
        new AnadirColumnaObligatoria("ReglasVenta", "AlFacturar", "TEXT(10)", "'BORRADOR'"))
    {
        Descripciones =
        [
            new("ReglasVenta", "Agrupar", "Cada cuánto se agrupan sus ventas en una factura: NO (una por venta), SEMANAL, QUINCENAL, MENSUAL, TRIMESTRAL o ANUAL, por la fecha de referencia."),
            new("ReglasVenta", "SepararPorActivo", "Si se hace una factura por activo relacionado; si no, una por origen y periodo con todos sus activos."),
            new("ReglasVenta", "AlFacturar", "Qué crea «Facturar todo»: BORRADOR, o VALIDAR (factura numerada, validada y contabilizada)."),
        ],
    };

    internal static IReadOnlyList<DescripcionEsquema> Descripciones =>
    [
        new("OrigenesVenta", null, "Origen de las ventas por facturar de una sociedad (Airbnb, Booking, directa…) y cómo se reconoce al importar."),
        new("OrigenesVenta", "IdOrigenVenta", "Identificador del origen."),
        new("OrigenesVenta", "IdSociedad", "Sociedad del origen."),
        new("OrigenesVenta", "Codigo", "Código corto del origen, único en la sociedad (AIRBNB, BOOKING, DIRECTA)."),
        new("OrigenesVenta", "Nombre", "Nombre del origen en las pantallas y en la descripción de la factura."),
        new("OrigenesVenta", "TextosImportacion", "Textos con los que llega en una importación (partnerName de Avaibook), separados por punto y coma."),
        new("OrigenesVenta", "EsDirecta", "Origen de las reservas que no vienen de un portal (alta propia en Avaibook, motor de reservas)."),
        new("OrigenesVenta", "Activo", "Solo los activos se ofrecen al dar de alta ventas."),
        new("VentasPorFacturar", null, "Venta registrada antes de facturarla (una reserva, un servicio): se factura después con «Facturar ventas…»."),
        new("VentasPorFacturar", "IdVentaPorFacturar", "Identificador de la venta."),
        new("VentasPorFacturar", "IdSociedad", "Sociedad de la venta."),
        new("VentasPorFacturar", "IdOrigenVenta", "Origen de la venta; con su activo decide la regla de venta (concepto, IVA y cliente por defecto)."),
        new("VentasPorFacturar", "IdCliente", "Cliente propio de la venta (el huésped que pide factura); vacío, el de su regla de venta."),
        new("VentasPorFacturar", "IdActivo", "Activo relacionado (el piso de la reserva); agrupa las facturas y da el centro de coste de la línea."),
        new("VentasPorFacturar", "IdConcepto", "Concepto propio de la venta; vacío, el de su regla de venta."),
        new("VentasPorFacturar", "FechaReferencia", "Fecha que decide el mes en que se factura: la de entrada del huésped."),
        new("VentasPorFacturar", "FechaFin", "Fecha final (la de salida del huésped)."),
        new("VentasPorFacturar", "Cantidad", "Cantidad de la línea (noches)."),
        new("VentasPorFacturar", "Importe", "Importe total que se factura: lo que paga el huésped, comisión incluida."),
        new("VentasPorFacturar", "Comision", "Comisión de la plataforma; no entra en la factura emitida."),
        new("VentasPorFacturar", "TipoIva", "IVA propio de la venta (%); vacío (y sin causa de exención), el de su regla de venta."),
        new("VentasPorFacturar", "CausaExencion", "Causa de exención propia de la venta (E1…E6); vacía (y sin IVA), la de su regla de venta."),
        new("VentasPorFacturar", "Descripcion", "Descripción de la línea de factura."),
        new("VentasPorFacturar", "Referencia", "Referencia externa (código de la reserva en la plataforma)."),
        new("VentasPorFacturar", "Titular", "Nombre del huésped o titular. Dato personal: no sale en informes ni diagnósticos."),
        new("VentasPorFacturar", "Anulada", "Venta anulada (reserva cancelada): no se factura."),
        new("VentasPorFacturar", "MotivoAnulacion", "Por qué se anuló."),
        new("VentasPorFacturar", "FacturadaFuera", "Facturada fuera de ProContaVF (en el ERP): no se vuelve a facturar."),
        new("VentasPorFacturar", "IdFactura", "Factura (borrador o validada) en la que está; vacío, pendiente."),
        new("VentasPorFacturar", "Fuente", "De dónde viene: MANUAL, AVAIBOOK o ERP."),
        new("VentasPorFacturar", "IdExterno", "Identificador en la fuente (externalId de Avaibook, Id del ERP); reconoce la venta al reimportar."),
        new("VentasPorFacturar", "Huella", "Huella de los datos importados, para saber si han cambiado en la fuente."),
        new("VentasPorFacturar", "Incidencia", "Último cambio de la fuente que no se ha podido aplicar (venta ya facturada)."),
        new("VentasPorFacturar", "Notas", "Notas internas."),
        new("VentasPorFacturar", "FechaAlta", "Fecha y hora del alta."),
        new("VentasPorFacturar", "OperadorAlta", "Operador o proceso que la dio de alta."),
        new("VentasPorFacturar", "FechaModificacion", "Fecha y hora del último cambio."),
        new("VentasPorFacturar", "Version", "Versión de la fila (concurrencia optimista)."),
        new("AlojamientosAvaibook", null, "Alojamiento de Avaibook de una sociedad y el activo al que corresponden sus reservas."),
        new("AlojamientosAvaibook", "IdAlojamientoAvaibook", "Identificador interno."),
        new("AlojamientosAvaibook", "IdSociedad", "Sociedad."),
        new("AlojamientosAvaibook", "IdExterno", "Identificador del alojamiento en Avaibook (accommodationId)."),
        new("AlojamientosAvaibook", "Nombre", "Nombre del alojamiento en Avaibook."),
        new("AlojamientosAvaibook", "IdActivo", "Activo relacionado de sus reservas; vacío, sus reservas no se importan."),
        new("AlojamientosAvaibook", "Activo", "Si se importan sus reservas."),
        new("ReglasVenta", null, "Regla de venta: lo que se propone al facturar las ventas de un origen y un activo (concepto, IVA y cliente)."),
        new("ReglasVenta", "IdReglaVenta", "Identificador de la regla."),
        new("ReglasVenta", "IdSociedad", "Sociedad."),
        new("ReglasVenta", "IdOrigenVenta", "Origen de las ventas a las que se aplica."),
        new("ReglasVenta", "IdActivo", "Activo relacionado de las ventas a las que se aplica; vacío, todos los del origen que no tengan regla propia."),
        new("ReglasVenta", "IdConcepto", "Concepto de la línea de factura (nombre y cuenta de venta)."),
        new("ReglasVenta", "CausaExencion", "Causa de exención (E1…E6); vacía, sujeta con el IVA de TipoIva."),
        new("ReglasVenta", "TipoIva", "IVA de la línea (%) cuando no está exenta; vacío, el del concepto."),
        new("ReglasVenta", "IdCliente", "Cliente al que se facturan esas ventas (la plataforma) si la venta no lleva el suyo."),
        new("ReglasVenta", "Activa", "Si la regla se aplica."),
        new("ConexionesAvaibook", null, "Conexión de una sociedad con la API de propietario de Avaibook."),
        new("ConexionesAvaibook", "IdSociedad", "Sociedad."),
        new("ConexionesAvaibook", "Activa", "Si se puede importar."),
        new("ConexionesAvaibook", "Direccion", "Dirección de la API (https://api.avaibook.com/api/owner/)."),
        new("ConexionesAvaibook", "SecretoProtegido", "Token de la API, cifrado."),
        new("ConexionesAvaibook", "ImportarDesde", "Primera fecha de entrada que se importa (las anteriores vienen del ERP)."),
        new("ConexionesAvaibook", "UltimaImportacion", "Fecha y hora de la última importación."),
        new("ConexionesAvaibook", "OperadorUltimaImportacion", "Operador de la última importación."),
        new("ConexionesAvaibook", "ResumenUltimaImportacion", "Resumen de la última importación, sin datos personales."),
    ];

    /// <summary>Clave de proceso de la plantilla de sistema de la compensación (la misma que PlantillaCompensacionComision.ClaveProceso).</summary>
    public const string ClaveCompensacion = "comision-plataforma";

    public const string NombreCompensacion = "Compensación de comisión de plataforma";

    private const string DescripcionCompensacion =
        "Compensa la comisión de una plataforma (Airbnb, Booking…) que la plataforma descuenta de lo que paga: la cuenta de acreedor (410) de la " +
        "factura de comisión al Debe contra la cuenta de cliente (430) del mismo tercero al Haber, por lo que la factura llevó a la 410. Así la 430 " +
        "queda con lo que ingresa el banco. Es una plantilla de sistema: la ejecuta la exportación de las facturas de compra y no se usa a mano.";

    private const string EjemploCompensacion =
        "{\"ejercicio\":2026,\"cuentas\":{\"4100001\":\"Plataforma Ejemplo Ltd.\",\"4300001\":\"Plataforma Ejemplo Ltd.\"}," +
        "\"registros\":[{\"clave\":\"1\",\"fecha\":\"2026-03-31\",\"campos\":{\"CuentaProveedor\":\"4100001\",\"CuentaCliente\":\"4300001\"," +
        "\"Importe\":152.40,\"Concepto\":\"Compensación comisión Plataforma Ejemplo Ltd. fra. EJ-0001\"}}]}";

    /// <summary>Líneas de la plantilla de compensación: (orden, cuenta, lado, importe, concepto).</summary>
    private static readonly (short Orden, string Cuenta, string Lado, string Importe, string Concepto)[] LineasCompensacion =
    [
        (1, "CuentaProveedor", "D", "Importe", "Concepto"),
        (2, "CuentaCliente", "H", "Importe", "Concepto"),
    ];

    /// <summary>
    /// Compensación de la comisión de las plataformas (facturacion/reservas/compensacion-comision 2026-11-16): la plantilla de sistema
    /// «Compensación de comisión de plataforma», que da el asiento que lleva la 410 de cada factura de comisión contra la 430 del mismo tercero.
    /// Solo añade la plantilla: no cambia ninguna tabla.
    /// </summary>
    public static Migracion CompensacionComision { get; } = new(
        "20261116_1700_COMPENSACION_COMISION", 261116017,
        "Ventas por facturar: plantilla de sistema de la compensación de la comisión de las plataformas (410 contra 430).",
        "facturacion/reservas/compensacion-comision",
        new PasoDatos(
            "Dar de alta la plantilla de sistema «" + NombreCompensacion + "»",
            "INSERT PlantillasAsiento (" + NombreCompensacion + ", SISTEMA, PROCESO " + ClaveCompensacion + ", FECHA_ORIGEN) + PlantillasAsientoLineas " +
            string.Join("; ", LineasCompensacion.Select(l => $"{l.Orden} {l.Cuenta} {l.Lado} {l.Importe} {l.Concepto}")) + "; ejemplo " + EjemploCompensacion,
            async (s, e) => e.Tabla("PlantillasAsiento") is not null && await IdPlantillaCompensacionAsync(s) is not null,
            async (s, _) => await CargarPlantillaCompensacionAsync(s)));

    private static async Task<int?> IdPlantillaCompensacionAsync(ISesionDatos s) =>
        await s.EscalarAsync("SELECT TOP 1 IdPlantillaAsiento FROM PlantillasAsiento WHERE ClaveProceso = ? AND IdSociedad IS NULL", ClaveCompensacion) is { } v and not DBNull
            ? Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    private static async Task CargarPlantillaCompensacionAsync(ISesionDatos s)
    {
        if (await IdPlantillaCompensacionAsync(s) is not null) return;
        await s.EjecutarAsync(
            "INSERT INTO PlantillasAsiento (Nombre, Descripcion, Tipo, IdSociedad, Origen, ClaveProceso, ReglaFecha, AgruparPorCuenta, Activa, MotivoPropuesto, Ejemplo, Orden, Clase) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            NombreCompensacion, DescripcionCompensacion, "SISTEMA", DBNull.Value, "PROCESO", ClaveCompensacion, "FECHA_ORIGEN", false, true, DBNull.Value, EjemploCompensacion, (short)102, "PROCESO");
        var id = await s.UltimoIdAsync();
        foreach (var l in LineasCompensacion)
            await s.EjecutarAsync(
                "INSERT INTO PlantillasAsientoLineas (IdPlantillaAsiento, NumeroAsiento, Orden, PorCadaApunte, FormulaCuenta, Lado, FormulaImporte, FormulaConcepto, FormulaCentro, Condicion) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                id, (short)1, l.Orden, false, l.Cuenta, l.Lado, l.Importe, l.Concepto, DBNull.Value, DBNull.Value);
    }

    /// <summary>
    /// Factura nominal al huésped (facturacion/reservas 2026-11-25 14:13): la regla de venta puede pedir una factura por reserva
    /// a nombre del huésped (FacturaAlHuesped), que se da de alta como cliente con la 430 del cliente de la regla, e indicar el
    /// acreedor de la plataforma (IdAcreedor) para compensar su comisión aunque cliente y acreedor sean terceros distintos.
    /// Las ventas guardan el email y el teléfono del huésped que da Avaibook. Solo añade columnas.
    /// </summary>
    public static Migracion FacturaNominalHuesped { get; } = new(
        "20261125_1500_FACTURA_NOMINAL_HUESPED", 261125015,
        "Ventas por facturar: factura nominal al huésped, acreedor de la plataforma en la regla y contacto del huésped.",
        "facturacion/reservas",
        new AnadirColumnaObligatoria("ReglasVenta", "FacturaAlHuesped", "YESNO", "No"),
        new AnadirColumna("ReglasVenta", "IdAcreedor", "LONG"),
        new PasoPersonalizado(
            "Relacionar ReglasVenta (FK_ReglasVenta_Acreedor)",
            "ALTER TABLE ReglasVenta ADD CONSTRAINT FK_ReglasVenta_Acreedor FOREIGN KEY (IdAcreedor) REFERENCES Proveedores (IdProveedor)",
            (_, e) => Task.FromResult(MigracionesOrganizacion.TieneRelacion(e, "ReglasVenta", "FK_ReglasVenta_Acreedor")),
            (s, _) => s.EjecutarAsync("ALTER TABLE ReglasVenta ADD CONSTRAINT FK_ReglasVenta_Acreedor FOREIGN KEY (IdAcreedor) REFERENCES Proveedores (IdProveedor)")),
        new AnadirColumna("VentasPorFacturar", "EmailTitular", "TEXT(255)"),
        new AnadirColumna("VentasPorFacturar", "TelefonoTitular", "TEXT(50)"))
    {
        Descripciones =
        [
            new("ReglasVenta", "FacturaAlHuesped", "Si cada venta se factura a nombre de su huésped (una factura por venta): el huésped se da de alta como cliente con la 430 del cliente de la regla, que comparten todos los huéspedes del origen."),
            new("ReglasVenta", "IdAcreedor", "Acreedor (proveedor) de la plataforma del origen, cuya comisión se compensa contra la 430 del cliente de la regla; vacío si es el mismo tercero que el cliente."),
            new("VentasPorFacturar", "EmailTitular", "Email del huésped que da Avaibook (dato personal): reconoce al huésped que repite al darlo de alta como cliente."),
            new("VentasPorFacturar", "TelefonoTitular", "Teléfono del huésped que da Avaibook (dato personal), que pasa a su ficha de cliente."),
        ],
    };

    /// <summary>
    /// Impuesto turístico de Cataluña (esquema 121; facturacion/reservas/impuesto-turistico 2026-12-14 10:05): la ocupación de cada venta por facturar
    /// (personas, de dónde salen, menores de 17 exentos, estancia exenta y su motivo, y el código de reserva de Avaibook), las tarifas por municipio y fecha
    /// con las tres de Castelldefels, el tope de noches y la edad exenta en Configuracion, los semestres marcados como presentados y la página de
    /// reservas de la web de Avaibook. Solo añade: las personas de las ventas ya importadas las rellena la siguiente importación del API.
    /// </summary>
    public static Migracion ImpuestoTuristico { get; } = new(
        "20261214_1100_IMPUESTO_TURISTICO", 261214110,
        "Impuesto turístico de Cataluña: personas, menores y estancia exenta de cada venta por facturar, tarifas por municipio y fecha, tope de noches, " +
        "edad exenta, semestres presentados y la web de reservas de Avaibook.",
        "facturacion/reservas/impuesto-turistico",
        new AnadirColumna("VentasPorFacturar", "Personas", "LONG"),
        new AnadirColumna("VentasPorFacturar", "PersonasAvaibook", "LONG"),
        new AnadirColumna("VentasPorFacturar", "OrigenPersonas", "TEXT(10)"),
        new AnadirColumna("VentasPorFacturar", "Menores", "LONG"),
        new AnadirColumna("VentasPorFacturar", "OrigenMenores", "TEXT(10)"),
        new AnadirColumnaObligatoria("VentasPorFacturar", "EstanciaExenta", "YESNO", "No"),
        new AnadirColumna("VentasPorFacturar", "MotivoExencion", "TEXT(255)"),
        new AnadirColumna("VentasPorFacturar", "IdAvaibook", "TEXT(20)"),
        new CrearTabla("ImpuestoTuristicoTarifas",
            "CREATE TABLE ImpuestoTuristicoTarifas (IdImpuestoTuristicoTarifa COUNTER CONSTRAINT PK_ImpuestoTuristicoTarifas PRIMARY KEY, " +
            "Municipio TEXT(100) NOT NULL, TipoEstablecimiento TEXT(10) NOT NULL, Desde DATETIME NOT NULL, " +
            "TarifaGeneral CURRENCY NOT NULL, RecargoMunicipal CURRENCY NOT NULL, Fuente TEXT(255))"),
        new CrearIndice("ImpuestoTuristicoTarifas", "UX_ImpuestoTuristicoTarifas_Desde",
            "CREATE UNIQUE INDEX UX_ImpuestoTuristicoTarifas_Desde ON ImpuestoTuristicoTarifas (Municipio, TipoEstablecimiento, Desde)"),
        new PasoDatos("Tarifas de Castelldefels (vivienda de uso turístico) desde el 01/04/2026",
            "INSERT ImpuestoTuristicoTarifas Castelldefels ET4 2026-04-01 1.75+0; 2026-10-01 1.75+1.75; 2027-04-01 2.50+2.40",
            // Hecho si la tabla ya tiene alguna tarifa: después se mantienen a mano en Parámetros y tablas.
            async (s, e) => e.Tabla("ImpuestoTuristicoTarifas") is not null &&
                System.Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ImpuestoTuristicoTarifas"), System.Globalization.CultureInfo.InvariantCulture) > 0,
            async (s, _) =>
            {
                await s.EjecutarAsync("INSERT INTO ImpuestoTuristicoTarifas (Municipio, TipoEstablecimiento, Desde, TarifaGeneral, RecargoMunicipal, Fuente) " +
                    "VALUES ('Castelldefels', 'ET4', DateSerial(2026, 4, 1), 1.75, 0, 'Ley 2/2026')");
                await s.EjecutarAsync("INSERT INTO ImpuestoTuristicoTarifas (Municipio, TipoEstablecimiento, Desde, TarifaGeneral, RecargoMunicipal, Fuente) " +
                    "VALUES ('Castelldefels', 'ET4', DateSerial(2026, 10, 1), 1.75, 1.75, 'ATC · recargo de Castelldefels')");
                await s.EjecutarAsync("INSERT INTO ImpuestoTuristicoTarifas (Municipio, TipoEstablecimiento, Desde, TarifaGeneral, RecargoMunicipal, Fuente) " +
                    "VALUES ('Castelldefels', 'ET4', DateSerial(2027, 4, 1), 2.5, 2.4, 'ATC · a confirmar en marzo de 2027')");
            }),
        new AnadirColumnaObligatoria("Configuracion", "ImpuestoTuristicoTopeNoches", "LONG", "7"),
        new AnadirColumnaObligatoria("Configuracion", "ImpuestoTuristicoEdadExenta", "LONG", "17"),
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ConexionesAvaibook).
        new CrearTabla("ImpuestoTuristicoSemestres",
            "CREATE TABLE ImpuestoTuristicoSemestres (IdImpuestoTuristicoSemestre COUNTER CONSTRAINT PK_ImpuestoTuristicoSemestres PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, Inicio DATETIME NOT NULL, FechaPresentacion DATETIME NOT NULL, Importe CURRENCY, " +
            "Operador TEXT(30), FechaAnotacion DATETIME NOT NULL)"),
        new CrearIndice("ImpuestoTuristicoSemestres", "UX_ImpuestoTuristicoSemestres_Semestre",
            "CREATE UNIQUE INDEX UX_ImpuestoTuristicoSemestres_Semestre ON ImpuestoTuristicoSemestres (IdSociedad, Inicio)"),
        new AnadirColumna("ConexionesAvaibook", "WebReservas", "TEXT(255)"))
    {
        Descripciones =
        [
            new("VentasPorFacturar", "Personas", "Personas de la reserva que pagan el impuesto turístico antes de restar los menores (adultos más niños, sin bebés); vacío: sin dato, la reserva no entra en el cálculo."),
            new("VentasPorFacturar", "PersonasAvaibook", "Último número de huéspedes (numberOfguests) que dio el API de Avaibook; si cambia y las personas se corrigieron a mano, la venta pasa a incidencia."),
            new("VentasPorFacturar", "OrigenPersonas", "De dónde salen las personas: AVAIBOOK (API), EXCEL (adultos más niños de «Exportar reservas») o MANO (apuntadas en la ficha, que ninguna importación pisa)."),
            new("VentasPorFacturar", "Menores", "Menores de la edad exenta (17 años) que se restan de las personas en el impuesto turístico; vacío: sin revisar (cuenta como ninguno)."),
            new("VentasPorFacturar", "OrigenMenores", "De dónde salen los menores, de más a menos fiable: MANO (ficha), EDAD (todos los viajeros registrados), REGISTRO (viajeros registrados o «Niños», el mayor) o NINOS («Niños» de «Exportar reservas»)."),
            new("VentasPorFacturar", "EstanciaExenta", "Estancia exenta del impuesto turístico entera (por ejemplo, por motivos de salud): no suma cuota."),
            new("VentasPorFacturar", "MotivoExencion", "Motivo de la exención de la estancia, para justificarla."),
            new("VentasPorFacturar", "IdAvaibook", "Código de la reserva en la web de Avaibook (columna Id de sus informes, 10 caracteres): cruza los ficheros «Exportar reservas» y «Exportar viajeros» con la venta."),
            new("ImpuestoTuristicoTarifas", null, "Tarifas del impuesto sobre las estancias en establecimientos turísticos de Cataluña por municipio y tipo de establecimiento: cada fila vale desde su fecha hasta la siguiente."),
            new("ImpuestoTuristicoTarifas", "IdImpuestoTuristicoTarifa", "Identificador de la tarifa."),
            new("ImpuestoTuristicoTarifas", "Municipio", "Municipio del piso, como la población de la dirección del activo (ActivosInmuebles.Municipio); se compara sin mayúsculas ni acentos."),
            new("ImpuestoTuristicoTarifas", "TipoEstablecimiento", "Tipo de establecimiento: ET4, vivienda de uso turístico."),
            new("ImpuestoTuristicoTarifas", "Desde", "Primer día de entrada de reserva al que se aplica."),
            new("ImpuestoTuristicoTarifas", "TarifaGeneral", "Tarifa de la Generalitat por persona y noche, en euros."),
            new("ImpuestoTuristicoTarifas", "RecargoMunicipal", "Recargo del ayuntamiento por persona y noche, en euros (0 si no tiene)."),
            new("ImpuestoTuristicoTarifas", "Fuente", "De dónde sale la tarifa (ley, página de la Agència Tributària de Catalunya…)."),
            new("Configuracion", "ImpuestoTuristicoTopeNoches", "Máximo de noches por persona y estancia que pagan el impuesto turístico (7)."),
            new("Configuracion", "ImpuestoTuristicoEdadExenta", "Edad por debajo de la cual el huésped está exento del impuesto turístico (17: exentos los menores de 17 años)."),
            new("ImpuestoTuristicoSemestres", null, "Semestres del impuesto turístico marcados como presentados en el modelo 950: apagan el aviso de Inicio."),
            new("ImpuestoTuristicoSemestres", "IdImpuestoTuristicoSemestre", "Identificador del registro."),
            new("ImpuestoTuristicoSemestres", "IdSociedad", "Sociedad que lo presentó (sin relación: Sociedades está en el máximo de Access)."),
            new("ImpuestoTuristicoSemestres", "Inicio", "Primer día del semestre (1 de abril o 1 de octubre)."),
            new("ImpuestoTuristicoSemestres", "FechaPresentacion", "Fecha en que se presentó el modelo 950 del semestre."),
            new("ImpuestoTuristicoSemestres", "Importe", "Total a ingresar que daba el informe al marcarlo."),
            new("ImpuestoTuristicoSemestres", "Operador", "Operador que lo marcó."),
            new("ImpuestoTuristicoSemestres", "FechaAnotacion", "Fecha y hora en que se marcó."),
            new("ConexionesAvaibook", "WebReservas", "Página de la web de Avaibook donde se descargan los informes «Exportar reservas» y «Exportar viajeros» (vacía: https://app.avaibook.com/reservas_gestionar.php)."),
        ],
    };

    /// <summary>
    /// Cliente y nombre del libro de IVA repercutido de 2026 que no son los de su factura (esquema 124; facturacion/factura-venta, propietario
    /// 2026-12-16 18:44): los de las facturas de huéspedes cuyo destinatario se corrigió después de contabilizarlas. Solo cambia datos; el detalle,
    /// en <see cref="CorreccionNombreLibro"/>.
    /// </summary>
    public static Migracion ClienteLibroIva { get; } = new(
        "20261216_1900_CLIENTE_LIBRO_IVA", 261216190,
        "Libro de IVA repercutido de 2026: el registro de una factura cuyo destinatario se corrigió después de contabilizarla pasa al cliente y al nombre de la factura.",
        "facturacion/factura-venta",
        new PasoDatos("Poner en el libro de IVA repercutido de 2026 el cliente y el nombre de su factura",
            "CorreccionNombreLibro v1: IVARepercutido.IdCliente y NombreCliente de 2026 = Facturas.IdCliente y RazonSocial (o Nombre) si el cliente del registro no es el de su factura",
            async (s, _) => await CorreccionNombreLibro.HechaAsync(s),
            async (s, _) => await CorreccionNombreLibro.AplicarAsync(s)));

    /// <summary>
    /// Reparto de la compensación de las comisiones de las plataformas (facturacion/reservas/compensacion-comision/pantalla 2026-12-21 09:25): una fila
    /// por factura de comisión (FacturasCompra) y factura de venta compensada contra ella, con el importe. El asiento de compensación lleva un apunte de la
    /// 430 por fila, con el número de la factura de venta como documento. Solo guarda lo compensado (las propuestas se calculan al abrir la pantalla).
    /// IdFactura va sin relación: Facturas ya tiene el máximo de índices de Access (32). Solo añade.
    /// </summary>
    public static Migracion RepartoCompensacionComision { get; } = new(
        "20261223_1310_REPARTO_COMPENSACION_COMISION", 261223131,
        "Ventas: reparto de cada factura de comisión de una plataforma entre las facturas de venta que compensa.",
        "facturacion/reservas/compensacion-comision/pantalla",
        new CrearTabla("RepartosComision",
            "CREATE TABLE RepartosComision (IdRepartoComision COUNTER CONSTRAINT PK_RepartosComision PRIMARY KEY, " +
            "IdRegistro LONG NOT NULL CONSTRAINT FK_RepartosComision_FacturaCompra REFERENCES FacturasCompra (IdRegistro), " +
            "IdFactura LONG NOT NULL, " + // sin relación: Facturas ya tiene el máximo de índices de Access (32)
            "Importe CURRENCY NOT NULL, Importe410 CURRENCY NOT NULL)"),
        new CrearIndice("RepartosComision", "UX_RepartosComision_CompraVenta",
            "CREATE UNIQUE INDEX UX_RepartosComision_CompraVenta ON RepartosComision (IdRegistro, IdFactura)"),
        new CrearIndice("RepartosComision", "IX_RepartosComision_Factura", "CREATE INDEX IX_RepartosComision_Factura ON RepartosComision (IdFactura)"))
    {
        Descripciones =
        [
            new("RepartosComision", null, "Reparto de la compensación de la comisión de una plataforma (Airbnb, Booking…): qué parte de cada factura de comisión se ha compensado contra cada factura de venta, en Ventas › Compensar comisiones. Su asiento lleva un apunte de la 430 por fila."),
            new("RepartosComision", "IdRepartoComision", "Identificador autonumérico de la fila del reparto."),
            new("RepartosComision", "IdRegistro", "Factura de comisión de la plataforma (factura de compra) que se compensa."),
            new("RepartosComision", "IdFactura", "Factura de venta contra la que se compensa esa parte de la comisión."),
            new("RepartosComision", "Importe", "Parte de la comisión compensada contra la factura de venta, en euros (negativa en un abono)."),
            new("RepartosComision", "Importe410", "Lo que la factura de comisión llevó a la 410 cuando se compensó: si al re-exportarla cambia, la compensación se quita."),
        ],
    };

    /// <summary>
    /// Web de huéspedes (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped, entrega 2): conexión con la web de cobro de la tasa
    /// turística y, en cada venta, el id de la reserva en el API de Avaibook, cuándo se le envió el enlace y lo que pagó en la web.
    /// </summary>
    public static Migracion WebHuespedes { get; } = new(
        "20261223_1840_WEB_HUESPEDES", 261223184,
        "Web de huéspedes: conexión (dirección, clave de los enlaces, días antes de la entrada, texto del mensaje e IVA) y, en cada venta por facturar, " +
        "el id de la reserva en el API de Avaibook, el envío del enlace de cobro y el cobro de la tasa turística en la web.",
        "facturacion/reservas/impuesto-turistico/enlace-para-el-huesped",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ConexionesAvaibook).
        new CrearTabla("ConexionesWebHuespedes",
            "CREATE TABLE ConexionesWebHuespedes (IdSociedad TEXT(3) CONSTRAINT PK_ConexionesWebHuespedes PRIMARY KEY, Activa YESNO NOT NULL, " +
            "Direccion TEXT(255), ClaveProtegida MEMO, DiasAntes LONG NOT NULL, TextoMensaje MEMO, TipoIva LONG NOT NULL, " +
            "FechaModificacion DATETIME, OperadorModificacion TEXT(100))"),
        new AnadirColumna("VentasPorFacturar", "IdApiAvaibook", "TEXT(20)"),
        new AnadirColumna("VentasPorFacturar", "EnlaceTasaEnviado", "DATETIME"),
        new AnadirColumna("VentasPorFacturar", "TasaCobrada", "CURRENCY"),
        new AnadirColumna("VentasPorFacturar", "TasaFechaCobro", "DATETIME"),
        new AnadirColumna("VentasPorFacturar", "TasaTransaccion", "TEXT(30)"))
    {
        Descripciones =
        [
            new("ConexionesWebHuespedes", null, "Conexión de cada sociedad con la web pública donde el huésped paga la tasa turística (Integraciones › «Web de huéspedes · Conexión»)."),
            new("ConexionesWebHuespedes", "IdSociedad", "Sociedad de la conexión (sin relación: Sociedades está en el máximo de Access)."),
            new("ConexionesWebHuespedes", "Activa", "Desactivada, no se ofrecen «Copiar enlace de cobro» ni «Enviar enlace de cobro al huésped»."),
            new("ConexionesWebHuespedes", "Direccion", "Dirección de la web de huéspedes, por ejemplo https://tasa.dinamica.tech/."),
            new("ConexionesWebHuespedes", "ClaveProtegida", "Clave con que se firman los enlaces (la misma que CLAVE_ENLACES de la web), cifrada para este equipo y usuario de Windows."),
            new("ConexionesWebHuespedes", "DiasAntes", "Días antes de la entrada en que se enviará el enlace solo (0, el mismo día; −1, el día después); lo usará el envío automático."),
            new("ConexionesWebHuespedes", "TextoMensaje", "Texto del mensaje al huésped, con {enlace}, {huesped}, {piso}, {entrada} y {salida}; vacío, el texto por defecto."),
            new("ConexionesWebHuespedes", "TipoIva", "IVA, en %, que la web suma a la tasa (10)."),
            new("ConexionesWebHuespedes", "FechaModificacion", "Cuándo se guardó por última vez."),
            new("ConexionesWebHuespedes", "OperadorModificacion", "Quién la guardó por última vez."),
            new("VentasPorFacturar", "IdApiAvaibook", "Id de la reserva en el API de Avaibook (el que pide su API de mensajes); lo pone la importación de Avaibook."),
            new("VentasPorFacturar", "EnlaceTasaEnviado", "Cuándo se envió al huésped el enlace de cobro de la tasa turística por el API de mensajes de Avaibook; vacío, nunca."),
            new("VentasPorFacturar", "TasaCobrada", "Lo que pagó el huésped en la web de huéspedes por la tasa turística, IVA incluido (lo recoge «Descargar PayPal…»); no se factura ni se contabiliza."),
            new("VentasPorFacturar", "TasaFechaCobro", "Fecha y hora del cobro de la tasa en la web (la del movimiento de PayPal)."),
            new("VentasPorFacturar", "TasaTransaccion", "Id de la transacción de PayPal del cobro de la tasa en la web."),
        ],
    };

    /// <summary>
    /// Planning de reservas (facturacion/reservas/planilla-de-reservas/planning, entrega 2 de la planilla de reservas): en cada venta por facturar, el
    /// código de acceso del piso para la estancia y cuándo se le envió al huésped, la hora a la que dice que llega y si la tasa turística se cobró en
    /// metálico. Los nombres de las tres primeras se acordaron con integraciones/nuki (2026-12-26 13:55), que añadirá después lo suyo. Solo añade.
    /// </summary>
    public static Migracion PlanningReservas { get; } = new(
        "20261226_1450_PLANNING_RESERVAS", 261226145,
        "Ventas: código de acceso de la estancia y su envío al huésped, hora de llegada y tasa turística cobrada en metálico (planning de reservas).",
        "facturacion/reservas/planilla-de-reservas/planning",
        new AnadirColumna("VentasPorFacturar", "CodigoAcceso", "TEXT(10)"),
        new AnadirColumna("VentasPorFacturar", "CodigoAccesoEnviado", "DATETIME"),
        new AnadirColumna("VentasPorFacturar", "HoraLlegada", "TEXT(5)"),
        new AnadirColumnaObligatoria("VentasPorFacturar", "TasaEnMetalico", "YESNO", "No"))
    {
        Descripciones =
        [
            new("VentasPorFacturar", "CodigoAcceso", "Código de la cerradura del piso para esta estancia (solo cifras), que se da al huésped; lo escribe el operador en el planning de reservas. Ninguna importación lo pisa."),
            new("VentasPorFacturar", "CodigoAccesoEnviado", "Cuándo se le envió al huésped el código de acceso; vacío, nunca. Si el código cambia, vuelve a vacío."),
            new("VentasPorFacturar", "HoraLlegada", "Hora a la que el huésped ha dicho que llega, como HH:mm; vacía si no la ha dicho. Ninguna importación la pisa."),
            new("VentasPorFacturar", "TasaEnMetalico", "La tasa turística se cobró en metálico (marcada a mano): TasaCobrada y TasaFechaCobro son las de ese cobro y no hay transacción de PayPal. No se factura ni se contabiliza."),
        ],
    };

    /// <summary>
    /// Nuki (integraciones/nuki, entrega 3 de la planilla de reservas): conexión por sociedad con la API web de Nuki (token cifrado, horas del código y
    /// días tras la salida para borrarlo, texto del mensaje), la cerradura de cada piso y, en cada venta por facturar, el id de la autorización creada en
    /// Nuki para su código de acceso. Solo añade.
    /// </summary>
    public static Migracion Nuki { get; } = new(
        "20261226_1610_NUKI", 261226161,
        "Nuki: conexión por sociedad (token, horas de validez del código, días para borrarlo y mensaje), cerradura de cada piso y, en cada venta por facturar, " +
        "el id de la autorización de Nuki de su código de acceso.",
        "integraciones/nuki",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ConexionesAvaibook).
        new CrearTabla("ConexionesNuki",
            "CREATE TABLE ConexionesNuki (IdSociedad TEXT(3) CONSTRAINT PK_ConexionesNuki PRIMARY KEY, Activa YESNO NOT NULL, TokenProtegido MEMO, " +
            "HoraDesde TEXT(5) NOT NULL, HoraHasta TEXT(5) NOT NULL, DiasBorrado LONG NOT NULL, TextoMensaje MEMO, " +
            "UltimaRevision DATETIME, ResumenUltimaRevision TEXT(255), FechaModificacion DATETIME, OperadorModificacion TEXT(100))"),
        new CrearTabla("CerradurasNuki",
            "CREATE TABLE CerradurasNuki (IdCerraduraNuki COUNTER CONSTRAINT PK_CerradurasNuki PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "IdSmartlock TEXT(20) NOT NULL, NombreNuki TEXT(100), IdActivo LONG CONSTRAINT FK_CerradurasNuki_Activo REFERENCES Activos (IdActivo), " +
            "Teclado YESNO NOT NULL, FechaLectura DATETIME)"),
        new CrearIndice("CerradurasNuki", "UX_CerradurasNuki_Smartlock",
            "CREATE UNIQUE INDEX UX_CerradurasNuki_Smartlock ON CerradurasNuki (IdSociedad, IdSmartlock)"),
        new AnadirColumna("VentasPorFacturar", "IdAutorizacionNuki", "TEXT(40)"))
    {
        Descripciones =
        [
            new("ConexionesNuki", null, "Conexión de cada sociedad con la API web de Nuki, que crea los códigos de acceso de las cerraduras de los pisos (Integraciones › «Nuki · Conexión»)."),
            new("ConexionesNuki", "IdSociedad", "Sociedad de la conexión (sin relación: Sociedades está en el máximo de Access)."),
            new("ConexionesNuki", "Activa", "Desactivada, no se crean, cambian ni borran códigos en Nuki; el código se puede seguir apuntando a mano."),
            new("ConexionesNuki", "TokenProtegido", "Token de la API de Nuki Web (Nuki Web › API › «Generar token de API»), cifrado para este equipo y usuario de Windows."),
            new("ConexionesNuki", "HoraDesde", "Hora del día de llegada desde la que vale el código, como HH:mm (15:00), en hora de Madrid."),
            new("ConexionesNuki", "HoraHasta", "Hora del día de salida hasta la que vale el código, como HH:mm (12:00), en hora de Madrid."),
            new("ConexionesNuki", "DiasBorrado", "Días después de la salida en que el programa borra el código en Nuki (3); en la reserva se queda como histórico."),
            new("ConexionesNuki", "TextoMensaje", "Texto del mensaje con el código al huésped, con {codigo}, {piso}, {entrada}, {salida}, {horaDesde} y {horaHasta}; vacío, el texto por defecto."),
            new("ConexionesNuki", "UltimaRevision", "Cuándo se pusieron al día por última vez los códigos en Nuki (tras importar de Avaibook)."),
            new("ConexionesNuki", "ResumenUltimaRevision", "Qué cambió en Nuki la última vez que se pusieron al día los códigos."),
            new("ConexionesNuki", "FechaModificacion", "Cuándo se guardó por última vez."),
            new("ConexionesNuki", "OperadorModificacion", "Quién la guardó por última vez."),
            new("CerradurasNuki", null, "Cerraduras de la cuenta de Nuki, leídas con «Probar la conexión», y el piso (activo) de cada una (Integraciones › «Nuki · Cerraduras»)."),
            new("CerradurasNuki", "IdCerraduraNuki", "Número interno de la cerradura en el programa."),
            new("CerradurasNuki", "IdSociedad", "Sociedad de la conexión con Nuki de la que se leyó."),
            new("CerradurasNuki", "IdSmartlock", "Id de la cerradura en Nuki (smartlockId), el que pide su API."),
            new("CerradurasNuki", "NombreNuki", "Nombre de la cerradura en la aplicación de Nuki, para reconocerla."),
            new("CerradurasNuki", "IdActivo", "Piso (activo) donde está la cerradura: sus reservas reciben el código en ella. Vacío, no se usa."),
            new("CerradurasNuki", "Teclado", "La cerradura tiene el Keypad emparejado (sin él no admite códigos), según la última lectura."),
            new("CerradurasNuki", "FechaLectura", "Cuándo se leyó de Nuki por última vez."),
            new("VentasPorFacturar", "IdAutorizacionNuki", "Id de la autorización de Nuki con el código de acceso de esta estancia; vacío, el código se apuntó a mano o ya se borró en Nuki; «?», Nuki aceptó el código pero aún no había dado su id (se busca al poner al día los códigos)."),
        ],
    };
    /// <summary>
    /// Estado de las cerraduras Nuki (integraciones/nuki/gestion-cerraduras): el último estado leído de cada cerradura (cerrada o abierta, puerta, conexión,
    /// batería de la cerradura y del teclado, firmware, ajustes y última actividad) y cuándo se leyó, para que Inicio avise sin llamar a Nuki. Solo añade.
    /// </summary>
    public static Migracion EstadoCerradurasNuki { get; } = new(
        "20261226_1715_ESTADO_CERRADURAS_NUKI", 261226171,
        "Nuki: último estado leído de cada cerradura (cerrada o abierta, puerta, conexión, baterías, firmware, ajustes y última actividad) y cuándo se leyó.",
        "integraciones/nuki/gestion-cerraduras",
        new AnadirColumna("CerradurasNuki", "EstadoCerradura", "LONG"),
        new AnadirColumna("CerradurasNuki", "EstadoPuerta", "LONG"),
        new AnadirColumnaObligatoria("CerradurasNuki", "EnLinea", "YESNO", "No"),
        new AnadirColumna("CerradurasNuki", "SinConexionDesde", "DATETIME"),
        new AnadirColumna("CerradurasNuki", "Bateria", "LONG"),
        new AnadirColumnaObligatoria("CerradurasNuki", "BateriaCritica", "YESNO", "No"),
        new AnadirColumnaObligatoria("CerradurasNuki", "TecladoBateriaCritica", "YESNO", "No"),
        new AnadirColumna("CerradurasNuki", "Firmware", "TEXT(20)"),
        new AnadirColumna("CerradurasNuki", "Ajustes", "TEXT(255)"),
        new AnadirColumna("CerradurasNuki", "UltimaActividad", "TEXT(255)"),
        new AnadirColumna("CerradurasNuki", "FechaEstado", "DATETIME"))
    {
        Descripciones =
        [
            new("CerradurasNuki", "EstadoCerradura", "Si la cerradura estaba cerrada o abierta en la última lectura, con el número de Nuki (state.state): 1 cerrada, 3 abierta, 5 pestillo abierto, 254 motor bloqueado; vacío, sin leer."),
            new("CerradurasNuki", "EstadoPuerta", "Cómo estaba la puerta en la última lectura, con el número de Nuki (doorState): 2 cerrada, 3 abierta; 0 o 1, sin sensor de puerta; vacío, sin leer."),
            new("CerradurasNuki", "EnLinea", "La cerradura estaba conectada a internet (wifi o Bridge) en la última lectura."),
            new("CerradurasNuki", "SinConexionDesde", "Desde cuándo se lee sin conexión: la primera lectura en que no estaba en línea; vacío, conectada. Inicio avisa pasada una hora."),
            new("CerradurasNuki", "Bateria", "Carga de la batería de la cerradura en la última lectura, en %; vacío si Nuki no la da. Por debajo del 25 % se avisa."),
            new("CerradurasNuki", "BateriaCritica", "Nuki decía que la batería de la cerradura está a punto de acabarse."),
            new("CerradurasNuki", "TecladoBateriaCritica", "Nuki decía que las pilas del teclado (Keypad) están a punto de acabarse."),
            new("CerradurasNuki", "Firmware", "Versión del programa interno de la cerradura, como 4.3.8."),
            new("CerradurasNuki", "Ajustes", "Lo que interesa de sus ajustes, en palabras (por ejemplo, «Cierre automático a los 3 min»)."),
            new("CerradurasNuki", "UltimaActividad", "La última entrada de su registro: cuándo, qué (abrir, cerrar) y cómo o quién."),
            new("CerradurasNuki", "FechaEstado", "Cuándo se leyó de Nuki este estado (al abrir la pestaña «Cerraduras», con «Actualizar de Nuki» o tras importar de Avaibook)."),
        ],
    };
    /// <summary>
    /// Cierre de las reservas del día (integraciones/avaibook): cada noche que el programa bloquea en el calendario de Avaibook (la acción de las 20:00 o
    /// el comando «bloquea» por WhatsApp), para liberar después solo esas y no tocar nunca los cierres que pone el propietario. Solo añade.
    /// </summary>
    public static Migracion BloqueosAvaibook { get; } = new(
        "20261228_1030_BLOQUEOS_AVAIBOOK", 261228103,
        "Avaibook: noches que el programa ha bloqueado en el calendario para cerrar las reservas del día, y cuándo las liberó; en los WhatsApp recibidos, cuándo se atendió su comando «bloquea».",
        "integraciones/avaibook",
        // Sin relación con Sociedades (máximo de Access), como ConexionesAvaibook.
        new CrearTabla("BloqueosAvaibook",
            "CREATE TABLE BloqueosAvaibook (IdBloqueoAvaibook COUNTER CONSTRAINT PK_BloqueosAvaibook PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "IdAlojamientoAvaibook LONG NOT NULL CONSTRAINT FK_BloqueosAvaibook_Alojamiento REFERENCES AlojamientosAvaibook (IdAlojamientoAvaibook), " +
            "Noche DATETIME NOT NULL, Origen TEXT(20) NOT NULL, FechaBloqueo DATETIME NOT NULL, Operador TEXT(100), FechaLiberado DATETIME, Nota TEXT(255))"),
        new CrearIndice("BloqueosAvaibook", "UX_BloqueosAvaibook_Noche",
            "CREATE UNIQUE INDEX UX_BloqueosAvaibook_Noche ON BloqueosAvaibook (IdAlojamientoAvaibook, Noche)"),
        new CrearIndice("BloqueosAvaibook", "IX_BloqueosAvaibook_Pendientes", "CREATE INDEX IX_BloqueosAvaibook_Pendientes ON BloqueosAvaibook (IdSociedad, FechaLiberado)"),
        new AnadirColumna("MensajesWhatsApp", "ComandoAtendido", "DATETIME"))
    {
        Descripciones =
        [
            new("BloqueosAvaibook", null, "Noches que el programa ha bloqueado en el calendario de Avaibook para cerrar las reservas del día (integraciones/avaibook). Solo se liberan estas: los cierres del propietario no están aquí y nunca se tocan."),
            new("BloqueosAvaibook", "IdBloqueoAvaibook", "Número interno del bloqueo."),
            new("BloqueosAvaibook", "IdSociedad", "Sociedad de la conexión con Avaibook."),
            new("BloqueosAvaibook", "IdAlojamientoAvaibook", "Piso (alojamiento de Avaibook) cuya noche se bloqueó."),
            new("BloqueosAvaibook", "Noche", "Noche bloqueada: la que empieza ese día, en hora de Madrid. Las reservas que entran al día siguiente no se ven afectadas."),
            new("BloqueosAvaibook", "Origen", "Quién la bloqueó: AUTOMATICO (la acción «Cerrar las reservas del día» de Automatizaciones) o COMANDO (el comando «bloquea» por WhatsApp)."),
            new("BloqueosAvaibook", "FechaBloqueo", "Cuándo se bloqueó en Avaibook."),
            new("BloqueosAvaibook", "Operador", "Operador o proceso que la bloqueó (Agente, o el tercero que mandó el comando)."),
            new("BloqueosAvaibook", "FechaLiberado", "Cuándo se liberó en Avaibook, ya pasada la noche; vacío, sigue bloqueada."),
            new("BloqueosAvaibook", "Nota", "Lo último que pasó al liberarla, si Avaibook no la quiso liberar."),
            new("MensajesWhatsApp", "ComandoAtendido", "Cuándo se atendió este WhatsApp como comando («bloquea», de un tercero con la función «Comandos por WhatsApp»); vacío, no era un comando o aún no se ha atendido. Cada comando se atiende una sola vez."),
        ],
    };

    /// <summary>Confirmar las personas de la reserva (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped/confirmar-personas).</summary>
    public static readonly Migracion ConfirmarPersonas = new(
        "20261228_2050_CONFIRMAR_PERSONAS", 261228205,
        "Confirmar las personas: en cada venta por facturar, bebés, mascotas y cuna que confirmó el huésped en la web, cuándo los confirmó y cuándo se le envió " +
        "el enlace; en la conexión con la web de huéspedes, plazas, cunas y si no se admiten mascotas.",
        "facturacion/reservas/impuesto-turistico/enlace-para-el-huesped/confirmar-personas",
        new AnadirColumna("VentasPorFacturar", "Bebes", "SHORT"),
        new AnadirColumna("VentasPorFacturar", "Mascotas", "SHORT"),
        new AnadirColumnaObligatoria("VentasPorFacturar", "Cuna", "YESNO", "No"),
        new AnadirColumna("VentasPorFacturar", "PersonasConfirmadas", "DATETIME"),
        new AnadirColumna("VentasPorFacturar", "EnlacePersonasEnviado", "DATETIME"),
        new AnadirColumna("ConexionesWebHuespedes", "Plazas", "BYTE"),
        new AnadirColumna("ConexionesWebHuespedes", "Cunas", "BYTE"),
        new AnadirColumnaObligatoria("ConexionesWebHuespedes", "SinMascotas", "YESNO", "No"))
    {
        Descripciones =
        [
            new("VentasPorFacturar", "Bebes", "Bebés (menos de 2 años) que confirmó el huésped en la web; no cuentan en Personas ni pagan la tasa. Vacío: sin dato."),
            new("VentasPorFacturar", "Mascotas", "Mascotas que confirmó el huésped en la web. Vacío: sin dato."),
            new("VentasPorFacturar", "Cuna", "El huésped pidió cuna para el bebé al confirmar las personas en la web."),
            new("VentasPorFacturar", "PersonasConfirmadas", "Cuándo confirmó el huésped las personas en la web de huéspedes (hora de Madrid); vacío, no las ha confirmado."),
            new("VentasPorFacturar", "EnlacePersonasEnviado", "Cuándo se envió al huésped el enlace para confirmar las personas; vacío, nunca."),
            new("ConexionesWebHuespedes", "Plazas", "Plazas de cada piso (un bebé con cuna no ocupa plaza); la web no deja confirmar más. Vacío: 4."),
            new("ConexionesWebHuespedes", "Cunas", "Cunas de cada piso. Vacío: 1."),
            new("ConexionesWebHuespedes", "SinMascotas", "Los pisos no admiten mascotas: la web no deja indicarlas. No (por defecto): se admiten y la web enseña sus normas."),
        ],
    };

    /// <summary>Mensajes a huéspedes (facturacion/reservas/mensajes-a-huespedes): textos por idioma, datos fijos de cada piso y qué está pegado en Avaibook. Solo añade.</summary>
    public static readonly Migracion MensajesHuespedes = new(
        "20261229_0900_MENSAJES_HUESPEDES", 261229090,
        "Mensajes a huéspedes: el texto de cada mensaje en cada idioma, los datos fijos de cada piso que se insertan en ellos y la marca de qué mensaje, piso e " +
        "idioma está pegado en las plantillas de Avaibook.",
        "facturacion/reservas/mensajes-a-huespedes",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ConexionesAvaibook).
        new CrearTabla("TextosMensajesHuespedes",
            "CREATE TABLE TextosMensajesHuespedes (IdTextoMensajeHuesped COUNTER CONSTRAINT PK_TextosMensajesHuespedes PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "Codigo TEXT(5) NOT NULL, Idioma TEXT(2) NOT NULL, Asunto TEXT(200), Cuerpo MEMO, FechaCambio DATETIME NOT NULL, Operador TEXT(100))"),
        new CrearIndice("TextosMensajesHuespedes", "UX_TextosMensajesHuespedes",
            "CREATE UNIQUE INDEX UX_TextosMensajesHuespedes ON TextosMensajesHuespedes (IdSociedad, Codigo, Idioma)"),
        new CrearTabla("DatosPisoMensajes",
            "CREATE TABLE DatosPisoMensajes (IdDatoPisoMensaje COUNTER CONSTRAINT PK_DatosPisoMensajes PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "IdActivo LONG NOT NULL CONSTRAINT FK_DatosPisoMensajes_Activo REFERENCES Activos (IdActivo), Clave TEXT(20) NOT NULL, Valor TEXT(255), FechaCambio DATETIME NOT NULL)"),
        new CrearIndice("DatosPisoMensajes", "UX_DatosPisoMensajes",
            "CREATE UNIQUE INDEX UX_DatosPisoMensajes ON DatosPisoMensajes (IdActivo, Clave)"),
        new CrearTabla("MensajesHuespedesPegados",
            "CREATE TABLE MensajesHuespedesPegados (IdMensajeHuespedPegado COUNTER CONSTRAINT PK_MensajesHuespedesPegados PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "Codigo TEXT(5) NOT NULL, IdActivo LONG NOT NULL CONSTRAINT FK_MensajesHuespedesPegados_Activo REFERENCES Activos (IdActivo), Idioma TEXT(2) NOT NULL, " +
            "FechaPegado DATETIME NOT NULL, Huella TEXT(64) NOT NULL, Operador TEXT(100))"),
        new CrearIndice("MensajesHuespedesPegados", "UX_MensajesHuespedesPegados",
            "CREATE UNIQUE INDEX UX_MensajesHuespedesPegados ON MensajesHuespedesPegados (IdActivo, Codigo, Idioma)"))
    {
        Descripciones =
        [
            new("TextosMensajesHuespedes", null, "Texto de cada mensaje a los huéspedes en cada idioma (Ventas › Avaibook › Mensajes). Mientras un mensaje no tiene fila, vale el texto de fábrica del programa."),
            new("TextosMensajesHuespedes", "IdTextoMensajeHuesped", "Número interno del texto."),
            new("TextosMensajesHuespedes", "IdSociedad", "Sociedad de los pisos (sin relación: Sociedades está en el máximo de Access)."),
            new("TextosMensajesHuespedes", "Codigo", "Mensaje de la secuencia: 1 confirmación, 2 registro de viajeros, 3 preparación de la llegada, 5 cómo entrar, 6 bienvenida y normas, 7 salida."),
            new("TextosMensajesHuespedes", "Idioma", "Idioma del texto: es, en, de, fr o it."),
            new("TextosMensajesHuespedes", "Asunto", "Asunto del correo que envía Avaibook; no admite parámetros."),
            new("TextosMensajesHuespedes", "Cuerpo", "Cuerpo con marcas sencillas: **negrita**, líneas con «- » para listas, #parametro# de Avaibook y {Dato del piso}."),
            new("TextosMensajesHuespedes", "FechaCambio", "Cuándo se cambió el texto por última vez."),
            new("TextosMensajesHuespedes", "Operador", "Operador que lo cambió."),
            new("DatosPisoMensajes", null, "Datos fijos de cada piso (caja de llaves, wifi, parking…) que se insertan solos en los mensajes de ese piso."),
            new("DatosPisoMensajes", "IdDatoPisoMensaje", "Número interno del dato."),
            new("DatosPisoMensajes", "IdSociedad", "Sociedad del piso (sin relación: Sociedades está en el máximo de Access)."),
            new("DatosPisoMensajes", "IdActivo", "Piso al que pertenece el dato."),
            new("DatosPisoMensajes", "Clave", "Qué dato es: PORTAL, CAJA, PUERTA, PARKING, WIFI_RED, WIFI_CLAVE, TELEFONO o GUIA."),
            new("DatosPisoMensajes", "Valor", "El dato, tal como saldrá en el mensaje."),
            new("DatosPisoMensajes", "FechaCambio", "Cuándo se cambió por última vez."),
            new("MensajesHuespedesPegados", null, "Qué mensaje, piso e idioma se ha pegado a mano en las plantillas automáticas de Avaibook, y con qué texto, para saber si sigue al día."),
            new("MensajesHuespedesPegados", "IdMensajeHuespedPegado", "Número interno de la marca."),
            new("MensajesHuespedesPegados", "IdSociedad", "Sociedad del piso (sin relación: Sociedades está en el máximo de Access)."),
            new("MensajesHuespedesPegados", "Codigo", "Mensaje de la secuencia que se pegó."),
            new("MensajesHuespedesPegados", "IdActivo", "Piso de la plantilla de Avaibook."),
            new("MensajesHuespedesPegados", "Idioma", "Idioma de la plantilla: es, en, de, fr o it."),
            new("MensajesHuespedesPegados", "FechaPegado", "Cuándo se marcó como pegado en Avaibook."),
            new("MensajesHuespedesPegados", "Huella", "Huella del asunto y del cuerpo que se pegaron; si la del texto de ahora es otra, el mensaje aparece como «cambiado» hasta volver a pegarlo."),
            new("MensajesHuespedesPegados", "Operador", "Operador que lo marcó."),
        ],
    };

    /// <summary>Texto propio de un piso en los mensajes a huéspedes (facturacion/reservas/mensajes-a-huespedes, propietario 2026-12-31). Solo añade.</summary>
    public static readonly Migracion TextosMensajesPiso = new(
        "20261231_1100_TEXTOS_MENSAJES_PISO", 261231110,
        "Mensajes a huéspedes: texto propio de un piso para un mensaje e idioma, cuando el piso no encaja en el texto común (parking, piscina, caja de llaves…).",
        "facturacion/reservas/mensajes-a-huespedes",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como TextosMensajesHuespedes).
        new CrearTabla("TextosMensajesHuespedesPiso",
            "CREATE TABLE TextosMensajesHuespedesPiso (IdTextoMensajeHuespedPiso COUNTER CONSTRAINT PK_TextosMensajesHuespedesPiso PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "IdActivo LONG NOT NULL CONSTRAINT FK_TextosMensajesHuespedesPiso_Activo REFERENCES Activos (IdActivo), Codigo TEXT(5) NOT NULL, Idioma TEXT(2) NOT NULL, " +
            "Asunto TEXT(200), Cuerpo MEMO, FechaCambio DATETIME NOT NULL, Operador TEXT(100))"),
        new CrearIndice("TextosMensajesHuespedesPiso", "UX_TextosMensajesHuespedesPiso",
            "CREATE UNIQUE INDEX UX_TextosMensajesHuespedesPiso ON TextosMensajesHuespedesPiso (IdActivo, Codigo, Idioma)"))
    {
        Descripciones =
        [
            new("TextosMensajesHuespedesPiso", null, "Texto propio de un piso para un mensaje a los huéspedes en un idioma. Si un piso no tiene fila, vale el texto común de TextosMensajesHuespedes o el de fábrica."),
            new("TextosMensajesHuespedesPiso", "IdTextoMensajeHuespedPiso", "Número interno del texto."),
            new("TextosMensajesHuespedesPiso", "IdSociedad", "Sociedad del piso (sin relación: Sociedades está en el máximo de Access)."),
            new("TextosMensajesHuespedesPiso", "IdActivo", "Piso al que pertenece el texto."),
            new("TextosMensajesHuespedesPiso", "Codigo", "Mensaje de la secuencia: 1, 2, 3, 5, 6 o 7 (los de Avaibook)."),
            new("TextosMensajesHuespedesPiso", "Idioma", "Idioma del texto: es, en, de, fr o it."),
            new("TextosMensajesHuespedesPiso", "Asunto", "Asunto del correo que envía Avaibook; no admite parámetros."),
            new("TextosMensajesHuespedesPiso", "Cuerpo", "Cuerpo con marcas sencillas: **negrita**, líneas con «- » para listas, #parametro# de Avaibook y {Dato del piso}."),
            new("TextosMensajesHuespedesPiso", "FechaCambio", "Cuándo se cambió el texto por última vez."),
            new("TextosMensajesHuespedesPiso", "Operador", "Operador que lo cambió."),
        ],
    };
}
