using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Migraciones pedidas por los nodos de contabilidad (docs/datos/esquema.md, Requirements).</summary>
public static class MigracionesContabilidad
{
    /// <summary>
    /// Motor de asientos: propiedad de los asientos automáticos (motor, proceso y clave de ejecución
    /// del lote que los genera) y registro de cambios de apuntes agrupado por IdLote.
    /// </summary>
    public static Migracion MotorAsientos { get; } = new(
        "20261031_1915_MOTOR_ASIENTOS", 261031005,
        "Asientos automáticos con lote propietario y registro de cambios de apuntes por IdLote.",
        "contabilidad/asientos",
        new AnadirColumna("Asientos", "EsAutomatico", "YESNO NOT NULL DEFAULT No"),
        new AnadirColumna("Asientos", "MotorPropietario", "TEXT(50)"),
        new AnadirColumna("Asientos", "CodigoProceso", "TEXT(100)"),
        new AnadirColumna("Asientos", "ClaveEjecucion", "TEXT(150)"),
        new CrearIndice("Asientos", "IX_Asientos_PropiedadAutomatica",
            "CREATE INDEX IX_Asientos_PropiedadAutomatica ON Asientos (EsAutomatico, MotorPropietario, CodigoProceso, IdSociedadEjercicio, ClaveEjecucion)"),
        new CrearTabla("RegistroCambiosApuntes",
            "CREATE TABLE RegistroCambiosApuntes (IdCambioApunte COUNTER CONSTRAINT PK_RegistroCambiosApuntes PRIMARY KEY, IdLote TEXT(36) NOT NULL, " +
            "FechaHora DATETIME NOT NULL, Operador TEXT(100) NOT NULL, Motivo LONGTEXT NOT NULL, IdAsiento LONG NOT NULL, IdApunte LONG, " +
            "Orden SHORT, Operacion TEXT(15) NOT NULL, Campo TEXT(64) NOT NULL, ValorAntiguo LONGTEXT, ValorNuevo LONGTEXT)"),
        new CrearIndice("RegistroCambiosApuntes", "IX_RegistroCambiosApuntes_Lote",
            "CREATE INDEX IX_RegistroCambiosApuntes_Lote ON RegistroCambiosApuntes (IdLote)"),
        new CrearIndice("RegistroCambiosApuntes", "IX_RegistroCambiosApuntes_Asiento",
            "CREATE INDEX IX_RegistroCambiosApuntes_Asiento ON RegistroCambiosApuntes (IdAsiento)"));

    /// <summary>
    /// Punteo y cuadre del Mayor (contabilidad/mayor 2026-11-11 20:05): la marca de punteado de cada apunte (la cambia el motor
    /// de asientos, también en automáticos y periodos cerrados, y se conserva al regenerar el lote), los cuadres por cuenta y
    /// ejercicio (casilla «Cuadrada» con el saldo con que se marcó, notas largas, operador y fecha), y el umbral de «Reiniciar el cuadre» en la
    /// configuración general (vacío = 0,05 €). Solo estructura, sin datos.
    /// </summary>
    public static Migracion PunteoCuadreMayor { get; } = new(
        "20261111_2005_PUNTEO_CUADRE_MAYOR", 261111015,
        "Punteo de los apuntes, cuadres de cuentas por ejercicio y umbral para reiniciar el cuadre del Mayor.",
        "contabilidad/mayor",
        new AnadirColumna("Apuntes", "Punteado", "YESNO NOT NULL DEFAULT No"),
        new CrearTabla("CuadresCuentas",
            "CREATE TABLE CuadresCuentas (IdCuadreCuenta COUNTER CONSTRAINT PK_CuadresCuentas PRIMARY KEY, " +
            "IdSociedadEjercicio LONG NOT NULL CONSTRAINT FK_CuadresCuentas_SociedadEjercicio REFERENCES SociedadesEjercicios (IdSociedadEjercicio), " +
            "CuentaContable TEXT(20) NOT NULL, Cuadrada YESNO NOT NULL, Saldo CURRENCY, Notas LONGTEXT, Operador TEXT(30) NOT NULL, FechaHora DATETIME NOT NULL)"),
        new CrearIndice("CuadresCuentas", "UX_CuadresCuentas_EjercicioCuenta",
            "CREATE UNIQUE INDEX UX_CuadresCuentas_EjercicioCuenta ON CuadresCuentas (IdSociedadEjercicio, CuentaContable)"),
        new AnadirColumna("Configuracion", "UmbralCuadreMayor", "CURRENCY"));
    /// <summary>
    /// Plantillas de asiento (contabilidad/plantillas-asiento 2026-11-12 11:15): cabecera (PlantillasAsiento), datos de entrada
    /// (PlantillasAsientoDatos) y líneas (PlantillasAsientoLineas), con el catálogo inicial (seis plantillas de usuario y la de sistema
    /// «Nómina», sin líneas); en Asientos, la plantilla con que se creó cada asiento. La relación asiento de origen → corrección va en
    /// RelacionesAsientos (TipoRelacion CORRECCION), que ya existía. Sustituyen a PlantillasApuntes del ERP.
    /// </summary>
    public static Migracion PlantillasAsiento { get; } = new(
        "20261112_1230_PLANTILLAS_ASIENTO", 261112002,
        "Plantillas de asiento (cabecera, datos de entrada y líneas con fórmulas) con su catálogo inicial, y la plantilla usada en cada asiento.",
        "contabilidad/plantillas-asiento",
        new CrearTabla("PlantillasAsiento",
            "CREATE TABLE PlantillasAsiento (IdPlantillaAsiento COUNTER CONSTRAINT PK_PlantillasAsiento PRIMARY KEY, Nombre TEXT(100) NOT NULL, Descripcion LONGTEXT, " +
            "Tipo TEXT(10) NOT NULL, IdSociedad TEXT(3) CONSTRAINT FK_PlantillasAsiento_Sociedad REFERENCES Sociedades (IdSociedad), Origen TEXT(10) NOT NULL, " +
            "ClaveProceso TEXT(50), ReglaFecha TEXT(20) NOT NULL, AgruparPorCuenta YESNO NOT NULL, Activa YESNO NOT NULL, MotivoPropuesto TEXT(255), Ejemplo LONGTEXT, Orden SHORT NOT NULL)"),
        new CrearIndice("PlantillasAsiento", "IX_PlantillasAsiento_Nombre", "CREATE INDEX IX_PlantillasAsiento_Nombre ON PlantillasAsiento (Nombre)"),
        new CrearTabla("PlantillasAsientoDatos",
            "CREATE TABLE PlantillasAsientoDatos (IdPlantillaAsientoDato COUNTER CONSTRAINT PK_PlantillasAsientoDatos PRIMARY KEY, " +
            "IdPlantillaAsiento LONG NOT NULL CONSTRAINT FK_PlantillasAsientoDatos_Plantilla REFERENCES PlantillasAsiento (IdPlantillaAsiento), " +
            "Orden SHORT NOT NULL, Nombre TEXT(50) NOT NULL, Etiqueta TEXT(100) NOT NULL, Tipo TEXT(10) NOT NULL, ValorPropuesto TEXT(255), FiltroCuenta TEXT(30), " +
            "Ayuda TEXT(255), Obligatorio YESNO NOT NULL)"),
        new CrearIndice("PlantillasAsientoDatos", "UX_PlantillasAsientoDatos_Nombre",
            "CREATE UNIQUE INDEX UX_PlantillasAsientoDatos_Nombre ON PlantillasAsientoDatos (IdPlantillaAsiento, Nombre)"),
        new CrearTabla("PlantillasAsientoLineas",
            "CREATE TABLE PlantillasAsientoLineas (IdPlantillaAsientoLinea COUNTER CONSTRAINT PK_PlantillasAsientoLineas PRIMARY KEY, " +
            "IdPlantillaAsiento LONG NOT NULL CONSTRAINT FK_PlantillasAsientoLineas_Plantilla REFERENCES PlantillasAsiento (IdPlantillaAsiento), " +
            "NumeroAsiento SHORT NOT NULL, Orden SHORT NOT NULL, PorCadaApunte YESNO NOT NULL, FormulaCuenta TEXT(255) NOT NULL, Lado TEXT(255) NOT NULL, " +
            "FormulaImporte TEXT(255) NOT NULL, FormulaConcepto TEXT(255), FormulaCentro TEXT(255), Condicion TEXT(255))"),
        new CrearIndice("PlantillasAsientoLineas", "UX_PlantillasAsientoLineas_Orden",
            "CREATE UNIQUE INDEX UX_PlantillasAsientoLineas_Orden ON PlantillasAsientoLineas (IdPlantillaAsiento, NumeroAsiento, Orden)"),
        new AnadirColumna("Asientos", "IdPlantillaAsiento", "LONG"),
        new CrearIndice("Asientos", "IX_Asientos_Plantilla", "CREATE INDEX IX_Asientos_Plantilla ON Asientos (IdPlantillaAsiento)"),
        RelacionPlantillaAsiento(),
        new PasoPersonalizado(
            "Dar de alta el catálogo inicial de plantillas de asiento",
            "INSERT INTO PlantillasAsiento, PlantillasAsientoDatos, PlantillasAsientoLineas <- Semillas/PlantillasAsiento.json (las que falten por nombre, sin sociedad); " +
            SemillaPlantillasAsiento.Huella,
            SemillaPlantillasAsiento.CompletaAsync,
            async (s, _) => await SemillaPlantillasAsiento.CargarAsync(s)))
    {
        Descripciones = DescripcionesPlantillas,
    };

    /// <summary>Descripción de cada tabla y campo de las plantillas (propiedad Description de Access; la recoge el diccionario de datos).</summary>
    internal static IReadOnlyList<DescripcionEsquema> DescripcionesPlantillas =>
    [
        new("PlantillasAsiento", null, "Plantillas de asiento: recetas de apuntes con fórmulas que proponen uno o varios asientos (contabilidad/plantillas-asiento)."),
        new("PlantillasAsiento", "IdPlantillaAsiento", "Identificador de la plantilla."),
        new("PlantillasAsiento", "Nombre", "Nombre de la plantilla que ve el usuario (p. ej. «Anular asiento»)."),
        new("PlantillasAsiento", "Descripcion", "Explicación para el usuario de qué asiento genera y cuándo usarla."),
        new("PlantillasAsiento", "Tipo", "USUARIO: se ofrece en el asiento manual y en el Mayor. SISTEMA: solo la ejecuta su proceso (p. ej. la nómina)."),
        new("PlantillasAsiento", "IdSociedad", "Empresa a la que pertenece; vacío = todas las empresas."),
        new("PlantillasAsiento", "Origen", "Qué necesita para generar el asiento: NINGUNO, APUNTE (un apunte y su asiento) o PROCESO (registros de un proceso)."),
        new("PlantillasAsiento", "ClaveProceso", "Con origen PROCESO, el proceso que la ejecuta (p. ej. nominas)."),
        new("PlantillasAsiento", "ReglaFecha", "TRIMESTRE_ACTIVO: primer día del trimestre activo o la fecha del origen si es posterior. FECHA_ORIGEN: la fecha del origen."),
        new("PlantillasAsiento", "AgruparPorCuenta", "Sí: suma en una línea los importes de la misma cuenta y genera un solo asiento para todos los registros del proceso."),
        new("PlantillasAsiento", "Activa", "Solo las activas se ofrecen y se ejecutan."),
        new("PlantillasAsiento", "MotivoPropuesto", "Texto que se propone como motivo del cambio (el motivo es obligatorio al ejecutar)."),
        new("PlantillasAsiento", "Ejemplo", "Ejemplo ficticio en JSON (origen y datos de entrada) del que sale la vista previa de la plantilla."),
        new("PlantillasAsiento", "Orden", "Orden en que se ofrece la plantilla en las listas."),
        new("PlantillasAsientoDatos", null, "Datos de entrada que pide cada plantilla antes de proponer el asiento."),
        new("PlantillasAsientoDatos", "IdPlantillaAsientoDato", "Identificador del dato."),
        new("PlantillasAsientoDatos", "IdPlantillaAsiento", "Plantilla a la que pertenece."),
        new("PlantillasAsientoDatos", "Orden", "Orden en que se pide el dato."),
        new("PlantillasAsientoDatos", "Nombre", "Nombre con que lo usan las fórmulas, sin espacios (p. ej. NuevaCuenta)."),
        new("PlantillasAsientoDatos", "Etiqueta", "Texto con que se pide al usuario."),
        new("PlantillasAsientoDatos", "Tipo", "IMPORTE, CUENTA, TEXTO o FECHA."),
        new("PlantillasAsientoDatos", "ValorPropuesto", "Fórmula del valor que se propone (p. ej. Importe o UltimaUsada())."),
        new("PlantillasAsientoDatos", "FiltroCuenta", "En un dato de cuenta, prefijo de las cuentas que admite y que ofrece el buscador (p. ej. 551)."),
        new("PlantillasAsientoDatos", "Ayuda", "Ayuda para el usuario sobre el dato."),
        new("PlantillasAsientoDatos", "Obligatorio", "Sí: no se propone el asiento sin este dato."),
        new("PlantillasAsientoLineas", null, "Líneas de cada plantilla: un apunte de uno de sus asientos, con fórmulas."),
        new("PlantillasAsientoLineas", "IdPlantillaAsientoLinea", "Identificador de la línea."),
        new("PlantillasAsientoLineas", "IdPlantillaAsiento", "Plantilla a la que pertenece."),
        new("PlantillasAsientoLineas", "NumeroAsiento", "Asiento de la plantilla al que va la línea (una plantilla puede generar varios: 1, 2…)."),
        new("PlantillasAsientoLineas", "Orden", "Orden de la línea dentro de su asiento."),
        new("PlantillasAsientoLineas", "PorCadaApunte", "Sí: la línea se repite por cada apunte del asiento de origen (anular, rehacer) con los campos de ese apunte."),
        new("PlantillasAsientoLineas", "FormulaCuenta", "Fórmula de la cuenta: un campo, un dato, CuentaCuadres, CuentaTesoreria, un código entre comillas o un prefijo terminado en ?."),
        new("PlantillasAsientoLineas", "Lado", "D, H, SIGNO (positivo al Haber), MISMO o CONTRARIO (al lado del apunte de origen), o una fórmula que dé uno de ellos."),
        new("PlantillasAsientoLineas", "FormulaImporte", "Fórmula del importe (decimal, redondeado a 2 decimales); 0 = no se crea la línea; negativo = cambia de lado."),
        new("PlantillasAsientoLineas", "FormulaConcepto", "Fórmula del concepto del apunte (p. ej. \"Anulación: \" & Concepto)."),
        new("PlantillasAsientoLineas", "FormulaCentro", "Fórmula del centro de coste (p. ej. Centro, el del apunte de origen); vacío = sin centro."),
        new("PlantillasAsientoLineas", "Condicion", "Fórmula que, si da falso, hace que no se cree la línea; vacío = siempre."),
        new("Asientos", "IdPlantillaAsiento", "Plantilla de asiento con la que se creó el asiento; vacío si no se usó ninguna."),
    ];

    /// <summary>
    /// Clases de plantilla y orígenes de las correcciones (contabilidad/plantillas-asiento 2026-11-12 20:11): PlantillasAsiento.Clase (CORRECCION,
    /// GUIA, ASISTENTE o PROCESO); las seis correcciones pasan a origen ASIENTO (anular, rehacer), APUNTE (pagos) o SUBCUENTA (pasar el saldo,
    /// ajustar el saldo inicial), con sus datos y ejemplos nuevos; la «Nómina» es de PROCESO; y se da de alta la guía «Pasar un cliente de cobro
    /// dudoso a incobrable» (Semillas/PlantillasAsientoCatalogo.json).
    /// </summary>
    public static Migracion ClasesPlantillasAsiento { get; } = new(
        "20261112_2015_CLASES_PLANTILLAS_ASIENTO", 261112003,
        "Clases de plantilla de asiento (corrección, guía, asistente y proceso), orígenes Asiento y Subcuenta en las correcciones y la guía de cobro dudoso.",
        "contabilidad/plantillas-asiento",
        new AnadirColumna("PlantillasAsiento", "Clase", "TEXT(12)"),
        new PasoPersonalizado(
            "Poner al día el catálogo de plantillas de asiento (clases, orígenes y guía de cobro dudoso)",
            "UPDATE/INSERT PlantillasAsiento, PlantillasAsientoDatos, PlantillasAsientoLineas <- Semillas/PlantillasAsientoCatalogo.json (las comunes del catálogo, por nombre); " +
            SemillaPlantillasAsiento.HuellaCatalogo,
            SemillaPlantillasAsiento.CatalogoAlDiaAsync,
            async (s, _) => await SemillaPlantillasAsiento.ActualizarCatalogoAsync(s)))
    {
        Descripciones =
        [
            new("PlantillasAsiento", "Clase", "CORRECCION: corrige un asiento, un apunte o una subcuenta desde el Mayor. GUIA: explicación y asiento de ejemplo. ASISTENTE: pide datos y propone un asiento. PROCESO: la ejecuta un proceso."),
            new("PlantillasAsiento", "Origen", "Qué necesita: NINGUNO, ASIENTO (un asiento entero), APUNTE (un apunte), SUBCUENTA (una subcuenta y su saldo) o PROCESO (registros de un proceso)."),
        ],
    };

    /// <summary>
    /// Clave de serie de las plantillas de asiento (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44): cada plantilla que viene con
    /// el programa lleva una clave fija (PlantillasAsiento.ClaveSerie, única cuando no está vacía) para reconocerla aunque el propietario le cambie
    /// el nombre en el mantenimiento. La migración la pone por nombre a las ocho plantillas comunes del catálogo. Desde aquí, la siembra solo añade
    /// las de serie cuya clave no está y nunca cambia una existente; por eso deja de exigir que las plantillas del catálogo sigan con su nombre y
    /// su contenido de las versiones 43 y 44 (el propietario ya puede cambiarlas o eliminar las que no haya usado).
    /// </summary>
    public static Migracion ClaveSeriePlantillas { get; } = new(
        "20261202_2000_CLAVE_SERIE_PLANTILLAS", 261202200,
        "Clave de serie de las plantillas de asiento: reconoce las que vienen con el programa aunque se cambien en su mantenimiento.",
        "contabilidad/plantillas-asiento/mantenimiento",
        new AnadirColumna("PlantillasAsiento", "ClaveSerie", "TEXT(50)"),
        new PasoPersonalizado(
            "Poner su clave de serie a las plantillas de asiento que vienen con el programa",
            "UPDATE PlantillasAsiento SET ClaveSerie <- Semillas/PlantillasAsientoCatalogo.json (las comunes del catálogo, por nombre); INSERT las de serie que falten por clave; " +
            SemillaPlantillasAsiento.HuellaCatalogo,
            SemillaPlantillasAsiento.ClavesSerieAsignadasAsync,
            async (s, _) => await SemillaPlantillasAsiento.AsignarClavesSerieAsync(s)),
        new CrearIndice("PlantillasAsiento", "UX_PlantillasAsiento_ClaveSerie",
            "CREATE UNIQUE INDEX UX_PlantillasAsiento_ClaveSerie ON PlantillasAsiento (ClaveSerie) WITH IGNORE NULL"))
    {
        Retira =
        [
            ("20261112_1230_PLANTILLAS_ASIENTO", "Dar de alta el catálogo inicial de plantillas de asiento"),
            ("20261112_2015_CLASES_PLANTILLAS_ASIENTO", "Poner al día el catálogo de plantillas de asiento (clases, orígenes y guía de cobro dudoso)"),
        ],
        Descripciones =
        [
            new("PlantillasAsiento", "ClaveSerie", "Clave fija de una plantilla que viene con el programa (p. ej. anular-asiento); vacía en las creadas por el usuario. Sirve para «Volver a la versión de serie» y para que la siembra no la duplique ni la pise."),
        ],
    };

    private static PasoPersonalizado RelacionPlantillaAsiento()
    {
        const string sql = "ALTER TABLE Asientos ADD CONSTRAINT FK_Asientos_PlantillaAsiento FOREIGN KEY (IdPlantillaAsiento) REFERENCES PlantillasAsiento (IdPlantillaAsiento)";
        return new PasoPersonalizado("Relacionar Asientos.IdPlantillaAsiento con PlantillasAsiento", sql,
            (_, e) => Task.FromResult(MigracionesOrganizacion.TieneRelacion(e, "Asientos", "FK_Asientos_PlantillaAsiento")),
            (s, _) => s.EjecutarAsync(sql));
    }

    /// <summary>Descripción de la cuenta (contabilidad/cuenta-contable 2026-11-06): la NEXMAE del ERP, que trae su migración.</summary>
    public static Migracion DescripcionCuentas { get; } = new(
        "20261106_1810_DESCRIPCION_CUENTAS", 261106005,
        "Descripción opcional de las cuentas contables.",
        "contabilidad/cuenta-contable",
        new AnadirColumna("CuentasContables", "Descripcion", "TEXT(255)"));

    /// <summary>
    /// Actividades a efectos de IVA (propietario 2026-11-08 09:01; en el ERP, CategoriasIVA): por empresa, con su código,
    /// nombre, si el IVA soportado es deducible (0 no, 1 por prorrata, 2 al 100 %) y la serie de cuentas 472 de su IVA
    /// soportado (4725, 4726…). Cada centro de coste puede tener su actividad, y la heredan los que cuelgan de él: sustituye
    /// a la n:m CategoriasIVAPorDepartamento del ERP. Solo estructura, sin datos.
    /// </summary>
    public static Migracion ActividadesIva { get; } = new(
        "20261108_0930_ACTIVIDADES_IVA", 261108001,
        "Actividades a efectos de IVA (deducibilidad y serie de la 472) y actividad de cada centro de coste.",
        "contabilidad/procesos",
        new CrearTabla("Actividades",
            "CREATE TABLE Actividades (IdActividad COUNTER CONSTRAINT PK_Actividades PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL CONSTRAINT FK_Actividades_Sociedad REFERENCES Sociedades (IdSociedad), " +
            "Codigo TEXT(10) NOT NULL, Nombre TEXT(100) NOT NULL, Deducible BYTE NOT NULL, SerieCuentaIva TEXT(4), Activa YESNO NOT NULL)"),
        new CrearIndice("Actividades", "UX_Actividades_SociedadCodigo",
            "CREATE UNIQUE INDEX UX_Actividades_SociedadCodigo ON Actividades (IdSociedad, Codigo)"),
        new AnadirColumna("CentrosCoste", "IdActividad", "LONG"),
        RelacionActividad());

    /// <summary>
    /// Modelo PGC Pymes 2008 de los balances (contabilidad/balances 2026-11-11): la maestra lo trae en ModelosBalance, NodosBalance
    /// y ReglasCuentasBalance (lo sembró la migración heredada 20260822_001_BALANCES_PGC_PYMES_2008), pero las BD hechas con
    /// copia-estructura antes de esta versión las dejaron vacías. Si las tres tablas están vacías, carga la misma semilla que la
    /// maestra, con sus mismos identificadores (Semillas/*.tsv); si ya tienen datos no toca nada.
    /// </summary>
    public static Migracion EsquemaBalances { get; } = new(
        "20261111_1430_ESQUEMA_BALANCES_PGC_PYMES_2008", 261111010,
        "Modelo PGC Pymes 2008 de los balances de situación y de pérdidas y ganancias, si las tablas de balances están vacías.",
        "contabilidad/balances",
        new PasoPersonalizado(
            "Cargar el modelo PGC Pymes 2008 de los balances",
            "INSERT INTO ModelosBalance, NodosBalance, ReglasCuentasBalance <- Semillas (2 modelos, 89 nodos, 139 reglas de la maestra) si las tres están vacías; " +
            SemillaBalances.Huella,
            async (s, _) => await SemillaBalances.HayModeloAsync(s),
            async (s, _) => await SemillaBalances.CargarAsync(s)));

    /// <summary>
    /// Cuentas con apuntes en la contabilidad importada de ContaSol (2018–2026) que el modelo PGC Pymes 2008 de la maestra no
    /// clasificaba (contabilidad/balances 2026-11-11): su sitio según el modelo oficial. En situación, además, todo el grupo 6
    /// y 7 va al resultado del ejercicio con la prioridad más baja, como las cuentas 6 y 7 que ya estaban una a una.
    /// </summary>
    internal static readonly (string Modelo, string Nodo, string Prefijo, short Multiplicador)[] ReglasBalancesContaSol =
    [
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "211", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.4.004", "240", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "542", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "545", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "552", 1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.3.S.024", "119", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "171", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.3.040", "163", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.7.S.032", "6", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.7.S.032", "7", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.5.063", "754", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "771", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.13.b.075", "760", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "666", -1),
    ];

    /// <summary>Añade las reglas de <see cref="ReglasBalancesContaSol"/> que falten en el modelo (por prefijo); las que ya estén no se tocan.</summary>
    public static Migracion ReglasBalancesCompletas { get; } = new(
        "20261111_1540_REGLAS_BALANCES_CONTASOL", 261111011,
        "Reglas del modelo PGC Pymes 2008 para las cuentas de ContaSol que no clasificaba (163, 171, 119, 211, 240, 542, 545, 552, 754, 760, 666, 771 y el grupo 6 y 7 en situación).",
        "contabilidad/balances",
        new PasoPersonalizado(
            "Añadir al modelo PGC Pymes 2008 las reglas de las cuentas de ContaSol",
            "INSERT INTO ReglasCuentasBalance (prefijo y nodo por código del modelo, prioridad = longitud del prefijo) si el modelo no tiene regla de ese prefijo: " +
            string.Join(", ", ReglasBalancesContaSol.Select(r => $"{r.Modelo}/{r.Nodo}/{r.Prefijo}*{r.Multiplicador}")),
            async (s, _) =>
            {
                foreach (var r in ReglasBalancesContaSol)
                    if (await ReglaBalanceAsync(s, r.Modelo, r.Prefijo) == 0) return false;
                return true;
            },
            async (s, _) =>
            {
                foreach (var r in ReglasBalancesContaSol)
                {
                    if (await ReglaBalanceAsync(s, r.Modelo, r.Prefijo) > 0) continue;
                    var nodo = await s.EscalarAsync(
                        "SELECT n.IdNodoBalance FROM NodosBalance AS n INNER JOIN ModelosBalance AS m ON n.IdModeloBalance = m.IdModeloBalance WHERE m.Codigo = ? AND n.Codigo = ?",
                        r.Modelo, r.Nodo)
                        ?? throw new InvalidOperationException(
                            $"El modelo de balance {r.Modelo} no tiene el nodo {r.Nodo} de la maestra, así que no sé dónde poner las cuentas {r.Prefijo}*. " +
                            "Si se modificó el modelo a mano, añade esa regla en ReglasCuentasBalance o restaura el modelo de la maestra.");
                    await s.EjecutarAsync(
                        "INSERT INTO ReglasCuentasBalance (IdNodoBalance, TipoCoincidencia, PrefijoCuenta, EsInclusion, Multiplicador, Prioridad, Descripcion) VALUES (?, ?, ?, ?, ?, ?, ?)",
                        Convert.ToInt32(nodo, System.Globalization.CultureInfo.InvariantCulture), (byte)2, r.Prefijo, true, r.Multiplicador, (short)r.Prefijo.Length,
                        $"Regla de presentación {r.Prefijo}* (cuentas de ContaSol)");
                }
            }));

    /// <summary>
    /// Diario (contabilidad/diario 2026-11-14 21:50): copia de los asientos manuales borrados (AsientosBorrados y ApuntesBorrados, con
    /// la fecha, el operador y el motivo del borrado), consultable desde la pantalla, y la marca de asiento automático corregido a mano
    /// (Asientos.CorregidoAMano), que el motor quita al regenerar el lote. Solo añade.
    /// </summary>
    public static Migracion DiarioAsientosBorrados { get; } = new(
        "20261114_2200_DIARIO_ASIENTOS_BORRADOS", 261114030,
        "Copia de los asientos manuales borrados, con su motivo, y marca de asiento automático corregido a mano.",
        "contabilidad/diario",
        new CrearTabla("AsientosBorrados",
            "CREATE TABLE AsientosBorrados (IdAsientoBorrado COUNTER CONSTRAINT PK_AsientosBorrados PRIMARY KEY, IdAsiento LONG NOT NULL, " +
            "IdSociedadEjercicio LONG NOT NULL, FechaContable DATETIME NOT NULL, Descripcion TEXT(255) NOT NULL, TipoAsiento BYTE NOT NULL, Notas LONGTEXT, " +
            "OperadorCreacion TEXT(100), FechaHoraCreacion DATETIME, OperadorModificacion TEXT(100), FechaHoraModificacion DATETIME, " +
            "TotalDebe CURRENCY NOT NULL, TotalHaber CURRENCY NOT NULL, Version LONG NOT NULL, IdPlantillaAsiento LONG, " +
            "FechaHoraBorrado DATETIME NOT NULL, OperadorBorrado TEXT(100) NOT NULL, MotivoBorrado LONGTEXT NOT NULL)"),
        new CrearIndice("AsientosBorrados", "IX_AsientosBorrados_Ejercicio",
            "CREATE INDEX IX_AsientosBorrados_Ejercicio ON AsientosBorrados (IdSociedadEjercicio, FechaHoraBorrado)"),
        new CrearIndice("AsientosBorrados", "IX_AsientosBorrados_Asiento",
            "CREATE INDEX IX_AsientosBorrados_Asiento ON AsientosBorrados (IdAsiento)"),
        new CrearTabla("ApuntesBorrados",
            "CREATE TABLE ApuntesBorrados (IdApunteBorrado COUNTER CONSTRAINT PK_ApuntesBorrados PRIMARY KEY, " +
            "IdAsientoBorrado LONG NOT NULL CONSTRAINT FK_ApuntesBorrados_AsientoBorrado REFERENCES AsientosBorrados (IdAsientoBorrado), " +
            "IdApunte LONG NOT NULL, IdAsiento LONG NOT NULL, Orden SHORT NOT NULL, CuentaContable TEXT(20) NOT NULL, ImporteDebe CURRENCY, ImporteHaber CURRENCY, " +
            "Descripcion TEXT(255), NumeroDocumento TEXT(100), IdCliente LONG, IdProveedor LONG, FechaVencimiento DATETIME, IdCentroCoste LONG, " +
            "TipoApunte BYTE NOT NULL, Punteado YESNO NOT NULL)"),
        new AnadirColumna("Asientos", "CorregidoAMano", "YESNO NOT NULL DEFAULT No"))
    {
        Descripciones =
        [
            new("AsientosBorrados", null, "Copia de los asientos manuales eliminados, con cuándo, quién y por qué. Solo se consulta (Diario › «Asientos borrados…»)."),
            new("AsientosBorrados", "IdAsientoBorrado", "Identificador de la copia."),
            new("AsientosBorrados", "IdAsiento", "Número que tenía el asiento (Asientos.IdAsiento); no se reutiliza."),
            new("AsientosBorrados", "IdSociedadEjercicio", "Sociedad y ejercicio del asiento."),
            new("AsientosBorrados", "FechaContable", "Fecha contable que tenía."),
            new("AsientosBorrados", "Descripcion", "Descripción que tenía."),
            new("AsientosBorrados", "TipoAsiento", "Tipo de asiento que tenía."),
            new("AsientosBorrados", "Notas", "Notas que tenía."),
            new("AsientosBorrados", "OperadorCreacion", "Quién lo grabó."),
            new("AsientosBorrados", "FechaHoraCreacion", "Cuándo se grabó."),
            new("AsientosBorrados", "OperadorModificacion", "Quién lo cambió por última vez."),
            new("AsientosBorrados", "FechaHoraModificacion", "Cuándo se cambió por última vez."),
            new("AsientosBorrados", "TotalDebe", "Total del Debe."),
            new("AsientosBorrados", "TotalHaber", "Total del Haber."),
            new("AsientosBorrados", "Version", "Versión que tenía al borrarlo."),
            new("AsientosBorrados", "IdPlantillaAsiento", "Plantilla con la que se creó, si la hubo."),
            new("AsientosBorrados", "FechaHoraBorrado", "Cuándo se borró."),
            new("AsientosBorrados", "OperadorBorrado", "Quién lo borró."),
            new("AsientosBorrados", "MotivoBorrado", "Motivo que se dio al borrarlo (obligatorio)."),
            new("ApuntesBorrados", null, "Apuntes de los asientos de AsientosBorrados, tal como estaban al borrarlos."),
            new("ApuntesBorrados", "IdApunteBorrado", "Identificador de la copia."),
            new("ApuntesBorrados", "IdAsientoBorrado", "Asiento borrado al que pertenece."),
            new("ApuntesBorrados", "IdApunte", "Identificador que tenía el apunte (Apuntes.IdApunte)."),
            new("ApuntesBorrados", "IdAsiento", "Número del asiento que lo contenía."),
            new("ApuntesBorrados", "Orden", "Orden dentro del asiento."),
            new("ApuntesBorrados", "CuentaContable", "Subcuenta."),
            new("ApuntesBorrados", "ImporteDebe", "Importe al Debe."),
            new("ApuntesBorrados", "ImporteHaber", "Importe al Haber."),
            new("ApuntesBorrados", "Descripcion", "Concepto del apunte."),
            new("ApuntesBorrados", "NumeroDocumento", "Número de factura o documento."),
            new("ApuntesBorrados", "IdCliente", "Cliente del apunte."),
            new("ApuntesBorrados", "IdProveedor", "Proveedor del apunte."),
            new("ApuntesBorrados", "FechaVencimiento", "Vencimiento."),
            new("ApuntesBorrados", "IdCentroCoste", "Centro de coste."),
            new("ApuntesBorrados", "TipoApunte", "Ordinario o ajuste de redondeo."),
            new("ApuntesBorrados", "Punteado", "Si estaba punteado."),
            new("Asientos", "CorregidoAMano", "Asiento automático cuyas cuentas o importes se han corregido a mano; se quita al regenerar su origen."),
        ],
    };

    /// <summary>
    /// Resto de cuentas de 3 dígitos del PGC Pymes que el modelo de balance no clasificaba (contabilidad/balances 2026-12-13 12:10):
    /// el modelo heredado solo traía las cuentas que usaba el ProConta anterior, y una cuenta nueva (la 250 o la 759, por ejemplo)
    /// quedaba fuera de los balances. Situación, grupos 1 a 5 (activo +1, patrimonio neto y pasivo −1; los grupos 6 y 7 ya van al
    /// resultado del ejercicio); pérdidas y ganancias, grupos 6 y 7 (−1), con algunas subcuentas de 4 dígitos donde el modelo
    /// separa una misma cuenta de 3 (6930/7930 y 7951 a 7956). Solo las que no cubre ya una regla del modelo.
    /// </summary>
    internal static readonly (string Modelo, string Nodo, string Prefijo, short Multiplicador)[] ReglasBalancesPgcPymes =
    [
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.S.020", "101", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.S.020", "102", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.S.020", "103", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.S.020", "104", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.4.S.026", "108", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.4.S.026", "109", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.2.S.022", "110", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.3.S.024", "114", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.6.S.030", "118", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.5.S.028", "120", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.5.S.028", "121", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.036", "131", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.036", "132", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.036", "137", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.035", "133", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.035", "134", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.035", "135", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.035", "136", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.1.038", "140", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.1.038", "141", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.1.038", "142", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.1.038", "143", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.1.038", "145", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.1.038", "146", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.1.038", "147", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.7.044", "150", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.7.044", "153", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.7.044", "154", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.3.040", "160", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.3.040", "161", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.3.040", "162", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "170", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "172", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "173", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "174", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "175", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "176", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "177", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "178", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "179", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "185", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.2.039", "189", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.B.5.042", "181", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.S.020", "190", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.1.S.020", "192", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "194", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "195", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "197", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "198", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "199", -1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.1.001", "200", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.1.001", "201", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.1.001", "202", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.1.001", "203", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.1.001", "204", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.1.001", "205", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.1.001", "209", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.1.001", "290", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "210", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "213", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "214", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "219", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "230", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "231", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "232", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "233", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "237", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "239", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.2.002", "291", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.3.003", "292", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.4.004", "241", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.4.004", "242", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.4.004", "249", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.4.004", "293", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "250", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "251", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "252", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "253", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "254", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "255", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "256", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "257", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "258", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "259", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "297", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.5.005", "298", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.4.004", "294", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.A.4.004", "295", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "310", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "320", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "321", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "322", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "325", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "326", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "327", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "328", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "330", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "340", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "350", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "360", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "365", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "368", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "369", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "390", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "391", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "392", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "393", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "394", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "395", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.1.009", "396", 1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.S.053", "401", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.S.053", "403", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.S.053", "404", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.S.053", "405", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.S.053", "406", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.S.054", "419", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.S.054", "438", -1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.012", "432", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.012", "433", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.012", "434", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.012", "435", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.012", "437", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.011", "441", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.011", "446", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.011", "449", 1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.S.054", "466", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.S.054", "479", -1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.5.016", "480", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.5.016", "567", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.012", "493", 1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.1.046", "499", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.1.046", "529", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "500", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "501", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "505", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "506", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "509", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "521", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "522", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "525", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "528", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "553", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "554", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "556", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "559", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "569", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.6.057", "502", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.6.057", "507", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.3.051", "510", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.3.051", "511", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.3.051", "512", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.3.051", "513", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.3.051", "514", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.049", "524", -1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.3.014", "530", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.3.014", "531", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.3.014", "532", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.3.014", "533", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.3.014", "534", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.3.014", "535", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.3.014", "539", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.3.014", "593", 1),
        ("PGC_PYMES_2008_SITUACION", "PNP.A.8.S.034", "557", -1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.2.S.013", "558", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "541", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "543", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "544", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "546", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "547", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "549", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "565", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "594", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "595", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "596", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "597", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "598", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "599", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.6.017", "571", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.6.017", "573", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.6.017", "574", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.6.017", "575", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.6.017", "576", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "580", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "581", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "582", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "583", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "584", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "585", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "586", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "587", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "588", 1),
        ("PGC_PYMES_2008_SITUACION", "ACT.B.4.015", "589", 1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.048", "527", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.2.S.050", "550", -1),
        ("PGC_PYMES_2008_SITUACION", "PNP.C.4.056", "568", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.1.059", "701", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.1.059", "702", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.1.059", "703", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.1.059", "704", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.1.059", "706", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.1.059", "708", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.1.059", "709", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.2.060", "711", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.2.060", "712", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.2.060", "713", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.2.060", "6930", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.2.060", "7930", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.3.061", "731", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.3.061", "732", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.3.061", "733", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "603", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "606", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "608", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "609", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "611", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "612", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "6931", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "6932", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "6933", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "7931", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "7932", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.4.062", "7933", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.5.063", "741", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.5.063", "747", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.5.063", "751", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.5.063", "753", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.5.063", "759", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.6.064", "641", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.6.064", "643", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.6.064", "644", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.6.064", "645", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.7.065", "632", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.7.065", "633", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.7.065", "636", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.7.065", "639", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.7.065", "651", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.7.065", "659", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.7.065", "695", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.7.065", "7954", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.9.S.068", "745", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.10.069", "7951", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.10.069", "7952", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.10.069", "7955", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.10.069", "7956", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "670", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "672", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "690", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "691", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "692", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "770", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "772", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "790", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "791", -1),
        ("PGC_PYMES_2008_PYG", "PYG.A.11.070", "792", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.13.b.075", "761", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.13.b.075", "762", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.13.b.075", "767", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.14.076", "660", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.14.076", "661", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.14.076", "664", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.14.076", "665", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.15.077", "663", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "667", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "673", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "675", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "696", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "697", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "698", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "699", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "765", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "775", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "796", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "797", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "798", -1),
        ("PGC_PYMES_2008_PYG", "PYG.B.17.079", "799", -1),
        ("PGC_PYMES_2008_PYG", "PYG.C.19.085", "638", -1),
    ];

    /// <summary>Añade las reglas de <see cref="ReglasBalancesPgcPymes"/> que falten en el modelo (por prefijo); las que ya estén no se tocan.</summary>
    public static Migracion ReglasBalancesPgcPymesCompleto { get; } = new(
        "20261213_1210_REGLAS_BALANCES_PGC_PYMES", 261213010,
        "Reglas del modelo de balance para el resto de cuentas del PGC Pymes que no clasificaba (por ejemplo 250 y 759).",
        "contabilidad/balances",
        new PasoPersonalizado(
            "Añadir al modelo PGC Pymes 2008 las reglas del resto de cuentas del plan",
            "INSERT INTO ReglasCuentasBalance (prefijo y nodo por código del modelo, prioridad = longitud del prefijo) si el modelo no tiene regla de ese prefijo: " +
            string.Join(", ", ReglasBalancesPgcPymes.Select(r => $"{r.Modelo}/{r.Nodo}/{r.Prefijo}*{r.Multiplicador}")),
            async (s, _) => await ReglasPresentesAsync(s, ReglasBalancesPgcPymes),
            async (s, _) => await AnadirReglasAsync(s, ReglasBalancesPgcPymes, "PGC Pymes")));

    private static async Task<bool> ReglasPresentesAsync(ISesionDatos s, IEnumerable<(string Modelo, string Nodo, string Prefijo, short Multiplicador)> reglas)
    {
        foreach (var r in reglas)
            if (await ReglaBalanceAsync(s, r.Modelo, r.Prefijo) == 0) return false;
        return true;
    }

    private static async Task AnadirReglasAsync(ISesionDatos s, IEnumerable<(string Modelo, string Nodo, string Prefijo, short Multiplicador)> reglas, string origen)
    {
        foreach (var r in reglas)
        {
            if (await ReglaBalanceAsync(s, r.Modelo, r.Prefijo) > 0) continue;
            var nodo = await s.EscalarAsync(
                "SELECT n.IdNodoBalance FROM NodosBalance AS n INNER JOIN ModelosBalance AS m ON n.IdModeloBalance = m.IdModeloBalance WHERE m.Codigo = ? AND n.Codigo = ?",
                r.Modelo, r.Nodo)
                ?? throw new InvalidOperationException(
                    $"El modelo de balance {r.Modelo} no tiene el nodo {r.Nodo} de la maestra, así que no sé dónde poner las cuentas {r.Prefijo}*. " +
                    "Si se modificó el modelo a mano, añade esa regla en ReglasCuentasBalance o restaura el modelo de la maestra.");
            await s.EjecutarAsync(
                "INSERT INTO ReglasCuentasBalance (IdNodoBalance, TipoCoincidencia, PrefijoCuenta, EsInclusion, Multiplicador, Prioridad, Descripcion) VALUES (?, ?, ?, ?, ?, ?, ?)",
                Convert.ToInt32(nodo, System.Globalization.CultureInfo.InvariantCulture), (byte)2, r.Prefijo, true, r.Multiplicador, (short)r.Prefijo.Length,
                $"Regla de presentación {r.Prefijo}* ({origen})");
        }
    }

    private static async Task<int> ReglaBalanceAsync(ISesionDatos s, string modelo, string prefijo) => Convert.ToInt32(await s.EscalarAsync(
        "SELECT COUNT(*) FROM (ReglasCuentasBalance AS r INNER JOIN NodosBalance AS n ON r.IdNodoBalance = n.IdNodoBalance) INNER JOIN ModelosBalance AS m ON n.IdModeloBalance = m.IdModeloBalance " +
        "WHERE m.Codigo = ? AND r.PrefijoCuenta = ?", modelo, prefijo), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Cambios de deducción de una actividad desde una fecha (contabilidad/procesos/cambio-deduccion-actividad 2026-11-15 19:56):
    /// desde FechaDesde, la actividad deduce como dice Deducible (0 no, 1 por prorrata, 2 al 100 %); antes del primer cambio vale
    /// Actividades.Deducible. Caso que lo origina: el alquiler turístico, 100 % deducible desde el 1/12/2026. Solo estructura, sin datos.
    /// </summary>
    public static Migracion DeduccionActividadFechas { get; } = new(
        "20261115_2000_DEDUCCION_ACTIVIDAD_FECHAS", 261115020,
        "Cambios de deducción de las actividades de IVA a partir de una fecha.",
        "contabilidad/procesos/cambio-deduccion-actividad",
        new CrearTabla("ActividadesDeduccion",
            "CREATE TABLE ActividadesDeduccion (IdActividadDeduccion COUNTER CONSTRAINT PK_ActividadesDeduccion PRIMARY KEY, " +
            "IdActividad LONG NOT NULL CONSTRAINT FK_ActividadesDeduccion_Actividad REFERENCES Actividades (IdActividad), " +
            "FechaDesde DATETIME NOT NULL, Deducible BYTE NOT NULL)"),
        new CrearIndice("ActividadesDeduccion", "UX_ActividadesDeduccion_Fecha",
            "CREATE UNIQUE INDEX UX_ActividadesDeduccion_Fecha ON ActividadesDeduccion (IdActividad, FechaDesde)"))
    {
        Descripciones =
        [
            new("ActividadesDeduccion", null, "Cambios de deducción de una actividad de IVA desde una fecha. Antes del primer cambio vale Actividades.Deducible. Cada factura se clasifica por su fecha de expedición."),
            new("ActividadesDeduccion", "IdActividadDeduccion", "Identificador del cambio."),
            new("ActividadesDeduccion", "IdActividad", "Actividad que cambia."),
            new("ActividadesDeduccion", "FechaDesde", "Primer día en que vale la deducción nueva (sin hora)."),
            new("ActividadesDeduccion", "Deducible", "Deducción desde esa fecha: 0 no deducible, 1 por prorrata, 2 deducible al 100 %."),
        ],
    };

    /// <summary>
    /// Liquidación del IVA por trimestre (contabilidad/procesos/liquidacion-iva 2026-11-16): una fila por ejercicio y trimestre
    /// liquidado, con la prorrata usada, lo calculado desde los libros, lo liquidado (que el operador puede ajustar a lo presentado),
    /// lo compensado de la 4700, el ajuste y su motivo, el asiento y quién lo confirmó. Añade a SociedadesEjercicios las cuatro
    /// cuentas de la liquidación (vacías: 4750000, 4700000, 6341000 y 6391000). Solo estructura, sin datos.
    /// </summary>
    public static Migracion LiquidacionesIva { get; } = new(
        "20261116_1000_LIQUIDACIONES_IVA", 261116010,
        "Liquidaciones del IVA por trimestre y cuentas de la liquidación del ejercicio.",
        "contabilidad/procesos/liquidacion-iva",
        new CrearTabla("LiquidacionesIva",
            "CREATE TABLE LiquidacionesIva (IdLiquidacionIva COUNTER CONSTRAINT PK_LiquidacionesIva PRIMARY KEY, " +
            "IdSociedadEjercicio LONG NOT NULL CONSTRAINT FK_LiquidacionesIva_Ejercicio REFERENCES SociedadesEjercicios (IdSociedadEjercicio), " +
            "Trimestre BYTE NOT NULL, Prorrata DECIMAL(9,6), ResultadoCalculado CURRENCY NOT NULL, ImporteLiquidado CURRENCY NOT NULL, " +
            "Compensado CURRENCY NOT NULL, Ajuste CURRENCY NOT NULL, Motivo TEXT(255), IdAsiento LONG, Operador TEXT(100), FechaHoraConfirmacion DATETIME NOT NULL)"),
        new CrearIndice("LiquidacionesIva", "UX_LiquidacionesIva_Trimestre",
            "CREATE UNIQUE INDEX UX_LiquidacionesIva_Trimestre ON LiquidacionesIva (IdSociedadEjercicio, Trimestre)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaHaciendaAcreedoraIva", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaHaciendaDeudoraIva", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaAjustesNegativosIva", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaAjustesPositivosIva", "TEXT(10)"))
    {
        Descripciones =
        [
            new("LiquidacionesIva", null, "Liquidación del IVA de un trimestre del ejercicio: lo calculado desde los libros, lo liquidado y su asiento (lote contabilidad/procesos/liquidacion-iva)."),
            new("LiquidacionesIva", "IdLiquidacionIva", "Identificador de la liquidación."),
            new("LiquidacionesIva", "IdSociedadEjercicio", "Ejercicio liquidado."),
            new("LiquidacionesIva", "Trimestre", "Trimestre liquidado, de 1 a 4."),
            new("LiquidacionesIva", "Prorrata", "Prorrata provisional usada, en tanto por uno (0,15 = 15 %)."),
            new("LiquidacionesIva", "ResultadoCalculado", "Resultado del 303 calculado desde los libros de IVA: positivo a ingresar, negativo a compensar, antes de compensar trimestres anteriores."),
            new("LiquidacionesIva", "ImporteLiquidado", "Resultado con el que se liquidó: el calculado o el que fijó el operador para ajustarlo a lo presentado."),
            new("LiquidacionesIva", "Compensado", "Crédito de la 4700 de trimestres anteriores aplicado en esta liquidación."),
            new("LiquidacionesIva", "Ajuste", "Línea de ajuste del asiento: positiva a la 6391 (sale a pagar menos), negativa a la 6341 (sale a pagar más)."),
            new("LiquidacionesIva", "Motivo", "Motivo que dio el operador al confirmar (obligatorio con ajuste o en un trimestre cerrado)."),
            new("LiquidacionesIva", "IdAsiento", "Asiento de la liquidación."),
            new("LiquidacionesIva", "Operador", "Operador que confirmó la liquidación."),
            new("LiquidacionesIva", "FechaHoraConfirmacion", "Fecha y hora de la confirmación."),
            new("SociedadesEjercicios", "CuentaHaciendaAcreedoraIva", "Cuenta del IVA a ingresar en la liquidación (vacía: 4750000)."),
            new("SociedadesEjercicios", "CuentaHaciendaDeudoraIva", "Cuenta del IVA a compensar o devolver en la liquidación (vacía: 4700000)."),
            new("SociedadesEjercicios", "CuentaAjustesNegativosIva", "Cuenta del IVA no deducible y de los ajustes a pagar más en la liquidación (vacía: 6341000)."),
            new("SociedadesEjercicios", "CuentaAjustesPositivosIva", "Cuenta de los ajustes a pagar menos en la liquidación (vacía: 6391000)."),
        ],
    };

    /// <summary>
    /// Prorrata definitiva del ejercicio (contabilidad/procesos/prorrata 2026-11-17): SociedadesEjercicios.PorcentajeProrrataDefinitiva
    /// (en porcentaje, vacía mientras no se fije; con ella el 303 del 4T lleva la regularización) y la cuenta de la regularización
    /// (vacía: 4729001). Solo estructura, sin datos.
    /// </summary>
    public static Migracion ProrrataDefinitiva { get; } = new(
        "20261117_1100_PRORRATA_DEFINITIVA", 261117011,
        "Prorrata definitiva del ejercicio y cuenta de su regularización.",
        "contabilidad/procesos/prorrata",
        new AnadirColumna("SociedadesEjercicios", "PorcentajeProrrataDefinitiva", "DECIMAL(9,4)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaRegularizacionProrrata", "TEXT(10)"))
    {
        Descripciones =
        [
            new("SociedadesEjercicios", "PorcentajeProrrataDefinitiva", "Prorrata definitiva del ejercicio en porcentaje (20 = 20 %), la que se regulariza en el 4T; vacía mientras no se fije. Se copia como prorrata del año anterior del ejercicio siguiente."),
            new("SociedadesEjercicios", "CuentaRegularizacionProrrata", "Cuenta de la regularización anual de la prorrata (vacía: 4729001); la salda la liquidación del IVA del 4T."),
        ],
    };

    /// <summary>
    /// Impuesto sobre Sociedades del ejercicio (contabilidad/procesos/impuesto-sociedades 2026-11-17): una fila por ejercicio con el
    /// cálculo confirmado (como la hoja de la gestoría) y su asiento, sus líneas de ajuste, los parámetros del IS en SociedadesEjercicios
    /// (tipo general, tramo reducido, bonificación por alquiler de viviendas, prefijos de posibles ajustes y cuentas), la marca
    /// Actividades.BonificacionIS, lo deducido de cada 473, las cifras importadas de los datos fiscales de la AEAT y la dirección de la
    /// Sede para descargarlos (Configuracion.UrlDatosFiscalesIS). Solo estructura, sin datos.
    /// </summary>
    public static Migracion ImpuestoSociedades { get; } = new(
        "20261117_1200_IMPUESTO_SOCIEDADES", 261117012,
        "Impuesto sobre Sociedades del ejercicio: cálculo confirmado, ajustes, retenciones, datos fiscales de la AEAT, parámetros y cuentas.",
        "contabilidad/procesos/impuesto-sociedades",
        new CrearTabla("ImpuestosSociedades",
            "CREATE TABLE ImpuestosSociedades (IdImpuestoSociedades COUNTER CONSTRAINT PK_ImpuestosSociedades PRIMARY KEY, " +
            "IdSociedadEjercicio LONG NOT NULL CONSTRAINT FK_ImpuestosSociedades_Ejercicio REFERENCES SociedadesEjercicios (IdSociedadEjercicio), " +
            "ResultadoContable CURRENCY NOT NULL, AjustesAumentos CURRENCY NOT NULL, AjustesDisminuciones CURRENCY NOT NULL, BasesNegativas CURRENCY NOT NULL, " +
            "BaseImponible CURRENCY NOT NULL, TipoGeneral DECIMAL(9,4) NOT NULL, LimiteTramoReducido CURRENCY, TipoTramoReducido DECIMAL(9,4), " +
            "CuotaIntegra CURRENCY NOT NULL, Bonificaciones CURRENCY NOT NULL, Deducciones CURRENCY NOT NULL, CuotaCalculada CURRENCY NOT NULL, " +
            "CuotaLiquida CURRENCY NOT NULL, Retenciones CURRENCY NOT NULL, CreditoPerdidas CURRENCY NOT NULL, Resultado CURRENCY NOT NULL, " +
            "Motivo TEXT(255), IdAsiento LONG, Operador TEXT(100), FechaHoraConfirmacion DATETIME NOT NULL, SaldoRetenciones CURRENCY NOT NULL, " +
            "BasesNegativasAeat CURRENCY, ResultadoPresentadoAeat CURRENCY, RentaViviendas CURRENCY NOT NULL, RentaViviendasCalculada CURRENCY NOT NULL)"),
        new CrearIndice("ImpuestosSociedades", "UX_ImpuestosSociedades_Ejercicio",
            "CREATE UNIQUE INDEX UX_ImpuestosSociedades_Ejercicio ON ImpuestosSociedades (IdSociedadEjercicio)"),
        new CrearTabla("ImpuestosSociedadesAjustes",
            "CREATE TABLE ImpuestosSociedadesAjustes (IdImpuestoSociedadesAjuste COUNTER CONSTRAINT PK_ImpuestosSociedadesAjustes PRIMARY KEY, " +
            "IdImpuestoSociedades LONG NOT NULL CONSTRAINT FK_ImpuestosSociedadesAjustes_Impuesto REFERENCES ImpuestosSociedades (IdImpuestoSociedades), " +
            "Orden LONG NOT NULL, Temporal YESNO NOT NULL, Aumento YESNO NOT NULL, Descripcion TEXT(255) NOT NULL, Cuenta TEXT(10), Importe CURRENCY NOT NULL)"),
        new CrearIndice("ImpuestosSociedadesAjustes", "IX_ImpuestosSociedadesAjustes_Impuesto",
            "CREATE INDEX IX_ImpuestosSociedadesAjustes_Impuesto ON ImpuestosSociedadesAjustes (IdImpuestoSociedades, Orden)"),
        new CrearTabla("ImpuestosSociedadesRetenciones",
            "CREATE TABLE ImpuestosSociedadesRetenciones (IdImpuestoSociedadesRetencion COUNTER CONSTRAINT PK_ImpuestosSociedadesRetenciones PRIMARY KEY, " +
            "IdImpuestoSociedades LONG NOT NULL CONSTRAINT FK_ImpuestosSociedadesRetenciones_Impuesto REFERENCES ImpuestosSociedades (IdImpuestoSociedades), " +
            "Clave TEXT(80) NOT NULL, Pagador TEXT(120) NOT NULL, Nif TEXT(20), Cuenta TEXT(10), Hacienda CURRENCY, Contable CURRENCY NOT NULL, Propuesto CURRENCY NOT NULL, " +
            "Valor CURRENCY NOT NULL, Escrito YESNO NOT NULL, Justificacion TEXT(255))"),
        new CrearIndice("ImpuestosSociedadesRetenciones", "IX_ImpuestosSociedadesRetenciones_Impuesto",
            "CREATE INDEX IX_ImpuestosSociedadesRetenciones_Impuesto ON ImpuestosSociedadesRetenciones (IdImpuestoSociedades, Clave)"),
        new CrearTabla("ImpuestosSociedadesDatosAeat",
            "CREATE TABLE ImpuestosSociedadesDatosAeat (IdImpuestoSociedadesDatoAeat COUNTER CONSTRAINT PK_ImpuestosSociedadesDatosAeat PRIMARY KEY, " +
            "IdImpuestoSociedades LONG NOT NULL CONSTRAINT FK_ImpuestosSociedadesDatosAeat_Impuesto REFERENCES ImpuestosSociedades (IdImpuestoSociedades), " +
            "Orden LONG NOT NULL, Modelo TEXT(10) NOT NULL, Nif TEXT(20), Nombre TEXT(120) NOT NULL, Importe CURRENCY NOT NULL, Cuenta TEXT(10))"),
        new CrearIndice("ImpuestosSociedadesDatosAeat", "IX_ImpuestosSociedadesDatosAeat_Impuesto",
            "CREATE INDEX IX_ImpuestosSociedadesDatosAeat_Impuesto ON ImpuestosSociedadesDatosAeat (IdImpuestoSociedades, Orden)"),
        new AnadirColumna("Configuracion", "UrlDatosFiscalesIS", "TEXT(255)"),
        new AnadirColumna("SociedadesEjercicios", "TipoImpuestoSociedades", "DECIMAL(9,4)"),
        new AnadirColumna("SociedadesEjercicios", "LimiteTramoReducidoIS", "CURRENCY"),
        new AnadirColumna("SociedadesEjercicios", "TipoTramoReducidoIS", "DECIMAL(9,4)"),
        new AnadirColumna("SociedadesEjercicios", "BonificacionViviendasIS", "DECIMAL(9,4)"),
        new AnadirColumna("SociedadesEjercicios", "PrefijosAjustesIS", "TEXT(255)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaImpuestoSociedades", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaHaciendaAcreedoraIS", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaHaciendaDeudoraIS", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaCreditoPerdidasIS", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaImpuestoDiferidoIS", "TEXT(10)"),
        new AnadirColumna("Actividades", "BonificacionIS", "YESNO"))
    {
        Descripciones =
        [
            new("ImpuestosSociedades", null, "Impuesto sobre Sociedades confirmado de un ejercicio: el cálculo (como la hoja de la gestoría) y su asiento (lote contabilidad/procesos/impuesto-sociedades)."),
            new("ImpuestosSociedades", "IdImpuestoSociedades", "Identificador del cálculo."),
            new("ImpuestosSociedades", "IdSociedadEjercicio", "Ejercicio del impuesto (uno por ejercicio)."),
            new("ImpuestosSociedades", "ResultadoContable", "Resultado contable antes del impuesto: grupos 6 y 7 sin las 630, 633 y 638, sin regularización ni cierre (positivo, beneficio)."),
            new("ImpuestosSociedades", "AjustesAumentos", "Suma de los ajustes (permanentes y temporales) que aumentan el resultado."),
            new("ImpuestosSociedades", "AjustesDisminuciones", "Suma de los ajustes (permanentes y temporales) que lo disminuyen."),
            new("ImpuestosSociedades", "BasesNegativas", "Compensación de bases imponibles negativas de ejercicios anteriores."),
            new("ImpuestosSociedades", "BaseImponible", "Base imponible: resultado + aumentos − disminuciones − bases negativas (negativa si hay pérdida fiscal)."),
            new("ImpuestosSociedades", "TipoGeneral", "Tipo general aplicado, en porcentaje (25 = 25 %)."),
            new("ImpuestosSociedades", "LimiteTramoReducido", "Base hasta la que se aplicó el tipo reducido; vacía sin tramo."),
            new("ImpuestosSociedades", "TipoTramoReducido", "Tipo del tramo reducido, en porcentaje; vacío sin tramo."),
            new("ImpuestosSociedades", "CuotaIntegra", "Cuota íntegra: la base por los tipos de sus tramos (0 si la base no es positiva)."),
            new("ImpuestosSociedades", "Bonificaciones", "Bonificaciones aplicadas (la del alquiler de viviendas)."),
            new("ImpuestosSociedades", "Deducciones", "Deducciones aplicadas (doble imposición, inversión…)."),
            new("ImpuestosSociedades", "CuotaCalculada", "Cuota líquida calculada: cuota íntegra − bonificaciones − deducciones, nunca negativa."),
            new("ImpuestosSociedades", "CuotaLiquida", "Cuota líquida contabilizada en la 6300: la calculada o la que fijó el operador."),
            new("ImpuestosSociedades", "Retenciones", "Retenciones y pagos a cuenta deducidos: lo que va al Haber de las 473 (detalle en ImpuestosSociedadesRetenciones)."),
            new("ImpuestosSociedades", "SaldoRetenciones", "Suma de los saldos deudores de las 473 a 31/12 al confirmar; si cambia, el impuesto queda desactualizado."),
            new("ImpuestosSociedades", "BasesNegativasAeat", "Bases negativas pendientes de compensar según los datos fiscales de la AEAT; vacía si no se importaron ni escribieron."),
            new("ImpuestosSociedades", "ResultadoPresentadoAeat", "Resultado de la declaración ya presentada (casilla 621 del modelo 200) según los datos fiscales de la AEAT."),
            new("ImpuestosSociedades", "CreditoPerdidas", "Crédito por pérdidas aplicado (6301 al Debe y 4745 al Haber)."),
            new("ImpuestosSociedades", "Resultado", "Cuota líquida − retenciones: positivo a ingresar (4752), negativo a devolver (4709)."),
            new("ImpuestosSociedades", "Motivo", "Motivo que dio el operador al confirmar (obligatorio si se repite, si la cuota no es la calculada o antes de terminar el ejercicio)."),
            new("ImpuestosSociedades", "IdAsiento", "Asiento del impuesto."),
            new("ImpuestosSociedades", "Operador", "Operador que lo confirmó."),
            new("ImpuestosSociedades", "FechaHoraConfirmacion", "Fecha y hora de la confirmación."),
            new("ImpuestosSociedadesAjustes", null, "Líneas de ajuste al resultado contable de un cálculo del Impuesto sobre Sociedades, como las escribió el operador."),
            new("ImpuestosSociedadesAjustes", "IdImpuestoSociedadesAjuste", "Identificador de la línea."),
            new("ImpuestosSociedadesAjustes", "IdImpuestoSociedades", "Cálculo al que pertenece."),
            new("ImpuestosSociedadesAjustes", "Orden", "Orden de la línea en la pantalla."),
            new("ImpuestosSociedadesAjustes", "Temporal", "Sí: ajuste temporal; no: permanente."),
            new("ImpuestosSociedadesAjustes", "Aumento", "Sí: aumenta el resultado; no: lo disminuye."),
            new("ImpuestosSociedadesAjustes", "Descripcion", "Texto del ajuste (por ejemplo «Multas y sanciones» o «Ajuste art. 21.3»)."),
            new("ImpuestosSociedadesAjustes", "Cuenta", "Cuenta de la que sale, si se añadió desde los posibles ajustes."),
            new("ImpuestosSociedadesAjustes", "Importe", "Importe del ajuste, positivo."),
            new("ImpuestosSociedadesRetenciones", null, "Contraste de retenciones de un cálculo del Impuesto sobre Sociedades: por pagador, Hacienda frente a contabilidad y el valor usado."),
            new("ImpuestosSociedadesRetenciones", "IdImpuestoSociedadesRetencion", "Identificador de la línea."),
            new("ImpuestosSociedadesRetenciones", "IdImpuestoSociedades", "Cálculo al que pertenece."),
            new("ImpuestosSociedadesRetenciones", "Clave", "Clave de la fila: «cuenta|NIF o pagador» si la contabilidad la tiene, «AEAT|modelo|pagador» si solo la conoce Hacienda."),
            new("ImpuestosSociedadesRetenciones", "Pagador", "Pagador (o la 473 si sus apuntes no tienen pagador)."),
            new("ImpuestosSociedadesRetenciones", "Nif", "NIF del pagador, si se conoce."),
            new("ImpuestosSociedadesRetenciones", "Cuenta", "Subcuenta 473 a cuyo Haber va el valor; vacía si no se eligió."),
            new("ImpuestosSociedadesRetenciones", "Hacienda", "Lo que dicen los datos fiscales de la AEAT; vacío sin datos fiscales."),
            new("ImpuestosSociedadesRetenciones", "Contable", "Lo contabilizado en la 473 para ese pagador (Debe − Haber de sus apuntes)."),
            new("ImpuestosSociedadesRetenciones", "Propuesto", "Lo propuesto: lo de Hacienda o, sin datos fiscales, lo contabilizado."),
            new("ImpuestosSociedadesRetenciones", "Valor", "Valor usado en el IS (Haber de la 473 en el asiento); lo que no se usa se queda en la cuenta."),
            new("ImpuestosSociedadesRetenciones", "Escrito", "Sí si el operador escribió o copió el valor en lugar del propuesto."),
            new("ImpuestosSociedadesRetenciones", "Justificacion", "Por qué el valor no es el de Hacienda (por ejemplo, el certificado del pagador)."),
            new("ImpuestosSociedades", "RentaViviendas", "Renta de viviendas aplicada en la bonificación (la calculada o la escrita)."),
            new("ImpuestosSociedades", "RentaViviendasCalculada", "Renta de viviendas calculada: ingresos − gastos directos − indirectos en proporción a los ingresos ordinarios."),
            new("ImpuestosSociedadesDatosAeat", null, "Retenciones y pagos a cuenta de los datos fiscales de la AEAT usados en un cálculo del Impuesto sobre Sociedades (sin el fichero)."),
            new("ImpuestosSociedadesDatosAeat", "IdImpuestoSociedadesDatoAeat", "Identificador de la línea."),
            new("ImpuestosSociedadesDatosAeat", "IdImpuestoSociedades", "Cálculo al que pertenece."),
            new("ImpuestosSociedadesDatosAeat", "Orden", "Orden de la línea."),
            new("ImpuestosSociedadesDatosAeat", "Modelo", "Modelo que la informa: 202 (pago fraccionado), 193 (capital mobiliario), 180 (alquiler de locales)…"),
            new("ImpuestosSociedadesDatosAeat", "Nif", "NIF del pagador, si lo trae."),
            new("ImpuestosSociedadesDatosAeat", "Nombre", "Nombre del pagador o concepto."),
            new("ImpuestosSociedadesDatosAeat", "Importe", "Retención o pago a cuenta según la AEAT."),
            new("ImpuestosSociedadesDatosAeat", "Cuenta", "Subcuenta 473 a la que corresponde; vacía si está sin asignar (no se deduce)."),
            new("Configuracion", "UrlDatosFiscalesIS", "Página de la Sede de la AEAT con el enlace a los datos fiscales del Impuesto sobre Sociedades (vacía: la de siempre)."),
            new("SociedadesEjercicios", "TipoImpuestoSociedades", "Tipo general del Impuesto sobre Sociedades del ejercicio, en porcentaje (vacío: 25 %)."),
            new("SociedadesEjercicios", "LimiteTramoReducidoIS", "Base imponible hasta la que se aplica el tipo reducido del IS (vacía: sin tramo, todo al general)."),
            new("SociedadesEjercicios", "TipoTramoReducidoIS", "Tipo del tramo reducido del IS, en porcentaje."),
            new("SociedadesEjercicios", "BonificacionViviendasIS", "Bonificación del IS por alquiler de viviendas, en porcentaje de la cuota que les corresponde (vacía: sin bonificación)."),
            new("SociedadesEjercicios", "PrefijosAjustesIS", "Prefijos de las cuentas que se listan como posibles ajustes fiscales del IS, separados por comas (vacío: 678, 669, 778, 760, 766, 666)."),
            new("SociedadesEjercicios", "CuentaImpuestoSociedades", "Cuenta del gasto por impuesto corriente (vacía: 6300000)."),
            new("SociedadesEjercicios", "CuentaHaciendaAcreedoraIS", "Cuenta del IS a ingresar (vacía: 4752000)."),
            new("SociedadesEjercicios", "CuentaHaciendaDeudoraIS", "Cuenta del IS a devolver (vacía: 4709000)."),
            new("SociedadesEjercicios", "CuentaCreditoPerdidasIS", "Cuenta del crédito por pérdidas a compensar (vacía: 4745000)."),
            new("SociedadesEjercicios", "CuentaImpuestoDiferidoIS", "Cuenta del gasto por impuesto diferido al aplicar el crédito por pérdidas (vacía: 6301000)."),
            new("Actividades", "BonificacionIS", "Sus rentas tienen la bonificación del Impuesto sobre Sociedades por alquiler de viviendas; su renta neta propone la bonificación."),
        ],
    };

    /// <summary>
    /// Cuenta de resultados del ejercicio (contabilidad/procesos/cierre-ejercicio 2026-11-17): SociedadesEjercicios.CuentaResultadoEjercicio,
    /// la subcuenta contra la que la regularización salda los grupos 6 y 7 (vacía: 1290000). Solo estructura, sin datos.
    /// </summary>
    public static Migracion CuentaResultadoEjercicio { get; } = new(
        "20261117_1500_CUENTA_RESULTADO_EJERCICIO", 261117015,
        "Cuenta de resultados del ejercicio, la de la regularización del cierre.",
        "contabilidad/procesos/cierre-ejercicio",
        new AnadirColumna("SociedadesEjercicios", "CuentaResultadoEjercicio", "TEXT(10)"))
    {
        Descripciones =
        [
            new("SociedadesEjercicios", "CuentaResultadoEjercicio", "Subcuenta del resultado del ejercicio: la regularización del cierre salda contra ella los grupos 6 y 7 (vacía: 1290000)."),
        ],
    };

    private static PasoPersonalizado RelacionActividad()
    {
        const string sql = "ALTER TABLE CentrosCoste ADD CONSTRAINT FK_CentrosCoste_Actividad FOREIGN KEY (IdActividad) REFERENCES Actividades (IdActividad)";
        return new PasoPersonalizado("Relacionar CentrosCoste.IdActividad con Actividades", sql,
            (_, e) => Task.FromResult(MigracionesOrganizacion.TieneRelacion(e, "CentrosCoste", "FK_CentrosCoste_Actividad")),
            (s, _) => s.EjecutarAsync(sql));
    }

    /// <summary>
    /// Presentación de modelos a la AEAT (contabilidad/modelos-tributarios/presentacion y modelo-303 2026-11-17): una fila por
    /// presentación aceptada, con su entorno (pruebas o producción), CSV, expediente, justificante, forma de pago, importe, resultado
    /// del modelo, presentador, operador, el fichero enviado, la respuesta de la AEAT con sus avisos, el justificante de la anterior si es
    /// una rectificativa y el PDF justificante archivado. Añade la cuenta de domiciliación de la sociedad (Sociedades.IbanDomiciliacion,
    /// organizacion/sociedades-ejercicios). Solo estructura, sin datos.
    /// </summary>
    public static Migracion PresentacionesAeat { get; } = new(
        "20261117_1530_PRESENTACIONES_AEAT", 261117016,
        "Presentaciones de modelos a la AEAT y cuenta de domiciliación de la sociedad.",
        "contabilidad/modelos-tributarios/presentacion",
        new CrearTabla("PresentacionesAeat",
            "CREATE TABLE PresentacionesAeat (IdPresentacionAeat COUNTER CONSTRAINT PK_PresentacionesAeat PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL CONSTRAINT FK_PresentacionesAeat_Sociedad REFERENCES Sociedades (IdSociedad), " +
            "Modelo TEXT(3) NOT NULL, Ejercicio SHORT NOT NULL, Periodo TEXT(2) NOT NULL, Entorno TEXT(10) NOT NULL, FechaHora DATETIME NOT NULL, " +
            "Csv TEXT(16) NOT NULL, Expediente TEXT(25), Justificante TEXT(13) NOT NULL, ComplementariaDe TEXT(13), FormaPago TEXT(1), " +
            "Importe CURRENCY NOT NULL, Resultado CURRENCY NOT NULL, NifPresentador TEXT(9), Presentador TEXT(120), Operador TEXT(100), " +
            "Fichero LONGTEXT NOT NULL, Respuesta LONGTEXT, Avisos LONGTEXT, UrlPdf TEXT(255), RutaPdf TEXT(255))"),
        new CrearIndice("PresentacionesAeat", "IX_PresentacionesAeat_Periodo",
            "CREATE INDEX IX_PresentacionesAeat_Periodo ON PresentacionesAeat (IdSociedad, Modelo, Ejercicio, Periodo)"),
        new AnadirColumna("Sociedades", "IbanDomiciliacion", "TEXT(34)"))
    {
        Descripciones =
        [
            new("PresentacionesAeat", null, "Modelo presentado a la AEAT desde el programa: la respuesta aceptada (CSV, justificante) y su PDF (contabilidad/modelos-tributarios/presentacion)."),
            new("PresentacionesAeat", "IdPresentacionAeat", "Identificador de la presentación."),
            new("PresentacionesAeat", "IdSociedad", "Sociedad declarante."),
            new("PresentacionesAeat", "Modelo", "Modelo presentado (303, 390, 111…)."),
            new("PresentacionesAeat", "Ejercicio", "Ejercicio de devengo."),
            new("PresentacionesAeat", "Periodo", "Periodo como lo escribe la AEAT: 1T a 4T, 01 a 12 o 0A."),
            new("PresentacionesAeat", "Entorno", "PRUEBAS (entorno de pruebas de la AEAT, sin efectos) o PRODUCCION, el de la BD."),
            new("PresentacionesAeat", "FechaHora", "Fecha y hora de la presentación según la AEAT."),
            new("PresentacionesAeat", "Csv", "Código seguro de verificación de la declaración."),
            new("PresentacionesAeat", "Expediente", "Número de expediente de la AEAT."),
            new("PresentacionesAeat", "Justificante", "Número de justificante de la declaración (13 cifras)."),
            new("PresentacionesAeat", "ComplementariaDe", "En una rectificativa (complementaria), el justificante de la declaración anterior."),
            new("PresentacionesAeat", "FormaPago", "Forma de pago según la AEAT: U domiciliación, I ingreso con NRC, C a compensar, N sin resultado…"),
            new("PresentacionesAeat", "Importe", "Importe a ingresar según la AEAT (0 si no sale a ingresar)."),
            new("PresentacionesAeat", "Resultado", "Resultado del modelo que se liquida en la contabilidad (en el 303, la casilla 66, antes de compensar)."),
            new("PresentacionesAeat", "NifPresentador", "NIF del presentador (el titular del certificado)."),
            new("PresentacionesAeat", "Presentador", "Nombre del presentador (el titular del certificado)."),
            new("PresentacionesAeat", "Operador", "Operador del programa que dio la conformidad y presentó."),
            new("PresentacionesAeat", "Fichero", "Fichero enviado, con el diseño de registro del modelo."),
            new("PresentacionesAeat", "Respuesta", "Respuesta JSON de la AEAT."),
            new("PresentacionesAeat", "Avisos", "Avisos y advertencias de la AEAT, uno por línea."),
            new("PresentacionesAeat", "UrlPdf", "Dirección de descarga del PDF justificante que dio la AEAT."),
            new("PresentacionesAeat", "RutaPdf", "PDF justificante archivado en la carpeta de documentos de la empresa (vacío si no se pudo descargar)."),
            new("Sociedades", "IbanDomiciliacion", "IBAN de la cuenta en que se domicilian las autoliquidaciones que salen a ingresar (303 y demás modelos)."),
        ],
    };

    /// <summary>
    /// Facturas pendientes de recibir (contabilidad/procesos/facturas-pendientes-recibir 2026-11-17): los tres parámetros del ejercicio,
    /// la cuenta de facturas pendientes de recibir (vacía: 4009000), la cuenta de gasto por defecto de los proveedores sin cuenta de
    /// gasto (vacía: 6299000) y el tipo de IVA supuesto de los que no tienen facturas (vacío: 21 %), y la tabla
    /// FacturasPendientesAjustes con lo que el operador excluye o cambia a mano en la propuesta. Solo estructura, sin datos.
    /// </summary>
    public static Migracion FacturasPendientesRecibir { get; } = new(
        "20261117_1700_FACTURAS_PENDIENTES_RECIBIR", 261117017,
        "Parámetros del ejercicio de las facturas pendientes de recibir y ajustes manuales de su propuesta.",
        "contabilidad/procesos/facturas-pendientes-recibir",
        new AnadirColumna("SociedadesEjercicios", "CuentaFacturasPendientesRecibir", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaGastoFacturasPendientes", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "TipoIvaFacturasPendientes", "DECIMAL(9,4)"),
        new CrearTabla("FacturasPendientesAjustes",
            "CREATE TABLE FacturasPendientesAjustes (IdFacturaPendienteAjuste COUNTER CONSTRAINT PK_FacturasPendientesAjustes PRIMARY KEY, " +
            "IdSociedadEjercicio LONG NOT NULL CONSTRAINT FK_FacturasPendientesAjustes_Ejercicio REFERENCES SociedadesEjercicios (IdSociedadEjercicio), " +
            "CuentaProveedor TEXT(30) NOT NULL, Excluido YESNO NOT NULL, BaseManual CURRENCY, Operador TEXT(100), FechaHora DATETIME NOT NULL)"),
        new CrearIndice("FacturasPendientesAjustes", "UX_FacturasPendientesAjustes_Cuenta",
            "CREATE UNIQUE INDEX UX_FacturasPendientesAjustes_Cuenta ON FacturasPendientesAjustes (IdSociedadEjercicio, CuentaProveedor)"))
    {
        Descripciones =
        [
            new("SociedadesEjercicios", "CuentaFacturasPendientesRecibir", "Cuenta de facturas pendientes de recibir: recibe al Haber el gasto supuesto a 31/12 y se salda el 1/1 del siguiente (vacía: 4009000)."),
            new("SociedadesEjercicios", "CuentaGastoFacturasPendientes", "Cuenta de gasto de las facturas pendientes de recibir de los proveedores sin cuenta de gasto por defecto ni facturas (vacía: 6299000)."),
            new("SociedadesEjercicios", "TipoIvaFacturasPendientes", "Tipo de IVA, en porcentaje, con que se saca la base de un proveedor sin facturas: saldo / (1 + tipo) (vacío: 21 %)."),
            new("FacturasPendientesAjustes", null, "Lo que el operador cambió a mano en la propuesta de facturas pendientes de recibir de un ejercicio: proveedores excluidos y bases escritas."),
            new("FacturasPendientesAjustes", "IdFacturaPendienteAjuste", "Identificador del ajuste."),
            new("FacturasPendientesAjustes", "IdSociedadEjercicio", "Ejercicio de la propuesta."),
            new("FacturasPendientesAjustes", "CuentaProveedor", "Subcuenta del proveedor o acreedor (40 o 41) a la que se refiere."),
            new("FacturasPendientesAjustes", "Excluido", "Sí: el proveedor no entra en la provisión aunque cumpla las condiciones."),
            new("FacturasPendientesAjustes", "BaseManual", "Base escrita a mano en lugar de la calculada; vacía: la calculada."),
            new("FacturasPendientesAjustes", "Operador", "Operador que hizo el cambio."),
            new("FacturasPendientesAjustes", "FechaHora", "Fecha y hora del cambio."),
        ],
    };

    /// <summary>
    /// Amortización de activos (contabilidad/procesos/amortizacion-de-activos 2026-11-17 17:59): la periodicidad del asiento de amortización
    /// del ejercicio (ANUAL, TRIMESTRAL o MENSUAL; vacía, anual) y la tabla AmortizacionExclusiones con los activos que el operador deja
    /// fuera de la propuesta del ejercicio. Solo estructura, sin datos.
    /// </summary>
    public static Migracion AmortizacionActivos { get; } = new(
        "20261117_1800_AMORTIZACION_ACTIVOS", 261117018,
        "Periodicidad de la amortización del ejercicio y activos excluidos de su propuesta.",
        "contabilidad/procesos/amortizacion-de-activos",
        new AnadirColumna("SociedadesEjercicios", "PeriodicidadAmortizacion", "TEXT(12)"),
        new CrearTabla("AmortizacionExclusiones",
            "CREATE TABLE AmortizacionExclusiones (IdAmortizacionExclusion COUNTER CONSTRAINT PK_AmortizacionExclusiones PRIMARY KEY, " +
            "IdSociedadEjercicio LONG NOT NULL CONSTRAINT FK_AmortizacionExclusiones_Ejercicio REFERENCES SociedadesEjercicios (IdSociedadEjercicio), " +
            "IdActivo LONG NOT NULL CONSTRAINT FK_AmortizacionExclusiones_Activo REFERENCES Activos (IdActivo), Operador TEXT(100), FechaHora DATETIME NOT NULL)"),
        new CrearIndice("AmortizacionExclusiones", "UX_AmortizacionExclusiones_Activo",
            "CREATE UNIQUE INDEX UX_AmortizacionExclusiones_Activo ON AmortizacionExclusiones (IdSociedadEjercicio, IdActivo)"))
    {
        Descripciones =
        [
            new("SociedadesEjercicios", "PeriodicidadAmortizacion", "Cada cuánto se graba el asiento de amortización de los activos: ANUAL, TRIMESTRAL o MENSUAL (vacía: anual)."),
            new("AmortizacionExclusiones", null, "Activos que el operador deja fuera de la propuesta de amortización de un ejercicio."),
            new("AmortizacionExclusiones", "IdAmortizacionExclusion", "Identificador de la exclusión."),
            new("AmortizacionExclusiones", "IdSociedadEjercicio", "Ejercicio de la propuesta."),
            new("AmortizacionExclusiones", "IdActivo", "Activo excluido: no entra en la amortización de ese ejercicio mientras no se vuelva a marcar."),
            new("AmortizacionExclusiones", "Operador", "Operador que lo excluyó."),
            new("AmortizacionExclusiones", "FechaHora", "Fecha y hora de la exclusión."),
        ],
    };

    /// <summary>
    /// Céntimos residuales (contabilidad/procesos/centimos-residuales 2026-11-17 19:05): el umbral del ejercicio por debajo del cual un saldo
    /// es un céntimo residual (vacío: 1,00 €) y la tabla CentimosResidualesExclusiones con las subcuentas que el operador deja fuera de la
    /// propuesta del ejercicio. Las cuentas de redondeo son las que ya existían (CuentaRedondeoGastos y CuentaRedondeoIngresos). Solo
    /// estructura, sin datos.
    /// </summary>
    public static Migracion CentimosResiduales { get; } = new(
        "20261117_1910_CENTIMOS_RESIDUALES", 261117019,
        "Umbral de los céntimos residuales del ejercicio y subcuentas excluidas de su propuesta.",
        "contabilidad/procesos/centimos-residuales",
        new AnadirColumna("SociedadesEjercicios", "UmbralCentimosResiduales", "CURRENCY"),
        new CrearTabla("CentimosResidualesExclusiones",
            "CREATE TABLE CentimosResidualesExclusiones (IdCentimosResidualesExclusion COUNTER CONSTRAINT PK_CentimosResidualesExclusiones PRIMARY KEY, " +
            "IdSociedadEjercicio LONG NOT NULL CONSTRAINT FK_CentimosResidualesExclusiones_Ejercicio REFERENCES SociedadesEjercicios (IdSociedadEjercicio), " +
            "CuentaContable TEXT(30) NOT NULL, Operador TEXT(100), FechaHora DATETIME NOT NULL)"),
        new CrearIndice("CentimosResidualesExclusiones", "UX_CentimosResidualesExclusiones_Cuenta",
            "CREATE UNIQUE INDEX UX_CentimosResidualesExclusiones_Cuenta ON CentimosResidualesExclusiones (IdSociedadEjercicio, CuentaContable)"))
    {
        Descripciones =
        [
            new("SociedadesEjercicios", "UmbralCentimosResiduales", "Saldo, en valor absoluto, por debajo del cual una subcuenta tiene céntimos residuales que se saldan a 31/12 contra las cuentas de redondeo (vacío: 1,00 €). También lo usa el aviso de Inicio."),
            new("CentimosResidualesExclusiones", null, "Subcuentas que el operador deja fuera de la propuesta de céntimos residuales de un ejercicio."),
            new("CentimosResidualesExclusiones", "IdCentimosResidualesExclusion", "Identificador de la exclusión."),
            new("CentimosResidualesExclusiones", "IdSociedadEjercicio", "Ejercicio de la propuesta."),
            new("CentimosResidualesExclusiones", "CuentaContable", "Subcuenta excluida: no se salda en ese ejercicio mientras no se vuelva a marcar."),
            new("CentimosResidualesExclusiones", "Operador", "Operador que la excluyó."),
            new("CentimosResidualesExclusiones", "FechaHora", "Fecha y hora de la exclusión."),
        ],
    };

    /// <summary>Textos de la memoria de las cuentas anuales (contabilidad/procesos/cuentas-anuales): uno por ejercicio y apartado.</summary>
    public static Migracion CuentasAnualesMemoria { get; } = new(
        "20261123_1500_CUENTAS_ANUALES_MEMORIA", 261123151,
        "Textos de la memoria de las cuentas anuales que escribe el operador, por ejercicio y apartado.",
        "contabilidad/procesos/cuentas-anuales",
        new CrearTabla("CuentasAnualesMemoria",
            "CREATE TABLE CuentasAnualesMemoria (IdCuentasAnualesMemoria COUNTER CONSTRAINT PK_CuentasAnualesMemoria PRIMARY KEY, " +
            "IdSociedadEjercicio LONG NOT NULL CONSTRAINT FK_CuentasAnualesMemoria_Ejercicio REFERENCES SociedadesEjercicios (IdSociedadEjercicio), " +
            "Apartado TEXT(10) NOT NULL, Texto MEMO NOT NULL, Operador TEXT(100), FechaHora DATETIME NOT NULL)"),
        new CrearIndice("CuentasAnualesMemoria", "UX_CuentasAnualesMemoria_Apartado",
            "CREATE UNIQUE INDEX UX_CuentasAnualesMemoria_Apartado ON CuentasAnualesMemoria (IdSociedadEjercicio, Apartado)"))
    {
        Descripciones =
        [
            new("CuentasAnualesMemoria", null, "Texto de un apartado de la memoria de las cuentas anuales de un ejercicio, escrito o corregido por el operador (sin fila: el texto que propone el programa)."),
            new("CuentasAnualesMemoria", "IdCuentasAnualesMemoria", "Identificador del texto."),
            new("CuentasAnualesMemoria", "IdSociedadEjercicio", "Ejercicio de las cuentas anuales."),
            new("CuentasAnualesMemoria", "Apartado", "Número del apartado de la memoria del modelo pymes (1 a 11)."),
            new("CuentasAnualesMemoria", "Texto", "Texto del apartado."),
            new("CuentasAnualesMemoria", "Operador", "Operador que lo guardó por última vez."),
            new("CuentasAnualesMemoria", "FechaHora", "Fecha y hora en que se guardó por última vez."),
        ],
    };
    /// <summary>
    /// Libro registro de bienes de inversión (contabilidad/procesos/regularizacion-bienes-inversion 2026-11-30): una fila por compra de un
    /// bien de inversión de una actividad en prorrata (o por compra del grupo 2 que el operador marca como «no es bien de inversión», con su
    /// motivo), con los datos de la compra copiados para que sobrevivan a los ejercicios, el porcentaje deducido el año de compra y el
    /// activo al que pertenece; y una fila por bien y ejercicio con lo regularizado en el asiento del 31/12. Solo estructura, sin datos.
    /// </summary>
    public static Migracion BienesInversion { get; } = new(
        "20261130_1000_BIENES_INVERSION", 261130100,
        "Libro registro de bienes de inversión y regularizaciones anuales de su IVA por la prorrata.",
        "contabilidad/procesos/regularizacion-bienes-inversion",
        new CrearTabla("BienesInversion",
            "CREATE TABLE BienesInversion (IdBienInversion COUNTER CONSTRAINT PK_BienesInversion PRIMARY KEY, " +
            // Sin relación con Sociedades: Access no admite más índices en esa tabla (límite de 32).
            "IdSociedad TEXT(3) NOT NULL, " +
            "IdIVASoportado LONG, IdAsientoCompra LONG, FechaCompra DATETIME NOT NULL, Proveedor TEXT(120), NumeroFactura TEXT(60), " +
            "CuentaContable TEXT(10), IdCentroCoste LONG, Descripcion TEXT(255) NOT NULL, " +
            "IdActivo LONG CONSTRAINT FK_BienesInversion_Activo REFERENCES Activos (IdActivo), " +
            "EsInmueble YESNO NOT NULL, AnoInicioUso SHORT NOT NULL, BaseImponible CURRENCY NOT NULL, CuotaSoportada CURRENCY NOT NULL, " +
            "PorcentajeInicial DECIMAL(9,4) NOT NULL, EsBienInversion YESNO NOT NULL, MotivoExclusion TEXT(255), FechaTransmision DATETIME, " +
            "Operador TEXT(100), FechaHoraAlta DATETIME NOT NULL)"),
        new CrearIndice("BienesInversion", "IX_BienesInversion_Registro",
            "CREATE INDEX IX_BienesInversion_Registro ON BienesInversion (IdSociedad, IdIVASoportado)"),
        new CrearTabla("RegularizacionesBienesInversion",
            "CREATE TABLE RegularizacionesBienesInversion (IdRegularizacionBienInversion COUNTER CONSTRAINT PK_RegularizacionesBienesInversion PRIMARY KEY, " +
            "IdBienInversion LONG NOT NULL CONSTRAINT FK_RegularizacionesBienesInversion_Bien REFERENCES BienesInversion (IdBienInversion), " +
            // Sin relación con SociedadesEjercicios: tampoco admite más índices.
            "IdSociedadEjercicio LONG NOT NULL, " +
            "PorcentajeDefinitivo DECIMAL(9,4) NOT NULL, Importe CURRENCY NOT NULL, IdAsiento LONG)"),
        new CrearIndice("RegularizacionesBienesInversion", "UX_RegularizacionesBienesInversion_Bien",
            "CREATE UNIQUE INDEX UX_RegularizacionesBienesInversion_Bien ON RegularizacionesBienesInversion (IdBienInversion, IdSociedadEjercicio)"))
    {
        Descripciones =
        [
            new("BienesInversion", null, "Libro registro de bienes de inversión (obligatorio con prorrata): una fila por compra de un bien de inversión de una actividad en prorrata, o por compra del grupo 2 marcada como «no es bien de inversión» con su motivo."),
            new("BienesInversion", "IdBienInversion", "Identificador del bien en el libro."),
            new("BienesInversion", "IdSociedad", "Sociedad que compró el bien (sin relación declarada: la tabla Sociedades ya tiene el máximo de índices de Access)."),
            new("BienesInversion", "IdIVASoportado", "Registro del libro de IVA soportado de la compra (sin restricción: el registro puede rehacerse al recontabilizar la factura)."),
            new("BienesInversion", "IdAsientoCompra", "Asiento de la compra."),
            new("BienesInversion", "FechaCompra", "Fecha de expedición de la factura de compra (o, sin ella, la del asiento)."),
            new("BienesInversion", "Proveedor", "Nombre del proveedor, copiado del libro de IVA."),
            new("BienesInversion", "NumeroFactura", "Número de la factura de compra."),
            new("BienesInversion", "CuentaContable", "Cuenta de inmovilizado (20 a 23) a la que se cargó la compra."),
            new("BienesInversion", "IdCentroCoste", "Centro de coste de la compra: el de las líneas 6391/6341 del asiento de regularización."),
            new("BienesInversion", "Descripcion", "Qué es el bien (por defecto, la cuenta de inmovilizado y el proveedor)."),
            new("BienesInversion", "IdActivo", "Activo de la pantalla Activos al que pertenece, si lo tiene."),
            new("BienesInversion", "EsInmueble", "Es un inmueble: se regulariza durante 10 años en vez de 5 (art. 107 LIVA)."),
            new("BienesInversion", "AnoInicioUso", "Año en que se empezó a usar el bien, el primero de su periodo de regularización: el de compra o uno posterior (entonces se regularizan los 5 o 10 años desde él, art. 107 LIVA)."),
            new("BienesInversion", "BaseImponible", "Base imponible de la compra."),
            new("BienesInversion", "CuotaSoportada", "IVA soportado de la compra."),
            new("BienesInversion", "PorcentajeInicial", "Prorrata con la que se dedujo el IVA el año de compra, en porcentaje (14 = 14 %): la definitiva de ese año, corregible."),
            new("BienesInversion", "EsBienInversion", "Falso si el operador la marcó como «no es bien de inversión» (un servicio, menos de 3.005,06 €…): no se regulariza."),
            new("BienesInversion", "MotivoExclusion", "Por qué no es un bien de inversión, cuando no lo es."),
            new("BienesInversion", "FechaTransmision", "Fecha de venta o baja del bien: desde ese año ya no tiene regularización anual (la venta lleva su regularización única, art. 110 LIVA)."),
            new("BienesInversion", "Operador", "Operador que lo dio de alta o lo cambió por última vez."),
            new("BienesInversion", "FechaHoraAlta", "Fecha y hora del alta en el libro."),
            new("RegularizacionesBienesInversion", null, "Lo regularizado de cada bien de inversión en el asiento del 31/12 de un ejercicio (casilla 43 del 303 del 4T) o en el de su venta (casilla 43 del trimestre de la venta)."),
            new("RegularizacionesBienesInversion", "IdRegularizacionBienInversion", "Identificador de la regularización."),
            new("RegularizacionesBienesInversion", "IdBienInversion", "Bien regularizado."),
            new("RegularizacionesBienesInversion", "IdSociedadEjercicio", "Ejercicio de la regularización (sin relación declarada: SociedadesEjercicios ya tiene el máximo de índices de Access)."),
            new("RegularizacionesBienesInversion", "PorcentajeDefinitivo", "Prorrata definitiva del ejercicio con la que se regularizó, en porcentaje; en una venta, 100 (sujeta) o 0 (exenta)."),
            new("RegularizacionesBienesInversion", "Importe", "Regularización del bien: positiva a favor (más IVA deducible), negativa en contra."),
            new("RegularizacionesBienesInversion", "IdAsiento", "Asiento de la regularización del ejercicio."),
        ],
    };

    /// <summary>
    /// Venta de un bien de inversión dentro de su periodo (contabilidad/procesos/regularizacion-bienes-inversion/venta-bien-inversion, esquema 97):
    /// cómo salió cada bien del libro y la marca de la regularización única de la venta. Solo estructura, sin datos.
    /// </summary>
    public static Migracion VentaBienesInversion { get; } = new(
        "20261203_1800_VENTA_BIENES_INVERSION", 261203180,
        "Libro de bienes de inversión: tipo de salida del bien (venta sujeta, exenta o sin venta) y regularizaciones únicas de las ventas.",
        "contabilidad/procesos/regularizacion-bienes-inversion/venta-bien-inversion",
        new AnadirColumna("BienesInversion", "TipoTransmision", "TEXT(10)"),
        new AnadirColumnaObligatoria("RegularizacionesBienesInversion", "EsVenta", "YESNO", "False"))
    {
        Descripciones =
        [
            new("BienesInversion", "TipoTransmision", "Cómo salió del libro: SUJETA (venta sujeta y no exenta, regulariza al 100 %), EXENTA (al 0 %) o SIN_VENTA (baja sin venta, sin regularizar). Vacía con fecha de transmisión: la baja sin venta de su activo."),
            new("RegularizacionesBienesInversion", "EsVenta", "Sí: regularización única de la venta del bien en su asiento propio (casilla 43 del 303 del trimestre de la venta). No: regularización anual del asiento del 31/12."),
        ],
    };

    /// <summary>
    /// Marca de revisión de los asientos (contabilidad/pantalla-de-asientos 2026-12-04 10:57): revisado (quién y cuándo) o marcado
    /// para revisar (quién, cuándo y nota), y si se cambió a mano después de grabarse. ModificadoAMano arranca a Sí en los manuales
    /// que ya se modificaron y en los automáticos corregidos a mano.
    /// </summary>
    /// <summary>
    /// Plantillas de sistema editables por el administrador (contabilidad/plantillas-asiento/mantenimiento 2026-12-04 19:31): la marca
    /// PlantillasAsiento.CambiadaAMano se pone cuando el administrador guarda una plantilla de sistema desde el mantenimiento, y desde entonces
    /// ninguna carga de un proceso (las líneas de la nómina desde el ERP) ni del catálogo las sustituye. Solo estructura.
    /// </summary>
    public static Migracion PlantillasSistemaEditables { get; } = new(
        "20261204_1940_PLANTILLAS_SISTEMA_EDITABLES", 261204194,
        "Plantillas de asiento: marca de plantilla de sistema cambiada a mano por el administrador, que las cargas de los procesos y del catálogo no pisan.",
        "contabilidad/plantillas-asiento/mantenimiento",
        new AnadirColumna("PlantillasAsiento", "CambiadaAMano", "YESNO"))
    {
        Descripciones =
        [
            new("PlantillasAsiento", "CambiadaAMano", "Sí: el administrador ha cambiado esta plantilla de sistema en el mantenimiento; las cargas de los procesos y del catálogo ya no la sustituyen."),
        ],
    };

    public static Migracion RevisionAsientos { get; } = new(
        "20261204_1100_REVISION_ASIENTOS", 261204110,
        "Asientos: marca de revisión (revisado o marcado para revisar, con su nota) y modificado a mano después de grabarse.",
        "contabilidad/pantalla-de-asientos",
        new AnadirColumna("Asientos", "RevisadoPor", "TEXT(100)"),
        new AnadirColumna("Asientos", "FechaHoraRevisado", "DATETIME"),
        new AnadirColumna("Asientos", "ParaRevisarPor", "TEXT(100)"),
        new AnadirColumna("Asientos", "FechaHoraParaRevisar", "DATETIME"),
        new AnadirColumna("Asientos", "NotaParaRevisar", "TEXT(255)"),
        new PasoPersonalizado(
            "Añadir Asientos.ModificadoAMano y marcar los manuales ya modificados y los automáticos corregidos a mano",
            "ALTER TABLE [Asientos] ADD COLUMN [ModificadoAMano] YESNO DEFAULT False; " +
            "UPDATE [Asientos] SET [ModificadoAMano] = True WHERE (EsAutomatico = False AND FechaHoraModificacion IS NOT NULL) OR CorregidoAMano = True; " +
            "UPDATE [Asientos] SET [ModificadoAMano] = False WHERE [ModificadoAMano] IS NULL; ALTER TABLE [Asientos] ALTER COLUMN [ModificadoAMano] YESNO NOT NULL DEFAULT False",
            (_, e) => Task.FromResult(e.Tabla("Asientos")?.Columna("ModificadoAMano") is { AdmiteNulos: false }),
            async (s, _) =>
            {
                if (!s.LeerEsquema().ExisteColumna("Asientos", "ModificadoAMano"))
                {
                    await s.EjecutarAsync("ALTER TABLE [Asientos] ADD COLUMN [ModificadoAMano] YESNO DEFAULT False");
                    await s.EjecutarAsync("UPDATE [Asientos] SET [ModificadoAMano] = True WHERE (EsAutomatico = False AND FechaHoraModificacion IS NOT NULL) OR CorregidoAMano = True");
                }
                await s.EjecutarAsync("UPDATE [Asientos] SET [ModificadoAMano] = False WHERE [ModificadoAMano] IS NULL");
                await s.EjecutarAsync("ALTER TABLE [Asientos] ALTER COLUMN [ModificadoAMano] YESNO NOT NULL DEFAULT False");
            }))
    {
        Descripciones =
        [
            new("Asientos", "RevisadoPor", "Operador que marcó el asiento como revisado (pantalla Asientos, F4). Vacío: sin la marca. Cualquier cambio del asiento la quita."),
            new("Asientos", "FechaHoraRevisado", "Cuándo se marcó como revisado. Marcarlo no cambia la versión ni la fecha de modificación."),
            new("Asientos", "ParaRevisarPor", "Operador que lo marcó para revisar. Vacío: sin la marca. Marcarlo como revisado la quita."),
            new("Asientos", "FechaHoraParaRevisar", "Cuándo se marcó para revisar."),
            new("Asientos", "NotaParaRevisar", "Nota opcional de «Marcar para revisar…»: qué hay que mirar."),
            new("Asientos", "ModificadoAMano", "Sí: alguien lo cambió a mano después de grabarlo (modificar, corregir, cambiar cuenta o datos de apuntes). Regenerarlo desde su proceso lo vuelve a No. Un automático con No y sin CorregidoAMano cuenta como revisado."),
        ],
    };

    /// <summary>
    /// Revisión de las formas de asiento (contabilidad/asientos/analisis-por-tipologia-de-asientos 2026-12-04 18:05): qué formas
    /// (programa + tipología + firma de apuntes por lado y cuenta, al nivel de comparación) están revisadas o marcadas para revisar, quién y
    /// cuándo. No guarda subcuentas: la firma lleva cuentas de 3 o 4 cifras o grupos («6···»).
    /// </summary>
    public static Migracion FormasAsientoRevisadas { get; } = new(
        "20261205_0930_FORMAS_ASIENTO_REVISADAS", 261205093,
        "Tabla FormasAsientoRevisadas: las formas de asiento revisadas o marcadas para revisar en el análisis por tipología.",
        "contabilidad/asientos/analisis-por-tipologia-de-asientos",
        new CrearTabla("FormasAsientoRevisadas",
            "CREATE TABLE FormasAsientoRevisadas (IdFormaAsientoRevisada COUNTER CONSTRAINT PK_FormasAsientoRevisadas PRIMARY KEY, " +
            // Sin relación con Sociedades: Access no admite más índices en esa tabla (límite de 32).
            "IdSociedad TEXT(3) NOT NULL, ClaveForma TEXT(64) NOT NULL, " +
            "Programa TEXT(10) NOT NULL, Tipologia TEXT(200) NOT NULL, Nivel TEXT(4) NOT NULL, Firma LONGTEXT NOT NULL, Estado TEXT(12) NOT NULL, " +
            "Operador TEXT(100) NOT NULL, FechaHora DATETIME NOT NULL, Nota TEXT(255))"),
        new CrearIndice("FormasAsientoRevisadas", "UX_FAR_SociedadClave",
            "CREATE UNIQUE INDEX UX_FAR_SociedadClave ON FormasAsientoRevisadas (IdSociedad, ClaveForma)"))
    {
        Descripciones =
        [
            new("FormasAsientoRevisadas", null, "Formas de asiento revisadas o marcadas para revisar en Contabilidad › Tipologías de asientos: marcar una forma como revisada da por buenos sus asientos y los que vengan con la misma forma."),
            new("FormasAsientoRevisadas", "IdFormaAsientoRevisada", "Identificador autonumérico de la marca."),
            new("FormasAsientoRevisadas", "IdSociedad", "Empresa de la forma: la marca vale para todos sus ejercicios."),
            new("FormasAsientoRevisadas", "ClaveForma", "Huella SHA-256 (hexadecimal) de programa, tipología, nivel y firma: identifica la forma; única en la empresa."),
            new("FormasAsientoRevisadas", "Programa", "Quién generó los asientos de la forma: ProConta o ContaSol (importados)."),
            new("FormasAsientoRevisadas", "Tipologia", "Tipología de la forma («Factura de compra nacional con IVA»…)."),
            new("FormasAsientoRevisadas", "Nivel", "Nivel de comparación con el que se marcó: 4G (4 cifras con los grupos 2, 6 y 7 por grupo), 4 o 3 cifras. La marca solo vale con ese nivel."),
            new("FormasAsientoRevisadas", "Firma", "Lado y cuenta de cada apunte de la forma, en orden fijo («D 6··· · D 4720 · H 4100»); sin los ajustes de redondeo."),
            new("FormasAsientoRevisadas", "Estado", "REVISADA (sus asientos y los futuros de la misma forma quedan revisados) o PARA_REVISAR (con su nota)."),
            new("FormasAsientoRevisadas", "Operador", "Quién puso la marca."),
            new("FormasAsientoRevisadas", "FechaHora", "Cuándo se puso. Una forma de la misma tipología que aparece después de una revisada sale como «Forma nueva»."),
            new("FormasAsientoRevisadas", "Nota", "Nota de «Marcar la forma para revisar…»: qué hay que mirar."),
        ],
    };

    /// <summary>
    /// Nombre comercial en la descripción de las subcuentas (contabilidad/cuenta-contable/buscar-por-nombre-comercial 2026-12-07): las
    /// subcuentas de cliente (430), proveedor (400), acreedor (410) y empleado (465) con la descripción vacía reciben el nombre comercial
    /// de su tercero, para encontrarlas por él en el buscador de subcuentas. Solo rellena descripciones vacías: nunca pisa una escrita.
    /// Desde aquí, el programa la pone al asignar la subcuenta y la sigue al cambiar el nombre comercial. No cambia la estructura.
    /// </summary>
    public static Migracion NombreComercialEnSubcuentas { get; } = new(
        "20261207_1200_NOMBRE_COMERCIAL_SUBCUENTAS", 261207120,
        "Nombre comercial del tercero en la descripción vacía de las subcuentas de sus roles.",
        "contabilidad/cuenta-contable/buscar-por-nombre-comercial",
        new PasoPersonalizado("Poner el nombre comercial en la descripción vacía de las subcuentas de clientes, proveedores, acreedores y empleados",
            "UPDATE CuentasContables SET Descripcion = Terceros.NombreComercial WHERE Descripcion vacía (430, 400, 410, 465)",
            async (s, _) => (await SubcuentasSinNombreComercialAsync(s)).Count == 0,
            async (s, _) =>
            {
                var hechas = new HashSet<int>();
                foreach (var (identidad, texto) in await SubcuentasSinNombreComercialAsync(s))
                    if (hechas.Add(identidad))
                        await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = ? WHERE IdIdentidadContable = ? AND (Descripcion IS NULL OR Trim(Descripcion) = '')",
                            texto, identidad);
            }));

    /// <summary>Subcuentas de roles con la descripción vacía en algún ejercicio cuyo tercero tiene nombre comercial, con ese nombre (hasta 255).</summary>
    private static async Task<IReadOnlyList<(int Identidad, string Texto)>> SubcuentasSinNombreComercialAsync(ISesionDatos s)
    {
        const string vacia = " AND t.NombreComercial IS NOT NULL AND Trim(t.NombreComercial) <> '' AND EXISTS (SELECT 1 FROM CuentasContables AS c " +
            "WHERE c.IdIdentidadContable = x.IdIdentidadContable AND (c.Descripcion IS NULL OR Trim(c.Descripcion) = ''))";
        var r = new List<(int, string)>();
        foreach (var sql in new[]
                 {
                     "SELECT x.IdIdentidadContable, t.NombreComercial FROM (CuentasClientesSociedad AS x INNER JOIN Clientes AS r ON x.IdCliente = r.IdCliente) " +
                     "INNER JOIN Terceros AS t ON r.IdTercero = t.IdTercero WHERE x.Clase = 'CLIENTE'" + vacia,
                     "SELECT x.IdIdentidadContable, t.NombreComercial FROM (CuentasProveedoresSociedad AS x INNER JOIN Proveedores AS r ON x.IdProveedor = r.IdProveedor) " +
                     "INNER JOIN Terceros AS t ON r.IdTercero = t.IdTercero WHERE x.Clase IN ('PROVEEDOR', 'ACREEDOR')" + vacia,
                     "SELECT x.IdIdentidadContable, t.NombreComercial FROM (EmpleadosSociedad AS x INNER JOIN Empleados AS r ON x.IdEmpleado = r.IdEmpleado) " +
                     "INNER JOIN Terceros AS t ON r.IdTercero = t.IdTercero WHERE x.IdIdentidadContable IS NOT NULL" + vacia,
                 })
            r.AddRange(await s.ConsultarAsync(sql, f =>
            {
                var t = (f.Texto("NombreComercial") ?? "").Trim();
                return (f.Entero("IdIdentidadContable"), t.Length <= 255 ? t : t[..255]);
            }));
        return r;
    }

    /// <summary>
    /// Numeración automática de facturas (contabilidad/mayor 2026-12-10): quién puso el número de documento del apunte, para que repetir la
    /// numeración no toque nunca lo que puso o quitó el operador. 1 = a mano, 2 = la numeración automática, vacío = el proceso que hizo el
    /// asiento o un dato anterior. Solo añade; no guarda ninguna subcuenta.
    /// </summary>
    public static Migracion OrigenNumeroDocumento { get; } = new(
        "20261210_1100_ORIGEN_NUMERO_DOCUMENTO", 261210110,
        "Origen del número de documento del apunte (a mano o numeración automática de facturas).",
        "contabilidad/mayor",
        new AnadirColumna("Apuntes", "OrigenNumeroDocumento", "BYTE"))
    {
        Descripciones =
        [
            new("Apuntes", "OrigenNumeroDocumento", "Quién puso el número de documento: 1 a mano (la numeración automática de facturas no lo toca nunca, tampoco si se dejó vacío), 2 la numeración automática; vacío, el proceso que hizo el asiento o un dato anterior."),
        ],
    };
}
