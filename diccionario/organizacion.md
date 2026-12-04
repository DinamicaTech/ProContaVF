<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · organizacion

## CargosSociedad

- Dueño funcional: `organizacion/sociedades-ejercicios`
- Personas con un cargo en la sociedad que piden los modelos: administradores, titulares reales, secretario del consejo y representantes legales (contabilidad/modelos-tributarios).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCargoSociedad | COUNTER | no |  | Identificador del cargo. |
| IdSociedad | TEXT(3) | no |  | Sociedad. |
| IdTercero | LONG | no |  | Persona o entidad que tiene el cargo (su NIF, nombre y domicilio salen de su ficha de tercero). |
| Cargo | TEXT(20) | no |  | ADMINISTRADOR, TITULAR_REAL, SECRETARIO o REPRESENTANTE. |
| FechaNacimiento | DATETIME | sí |  | Fecha de nacimiento del titular real (página 2 bis del 200). |
| Nacionalidad | TEXT(2) | sí |  | Nacionalidad del titular real, código ISO de dos letras (vacía: ES). |
| PaisResidencia | TEXT(2) | sí |  | País de residencia del titular real, código ISO de dos letras (vacío: ES). |
| FechaPoder | DATETIME | sí |  | Fecha del poder del representante legal (200 y 390). |
| Notaria | TEXT(12) | sí |  | Notaría (u «otros») del poder del representante legal. |
| FechaDesde | DATETIME | sí |  | Desde cuándo tiene el cargo (vacía: siempre). |
| FechaHasta | DATETIME | sí |  | Hasta cuándo tiene el cargo (vacía: sigue). |
| Activo | YESNO | no |  | Si el cargo está vigente. |
| Notas | TEXT(255) | sí |  | Notas libres. |

Índices:
- FK_CargosSociedad_Sociedad: IdSociedad
- FK_CargosSociedad_Tercero: IdTercero
- IX_CargosSociedad_Sociedad: IdSociedad, Cargo
- PK_CargosSociedad (clave primaria): IdCargoSociedad

Relaciones:
- FK_CargosSociedad_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION
- FK_CargosSociedad_Tercero: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## FormasPago

- Dueño funcional: `organizacion/formas-pago`
- Formas de pago y cobro (transferencia, recibo domiciliado, metálico…), comunes a todas las empresas. Los códigos son los del ERP.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| Id | BYTE | no |  | Código de la forma de pago (el del ERP). |
| Descripcion | TEXT(100) | no |  | Nombre de la forma de pago que se ve en facturas y listas. |
| SEPA | YESNO | no |  | Sí: se cobra por recibo domiciliado (remesa SEPA) en la cuenta del cliente. |

Índices:
- PK_FormasPago (clave primaria): Id

## FormasPagoSociedad

- Dueño funcional: `organizacion/formas-pago`
- Subcuenta y cuenta bancaria de cada forma de pago en cada empresa: dónde se contabilizan los cobros y pagos hechos con ella.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdFormaPagoSociedad | COUNTER | no |  | Identificador autonumérico de la fila. |
| IdFormaPago | BYTE | no |  | Forma de pago. |
| IdSociedad | TEXT(3) | no |  | Empresa. |
| IdIdentidadContable | LONG | sí |  | Subcuenta (identidad contable) en la que se contabilizan los cobros y pagos de esta forma de pago en la empresa. |
| IdCuentaBancaria | LONG | sí |  | Cuenta bancaria de la empresa (CuentasBancarias) en la que se cobra esta forma de pago; su IBAN sale en las facturas, por ejemplo en las transferencias. |

Índices:
- FK_FPS_FormaPago: IdFormaPago
- FK_FPS_Identidad: IdIdentidadContable
- FK_FPS_Sociedad: IdSociedad
- PK_FormasPagoSociedad (clave primaria): IdFormaPagoSociedad
- UX_FPS_SociedadForma (único): IdSociedad, IdFormaPago

Relaciones:
- FK_FPS_FormaPago: (IdFormaPago) → FormasPago (Id); borrado NO ACTION, actualización NO ACTION
- FK_FPS_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_FPS_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## Sociedades

- Dueño funcional: `organizacion/sociedades-ejercicios`
- Maestro vigente de empresas emisoras.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSociedad | TEXT(3) | no |  | Código estable de la empresa. Clave primaria de tres caracteres, procedente de Sociedades.Codigo. |
| Nombre | TEXT(255) | no |  | Nombre o denominación vigente de la empresa. |
| CIF | TEXT(10) | no |  | NIF/CIF de la empresa obligada a expedir las facturas. |
| Cuenta113ParaCuadres | TEXT(10) | sí |  | Cuenta 113 utilizada en procesos de cuadre contable. |
| Cuenta570Tesoreria | TEXT(10) | sí |  | Cuenta contable 570 utilizada para movimientos de caja o tesorería. |
| DireccionFiscal | TEXT(255) | sí |  | Domicilio fiscal de la empresa; sale en sus facturas como domicilio del emisor y es obligatorio para validarlas. |
| CodigoPostalFiscal | TEXT(20) | sí |  | Código postal del domicilio fiscal de la empresa. |
| PoblacionFiscal | TEXT(100) | sí |  | Población del domicilio fiscal de la empresa. |
| ProvinciaFiscal | TEXT(100) | sí |  | Provincia del domicilio fiscal de la empresa. |
| RutaDocumentos | TEXT(255) | sí |  | Carpeta base de los documentos de la empresa: PDF de facturas de venta y compra, logo y gestor documental. |
| Telefono | TEXT(30) | sí |  | Teléfono de la empresa; sale en sus facturas junto al domicilio del emisor. |
| Logo | TEXT(255) | sí |  | Fichero JPG o PNG del logo que sale en las facturas; si la ruta es relativa, dentro de RutaDocumentos. Vacío: sale el nombre de la empresa. |
| IbanDomiciliacion | TEXT(34) | sí |  | IBAN de la cuenta en que se domicilian las autoliquidaciones que salen a ingresar (303 y demás modelos). |
| ValorNominalParticipacion | CURRENCY | sí |  | Valor nominal de cada participación social en euros; con las participaciones de cada socio da su capital en el acta del reparto de dividendos. |
| Cnae | TEXT(4) | sí |  | Código CNAE-2025 (cuatro cifras) de la actividad principal: lo piden el 200, el 202 y el 390. |
| UltimaConsultaModelosAeat | DATETIME | sí |  | Fecha y hora de la última consulta a la AEAT de lo presentado por la sociedad (pantalla Modelos tributarios). |

Índices:
- IX_Empresas_CIF: CIF
- PK_Empresas (clave primaria): IdSociedad

## SociedadesEjercicios

- Dueño funcional: `organizacion/sociedades-ejercicios`
- Ejercicios de cada empresa con su configuración: forma de pago por defecto, IVA, prorrata, cuentas de los procesos, carpeta de compras e Impuesto sobre Sociedades.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSociedadEjercicio | COUNTER | no |  | Identificador autonumérico del ejercicio de la empresa. |
| IdSociedad | TEXT(3) | sí |  | Empresa a la que pertenece el ejercicio. |
| Ejercicio | TEXT(4) | sí |  | Año del ejercicio, cuatro cifras (p. ej. 2026). |
| Nombre | TEXT(255) | sí |  | Etiqueta del ejercicio en el selector (p. ej. «DINAMICA 2026»). No sale en las facturas. |
| FormaPagoDefecto | LONG | sí |  | Forma de pago que se propone en las facturas nuevas del ejercicio. |
| TrimestreActivo | LONG | sí |  | Trimestre de trabajo de compras (1 a 4); se cambia desde el aviso del trimestre en Compras. |
| Activa | YESNO | no |  | Sí: el ejercicio se ofrece al elegir el de trabajo. No indica si está cerrado. |
| CuentaSuplido | TEXT(255) | sí |  | Cuenta de los importes suplidos (gastos pagados en nombre del cliente que se le repercuten sin IVA), grupo 55. |
| CuentaIVAIntracomunitarioRepercutidoServicios | TEXT(10) | sí |  | Cuenta 477 del IVA autorrepercutido en las compras de servicios a otro país de la UE. |
| CuentaIVAIntracomunitarioRepercutidoBienes | TEXT(10) | sí |  | Cuenta 477 del IVA autorrepercutido en las adquisiciones intracomunitarias de bienes. |
| CuentaIVAIntracomunitarioSoportadoServicios | TEXT(10) | sí |  | Cuenta 472 del IVA soportado deducible de las compras de servicios a otro país de la UE. |
| CuentaIVAIntracomunitarioSoportadoBienes | TEXT(10) | sí |  | Cuenta 472 del IVA soportado deducible de las adquisiciones intracomunitarias de bienes. |
| CuentaIVAInversionSujetoPasivoRepercutido | TEXT(10) | sí |  | Cuenta 477 del IVA autorrepercutido en las compras con inversión del sujeto pasivo. |
| CuentaIVAInversionSujetoPasivoSoportado | TEXT(10) | sí |  | Cuenta 472 del IVA soportado deducible de las compras con inversión del sujeto pasivo. |
| CuentaRetencionServicios | TEXT(10) | sí |  | Cuenta 4751 de las retenciones de IRPF practicadas a profesionales y actividades (modelo 111). |
| CuentaRetencionAlquileres | TEXT(10) | sí |  | Cuenta 4751 de las retenciones de IRPF practicadas en alquileres de locales (modelo 115). |
| PorcentajeProrrataAñoAnterior | SINGLE | sí |  | Prorrata definitiva del año anterior, que se aplica como provisional en este ejercicio (14 = 14 %). La rellena la regularización de la prorrata. |
| EjercicioCerrado | YESNO | no | No | Sí: el ejercicio está cerrado y no admite operaciones contables nuevas. Lo cambia el cierre de contabilidad. |
| TipoIVAGeneral | SINGLE | sí |  | Tipo general de IVA del ejercicio (%), el de la autorrepercusión y la importación en compras. Vacío: el más alto de los tipos de IVA activos. |
| CuentaIVAImportacion | TEXT(10) | sí |  | Cuenta 472 del IVA soportado en las importaciones (el del DUA). |
| CuentaRedondeoGastos | TEXT(10) | sí |  | Cuenta de gasto (p. ej. 659) que recoge los céntimos que faltan al Debe para cuadrar un asiento. |
| CuentaRedondeoIngresos | TEXT(10) | sí |  | Cuenta de ingreso (p. ej. 759) que recoge los céntimos que sobran al Debe para cuadrar un asiento. |
| CarpetaFacturasCompra | TEXT(255) | sí |  | Carpeta de los PDF de compra del ejercicio, relativa a la carpeta de documentos de la empresa (p. ej. 2026\Proveedores). |
| CuentaHaciendaAcreedoraIva | TEXT(10) | sí |  | Cuenta del IVA a ingresar en la liquidación (vacía: 4750000). |
| CuentaHaciendaDeudoraIva | TEXT(10) | sí |  | Cuenta del IVA a compensar o devolver en la liquidación (vacía: 4700000). |
| CuentaAjustesNegativosIva | TEXT(10) | sí |  | Cuenta del IVA no deducible y de los ajustes a pagar más en la liquidación (vacía: 6341000). |
| CuentaAjustesPositivosIva | TEXT(10) | sí |  | Cuenta de los ajustes a pagar menos en la liquidación (vacía: 6391000). |
| PorcentajeRetencionDividendos | DECIMAL | sí |  | Retención de los dividendos del ejercicio, en porcentaje (vacía: 19 %). |
| CuentaReservasDividendos | TEXT(10) | sí |  | Cuenta de reservas de la que salen los dividendos (vacía: 1130000). |
| PorcentajeProrrataDefinitiva | DECIMAL | sí |  | Prorrata definitiva del ejercicio en porcentaje (20 = 20 %), la que se regulariza en el 4T; vacía mientras no se fije. Se copia como prorrata del año anterior del ejercicio siguiente. |
| CuentaRegularizacionProrrata | TEXT(10) | sí |  | Cuenta de la regularización anual de la prorrata (vacía: 4729001); la salda la liquidación del IVA del 4T. |
| TipoImpuestoSociedades | DECIMAL | sí |  | Tipo general del Impuesto sobre Sociedades del ejercicio, en porcentaje (vacío: 25 %). |
| LimiteTramoReducidoIS | CURRENCY | sí |  | Base imponible hasta la que se aplica el tipo reducido del IS (vacía: sin tramo, todo al general). |
| TipoTramoReducidoIS | DECIMAL | sí |  | Tipo del tramo reducido del IS, en porcentaje. |
| BonificacionViviendasIS | DECIMAL | sí |  | Bonificación del IS por alquiler de viviendas, en porcentaje de la cuota que les corresponde (vacía: sin bonificación). |
| PrefijosAjustesIS | TEXT(255) | sí |  | Prefijos de las cuentas que se listan como posibles ajustes fiscales del IS, separados por comas (vacío: 678, 669, 778, 760, 766, 666). |
| CuentaImpuestoSociedades | TEXT(10) | sí |  | Cuenta del gasto por impuesto corriente (vacía: 6300000). |
| CuentaHaciendaAcreedoraIS | TEXT(10) | sí |  | Cuenta del IS a ingresar (vacía: 4752000). |
| CuentaHaciendaDeudoraIS | TEXT(10) | sí |  | Cuenta del IS a devolver (vacía: 4709000). |
| CuentaCreditoPerdidasIS | TEXT(10) | sí |  | Cuenta del crédito por pérdidas a compensar (vacía: 4745000). |
| CuentaImpuestoDiferidoIS | TEXT(10) | sí |  | Cuenta del gasto por impuesto diferido al aplicar el crédito por pérdidas (vacía: 6301000). |
| CuentaResultadoEjercicio | TEXT(10) | sí |  | Subcuenta del resultado del ejercicio: la regularización del cierre salda contra ella los grupos 6 y 7 (vacía: 1290000). |
| CuentaFacturasPendientesRecibir | TEXT(10) | sí |  | Cuenta de facturas pendientes de recibir: recibe al Haber el gasto supuesto a 31/12 y se salda el 1/1 del siguiente (vacía: 4009000). |
| CuentaGastoFacturasPendientes | TEXT(10) | sí |  | Cuenta de gasto de las facturas pendientes de recibir de los proveedores sin cuenta de gasto por defecto ni facturas (vacía: 6299000). |
| TipoIvaFacturasPendientes | DECIMAL | sí |  | Tipo de IVA, en porcentaje, con que se saca la base de un proveedor sin facturas: saldo / (1 + tipo) (vacío: 21 %). |
| PeriodicidadAmortizacion | TEXT(12) | sí |  | Cada cuánto se graba el asiento de amortización de los activos: ANUAL, TRIMESTRAL o MENSUAL (vacía: anual). |
| UmbralCentimosResiduales | CURRENCY | sí |  | Saldo, en valor absoluto, por debajo del cual una subcuenta tiene céntimos residuales que se saldan a 31/12 contra las cuentas de redondeo (vacío: 1,00 €). También lo usa el aviso de Inicio. |
| CuentaReservaLegal | TEXT(10) | sí |  | Cuenta de reserva legal de la aplicación del resultado (vacía: 1120000). |
| CuentaResultadosNegativos | TEXT(10) | sí |  | Cuenta de resultados negativos de ejercicios anteriores de la aplicación del resultado (vacía: 1210000). |
| PersonalFijo | DOUBLE | sí |  | Plantilla media de personal fijo del ejercicio (casilla 00041 del 200). |
| PersonalNoFijo | DOUBLE | sí |  | Plantilla media de personal no fijo del ejercicio (casilla 00042 del 200). |
| OpcionFinesSociales | YESNO | no |  | Opción del 0,7 % de la cuota íntegra para fines sociales en el 200 (clave 00073). |
| CuentaPerdidasInmovilizado | TEXT(10) | sí |  | Cuenta de las pérdidas en la baja o venta de un activo (671): recibe al Debe lo que falta para cuadrar el asiento de baja. |
| CuentaBeneficiosInmovilizado | TEXT(10) | sí |  | Cuenta de los beneficios en la venta de un activo (771): recibe al Haber lo que sobra en el asiento de baja. |
| CuentaAnticiposDividendos | TEXT(10) | sí |  | Cuenta de anticipos de dividendos del ejercicio (551; opcional). Si tiene saldo deudor, el reparto de dividendos ofrece imputarlo a un socio (526 al Debe, esta cuenta al Haber). |

Índices:
- FK_Sociedades_SociedadesEjercicios: IdSociedad
- PK_SociedadesEjercicios (clave primaria): IdSociedadEjercicio

Relaciones:
- FK_Sociedades_SociedadesEjercicios: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## TiposRetencion

- Dueño funcional: `organizacion/sociedades-ejercicios`
- Porcentajes de retención de IRPF que se ofrecen en las facturas recibidas, con su clase y vigencia.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdTipoRetencion | COUNTER | no |  | Identificador autonumérico del tipo de retención. |
| Porcentaje | DECIMAL | no |  | Porcentaje de retención (15 = 15 %). |
| Descripcion | TEXT(100) | no |  | Texto que sale junto al porcentaje en el desplegable de la factura. |
| Clase | BYTE | no |  | Modelo en el que se declara: 1 actividades y profesionales (111), 2 arrendamientos (115). |
| VigenteDesde | DATETIME | sí |  | Primer día en que se aplica. Vacía: sin límite. |
| VigenteHasta | DATETIME | sí |  | Último día en que se aplica. Vacía: sin límite. |
| Activo | YESNO | no |  | No: no se ofrece en las facturas aunque esté vigente. |

Índices:
- PK_TiposRetencion (clave primaria): IdTipoRetencion

