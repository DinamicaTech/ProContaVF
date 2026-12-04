<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · compras

## ConfiguracionReconocimientoFacturasCompra

- Dueño funcional: `compras/reconocimiento`
- Cómo se leen los PDF de las facturas de compra en cada empresa: si se usa el reconocimiento, el OCR de Textract y los umbrales de confianza.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConfiguracion | COUNTER | no |  | Identificador autonumérico de la configuración. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece la configuración. |
| Activo | YESNO | no |  | Sí: se reconocen los datos de los PDF nuevos. Empieza desactivado hasta configurar la empresa. |
| SociedadTieneVies | YESNO | no |  | Sí: la empresa está inscrita en el VIES y puede hacer operaciones intracomunitarias. |
| UsarTextract | YESNO | no |  | Sí: los PDF escaneados (sin texto) se leen con el OCR de AWS Textract. |
| UmbralAceptacion | DECIMAL | no |  | Confianza mínima (0 a 1) para dar por bueno un dato reconocido sin pedir revisión. |
| UmbralDiscrepanciaImporte | CURRENCY | no |  | Diferencia máxima en euros entre el total leído y la suma de bases, cuotas y retención para no pedir revisión. |
| Version | LONG | no |  | Número de versión de la configuración; sube en cada cambio y evita que dos personas se pisen al guardar a la vez. |

Índices:
- FK_CRFC_Sociedad: IdSociedad
- PK_ConfiguracionReconocimientoFC (clave primaria): IdConfiguracion
- UX_CRFC_Sociedad (único): IdSociedad

Relaciones:
- FK_CRFC_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## DesglosesFacturaCompra

- Dueño funcional: `compras/factura-compra`
- Desglose por tipo de IVA de cada factura de compra: base y cuota de cada tipo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdDesgloseFacturaCompra | COUNTER | no |  | Identificador autonumérico del desglose. |
| IdRegistro | LONG | no |  | Factura de compra a la que pertenece. |
| Orden | SHORT | no |  | Orden del desglose dentro de la factura. |
| TipoIVA | DECIMAL | no |  | Tipo de IVA, en porcentaje (21 = 21 %; 0 para lo exento). |
| BaseImponible | CURRENCY | no |  | Base imponible a este tipo, en euros. |
| CuotaIVA | CURRENCY | no |  | Cuota de IVA a este tipo, en euros. |
| Confianza | DECIMAL | sí |  | Confianza del reconocimiento en este desglose (0 a 1); vacía si se escribió a mano. |
| Evidencia | TEXT(255) | sí |  | Texto del PDF del que se sacó el desglose. |

Índices:
- FK_DFC_FacturaCompra: IdRegistro
- PK_DesglosesFacturaCompra (clave primaria): IdDesgloseFacturaCompra
- UX_DFC_FacturaOrden (único): IdRegistro, Orden

Relaciones:
- FK_DFC_FacturaCompra: (IdRegistro) → FacturasCompra (IdRegistro); borrado NO ACTION, actualización NO ACTION

## FacturasCompra

- Dueño funcional: `compras/factura-compra`
- Facturas recibidas (de compra y de gastos): PDF, proveedor, importes, retención, divisa, contabilización y reconocimiento. Hereda columnas del ERP; las que solo tiene el ERP quedan vacías en las nuevas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRegistro | COUNTER | no |  | Identificador autonumérico de la factura de compra. |
| IdSociedad | LONG | sí |  | Columna heredada del ERP (su empresa numérica); no se migra ni se usa. La empresa y el ejercicio están en IdSociedadEjercicio. |
| Sociedad | TEXT(3) | sí |  | Código de la empresa (heredado del ERP); el bueno es IdSociedadEjercicio. |
| Ejercicio | TEXT(4) | sí |  | Año del ejercicio (heredado del ERP); el bueno es IdSociedadEjercicio. |
| CuentaContableProveedor | TEXT(30) | sí |  | Código de la subcuenta del proveedor en el ejercicio de la factura. |
| NumeroFactura | TEXT(255) | sí |  | Número de la factura del proveedor, limpio (solo letras y dígitos). |
| Fecha | DATETIME | sí |  | Fecha de expedición de la factura. |
| Concepto | TEXT(255) | sí |  | Concepto de la factura que se ve en la lista. |
| ConceptoGasto | TEXT(10) | sí |  | Código de la cuenta de gasto (grupo 6, o 2, 406, 407 o 480) a la que va la base. |
| CuentaFormaPago | TEXT(255) | sí |  | Cuenta de la forma de pago grabada por el ERP (dato heredado; la de ProContaVF es IdFormaPago). |
| FechaVencimiento | TEXT(255) | sí |  | Vencimiento tal como venía del ERP, como texto (puede tener varios vencimientos); no se convierte a fecha. |
| Pagada | YESNO | no |  | Sí: la factura está pagada (dato heredado del ERP). |
| Archivo | TEXT(255) | sí |  | Ruta del PDF guardada por el ERP; se usa si falta ArchivoOriginal. |
| MD5 | TEXT(32) | sí |  | Huella MD5 de los bytes del PDF, en hexadecimal; identifica el PDF para no registrarlo dos veces. |
| ImporteBI | CURRENCY | sí |  | Base imponible total de la factura, en euros. |
| ImporteIVA | CURRENCY | sí |  | Cuota de IVA total de la factura, en euros. |
| ImporteTotal | CURRENCY | sí |  | Total de la factura en euros (si viene en otra moneda, ya convertido). |
| ImporteBI0 | CURRENCY | sí |  | Base exenta (heredada del ERP; ahora va en DesglosesFacturaCompra). |
| ImporteBI1 | CURRENCY | sí |  | Base del primer tipo de IVA (heredada del ERP; ahora va en DesglosesFacturaCompra). |
| ImporteBI2 | CURRENCY | sí |  | Base del segundo tipo de IVA (heredada del ERP; ahora va en DesglosesFacturaCompra). |
| ImporteBI3 | CURRENCY | sí |  | Base del tercer tipo de IVA (heredada del ERP; ahora va en DesglosesFacturaCompra). |
| ImporteBI4 | CURRENCY | sí |  | Base del cuarto tipo de IVA (heredada del ERP; ahora va en DesglosesFacturaCompra). |
| TipoIVA1 | SINGLE | sí |  | Primer tipo de IVA (heredado del ERP; ahora va en DesglosesFacturaCompra). |
| TipoIVA2 | SINGLE | sí |  | Segundo tipo de IVA (heredado del ERP; ahora va en DesglosesFacturaCompra). |
| TipoIVA3 | SINGLE | sí |  | Tercer tipo de IVA (heredado del ERP; ahora va en DesglosesFacturaCompra). |
| TipoIVA4 | SINGLE | sí |  | Cuarto tipo de IVA (heredado del ERP; ahora va en DesglosesFacturaCompra). |
| Exportada | YESNO | no |  | Sí: la factura está contabilizada, aquí o en el ERP. |
| DIAAPU | SHORT | sí |  | Diario del asiento en ContaSol (heredado del ERP); con ASIAPU identifica el asiento importado. |
| FECAPU | DATETIME | sí |  | Fecha del asiento en ContaSol (heredada del ERP). |
| ASIAPU | LONG | sí |  | Número del asiento en ContaSol (heredado del ERP); la migración lo traduce a IdAsientoContable. |
| FechaHoraExportacion | DATETIME | sí |  | Fecha y hora en que se contabilizó. |
| ArchivoOriginal | TEXT(255) | sí |  | Ruta completa del PDF de la factura. |
| FechaHoraRegistro | DATETIME | sí |  | Fecha y hora en que se registró la factura en el programa. |
| Duplicada | YESNO | no |  | Sí: el ERP la marcó como duplicada de otra. |
| Carpeta | TEXT(255) | sí |  | Carpeta del proveedor en la que está el PDF (primer nivel bajo la carpeta de compras); sirve para reconocer al proveedor. |
| NombreFichero | TEXT(255) | sí |  | Nombre del fichero PDF, sin la carpeta. |
| TipoOperacion | LONG | sí |  | Tipo de operación: 0 nacional, 1 intracomunitaria, 2 importación. |
| TipoProducto | LONG | sí |  | Tipo de producto: 1 servicios, 2 bienes. |
| IVASuplido | CURRENCY | sí |  | IVA de un suplido (heredado del ERP; no se migra). |
| IdRegistroFacturaImportacionSuplido | LONG | sí |  | Factura de importación a la que se refiere el suplido (heredado del ERP; no se migra). |
| IdRegistroFacturaTransporte | LONG | sí |  | Factura de transporte relacionada (heredado del ERP; no se migra). |
| NotasFactura | LONGTEXT | sí |  | Notas internas de la factura; no afectan al asiento. |
| TextoAsiento | LONGTEXT | sí |  | Texto del asiento en el ERP (heredado; no se migra). |
| ImporteDolares | CURRENCY | sí |  | Importe en dólares de la factura (heredado del ERP); la migración lo pasa a Divisa = USD e ImporteTotalDivisa. |
| NIF | TEXT(255) | sí |  | NIF del proveedor tal como venía en la factura. |
| PorcentajeRetencion | SINGLE | sí |  | Porcentaje de retención de IRPF (15 = 15 %). |
| TipoRetencion | BYTE | sí |  | Clase de la retención: 1 actividades y profesionales (111), 2 arrendamientos (115). |
| IdRegistroIVA | LONG | sí |  | Registro del libro de IVA soportado (IVASoportado) de la factura. |
| InversionSujetoPasivo | YESNO | no |  | Sí: la factura lleva inversión del sujeto pasivo y el IVA se autorrepercute. |
| LineaN43 | LONG | sí |  | Línea del extracto bancario (N43) con la que está conciliado el pago; vacía si no está conciliada. |
| ASIAPURectificativa | LONG | sí |  | Asiento de ContaSol de la rectificativa (heredado del ERP; no se migra). |
| IdRegistroIVARectificativa | LONG | sí |  | Registro de IVA de la rectificativa (heredado del ERP; no se migra). |
| Suplido | CURRENCY | sí |  | Importe suplido: gasto que el proveedor paga por cuenta nuestra, sin IVA, que suma al total. |
| IdDepartamento | LONG | sí |  | Departamento del ERP (heredado); con IdSubDepartamento da el centro de coste, que ahora está en IdCentroCoste. |
| IdSubDepartamento | LONG | sí |  | Subdepartamento del ERP (heredado); la migración lo traduce a IdCentroCoste. |
| IdSociedadEjercicio | LONG | sí |  | Empresa y ejercicio de la factura. |
| IdProveedor | LONG | sí |  | Proveedor de la factura; puede faltar en las históricas del ERP. |
| ImporteRetencion | CURRENCY | sí |  | Importe de la retención de IRPF, en euros. |
| Divisa | TEXT(3) | sí |  | Moneda de la factura, código ISO (EUR si es en euros). |
| ImporteTotalDivisa | CURRENCY | sí |  | Total en la moneda original de la factura. |
| TipoCambioAplicado | DECIMAL | sí |  | Euros por unidad de la moneda original con que se convirtió el total. |
| FechaTipoCambio | DATETIME | sí |  | Fecha del tipo de cambio aplicado. |
| IdRegistroFacturaRectificada | LONG | sí |  | Factura del mismo proveedor a la que rectifica (en rectificativas y abonos). |
| NombreProveedorAeat | TEXT(150) | sí |  | Razón social del proveedor según la AEAT o el VIES al comprobar su NIF. |
| ConfianzaImportacion | DECIMAL | sí |  | Confianza global del reconocimiento del PDF (0 a 1); no sustituye la revisión fiscal. |
| RequiereRevisionImportacion | YESNO | no | False | Sí: alguien tiene que revisar los datos reconocidos antes de contabilizar. |
| FuenteImportacion | TEXT(10) | sí |  | De dónde salen los datos: ERP (migrados) o pdf-local (leídos del PDF en el programa). |
| LOGImportacion | LONGTEXT | sí |  | Traza técnica del reconocimiento del PDF. |
| Version | LONG | no | 0 | Número de versión de la factura; sube en cada cambio y evita que dos personas se pisen al guardar a la vez. |
| IdCentroCoste | LONG | sí |  | Centro de coste de la factura (lo usa también la prorrata del IVA). |
| IdFormaPago | BYTE | sí |  | Forma de pago de la factura; su subcuenta en la empresa sale de FormasPagoSociedad. |
| IdAsientoContable | LONG | sí |  | Asiento vigente de la factura si la contabilizó ProContaVF; vacío si no está contabilizada o lo hizo el ERP. |
| IdAsientoAnulado | LONG | sí |  | Contra-asiento que anuló su asiento anterior al deshacer la exportación o re-exportar. |
| GeneracionExportacion | LONG | sí |  | Número de la exportación contable (lote) en la que se contabilizó; permite deshacer el lote entero. |
| OrigenDocumento | TEXT(10) | sí |  | De dónde llegó el PDF: «carpeta» (la del proveedor), «raiz» (la carpeta raíz) o «email». |
| ConceptoFactura | TEXT(255) | sí |  | Concepto leído de la factura (qué se compra), entero. |
| ConceptoAbreviado | TEXT(60) | sí |  | Concepto abreviado (unos 40 caracteres) que va en las descripciones de los apuntes. |

Índices:
- FK_FacturasCompra_AsientoAnulado: IdAsientoAnulado
- FK_FacturasCompra_AsientoContable: IdAsientoContable
- FK_FacturasCompra_CentroCoste: IdCentroCoste
- FK_FacturasCompra_FormaPago: IdFormaPago
- FK_FacturasCompra_Proveedor: IdProveedor
- FK_FacturasCompra_Rectificada: IdRegistroFacturaRectificada
- IX_FacturasCompra_CentroCoste: IdCentroCoste
- IX_FacturasCompra_MD5: MD5
- IX_FacturasCompra_Proveedor: IdProveedor
- IX_FacturasCompra_SociedadEjercicio: IdSociedadEjercicio
- UX_FacturasCompra_IdRegistro (único): IdRegistro

Relaciones:
- FK_FacturasCompra_AsientoAnulado: (IdAsientoAnulado) → Asientos (IdAsiento); borrado SET NULL, actualización NO ACTION
- FK_FacturasCompra_AsientoContable: (IdAsientoContable) → Asientos (IdAsiento); borrado SET NULL, actualización NO ACTION
- FK_FacturasCompra_CentroCoste: (IdCentroCoste) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_FacturasCompra_FormaPago: (IdFormaPago) → FormasPago (Id); borrado NO ACTION, actualización NO ACTION
- FK_FacturasCompra_Proveedor: (IdProveedor) → Proveedores (IdProveedor); borrado NO ACTION, actualización NO ACTION
- FK_FacturasCompra_Rectificada: (IdRegistroFacturaRectificada) → FacturasCompra (IdRegistro); borrado NO ACTION, actualización NO ACTION

## FacturasRecurrentesDescartadas

- Dueño funcional: `compras/facturas-recurrentes-pendientes`
- Periodos de facturas recurrentes de un proveedor que el operador ha descartado con «No llegará» (compras/facturas-recurrentes-pendientes); «Volver a esperarla» borra la fila.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdFacturaRecurrenteDescartada | COUNTER | no |  | Identificador del descarte. |
| IdSociedad | TEXT(3) | no |  | Sociedad de trabajo en la que se descartó. |
| IdProveedor | LONG | no |  | Proveedor cuya factura no llegará. |
| Periodo | DATETIME | no |  | Primer día del mes en que se esperaba la factura. |
| FechaHora | DATETIME | no |  | Fecha y hora en que se descartó. |
| Operador | TEXT(100) | sí |  | Operador que la descartó. |

Índices:
- FK_FRD_Proveedor: IdProveedor
- PK_FacturasRecurrentesDescartadas (clave primaria): IdFacturaRecurrenteDescartada
- UX_FacturasRecurrentesDescartadas_Periodo (único): IdSociedad, IdProveedor, Periodo

Relaciones:
- FK_FRD_Proveedor: (IdProveedor) → Proveedores (IdProveedor); borrado NO ACTION, actualización NO ACTION

## PlantillasReconocimientoCompra

- Dueño funcional: `compras/reconocimiento`
- Dónde está cada dato (NIF, número, fecha, total, concepto) en las facturas de un proveedor; se aprende al guardar una factura revisada y se aplica a las siguientes.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlantilla | COUNTER | no |  | Identificador autonumérico de la plantilla. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece. |
| Carpeta | TEXT(255) | no |  | Carpeta del proveedor (o su NIF si no hay carpeta) a cuyas facturas se aplica. |
| Campo | TEXT(10) | no |  | Dato que localiza: nif, numero, fecha, total o concepto. |
| Pagina | SHORT | no |  | Página del PDF en la que está el dato. |
| Ancla | TEXT(120) | no |  | Rótulo que precede al valor en el PDF (p. ej. «Nº factura»). |
| Posicion | TEXT(10) | no |  | Dónde está el valor respecto al rótulo: «derecha» (en la misma línea) o «debajo» (en la línea de abajo). |
| Palabras | SHORT | no |  | Cuántas palabras ocupa el valor. |
| X | DOUBLE | no |  | Posición horizontal del rótulo en la página. |
| Y | DOUBLE | no |  | Posición vertical del rótulo en la página. |
| DesplazamientoX | DOUBLE | no |  | Distancia horizontal entre el rótulo y el valor. |
| Aciertos | LONG | no |  | Veces que la plantilla ha encontrado el valor. |
| FechaAlta | DATETIME | no |  | Fecha y hora en que se aprendió. |
| FechaUso | DATETIME | no |  | Fecha y hora de la última vez que se aplicó. |
| NIF | TEXT(20) | sí |  | NIF del proveedor al que pertenece la plantilla. |

Índices:
- FK_PRC_Sociedad: IdSociedad
- IX_PRC_SociedadCarpeta: IdSociedad, Carpeta
- IX_PRC_SociedadNif: IdSociedad, NIF
- PK_PlantillasReconocimientoCompra (clave primaria): IdPlantilla

Relaciones:
- FK_PRC_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## TextosClaveCompra

- Dueño funcional: `compras/factura-compra`
- Textos que, si aparecen en una factura de compra, deciden su cuenta de gasto o su centro de coste (por empresa).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdTextoClave | COUNTER | no |  | Identificador autonumérico del texto clave. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece. |
| Texto | TEXT(100) | no |  | Texto que se busca en la factura; único por empresa. |
| IdIdentidadContable | LONG | sí |  | Cuenta de gasto que se propone si aparece el texto; vacía si solo decide el centro. |
| IdCentroCoste | LONG | sí |  | Centro de coste que se propone si aparece el texto; vacío si solo decide la cuenta. |

Índices:
- FK_TCC_CentroCoste: IdCentroCoste
- FK_TCC_Identidad: IdIdentidadContable
- FK_TCC_Sociedad: IdSociedad
- PK_TextosClaveCompra (clave primaria): IdTextoClave
- UX_TCC_SociedadTexto (único): IdSociedad, Texto

Relaciones:
- FK_TCC_CentroCoste: (IdCentroCoste) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_TCC_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_TCC_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

