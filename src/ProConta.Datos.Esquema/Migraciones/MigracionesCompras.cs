using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Migraciones pedidas por los nodos de compras (docs/compras.md).</summary>
public static class MigracionesCompras
{
    /// <summary>
    /// Estructura nueva de las facturas de compra (compras/factura-compra 2026-11-05 11:24): sociedad-ejercicio explícito,
    /// proveedor, desgloses de IVA en la tabla hija DesglosesFacturaCompra (en lugar de las columnas fijas ImporteBI0-4 y
    /// TipoIVA1-4, que quedan como dato heredado), retención, moneda e importe original con el cambio aplicado y su fecha,
    /// factura rectificada, confianza, «requiere revisión» y log del reconocimiento, y la configuración del reconocimiento
    /// por empresa (ConfiguracionReconocimientoFacturasCompra). Solo crea estructura: las facturas antiguas se trasladan
    /// al formato nuevo en la migración del ERP (implantacion/migracion-erp).
    /// </summary>
    public static Migracion FacturasCompraReconocimiento { get; } = new(
        "20261105_1500_FACTURAS_COMPRA_RECONOCIMIENTO", 261105002,
        "Facturas de compra: sociedad-ejercicio, proveedor, desgloses de IVA en tabla hija, moneda, rectificada, reconocimiento y su configuración por empresa.",
        "compras/factura-compra",
        new AnadirColumna("FacturasCompra", "IdSociedadEjercicio", "LONG"),
        new AnadirColumna("FacturasCompra", "IdProveedor", "LONG"),
        new AmpliarTexto("FacturasCompra", "CuentaContableProveedor", 30),
        new AmpliarTexto("FacturasCompra", "Carpeta", 255),
        new AmpliarTexto("FacturasCompra", "NombreFichero", 255),
        new AnadirColumna("FacturasCompra", "ImporteRetencion", "CURRENCY"),
        new AnadirColumna("FacturasCompra", "Divisa", "TEXT(3)"),
        new AnadirColumna("FacturasCompra", "ImporteTotalDivisa", "CURRENCY"),
        new AnadirColumna("FacturasCompra", "TipoCambioAplicado", "DECIMAL(18,6)"),
        new AnadirColumna("FacturasCompra", "FechaTipoCambio", "DATETIME"),
        new AnadirColumna("FacturasCompra", "IdRegistroFacturaRectificada", "LONG"),
        new AnadirColumna("FacturasCompra", "NombreProveedorAeat", "TEXT(150)"),
        new AnadirColumna("FacturasCompra", "ConfianzaImportacion", "DECIMAL(5,4)"),
        new AnadirColumnaObligatoria("FacturasCompra", "RequiereRevisionImportacion", "YESNO", "False"),
        new AnadirColumna("FacturasCompra", "FuenteImportacion", "TEXT(10)"),
        new AnadirColumna("FacturasCompra", "LOGImportacion", "LONGTEXT"),
        new AnadirColumnaObligatoria("FacturasCompra", "Version", "LONG", "0"),
        new CrearIndice("FacturasCompra", "UX_FacturasCompra_IdRegistro",
            "CREATE UNIQUE INDEX UX_FacturasCompra_IdRegistro ON FacturasCompra (IdRegistro)"),
        // No es único: el ERP tiene algún PDF repetido marcado como Duplicada. El control lo hace la inserción.
        new CrearIndice("FacturasCompra", "IX_FacturasCompra_MD5", "CREATE INDEX IX_FacturasCompra_MD5 ON FacturasCompra (MD5)"),
        new CrearIndice("FacturasCompra", "IX_FacturasCompra_SociedadEjercicio",
            "CREATE INDEX IX_FacturasCompra_SociedadEjercicio ON FacturasCompra (IdSociedadEjercicio)"),
        new CrearIndice("FacturasCompra", "IX_FacturasCompra_Proveedor",
            "CREATE INDEX IX_FacturasCompra_Proveedor ON FacturasCompra (IdProveedor)"),
        new CrearTabla("DesglosesFacturaCompra",
            "CREATE TABLE DesglosesFacturaCompra (IdDesgloseFacturaCompra COUNTER CONSTRAINT PK_DesglosesFacturaCompra PRIMARY KEY, " +
            "IdRegistro LONG NOT NULL CONSTRAINT FK_DFC_FacturaCompra REFERENCES FacturasCompra (IdRegistro), " +
            "Orden SHORT NOT NULL, TipoIVA DECIMAL(8,4) NOT NULL, BaseImponible CURRENCY NOT NULL, CuotaIVA CURRENCY NOT NULL, " +
            "Confianza DECIMAL(5,4), Evidencia TEXT(255))"),
        new CrearIndice("DesglosesFacturaCompra", "UX_DFC_FacturaOrden",
            "CREATE UNIQUE INDEX UX_DFC_FacturaOrden ON DesglosesFacturaCompra (IdRegistro, Orden)"),
        new CrearTabla("ConfiguracionReconocimientoFacturasCompra",
            "CREATE TABLE ConfiguracionReconocimientoFacturasCompra (IdConfiguracion COUNTER CONSTRAINT PK_ConfiguracionReconocimientoFC PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL CONSTRAINT FK_CRFC_Sociedad REFERENCES Sociedades (IdSociedad), " +
            "Activo YESNO NOT NULL, SociedadTieneVies YESNO NOT NULL, UsarTextract YESNO NOT NULL, RegionAWS TEXT(30), " +
            "ClaveAccesoAWS TEXT(128), SecretoAWSProtegido LONGTEXT, UmbralAceptacion DECIMAL(5,4) NOT NULL, " +
            "UmbralDiscrepanciaImporte CURRENCY NOT NULL, Version LONG NOT NULL)"),
        new CrearIndice("ConfiguracionReconocimientoFacturasCompra", "UX_CRFC_Sociedad",
            "CREATE UNIQUE INDEX UX_CRFC_Sociedad ON ConfiguracionReconocimientoFacturasCompra (IdSociedad)"));

    /// <summary>
    /// Centro de coste de la factura de compra (compras/pantallas, entrega 2): IdCentroCoste apunta a CentrosCoste. La
    /// columna heredada IdSubDepartamento guarda el código del ERP y la convierte la migración del ERP, como en las líneas
    /// de las facturas de venta.
    /// </summary>
    public static Migracion FacturasCompraCentroCoste { get; } = new(
        "20261105_1830_FACTURAS_COMPRA_CENTRO_COSTE", 261105003,
        "Facturas de compra: centro de coste.",
        "compras/factura-compra",
        new AnadirColumna("FacturasCompra", "IdCentroCoste", "LONG"),
        new CrearIndice("FacturasCompra", "IX_FacturasCompra_CentroCoste",
            "CREATE INDEX IX_FacturasCompra_CentroCoste ON FacturasCompra (IdCentroCoste)"));

    /// <summary>
    /// Plantillas de reconocimiento por proveedor (compras/reconocimiento 2026-11-05 18:42): para cada empresa, carpeta del
    /// proveedor y campo (nif, numero, fecha, total), el rótulo que precede al valor, su posición y cuántas palabras ocupa.
    /// Se aprenden al guardar una factura revisada; un proveedor puede tener varias por campo, una por formato de factura.
    /// </summary>
    public static Migracion PlantillasReconocimientoCompra { get; } = new(
        "20261105_1900_PLANTILLAS_RECONOCIMIENTO_COMPRA", 261105004,
        "Facturas de compra: plantillas de reconocimiento aprendidas por proveedor.",
        "compras/reconocimiento",
        new CrearTabla("PlantillasReconocimientoCompra",
            "CREATE TABLE PlantillasReconocimientoCompra (IdPlantilla COUNTER CONSTRAINT PK_PlantillasReconocimientoCompra PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL CONSTRAINT FK_PRC_Sociedad REFERENCES Sociedades (IdSociedad), " +
            "Carpeta TEXT(255) NOT NULL, Campo TEXT(10) NOT NULL, Pagina SHORT NOT NULL, Ancla TEXT(120) NOT NULL, Posicion TEXT(10) NOT NULL, " +
            "Palabras SHORT NOT NULL, X DOUBLE NOT NULL, Y DOUBLE NOT NULL, DesplazamientoX DOUBLE NOT NULL, Aciertos LONG NOT NULL, " +
            "FechaAlta DATETIME NOT NULL, FechaUso DATETIME NOT NULL)"),
        new CrearIndice("PlantillasReconocimientoCompra", "IX_PRC_SociedadCarpeta",
            "CREATE INDEX IX_PRC_SociedadCarpeta ON PlantillasReconocimientoCompra (IdSociedad, Carpeta)"));
    /// <summary>
    /// Forma de pago de la factura de compra y la del proveedor por defecto (compras/pantallas 2026-11-06): la factura
    /// apunta a FormasPago (su subcuenta sale de FormasPagoSociedad) y la cuenta del proveedor en la empresa guarda la
    /// última que se le asignó, que se propone en sus facturas nuevas. CuentaFormaPago queda como dato heredado del ERP.
    /// </summary>
    public static Migracion FormaPagoCompras { get; } = new(
        "20261106_1310_FORMA_PAGO_COMPRAS", 261106002,
        "Facturas de compra: forma de pago y forma de pago por defecto del proveedor.",
        "compras/factura-compra",
        new AnadirColumna("FacturasCompra", "IdFormaPago", "BYTE"),
        Relacion("FacturasCompra", "IdFormaPago", "FK_FacturasCompra_FormaPago"),
        new AnadirColumna("CuentasProveedoresSociedad", "IdFormaPagoDefecto", "BYTE"),
        Relacion("CuentasProveedoresSociedad", "IdFormaPagoDefecto", "FK_CPS_FormaPagoDefecto"));

    /// <summary>Producto por defecto del proveedor (compras/pantallas 2026-11-06 13:36): el de su última factura guardada.</summary>
    public static Migracion ProductoDefectoProveedor { get; } = new(
        "20261106_1345_PRODUCTO_DEFECTO_PROVEEDOR", 261106004,
        "Tipo de producto por defecto del proveedor (1 servicios, 2 bienes).",
        "compras/factura-compra",
        new AnadirColumna("CuentasProveedoresSociedad", "TipoProductoDefecto", "BYTE"));

    /// <summary>
    /// Textos clave de compras y cuenta de gasto y centro de coste por defecto del proveedor (compras/pantallas
    /// 2026-11-06 17:02): cada empresa guarda textos que, si aparecen en el contenido o en la ruta del PDF, asignan una
    /// cuenta de gasto (por su identidad contable, que vale en todos los ejercicios), un centro de coste o los dos. Si no
    /// coincide ninguno, se usan los del proveedor, que se aprenden al guardar su factura. La migración del ERP trae
    /// PalabrasClaveTipoGasto y PalabrasClaveSubDepartamento.
    /// </summary>
    public static Migracion TextosClaveCompra { get; } = new(
        "20261106_2000_TEXTOS_CLAVE_COMPRA", 261106006,
        "Textos clave de compras por empresa y cuenta de gasto y centro de coste por defecto del proveedor.",
        "compras/factura-compra",
        new CrearTabla("TextosClaveCompra",
            "CREATE TABLE TextosClaveCompra (IdTextoClave COUNTER CONSTRAINT PK_TextosClaveCompra PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL CONSTRAINT FK_TCC_Sociedad REFERENCES Sociedades (IdSociedad), " +
            "Texto TEXT(100) NOT NULL, " +
            "IdIdentidadContable LONG CONSTRAINT FK_TCC_Identidad REFERENCES IdentidadesContables (IdIdentidadContable), " +
            "IdCentroCoste LONG CONSTRAINT FK_TCC_CentroCoste REFERENCES CentrosCoste (IdCentroCoste))"),
        new CrearIndice("TextosClaveCompra", "UX_TCC_SociedadTexto",
            "CREATE UNIQUE INDEX UX_TCC_SociedadTexto ON TextosClaveCompra (IdSociedad, Texto)"),
        new AnadirColumna("CuentasProveedoresSociedad", "IdIdentidadGastoDefecto", "LONG"),
        new AnadirColumna("CuentasProveedoresSociedad", "IdCentroCosteDefecto", "LONG"));

    /// <summary>
    /// Exportación de compras a la contabilidad (compras/factura-compra/contabilizacion, entrega 3): en la factura, el
    /// asiento vigente, el que anula su contra-asiento y el número de lote; en el ejercicio, el tipo de IVA general, la
    /// cuenta de IVA de importación y las de diferencias de redondeo. Solo estructura, sin datos.
    /// </summary>
    public static Migracion ExportacionCompras { get; } = new(
        "20261107_0100_EXPORTACION_COMPRAS", 261107001,
        "Exportación de facturas de compra: asiento y lote de la factura; tipo de IVA general y cuentas de importación y redondeo del ejercicio.",
        "compras/factura-compra",
        new AnadirColumna("FacturasCompra", "IdAsientoContable", "LONG"),
        new AnadirColumna("FacturasCompra", "IdAsientoAnulado", "LONG"),
        new AnadirColumna("FacturasCompra", "GeneracionExportacion", "LONG"),
        new AnadirColumna("SociedadesEjercicios", "TipoIVAGeneral", "SINGLE"),
        new AnadirColumna("SociedadesEjercicios", "CuentaIVAImportacion", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaRedondeoGastos", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaRedondeoIngresos", "TEXT(10)"));

    /// <summary>
    /// Cambios del 7 de noviembre (propietario 2026-11-07 11:59): cuentas de IVA repercutido de ventas por tipo (las
    /// CuentaTipoIVA quedan para el soportado de compras), origen del documento de compra (carpeta o email), concepto
    /// leído de la factura y su versión abreviada, y NIF del proveedor en las plantillas de reconocimiento (pasan a ir por
    /// proveedor, no por carpeta). Solo estructura, sin datos.
    /// </summary>
    public static Migracion ComprasVentasNoviembre { get; } = new(
        "20261107_1300_COMPRAS_VENTAS_NOVIEMBRE", 261107002,
        "IVA repercutido de ventas por tipo, origen y concepto de las facturas de compra y plantillas de reconocimiento por NIF.",
        "compras/factura-compra",
        new AnadirColumna("SociedadesEjercicios", "CuentaIVARepercutido0", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaIVARepercutido1", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaIVARepercutido2", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaIVARepercutido3", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaIVARepercutido4", "TEXT(10)"),
        new AnadirColumna("FacturasCompra", "OrigenDocumento", "TEXT(10)"),
        new AnadirColumna("FacturasCompra", "ConceptoFactura", "TEXT(255)"),
        new AnadirColumna("FacturasCompra", "ConceptoAbreviado", "TEXT(60)"),
        new AnadirColumna("PlantillasReconocimientoCompra", "NIF", "TEXT(20)"),
        new CrearIndice("PlantillasReconocimientoCompra", "IX_PRC_SociedadNif",
            "CREATE INDEX IX_PRC_SociedadNif ON PlantillasReconocimientoCompra (IdSociedad, NIF)"));

    /// <summary>
    /// Concepto abreviado por defecto del proveedor (propietario 2026-11-07 19:21): el que se escribe a mano en una factura
    /// sin concepto leído; gana al abreviado del concepto leído en las facturas siguientes. Solo estructura, sin datos.
    /// </summary>
    public static Migracion ConceptoAbreviadoProveedor { get; } = new(
        "20261107_1925_CONCEPTO_ABREVIADO_PROVEEDOR", 261107003,
        "Concepto abreviado por defecto del proveedor.",
        "compras/factura-compra",
        new AnadirColumna("CuentasProveedoresSociedad", "ConceptoAbreviadoDefecto", "TEXT(60)"));

    /// <summary>
    /// Bien de inversión en el libro de IVA soportado (propietario 2026-11-07 19:55): la compra con cuenta de gasto del grupo 2
    /// (inmovilizado) va en las casillas de bienes de inversión del 303 y se regulariza. Solo estructura, sin datos.
    /// </summary>
    public static Migracion BienInversionIvaSoportado { get; } = new(
        "20261107_2000_BIEN_INVERSION_IVA_SOPORTADO", 261107004,
        "Marca de bien de inversión en el libro de IVA soportado.",
        "contabilidad/procesos",
        new AnadirColumna("IVASoportado", "BienInversion", "YESNO"));

    /// <summary>
    /// Marca VIES del proveedor (propietario 2026-11-07 20:25): «VIES», «NO VIES» o vacía (sin verificar; se consulta al abrir
    /// una factura suya), y cuándo se comprobó. Solo estructura, sin datos.
    /// </summary>
    /// <summary>
    /// Carpeta de facturas de compra de cada ejercicio (compras/factura-compra 2026-11-11 17:33): relativa a la carpeta de
    /// documentos de la empresa (Sociedades.RutaDocumentos), por defecto «&lt;año&gt;\Proveedores», que es donde compras busca los PDF
    /// nuevos y contra la que resuelve las rutas guardadas sin unidad. Se rellena así en los ejercicios que ya existen.
    /// </summary>
    public static Migracion CarpetaFacturasCompra { get; } = new(
        "20261111_1740_CARPETA_FACTURAS_COMPRA", 261111014,
        "Carpeta de facturas de compra de cada ejercicio, relativa a la carpeta de documentos de la empresa.",
        "compras/factura-compra",
        new AnadirColumna("SociedadesEjercicios", "CarpetaFacturasCompra", "TEXT(255)"),
        new PasoDatos("Rellenar la carpeta de facturas de compra de los ejercicios con «<año>\\Proveedores»",
            "UPDATE SociedadesEjercicios SET CarpetaFacturasCompra = Ejercicio & '\\Proveedores' WHERE CarpetaFacturasCompra IS NULL AND Ejercicio IS NOT NULL",
            // Hecho si algún ejercicio la tiene (o no hay ninguno): los ejercicios que se crean después pueden dejarla vacía, que
            // vale «<año>\Proveedores», y no por eso la migración está a medias.
            async (s, e) => e.ExisteColumna("SociedadesEjercicios", "CarpetaFacturasCompra") && (
                System.Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM SociedadesEjercicios WHERE CarpetaFacturasCompra IS NOT NULL"), System.Globalization.CultureInfo.InvariantCulture) > 0 ||
                System.Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM SociedadesEjercicios WHERE Ejercicio IS NOT NULL"), System.Globalization.CultureInfo.InvariantCulture) == 0),
            (s, _) => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CarpetaFacturasCompra = Ejercicio & '\\Proveedores' WHERE CarpetaFacturasCompra IS NULL AND Ejercicio IS NOT NULL")));

    public static Migracion ViesProveedor { get; } = new(
        "20261107_2030_VIES_PROVEEDOR", 261107005,
        "Marca VIES del proveedor y fecha de la comprobación.",
        "terceros/roles",
        new AnadirColumna("Proveedores", "EstadoVies", "TEXT(10)"),
        new AnadirColumna("Proveedores", "FechaVies", "DATETIME"));

    /// <summary>
    /// Facturas recurrentes pendientes (compras/facturas-recurrentes-pendientes 2026-11-23 18:55): la periodicidad de las facturas del proveedor
    /// fijada en su ficha (Proveedores.PeriodicidadFacturas; nula, automática; vale para todas las sociedades) y los periodos que el operador
    /// descarta con «No llegará» (FacturasRecurrentesDescartadas), uno por sociedad, proveedor y mes esperado. Solo estructura, sin datos. Sin relación
    /// con Sociedades: esa tabla ya tiene el máximo de índices de Access.
    /// </summary>
    public static Migracion FacturasRecurrentes { get; } = new(
        "20261123_1900_FACTURAS_RECURRENTES", 261123190,
        "Periodicidad de las facturas del proveedor y periodos descartados de las facturas recurrentes pendientes.",
        "compras/facturas-recurrentes-pendientes",
        new AnadirColumna("Proveedores", "PeriodicidadFacturas", "BYTE"),
        new CrearTabla("FacturasRecurrentesDescartadas",
            "CREATE TABLE FacturasRecurrentesDescartadas (IdFacturaRecurrenteDescartada COUNTER CONSTRAINT PK_FacturasRecurrentesDescartadas PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, " +
            "IdProveedor LONG NOT NULL CONSTRAINT FK_FRD_Proveedor REFERENCES Proveedores (IdProveedor), " +
            "Periodo DATETIME NOT NULL, FechaHora DATETIME NOT NULL, Operador TEXT(100))"),
        new CrearIndice("FacturasRecurrentesDescartadas", "UX_FacturasRecurrentesDescartadas_Periodo",
            "CREATE UNIQUE INDEX UX_FacturasRecurrentesDescartadas_Periodo ON FacturasRecurrentesDescartadas (IdSociedad, IdProveedor, Periodo)"))
    {
        Descripciones =
        [
            new("Proveedores", "PeriodicidadFacturas", "Periodicidad de sus facturas para Compras › Facturas recurrentes pendientes: nula, automática (se deduce de sus facturas); 0, no se controla; 1 mensual; 2 bimestral; 3 trimestral. Igual en todas las sociedades."),
            new("FacturasRecurrentesDescartadas", null, "Periodos de facturas recurrentes de un proveedor que el operador ha descartado con «No llegará» (compras/facturas-recurrentes-pendientes); «Volver a esperarla» borra la fila."),
            new("FacturasRecurrentesDescartadas", "IdFacturaRecurrenteDescartada", "Identificador del descarte."),
            new("FacturasRecurrentesDescartadas", "IdSociedad", "Sociedad de trabajo en la que se descartó."),
            new("FacturasRecurrentesDescartadas", "IdProveedor", "Proveedor cuya factura no llegará."),
            new("FacturasRecurrentesDescartadas", "Periodo", "Primer día del mes en que se esperaba la factura."),
            new("FacturasRecurrentesDescartadas", "FechaHora", "Fecha y hora en que se descartó."),
            new("FacturasRecurrentesDescartadas", "Operador", "Operador que la descartó."),
        ],
    };

    /// <summary>
    /// Facturas pendientes desde el banco (compras/facturas-pendientes-desde-banco 2026-12-04 20:30): reglas aprendidas de emisores cuyos cargos no
    /// necesitan factura (EmisoresSinFacturaN43, por sociedad, con patrón NIF del acreedor SEPA o texto) y marcas por línea N43
    /// (MarcasFacturaLineaN43: «no necesita» o «sí espera» factura, una por línea). Solo estructura, sin datos. Sin relación con Sociedades
    /// (máximo de índices de Access); la marca, con LineasExtractoBancario. Ninguna guarda una subcuenta.
    /// </summary>
    public static Migracion FacturasPendientesBanco { get; } = new(
        "20261204_2200_FACTURAS_PENDIENTES_BANCO", 261204220,
        "Reglas de emisores sin factura y marcas por línea N43 de Facturas pendientes desde el banco.",
        "compras/facturas-pendientes-desde-banco",
        new CrearTabla("EmisoresSinFacturaN43",
            "CREATE TABLE EmisoresSinFacturaN43 (IdEmisorSinFacturaN43 COUNTER CONSTRAINT PK_EmisoresSinFacturaN43 PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, TipoPatron TEXT(5) NOT NULL, Patron TEXT(100) NOT NULL, Motivo TEXT(40) NOT NULL, " +
            "FechaHora DATETIME NOT NULL, Operador TEXT(100))"),
        new CrearIndice("EmisoresSinFacturaN43", "UX_EmisoresSinFacturaN43_Patron",
            "CREATE UNIQUE INDEX UX_EmisoresSinFacturaN43_Patron ON EmisoresSinFacturaN43 (IdSociedad, TipoPatron, Patron)"),
        new CrearTabla("MarcasFacturaLineaN43",
            "CREATE TABLE MarcasFacturaLineaN43 (IdMarcaFacturaLineaN43 COUNTER CONSTRAINT PK_MarcasFacturaLineaN43 PRIMARY KEY, " +
            "LineaN43 LONG NOT NULL CONSTRAINT FK_MarcasFacturaLineaN43_Linea REFERENCES LineasExtractoBancario (IdLineaExtractoBancario), " +
            "NecesitaFactura YESNO NOT NULL, Motivo TEXT(40), FechaHora DATETIME NOT NULL, Operador TEXT(100))"),
        new CrearIndice("MarcasFacturaLineaN43", "UX_MarcasFacturaLineaN43_Linea",
            "CREATE UNIQUE INDEX UX_MarcasFacturaLineaN43_Linea ON MarcasFacturaLineaN43 (LineaN43)"))
    {
        Descripciones =
        [
            new("EmisoresSinFacturaN43", null, "Reglas aprendidas de Compras › Facturas pendientes desde el banco: los cargos de ese emisor no necesitan factura de compra; «Reglas aprendidas…» las enseña y las quita."),
            new("EmisoresSinFacturaN43", "IdEmisorSinFacturaN43", "Identificador de la regla."),
            new("EmisoresSinFacturaN43", "IdSociedad", "Sociedad de trabajo de la regla."),
            new("EmisoresSinFacturaN43", "TipoPatron", "NIF (el del identificador de acreedor SEPA o un NIF del texto del banco) o TEXTO (un texto del emisor dentro del concepto, sin acentos ni mayúsculas)."),
            new("EmisoresSinFacturaN43", "Patron", "El NIF o el texto que reconoce al emisor."),
            new("EmisoresSinFacturaN43", "Motivo", "Por qué no necesita factura: Impuesto o tasa, Seguridad Social, Nómina, Préstamo, Comisión bancaria, Traspaso entre cuentas u Otro."),
            new("EmisoresSinFacturaN43", "FechaHora", "Fecha y hora en que se guardó la regla."),
            new("EmisoresSinFacturaN43", "Operador", "Operador que guardó la regla."),
            new("MarcasFacturaLineaN43", null, "Marcas a mano de una línea N43 en Compras › Facturas pendientes desde el banco; mandan sobre las reglas aprendidas y la clasificación por puntos."),
            new("MarcasFacturaLineaN43", "IdMarcaFacturaLineaN43", "Identificador de la marca."),
            new("MarcasFacturaLineaN43", "LineaN43", "Línea N43 (cargo) marcada."),
            new("MarcasFacturaLineaN43", "NecesitaFactura", "No: «No necesita factura» para esta línea. Sí: espera factura aunque una regla aprendida diga lo contrario («Volver a esperar factura»)."),
            new("MarcasFacturaLineaN43", "Motivo", "Por qué no necesita factura (vacío si sí la espera)."),
            new("MarcasFacturaLineaN43", "FechaHora", "Fecha y hora de la marca."),
            new("MarcasFacturaLineaN43", "Operador", "Operador que la marcó."),
        ],
    };

    private static PasoPersonalizado Relacion(string tabla, string columna, string nombre)
    {
        var sql = $"ALTER TABLE {tabla} ADD CONSTRAINT {nombre} FOREIGN KEY ({columna}) REFERENCES FormasPago (Id)";
        return new PasoPersonalizado($"Relacionar {tabla}.{columna} con FormasPago", sql,
            (_, e) => Task.FromResult(MigracionesOrganizacion.TieneRelacion(e, tabla, nombre)),
            (s, _) => s.EjecutarAsync(sql));
    }

    /// <summary>
    /// Proveedor o acreedor confirmado (compras/pantallas 2026-12-06): Proveedores.ClaseConfirmada dice que el operador ya eligió si el
    /// proveedor va a la 400 o a la 410 (al darlo de alta desde compras, al responder la pregunta de la primera exportación o a mano en la
    /// tarjeta del proveedor), para no volver a preguntarlo. Vale para todas las sociedades. Los proveedores con alguna factura ya exportada
    /// quedan confirmados: con ellos la pregunta ya no salía. No guarda ninguna subcuenta.
    /// </summary>
    public static Migracion ClaseProveedorConfirmada { get; } = new(
        "20261206_1100_CLASE_PROVEEDOR_CONFIRMADA", 261206110,
        "Marca de proveedor o acreedor confirmado, para no repetir la pregunta al exportar.",
        "compras/pantallas",
        new AnadirColumna("Proveedores", "ClaseConfirmada", "YESNO"),
        new PasoDatos("Confirmar los proveedores que ya tienen facturas exportadas",
            "UPDATE Proveedores SET ClaseConfirmada = True WHERE IdProveedor IN (SELECT IdProveedor FROM FacturasCompra WHERE Exportada = True AND IdProveedor IS NOT NULL)",
            async (s, e) => e.ExisteColumna("Proveedores", "ClaseConfirmada") &&
                System.Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Proveedores WHERE ClaseConfirmada = False AND IdProveedor IN (SELECT IdProveedor FROM FacturasCompra WHERE Exportada = True AND IdProveedor IS NOT NULL)"), System.Globalization.CultureInfo.InvariantCulture) == 0,
            (s, _) => s.EjecutarAsync("UPDATE Proveedores SET ClaseConfirmada = True WHERE ClaseConfirmada = False AND IdProveedor IN (SELECT IdProveedor FROM FacturasCompra WHERE Exportada = True AND IdProveedor IS NOT NULL)")))
    {
        Descripciones =
        [
            new("Proveedores", "ClaseConfirmada", "Sí si el operador ya ha dicho si es proveedor (cuenta 400) o acreedor (410): Compras deja de preguntarlo al exportar su primera factura. Igual en todas las sociedades."),
        ],
    };
    /// <summary>
    /// Facturas en el correo (integraciones/eudora-quickmail 2026-12-07 13:34): la conexión por sociedad con el MCP de Eudora QuickMail
    /// (Integraciones › «Eudora QuickMail»), los PDF del correo que el operador ha descartado y los remitentes que no se vuelven a proponer.
    /// Solo añade tablas: no toca facturas ni contabilidad.
    /// </summary>
    public static Migracion FacturasEnElCorreo { get; } = new(
        "20261207_1340_FACTURAS_EN_EL_CORREO", 261207134,
        "Facturas en el correo: conexión con Eudora QuickMail por sociedad, PDF del correo descartados y remitentes excluidos.",
        "integraciones/eudora-quickmail",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ConexionesAws o ConexionesPayPal).
        new CrearTabla("ConexionesQuickMail",
            "CREATE TABLE ConexionesQuickMail (IdSociedad TEXT(3) NOT NULL CONSTRAINT PK_ConexionesQuickMail PRIMARY KEY, " +
            "Direccion TEXT(255), TokenProtegido LONGTEXT, CuentasRevisadas LONGTEXT, CuentasConocidas LONGTEXT, TamanoMaximoMiB LONG, " +
            "FechaModificacion DATETIME, OperadorModificacion TEXT(100))"),
        new CrearTabla("PdfCorreoDescartados",
            "CREATE TABLE PdfCorreoDescartados (IdPdfCorreoDescartado COUNTER CONSTRAINT PK_PdfCorreoDescartados PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, Md5 TEXT(32) NOT NULL, NombrePdf TEXT(255), Remitente TEXT(255), Asunto TEXT(255), FechaCorreo DATETIME, " +
            "Motivo TEXT(255) NOT NULL, FechaHora DATETIME NOT NULL, Operador TEXT(100) NOT NULL)"),
        new CrearIndice("PdfCorreoDescartados", "UX_PdfCorreoDescartados_Md5",
            "CREATE UNIQUE INDEX UX_PdfCorreoDescartados_Md5 ON PdfCorreoDescartados (IdSociedad, Md5)"),
        new CrearTabla("RemitentesCorreoExcluidos",
            "CREATE TABLE RemitentesCorreoExcluidos (IdRemitenteCorreoExcluido COUNTER CONSTRAINT PK_RemitentesCorreoExcluidos PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, Remitente TEXT(255) NOT NULL, Motivo TEXT(255), FechaHora DATETIME NOT NULL, Operador TEXT(100) NOT NULL)"),
        new CrearIndice("RemitentesCorreoExcluidos", "UX_RemitentesCorreoExcluidos_Remitente",
            "CREATE UNIQUE INDEX UX_RemitentesCorreoExcluidos_Remitente ON RemitentesCorreoExcluidos (IdSociedad, Remitente)"))
    {
        Descripciones =
        [
            new("ConexionesQuickMail", null, "Conexión de una sociedad con el MCP de solo lectura de Eudora QuickMail (Parámetros › Integraciones › «Eudora QuickMail», integraciones/eudora-quickmail): de dónde lee «Facturas en el correo»."),
            new("ConexionesQuickMail", "IdSociedad", "Sociedad."),
            new("ConexionesQuickMail", "Direccion", "Dirección local del servidor MCP de QuickMail (termina en /mcp); por defecto http://127.0.0.1:48937/mcp."),
            new("ConexionesQuickMail", "TokenProtegido", "Token de lectura MCP de QuickMail, cifrado; no se vuelve a mostrar."),
            new("ConexionesQuickMail", "CuentasRevisadas", "Cuentas de QuickMail en las que se buscan facturas: lista JSON de sus identificadores."),
            new("ConexionesQuickMail", "CuentasConocidas", "Cuentas que dio QuickMail en la última prueba de la conexión (identificador, correo y nombre, en JSON), para elegir las que se revisan."),
            new("ConexionesQuickMail", "TamanoMaximoMiB", "Tamaño máximo, en MiB, de los PDF que se comparan; los mayores se dejan fuera. Vacío: 5."),
            new("ConexionesQuickMail", "FechaModificacion", "Cuándo se guardó la conexión por última vez, en hora de Madrid."),
            new("ConexionesQuickMail", "OperadorModificacion", "Operador que la guardó."),
            new("PdfCorreoDescartados", null, "PDF recibidos por correo que el operador ha descartado en «Facturas en el correo» (no son factura, son personales…): no se vuelven a proponer. «Volver a mostrar» borra la fila."),
            new("PdfCorreoDescartados", "IdPdfCorreoDescartado", "Identificador."),
            new("PdfCorreoDescartados", "IdSociedad", "Sociedad."),
            new("PdfCorreoDescartados", "Md5", "Huella MD5 del PDF, en minúsculas, como FacturasCompra.MD5: el mismo PDF en otro correo también queda descartado."),
            new("PdfCorreoDescartados", "NombrePdf", "Nombre del adjunto cuando se descartó."),
            new("PdfCorreoDescartados", "Remitente", "Dirección del remitente del correo."),
            new("PdfCorreoDescartados", "Asunto", "Asunto del correo."),
            new("PdfCorreoDescartados", "FechaCorreo", "Fecha del correo, en hora de Madrid."),
            new("PdfCorreoDescartados", "Motivo", "Por qué se descartó (No es una factura, Es personal… o el texto escrito con «Otro motivo»)."),
            new("PdfCorreoDescartados", "FechaHora", "Cuándo se descartó, en hora de Madrid."),
            new("PdfCorreoDescartados", "Operador", "Operador que lo descartó."),
            new("RemitentesCorreoExcluidos", null, "Remitentes cuyos PDF no se proponen en «Facturas en el correo» (casilla «No proponer más PDF de este remitente» al descartar); se quitan en Integraciones › «Eudora QuickMail»."),
            new("RemitentesCorreoExcluidos", "IdRemitenteCorreoExcluido", "Identificador."),
            new("RemitentesCorreoExcluidos", "IdSociedad", "Sociedad."),
            new("RemitentesCorreoExcluidos", "Remitente", "Dirección de correo del remitente, en minúsculas."),
            new("RemitentesCorreoExcluidos", "Motivo", "Motivo del descarte con que se excluyó."),
            new("RemitentesCorreoExcluidos", "FechaHora", "Cuándo se excluyó, en hora de Madrid."),
            new("RemitentesCorreoExcluidos", "Operador", "Operador que lo excluyó."),
        ],
    };

    // Antes de la migración que los usa: los inicializadores estáticos corren en orden y ella los lee al construirse.
    /// <summary>Tipos de activo que el alta desde una compra necesita (activos/alta-desde-compra): código, nombre y prefijos de su plantilla.</summary>
    public static IReadOnlyList<(string Codigo, string Nombre, string Activo, string Amortizacion, string Gasto)> TiposActivoCompra { get; } =
    [
        ("MOBILIARIO", "Mobiliario", "2160", "2816", "6816"),
        ("INFORMATICA", "Equipos para procesos de información", "2170", "2817", "6817"),
    ];

    /// <summary>Relleno de FacturasCompra.TipoFactura con la tabla inversa, en orden (cada uno solo toca las que siguen sin tipo).</summary>
    private static readonly string[] RellenoTipoFactura =
    [
        "UPDATE FacturasCompra SET TipoFactura = 5 WHERE TipoFactura IS NULL AND TipoOperacion = 1 AND TipoProducto = 1",
        "UPDATE FacturasCompra SET TipoFactura = 4 WHERE TipoFactura IS NULL AND TipoOperacion = 1",
        "UPDATE FacturasCompra SET TipoFactura = 7 WHERE TipoFactura IS NULL AND TipoOperacion = 2 AND TipoProducto = 1",
        "UPDATE FacturasCompra SET TipoFactura = 8 WHERE TipoFactura IS NULL AND TipoOperacion = 2",
        "UPDATE FacturasCompra SET TipoFactura = 3 WHERE TipoFactura IS NULL AND InversionSujetoPasivo = True",
        "UPDATE FacturasCompra SET TipoFactura = 1 WHERE TipoFactura IS NULL",
    ];

    /// <summary>
    /// Tipos de factura de compra y alta de activos desde una compra (compras/factura-compra/tipo-de-operacion y activos/alta-desde-compra, desglose
    /// aprobado el 2026-12-09 12:49):
    /// <list type="bullet">
    /// <item>FacturasCompra.TipoFactura (1-9), rellenado en las existentes con la tabla inversa (nacional con ISP → 3, nacional → 1, intracomunitaria
    /// de servicios → 5, si no → 4, importación de servicios → 7, si no → 8), sin tocar sus asientos ni su libro de IVA;</item>
    /// <item>FacturasCompra.IvaCobradoPorError, LlevaNuestroNif, los importes del despacho de aduanas (NumeroDua, BaseImportacion, CuotaImportacion,
    /// Aranceles y CuentaAranceles), EsActivo e IdActivo con su relación a Activos;</item>
    /// <item>SociedadesEjercicios.CuentaIVACobradoPorError y Sociedades.ImporteMinimoActivar (300 €; Sociedades está en el máximo de índices: solo la columna);</item>
    /// <item>los tipos de activo Mobiliario (216, 10 años) y Equipos para procesos de información (217, 4 años) con su plantilla, si no existen.</item>
    /// </list>
    /// </summary>
    public static Migracion TiposFacturaCompra { get; } = new(
        "20261209_1400_TIPOS_FACTURA_COMPRA", 261209140,
        "Tipos de factura de compra (rellenado en las existentes), IVA cobrado por error, ticket con nuestro NIF, despacho de aduanas, alta de activos desde la compra y tipos de activo Mobiliario y Equipos para procesos de información.",
        "compras/factura-compra/tipo-de-operacion",
        new AnadirColumna("FacturasCompra", "TipoFactura", "BYTE"),
        new PasoDatos("Rellenar el tipo de factura de las facturas de compra existentes por su operación, producto e ISP",
            "UPDATE FacturasCompra SET TipoFactura = 3 | 1 | 5 | 4 | 7 | 8 WHERE TipoFactura IS NULL AND <operación, producto e ISP>",
            async (s, e) => e.ExisteColumna("FacturasCompra", "TipoFactura")
                && Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM FacturasCompra WHERE TipoFactura IS NULL"), System.Globalization.CultureInfo.InvariantCulture) == 0,
            async (s, _) =>
            {
                foreach (var sql in RellenoTipoFactura) await s.EjecutarAsync(sql);
            }),
        new AnadirColumnaObligatoria("FacturasCompra", "IvaCobradoPorError", "YESNO", "False"),
        new AnadirColumnaObligatoria("FacturasCompra", "LlevaNuestroNif", "YESNO", "True"),
        new AnadirColumna("FacturasCompra", "NumeroDua", "TEXT(40)"),
        new AnadirColumna("FacturasCompra", "BaseImportacion", "CURRENCY"),
        new AnadirColumna("FacturasCompra", "CuotaImportacion", "CURRENCY"),
        new AnadirColumna("FacturasCompra", "Aranceles", "CURRENCY"),
        new AnadirColumna("FacturasCompra", "CuentaAranceles", "TEXT(10)"),
        new AnadirColumnaObligatoria("FacturasCompra", "EsActivo", "YESNO", "False"),
        new AnadirColumna("FacturasCompra", "IdActivo", "LONG"),
        new PasoPersonalizado("Relacionar FacturasCompra (FK_FacturasCompra_Activo)",
            "ALTER TABLE FacturasCompra ADD CONSTRAINT FK_FacturasCompra_Activo FOREIGN KEY (IdActivo) REFERENCES Activos (IdActivo)",
            (_, e) => Task.FromResult(MigracionesOrganizacion.TieneRelacion(e, "FacturasCompra", "FK_FacturasCompra_Activo")),
            (s, _) => s.EjecutarAsync("ALTER TABLE FacturasCompra ADD CONSTRAINT FK_FacturasCompra_Activo FOREIGN KEY (IdActivo) REFERENCES Activos (IdActivo)")),
        new AnadirColumna("SociedadesEjercicios", "CuentaIVACobradoPorError", "TEXT(10)"),
        new AnadirColumnaObligatoria("Sociedades", "ImporteMinimoActivar", "CURRENCY", "300"),
        new PasoDatos("Dar de alta los tipos de activo Mobiliario y Equipos para procesos de información con su plantilla de subcuentas",
            "INSERT INTO TiposActivo, TiposSubcuentaActivo y PlantillasSubcuentasActivo si faltan: " +
            string.Join("; ", TiposActivoCompra.Select(t => $"{t.Codigo}={t.Nombre} ({t.Activo}/{t.Amortizacion}/{t.Gasto})")),
            async (s, _) =>
            {
                foreach (var t in TiposActivoCompra)
                {
                    var id = await s.EscalarAsync("SELECT IdTipoActivo FROM TiposActivo WHERE Codigo = ?", t.Codigo);
                    if (id is null or DBNull) return false;
                    if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM PlantillasSubcuentasActivo WHERE IdTipoActivo = ?", id),
                            System.Globalization.CultureInfo.InvariantCulture) == 0) return false;
                }
                return true;
            },
            async (s, _) =>
            {
                foreach (var t in TiposActivoCompra)
                {
                    var id = await s.EscalarAsync("SELECT IdTipoActivo FROM TiposActivo WHERE Codigo = ?", t.Codigo);
                    if (id is null or DBNull)
                    {
                        await s.EjecutarAsync("INSERT INTO TiposActivo (Codigo, Nombre, Categoria, EsAmortizablePredeterminado, EstaActivo) VALUES (?, ?, ?, True, True)",
                            t.Codigo, t.Nombre, "MATERIAL");
                        id = await s.UltimoIdAsync();
                    }
                    if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM PlantillasSubcuentasActivo WHERE IdTipoActivo = ?", id),
                            System.Globalization.CultureInfo.InvariantCulture) > 0) continue;
                    short orden = 1;
                    foreach (var (nombre, descripcion, rol, prefijo) in new[]
                    {
                        ("VALOR ACTIVO [TOKEN]", "Valor de compra del activo", "ACTIVO", t.Activo),
                        ("AMORTIZ. ACUM. [TOKEN]", "Amortización acumulada del activo", "AMORTIZACION_ACUMULADA", t.Amortizacion),
                        ("GASTOS POR AMORTIZACIÓN [TOKEN]", "Gasto anual por la amortización del activo", "GASTO_AMORTIZACION", t.Gasto),
                    })
                    {
                        var tipoSub = await s.EscalarAsync("SELECT IdTipoSubcuentaActivo FROM TiposSubcuentaActivo WHERE Nombre = ?", nombre);
                        if (tipoSub is null or DBNull)
                        {
                            await s.EjecutarAsync("INSERT INTO TiposSubcuentaActivo (Nombre, Descripcion, Rol, EstaActivo) VALUES (?, ?, ?, True)", nombre, descripcion, rol);
                            tipoSub = await s.UltimoIdAsync();
                        }
                        await s.EjecutarAsync("INSERT INTO PlantillasSubcuentasActivo (IdTipoActivo, IdTipoSubcuentaActivo, Prefijo, Orden, EstaActiva) VALUES (?, ?, ?, ?, True)",
                            id, tipoSub, prefijo, orden++);
                    }
                }
            }))
    {
        Descripciones =
        [
            new("FacturasCompra", "TipoFactura", "Tipo de factura de compra que elige el operador (compras/factura-compra/tipo-de-operacion): 1 Nacional, 2 Ticket, 3 Nacional con ISP, 4 Intracomunitaria de bienes, 5 Intracomunitaria de servicios, 6 Con IVA de otro país, 7 Servicios de fuera de la UE, 8 Importación de bienes, 9 Despacho de aduanas. TipoOperacion, TipoProducto e InversionSujetoPasivo se calculan de él al guardar."),
            new("FacturasCompra", "IvaCobradoPorError", "Intracomunitaria (tipos 4 y 5) en la que el proveedor ha cobrado IVA español por error: la cuota va a la cuenta de IVA cobrado por error del ejercicio y el IVA se autoliquida igual."),
            new("FacturasCompra", "LlevaNuestroNif", "Ticket (tipo 2) con el NIF de la sociedad: deduce el IVA como una nacional. Sin él, todo va al gasto y no entra en el libro de IVA. En los demás tipos, siempre Sí."),
            new("FacturasCompra", "NumeroDua", "Despacho de aduanas (tipo 9): número del DUA, el documento del registro de importación del libro de IVA."),
            new("FacturasCompra", "BaseImportacion", "Despacho de aduanas: base del IVA de importación del DUA (valor en aduana más aranceles), en euros."),
            new("FacturasCompra", "CuotaImportacion", "Despacho de aduanas: IVA de importación del DUA, que paga el agente y factura; va a la cuenta de IVA de importación del ejercicio."),
            new("FacturasCompra", "Aranceles", "Despacho de aduanas: aranceles, sin IVA, que van a la cuenta de los aranceles."),
            new("FacturasCompra", "CuentaAranceles", "Despacho de aduanas: cuenta de compras de los aranceles (6020000 por defecto)."),
            new("FacturasCompra", "EsActivo", "La compra es un activo (activos/alta-desde-compra): su cuenta es la subcuenta con rol ACTIVO del activo que crea el asistente. Marcada sin activo, la cuenta está pendiente y no se puede exportar."),
            new("FacturasCompra", "IdActivo", "Activo dado de alta desde la factura con el asistente de «¿Es activo?» (o el activo al que mejora)."),
            new("SociedadesEjercicios", "CuentaIVACobradoPorError", "Cuenta del IVA español cobrado por error por un proveedor intracomunitario (Debe, no deducible); «Auto» propone la 6290900."),
            new("Sociedades", "ImporteMinimoActivar", "Importe mínimo para activar: una compra con cuenta del grupo 2 y base mayor sale marcada como activo (300 € por defecto)."),
        ],
    };

    /// <summary>
    /// Apuntes del proveedor de las compras contabilizadas por ProContaVF (lotes «compras/factura-compra»/«COMPRA») sin centro de coste cuyo
    /// asiento tiene un solo centro en sus demás apuntes (el del gasto): «IdApunte → IdCentroCoste» que les toca.
    /// </summary>
    internal static async Task<IReadOnlyList<(int IdApunte, int IdCentroCoste)>> ProveedoresSinCentroAsync(ISesionDatos s)
    {
        var apuntes = await s.ConsultarAsync(
            "SELECT p.IdApunte, p.IdAsiento, p.IdProveedor, p.IdCentroCoste FROM Apuntes AS p INNER JOIN Asientos AS a ON p.IdAsiento = a.IdAsiento " +
            "WHERE a.EsAutomatico = True AND a.MotorPropietario = 'compras/factura-compra' AND a.CodigoProceso = 'COMPRA'",
            f => (Id: f.Entero("IdApunte"), Asiento: f.Entero("IdAsiento"), Proveedor: f.EnteroNulo("IdProveedor"), Centro: f.EnteroNulo("IdCentroCoste")));
        var r = new List<(int, int)>();
        foreach (var asiento in apuntes.GroupBy(x => x.Asiento))
        {
            var centros = asiento.Where(x => x.Centro is not null).Select(x => x.Centro!.Value).Distinct().ToList();
            if (centros.Count != 1) continue;
            r.AddRange(asiento.Where(x => x.Proveedor is not null && x.Centro is null).Select(x => (x.Id, centros[0])));
        }
        return r;
    }

    /// <summary>
    /// Centro de coste en el apunte del proveedor de las compras (compras/factura-compra/contabilizacion 2026-12-12, propietario: «Grabarlo en el
    /// apunte del proveedor»): las compras contabilizadas por ProContaVF llevaban el centro solo en el gasto, y el Mayor del proveedor salía sin
    /// centro. Pone en el apunte del proveedor el centro del gasto de su mismo asiento, si el asiento tiene uno solo y el apunte no tiene ninguno;
    /// también en trimestres cerrados, porque el centro de este apunte no tiene efectos fiscales. No toca los asientos del ERP ni de ContaSol.
    /// Solo datos.
    /// </summary>
    public static Migracion CentroApunteProveedor { get; } = new(
        "20261212_1500_CENTRO_APUNTE_PROVEEDOR", 261212150,
        "Centro de coste en el apunte del proveedor de las compras contabilizadas por ProContaVF (el mismo que su gasto).",
        "compras/factura-compra/contabilizacion",
        new PasoDatos("Poner en el apunte del proveedor de las compras contabilizadas el centro de coste del gasto de su asiento",
            "UPDATE Apuntes SET IdCentroCoste = <centro único del asiento> WHERE IdProveedor IS NOT NULL AND IdCentroCoste IS NULL AND asiento de compras/factura-compra/COMPRA",
            async (s, _) => (await ProveedoresSinCentroAsync(s)).Count == 0,
            async (s, _) =>
            {
                foreach (var (apunte, centro) in await ProveedoresSinCentroAsync(s))
                    await s.EjecutarAsync("UPDATE Apuntes SET IdCentroCoste = ? WHERE IdApunte = ? AND IdCentroCoste IS NULL", centro, apunte);
            }));

    /// <summary>
    /// Posible duplicada revisada como correcta (compras/factura-compra 2026-12-16, propietario: «Es correcta. Suprimir aviso» y que ya no aparezca
    /// en S10): dos facturas marcadas así dejan de avisar entre ellas. Nace a No en todas.
    /// </summary>
    public static Migracion DuplicadaRevisada { get; } = new(
        "20261216_1900_DUPLICADA_REVISADA", 261216191,
        "Marca de factura de compra revisada como correcta frente a sus posibles duplicadas.",
        "compras/factura-compra",
        new AnadirColumna("FacturasCompra", "DuplicadaRevisada", "YESNO"))
    {
        Descripciones =
        [
            new("FacturasCompra", "DuplicadaRevisada", "El operador la revisó con sus posibles duplicadas y es correcta («Es correcta. Suprimir aviso»): dos facturas con esta marca ya no se avisan como duplicadas entre ellas, ni en la lista ni en el aviso S10 de Inicio. Una factura nueva que se les parezca vuelve a avisar."),
        ],
    };

    /// <summary>
    /// Facturas de compra migradas del ERP sin carpeta ni nombre de fichero (compras/factura-compra 2026-12-16, propietario: la 20261022 de GAMANIX
    /// no enseña la carpeta en la lista y otras del mismo proveedor sí): «IdRegistro → carpeta y nombre» sacados de Archivo, la ruta del PDF
    /// relativa a la carpeta de compras del ejercicio. Las de ruta completa no se tocan.
    /// </summary>
    internal static async Task<IReadOnlyList<(int IdRegistro, string? Carpeta, string? Nombre)>> CarpetasErpPendientesAsync(ISesionDatos s)
    {
        var filas = await s.ConsultarAsync(
            "SELECT IdRegistro, Archivo, Carpeta, NombreFichero FROM FacturasCompra WHERE Archivo Is Not Null AND (Carpeta Is Null OR Carpeta = '' OR NombreFichero Is Null OR NombreFichero = '')",
            f => (Id: f.Entero("IdRegistro"), Archivo: f.Texto("Archivo"), Carpeta: f.Texto("Carpeta"), Nombre: f.Texto("NombreFichero")));
        var r = new List<(int, string?, string?)>();
        foreach (var f in filas)
        {
            if (CarpetaYNombre(f.Archivo) is not var (carpeta, nombre)) continue;
            var nuevaCarpeta = string.IsNullOrWhiteSpace(f.Carpeta) && carpeta.Length > 0 ? carpeta : null;
            var nuevoNombre = string.IsNullOrWhiteSpace(f.Nombre) ? nombre : null;
            if (nuevaCarpeta is not null || nuevoNombre is not null) r.Add((f.Id, nuevaCarpeta, nuevoNombre));
        }
        return r;
    }

    /// <summary>Carpeta y nombre de una ruta relativa («Gamanix\Factura 1.pdf» → «Gamanix», «Factura 1.pdf»); null si es completa (con unidad o de red).</summary>
    internal static (string Carpeta, string Nombre)? CarpetaYNombre(string? relativa)
    {
        if (string.IsNullOrWhiteSpace(relativa)) return null;
        var r = relativa.Trim().Replace('/', '\\');
        if (r.Contains(':', System.StringComparison.Ordinal) || r.StartsWith('\\')) return null;
        // La carpeta es la del proveedor, el primer nivel, como FacturaCompra.CarpetaDe al registrar (AiguesBCN\Avda301\x.pdf → AiguesBCN).
        var primera = r.IndexOf('\\');
        return primera < 0 ? ("", r) : (r[..primera], r[(r.LastIndexOf('\\') + 1)..]);
    }

    /// <summary>
    /// Carpeta y nombre del PDF de las facturas de compra migradas del ERP (compras/factura-compra 2026-12-16): el ERP guardaba la carpeta dentro de
    /// la ruta del PDF (Archivo, relativa a la carpeta de compras del ejercicio) y la migración dejaba Carpeta y NombreFichero vacíos, así que la
    /// lista de Facturas recibidas no los enseñaba. Los rellena como al registrar un PDF en Compras; solo donde están vacíos. Solo datos.
    /// </summary>
    public static Migracion CarpetaFacturasErp { get; } = new(
        "20261216_2000_CARPETA_FACTURAS_ERP", 261216200,
        "Carpeta y nombre del PDF de las facturas de compra migradas del ERP, sacados de su ruta relativa.",
        "compras/factura-compra",
        new PasoDatos("Rellenar Carpeta y NombreFichero de las facturas de compra desde la ruta relativa de su PDF",
            "UPDATE FacturasCompra SET Carpeta = <carpeta de Archivo>, NombreFichero = <nombre de Archivo> WHERE están vacíos y Archivo es relativa",
            async (s, _) => (await CarpetasErpPendientesAsync(s)).Count == 0,
            async (s, _) =>
            {
                foreach (var (id, carpeta, nombre) in await CarpetasErpPendientesAsync(s))
                {
                    if (carpeta is not null) await s.EjecutarAsync("UPDATE FacturasCompra SET Carpeta = ? WHERE IdRegistro = ?", carpeta, id);
                    if (nombre is not null) await s.EjecutarAsync("UPDATE FacturasCompra SET NombreFichero = ? WHERE IdRegistro = ?", nombre, id);
                }
            }));

    /// <summary>
    /// Textos clave de compras por proveedor (compras/pantallas 2026-12-22, propietario: «el texto clave debería ser por proveedor, no global»;
    /// «Proveedor obligatorio»; «Se pueden eliminar todos los textos clave actuales»; «Concepto Abreviado también puede asignarse por texto
    /// clave»). Borra los textos que había (no tenían proveedor), añade el proveedor obligatorio y el concepto abreviado y cambia el índice
    /// único a empresa, proveedor y texto.
    /// </summary>
    public static Migracion TextosClaveProveedor { get; } = new(
        "20261222_1010_TEXTOS_CLAVE_PROVEEDOR", 261222101,
        "Textos clave de compras por proveedor (obligatorio) y con concepto abreviado; se borran los textos clave que había.",
        "compras/pantallas",
        new PasoDatos(
            "Borrar los textos clave de compras sin proveedor",
            "DELETE FROM TextosClaveCompra",
            (_, e) => Task.FromResult(e.ExisteColumna("TextosClaveCompra", "IdProveedor")),
            (s, _) => s.EjecutarAsync("DELETE FROM TextosClaveCompra")),
        new PasoPersonalizado(
            "Quitar el índice único UX_TCC_SociedadTexto (empresa y texto)",
            "DROP INDEX UX_TCC_SociedadTexto ON TextosClaveCompra",
            (_, e) => Task.FromResult(!e.ExisteIndice("TextosClaveCompra", "UX_TCC_SociedadTexto")),
            (s, _) => s.EjecutarAsync("DROP INDEX UX_TCC_SociedadTexto ON TextosClaveCompra")),
        new AnadirColumna("TextosClaveCompra", "IdProveedor", "LONG NOT NULL"),
        new PasoPersonalizado(
            "Relacionar TextosClaveCompra (FK_TCC_Proveedor)",
            "ALTER TABLE TextosClaveCompra ADD CONSTRAINT FK_TCC_Proveedor FOREIGN KEY (IdProveedor) REFERENCES Proveedores (IdProveedor)",
            (_, e) => Task.FromResult(MigracionesOrganizacion.TieneRelacion(e, "TextosClaveCompra", "FK_TCC_Proveedor")),
            (s, _) => s.EjecutarAsync("ALTER TABLE TextosClaveCompra ADD CONSTRAINT FK_TCC_Proveedor FOREIGN KEY (IdProveedor) REFERENCES Proveedores (IdProveedor)")),
        new AnadirColumna("TextosClaveCompra", "ConceptoAbreviado", "TEXT(60)"),
        new CrearIndice("TextosClaveCompra", "UX_TCC_SociedadProveedorTexto",
            "CREATE UNIQUE INDEX UX_TCC_SociedadProveedorTexto ON TextosClaveCompra (IdSociedad, IdProveedor, Texto)"))
    {
        // El índice por empresa y texto de 20261106_2000_TEXTOS_CLAVE_COMPRA se sustituye por el de empresa, proveedor y texto.
        Retira = [("20261106_2000_TEXTOS_CLAVE_COMPRA", "Crear el índice UX_TCC_SociedadTexto de TextosClaveCompra")],
        Descripciones =
        [
            new("TextosClaveCompra", "IdProveedor", "Proveedor del texto clave: solo se busca en las facturas de compra de este proveedor."),
            new("TextosClaveCompra", "ConceptoAbreviado", "Concepto abreviado que el texto clave asigna a la factura (va en la descripción de los apuntes); vacío, no asigna abreviado. Gana al abreviado por defecto del proveedor."),
        ],
    };
}
