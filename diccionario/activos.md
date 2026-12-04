<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · activos

## Activos

- Dueño funcional: `activos`
- Activos de cada empresa (inmuebles, vehículos, instalaciones, aplicaciones e inversiones financieras), cada uno con su centro de coste y sus subcuentas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdActivo | COUNTER | no |  | Identificador autonumérico del activo. |
| IdSociedad | TEXT(10) | no |  | Empresa a la que pertenece el activo. |
| IdTipoActivo | LONG | no |  | Tipo de activo (TiposActivo): decide sus subcuentas y si se amortiza. |
| Codigo | TEXT(40) | no |  | Código del activo, único en la empresa. |
| Nombre | TEXT(255) | no |  | Nombre del activo. |
| AliasActivo | TEXT(100) | sí |  | Nombre corto del activo; es el [TOKEN] que da nombre a sus subcuentas. |
| Descripcion | LONGTEXT | sí |  | Notas del activo. |
| FechaAdquisicion | DATETIME | sí |  | Fecha de compra del activo. |
| FechaAlta | DATETIME | no |  | Fecha en que se dio de alta en el programa (o en el ERP). |
| FechaBaja | DATETIME | sí |  | Fecha de baja (venta o retiro); vacía mientras está en uso. |
| Estado | BYTE | no |  | Estado heredado del ProConta anterior (1 en todos); el programa calcula el estado (en uso, inactivo, ajeno) a partir de la fecha de baja y de EsAjeno. |
| EsAmortizable | YESNO | no |  | Sí: el activo se amortiza y tiene plan de amortización. |
| CosteAdquisicionActual | CURRENCY | no |  | Caché reconstruible desde operaciones y movimientos capitalizables; no es la fuente primaria. |
| AmortizacionAcumulada | CURRENCY | no |  | Caché del saldo oficial de la identidad contable con rol AMORTIZACION_ACUMULADA. |
| DeterioroAcumulado | CURRENCY | no |  | Deterioro de valor acumulado (heredado del ProConta anterior; hoy a 0 en todos). |
| ValorContable | CURRENCY | no |  | Coste menos amortización y deterioro; valor materializado para consulta y reporting. |
| ValorActual | CURRENCY | sí |  | Valor actual del activo (heredado del ProConta anterior; sin uso). |
| ResultadoNoRealizado | CURRENCY | sí |  | Plusvalía o minusvalía no realizada de una inversión (heredado del ProConta anterior; sin uso). |
| FechaUltimaValoracion | DATETIME | sí |  | Fecha de la última valoración (heredado del ProConta anterior; sin uso). |
| FechaHoraUltimoCalculo | DATETIME | sí |  | Fecha y hora del último cálculo de valores (heredado del ProConta anterior; sin uso). |
| EstadoCalculo | BYTE | no |  | Estado del último cálculo de valores (heredado del ProConta anterior; sin uso). |
| IdDepartamento | LONG | sí |  | Departamento del ERP (heredado); el centro de coste está en IdCentroCoste. |
| IdSubDepartamento | LONG | sí |  | Subdepartamento del ERP (heredado); el centro de coste está en IdCentroCoste. |
| IdFacturaCompra | LONG | sí |  | Factura de compra con la que se adquirió el activo. |
| ReferenciaMigracion | TEXT(100) | sí |  | Identificador del registro de origen (ERP), para no duplicarlo al volver a migrar. |
| Version | LONG | no |  | Control de concurrencia optimista; aumenta en cada modificación. |
| IdCentroCoste | LONG | sí |  | Centro de coste hoja propio del activo, al que van sus ingresos y gastos. |
| EsAjeno | YESNO | no | False | Sí: el activo no es de la empresa (p. ej. de un socio): no tiene subcuentas ni se amortiza, solo su centro de coste. |

Índices:
- FK_Activos_CentroCoste: IdCentroCoste
- FK_Activos_FacturaCompra: IdFacturaCompra
- FK_Activos_TipoActivo: IdTipoActivo
- IX_Activos_CentroCoste: IdCentroCoste
- IX_Activos_SociedadEstado: IdSociedad, Estado
- PK_Activos (clave primaria): IdActivo
- UX_Activos_SociedadCodigo (único): IdSociedad, Codigo

Relaciones:
- FK_Activos_CentroCoste: (IdCentroCoste) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_Activos_FacturaCompra: (IdFacturaCompra) → FacturasCompra (IdRegistro); borrado NO ACTION, actualización NO ACTION
- FK_Activos_TipoActivo: (IdTipoActivo) → TiposActivo (IdTipoActivo); borrado NO ACTION, actualización NO ACTION

## ActivosInmuebles

- Dueño funcional: `activos`
- Datos de inmueble de los activos que lo son: catastro, valores de compra y alquiler. Una fila por activo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdActivo | LONG | no |  | Activo al que pertenecen estos datos (uno por activo). |
| ReferenciaCatastral | TEXT(30) | sí |  | Referencia catastral del inmueble (no es única: puede repetirse en varios activos). |
| ValorCatastralSuelo | CURRENCY | sí |  | Valor catastral del suelo, según el recibo del IBI. |
| ValorCatastralConstruccion | CURRENCY | sí |  | Valor catastral de la construcción, según el recibo del IBI. |
| ValorCatastralTotal | CURRENCY | sí |  | Valor catastral total declarado; puede no coincidir con la suma de suelo y construcción. |
| PorcentajeConstruccion | DECIMAL | sí |  | Parte del valor que corresponde a la construcción (%); reparte la compra entre terreno (no amortizable) y edificio. |
| ValorCompra | CURRENCY | sí |  | Precio de compra del inmueble. |
| CosteCompra | CURRENCY | sí |  | Gastos de la compra (notaría, registro, impuestos…) que suman al coste. |
| PrecioAlquiler | CURRENCY | sí |  | Renta mensual del alquiler vigente. |
| FechaInicioAlquiler | DATETIME | sí |  | Fecha de inicio del alquiler vigente. |
| TributoMetropolitano | CURRENCY | sí |  | Importe anual del tributo metropolitano del inmueble. |
| SituacionInmueble | BYTE | sí |  | Situación del inmueble como la pide el 180: 1 con referencia catastral fuera del País Vasco y Navarra, 2 País Vasco, 3 Navarra, 4 sin referencia catastral. |
| TipoVia | TEXT(5) | sí |  | Tipo de vía normalizado del INE (CALLE, AVDA, PZA…). |
| NombreVia | TEXT(50) | sí |  | Nombre de la vía pública. |
| TipoNumeracion | TEXT(3) | sí |  | Tipo de numeración: NUM, KM. o S/N. |
| NumeroCasa | TEXT(5) | sí |  | Número de casa o punto kilométrico. |
| CalificadorNumero | TEXT(3) | sí |  | Calificador del número: BIS, DUP… |
| Bloque | TEXT(3) | sí |  | Bloque. |
| Portal | TEXT(3) | sí |  | Portal. |
| Escalera | TEXT(3) | sí |  | Escalera. |
| Planta | TEXT(3) | sí |  | Planta o piso. |
| Puerta | TEXT(3) | sí |  | Puerta. |
| Complemento | TEXT(40) | sí |  | Datos complementarios de la dirección (urbanización, centro comercial…). |
| Localidad | TEXT(30) | sí |  | Localidad o población, si es distinta del municipio. |
| Municipio | TEXT(30) | sí |  | Municipio. |
| CodigoMunicipio | TEXT(5) | sí |  | Código del municipio del INE (cinco cifras). |
| CodigoProvincia | TEXT(2) | sí |  | Código de la provincia (dos cifras). |
| CodigoPostal | TEXT(5) | sí |  | Código postal. |

Índices:
- FK_ActivosInmuebles_Activo: IdActivo
- IX_ActivosInmuebles_ReferenciaCatastral: ReferenciaCatastral
- PK_ActivosInmuebles (clave primaria): IdActivo

Relaciones:
- FK_ActivosInmuebles_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION

## ActivosInversiones

- Dueño funcional: `activos/activos-financieros`
- Datos de inversión de los activos financieros: qué instrumento son y cuántas participaciones hay ahora. Una fila por activo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdActivo | LONG | sí |  | Activo al que pertenecen estos datos (uno por activo). |
| IdInstrumentoFinanciero | LONG | no |  | Instrumento financiero (fondo, ETF, acción…) de la inversión. |
| ParticipacionesActuales | DECIMAL | no |  | Participaciones que se tienen ahora (compras menos ventas). |

Índices:
- FK_ActivosInversiones_Activo: IdActivo
- FK_ActivosInversiones_Instrumento: IdInstrumentoFinanciero
- PK_ActivosInversiones (clave primaria): IdActivo

Relaciones:
- FK_ActivosInversiones_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION
- FK_ActivosInversiones_Instrumento: (IdInstrumentoFinanciero) → InstrumentosFinancieros (IdInstrumentoFinanciero); borrado NO ACTION, actualización NO ACTION

## CambiosDivisa

- Dueño funcional: `activos/activos-financieros`
- Cambios de referencia diarios del euro publicados por el BCE, guardados la primera vez que hacen falta para pasar una cotización a euros.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCambioDivisa | COUNTER | no |  | Identificador autonumérico del tipo de cambio. |
| Moneda | TEXT(3) | no |  | Moneda en ISO 4217 (USD, GBP…). |
| Fecha | DATETIME | no |  | Día del cambio publicado por el BCE (solo días hábiles). |
| UnidadesPorEuro | DECIMAL | no |  | Unidades de la moneda que vale un euro (el precio en euros es precio / este valor). |
| Origen | TEXT(20) | no |  | De dónde sale el cambio (BCE). |
| FechaHoraImportacion | DATETIME | no |  | Cuándo se pidió al BCE. |

Índices:
- PK_CambiosDivisa (clave primaria): IdCambioDivisa
- UX_CambiosDivisa_MonedaFecha (único): Moneda, Fecha

## ConexionesCotizaciones

- Dueño funcional: `activos/activos-financieros`
- Conexión de una sociedad con el proveedor de cotizaciones EODHD (Parámetros › Integraciones › «Cotizaciones · EODHD»).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSociedad | TEXT(3) | no |  | Sociedad. |
| Activa | YESNO | no |  | Si se consulta EODHD; desactivada, solo se usa Yahoo Finance. |
| SecretoProtegido | LONGTEXT | sí |  | Clave (API token) de EODHD, cifrada. |

Índices:
- PK_ConexionesCotizaciones (clave primaria): IdSociedad

## CotizacionesInstrumentoFinanciero

- Dueño funcional: `activos/activos-financieros`
- Precios de cada instrumento financiero por fecha, descargados de Yahoo Finance o EODHD.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCotizacionInstrumento | COUNTER | no |  | Identificador autonumérico de la cotización. |
| IdInstrumentoFinanciero | LONG | no |  | Instrumento cotizado. |
| FechaCotizacion | DATETIME | no |  | Fecha del precio. |
| Precio | DECIMAL | no |  | Precio de una participación en esa fecha. |
| Moneda | TEXT(3) | no |  | Moneda del precio (código ISO). |
| Origen | TEXT(50) | sí |  | De dónde salió: «Yahoo Finance · cierre», «Yahoo Finance · del momento» o «EODHD · del momento». |
| FechaHoraImportacion | DATETIME | no |  | Fecha y hora en que se descargó. |

Índices:
- FK_CotizacionesInstrumento_Instrumento: IdInstrumentoFinanciero
- PK_CotizacionesInstrumento (clave primaria): IdCotizacionInstrumento
- UX_CotizacionesInstrumento_Fecha (único): IdInstrumentoFinanciero, FechaCotizacion

Relaciones:
- FK_CotizacionesInstrumento_Instrumento: (IdInstrumentoFinanciero) → InstrumentosFinancieros (IdInstrumentoFinanciero); borrado NO ACTION, actualización NO ACTION

## CuentasActivo

- Dueño funcional: `activos`
- Subcuentas de cada activo creadas por las plantillas de cuentas del ProConta anterior. Sustituida por SubcuentasActivo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentaActivo | COUNTER | no |  | Identificador autonumérico de la fila. |
| IdActivo | LONG | no |  | Activo al que pertenece la subcuenta. |
| IdPlantillaCuentaActivo | LONG | no |  | Plantilla que la creó. |
| IdIdentidadContable | LONG | no |  | Subcuenta (identidad contable); su código en cada ejercicio está en CuentasContables. |
| FechaHoraCreacion | DATETIME | no |  | Fecha y hora en que se creó. |

Índices:
- PK_CuentasActivo (clave primaria): IdCuentaActivo
- UX_CuentasActivo_Plantilla (único): IdActivo, IdPlantillaCuentaActivo

## DetallesLoteAmortizacionActivo

- Dueño funcional: `activos`
- Importe de amortización de cada activo en un lote de amortización del ProConta anterior. El programa actual amortiza desde Contabilidad y no la usa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdDetalleLoteAmortizacion | COUNTER | no |  | Identificador autonumérico del detalle. |
| IdLoteAmortizacion | LONG | no |  | Lote al que pertenece. |
| IdActivo | LONG | no |  | Activo amortizado. |
| Importe | CURRENCY | no |  | Importe de la amortización. |
| IdAsiento | LONG | sí |  | Asiento que la contabilizó. |
| Estado | TEXT(20) | no |  | Estado del detalle. |
| Incidencia | LONGTEXT | sí |  | Problema que impidió contabilizarlo. |

Índices:
- FK_DetallesLoteAmortizacion_Activo: IdActivo
- FK_DetallesLoteAmortizacion_Asiento: IdAsiento
- FK_DetallesLoteAmortizacion_Lote: IdLoteAmortizacion
- PK_DetallesLoteAmortizacion (clave primaria): IdDetalleLoteAmortizacion
- UX_DetallesLoteAmortizacion_Activo (único): IdLoteAmortizacion, IdActivo

Relaciones:
- FK_DetallesLoteAmortizacion_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION
- FK_DetallesLoteAmortizacion_Asiento: (IdAsiento) → Asientos (IdAsiento); borrado SET NULL, actualización NO ACTION
- FK_DetallesLoteAmortizacion_Lote: (IdLoteAmortizacion) → LotesAmortizacionActivo (IdLoteAmortizacion); borrado NO ACTION, actualización NO ACTION

## ImportacionesActivos

- Dueño funcional: `activos/activos-financieros`
- Importaciones de activos desde ficheros externos (ProConta anterior). Hoy está vacía.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdImportacionActivo | COUNTER | no |  | Identificador autonumérico de la importación. |
| TipoOrigen | TEXT(30) | no |  | Tipo de fichero importado. |
| RutaOrigen | TEXT(255) | no |  | Ruta del fichero importado. |
| IdSociedad | TEXT(10) | no |  | Empresa de los activos importados. |
| FechaHora | DATETIME | no |  | Fecha y hora de la importación. |
| HuellaOrigen | TEXT(64) | no |  | Huella SHA-256 del fichero, para no importarlo dos veces. |
| RegistrosLeidos | LONG | no |  | Registros leídos. |
| RegistrosCreados | LONG | no |  | Activos creados. |
| RegistrosOmitidos | LONG | no |  | Registros no importados. |
| Observaciones | LONGTEXT | sí |  | Notas de la importación. |

Índices:
- PK_ImportacionesActivos (clave primaria): IdImportacionActivo
- UX_ImportacionesActivos_Huella (único): TipoOrigen, IdSociedad, HuellaOrigen

## Inmuebles

- Dueño funcional: `activos`
- Tabla **vinculada** a otro fichero: su estructura no se lee desde la maestra.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| Id | LONG | sí |  |  |
| Tipo | BYTE | sí |  |  |
| Nombre | TEXT(255) | sí |  |  |
| Alias | TEXT(80) | sí |  |  |
| RefCatastral | TEXT(30) | sí |  |  |
| FechaCompra | DATETIME | sí |  |  |
| ValorCompra | CURRENCY | sí |  |  |
| CosteCompra | CURRENCY | sí |  |  |
| ValorCatastroSuelo | CURRENCY | sí |  |  |
| ValorCatastroInmueble | CURRENCY | sí |  |  |
| ValorCatastroTotal | CURRENCY | sí |  |  |
| PorcentajeInmueble | SINGLE | sí |  |  |
| ImporteAmortizado | CURRENCY | sí |  |  |
| PorcentajeAmortizacion | SINGLE | sí |  |  |
| PrecioAlquiler | CURRENCY | sí |  |  |
| FechaInicioAlquiler | DATETIME | sí |  |  |
| IdFacturaCompra | LONG | sí |  |  |
| Uno | LONG | sí |  |  |
| Departamento | LONG | sí |  |  |
| SubDepartamento | LONG | sí |  |  |
| TributoMetropolitano | CURRENCY | sí |  |  |

Índices:
- Id: Id
- IdFacturaCompra: IdFacturaCompra
- PrimaryKey (clave primaria): Id

## InstrumentosFinancieros

- Dueño funcional: `activos/activos-financieros`
- Instrumentos financieros (ETF, fondos, acciones…) en los que se invierte, identificados por su ISIN.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdInstrumentoFinanciero | COUNTER | no |  | Identificador autonumérico del instrumento. |
| Nombre | TEXT(255) | no |  | Nombre del instrumento. |
| Isin | TEXT(12) | sí |  | Código ISIN (12 caracteres). |
| Ticker | TEXT(30) | sí |  | Símbolo del instrumento en Yahoo Finance (IWDA.AS); vacío si Yahoo no lo tiene. |
| TipoInstrumento | TEXT(40) | no |  | Tipo: ETF, FONDO, ACCION, BONO u OTRO. |
| MonedaCotizacion | TEXT(3) | no |  | Moneda en la que cotiza (código ISO). |
| UrlInformacion | TEXT(255) | sí |  | Página pública de referencia; no garantiza que ofrezca descarga histórica automatizable. |
| RolCartera | TEXT(50) | sí |  | Papel del instrumento en la cartera (heredado; hoy vacío). |
| EsCandidato | YESNO | no |  | El instrumento pertenece al universo propuesto pero no implica que exista una inversión. |
| EstaActivo | YESNO | no |  | No: el instrumento no se ofrece en las altas nuevas. |
| TickerEodhd | TEXT(40) | sí |  | Símbolo del instrumento en EODHD (IWDA.AS, EUNL.XETRA o ISIN.EUFUND en un fondo). |
| Bolsa | TEXT(60) | sí |  | Bolsa en la que se sigue su cotización (un mismo ISIN puede cotizar en varias). |
| OrigenDatos | TEXT(10) | sí |  | De dónde salieron su nombre y sus símbolos al darlo de alta: YAHOO, EODHD o MANUAL. |

Índices:
- PK_InstrumentosFinancieros (clave primaria): IdInstrumentoFinanciero
- UX_InstrumentosFinancieros_Isin (único): Isin

## LotesAmortizacionActivo

- Dueño funcional: `activos`
- Lotes de amortización por periodo del ProConta anterior. El programa actual amortiza desde Contabilidad y no la usa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLoteAmortizacion | COUNTER | no |  | Identificador autonumérico del lote. |
| IdSociedad | TEXT(10) | no |  | Empresa del lote. |
| FechaDesde | DATETIME | no |  | Primer día del periodo amortizado. |
| FechaHasta | DATETIME | no |  | Último día del periodo amortizado. |
| Estado | TEXT(20) | no |  | Estado del lote. |
| IdLoteProceso | TEXT(100) | no |  | Identificador del proceso que lo generó. |
| FechaHoraCreacion | DATETIME | no |  | Fecha y hora en que se creó. |

Índices:
- PK_LotesAmortizacionActivo (clave primaria): IdLoteAmortizacion
- UX_LotesAmortizacionActivo_Proceso (único): IdLoteProceso

## OperacionesInversion

- Dueño funcional: `activos/activos-financieros`
- Compras y ventas de participaciones de cada activo financiero, con su precio, cambio y gastos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdOperacionInversion | COUNTER | no |  | Identificador autonumérico de la operación. |
| IdActivo | LONG | no |  | Activo financiero de la operación. |
| Tipo | BYTE | no |  | 1 compra, 2 venta. |
| FechaOperacion | DATETIME | no |  | Fecha de la operación. |
| Participaciones | DECIMAL | no |  | Participaciones compradas o vendidas. |
| PrecioUnitario | DECIMAL | no |  | Precio de cada participación, en la moneda de la operación. |
| Moneda | TEXT(3) | no |  | Moneda de la operación (código ISO). |
| TipoCambioEuro | DECIMAL | no |  | Euros por unidad de la moneda de la operación. |
| GastosEur | CURRENCY | no |  | Comisiones y gastos de la operación, en euros. |
| ImporteTotalEur | CURRENCY | no |  | Importe total de la operación en euros, con los gastos. |
| ReferenciaExterna | TEXT(100) | sí |  | Referencia de la operación en el banco o el bróker. |
| Notas | LONGTEXT | sí |  | Notas de la operación. |
| LineaN43 | LONG | sí |  | Movimiento bancario (LineasExtractoBancario) con que se concilió la compra o la venta desde Líneas N43; nulo si no está conciliada. |
| ImporteAntesConciliar | CURRENCY | sí |  | Importe que tenía la operación antes de ponerle el del banco al conciliarla; se recupera al deshacer el asiento de la línea. |

Índices:
- FK_OperacionesInversion_Activo: IdActivo
- IX_OperacionesInversion_LineaN43: LineaN43
- PK_OperacionesInversion (clave primaria): IdOperacionInversion
- UX_OperacionesInversion_Referencia (único): IdActivo, ReferenciaExterna

Relaciones:
- FK_OperacionesInversion_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION

## PlanesAmortizacionActivo

- Dueño funcional: `activos`
- Plan de amortización de cada activo amortizable: desde cuándo, sobre qué base, a qué ritmo y con qué método.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlanAmortizacion | COUNTER | no |  | Identificador autonumérico del plan. |
| IdActivo | LONG | no |  | Activo que se amortiza. |
| FechaInicio | DATETIME | no |  | Fecha desde la que se amortiza. |
| BaseAmortizable | CURRENCY | no |  | Importe que se amortiza (sin el terreno). |
| ValorResidual | CURRENCY | no |  | Valor que queda al final de la vida útil sin amortizar. |
| VidaUtilMeses | LONG | no |  | Vida útil en meses. |
| Metodo | TEXT(20) | no |  | Método de amortización: LINEAL. |
| EstaActivo | YESNO | no |  | No: el plan ya no se aplica (sustituido o terminado). |
| PorcentajeAnual | DECIMAL | sí |  | Porcentaje que se amortiza cada año (3 = 3 %). |

Índices:
- FK_PlanesAmortizacionActivo_Activo: IdActivo
- IX_PlanesAmortizacionActivo_Activo: IdActivo
- PK_PlanesAmortizacionActivo (clave primaria): IdPlanAmortizacion

Relaciones:
- FK_PlanesAmortizacionActivo_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION

## PlantillasCuentasActivo

- Dueño funcional: `activos`
- Cuentas que el ProConta anterior creaba para cada tipo de activo. Sustituida por PlantillasSubcuentasActivo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlantillaCuentaActivo | COUNTER | no |  | Identificador autonumérico de la plantilla. |
| IdTipoActivo | LONG | no |  | Tipo de activo al que se aplica. |
| RolCuenta | TEXT(40) | no |  | Finalidad semántica de la cuenta; evita deducir funciones a partir del prefijo contable. |
| PrefijoCuenta | TEXT(20) | no |  | Prefijo del plan contable de la cuenta que se crea. |
| PlantillaNombre | TEXT(255) | no |  | Nombre de la cuenta que se crea, con el nombre del activo. |
| Orden | SHORT | no |  | Orden de la cuenta en la plantilla. |
| EsObligatoria | YESNO | no |  | Sí: el activo tiene que tener esta cuenta. |
| EstaActiva | YESNO | no |  | No: la plantilla no se aplica. |

Índices:
- PK_PlantillasCuentasActivo (clave primaria): IdPlantillaCuentaActivo
- UX_PlantillasCuentasActivo_Rol (único): IdTipoActivo, RolCuenta

## PlantillasSubcuentasActivo

- Dueño funcional: `activos`
- Subcuentas que se crean para cada tipo de activo: qué tipo de subcuenta y con qué prefijo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlantillaSubcuentaActivo | COUNTER | no |  | Identificador autonumérico de la línea de plantilla. |
| IdTipoActivo | LONG | no |  | Tipo de activo al que se aplica. |
| IdTipoSubcuentaActivo | LONG | no |  | Tipo de subcuenta que se crea (nombre y rol). |
| Prefijo | TEXT(7) | no |  | Prefijo del plan contable de la subcuenta (p. ej. 2110000). |
| Orden | SHORT | no |  | Orden de la línea en la plantilla. |
| EstaActiva | YESNO | no |  | No: la línea no se aplica a los activos nuevos. |

Índices:
- FK_PlantillasSubcuentasActivo_Tipo: IdTipoActivo
- FK_PlantillasSubcuentasActivo_TipoSubcuenta: IdTipoSubcuentaActivo
- IX_PlantillasSubcuentasActivo_TipoSubcuenta: IdTipoSubcuentaActivo
- PK_PlantillasSubcuentasActivo (clave primaria): IdPlantillaSubcuentaActivo
- UX_PlantillasSubcuentasActivo_Linea (único): IdTipoActivo, IdTipoSubcuentaActivo

Relaciones:
- FK_PlantillasSubcuentasActivo_Tipo: (IdTipoActivo) → TiposActivo (IdTipoActivo); borrado NO ACTION, actualización NO ACTION
- FK_PlantillasSubcuentasActivo_TipoSubcuenta: (IdTipoSubcuentaActivo) → TiposSubcuentaActivo (IdTipoSubcuentaActivo); borrado NO ACTION, actualización NO ACTION

## SubcuentasActivo

- Dueño funcional: `activos`
- Subcuentas de cada activo, creadas por las plantillas de su tipo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSubcuentaActivo | COUNTER | no |  | Identificador autonumérico de la fila. |
| IdActivo | LONG | no |  | Activo al que pertenece la subcuenta. |
| IdPlantillaSubcuentaActivo | LONG | no |  | Línea de plantilla que la creó (da su rol). |
| IdIdentidadContable | LONG | no |  | Subcuenta (identidad contable); su código en cada ejercicio está en CuentasContables. |
| FechaHoraCreacion | DATETIME | no |  | Fecha y hora en que se creó. |
| AsignadaAMano | YESNO | no | False | La subcuenta ya existía y el operador la eligió para esta línea de la plantilla al dar de alta el activo (o en «Generar las que falten…»): conserva su nombre y no se renombra con el del activo. |

Índices:
- FK_SubcuentasActivo_Activo: IdActivo
- FK_SubcuentasActivo_Identidad: IdIdentidadContable
- FK_SubcuentasActivo_Plantilla: IdPlantillaSubcuentaActivo
- IX_SubcuentasActivo_Identidad: IdIdentidadContable
- IX_SubcuentasActivo_PlantillaLinea: IdPlantillaSubcuentaActivo
- PK_SubcuentasActivo (clave primaria): IdSubcuentaActivo
- UX_SubcuentasActivo_Plantilla (único): IdActivo, IdPlantillaSubcuentaActivo

Relaciones:
- FK_SubcuentasActivo_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION
- FK_SubcuentasActivo_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_SubcuentasActivo_Plantilla: (IdPlantillaSubcuentaActivo) → PlantillasSubcuentasActivo (IdPlantillaSubcuentaActivo); borrado NO ACTION, actualización NO ACTION

## SubcuentasActivoOmitidas

- Dueño funcional: `activos`
- Líneas de la plantilla de su tipo que el operador decidió no crear para un activo (opción «No crear»): no cuentan como subcuentas que le faltan.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSubcuentaActivoOmitida | COUNTER | no |  | Identificador autonumérico de la fila. |
| IdActivo | LONG | no |  | Activo. |
| IdPlantillaSubcuentaActivo | LONG | no |  | Línea de la plantilla que no se crea para ese activo. |
| FechaHoraCreacion | DATETIME | no |  | Cuándo se decidió no crearla. |

Índices:
- FK_SubcuentasActivoOmitidas_Activo: IdActivo
- FK_SubcuentasActivoOmitidas_Plantilla: IdPlantillaSubcuentaActivo
- IX_SubcuentasActivoOmitidas_Plantilla: IdPlantillaSubcuentaActivo
- PK_SubcuentasActivoOmitidas (clave primaria): IdSubcuentaActivoOmitida
- UX_SubcuentasActivoOmitidas_Linea (único): IdActivo, IdPlantillaSubcuentaActivo

Relaciones:
- FK_SubcuentasActivoOmitidas_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION
- FK_SubcuentasActivoOmitidas_Plantilla: (IdPlantillaSubcuentaActivo) → PlantillasSubcuentasActivo (IdPlantillaSubcuentaActivo); borrado NO ACTION, actualización NO ACTION

## TiposActivo

- Dueño funcional: `activos`
- Tipos de activo (vivienda, local, vehículo, inversión financiera…) con su categoría y si se amortizan por defecto.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdTipoActivo | COUNTER | no |  | Identificador autonumérico del tipo. |
| Codigo | TEXT(30) | no |  | Código del tipo, único y estable. |
| Nombre | TEXT(100) | no |  | Nombre del tipo que se ve al dar de alta un activo. |
| Categoria | TEXT(30) | no |  | Familia del tipo (inmueble, vehículo, financiero…). |
| EsAmortizablePredeterminado | YESNO | no |  | Valor que se propone en «Se amortiza» al crear un activo del tipo. |
| EstaActivo | YESNO | no |  | No: el tipo no se ofrece en las altas nuevas. |

Índices:
- PK_TiposActivo (clave primaria): IdTipoActivo
- UX_TiposActivo_Codigo (único): Codigo

## TiposSubcuentaActivo

- Dueño funcional: `activos`
- Tipos de subcuenta de los activos: nombre con [TOKEN] (se sustituye por el nombre corto del activo), descripción y rol.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdTipoSubcuentaActivo | COUNTER | no |  | Identificador autonumérico del tipo de subcuenta. |
| Nombre | TEXT(255) | no |  | Nombre de la subcuenta con [TOKEN], que se sustituye por el nombre corto del activo (p. ej. «IBI [TOKEN]»). |
| Descripcion | TEXT(255) | sí |  | Para qué sirve la subcuenta. |
| Rol | TEXT(30) | no |  | Papel en los procesos: ACTIVO, TERRENO, AMORTIZACION_ACUMULADA, GASTO_AMORTIZACION, INGRESO_ALQUILER o LIBRE. |
| EstaActivo | YESNO | no |  | No: el tipo no se usa en las plantillas nuevas. |

Índices:
- PK_TiposSubcuentaActivo (clave primaria): IdTipoSubcuentaActivo
- UX_TiposSubcuentaActivo_Nombre (único): Nombre

