using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>
/// Contratos de alquiler, entrega 1 (facturacion/contratos 2026-12-09 19:17): generar un contrato de alta de principio a fin.
/// </summary>
public static class MigracionesContratos
{
    /// <summary>
    /// Tipos de contrato, cada uno con sus secciones y sus cláusulas (cargados de serie desde <c>Semillas/PlantillasContrato.json</c>); el contrato con sus
    /// arrendatarios y avalistas, sus cláusulas opcionales marcadas y sus cláusulas propias, el documento generado (instantánea), su factura
    /// programada y su activo; y en el inmueble del activo, las superficies, la cédula de habitabilidad y el certificado energético.
    /// </summary>
    /// <remarks>
    /// La tabla heredada Contratos (con sus relaciones desde Facturas, FacturasProgramadas, EnviosCorreo y Clientes) no se toca: está vacía,
    /// su inmueble apunta a la tabla antigua Inmuebles y no a Activos, y cambiarla rompería esas relaciones. Los contratos nuevos van en
    /// ContratosAlquiler y el enlace con la programada lo guarda el contrato (ContratosAlquiler.IdFacturaProgramada).
    /// </remarks>
    public static Migracion ContratosAlquiler { get; } = new(
        "20261210_1230_CONTRATOS_ALQUILER", 261210123,
        "Contratos de alquiler: tipos con sus secciones y cláusulas cargados de serie, contratos con sus personas y cláusulas, documento generado, programada y activo; superficies, cédula y certificado energético del inmueble.",
        "facturacion/contratos",
        new AnadirColumna("ActivosInmuebles", "SuperficieUtil", "DECIMAL(10,2)"),
        new AnadirColumna("ActivosInmuebles", "SuperficieConstruida", "DECIMAL(10,2)"),
        new AnadirColumna("ActivosInmuebles", "CedulaHabitabilidad", "TEXT(40)"),
        new AnadirColumna("ActivosInmuebles", "CertificadoEnergetico", "TEXT(40)"),
        new AnadirColumna("ActivosInmuebles", "LetraConsumo", "TEXT(1)"),
        new AnadirColumna("ActivosInmuebles", "LetraEmisiones", "TEXT(1)"),
        new CrearTabla("TiposContrato",
            "CREATE TABLE TiposContrato (IdTipoContrato COUNTER CONSTRAINT PK_TiposContrato PRIMARY KEY, Codigo TEXT(20) NOT NULL, Nombre TEXT(60) NOT NULL, " +
            "Titulo TEXT(150) NOT NULL, ElInmueble TEXT(40) NOT NULL, UsoManifiestan TEXT(80), TiposActivo TEXT(100), DuracionAnios SHORT, MesesObligado SHORT, " +
            "DiasPreaviso SHORT, DiasAvisoNoProrroga SHORT, ClaseFormaPago TEXT(15), Indice TEXT(4), ConIva YESNO NOT NULL, PorcentajeIva CURRENCY, " +
            "PorcentajeRetencion CURRENCY, FianzaMensualidades SHORT, GarantiaMensualidades SHORT, ConceptosArrendatario TEXT(255), Orden SHORT NOT NULL, EstaActivo YESNO NOT NULL)"),
        new CrearIndice("TiposContrato", "UX_TiposContrato_Codigo", "CREATE UNIQUE INDEX UX_TiposContrato_Codigo ON TiposContrato (Codigo)"),
        new CrearTabla("BloquesContrato",
            "CREATE TABLE BloquesContrato (IdBloqueContrato COUNTER CONSTRAINT PK_BloquesContrato PRIMARY KEY, " +
            "IdTipoContrato LONG NOT NULL CONSTRAINT FK_BloquesContrato_Tipo REFERENCES TiposContrato (IdTipoContrato), Codigo TEXT(20) NOT NULL, " +
            "Titulo TEXT(120) NOT NULL, Orden SHORT NOT NULL, Especial TEXT(12))"),
        new CrearIndice("BloquesContrato", "UX_BloquesContrato_Codigo", "CREATE UNIQUE INDEX UX_BloquesContrato_Codigo ON BloquesContrato (IdTipoContrato, Codigo)"),
        new CrearTabla("ClausulasContrato",
            "CREATE TABLE ClausulasContrato (IdClausulaContrato COUNTER CONSTRAINT PK_ClausulasContrato PRIMARY KEY, Codigo TEXT(20) NOT NULL, " +
            "IdBloqueContrato LONG NOT NULL CONSTRAINT FK_ClausulasContrato_Bloque REFERENCES BloquesContrato (IdBloqueContrato), Clase TEXT(12) NOT NULL, " +
            "Nombre TEXT(120) NOT NULL, Texto MEMO NOT NULL, Condicion TEXT(40), MarcadaPorDefecto YESNO NOT NULL, Orden SHORT NOT NULL, " +
            "EstaActiva YESNO NOT NULL, Provisional YESNO NOT NULL)"),
        new CrearIndice("ClausulasContrato", "UX_ClausulasContrato_Codigo", "CREATE UNIQUE INDEX UX_ClausulasContrato_Codigo ON ClausulasContrato (IdBloqueContrato, Codigo)"),
        new CrearTabla("ContratosAlquiler",
            "CREATE TABLE ContratosAlquiler (IdContratoAlquiler COUNTER CONSTRAINT PK_ContratosAlquiler PRIMARY KEY, IdSociedad TEXT(10) NOT NULL, " +
            "IdTipoContrato LONG NOT NULL CONSTRAINT FK_ContratosAlquiler_Tipo REFERENCES TiposContrato (IdTipoContrato), " +
            "IdActivo LONG CONSTRAINT FK_ContratosAlquiler_Activo REFERENCES Activos (IdActivo), Estado TEXT(12) NOT NULL, LugarFirma TEXT(100), FechaFirma DATETIME, " +
            "FechaInicio DATETIME, DuracionAnios SHORT, FechaVencimiento DATETIME, MesesObligado SHORT, DiasPreaviso SHORT, DiasAvisoNoProrroga SHORT, Renta CURRENCY, " +
            "FormaDePago BYTE, Indice TEXT(4), ConIva YESNO NOT NULL, PorcentajeIva CURRENCY, PorcentajeRetencion CURRENCY, ConceptosArrendatario TEXT(255), " +
            "FianzaMensualidades SHORT, GarantiaMensualidades SHORT, Actividad TEXT(200), Ocupantes SHORT, Juzgado TEXT(100), CrearProgramada YESNO NOT NULL, " +
            "IdFacturaProgramada LONG, DocumentoGenerado MEMO, FechaGeneracion DATETIME, OperadorGeneracion TEXT(30), GeneradoComoBorrador YESNO NOT NULL, " +
            "IdDocumento LONG, Notas MEMO, FechaAlta DATETIME NOT NULL, OperadorAlta TEXT(30), FechaModificacion DATETIME, OperadorModificacion TEXT(30), Version LONG NOT NULL)"),
        new CrearIndice("ContratosAlquiler", "IX_ContratosAlquiler_Sociedad", "CREATE INDEX IX_ContratosAlquiler_Sociedad ON ContratosAlquiler (IdSociedad)"),
        new CrearIndice("ContratosAlquiler", "IX_ContratosAlquiler_Programada", "CREATE INDEX IX_ContratosAlquiler_Programada ON ContratosAlquiler (IdFacturaProgramada)"),
        new CrearTabla("ContratosAlquilerPersonas",
            "CREATE TABLE ContratosAlquilerPersonas (IdContratoAlquilerPersona COUNTER CONSTRAINT PK_ContratosAlquilerPersonas PRIMARY KEY, " +
            "IdContratoAlquiler LONG NOT NULL CONSTRAINT FK_ContratosAlquilerPersonas_Contrato REFERENCES ContratosAlquiler (IdContratoAlquiler) ON DELETE CASCADE, " +
            "Papel TEXT(12) NOT NULL, Orden SHORT NOT NULL, IdTercero LONG NOT NULL CONSTRAINT FK_ContratosAlquilerPersonas_Tercero REFERENCES Terceros (IdTercero), " +
            "IdTerceroRepresentante LONG CONSTRAINT FK_ContratosAlquilerPersonas_Representante REFERENCES Terceros (IdTercero))"),
        new CrearIndice("ContratosAlquilerPersonas", "UX_ContratosAlquilerPersonas_Persona",
            "CREATE UNIQUE INDEX UX_ContratosAlquilerPersonas_Persona ON ContratosAlquilerPersonas (IdContratoAlquiler, Papel, IdTercero)"),
        new CrearTabla("ContratosAlquilerClausulas",
            "CREATE TABLE ContratosAlquilerClausulas (IdContratoAlquiler LONG NOT NULL CONSTRAINT FK_ContratosAlquilerClausulas_Contrato REFERENCES ContratosAlquiler (IdContratoAlquiler) ON DELETE CASCADE, " +
            "IdClausulaContrato LONG NOT NULL CONSTRAINT FK_ContratosAlquilerClausulas_Clausula REFERENCES ClausulasContrato (IdClausulaContrato), Marcada YESNO NOT NULL, " +
            "CONSTRAINT PK_ContratosAlquilerClausulas PRIMARY KEY (IdContratoAlquiler, IdClausulaContrato))"),
        new CrearTabla("ContratosAlquilerClausulasPropias",
            "CREATE TABLE ContratosAlquilerClausulasPropias (IdClausulaPropia COUNTER CONSTRAINT PK_ContratosAlquilerClausulasPropias PRIMARY KEY, " +
            "IdContratoAlquiler LONG NOT NULL CONSTRAINT FK_ContratosAlquilerClausulasPropias_Contrato REFERENCES ContratosAlquiler (IdContratoAlquiler) ON DELETE CASCADE, " +
            "IdBloqueContrato LONG NOT NULL CONSTRAINT FK_ContratosAlquilerClausulasPropias_Bloque REFERENCES BloquesContrato (IdBloqueContrato), " +
            "Orden SHORT NOT NULL, Nombre TEXT(120), Texto MEMO)"),
        new PasoDatos(
            "Cargar los tipos de contrato, cada uno con sus secciones y cláusulas de serie (textos provisionales)",
            "INSERT TiposContrato, BloquesContrato y ClausulasContrato que falten desde " + SemillaContratos.Huella,
            async (s, e) => e.Tabla("ClausulasContrato") is not null && await SemillaContratos.CompletaAsync(s),
            async (s, _) => await SemillaContratos.CargarAsync(s)))
    {
        Descripciones =
        [
            new("ActivosInmuebles", "SuperficieUtil", "Superficie útil del inmueble en m² (la que sale en los contratos de alquiler)."),
            new("ActivosInmuebles", "SuperficieConstruida", "Superficie construida del inmueble en m² (sale en los contratos de vivienda)."),
            new("ActivosInmuebles", "CedulaHabitabilidad", "Número de la cédula de habitabilidad de la vivienda (se entrega copia con el contrato)."),
            new("ActivosInmuebles", "CertificadoEnergetico", "Código de registro del certificado de eficiencia energética."),
            new("ActivosInmuebles", "LetraConsumo", "Letra de consumo de energía del certificado energético (A a G)."),
            new("ActivosInmuebles", "LetraEmisiones", "Letra de emisiones del certificado energético (A a G)."),

            new("TiposContrato", null, "Tipos de contrato de alquiler (vivienda, local…) con sus textos y sus valores por defecto para un contrato nuevo."),
            new("TiposContrato", "IdTipoContrato", "Identificador del tipo de contrato."),
            new("TiposContrato", "Codigo", "Código del tipo («vivienda», «local»): lo usan las cláusulas para decir en qué tipos salen."),
            new("TiposContrato", "Nombre", "Nombre que se ve al elegir el tipo («Alquiler de vivienda»)."),
            new("TiposContrato", "Titulo", "Título del documento («Contrato de arrendamiento de vivienda»)."),
            new("TiposContrato", "ElInmueble", "Cómo llaman las cláusulas al inmueble («la vivienda», «el local»)."),
            new("TiposContrato", "UsoManifiestan", "Uso que se declara en «Manifiestan» («como vivienda habitual»)."),
            new("TiposContrato", "TiposActivo", "Tipos de activo que se ofrecen para este tipo de contrato (códigos de TiposActivo separados por «;»)."),
            new("TiposContrato", "DuracionAnios", "Duración por defecto del contrato, en años."),
            new("TiposContrato", "MesesObligado", "Meses de obligado cumplimiento por defecto."),
            new("TiposContrato", "DiasPreaviso", "Días de preaviso por defecto para que el arrendatario desista."),
            new("TiposContrato", "DiasAvisoNoProrroga", "Días de antelación por defecto para avisar de que no se prorroga."),
            new("TiposContrato", "ClaseFormaPago", "Forma de pago por defecto: RECIBO (recibo domiciliado) o TRANSFERENCIA."),
            new("TiposContrato", "Indice", "Índice de revisión por defecto: IPC, IRAV o vacío (sin revisión)."),
            new("TiposContrato", "ConIva", "Si la renta lleva IVA y retención (locales) o va exenta (viviendas)."),
            new("TiposContrato", "PorcentajeIva", "IVA por defecto de la renta, en tanto por cien."),
            new("TiposContrato", "PorcentajeRetencion", "Retención por defecto de la renta, en tanto por cien."),
            new("TiposContrato", "FianzaMensualidades", "Fianza legal por defecto, en mensualidades de renta."),
            new("TiposContrato", "GarantiaMensualidades", "Garantía adicional por defecto, en mensualidades de renta (0, sin garantía)."),
            new("TiposContrato", "ConceptosArrendatario", "Gastos que paga el arrendatario por defecto, separados por «;» (IBI, Comunidad, Tasa de basuras, Suministros)."),
            new("TiposContrato", "Orden", "Orden en la lista de tipos."),
            new("TiposContrato", "EstaActivo", "Si se ofrece para contratos nuevos."),

            new("BloquesContrato", null, "Secciones de cada tipo de contrato, en que se agrupan y numeran sus cláusulas (Primera, Segunda…)."),
            new("BloquesContrato", "IdBloqueContrato", "Identificador de la sección."),
            new("BloquesContrato", "IdTipoContrato", "Tipo de contrato al que pertenece la sección (TiposContrato): cada tipo tiene las suyas."),
            new("BloquesContrato", "Codigo", "Código de la sección dentro de su tipo («renta», «fianza»…)."),
            new("BloquesContrato", "Titulo", "Título de la sección en el documento («Renta y forma de pago»)."),
            new("BloquesContrato", "Orden", "Orden de la sección en el documento."),
            new("BloquesContrato", "Especial", "TITULO, REUNIDOS o MANIFIESTAN en las tres secciones del principio, que van delante y sin numerar; vacío en las demás."),

            new("ClausulasContrato", null, "Cláusulas de cada tipo de contrato (en las secciones del tipo), con sus campos entre llaves."),
            new("ClausulasContrato", "IdClausulaContrato", "Identificador de la cláusula."),
            new("ClausulasContrato", "Codigo", "Código de la cláusula dentro de su sección («REN-IMP»)."),
            new("ClausulasContrato", "IdBloqueContrato", "Sección en que sale (BloquesContrato); de ella sale su tipo de contrato."),
            new("ClausulasContrato", "Clase", "FIJA (sale siempre), OPCIONAL (casilla en cada contrato) o AUTOMATICA (sale si se cumple su condición)."),
            new("ClausulasContrato", "Nombre", "Nombre para reconocerla en la pantalla; no sale en el documento."),
            new("ClausulasContrato", "Texto", "Texto de la cláusula, con los campos del contrato entre llaves ({Renta}, {Firmante.Nombre}…); con un campo de firmante o de avalista se repite por cada uno."),
            new("ClausulasContrato", "Condicion", "Condición de una automática: ConIva, FormaPago=Recibo|Transferencia, Indice=IRAV|IPC, ConIndice, ConGarantia, ConAvalistas o Tipo=…"),
            new("ClausulasContrato", "MarcadaPorDefecto", "En una opcional, si nace marcada en los contratos nuevos."),
            new("ClausulasContrato", "Orden", "Orden dentro de su bloque."),
            new("ClausulasContrato", "EstaActiva", "Si se usa en los contratos (las inactivas no salen)."),
            new("ClausulasContrato", "Provisional", "Texto provisional, pendiente de la revisión del propietario."),

            new("ContratosAlquiler", null, "Contratos de alquiler de la empresa: partes, inmueble, fechas, renta, fianza, cláusulas y el documento generado."),
            new("ContratosAlquiler", "IdContratoAlquiler", "Identificador del contrato."),
            new("ContratosAlquiler", "IdSociedad", "Empresa arrendadora (Sociedades.IdSociedad)."),
            new("ContratosAlquiler", "IdTipoContrato", "Tipo de contrato (TiposContrato)."),
            new("ContratosAlquiler", "IdActivo", "Inmueble que se alquila (Activos)."),
            new("ContratosAlquiler", "Estado", "BORRADOR (sin documento o generado con datos que faltan) o GENERADO (documento completo generado)."),
            new("ContratosAlquiler", "LugarFirma", "Lugar de la firma."),
            new("ContratosAlquiler", "FechaFirma", "Fecha de la firma."),
            new("ContratosAlquiler", "FechaInicio", "Fecha en que empieza el alquiler."),
            new("ContratosAlquiler", "DuracionAnios", "Duración pactada en años."),
            new("ContratosAlquiler", "FechaVencimiento", "Inicio más la duración; lo calcula el programa."),
            new("ContratosAlquiler", "MesesObligado", "Meses de obligado cumplimiento para el arrendatario."),
            new("ContratosAlquiler", "DiasPreaviso", "Días de preaviso para que el arrendatario desista."),
            new("ContratosAlquiler", "DiasAvisoNoProrroga", "Días de antelación para avisar de que no se prorroga."),
            new("ContratosAlquiler", "Renta", "Renta mensual sin IVA, en euros."),
            new("ContratosAlquiler", "FormaDePago", "Forma de pago de la renta (FormasPago.Id): con una forma SEPA sale la cláusula de recibo domiciliado; con las demás, la de transferencia."),
            new("ContratosAlquiler", "Indice", "Índice de la revisión anual: IPC, IRAV o vacío (sin revisión). Pasa a la factura programada."),
            new("ContratosAlquiler", "ConIva", "Si la renta lleva IVA y retención."),
            new("ContratosAlquiler", "PorcentajeIva", "IVA de la renta en la firma, en tanto por cien."),
            new("ContratosAlquiler", "PorcentajeRetencion", "Retención de la renta en la firma, en tanto por cien."),
            new("ContratosAlquiler", "ConceptosArrendatario", "Gastos a cargo del arrendatario, separados por «;» (IBI, Comunidad, Tasa de basuras, Suministros); los demás son del arrendador."),
            new("ContratosAlquiler", "FianzaMensualidades", "Fianza legal en mensualidades de renta."),
            new("ContratosAlquiler", "GarantiaMensualidades", "Garantía adicional en mensualidades de renta (0, sin garantía)."),
            new("ContratosAlquiler", "Actividad", "Actividad a la que se destina el local."),
            new("ContratosAlquiler", "Ocupantes", "Número máximo de personas que habitarán la vivienda."),
            new("ContratosAlquiler", "Juzgado", "Juzgados a los que se someten las partes (por defecto, los del municipio del inmueble)."),
            new("ContratosAlquiler", "CrearProgramada", "Si al guardar el contrato se crea su factura programada mensual (casilla de la ficha)."),
            new("ContratosAlquiler", "IdFacturaProgramada", "Factura programada de la renta creada desde el contrato (FacturasProgramadas)."),
            new("ContratosAlquiler", "DocumentoGenerado", "Texto exacto del último documento generado (instantánea): cambiar después las cláusulas del tipo no lo cambia."),
            new("ContratosAlquiler", "FechaGeneracion", "Fecha y hora en que se generó el último documento."),
            new("ContratosAlquiler", "OperadorGeneracion", "Operador que generó el último documento."),
            new("ContratosAlquiler", "GeneradoComoBorrador", "Si el último documento salió con la marca «BORRADOR» porque faltaban datos."),
            new("ContratosAlquiler", "IdDocumento", "Documento del gestor documental con el último contrato generado (Documentos)."),
            new("ContratosAlquiler", "Notas", "Notas internas del contrato."),
            new("ContratosAlquiler", "FechaAlta", "Fecha y hora del alta."),
            new("ContratosAlquiler", "OperadorAlta", "Operador del alta."),
            new("ContratosAlquiler", "FechaModificacion", "Fecha y hora del último cambio."),
            new("ContratosAlquiler", "OperadorModificacion", "Operador del último cambio."),
            new("ContratosAlquiler", "Version", "Versión de la fila para la concurrencia optimista."),

            new("ContratosAlquilerPersonas", null, "Arrendatarios y avalistas de cada contrato, en su orden."),
            new("ContratosAlquilerPersonas", "IdContratoAlquilerPersona", "Identificador de la fila."),
            new("ContratosAlquilerPersonas", "IdContratoAlquiler", "Contrato (ContratosAlquiler)."),
            new("ContratosAlquilerPersonas", "Papel", "ARRENDATARIO o AVALISTA."),
            new("ContratosAlquilerPersonas", "Orden", "Orden dentro de su papel (el primer arrendatario es el titular de la factura programada)."),
            new("ContratosAlquilerPersonas", "IdTercero", "Tercero que firma (Terceros)."),
            new("ContratosAlquilerPersonas", "IdTerceroRepresentante", "Si el arrendatario es una empresa, la persona que firma por ella (Terceros)."),

            new("ContratosAlquilerClausulas", null, "Cláusulas opcionales del tipo marcadas o desmarcadas en cada contrato."),
            new("ContratosAlquilerClausulas", "IdContratoAlquiler", "Contrato (ContratosAlquiler)."),
            new("ContratosAlquilerClausulas", "IdClausulaContrato", "Cláusula opcional (ClausulasContrato)."),
            new("ContratosAlquilerClausulas", "Marcada", "Si la cláusula sale en este contrato."),

            new("ContratosAlquilerClausulasPropias", null, "Cláusulas escritas solo para un contrato, dentro de un bloque."),
            new("ContratosAlquilerClausulasPropias", "IdClausulaPropia", "Identificador de la cláusula propia."),
            new("ContratosAlquilerClausulasPropias", "IdContratoAlquiler", "Contrato (ContratosAlquiler)."),
            new("ContratosAlquilerClausulasPropias", "IdBloqueContrato", "Sección en que sale (BloquesContrato), detrás de las del tipo."),
            new("ContratosAlquilerClausulasPropias", "Orden", "Orden dentro del bloque entre las propias."),
            new("ContratosAlquilerClausulasPropias", "Nombre", "Nombre para reconocerla; no sale en el documento."),
            new("ContratosAlquilerClausulasPropias", "Texto", "Texto de la cláusula tal como sale en el contrato."),
        ],
    };
    /// <summary>
    /// Baja de contrato (facturacion/contratos/baja-de-contrato 2026-12-23): cada tipo de contrato tiene su tipo de baja, con sus propias secciones
    /// y cláusulas (cargadas de serie desde <c>Semillas/PlantillasBaja.json</c>); el acuerdo de baja es otro contrato, del tipo de baja, que
    /// apunta al contrato que termina y guarda los datos de la baja en ContratosAlquilerBajas.
    /// </summary>
    public static Migracion BajaContratos { get; } = new(
        "20261223_2000_BAJA_CONTRATOS", 261223200,
        "Baja de contrato: tipos de baja con sus secciones y cláusulas cargados de serie, el acuerdo de baja enlazado con su contrato, los datos de la baja " +
        "(fecha de efecto, motivo, estado del inmueble, liquidación y destino de la fianza) y la fecha de baja del contrato.",
        "facturacion/contratos/baja-de-contrato",
        new AnadirColumnaObligatoria("TiposContrato", "EsBaja", "YESNO", "No"),
        new AnadirColumna("TiposContrato", "IdTipoBaja", "LONG"),
        new AnadirColumna("ContratosAlquiler", "IdContratoOrigen", "LONG"),
        new AnadirColumna("ContratosAlquiler", "FechaBaja", "DATETIME"),
        new CrearIndice("ContratosAlquiler", "IX_ContratosAlquiler_Origen", "CREATE INDEX IX_ContratosAlquiler_Origen ON ContratosAlquiler (IdContratoOrigen)"),
        new CrearTabla("ContratosAlquilerBajas",
            "CREATE TABLE ContratosAlquilerBajas (IdContratoAlquiler LONG NOT NULL CONSTRAINT PK_ContratosAlquilerBajas PRIMARY KEY " +
            "CONSTRAINT FK_ContratosAlquilerBajas_Contrato REFERENCES ContratosAlquiler (IdContratoAlquiler) ON DELETE CASCADE, FechaEfecto DATETIME, Motivo TEXT(12), " +
            "MotivoTexto TEXT(255), ConContinuidad YESNO NOT NULL, ConDesperfectos YESNO NOT NULL, Desperfectos MEMO, ImportePendiente CURRENCY, ConceptoPendiente TEXT(255), " +
            "ImporteFianza CURRENCY, DestinoFianza TEXT(12), ImporteRetenido CURRENCY, MotivoRetencion TEXT(255), IbanDevolucion TEXT(40), DiasDevolucion SHORT, " +
            "UltimoMes TEXT(10), FechaConfirmacion DATETIME, OperadorConfirmacion TEXT(30), ProgramadaFechaFinAnterior DATETIME, ProgramadaPausadaPorBaja YESNO NOT NULL, " +
            "EstadoOrigenAnterior TEXT(12), IdTareaFianza LONG, ResultadoConfirmacion MEMO)"),
        new PasoDatos(
            "Cargar los tipos de baja de contrato, cada uno con sus secciones y cláusulas de serie, y enlazarlos con su tipo de alta",
            "INSERT TiposContrato (EsBaja), BloquesContrato y ClausulasContrato que falten y TiposContrato.IdTipoBaja desde " + SemillaBajas.Huella,
            async (s, e) => e.ExisteColumna("TiposContrato", "IdTipoBaja") && await SemillaBajas.CompletaAsync(s),
            async (s, _) => await SemillaBajas.CargarAsync(s)))
    {
        Descripciones =
        [
            new("TiposContrato", "EsBaja", "Si es un tipo de baja: la plantilla del acuerdo que termina un contrato. No se ofrece para contratos nuevos."),
            new("TiposContrato", "IdTipoBaja", "Tipo de baja con que se dan de baja los contratos de este tipo (TiposContrato)."),
            new("ContratosAlquiler", "IdContratoOrigen", "En un acuerdo de baja, el contrato que termina (ContratosAlquiler); vacío en los contratos de alta."),
            new("ContratosAlquiler", "FechaBaja", "Fecha de efecto de la baja confirmada del contrato; vacío mientras está vigente."),

            new("ContratosAlquilerBajas", null, "Datos de cada acuerdo de baja de un contrato: fecha de efecto, motivo, estado del inmueble, liquidación, destino de la fianza y su confirmación."),
            new("ContratosAlquilerBajas", "IdContratoAlquiler", "El acuerdo de baja (ContratosAlquiler, de un tipo de baja)."),
            new("ContratosAlquilerBajas", "FechaEfecto", "Día desde el que el contrato deja de estar en vigor: es el primer día que ya no se factura."),
            new("ContratosAlquilerBajas", "Motivo", "Causa de la baja: RENUNCIA (del arrendatario), ACUERDO (mutuo acuerdo), VENCIMIENTO (fin del plazo) u OTRO (el texto de MotivoTexto)."),
            new("ContratosAlquilerBajas", "MotivoTexto", "Causa de la baja escrita a mano, cuando el motivo es OTRO."),
            new("ContratosAlquilerBajas", "ConContinuidad", "Si en el mismo acto se firma un contrato nuevo del mismo activo: las llaves pasan a los nuevos arrendatarios."),
            new("ContratosAlquilerBajas", "ConDesperfectos", "Si el inmueble se devuelve con desperfectos a cargo del arrendatario."),
            new("ContratosAlquilerBajas", "Desperfectos", "Descripción de los desperfectos, tal como sale en el acuerdo."),
            new("ContratosAlquilerBajas", "ImportePendiente", "Importe que el arrendatario adeuda en la fecha de la baja (rentas, suministros…), en euros; 0 o vacío, nada."),
            new("ContratosAlquilerBajas", "ConceptoPendiente", "De qué es el importe pendiente."),
            new("ContratosAlquilerBajas", "ImporteFianza", "Fianza (y garantía adicional) que el arrendatario tenía depositada, en euros."),
            new("ContratosAlquilerBajas", "DestinoFianza", "Destino de la fianza: DEVOLUCION (se devuelve, menos lo retenido), RETENCION (se la queda el arrendador) o TRASPASO (pasa al contrato nuevo)."),
            new("ContratosAlquilerBajas", "ImporteRetenido", "Parte de la fianza que el arrendador no devuelve, en euros."),
            new("ContratosAlquilerBajas", "MotivoRetencion", "Por qué se retiene esa parte de la fianza."),
            new("ContratosAlquilerBajas", "IbanDevolucion", "Cuenta a la que se devuelve la fianza."),
            new("ContratosAlquilerBajas", "DiasDevolucion", "Plazo en días naturales, desde la baja, para devolver la fianza."),
            new("ContratosAlquilerBajas", "UltimoMes", "Cómo se factura el mes de la baja si aún no estaba facturado: COMPLETO (la factura normal del día 1) o PRORRATA (solo los días hasta la baja)."),
            new("ContratosAlquilerBajas", "FechaConfirmacion", "Fecha y hora en que se confirmó la baja (firmada): desde entonces la factura programada está cerrada y el contrato de baja."),
            new("ContratosAlquilerBajas", "OperadorConfirmacion", "Operador que confirmó la baja."),
            new("ContratosAlquilerBajas", "ProgramadaFechaFinAnterior", "Fecha final que tenía la factura programada antes de la baja, para deshacerla."),
            new("ContratosAlquilerBajas", "ProgramadaPausadaPorBaja", "Si la baja tuvo que pausar la factura programada porque no se le pudo poner fecha final."),
            new("ContratosAlquilerBajas", "EstadoOrigenAnterior", "Estado que tenía el contrato antes de la baja, para deshacerla."),
            new("ContratosAlquilerBajas", "IdTareaFianza", "Tarea «Devolver la fianza» creada al confirmar la baja (Tareas)."),
            new("ContratosAlquilerBajas", "ResultadoConfirmacion", "Lo que hizo la confirmación de la baja, tal como se le dijo al operador."),
        ],
    };
}

/// <summary>
/// Carga inicial de los tipos de contrato, con sus secciones y cláusulas (facturacion/contratos/plantillas-de-contrato), desde la
/// semilla incrustada <c>Semillas/PlantillasContrato.json</c> (copia de <c>sources/contratos/plantillas-iniciales.json</c> con la retención del
/// local al 19 %). Solo añade lo que falta por código: no pisa lo que se haya cambiado después.
/// </summary>
public static class SemillaContratos
{
    private static readonly Lazy<string> _texto = new(() =>
    {
        using var flujo = typeof(SemillaContratos).Assembly.GetManifestResourceStream("ProConta.Datos.Esquema.Semillas.PlantillasContrato.json")
            ?? throw new InvalidOperationException("Falta la semilla incrustada Semillas/PlantillasContrato.json en ProConta.Datos.Esquema.");
        using var lector = new StreamReader(flujo, Encoding.UTF8);
        return lector.ReadToEnd().Replace("\r\n", "\n");
    });

    /// <summary>El JSON de la carga inicial.</summary>
    public static string Json => _texto.Value;

    /// <summary>SHA-256 de la semilla: entra en la firma del paso.</summary>
    public static string Huella => "semilla " + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Json)))[..16];

    public sealed record Tipo(string Codigo, string Nombre, string Titulo, string ElInmueble, string? UsoManifiestan, string TiposActivo, short DuracionAnios,
        short MesesObligado, short DiasPreaviso, short DiasAvisoNoProrroga, string ClaseFormaPago, string? Indice, bool ConIva, decimal? PorcentajeIva,
        decimal? PorcentajeRetencion, short FianzaMensualidades, short GarantiaMensualidades, string ConceptosArrendatario, short Orden);

    public sealed record Bloque(string Codigo, string Titulo, short Orden, string? Especial);

    public sealed record Clausula(string Codigo, string Bloque, string Clase, string Nombre, string Texto, string Tipos, string? Condicion, bool MarcadaPorDefecto, short Orden);

    /// <summary>Lo que trae la semilla, ya traducido a las columnas.</summary>
    public static (IReadOnlyList<Tipo> Tipos, IReadOnlyList<Bloque> Bloques, IReadOnlyList<Clausula> Clausulas) Leer() => Leer(Json);

    /// <summary>Lo mismo, de otra semilla con el mismo formato (la de las plantillas de baja).</summary>
    internal static (IReadOnlyList<Tipo> Tipos, IReadOnlyList<Bloque> Bloques, IReadOnlyList<Clausula> Clausulas) Leer(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;
        var tipos = new List<Tipo>();
        short orden = 0;
        foreach (var t in raiz.GetProperty("tipos").EnumerateArray())
        {
            var d = t.GetProperty("porDefecto");
            var codigo = t.GetProperty("codigo").GetString()!;
            tipos.Add(new Tipo(codigo, t.GetProperty("nombre").GetString()!, t.GetProperty("titulo").GetString()!, t.GetProperty("elInmueble").GetString()!,
                Cadena(t, "usoManifiestan"), codigo.ToUpperInvariant(), Corto(d, "DuracionAnios"), Corto(d, "MesesObligado"), Corto(d, "DiasPreaviso"),
                Corto(d, "DiasAvisoNoProrroga"), (Cadena(d, "FormaPago") ?? "Transferencia").ToUpperInvariant(), Cadena(d, "Indice"),
                d.TryGetProperty("ConIva", out var iva) && iva.GetBoolean(), Numero(d, "PorcentajeIva"), Numero(d, "PorcentajeRetencion"),
                Corto(d, "FianzaMensualidades"), Corto(d, "GarantiaMensualidades"),
                string.Join(";", d.TryGetProperty("GastosArrendatario", out var g) ? g.EnumerateArray().Select(x => x.GetString()) : []), ++orden));
        }
        var bloques = raiz.GetProperty("bloques").EnumerateArray()
            .Select(b => new Bloque(b.GetProperty("codigo").GetString()!, b.GetProperty("titulo").GetString()!, (short)b.GetProperty("orden").GetInt32(), Cadena(b, "especial"))).ToList();
        var clausulas = new List<Clausula>();
        var porBloque = new Dictionary<string, short>(StringComparer.Ordinal);
        foreach (var c in raiz.GetProperty("clausulas").EnumerateArray())
        {
            var bloque = c.GetProperty("bloque").GetString()!;
            porBloque[bloque] = (short)(porBloque.GetValueOrDefault(bloque) + 1);
            var clase = c.GetProperty("clase").GetString()! switch { "opcional" => "OPCIONAL", "automatica" => "AUTOMATICA", _ => "FIJA" };
            clausulas.Add(new Clausula(c.GetProperty("codigo").GetString()!, bloque, clase, c.GetProperty("nombre").GetString()!, c.GetProperty("texto").GetString()!,
                string.Join(";", c.GetProperty("tipos").EnumerateArray().Select(x => x.GetString())), Cadena(c, "condicion"),
                c.TryGetProperty("marcadaPorDefecto", out var m) && m.GetBoolean(), porBloque[bloque]));
        }
        return (tipos, bloques, clausulas);
    }

    internal static string? Cadena(JsonElement e, string nombre) => e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static short Corto(JsonElement e, string nombre) => e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.Number ? (short)v.GetInt32() : (short)0;
    private static decimal? Numero(JsonElement e, string nombre) => e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;

    private static async Task<HashSet<string>> CodigosAsync(ISesionDatos s, string tabla) =>
        (await s.ConsultarAsync($"SELECT Codigo FROM {tabla}", f => (f.Texto("Codigo") ?? "").Trim())).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool EnTipo(Clausula c, string tipo) => c.Tipos.Split(';', StringSplitOptions.TrimEntries).Contains(tipo, StringComparer.OrdinalIgnoreCase);

    /// <summary>Lo que ya hay de los tipos de la semilla: por tipo, sus secciones (código → id) y sus cláusulas («sección/código»).</summary>
    private static async Task<Dictionary<string, (int IdTipo, Dictionary<string, int> Bloques, HashSet<string> Clausulas)>> EstadoAsync(ISesionDatos s)
    {
        var r = new Dictionary<string, (int, Dictionary<string, int>, HashSet<string>)>(StringComparer.OrdinalIgnoreCase);
        var tipos = await s.ConsultarAsync("SELECT IdTipoContrato, Codigo FROM TiposContrato", f => (Id: f.Entero("IdTipoContrato"), Codigo: (f.Texto("Codigo") ?? "").Trim()));
        var bloques = await s.ConsultarAsync("SELECT IdBloqueContrato, IdTipoContrato, Codigo FROM BloquesContrato",
            f => (Id: f.Entero("IdBloqueContrato"), Tipo: f.Entero("IdTipoContrato"), Codigo: (f.Texto("Codigo") ?? "").Trim()));
        var clausulas = await s.ConsultarAsync("SELECT IdBloqueContrato, Codigo FROM ClausulasContrato", f => (Bloque: f.Entero("IdBloqueContrato"), Codigo: (f.Texto("Codigo") ?? "").Trim()));
        foreach (var t in tipos)
        {
            var bl = bloques.Where(b => b.Tipo == t.Id).ToDictionary(b => b.Codigo, b => b.Id, StringComparer.OrdinalIgnoreCase);
            var porId = bl.ToDictionary(x => x.Value, x => x.Key);
            var cl = clausulas.Where(c => porId.ContainsKey(c.Bloque)).Select(c => porId[c.Bloque] + "/" + c.Codigo).ToHashSet(StringComparer.OrdinalIgnoreCase);
            r[t.Codigo] = (t.Id, bl, cl);
        }
        return r;
    }

    /// <summary>Si ya están todos los tipos de la semilla, cada uno con sus secciones y sus cláusulas.</summary>
    public static Task<bool> CompletaAsync(ISesionDatos s) => CompletaAsync(s, Leer());

    internal static async Task<bool> CompletaAsync(ISesionDatos s, (IReadOnlyList<Tipo> Tipos, IReadOnlyList<Bloque> Bloques, IReadOnlyList<Clausula> Clausulas) semilla)
    {
        var (tipos, bloques, clausulas) = semilla;
        var e = await EstadoAsync(s);
        return tipos.All(t => e.TryGetValue(t.Codigo, out var x)
            && bloques.All(b => x.Bloques.ContainsKey(b.Codigo))
            && clausulas.Where(c => EnTipo(c, t.Codigo)).All(c => x.Clausulas.Contains(c.Bloque + "/" + c.Codigo)));
    }

    /// <summary>
    /// Inserta los tipos de la semilla que falten y, en cada uno, su copia de las secciones y de las cláusulas que lo incluyen (por código):
    /// las secciones y cláusulas son de cada tipo (propietario 2026-12-10 10:17).
    /// </summary>
    public static Task CargarAsync(ISesionDatos s) => CargarAsync(s, Leer());

    internal static async Task CargarAsync(ISesionDatos s, (IReadOnlyList<Tipo> Tipos, IReadOnlyList<Bloque> Bloques, IReadOnlyList<Clausula> Clausulas) semilla)
    {
        var (tipos, bloques, clausulas) = semilla;
        var t = await CodigosAsync(s, "TiposContrato");
        foreach (var x in tipos.Where(x => !t.Contains(x.Codigo)))
            await s.EjecutarAsync(
                "INSERT INTO TiposContrato (Codigo, Nombre, Titulo, ElInmueble, UsoManifiestan, TiposActivo, DuracionAnios, MesesObligado, DiasPreaviso, DiasAvisoNoProrroga, " +
                "ClaseFormaPago, Indice, ConIva, PorcentajeIva, PorcentajeRetencion, FianzaMensualidades, GarantiaMensualidades, ConceptosArrendatario, Orden, EstaActivo) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, True)",
                x.Codigo, x.Nombre, x.Titulo, x.ElInmueble, x.UsoManifiestan, x.TiposActivo, x.DuracionAnios, x.MesesObligado, x.DiasPreaviso, x.DiasAvisoNoProrroga,
                x.ClaseFormaPago, x.Indice, x.ConIva, x.PorcentajeIva, x.PorcentajeRetencion, x.FianzaMensualidades, x.GarantiaMensualidades, x.ConceptosArrendatario, x.Orden);
        foreach (var tipo in tipos)
        {
            var e = (await EstadoAsync(s))[tipo.Codigo];
            foreach (var x in bloques.Where(x => !e.Bloques.ContainsKey(x.Codigo)))
            {
                await s.EjecutarAsync("INSERT INTO BloquesContrato (IdTipoContrato, Codigo, Titulo, Orden, Especial) VALUES (?, ?, ?, ?, ?)", e.IdTipo, x.Codigo, x.Titulo, x.Orden, x.Especial);
                e.Bloques[x.Codigo] = await s.UltimoIdAsync();
            }
            // Orden dentro de su sección entre las del tipo (la semilla numera entre todas).
            foreach (var grupo in clausulas.Where(x => EnTipo(x, tipo.Codigo)).GroupBy(x => x.Bloque))
            {
                short orden = 0;
                foreach (var x in grupo)
                {
                    orden++;
                    if (e.Clausulas.Contains(x.Bloque + "/" + x.Codigo)) continue;
                    await s.EjecutarAsync(
                        "INSERT INTO ClausulasContrato (Codigo, IdBloqueContrato, Clase, Nombre, Texto, Condicion, MarcadaPorDefecto, Orden, EstaActiva, Provisional) " +
                        "VALUES (?, ?, ?, ?, ?, ?, ?, ?, True, True)",
                        x.Codigo, e.Bloques[x.Bloque], x.Clase, x.Nombre, x.Texto, x.Condicion, x.MarcadaPorDefecto, orden);
                }
            }
        }
    }
}

/// <summary>
/// Carga inicial de las plantillas de baja (facturacion/contratos/baja-de-contrato), desde la semilla incrustada <c>Semillas/PlantillasBaja.json</c>:
/// un tipo de baja por cada tipo de alta de serie, con sus secciones y cláusulas, marcado como baja y enlazado desde su tipo de alta. Solo añade
/// lo que falta por código: no pisa lo que se haya cambiado después.
/// </summary>
public static class SemillaBajas
{
    private static readonly Lazy<string> _texto = new(() =>
    {
        using var flujo = typeof(SemillaBajas).Assembly.GetManifestResourceStream("ProConta.Datos.Esquema.Semillas.PlantillasBaja.json")
            ?? throw new InvalidOperationException("Falta la semilla incrustada Semillas/PlantillasBaja.json en ProConta.Datos.Esquema.");
        using var lector = new StreamReader(flujo, Encoding.UTF8);
        return lector.ReadToEnd().Replace("\r\n", "\n");
    });

    public static string Json => _texto.Value;

    public static string Huella => "semilla " + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Json)))[..16];

    /// <summary>Tipo de baja → tipo de alta al que sirve (por código).</summary>
    public static IReadOnlyList<(string Baja, string Alta)> Enlaces()
    {
        using var doc = JsonDocument.Parse(Json);
        return doc.RootElement.GetProperty("tipos").EnumerateArray()
            .Select(t => (t.GetProperty("codigo").GetString()!, SemillaContratos.Cadena(t, "tipoAlta") ?? "")).Where(x => x.Item2.Length > 0).ToList();
    }

    private static async Task<Dictionary<string, (int Id, bool EsBaja, int? IdTipoBaja)>> TiposAsync(ISesionDatos s) =>
        (await s.ConsultarAsync("SELECT IdTipoContrato, Codigo, EsBaja, IdTipoBaja FROM TiposContrato",
            f => (Codigo: (f.Texto("Codigo") ?? "").Trim(), Id: f.Entero("IdTipoContrato"), EsBaja: f.Logico("EsBaja"), IdTipoBaja: f.EnteroNulo("IdTipoBaja"))))
        .GroupBy(x => x.Codigo, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => (g.First().Id, g.First().EsBaja, g.First().IdTipoBaja), StringComparer.OrdinalIgnoreCase);

    /// <summary>Si están los tipos de baja con todo lo suyo, marcados como baja, y cada tipo de alta de serie que exista tiene su tipo de baja.</summary>
    public static async Task<bool> CompletaAsync(ISesionDatos s)
    {
        if (!await SemillaContratos.CompletaAsync(s, SemillaContratos.Leer(Json))) return false;
        var tipos = await TiposAsync(s);
        return Enlaces().All(e => tipos.TryGetValue(e.Baja, out var b) && b.EsBaja && (!tipos.TryGetValue(e.Alta, out var a) || a.IdTipoBaja is not null));
    }

    public static async Task CargarAsync(ISesionDatos s)
    {
        await SemillaContratos.CargarAsync(s, SemillaContratos.Leer(Json));
        var tipos = await TiposAsync(s);
        foreach (var (baja, alta) in Enlaces())
        {
            if (!tipos.TryGetValue(baja, out var b)) continue;
            await s.EjecutarAsync("UPDATE TiposContrato SET EsBaja = True WHERE IdTipoContrato = ?", b.Id);
            // Un tipo de alta que ya tiene su baja (el operador la ha cambiado) se respeta.
            if (tipos.TryGetValue(alta, out var a) && a.IdTipoBaja is null)
                await s.EjecutarAsync("UPDATE TiposContrato SET IdTipoBaja = ? WHERE IdTipoContrato = ?", b.Id, a.Id);
        }
    }
}
