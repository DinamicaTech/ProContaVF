using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Amplía una columna de texto si es más corta que la longitud indicada (no la estrecha nunca).</summary>
public sealed class AmpliarTexto(string tabla, string columna, int longitud) : PasoMigracion
{
    public override string Descripcion => $"Ampliar {tabla}.{columna} a {longitud} caracteres";
    public override string Firma => $"ALTER TABLE [{tabla}] ALTER COLUMN [{columna}] TEXT({longitud})";
    public override Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema) =>
        Task.FromResult(esquema.Tabla(tabla)?.Columna(columna) is { Longitud: int l } && l >= longitud);
    public override Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto) => sesion.EjecutarAsync(Firma);
}

/// <summary>Migraciones pedidas por los nodos de facturación, terceros/roles y seguridad/permisos para la facturación de venta.</summary>
public static class MigracionesFacturacion
{
    /// <summary>
    /// Conceptos por sociedad (facturacion/conceptos 2026-10-31 16:54): Conceptos.IdSociedad (la sociedad de su
    /// ejercicio) y Conceptos.IdIdentidadContable (la identidad de su cuenta de venta en ese ejercicio, que da la
    /// continuidad entre ejercicios aunque cambie el código). IdSociedadEjercicio se conserva como el ejercicio en
    /// que se creó el concepto y CuentaContable (7 caracteres) queda como dato heredado: el programa ya no la usa.
    /// Se conservan los IdConcepto, así que las líneas antiguas siguen apuntando bien.
    /// </summary>
    public static Migracion ConceptosSociedad { get; } = new(
        "20261101_1630_CONCEPTOS_SOCIEDAD", 261101004,
        "Conceptos por sociedad con la cuenta de venta como identidad contable.",
        "facturacion/conceptos",
        new AnadirColumna("Conceptos", "IdSociedad", "TEXT(3)"),
        new AnadirColumna("Conceptos", "IdIdentidadContable", "LONG"),
        new PasoPersonalizado(
            "Poner a cada concepto la sociedad de su ejercicio",
            "UPDATE Conceptos INNER JOIN SociedadesEjercicios ON Conceptos.IdSociedadEjercicio = SociedadesEjercicios.IdSociedadEjercicio SET Conceptos.IdSociedad = SociedadesEjercicios.IdSociedad WHERE Conceptos.IdSociedad IS NULL",
            async (s, _) => Convert.ToInt32(await s.EscalarAsync(
                "SELECT COUNT(*) FROM Conceptos AS c INNER JOIN SociedadesEjercicios AS se ON c.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE c.IdSociedad IS NULL AND se.IdSociedad IS NOT NULL")) == 0,
            (s, _) => s.EjecutarAsync(
                "UPDATE Conceptos INNER JOIN SociedadesEjercicios ON Conceptos.IdSociedadEjercicio = SociedadesEjercicios.IdSociedadEjercicio SET Conceptos.IdSociedad = SociedadesEjercicios.IdSociedad WHERE Conceptos.IdSociedad IS NULL")),
        new PasoPersonalizado(
            "Poner a cada concepto la identidad contable de su cuenta de venta",
            "UPDATE Conceptos SET IdIdentidadContable = (identidad de la cuenta CuentaContable en su ejercicio) WHERE IdIdentidadContable IS NULL",
            async (s, _) => (await PendientesIdentidadAsync(s)).Count == 0,
            async (s, _) =>
            {
                foreach (var (idConcepto, identidad) in await PendientesIdentidadAsync(s))
                    await s.EjecutarAsync("UPDATE Conceptos SET IdIdentidadContable = ? WHERE IdConcepto = ?", identidad, idConcepto);
            }),
        new CrearIndice("Conceptos", "IX_Conceptos_Sociedad", "CREATE INDEX IX_Conceptos_Sociedad ON Conceptos (IdSociedad)"));

    /// <summary>Conceptos sin identidad cuya cuenta existe en su ejercicio, con la identidad que les corresponde.</summary>
    private static Task<IReadOnlyList<(int IdConcepto, int Identidad)>> PendientesIdentidadAsync(ISesionDatos s) =>
        s.ConsultarAsync(
            "SELECT c.IdConcepto, cc.IdIdentidadContable FROM Conceptos AS c INNER JOIN CuentasContables AS cc " +
            "ON (c.IdSociedadEjercicio = cc.IdSociedadEjercicio AND c.CuentaContable = cc.Codigo) WHERE c.IdIdentidadContable IS NULL",
            f => (f.Entero("IdConcepto"), f.Entero("IdIdentidadContable")));

    /// <summary>Conceptos con el mismo nombre en una misma sociedad (venían de ejercicios distintos), para decidir si se unen.</summary>
    public static Task<IReadOnlyList<(string IdSociedad, string Nombre, int Veces)>> ConceptosRepetidosAsync(ISesionDatos s) =>
        s.ConsultarAsync(
            "SELECT IdSociedad, Nombre, COUNT(*) AS Veces FROM Conceptos GROUP BY IdSociedad, Nombre HAVING COUNT(*) > 1 ORDER BY IdSociedad, Nombre",
            f => (f.Texto("IdSociedad") ?? "", f.Texto("Nombre") ?? "", f.Entero("Veces")));

    /// <summary>
    /// Factura de venta (facturacion/factura-venta): instantánea del domicilio fiscal y el email del cliente al validar
    /// (definición de la referencia 0.24, con el email a 254 como Terceros.Email), marca de validación con el paso
    /// provisional «sin VeriFactu» y la cuenta de las líneas a 30 caracteres, como los códigos de cuenta.
    /// </summary>
    public static Migracion FacturasInstantanea { get; } = new(
        "20261101_1631_FACTURAS_INSTANTANEA", 261101005,
        "Domicilio y email del cliente congelados en Facturas, marca «sin VeriFactu», versión de fila y cuenta de las líneas a 30 caracteres.",
        "facturacion/factura-venta",
        new AnadirColumna("Facturas", "DireccionCliente", "TEXT(255)"),
        new AnadirColumna("Facturas", "CodigoPostalCliente", "TEXT(20)"),
        new AnadirColumna("Facturas", "PoblacionCliente", "TEXT(100)"),
        new AnadirColumna("Facturas", "ProvinciaCliente", "TEXT(100)"),
        new AnadirColumna("Facturas", "EmailCliente", "TEXT(254)"),
        new AnadirColumnaObligatoria("Facturas", "SinVeriFactu", "YESNO", "False"),
        new AnadirColumnaObligatoria("Facturas", "Version", "LONG", "0"),
        new AmpliarTexto("LineasFactura", "CuentaContable", 30));

    /// <summary>
    /// Cuenta de retención del cliente por sociedad (terceros/roles 2026-11-01 16:18): CuentasClientesSociedad pasa a
    /// tener una clase (CLIENTE o RETENCION), como las cuentas del proveedor; las filas existentes son CLIENTE y el
    /// índice único pasa a ser por cliente, sociedad y clase.
    /// </summary>
    public static Migracion CuentaRetencionCliente { get; } = new(
        "20261101_1632_CUENTA_RETENCION_CLIENTE", 261101006,
        "Clase de cuenta (CLIENTE o RETENCION) en CuentasClientesSociedad para la cuenta de retención del cliente.",
        "terceros/roles",
        new AnadirColumnaObligatoria("CuentasClientesSociedad", "Clase", "TEXT(10)", "'CLIENTE'"),
        new PasoPersonalizado(
            "Quitar el índice único UX_CCS_ClienteSociedad (cliente y sociedad)",
            "DROP INDEX UX_CCS_ClienteSociedad ON CuentasClientesSociedad",
            (_, e) => Task.FromResult(!e.ExisteIndice("CuentasClientesSociedad", "UX_CCS_ClienteSociedad")),
            (s, _) => s.EjecutarAsync("DROP INDEX UX_CCS_ClienteSociedad ON CuentasClientesSociedad")),
        new CrearIndice("CuentasClientesSociedad", "UX_CCS_ClienteSociedadClase",
            "CREATE UNIQUE INDEX UX_CCS_ClienteSociedadClase ON CuentasClientesSociedad (IdCliente, IdSociedad, Clase)"))
    {
        // El índice por cliente y sociedad de 20261101_1000_CUENTAS_ROLES_SOCIEDAD se sustituye por este.
        Retira = [("20261101_1000_CUENTAS_ROLES_SOCIEDAD", "Crear el índice UX_CCS_ClienteSociedad de CuentasClientesSociedad")],
    };

    /// <summary>
    /// Permisos de acciones por grupo (seguridad/permisos, regla común): una acción sin filas la puede hacer cualquier
    /// operador; con alguna fila, solo los grupos que la tienen. Primeras acciones: las de facturas y el mantenimiento.
    /// </summary>
    public static Migracion PermisosAcciones { get; } = new(
        "20261101_1633_PERMISOS_ACCIONES", 261101007,
        "Tabla PermisosAccionesGrupo (acción y grupo) para autorizar acciones en los servicios.",
        "seguridad/permisos",
        new CrearTabla("PermisosAccionesGrupo",
            "CREATE TABLE PermisosAccionesGrupo (IdPermisoAccion COUNTER CONSTRAINT PK_PermisosAccionesGrupo PRIMARY KEY, " +
            "CodigoAccion TEXT(60) NOT NULL, " +
            "IdGrupoOperadores LONG NOT NULL CONSTRAINT FK_PermisosAcciones_Grupo REFERENCES GruposOperadores (IdGrupoOperadores))"),
        new CrearIndice("PermisosAccionesGrupo", "UX_PermisosAcciones_AccionGrupo",
            "CREATE UNIQUE INDEX UX_PermisosAcciones_AccionGrupo ON PermisosAccionesGrupo (CodigoAccion, IdGrupoOperadores)"));

    /// <summary>Motivo de la rectificación en la rectificativa (facturacion/factura-venta 2026-11-02).</summary>
    public static Migracion MotivoRectificacion { get; } = new(
        "20261102_1300_MOTIVO_RECTIFICACION", 261102001,
        "Motivo de la rectificación en Facturas (obligatorio en las rectificativas nuevas).",
        "facturacion/factura-venta",
        new AnadirColumna("Facturas", "MotivoRectificacion", "TEXT(255)"));

    /// <summary>
    /// Facturación programada (facturacion/programadas 2026-11-04): periodo de la primera factura (avanza en cada
    /// generada), número de repeticiones como final alternativo a FechaFin, facturas ya generadas, qué se genera
    /// (BORRADOR o VALIDAR), versión de fila, más cadencias (BIMESTRAL, CUATRIMESTRAL) y la cuenta de las líneas a 30
    /// caracteres, como en LineasFactura. Solo añade y amplía columnas: no cambia los datos que ya hay.
    /// </summary>
    public static Migracion FacturasProgramadas { get; } = new(
        "20261104_1820_FACTURAS_PROGRAMADAS", 261104001,
        "Programación de las facturas programadas: periodo, repeticiones, facturas generadas, qué se genera, versión y más cadencias.",
        "facturacion/programadas",
        new AnadirColumna("FacturasProgramadas", "PeriodoDesde", "DATETIME"),
        new AnadirColumna("FacturasProgramadas", "PeriodoHasta", "DATETIME"),
        new AnadirColumna("FacturasProgramadas", "NumeroRepeticiones", "LONG"),
        new AnadirColumnaObligatoria("FacturasProgramadas", "FacturasGeneradas", "LONG", "0"),
        new AnadirColumnaObligatoria("FacturasProgramadas", "AlGenerar", "TEXT(10)", "'BORRADOR'"),
        new AnadirColumnaObligatoria("FacturasProgramadas", "Version", "LONG", "0"),
        new PasoPersonalizado(
            "Rehacer FacturasProgramadas.Periodicidad a 15 caracteres sin la regla que solo admitía cinco cadencias",
            "FacturasProgramadas.Periodicidad TEXT(15) NOT NULL DEFAULT 'MENSUAL' (copia los valores por PeriodicidadAnterior)",
            (_, e) => Task.FromResult(e.Tabla("FacturasProgramadas")?.Columna("Periodicidad") is { Longitud: >= 15 } && !e.ExisteColumna("FacturasProgramadas", "PeriodicidadAnterior")),
            RehacerPeriodicidadAsync),
        new AmpliarTexto("LineasFacturasProgramadas", "CuentaContable", 30));

    /// <summary>
    /// La columna heredada tiene una regla de validación de Access que solo admite MENSUAL, TRIMESTRAL, SEMESTRAL, ANUAL y
    /// PUNTUAL, y el SQL de Access no puede quitarla: se rehace la columna (los valores se conservan tal cual) para
    /// admitir también BIMESTRAL y CUATRIMESTRAL. Se puede repetir si se interrumpe: los valores esperan en
    /// PeriodicidadAnterior hasta el final.
    /// </summary>
    private static async Task RehacerPeriodicidadAsync(ISesionDatos s, ContextoMigracion _)
    {
        const string tabla = "FacturasProgramadas";
        var esquema = s.LeerEsquema();
        if (!esquema.ExisteColumna(tabla, "PeriodicidadAnterior"))
        {
            await s.EjecutarAsync($"ALTER TABLE [{tabla}] ADD COLUMN [PeriodicidadAnterior] TEXT(15)");
            await s.EjecutarAsync($"UPDATE [{tabla}] SET [PeriodicidadAnterior] = [Periodicidad]");
        }
        if (s.LeerEsquema().ExisteColumna(tabla, "Periodicidad"))
            await s.EjecutarAsync($"ALTER TABLE [{tabla}] DROP COLUMN [Periodicidad]");
        await s.EjecutarAsync($"ALTER TABLE [{tabla}] ADD COLUMN [Periodicidad] TEXT(15) DEFAULT 'MENSUAL'");
        await s.EjecutarAsync($"UPDATE [{tabla}] SET [Periodicidad] = IIf([PeriodicidadAnterior] Is Null, 'MENSUAL', [PeriodicidadAnterior])");
        await s.EjecutarAsync($"ALTER TABLE [{tabla}] ALTER COLUMN [Periodicidad] TEXT(15) NOT NULL DEFAULT 'MENSUAL'");
        await s.EjecutarAsync($"ALTER TABLE [{tabla}] DROP COLUMN [PeriodicidadAnterior]");
    }

    /// <summary>
    /// Facturar sin VeriFactu y PDF (facturacion/verifactu, facturacion/factura-venta 2026-11-05): parámetro general
    /// Configuracion.VeriFactuActivo, por defecto no; domicilio fiscal y carpeta de documentos de cada empresa, y domicilio
    /// del emisor congelado en la factura al validar. Solo añade columnas.
    /// </summary>
    public static Migracion FacturasSinVeriFactu { get; } = new(
        "20261105_1100_FACTURAS_SIN_VERIFACTU", 261105001,
        "Parámetro para activar VeriFactu, domicilio fiscal y carpeta de documentos de la empresa, y domicilio del emisor en la factura.",
        "facturacion/verifactu",
        new AnadirColumna("Configuracion", "VeriFactuActivo", "YESNO NOT NULL DEFAULT No"),
        new AnadirColumna("Sociedades", "DireccionFiscal", "TEXT(255)"),
        new AnadirColumna("Sociedades", "CodigoPostalFiscal", "TEXT(20)"),
        new AnadirColumna("Sociedades", "PoblacionFiscal", "TEXT(100)"),
        new AnadirColumna("Sociedades", "ProvinciaFiscal", "TEXT(100)"),
        new AnadirColumna("Sociedades", "RutaDocumentos", "TEXT(255)"),
        new AnadirColumna("Facturas", "DireccionEmisor", "TEXT(255)"),
        new AnadirColumna("Facturas", "CodigoPostalEmisor", "TEXT(20)"),
        new AnadirColumna("Facturas", "PoblacionEmisor", "TEXT(100)"),
        new AnadirColumna("Facturas", "ProvinciaEmisor", "TEXT(100)"));

    /// <summary>
    /// Deshacer la exportación contable de las ventas (facturacion/factura-venta/contabilizacion 2026-11-08): en la factura,
    /// el asiento que anula su contra-asiento y el número de lote, como en compras. Solo añade columnas.
    /// </summary>
    public static Migracion ExportacionVentas { get; } = new(
        "20261108_1200_EXPORTACION_VENTAS", 261108002,
        "Deshacer la exportación contable de las facturas de venta: asiento anulado y número de lote de la factura.",
        "facturacion/factura-venta",
        new AnadirColumna("Facturas", "IdAsientoAnulado", "LONG"),
        new AnadirColumna("Facturas", "GeneracionExportacion", "LONG"));

    /// <summary>
    /// Libro de IVA repercutido de las ventas (facturacion/factura-venta/contabilizacion 2026-11-11): cada registro enlaza
    /// con su factura, también los del ERP, que no tienen asiento de ProContaVF. Solo añade la columna y su índice.
    /// </summary>
    public static Migracion LibroIvaRepercutido { get; } = new(
        "20261111_1300_LIBRO_IVA_REPERCUTIDO", 261111002,
        "Enlace de cada registro del libro de IVA repercutido con su factura de venta.",
        "facturacion/factura-venta",
        new AnadirColumna("IVARepercutido", "IdFactura", "LONG"),
        new CrearIndice("IVARepercutido", "IX_IVAR_Factura", "CREATE INDEX IX_IVAR_Factura ON IVARepercutido (IdFactura)"));

    /// <summary>
    /// Datos de pago y de presentación de la factura (facturacion/factura-venta 2026-11-13 12:13): el logo y el teléfono de la
    /// empresa, la cuenta bancaria en la que se cobra cada forma de pago en cada empresa (la que sale en las transferencias) y el
    /// IBAN de cada cliente (el que sale enmascarado en los recibos domiciliados). Solo añade columnas.
    /// </summary>
    public static Migracion DatosPagoFactura { get; } = new(
        "20261113_2345_DATOS_PAGO_FACTURA", 261113030,
        "Logo y teléfono de la empresa, cuenta bancaria de cada forma de pago en cada empresa e IBAN del cliente, para la factura.",
        "facturacion/factura-venta",
        new AnadirColumna("Sociedades", "Telefono", "TEXT(30)"),
        new AnadirColumna("Sociedades", "Logo", "TEXT(255)"),
        new AnadirColumna("FormasPagoSociedad", "IdCuentaBancaria", "LONG"),
        new AnadirColumna("Clientes", "IBAN", "TEXT(34)"))
    {
        Descripciones =
        [
            new("Sociedades", "Telefono", "Teléfono de la empresa; sale en sus facturas junto al domicilio del emisor."),
            new("Sociedades", "Logo", "Fichero JPG o PNG del logo que sale en las facturas; si la ruta es relativa, dentro de RutaDocumentos. Vacío: sale el nombre de la empresa."),
            new("FormasPagoSociedad", "IdCuentaBancaria", "Cuenta bancaria de la empresa (CuentasBancarias) en la que se cobra esta forma de pago; su IBAN sale en las facturas, por ejemplo en las transferencias."),
            new("Clientes", "IBAN", "IBAN del cliente, sin espacios, para los recibos domiciliados; en la factura sale enmascarado (solo los cuatro últimos dígitos)."),
        ],
    };

    /// <summary>
    /// Descripción abreviada (facturacion/descripcion-abreviada 2026-11-16): texto corto de la factura de venta y de la programada
    /// (que lo pasa, con su periodo, a la factura que genera) para el concepto de los apuntes de banco de la conciliación N43.
    /// Es un dato interno: no sale en el PDF ni en VeriFactu. Solo añade columnas.
    /// </summary>
    public static Migracion DescripcionAbreviada { get; } = new(
        "20261116_1600_DESCRIPCION_ABREVIADA", 261116016,
        "Descripción abreviada de las facturas de venta y de las programadas, para el concepto de los apuntes de banco.",
        "facturacion/descripcion-abreviada",
        new AnadirColumna("Facturas", "DescripcionAbreviada", "TEXT(120)"),
        new AnadirColumna("FacturasProgramadas", "DescripcionAbreviada", "TEXT(120)"))
    {
        Descripciones =
        [
            new("Facturas", "DescripcionAbreviada", "Descripción corta de la factura («Período: 01/11/2026 - 30/11/2026») que la conciliación N43 añade al concepto de los apuntes de banco. No sale en el PDF."),
            new("FacturasProgramadas", "DescripcionAbreviada", "Descripción corta que pasa a cada factura generada; admite %FECHAINICIO% y %FECHAFIN%, que se sustituyen por su periodo."),
        ],
    };

    /// <summary>
    /// Remesas SEPA (facturacion/remesas-sepa 2026-12-12): mandatos de los clientes en cada empresa, sufijo del identificador de
    /// acreedor de la empresa, remesas emitidas (fichero pain.008.001.08) y sus recibos, con lo que pasa con cada uno (cobrado o devuelto).
    /// Las tablas cuelgan de Sociedades y Facturas sin relación: las dos están en el máximo de índices y relaciones de Access.
    /// </summary>
    public static Migracion RemesasSepa { get; } = new(
        "20261212_0930_REMESAS_SEPA", 261212093,
        "Remesas SEPA: mandatos de los clientes por empresa, sufijo del acreedor, remesas emitidas y sus recibos.",
        "facturacion/remesas-sepa",
        new AnadirColumna("Sociedades", "SufijoAcreedorSepa", "TEXT(3)"),
        new CrearTabla("MandatosSEPA",
            "CREATE TABLE MandatosSEPA (IdMandatoSEPA COUNTER CONSTRAINT PK_MandatosSEPA PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "IdCliente LONG NOT NULL CONSTRAINT FK_MandatosSEPA_Cliente REFERENCES Clientes (IdCliente), Referencia TEXT(35) NOT NULL, FechaFirma DATETIME, " +
            "OrigenFechaFirma TEXT(10), Iban TEXT(34) NOT NULL, Tipo TEXT(4) NOT NULL, Estado TEXT(10) NOT NULL, FechaUltimoCargo DATETIME, " +
            "FechaAlta DATETIME NOT NULL, OperadorAlta TEXT(30), FechaModificacion DATETIME, OperadorModificacion TEXT(30))"),
        new CrearIndice("MandatosSEPA", "UX_MandatosSEPA_Referencia", "CREATE UNIQUE INDEX UX_MandatosSEPA_Referencia ON MandatosSEPA (IdSociedad, Referencia)"),
        new CrearIndice("MandatosSEPA", "IX_MandatosSEPA_Cliente", "CREATE INDEX IX_MandatosSEPA_Cliente ON MandatosSEPA (IdSociedad, IdCliente)"),
        new CrearTabla("RemesasSEPA",
            "CREATE TABLE RemesasSEPA (IdRemesaSEPA COUNTER CONSTRAINT PK_RemesasSEPA PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, Numero TEXT(20) NOT NULL, " +
            "Estado TEXT(10) NOT NULL, FechaCargo DATETIME NOT NULL, IdCuentaBancaria LONG NOT NULL, NumeroRecibos LONG NOT NULL, Importe CURRENCY NOT NULL, " +
            "IdMensaje TEXT(35), Fichero TEXT(255), FechaGeneracion DATETIME, FechaEnvio DATETIME, LineaN43 LONG, " +
            "FechaAlta DATETIME NOT NULL, OperadorAlta TEXT(30), FechaModificacion DATETIME, OperadorModificacion TEXT(30))"),
        new CrearIndice("RemesasSEPA", "UX_RemesasSEPA_Numero", "CREATE UNIQUE INDEX UX_RemesasSEPA_Numero ON RemesasSEPA (IdSociedad, Numero)"),
        new CrearIndice("RemesasSEPA", "IX_RemesasSEPA_LineaN43", "CREATE INDEX IX_RemesasSEPA_LineaN43 ON RemesasSEPA (LineaN43)"),
        new CrearTabla("RecibosSEPA",
            "CREATE TABLE RecibosSEPA (IdReciboSEPA COUNTER CONSTRAINT PK_RecibosSEPA PRIMARY KEY, " +
            "IdRemesaSEPA LONG NOT NULL CONSTRAINT FK_RecibosSEPA_Remesa REFERENCES RemesasSEPA (IdRemesaSEPA) ON DELETE CASCADE, IdFactura LONG NOT NULL, " +
            "Intento SHORT NOT NULL, Importe CURRENCY NOT NULL, IdMandatoSEPA LONG CONSTRAINT FK_RecibosSEPA_Mandato REFERENCES MandatosSEPA (IdMandatoSEPA), " +
            "ReferenciaMandato TEXT(35) NOT NULL, FechaFirmaMandato DATETIME NOT NULL, Iban TEXT(34) NOT NULL, IbanAnterior TEXT(34), " +
            "IdentificadorRecibo TEXT(35) NOT NULL, Estado TEXT(10) NOT NULL, LineaN43 LONG, FechaDevolucion DATETIME, MotivoDevolucion TEXT(4), " +
            "OrigenDevolucion TEXT(10), Decision TEXT(10), LineaN43Devolucion LONG)"),
        new CrearIndice("RecibosSEPA", "IX_RecibosSEPA_Remesa", "CREATE INDEX IX_RecibosSEPA_Remesa ON RecibosSEPA (IdRemesaSEPA)"),
        new CrearIndice("RecibosSEPA", "IX_RecibosSEPA_Factura", "CREATE INDEX IX_RecibosSEPA_Factura ON RecibosSEPA (IdFactura)"),
        new CrearIndice("RecibosSEPA", "UX_RecibosSEPA_Identificador", "CREATE UNIQUE INDEX UX_RecibosSEPA_Identificador ON RecibosSEPA (IdentificadorRecibo)"),
        new CrearTabla("FacturasMarcadasCobradas",
            "CREATE TABLE FacturasMarcadasCobradas (IdFactura LONG CONSTRAINT PK_FacturasMarcadasCobradas PRIMARY KEY, FechaMarca DATETIME NOT NULL, Operador TEXT(30))"))
    {
        Descripciones =
        [
            new("Sociedades", "SufijoAcreedorSepa", "Sufijo comercial (3 caracteres) del identificador de acreedor SEPA de la empresa: ES + control + sufijo + NIF. Vacío = 000."),

            new("MandatosSEPA", null, "Mandatos SEPA Core (orden de domiciliación firmada) de cada cliente en cada empresa: la referencia y la fecha de firma que lleva cada recibo de las remesas."),
            new("MandatosSEPA", "IdMandatoSEPA", "Identificador del mandato."),
            new("MandatosSEPA", "IdSociedad", "Empresa acreedora del mandato."),
            new("MandatosSEPA", "IdCliente", "Cliente que firma el mandato (deudor)."),
            new("MandatosSEPA", "Referencia", "Referencia única del mandato para esta empresa (hasta 35 caracteres): la que ya tiene el banco, normalmente la subcuenta 430 del cliente."),
            new("MandatosSEPA", "FechaFirma", "Fecha en que el cliente firmó el mandato. Vacía mientras no se sabe: el mandato no se puede usar en una remesa."),
            new("MandatosSEPA", "OrigenFechaFirma", "De dónde sale la fecha de firma: FIRMADO (mandato firmado), CONTRATO (firma del contrato), FACTURA (primera factura SEPA) o MANUAL."),
            new("MandatosSEPA", "Iban", "Cuenta del cliente en la que se cargan los recibos de este mandato, sin espacios."),
            new("MandatosSEPA", "Tipo", "RCUR (pago periódico) u OOFF (pago único)."),
            new("MandatosSEPA", "Estado", "ACTIVO o BAJA (cancelado por el cliente o sustituido por otro)."),
            new("MandatosSEPA", "FechaUltimoCargo", "Fecha de cargo de la última remesa en que se usó. Un mandato sin cargos en 36 meses caduca."),
            new("MandatosSEPA", "FechaAlta", "Fecha y hora en que se dio de alta en ProContaVF."),
            new("MandatosSEPA", "OperadorAlta", "Operador que lo dio de alta."),
            new("MandatosSEPA", "FechaModificacion", "Fecha y hora del último cambio."),
            new("MandatosSEPA", "OperadorModificacion", "Operador del último cambio."),

            new("RemesasSEPA", null, "Remesas de recibos domiciliados SEPA Core emitidas desde ProContaVF (fichero pain.008.001.08 que se sube a la banca electrónica)."),
            new("RemesasSEPA", "IdRemesaSEPA", "Identificador de la remesa."),
            new("RemesasSEPA", "IdSociedad", "Empresa acreedora."),
            new("RemesasSEPA", "Numero", "Número de la remesa en la empresa (REM-2026-014), que también va en el fichero."),
            new("RemesasSEPA", "Estado", "BORRADOR (se está preparando), GENERADA (fichero creado), ENVIADA (subida al banco) o CARGADA (su línea N43 se ha explotado)."),
            new("RemesasSEPA", "FechaCargo", "Día en que el banco carga los recibos a los clientes (una sola fecha por remesa)."),
            new("RemesasSEPA", "IdCuentaBancaria", "Cuenta bancaria de la empresa en la que se cobran los recibos (CuentasBancarias)."),
            new("RemesasSEPA", "NumeroRecibos", "Número de recibos de la remesa."),
            new("RemesasSEPA", "Importe", "Suma de los importes de los recibos."),
            new("RemesasSEPA", "IdMensaje", "Identificador del mensaje del último fichero generado (MsgId)."),
            new("RemesasSEPA", "Fichero", "Ruta en que se guardó el último fichero XML generado."),
            new("RemesasSEPA", "FechaGeneracion", "Fecha y hora en que se generó el fichero."),
            new("RemesasSEPA", "FechaEnvio", "Fecha y hora en que se marcó como enviada al banco."),
            new("RemesasSEPA", "LineaN43", "Movimiento bancario (LineasExtractoBancario) del abono de la remesa, al explotarlo. Nulo hasta entonces."),
            new("RemesasSEPA", "FechaAlta", "Fecha y hora en que se creó."),
            new("RemesasSEPA", "OperadorAlta", "Operador que la creó."),
            new("RemesasSEPA", "FechaModificacion", "Fecha y hora del último cambio."),
            new("RemesasSEPA", "OperadorModificacion", "Operador del último cambio."),

            new("FacturasMarcadasCobradas", null, "Facturas de venta marcadas a mano como ya cobradas aunque no estén casadas con un cobro del extracto N43 (las cobradas antes de conciliar con N43): no se proponen en las remesas SEPA ni en la conciliación N43."),
            new("FacturasMarcadasCobradas", "IdFactura", "Factura de venta marcada (Facturas)."),
            new("FacturasMarcadasCobradas", "FechaMarca", "Fecha y hora en que se marcó como cobrada."),
            new("FacturasMarcadasCobradas", "Operador", "Operador que la marcó."),

            new("RecibosSEPA", null, "Recibos de cada remesa SEPA: una factura de venta, con los datos del mandato con que se giró y lo que ha pasado con el recibo."),
            new("RecibosSEPA", "IdReciboSEPA", "Identificador del recibo."),
            new("RecibosSEPA", "IdRemesaSEPA", "Remesa a la que pertenece."),
            new("RecibosSEPA", "IdFactura", "Factura de venta que cobra el recibo (Facturas)."),
            new("RecibosSEPA", "Intento", "Número de intento de cobro de la factura: 1 la primera vez, 2 al reintentar tras una devolución…"),
            new("RecibosSEPA", "Importe", "Importe del recibo."),
            new("RecibosSEPA", "IdMandatoSEPA", "Mandato con que se giró."),
            new("RecibosSEPA", "ReferenciaMandato", "Referencia del mandato tal como fue en el fichero."),
            new("RecibosSEPA", "FechaFirmaMandato", "Fecha de firma del mandato tal como fue en el fichero."),
            new("RecibosSEPA", "Iban", "Cuenta del cliente en que se carga el recibo."),
            new("RecibosSEPA", "IbanAnterior", "IBAN que tenía el mandato si cambió desde el recibo anterior: el recibo lleva la marca de modificación del mandato. Nulo si no cambió."),
            new("RecibosSEPA", "IdentificadorRecibo", "Identificador del recibo en el fichero (EndToEndId): con él se casan las devoluciones del banco."),
            new("RecibosSEPA", "Estado", "PENDIENTE (aún no se ha cargado), COBRADO (casado con la línea N43 de la remesa) o DEVUELTO."),
            new("RecibosSEPA", "LineaN43", "Línea de recibo del extracto ficticio que desglosa la remesa, al explotarla."),
            new("RecibosSEPA", "FechaDevolucion", "Fecha en que el banco devolvió el recibo."),
            new("RecibosSEPA", "MotivoDevolucion", "Código ISO del motivo de la devolución (AM04 fondos insuficientes, AC04 cuenta cancelada…)."),
            new("RecibosSEPA", "OrigenDevolucion", "Cómo se supo de la devolución: FICHERO (fichero del banco), MANUAL o N43 (al conciliar la línea del banco)."),
            new("RecibosSEPA", "Decision", "Qué se hace con un recibo devuelto: REINTENTAR (en la próxima remesa) u OTRAVIA (se cobra de otra forma). Nulo mientras no se decide."),
            new("RecibosSEPA", "LineaN43Devolucion", "Movimiento bancario con que se devolvió el recibo, al conciliar la devolución."),
        ],
    };
}
