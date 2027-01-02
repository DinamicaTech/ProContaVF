namespace ProConta.Datos.Esquema.Diccionario;

/// <summary>Dueño funcional de una tabla: el área del diccionario y el nodo de docs que la escribe.</summary>
public sealed record DuenoTabla(string Area, string Nodo);

/// <summary>
/// Matriz de dueño funcional por tabla (spec § 30 paso 1). Solo el dueño escribe en su tabla; los
/// demás la usan a través de su contrato. Una tabla que no esté aquí sale en «sin-dueno.md» del
/// diccionario, para que se le asigne uno.
/// </summary>
public static class DuenosTablas
{
    private static readonly Dictionary<string, DuenoTabla> _duenos = new(StringComparer.OrdinalIgnoreCase);

    static DuenosTablas()
    {
        Asignar("datos", "datos/esquema", "VersionesEsquema", "LogMigracionesEsquema");
        Asignar("plataforma", "plataforma/mantenimiento", "Configuracion", "AliasCamposConfiguracion");
        Asignar("plataforma", "plataforma/mantenimiento/conexion-aws", "ConexionesAws");
        Asignar("plataforma", "informes/mayor-interactivo", "ConexionesGitHubPages");
        Asignar("plataforma", "plataforma/atajos-de-teclado", "AtajosTeclado");
        Asignar("plataforma", "usabilidad/accesos-rapidos-personalizables", "AccesosRapidos");
        Asignar("plataforma", "tareas", "Tareas");
        Asignar("plataforma", "plataforma/automatizaciones", "AutomatizacionesAgenda", "AutomatizacionesHistorial", "AutomatizacionesEstado");
        Asignar("organizacion", "organizacion/sociedades-ejercicios", "Sociedades", "SociedadesEjercicios", "TiposRetencion");
        Asignar("organizacion", "organizacion/formas-pago", "FormasPago", "FormasPagoSociedad");
        Asignar("seguridad", "seguridad/permisos", "GruposOperadores", "OperadoresGrupos", "AccesoSociedadesGrupo", "RestriccionesReportsGrupo", "PermisosAccionesGrupo");
        Asignar("seguridad", "seguridad/acceso", "OperadoresSeguridad", "AuditoriaSeguridad", "PreferenciasAccesoOperador", "PreferenciasAccesoEjercicio");
        Asignar("terceros", "terceros/tercero", "Terceros", "HistorialTerceros", "MapasOrigenTerceros", "DomiciliosTercero");
        Asignar("terceros", "terceros/roles", "Clientes", "Proveedores", "CuentasClientesSociedad", "CuentasProveedoresSociedad",
            "Empleados", "EmpleadosSociedad", "Socios", "SociosSociedad");
        Asignar("terceros", "terceros/contactos", "Contactos", "ContactosLibresTercero", "DatosContacto", "RelacionesContactos");
        Asignar("terceros", "terceros/perfiles-notas", "Perfiles", "PerfilesTerceros");
        Asignar("contabilidad", "contabilidad/cuenta-contable", "CuentasContables", "IdentidadesContables", "CodigosContablesReservados",
            "CuentasContablesLegacy", "CuentasPlanContable", "PlanesContables", "TiposCuentaContable");
        Asignar("contabilidad", "contabilidad/centros-coste", "CentrosCoste", "F_CDP", "F_DEP");
        Asignar("contabilidad", "contabilidad/asientos", "Asientos", "Apuntes", "RelacionesAsientos", "RevisionesAsientos", "RegistroCambiosApuntes", "AsientosBorrados", "ApuntesBorrados");
        Asignar("contabilidad", "contabilidad/asientos/analisis-por-tipologia-de-asientos", "FormasAsientoRevisadas");
        Asignar("contabilidad", "contabilidad/procesos", "ConfiguracionesContables", "ConfiguracionesContablesCuentaBancaria", "PeriodosIVA", "IVARepercutido", "IVASoportado", "DesglosesIVASoportado", "Actividades");
        Asignar("contabilidad", "contabilidad/procesos/cambio-deduccion-actividad", "ActividadesDeduccion");
        Asignar("contabilidad", "contabilidad/procesos/liquidacion-iva", "LiquidacionesIva");
        Asignar("contabilidad", "contabilidad/procesos/regularizacion-bienes-inversion", "BienesInversion", "RegularizacionesBienesInversion");
        Asignar("contabilidad", "contabilidad/procesos/facturas-pendientes-recibir", "FacturasPendientesAjustes");
        Asignar("contabilidad", "contabilidad/procesos/amortizacion-de-activos", "AmortizacionExclusiones");
        Asignar("contabilidad", "contabilidad/procesos/cuentas-anuales", "CuentasAnualesMemoria");
        Asignar("contabilidad", "contabilidad/procesos/centimos-residuales", "CentimosResidualesExclusiones");
        Asignar("contabilidad", "contabilidad/procesos/cierre-mensual", "CierresMensuales", "CierresMensualesPuntos");
        Asignar("contabilidad", "contabilidad/modelos-tributarios/presentacion", "PresentacionesAeat");
        Asignar("organizacion", "organizacion/sociedades-ejercicios", "CargosSociedad");
        Asignar("nominas", "nominas", "FamiliaresEmpleado");
        Asignar("contabilidad", "contabilidad/procesos/aplicacion-resultado", "RepartosDividendos", "RepartosDividendosSocios", "AplicacionesResultado");
        Asignar("contabilidad", "contabilidad/procesos/impuesto-sociedades", "ImpuestosSociedades", "ImpuestosSociedadesAjustes",
            "ImpuestosSociedadesRetenciones", "ImpuestosSociedadesDatosAeat");
        Asignar("contabilidad", "contabilidad/modelos-tributarios", "PresentacionesTributarias", "ModelosSociedad");
        Asignar("contabilidad", "contabilidad/modelos-tributarios/certificados", "CertificadosTerceros");
        Asignar("contabilidad", "contabilidad/mayor", "CuadresCuentas");
        Asignar("contabilidad", "contabilidad/plantillas-asiento", "PlantillasAsiento", "PlantillasAsientoDatos", "PlantillasAsientoLineas");
        Asignar("contabilidad", "contabilidad/balances", "ModelosBalance", "NodosBalance", "ReglasCuentasBalance", "RelacionesCalculoBalance");
        Asignar("facturacion", "facturacion/factura-venta", "Facturas", "LineasFactura", "DesglosesIVARepercutido", "SeriesFacturacion",
            "TiposFactura", "EstadosFactura", "TiposOperacion", "TiposDeIVA", "LotesExportacionContable");
        Asignar("facturacion", "facturacion/conceptos", "Conceptos", "TiposConcepto");
        Asignar("facturacion", "facturacion/contratos", "Contratos", "LineasContrato", "EstadoContratoTerceros");
        Asignar("facturacion", "facturacion/programadas", "FacturasProgramadas", "FacturasProgramadasBak", "LineasFacturasProgramadas", "LotesFacturasProgramadas");
        Asignar("facturacion", "facturacion/contratos", "TiposContrato", "BloquesContrato", "ClausulasContrato", "ContratosAlquiler", "ContratosAlquilerPersonas",
            "ContratosAlquilerClausulas", "ContratosAlquilerClausulasPropias", "ContratosAlquilerBajas");
        Asignar("facturacion", "facturacion/contratos", "RevisionesRenta", "RevisionesRentaLineas", "IndicesRevisionRenta", "PlantillasAvisoRevision");
        Asignar("facturacion", "facturacion/reservas", "OrigenesVenta", "ReglasVenta", "VentasPorFacturar", "AlojamientosAvaibook", "ConexionesAvaibook", "MensajesAvaibook");
        Asignar("facturacion", "facturacion/reservas/compensacion-comision/pantalla", "RepartosComision");
        Asignar("facturacion", "facturacion/reservas/impuesto-turistico", "ImpuestoTuristicoTarifas", "ImpuestoTuristicoSemestres");
        Asignar("facturacion", "facturacion/reservas/impuesto-turistico/enlace-para-el-huesped", "ConexionesWebHuespedes");
        Asignar("facturacion", "integraciones/nuki", "ConexionesNuki", "CerradurasNuki", "NukiTercerosWhatsApp");
        Asignar("facturacion", "integraciones/avaibook", "BloqueosAvaibook");
        Asignar("facturacion", "facturacion/reservas/mensajes-a-huespedes", "TextosMensajesHuespedes", "TextosMensajesHuespedesPiso", "DatosPisoMensajes", "MensajesHuespedesPegados");
        Asignar("facturacion", "facturacion/verifactu", "VeriFactuConfiguracion", "VeriFactuEnvios", "VeriFactuLotesEnvio", "VeriFactuRespuestas");
        Asignar("compras", "compras/factura-compra", "FacturasCompra", "DesglosesFacturaCompra", "TextosClaveCompra");
        Asignar("compras", "compras/reconocimiento", "ConfiguracionReconocimientoFacturasCompra", "PlantillasReconocimientoCompra");
        Asignar("compras", "compras/facturas-recurrentes-pendientes", "FacturasRecurrentesDescartadas");
        Asignar("compras", "integraciones/eudora-quickmail", "ConexionesQuickMail", "PdfCorreoDescartados", "RemitentesCorreoExcluidos");
        Asignar("compras", "integraciones/whatsapp", "ConexionesWhatsApp", "PlantillasWhatsApp", "HistorialPlantillasWhatsApp", "MensajesWhatsApp", "PlantillasWhatsAppPropias", "TextosPlantillasWhatsApp");
        Asignar("compras", "compras/facturas-pendientes-desde-banco", "EmisoresSinFacturaN43", "MarcasFacturaLineaN43");
        Asignar("norma43", "norma43", "Bancos", "EntidadesFinancieras", "CuentasBancarias", "ExtractosBancarios", "LineasExtractoBancario",
            "ComplementosLineaExtractoBancario", "ContabilizacionesLineaExtracto", "ImputacionesLineaExtractoBancario",
            "IncidenciasImportacionBancaria", "LotesImportacionBancaria", "PalabrasClaveBancarias");
        Asignar("norma43", "norma43/conciliacion", "ConceptosN43");
        Asignar("norma43", "norma43/remesas", "ReintentosSEPA");
        Asignar("facturacion", "facturacion/remesas-sepa", "RemesasSEPA", "RecibosSEPA", "FacturasMarcadasCobradas");
        Asignar("terceros", "terceros/roles/mandato-sepa", "MandatosSEPA");
        Asignar("norma43", "norma43/conciliacion/plataformas", "CobrosParcialesN43");
        Asignar("norma43", "norma43/integracion-con-paypal", "ConexionesPayPal", "MovimientosPayPal");
        Asignar("correo", "correo", "ConfiguracionCorreo", "PlantillasCorreo", "TiposCorreo", "EnviosCorreo",
            "ConfiguracionMailDispatcher", "ProcesamientosMailDispatcher", "AdjuntosMailDispatcher");
        Asignar("correo", "correo/envio", "CuentasCorreo", "LotesCorreo", "MensajesCorreo", "DestinatariosMensajeCorreo", "AdjuntosMensajeCorreo",
            "IntentosMensajeCorreo", "TurnosCorreo", "OrigenesMensajeCorreo");
        Asignar("correo", "correo/recepcion", "MensajesRecibidosCorreo", "AdjuntosRecibidosCorreo", "RemitentesAutorizadosCorreo");
        Asignar("nominas", "nominas", "AliasCamposNomina", "ImportacionesNomina", "Nominas");
        Asignar("implantacion", "implantacion/importador-contasol", "ImportacionesContaSol", "FasesImportacionContaSol",
            "IncidenciasImportacionContaSol", "MapasIdentidadContaSol", "ConfiguracionContaSol");
        Asignar("implantacion", "implantacion/migracion-erp", "MigracionesERP", "IncidenciasMigracionERP", "MapasIdentidadERP");
        Asignar("activos", "activos", "Activos", "TiposActivo", "TiposSubcuentaActivo", "PlantillasSubcuentasActivo", "SubcuentasActivo", "SubcuentasActivoOmitidas",
            "ActivosInmuebles", "PlanesAmortizacionActivo", "LotesAmortizacionActivo", "DetallesLoteAmortizacionActivo",
            "PlantillasCuentasActivo", "CuentasActivo", "Inmuebles");
        Asignar("activos", "activos/activos-financieros", "ActivosInversiones", "CotizacionesInstrumentoFinanciero",
            "ImportacionesActivos", "InstrumentosFinancieros", "OperacionesInversion", "CambiosDivisa", "ConexionesCotizaciones");
        Asignar("creative-lab", "creative-lab/asistente-ia", "ConversacionesIA", "MensajesConversacionIA");
        Asignar("inicio", "pantalla-de-inicio", "HistoricoSalud");
        Asignar("documentos", "documentos", "TiposDocumento", "Documentos", "DocumentosVersiones", "DocumentosVinculos");
    }

    private static void Asignar(string area, string nodo, params string[] tablas)
    {
        foreach (var tabla in tablas) _duenos.Add(tabla, new DuenoTabla(area, nodo));
    }

    public static DuenoTabla? De(string tabla) => _duenos.GetValueOrDefault(tabla);

    public static IReadOnlyDictionary<string, DuenoTabla> Todos => _duenos;
}
