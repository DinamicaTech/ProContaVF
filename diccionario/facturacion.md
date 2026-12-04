<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · facturacion

## AlojamientosAvaibook

- Dueño funcional: `facturacion/reservas`
- Alojamiento de Avaibook de una sociedad y el activo al que corresponden sus reservas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAlojamientoAvaibook | COUNTER | no |  | Identificador interno. |
| IdSociedad | TEXT(3) | no |  | Sociedad. |
| IdExterno | TEXT(40) | no |  | Identificador del alojamiento en Avaibook (accommodationId). |
| Nombre | TEXT(255) | sí |  | Nombre del alojamiento en Avaibook. |
| IdActivo | LONG | sí |  | Activo relacionado de sus reservas; vacío, sus reservas no se importan. |
| Activo | YESNO | no |  | Si se importan sus reservas. |

Índices:
- FK_AlojamientosAvaibook_Activo: IdActivo
- PK_AlojamientosAvaibook (clave primaria): IdAlojamientoAvaibook
- UX_AlojamientosAvaibook_SociedadExterno (único): IdSociedad, IdExterno

Relaciones:
- FK_AlojamientosAvaibook_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION

## Conceptos

- Dueño funcional: `facturacion/conceptos`
- Catálogo de conceptos facturables y su imputación contable predeterminada por sociedad y ejercicio.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConcepto | LONG | no |  | Identificador manual y único del concepto; permite conservar los identificadores migrados del ERP. |
| IdSociedadEjercicio | LONG | no |  | Sociedad y ejercicio para los que se configura el concepto. Relacionado con Sociedades.IdSociedad. |
| IdTipoConcepto | LONG | sí |  | Clasificación opcional del concepto. Relacionado con TiposConcepto.IdTipoConcepto. |
| Nombre | TEXT(255) | no |  | Descripción abreviada que aparece como encabezado de la línea en la factura. |
| Descripcion | LONGTEXT | sí |  | Descripción extensa y multilínea que aparece debajo del nombre en la factura. |
| CuentaContable | TEXT(7) | sí |  | Cuenta contable de venta predeterminada, con hasta 7 caracteres, utilizada en la exportación contable. |
| IdDepartamento | LONG | sí |  | Departamento analítico predeterminado. Corresponde a F_DEP.CODDEP. |
| IdCentroCoste | LONG | sí |  | Centro de coste predeterminado. Corresponde a F_CDP.CODCDP dentro del departamento indicado. |
| PrecioUnitario | CURRENCY | sí | 0 | Precio unitario predeterminado al insertar el concepto en una factura. |
| TipoIVA | DOUBLE | sí |  | Porcentaje de IVA predeterminado al insertar el concepto en una factura. |
| Activo | YESNO | no | True | Indica si el concepto puede utilizarse en nuevas facturas. |
| Notas | LONGTEXT | sí |  | Observaciones internas sobre el concepto, no visibles para el cliente. |
| IdSociedad | TEXT(3) | sí |  | Empresa a la que pertenece el concepto; vale para todos sus ejercicios. |
| IdIdentidadContable | LONG | sí |  | Cuenta de venta del concepto (identidad contable); su código en cada ejercicio está en CuentasContables. |

Índices:
- FK_Conceptos_CentroCoste: IdCentroCoste
- FK_Conceptos_Identidad: IdIdentidadContable
- FK_Conceptos_TiposConcepto: IdTipoConcepto
- FK_SociedadesEjercicios_Conceptos: IdSociedadEjercicio
- IX_Conceptos_CentroCoste: IdDepartamento, IdCentroCoste
- IX_Conceptos_IdSociedad: IdSociedadEjercicio
- IX_Conceptos_IdTipoConcepto: IdTipoConcepto
- IX_Conceptos_Nombre: Nombre
- IX_Conceptos_Sociedad: IdSociedad
- PK_Conceptos (clave primaria): IdConcepto

Relaciones:
- FK_Conceptos_CentroCoste: (IdCentroCoste) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_Conceptos_F_DEP: (IdDepartamento) → F_DEP (CODDEP); borrado NO ACTION, actualización NO ACTION
- FK_Conceptos_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_Conceptos_TiposConcepto: (IdTipoConcepto) → TiposConcepto (IdTipoConcepto); borrado NO ACTION, actualización NO ACTION
- FK_SociedadesEjercicios_Conceptos: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## ConexionesAvaibook

- Dueño funcional: `facturacion/reservas`
- Conexión de una sociedad con la API de propietario de Avaibook.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSociedad | TEXT(3) | no |  | Sociedad. |
| Activa | YESNO | no |  | Si se puede importar. |
| Direccion | TEXT(255) | no |  | Dirección de la API (https://api.avaibook.com/api/owner/). |
| SecretoProtegido | LONGTEXT | sí |  | Token de la API, cifrado. |
| ImportarDesde | DATETIME | sí |  | Primera fecha de entrada que se importa (las anteriores vienen del ERP). |
| UltimaImportacion | DATETIME | sí |  | Fecha y hora de la última importación. |
| OperadorUltimaImportacion | TEXT(100) | sí |  | Operador de la última importación. |
| ResumenUltimaImportacion | LONGTEXT | sí |  | Resumen de la última importación, sin datos personales. |

Índices:
- PK_ConexionesAvaibook (clave primaria): IdSociedad

## Contratos

- Dueño funcional: `facturacion/contratos`
- Contratos de alquiler que pueden originar facturación periódica.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdContrato | COUNTER | no |  | Identificador autonumérico del contrato. Clave primaria. |
| FechaFirma | DATETIME | sí |  | Fecha en la que se firmó el contrato. |
| IdInmueble | LONG | no |  | Inmueble objeto del contrato. Referencia futura a Inmuebles.Id. |
| FechaInicio | DATETIME | no |  | Fecha de inicio de vigencia del contrato. |
| FechaFin | DATETIME | sí |  | Fecha opcional de finalización del contrato; no puede ser anterior a FechaInicio. |
| ImporteMensual | CURRENCY | no | 0 | Importe mensual base pactado en el contrato. |
| FormaDePago | BYTE | sí |  | Código de la forma de pago. Referencia futura a FormasPago.Codigo. |
| DiaDePago | BYTE | no | 0 | Día mensual previsto de pago: 0 indica sin día fijo; valores permitidos de 0 a 31. |
| ImporteIBI | CURRENCY | sí | 0 | Importe de IBI repercutido según el contrato. |
| ImporteComunidad | CURRENCY | sí | 0 | Importe de gastos de comunidad repercutido según el contrato. |
| ImporteBasuras | CURRENCY | sí | 0 | Importe de tasas de basuras repercutido según el contrato. |
| CondicionesEspeciales | LONGTEXT | sí |  | Texto libre con cláusulas o condiciones especiales del contrato. |
| IdSociedad | TEXT(3) | no |  | Empresa permanente propietaria del contrato. Relación con Empresas.IdEmpresa; no depende del ejercicio contable. |
| IdCliente | LONG | sí |  | Cliente titular del contrato. Referencia a Clientes.IdCliente. |
| TipoIncremento | BYTE | sí |  | Tipo de revision anual: 0 o nulo = sin revision; 1 = IPC; 2 = IRAV. |
| ValorIncremento | DOUBLE | sí |  | Porcentaje oficial de IPC o IRAV materializado para la proxima revision. |
| FechaActualizacionValorIncremento | DATETIME | sí |  | Fecha en que se consulto y materializo el porcentaje oficial. |
| FechaAplicacionIncremento | DATETIME | sí |  | Primer dia del periodo de facturacion desde el que se aplicara el incremento. |
| FechaAplicadaIncremento | DATETIME | sí |  | Fecha en que el incremento se aplico efectivamente a la factura programada. |
| Notas | LONGTEXT | sí |  | Observaciones internas y registro legible de las actualizaciones del contrato. |

Índices:
- FK_Contratos_Clientes: IdCliente
- FK_FormasPago_Contratos: FormaDePago
- FK_Sociedades_Contratos: IdSociedad
- IX_Contratos_FechaInicio: FechaInicio
- IX_Contratos_FormaDePago: FormaDePago
- IX_Contratos_IdEmpresa: IdSociedad
- IX_Contratos_IdInmueble: IdInmueble
- PK_Contratos (clave primaria): IdContrato

Relaciones:
- FK_Contratos_Clientes: (IdCliente) → Clientes (IdCliente); borrado NO ACTION, actualización NO ACTION
- FK_FormasPago_Contratos: (FormaDePago) → FormasPago (Id); borrado NO ACTION, actualización NO ACTION
- FK_Inmuebles_Contratos: (IdInmueble) → Inmuebles (Id); borrado NO ACTION, actualización NO ACTION
- FK_Sociedades_Contratos: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## DesglosesIVARepercutido

- Dueño funcional: `facturacion/factura-venta`
- Desglose por tipo de IVA de cada registro del libro de IVA repercutido (IVARepercutido), con las claves de VeriFactu y del SII.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdDesgloseIVARepercutido | COUNTER | no |  | Identificador autonumérico del desglose. |
| IdIVARepercutido | LONG | no |  | Registro del libro de IVA repercutido al que pertenece. |
| Orden | LONG | no |  | Orden del desglose dentro del registro. |
| ClaveRegimen | TEXT(10) | sí |  | Clave de régimen de la operación según la AEAT (01 régimen general…). |
| CalificacionOperacion | TEXT(30) | no |  | Calificación de la operación según la AEAT: S1 sujeta y no exenta, S2 con inversión del sujeto pasivo, E1–E6 exenta, N1–N2 no sujeta. |
| CausaExencion | TEXT(10) | sí |  | Causa de exención (E1 a E6) cuando la operación está exenta; vacía si no. |
| BaseImponible | CURRENCY | no |  | Base imponible de este tipo de IVA, en euros. |
| TipoIVA | DECIMAL | no |  | Tipo de IVA aplicado, en porcentaje (21 = 21 %). |
| CuotaRepercutida | CURRENCY | no |  | Cuota de IVA repercutida, en euros. |
| TipoRecargoEquivalencia | DECIMAL | no |  | Tipo del recargo de equivalencia, en porcentaje; vacío si no lleva. |
| CuotaRecargoEquivalencia | CURRENCY | no |  | Cuota del recargo de equivalencia, en euros; vacía si no lleva. |
| IdCuentaIVARepercutido | LONG | sí |  | Subcuenta 477 de este desglose; debe ser del mismo ejercicio que el registro. |

Índices:
- FK_DetIVAR_Cabecera: IdIVARepercutido
- PK_DesglosesIVARepercutido (clave primaria): IdDesgloseIVARepercutido

Relaciones:
- FK_DetIVAR_Cabecera: (IdIVARepercutido) → IVARepercutido (IdIVARepercutido); borrado NO ACTION, actualización NO ACTION

## EstadoContratoTerceros

- Dueño funcional: `facturacion/contratos`
- TERCEROS_VF_1 solo ACTIVO después de verificar datos, esquema, índices y relaciones. El marcador se publica al final.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| Contrato | TEXT(40) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 40, obligatorio True. |
| Estado | TEXT(15) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 15, obligatorio True. ACTIVO solo tras postcondiciones verificadas. |
| IdPlan | TEXT(36) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 36, obligatorio True. |
| HuellaPlan | TEXT(64) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 64, obligatorio True. |
| FechaActivacion | DATETIME | sí |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio False. |

Índices:
- PK_EstadoContratoTerceros (clave primaria): Contrato

## EstadosFactura

- Dueño funcional: `facturacion/factura-venta`
- Estados por los que pasa una factura de venta (borrador, validada, rectificada…).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdEstado | BYTE | sí |  | Código del estado: 0 pendiente de validar, 1 validada, 2 rectificada, 3 borrador, 4 rectificación pendiente. |
| Nombre | TEXT(40) | no |  | Nombre del estado que se ve en la lista de facturas. |
| Descripcion | TEXT(255) | sí |  | Qué significa el estado. |
| EsModificable | YESNO | no |  | Sí: la factura en este estado se puede editar. |
| EsTerminal | YESNO | no |  | Sí: es un estado final, del que la factura ya no sale. |

Índices:
- PK_EstadosFactura (clave primaria): IdEstado

## Facturas

- Dueño funcional: `facturacion/factura-venta`
- Cabecera comercial y fiscal de las facturas emitidas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdFactura | COUNTER | no |  | Identificador interno autonumérico de la factura. Clave primaria; no es el número fiscal. |
| IdSociedadEjercicio | LONG | no |  | Sociedad y ejercicio emisor. Referencia futura a Sociedades.IdSociedad. |
| IdSerie | LONG | no |  | Serie utilizada para numerar la factura. Referencia a SeriesFacturacion.IdSerie. |
| NumeroFactura | TEXT(60) | sí |  | Número fiscal completo y visible, incluido el prefijo. Único dentro de cada sociedad. |
| IdCliente | LONG | sí |  | Cliente titular de la factura. Referencia a Clientes.IdCliente. |
| IdContrato | LONG | sí |  | Contrato que originó la factura, si procede. Referencia a Contratos.IdContrato. |
| CIF | TEXT(25) | sí |  | NIF/CIF o identificador fiscal del cliente congelado en el momento de emisión. |
| Nombre | TEXT(150) | sí |  | Nombre habitual del cliente congelado en el momento de emisión. |
| RazonSocial | TEXT(200) | sí |  | Razón social fiscal del cliente congelada en el momento de emisión. |
| PaisCliente | TEXT(2) | sí |  | Código ISO 3166-1 alfa-2 del país del cliente, cuando sea necesario. |
| TipoIdentificacionCliente | BYTE | sí |  | Tipo de identificación AEAT para identificadores extranjeros: 2=NIF-IVA, 3=Pasaporte, 4=Documento oficial del país de residencia, 5=Certificado de residencia, 6=Otro documento probatorio, 7=No censado. |
| NIFEmisor | TEXT(25) | sí |  | NIF del obligado emisor congelado en el momento de emisión. |
| NombreEmisor | TEXT(200) | sí |  | Nombre o razón social del obligado emisor congelado en el momento de emisión. |
| FechaFactura | DATETIME | sí |  | Fecha fiscal de expedición que figura en la factura y se comunica a VeriFactu. |
| FechaOperacion | DATETIME | sí |  | Fecha de realización o devengo de la operación cuando difiere de FechaFactura. |
| FechaInicioValidez | DATETIME | sí |  | Inicio del periodo facturado, por ejemplo el primer día del mes de alquiler. |
| FechaFinValidez | DATETIME | sí |  | Fin del periodo facturado; no puede ser anterior a FechaInicioValidez. |
| FechaCreacion | DATETIME | no | Now() | Fecha y hora interna de creación del borrador. Valor predeterminado: momento actual. |
| FechaHoraEmision | DATETIME | sí |  | Fecha y hora en la que se asigna el número y la factura pasa a ser definitiva e inmutable. No indica por sí sola envío a AEAT. |
| FormaDePago | BYTE | sí |  | Código de la forma de pago pactada. Referencia futura a FormasPago.Codigo. |
| DiaDePago | BYTE | sí |  | Día previsto de pago: 0 indica sin día fijo; valores permitidos de 0 a 31. |
| Descripcion | LONGTEXT | no |  | Descripción de la operación facturada; se utiliza en el registro VeriFactu. |
| NotasInternas | LONGTEXT | sí |  | Observaciones internas que no forman parte del registro VeriFactu. |
| BaseImponible | CURRENCY | no | 0 | Suma de bases imponibles de la factura antes de impuestos y retenciones. |
| IVA | CURRENCY | no | 0 | Total de cuotas de IVA repercutidas. |
| ImporteBruto | CURRENCY | no | 0 | Importe antes de practicar retenciones; normalmente BaseImponible más IVA y otros conceptos. |
| TipoRetencion | SINGLE | sí |  | Porcentaje de retención aplicado a la factura. |
| Retencion | CURRENCY | no | 0 | Importe total retenido, que reduce el importe a pagar. |
| ImporteTotal | CURRENCY | no | 0 | Importe final de la factura después de impuestos y retenciones. |
| TipoFactura | TEXT(2) | no | "F1" | Código oficial del tipo de factura. Referencia a TiposFactura.TipoFactura; F1 por defecto. |
| TipoRectificativa | TEXT(1) | sí |  | Solo para tipos R1-R5: I=rectificación por diferencias; S=rectificación por sustitución; Nulo en facturas no rectificativas. |
| EstadoFactura | BYTE | no | 0 | Estado del ciclo fiscal: 0=PendienteValidar; 1=Validada; 2=Rectificada; 3=Borrador; 4=RectificacionPendiente. Los estados distintos de Borrador no permiten edición directa. |
| IdFacturaRectificada | LONG | sí |  | Factura original corregida por esta factura rectificativa. Referencia única opcional a Facturas.IdFactura. |
| FechaExportacionContable | DATETIME | sí |  | Fecha y hora en que la factura fue exportada definitivamente a contabilidad. |
| IdAsientoContable | LONG | sí |  | Identificador o número del asiento contable generado para la factura. |
| LoteExportacionContable | LONG | sí |  | Lote que agrupó la exportación de la factura. Referencia a LotesExportacionContable.IdLote. |
| PDFFactura | TEXT(255) | sí |  | Ruta del único documento PDF generado para la factura. El archivo no se incrusta en la base de datos. |
| Historial | LONGTEXT | sí |  | Registro cronológico interno en texto, con una línea por evento de la factura: fecha, hora, operador y acción. |
| IdFacturaProgramada | LONG | sí |  | Programacion concreta que origino la factura; vacio para facturas creadas manualmente. |
| IdLoteFacturaProgramada | LONG | sí |  | Lote durante el cual se genero la factura; vacio para facturas creadas manualmente. |
| FechaProgramadaOrigen | DATETIME | sí |  | Fecha prevista de la ocurrencia procesada. Junto con IdFacturaProgramada evita generar dos veces la misma factura. |
| DireccionCliente | TEXT(255) | sí |  | Domicilio fiscal del cliente congelado al validar; los cambios posteriores en su ficha no alteran la factura. |
| CodigoPostalCliente | TEXT(20) | sí |  | Código postal del cliente congelado al validar. |
| PoblacionCliente | TEXT(100) | sí |  | Población del cliente congelada al validar. |
| ProvinciaCliente | TEXT(100) | sí |  | Provincia del cliente congelada al validar. |
| EmailCliente | TEXT(254) | sí |  | Correo del cliente congelado al validar o al enviar la factura. |
| SinVeriFactu | YESNO | no | False | Sí: la factura se validó con VeriFactu desactivado; no se comunica a la AEAT ni lleva QR, tampoco después. |
| Version | LONG | no | 0 | Número de versión de la factura; sube en cada cambio y evita que dos personas se pisen al guardar a la vez. |
| MotivoRectificacion | TEXT(255) | sí |  | Motivo de la rectificación, en las facturas rectificativas. |
| DireccionEmisor | TEXT(255) | sí |  | Domicilio fiscal de la empresa emisora congelado al validar. |
| CodigoPostalEmisor | TEXT(20) | sí |  | Código postal de la empresa emisora congelado al validar. |
| PoblacionEmisor | TEXT(100) | sí |  | Población de la empresa emisora congelada al validar. |
| ProvinciaEmisor | TEXT(100) | sí |  | Provincia de la empresa emisora congelada al validar. |
| IdAsientoAnulado | LONG | sí |  | Contra-asiento que anuló su asiento al deshacer la exportación contable; vacío si no se ha deshecho. |
| GeneracionExportacion | LONG | sí |  | Número de la exportación contable (lote) en la que se contabilizó la factura; permite deshacer el lote entero. |
| LineaN43 | LONG | sí |  | Movimiento bancario (LineasExtractoBancario) con que se cobró la factura, enlazado con «Buscar por importe»: la factura está conciliada. Nulo si no. |
| LineaN43Devolucion | LONG | sí |  | Movimiento bancario con que se devolvió el recibo de Facturas.LineaN43. Nulo si no se devolvió. |
| DescripcionAbreviada | TEXT(120) | sí |  | Descripción corta de la factura («Período: 01/11/2026 - 30/11/2026») que la conciliación N43 añade al concepto de los apuntes de banco. No sale en el PDF. |

Índices:
- EstadosFacturaFacturas: EstadoFactura
- FK_Facturas_Clientes: IdCliente
- FK_Facturas_Contratos: IdContrato
- FK_Facturas_LoteProgramado: IdLoteFacturaProgramada
- FK_Facturas_ProgramacionOrigen: IdFacturaProgramada
- FK_Facturas_Rectificada: IdFacturaRectificada
- FK_Facturas_Series: IdSerie
- FK_Facturas_TiposFactura: TipoFactura
- FK_FormasPago_Facturas: FormaDePago
- FK_LotesExportacionContable_Facturas: LoteExportacionContable
- FK_SociedadesEjercicios_Facturas: IdSociedadEjercicio
- IX_Facturas_EstadoFactura: EstadoFactura
- IX_Facturas_FechaFactura: FechaFactura
- IX_Facturas_IdAsientoContable: IdAsientoContable
- IX_Facturas_IdCliente: IdCliente
- IX_Facturas_IdContrato: IdContrato
- IX_Facturas_IdFacturaProgramada: IdFacturaProgramada
- IX_Facturas_IdLoteFacturaProgramada: IdLoteFacturaProgramada
- IX_Facturas_IdSerie: IdSerie
- IX_Facturas_LineaN43: LineaN43
- IX_Facturas_LineaN43Devolucion: LineaN43Devolucion
- IX_Facturas_LoteExportacionContable: LoteExportacionContable
- IX_Facturas_TipoFactura: TipoFactura
- PK_Facturas (clave primaria): IdFactura
- UX_Facturas_IdFacturaRectificada (único): IdFacturaRectificada
- UX_Facturas_ProgramacionFecha (único): IdFacturaProgramada, FechaProgramadaOrigen
- UX_Facturas_SociedadNumero (único): IdSociedadEjercicio, NumeroFactura

Relaciones:
- EstadosFacturaFacturas: (EstadoFactura) → EstadosFactura (IdEstado); borrado NO ACTION, actualización NO ACTION
- FK_Facturas_Clientes: (IdCliente) → Clientes (IdCliente); borrado NO ACTION, actualización NO ACTION
- FK_Facturas_Contratos: (IdContrato) → Contratos (IdContrato); borrado NO ACTION, actualización NO ACTION
- FK_Facturas_LoteProgramado: (IdLoteFacturaProgramada) → LotesFacturasProgramadas (IdLoteFacturaProgramada); borrado NO ACTION, actualización NO ACTION
- FK_Facturas_ProgramacionOrigen: (IdFacturaProgramada) → FacturasProgramadas (IdFacturaProgramada); borrado NO ACTION, actualización NO ACTION
- FK_Facturas_Rectificada: (IdFacturaRectificada) → Facturas (IdFactura); borrado NO ACTION, actualización NO ACTION
- FK_Facturas_Series: (IdSerie) → SeriesFacturacion (IdSerie); borrado NO ACTION, actualización NO ACTION
- FK_Facturas_TiposFactura: (TipoFactura) → TiposFactura (TipoFactura); borrado NO ACTION, actualización NO ACTION
- FK_FormasPago_Facturas: (FormaDePago) → FormasPago (Id); borrado NO ACTION, actualización NO ACTION
- FK_LotesExportacionContable_Facturas: (LoteExportacionContable) → LotesExportacionContable (IdLote); borrado NO ACTION, actualización NO ACTION
- FK_SociedadesEjercicios_Facturas: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## FacturasProgramadas

- Dueño funcional: `facturacion/programadas`
- Definiciones reutilizables para generar facturas futuras de forma periodica o puntual.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdFacturaProgramada | COUNTER | no |  | Identificador autonumerico de la programacion. |
| IdSociedadEjercicio | LONG | no |  | Sociedad que emitira las facturas generadas. |
| IdContrato | LONG | sí |  | Contrato de origen, si la programacion procede de un contrato. |
| IdCliente | LONG | sí |  | Cliente destinatario de las facturas. |
| IdSerie | LONG | no |  | Serie que se aplicara al emitir cada factura. |
| TipoFactura | TEXT(2) | no | "F1" | Tipo fiscal de las facturas generadas, definido en TiposFactura. |
| FechaInicio | DATETIME | no |  | Fecha desde la que puede ejecutarse la programacion. |
| FechaFin | DATETIME | sí |  | Fecha final opcional; despues de ella no se generan nuevas facturas. |
| DiaEmision | BYTE | sí |  | Dia preferente del mes para generar la factura, de 1 a 31. |
| ProximaFechaEmision | DATETIME | no |  | Siguiente fecha programada pendiente de generar. |
| FechaUltimaGeneracion | DATETIME | sí |  | Fecha y hora de la ultima generacion completada. |
| FormaDePago | BYTE | sí |  | Forma de pago que se copiara a la factura. |
| DiaDePago | BYTE | sí |  | Dia de pago que se copiara a la factura, de 0 a 31. |
| TipoRetencion | SINGLE | sí |  | Porcentaje de retencion aplicable a la factura. |
| Descripcion | LONGTEXT | sí |  | Descripcion general que se copiara a la factura. |
| NotasInternas | LONGTEXT | sí |  | Observaciones internas de la programacion. |
| Activa | YESNO | no | True | Indica si la programacion se incluye en nuevos procesos. |
| FechaAlta | DATETIME | no | Now() | Fecha y hora de creacion de la programacion. |
| OperadorAlta | TEXT(30) | sí |  | Usuario u operador que creo la programacion. |
| Historial | LONGTEXT | sí |  | Registro acumulativo de cambios, ejecuciones y errores. |
| EnviarPorEmail | YESNO | no | False | Indica si, después de validar y generar el PDF, el proceso automático debe enviarlo al cliente. False significa que no se espera ningún envío y no constituye una incidencia. |
| PeriodoDesde | DATETIME | sí |  | Primer día del periodo que factura la próxima factura; avanza con cada una generada. |
| PeriodoHasta | DATETIME | sí |  | Último día del periodo que factura la próxima factura. |
| NumeroRepeticiones | LONG | sí |  | Cuántas facturas se generan en total, como final alternativo a la fecha de fin. Vacío: sin límite. |
| FacturasGeneradas | LONG | no | 0 | Cuántas facturas se han generado ya. |
| AlGenerar | TEXT(10) | no | 'BORRADOR' | Qué se genera: BORRADOR (factura para revisar) o VALIDAR (factura ya validada). |
| Version | LONG | no | 0 | Número de versión de la programación; sube en cada cambio y evita que dos personas se pisen al guardar a la vez. |
| Periodicidad | TEXT(15) | no | 'MENSUAL' | Cada cuánto se factura: MENSUAL, BIMESTRAL, TRIMESTRAL, CUATRIMESTRAL, SEMESTRAL, ANUAL o PUNTUAL. |
| DescripcionAbreviada | TEXT(120) | sí |  | Descripción corta que pasa a cada factura generada; admite %FECHAINICIO% y %FECHAFIN%, que se sustituyen por su periodo. |
| IndiceRevision | TEXT(4) | sí |  | Índice con que se revisa la renta cada año: «IPC» (locales y pisos con contrato anterior al 26/05/2023), «IRAV» (pisos con contrato desde esa fecha) o vacío, sin revisión. |
| FechaProximaRevision | DATETIME | sí |  | Día 1 del mes de la próxima revisión anual de la renta (un año desde la firma). Al aplicar o aplazar un año la revisión pasa al año siguiente. Vacío: sin revisión. |
| AvisoRevision | TEXT(10) | no | 'CORREO' | Cómo se avisa al inquilino de la revisión: «CORREO» (correo con la plantilla «Aviso de revisión de renta») o «MANO» (WhatsApp, carta…: el programa da un texto corto para copiar). |

Índices:
- FK_Clientes_FacturasProgramadas: IdCliente
- FK_FacturasProgramadas_Contratos: IdContrato
- FK_FacturasProgramadas_Series: IdSerie
- FK_FacturasProgramadas_TiposFactura: TipoFactura
- FK_SociedadesEjercicios_FacturasProgramadas: IdSociedadEjercicio
- IX_FacturasProgramadas_IdCliente: IdCliente
- IX_FacturasProgramadas_IdContrato: IdContrato
- IX_FacturasProgramadas_IdSociedad: IdSociedadEjercicio
- IX_FacturasProgramadas_ProximaFecha: Activa, ProximaFechaEmision
- PK_FacturasProgramadas (clave primaria): IdFacturaProgramada

Relaciones:
- FK_Clientes_FacturasProgramadas: (IdCliente) → Clientes (IdCliente); borrado NO ACTION, actualización NO ACTION
- FK_FacturasProgramadas_Contratos: (IdContrato) → Contratos (IdContrato); borrado NO ACTION, actualización NO ACTION
- FK_FacturasProgramadas_Series: (IdSerie) → SeriesFacturacion (IdSerie); borrado NO ACTION, actualización NO ACTION
- FK_FacturasProgramadas_TiposFactura: (TipoFactura) → TiposFactura (TipoFactura); borrado NO ACTION, actualización NO ACTION
- FK_SociedadesEjercicios_FacturasProgramadas: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## FacturasProgramadasBak

- Dueño funcional: `facturacion/programadas`
- Definiciones reutilizables para generar facturas futuras de forma periodica o puntual.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdFacturaProgramada | COUNTER | no |  | Identificador autonumerico de la programacion. |
| IdSociedad | LONG | no |  | Sociedad que emitira las facturas generadas. |
| IdContrato | LONG | sí |  | Contrato de origen, si la programacion procede de un contrato. |
| IdCliente | LONG | no |  | Cliente destinatario de las facturas. |
| IdSerie | LONG | no |  | Serie que se aplicara al emitir cada factura. |
| TipoFactura | TEXT(2) | no | "F1" | Tipo fiscal de las facturas generadas, definido en TiposFactura. |
| FechaInicio | DATETIME | no |  | Fecha desde la que puede ejecutarse la programacion. |
| FechaFin | DATETIME | sí |  | Fecha final opcional; despues de ella no se generan nuevas facturas. |
| Periodicidad | TEXT(12) | no | "MENSUAL" | Frecuencia: MENSUAL, TRIMESTRAL, SEMESTRAL, ANUAL o PUNTUAL. |
| DiaEmision | BYTE | sí |  | Dia preferente del mes para generar la factura, de 1 a 31. |
| ProximaFechaEmision | DATETIME | no |  | Siguiente fecha programada pendiente de generar. |
| FechaUltimaGeneracion | DATETIME | sí |  | Fecha y hora de la ultima generacion completada. |
| FormaDePago | BYTE | sí |  | Forma de pago que se copiara a la factura. |
| DiaDePago | BYTE | sí |  | Dia de pago que se copiara a la factura, de 0 a 31. |
| TipoRetencion | SINGLE | sí |  | Porcentaje de retencion aplicable a la factura. |
| Descripcion | LONGTEXT | sí |  | Descripcion general que se copiara a la factura. |
| NotasInternas | LONGTEXT | sí |  | Observaciones internas de la programacion. |
| Activa | YESNO | no | True | Indica si la programacion se incluye en nuevos procesos. |
| FechaAlta | DATETIME | no | Now() | Fecha y hora de creacion de la programacion. |
| OperadorAlta | TEXT(30) | sí |  | Usuario u operador que creo la programacion. |
| Historial | LONGTEXT | sí |  | Registro acumulativo de cambios, ejecuciones y errores. |

Índices:
- IX_FacturasProgramadas_IdCliente: IdCliente
- IX_FacturasProgramadas_IdContrato: IdContrato
- IX_FacturasProgramadas_IdSociedad: IdSociedad
- IX_FacturasProgramadas_ProximaFecha: Activa, ProximaFechaEmision
- PK_FacturasProgramadas (clave primaria): IdFacturaProgramada

## IndicesRevisionRenta

- Dueño funcional: `facturacion/contratos`
- Índices de revisión de rentas consultados al INE (IPC general, variación anual; IRAV) o escritos a mano, uno por índice y mes.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| Indice | TEXT(4) | no |  | IPC o IRAV. |
| Mes | DATETIME | no |  | Día 1 del mes al que corresponde el dato. |
| Porcentaje | CURRENCY | no |  | Variación anual en tanto por cien publicada por el INE. |
| Serie | TEXT(20) | sí |  | Serie del INE de la que viene el dato (IPC290750, IRAV1) o «MANO» si se escribió a mano. |
| FechaConsulta | DATETIME | no |  | Fecha y hora de la última consulta que devolvió el dato. |

Índices:
- PK_IndicesRevisionRenta (clave primaria): Indice, Mes

## LineasContrato

- Dueño funcional: `facturacion/contratos`
- Líneas periódicas o puntuales que un contrato genera en las facturas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLineaContrato | COUNTER | no |  | Identificador autonumérico interno de la línea de contrato. |
| IdContrato | LONG | no |  | Contrato al que pertenece la línea. Relacionado con Contratos.IdContrato. |
| NumeroLinea | SHORT | no |  | Orden de la línea dentro del contrato. Es único para cada contrato. |
| IdConcepto | LONG | no |  | Concepto facturable utilizado para generar la línea de factura. |
| Descripcion | LONGTEXT | sí |  | Texto extenso opcional que sustituye la descripción predeterminada del concepto al generar la factura. |
| Importe | CURRENCY | no | 0 | Importe unitario que se aplicará al generar la línea de factura. |
| Periodicidad | TEXT(10) | no | "MENSUAL" | Frecuencia de facturación: MENSUAL, TRIMESTRAL, ANUAL o PUNTUAL. |
| MesFacturacion | BYTE | sí |  | Mes de facturación (1 a 12). En periodicidad trimestral indica el primer mes del ciclo; en anual, el mes de emisión. |
| FechaInicio | DATETIME | sí |  | Primera fecha desde la que puede generarse esta línea. Si está vacía se utiliza la fecha de inicio del contrato. |
| FechaFin | DATETIME | sí |  | Última fecha hasta la que puede generarse esta línea. Si está vacía se utiliza la fecha de fin del contrato. |
| Activo | YESNO | no | True | Indica si la línea debe incluirse al generar nuevas facturas del contrato. |

Índices:
- FK_LineasContrato_Conceptos: IdConcepto
- FK_LineasContrato_Contratos: IdContrato
- IX_LineasContrato_IdConcepto: IdConcepto
- PK_LineasContrato (clave primaria): IdLineaContrato
- UX_LineasContrato_ContratoNumero (único): IdContrato, NumeroLinea

Relaciones:
- FK_LineasContrato_Conceptos: (IdConcepto) → Conceptos (IdConcepto); borrado NO ACTION, actualización NO ACTION
- FK_LineasContrato_Contratos: (IdContrato) → Contratos (IdContrato); borrado NO ACTION, actualización NO ACTION

## LineasFactura

- Dueño funcional: `facturacion/factura-venta`
- Líneas comerciales y desglose tributario de las facturas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLineaFactura | COUNTER | no |  | Identificador interno autonumérico de la línea. Clave primaria. |
| IdFactura | LONG | no |  | Factura a la que pertenece la línea. Referencia a Facturas.IdFactura. |
| NumeroLinea | SHORT | no |  | Número de orden de la línea dentro de la factura. Debe ser mayor que cero y único en cada factura. |
| IdConcepto | LONG | sí |  | Concepto de facturación opcional. Referencia futura a un catálogo de conceptos como alquiler, IBI, comunidad o basuras. |
| Descripcion | LONGTEXT | no |  | Descripción visible para el cliente y congelada al emitir la factura. |
| NotasInternas | LONGTEXT | sí |  | Observaciones internas de la línea que no se muestran al cliente ni se envían a VeriFactu. |
| Fecha | DATETIME | sí |  | Fecha de ejecución del servicio de la línea; útil cuando una factura agrupa servicios o alquileres de fechas distintas. |
| Cantidad | DOUBLE | no | 1 | Número de unidades facturadas. Valor predeterminado: 1. |
| PrecioUnitario | CURRENCY | no | 0 | Precio por unidad antes de descuentos e impuestos. |
| DescuentoPorcentaje | DOUBLE | no | 0 | Porcentaje de descuento aplicado, entre 0 y 100. |
| DescuentoImporte | CURRENCY | no | 0 | Importe monetario del descuento aplicado a la línea. |
| BaseImponible | CURRENCY | no | 0 | Base imponible de la línea después de descuentos. |
| Impuesto | TEXT(2) | no | "01" | Código de impuesto AEAT de la lista L1. Valor habitual 01=IVA. |
| ClaveRegimen | TEXT(2) | no | "01" | Clave de régimen fiscal AEAT de las listas L8A/L8B. Valor habitual 01=Régimen general. |
| CalificacionOperacion | TEXT(2) | no | "S1" | Calificación AEAT: S1=Sujeta y no exenta sin inversión del sujeto pasivo; S2=Sujeta y no exenta con inversión; N1=No sujeta por artículos 7, 14 u otros; N2=No sujeta por reglas de localización. |
| CausaExencion | TEXT(2) | sí |  | Causa de exención AEAT cuando proceda: E1, E2, E3, E4, E5 o E6; nulo si la operación no está exenta. |
| TipoIVA | DOUBLE | no | 21 | Porcentaje de IVA aplicado. Valor habitual: 21. |
| CuotaIVA | CURRENCY | no | 0 | Importe de IVA repercutido para la línea. |
| TipoRecargoEquivalencia | DOUBLE | no | 0 | Porcentaje de recargo de equivalencia; 0 cuando no se aplica. |
| CuotaRecargoEquivalencia | CURRENCY | no | 0 | Importe del recargo de equivalencia calculado para la línea. |
| EsSuplido | YESNO | no | False | Indica que la línea corresponde a un suplido y requiere tratamiento separado de la base imponible ordinaria. |
| ImporteTotal | CURRENCY | no | 0 | Importe total congelado de la línea: base imponible más IVA y, en su caso, recargo. |
| Nombre | TEXT(255) | sí |  | Descripción abreviada y visible que encabeza la línea de factura; se copia del concepto y queda congelada. |
| CuentaContable | TEXT(30) | sí |  | Cuenta contable de venta copiada del concepto y congelada para la exportación contable. |
| IdDepartamento | LONG | sí |  | Departamento analítico copiado del concepto y congelado para la exportación contable. |
| IdCentroCoste | LONG | sí |  | Centro de coste copiado del concepto y congelado para la exportación contable. |
| IdActivo | LONG | sí |  | Activo al que corresponde la línea (opcional): lo elige el operador en el editor, lo pone «Facturar ventas…» con el de la venta o lo copia la programada. Lo usa el apartado «Ventas» de la ficha del activo. |

Índices:
- FK_Facturas_LineasFactura: IdFactura
- FK_LineasFactura_Activo: IdActivo
- FK_LineasFactura_CentroCoste: IdCentroCoste
- FK_LineasFactura_Conceptos: IdConcepto
- IX_LineasFactura_Activo: IdActivo
- IX_LineasFactura_IdConcepto: IdConcepto
- IX_LineasFactura_IdFactura: IdFactura
- PK_LineasFactura (clave primaria): IdLineaFactura
- UX_LineasFactura_FacturaNumero (único): IdFactura, NumeroLinea

Relaciones:
- FK_Facturas_LineasFactura: (IdFactura) → Facturas (IdFactura); borrado NO ACTION, actualización NO ACTION
- FK_LineasFactura_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION
- FK_LineasFactura_CentroCoste: (IdCentroCoste) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_LineasFactura_Conceptos: (IdConcepto) → Conceptos (IdConcepto); borrado NO ACTION, actualización NO ACTION

## LineasFacturasProgramadas

- Dueño funcional: `facturacion/programadas`
- Lineas que se copiaran a cada factura creada desde una programacion.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLineaFacturaProgramada | COUNTER | no |  | Identificador autonumerico de la linea programada. |
| IdFacturaProgramada | LONG | no |  | Programacion a la que pertenece la linea. |
| NumeroLinea | SHORT | no |  | Orden de la linea dentro de la programacion. |
| IdConcepto | LONG | sí |  | Concepto de facturacion de origen. |
| Nombre | TEXT(255) | sí |  | Descripcion abreviada que aparecera como titulo de la linea. |
| Descripcion | LONGTEXT | no |  | Descripcion detallada que se copiara a la factura. |
| NotasInternas | LONGTEXT | sí |  | Observaciones no visibles para el cliente. |
| Cantidad | DOUBLE | no | 1 | Numero de unidades facturadas. |
| PrecioUnitario | CURRENCY | no |  | Precio por unidad antes de descuentos e impuestos. |
| DescuentoPorcentaje | DOUBLE | no | 0 | Porcentaje de descuento aplicado. |
| DescuentoImporte | CURRENCY | no | 0 | Importe fijo de descuento aplicado. |
| Impuesto | TEXT(2) | no | "01" | Codigo de impuesto utilizado por VeriFactu. |
| ClaveRegimen | TEXT(2) | no | "01" | Clave del regimen fiscal de la operacion. |
| CalificacionOperacion | TEXT(2) | no |  | Calificacion fiscal de la operacion. |
| CausaExencion | TEXT(2) | sí |  | Causa de exencion cuando la operacion esta exenta. |
| TipoIVA | DOUBLE | no | 21 | Porcentaje de IVA aplicable. |
| TipoRecargoEquivalencia | DOUBLE | no | 0 | Porcentaje de recargo de equivalencia aplicable. |
| EsSuplido | YESNO | no | False | Indica si la linea corresponde a un suplido. |
| CuentaContable | TEXT(30) | sí |  | Cuenta de ventas que se copiara a la linea de factura. |
| IdDepartamento | LONG | sí |  | Departamento analitico asociado. |
| IdCentroCoste | LONG | sí |  | Centro de coste analitico asociado. |
| Activa | YESNO | no | True | Indica si la linea se copiara en nuevas facturas. |
| IdActivo | LONG | sí |  | Activo al que corresponde la línea (opcional); las facturas que genera la programada lo copian. |
| RevisaIndice | YESNO | no | True | Si la línea se actualiza con el índice en la revisión anual (marcada por defecto). Los suplidos nunca se revisan. |

Índices:
- FK_LineasFacturasProgramadas_Activo: IdActivo
- FK_LineasFacturasProgramadas_Cabecera: IdFacturaProgramada
- FK_LineasFacturasProgramadas_CentroCoste: IdCentroCoste
- FK_LineasFacturasProgramadas_Conceptos: IdConcepto
- IX_LineasFacturasProgramadas_Activo: IdActivo
- IX_LineasFacturasProgramadas_Concepto: IdConcepto
- PK_LineasFacturasProgramadas (clave primaria): IdLineaFacturaProgramada
- UX_LineasFacturasProgramadas_Numero (único): IdFacturaProgramada, NumeroLinea

Relaciones:
- FK_LineasFacturasProgramadas_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION
- FK_LineasFacturasProgramadas_Cabecera: (IdFacturaProgramada) → FacturasProgramadas (IdFacturaProgramada); borrado NO ACTION, actualización NO ACTION
- FK_LineasFacturasProgramadas_CentroCoste: (IdCentroCoste) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_LineasFacturasProgramadas_Conceptos: (IdConcepto) → Conceptos (IdConcepto); borrado NO ACTION, actualización NO ACTION

## LotesExportacionContable

- Dueño funcional: `facturacion/factura-venta`
- Lotes de exportación masiva de facturas a contabilidad.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLote | COUNTER | no |  | Identificador autonumérico del lote de exportación contable. Clave primaria. |
| FechaHora | DATETIME | no | Now() | Fecha y hora en la que se creó o ejecutó el lote. Valor predeterminado: momento actual. |
| Operador | TEXT(30) | no |  | Usuario u operador que ejecutó la exportación contable, hasta 30 caracteres. |
| IdSociedadEjercicio | LONG | no |  | Sociedad y ejercicio contable a los que pertenece el lote. Un lote no puede mezclar sociedades. |

Índices:
- FK_SociedadesEjercicios_LotesExportacionContable: IdSociedadEjercicio
- IX_LotesExportacionContable_FechaHora: FechaHora
- IX_LotesExportacionContable_IdSociedad: IdSociedadEjercicio
- PK_LotesExportacionContable (clave primaria): IdLote

Relaciones:
- FK_SociedadesEjercicios_LotesExportacionContable: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## LotesFacturasProgramadas

- Dueño funcional: `facturacion/programadas`
- Ejecuciones del proceso masivo de generacion de facturas programadas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLoteFacturaProgramada | COUNTER | no |  | Identificador autonumerico del lote de generacion. |
| IdSociedadEjercicio | LONG | no |  | Sociedad cuyas programaciones fueron procesadas. |
| FechaHoraInicio | DATETIME | no | Now() | Fecha y hora de inicio del proceso. |
| FechaHoraFin | DATETIME | sí |  | Fecha y hora de finalizacion del proceso. |
| FechaGeneracionHasta | DATETIME | no |  | Fecha limite usada para seleccionar programaciones vencidas. |
| Estado | TEXT(12) | no | "PROCESANDO" | Estado del lote: PROCESANDO, COMPLETADO, ERROR o ANULADO. |
| NumeroProgramaciones | LONG | no | 0 | Numero de programaciones examinadas por el proceso. |
| NumeroFacturasGeneradas | LONG | no | 0 | Numero de facturas creadas correctamente. |
| Operador | TEXT(30) | sí |  | Usuario u operador que inicio el proceso. |
| DescripcionError | LONGTEXT | sí |  | Detalle del error general del lote. |
| Historial | LONGTEXT | sí |  | Registro acumulativo de operaciones realizadas sobre el lote. |

Índices:
- FK_SociedadesEjercicios_LotesFacturasProgramadas: IdSociedadEjercicio
- IX_LotesFacturasProgramadas_Sociedad: IdSociedadEjercicio
- PK_LotesFacturasProgramadas (clave primaria): IdLoteFacturaProgramada

Relaciones:
- FK_SociedadesEjercicios_LotesFacturasProgramadas: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## OrigenesVenta

- Dueño funcional: `facturacion/reservas`
- Origen de las ventas por facturar de una sociedad (Airbnb, Booking, directa…) y cómo se reconoce al importar.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdOrigenVenta | COUNTER | no |  | Identificador del origen. |
| IdSociedad | TEXT(3) | no |  | Sociedad del origen. |
| Codigo | TEXT(20) | no |  | Código corto del origen, único en la sociedad (AIRBNB, BOOKING, DIRECTA). |
| Nombre | TEXT(60) | no |  | Nombre del origen en las pantallas y en la descripción de la factura. |
| TextosImportacion | TEXT(255) | sí |  | Textos con los que llega en una importación (partnerName de Avaibook), separados por punto y coma. |
| EsDirecta | YESNO | no |  | Origen de las reservas que no vienen de un portal (alta propia en Avaibook, motor de reservas). |
| Activo | YESNO | no |  | Solo los activos se ofrecen al dar de alta ventas. |
| CargoCobroPorcentaje | DECIMAL | sí |  | Porcentaje del total de la reserva que la plataforma descuenta del cobro además de la comisión (Booking: 1,3 % de «cargo por servicio de los pagos»); vacío = 0. |
| ReferenciaCobro | TEXT(8) | sí |  | Desde qué fecha de la reserva puede llegar el cobro de la plataforma: ENTRADA o SALIDA; vacío = ENTRADA. |
| DiasCobroTrasSalida | SHORT | sí |  | Días después de la salida en que aún puede llegar el cobro; vacío = 15. |
| DiasCobroHabitualDesde | SHORT | sí |  | Plazo habitual de cobro, días desde la fecha de referencia (inicio): desempata cuando un cobro cuadra con varias reservas; vacío = sin desempate. |
| DiasCobroHabitualHasta | SHORT | sí |  | Plazo habitual de cobro, días desde la fecha de referencia (fin). |

Índices:
- PK_OrigenesVenta (clave primaria): IdOrigenVenta
- UX_OrigenesVenta_SociedadCodigo (único): IdSociedad, Codigo

## PlantillasAvisoRevision

- Dueño funcional: `facturacion/contratos`
- Plantilla del aviso de revisión de renta de cada empresa (Parámetros y tablas › Facturación › «Aviso de revisión de renta»); sin fila, la del programa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSociedad | TEXT(3) | no |  | Empresa (Sociedades.IdSociedad). |
| Asunto | TEXT(255) | no |  | Asunto del correo, con marcadores como %INMUEBLE%. |
| Cuerpo | LONGTEXT | no |  | Texto del correo, con los marcadores %CLIENTE%, %INMUEBLE%, %INDICE%, %MESINDICE%, %PORCENTAJE%, %RENTAACTUAL%, %RENTANUEVA%, %FECHAEFECTO% y %EMPRESA%. |
| TextoCorto | LONGTEXT | no |  | Texto corto para avisar a mano (WhatsApp, SMS…), con los mismos marcadores. |
| FechaModificacion | DATETIME | sí |  | Fecha y hora del último cambio. |
| OperadorModificacion | TEXT(30) | sí |  | Operador del último cambio. |

Índices:
- PK_PlantillasAvisoRevision (clave primaria): IdSociedad

## ReglasVenta

- Dueño funcional: `facturacion/reservas`
- Regla de venta: lo que se propone al facturar las ventas de un origen y un activo (concepto, IVA y cliente).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdReglaVenta | COUNTER | no |  | Identificador de la regla. |
| IdSociedad | TEXT(3) | no |  | Sociedad. |
| IdOrigenVenta | LONG | no |  | Origen de las ventas a las que se aplica. |
| IdActivo | LONG | sí |  | Activo relacionado de las ventas a las que se aplica; vacío, todos los del origen que no tengan regla propia. |
| IdConcepto | LONG | sí |  | Concepto de la línea de factura (nombre y cuenta de venta). |
| CausaExencion | TEXT(2) | sí |  | Causa de exención (E1…E6); vacía, sujeta con el IVA de TipoIva. |
| TipoIva | DECIMAL | sí |  | IVA de la línea (%) cuando no está exenta; vacío, el del concepto. |
| IdCliente | LONG | sí |  | Cliente al que se facturan esas ventas (la plataforma) si la venta no lleva el suyo. |
| Activa | YESNO | no |  | Si la regla se aplica. |
| Agrupar | TEXT(12) | no | 'MENSUAL' | Cada cuánto se agrupan sus ventas en una factura: NO (una por venta), SEMANAL, QUINCENAL, MENSUAL, TRIMESTRAL o ANUAL, por la fecha de referencia. |
| SepararPorActivo | YESNO | no | Yes | Si se hace una factura por activo relacionado; si no, una por origen y periodo con todos sus activos. |
| AlFacturar | TEXT(10) | no | 'BORRADOR' | Qué crea «Facturar todo»: BORRADOR, o VALIDAR (factura numerada, validada y contabilizada). |
| FacturaAlHuesped | YESNO | no | No | Si cada venta se factura a nombre de su huésped (una factura por venta): el huésped se da de alta como cliente con la 430 del cliente de la regla, que comparten todos los huéspedes del origen. |
| IdAcreedor | LONG | sí |  | Acreedor (proveedor) de la plataforma del origen, cuya comisión se compensa contra la 430 del cliente de la regla; vacío si es el mismo tercero que el cliente. |

Índices:
- FK_ReglasVenta_Acreedor: IdAcreedor
- FK_ReglasVenta_Activo: IdActivo
- FK_ReglasVenta_Cliente: IdCliente
- FK_ReglasVenta_Concepto: IdConcepto
- FK_ReglasVenta_Origen: IdOrigenVenta
- IX_ReglasVenta_OrigenActivo: IdSociedad, IdOrigenVenta, IdActivo
- PK_ReglasVenta (clave primaria): IdReglaVenta

Relaciones:
- FK_ReglasVenta_Acreedor: (IdAcreedor) → Proveedores (IdProveedor); borrado NO ACTION, actualización NO ACTION
- FK_ReglasVenta_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION
- FK_ReglasVenta_Cliente: (IdCliente) → Clientes (IdCliente); borrado NO ACTION, actualización NO ACTION
- FK_ReglasVenta_Concepto: (IdConcepto) → Conceptos (IdConcepto); borrado NO ACTION, actualización NO ACTION
- FK_ReglasVenta_Origen: (IdOrigenVenta) → OrigenesVenta (IdOrigenVenta); borrado NO ACTION, actualización NO ACTION

## RevisionesRenta

- Dueño funcional: `facturacion/contratos`
- Revisiones anuales IPC/IRAV de la renta: una por programada y anualidad (FechaRevision), con su porcentaje, su aviso al inquilino y la factura en la que se aplicó.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRevisionRenta | COUNTER | no |  | Identificador de la revisión. |
| IdFacturaProgramada | LONG | no |  | Programada cuya renta se revisa (FacturasProgramadas). |
| FechaRevision | DATETIME | no |  | Anualidad: el día 1 del mes de revisión de la programada cuando se preparó. Con la programada, identifica la revisión (no se repite). |
| FechaEfecto | DATETIME | no |  | Día 1 del mes desde el que rige la nueva renta: la primera factura cuyo periodo empieza en esa fecha o después la lleva. «Aplazar un mes» la mueve. |
| Indice | TEXT(4) | no |  | Índice aplicado: IPC (variación anual del índice general) o IRAV, del INE. |
| MesIndice | DATETIME | sí |  | Día 1 del mes al que corresponde el índice publicado por el INE que se aplica. Vacío si el porcentaje se escribió a mano sin índice. |
| Porcentaje | CURRENCY | sí |  | Incremento en tanto por cien (negativo, baja la renta). Vacío mientras no se conoce el índice. |
| PorcentajeManual | YESNO | no |  | Marcado si el porcentaje lo ha escrito el operador («Modificar incremento»): ya no se actualiza con el último índice del INE. |
| Estado | TEXT(12) | no |  | POR_AVISAR (preparada), AVISADA, APLICADA (la nueva renta ya está en la programada) o APLAZADA (no se aplica esta anualidad). |
| FormaAviso | TEXT(10) | no |  | Cómo se avisa al inquilino, copiado de la programada al prepararla: CORREO o MANO. |
| FechaAviso | DATETIME | sí |  | Fecha y hora en que se avisó al inquilino (correo enviado o aviso a mano anotado). Vacío: sin aviso anotado; la revisión se aplica igual. |
| MedioAviso | TEXT(60) | sí |  | Cómo se avisó: «Correo» o lo que anote el operador (WhatsApp, carta…). |
| IdMensajeCorreo | LONG | sí |  | Correo del aviso (MensajesCorreo), si se envió por correo. |
| IdFacturaAplicada | LONG | sí |  | Factura en cuya generación se aplicó la nueva renta (Facturas). |
| FechaAplicacion | DATETIME | sí |  | Fecha y hora en que se aplicó la nueva renta a la programada. |
| Historial | LONGTEXT | sí |  | Lo que ha pasado con la revisión (preparada, avisada, aplicada, aplazada, modificada), una línea por hecho con fecha y operador. |
| FechaAlta | DATETIME | no |  | Fecha y hora en que se preparó la revisión. |
| Operador | TEXT(30) | sí |  | Operador del último cambio (o «sistema» si la preparó el programa al abrirse). |
| Version | LONG | no |  | Versión de la fila para la concurrencia optimista. |

Índices:
- FK_RevisionesRenta_Programada: IdFacturaProgramada
- IX_RevisionesRenta_Estado: Estado
- IX_RevisionesRenta_Factura: IdFacturaAplicada
- PK_RevisionesRenta (clave primaria): IdRevisionRenta
- UX_RevisionesRenta_ProgramadaFecha (único): IdFacturaProgramada, FechaRevision

Relaciones:
- FK_RevisionesRenta_Programada: (IdFacturaProgramada) → FacturasProgramadas (IdFacturaProgramada); borrado NO ACTION, actualización NO ACTION

## RevisionesRentaLineas

- Dueño funcional: `facturacion/contratos`
- Precio de cada línea de la programada antes y después de una revisión IPC/IRAV, con la marca de si se revisa en esa revisión.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRevisionRenta | LONG | no |  | Revisión a la que pertenece (RevisionesRenta). |
| NumeroLinea | SHORT | no |  | Número de la línea en la programada (LineasFacturasProgramadas.NumeroLinea). |
| Concepto | TEXT(255) | sí |  | Nombre de la línea cuando se preparó o aplicó la revisión, para el historial. |
| Revisa | YESNO | no |  | Si la línea se actualiza en esta revisión (se puede desmarcar solo para esta vez). |
| PrecioAnterior | CURRENCY | no |  | Precio unitario sin IVA antes de la revisión. |
| PrecioNuevo | CURRENCY | no |  | Precio unitario sin IVA después: anterior × (1 + porcentaje/100), redondeado al céntimo (igual al anterior si no se revisa). |

Índices:
- FK_RevisionesRentaLineas_Revision: IdRevisionRenta
- PK_RevisionesRentaLineas (clave primaria): IdRevisionRenta, NumeroLinea

Relaciones:
- FK_RevisionesRentaLineas_Revision: (IdRevisionRenta) → RevisionesRenta (IdRevisionRenta); borrado CASCADE, actualización NO ACTION

## SeriesFacturacion

- Dueño funcional: `facturacion/factura-venta`
- Series y rangos de numeración por sociedad y ejercicio.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSerie | COUNTER | no |  | Identificador autonumérico de la serie de facturación. Clave primaria. |
| IdSociedadEjercicio | LONG | no |  | Sociedad y ejercicio que utiliza la serie. Referencia futura a Sociedades.IdSociedad. |
| Descripcion | TEXT(100) | no |  | Descripción funcional de la serie de facturación. |
| RangoDesde | LONG | no |  | Primer número correlativo permitido para la serie. |
| RangoHasta | LONG | no |  | Último número correlativo permitido para la serie. |
| Prefijo | TEXT(20) | no |  | Texto antepuesto al número correlativo, por ejemplo R2026. |
| UltimoNumero | LONG | sí |  | Último correlativo emitido. Nulo antes de emitir la primera factura; se actualiza transaccionalmente. |
| EsRectificativa | YESNO | no | False | Indica si la serie se utiliza exclusivamente para numerar facturas rectificativas. Solo debe existir una por sociedad. |
| EsPredeterminada | YESNO | no | 0 | Serie normal seleccionada automáticamente al crear una factura manual. Debe existir una sola por sociedad. |

Índices:
- FK_SociedadesEjercicios_SeriesFacturacion: IdSociedadEjercicio
- IX_SeriesFacturacion_IdSociedad: IdSociedadEjercicio
- PK_SeriesFacturacion (clave primaria): IdSerie
- UX_SeriesFacturacion_SociedadPrefijo (único): IdSociedadEjercicio, Prefijo

Relaciones:
- FK_SociedadesEjercicios_SeriesFacturacion: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## TiposConcepto

- Dueño funcional: `facturacion/conceptos`
- Clasificación funcional de los conceptos facturables.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdTipoConcepto | LONG | no |  | Identificador manual del tipo de concepto. |
| Descripcion | TEXT(80) | no |  | Nombre descriptivo del tipo de concepto. |
| Activo | YESNO | no | True | Indica si el tipo puede seleccionarse en nuevas operaciones. |
| Notas | LONGTEXT | sí |  | Observaciones internas sobre el tipo de concepto. |

Índices:
- IX_TiposConcepto_Descripcion: Descripcion
- PK_TiposConcepto (clave primaria): IdTipoConcepto

## TiposDeIVA

- Dueño funcional: `facturacion/factura-venta`
- Tipos de IVA que se ofrecen en facturas y conceptos (21 %, 10 %, 4 %, 0 %…), con su vigencia.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| Id | COUNTER | no |  | Identificador interno autonumérico del tipo de IVA. |
| Valor | DOUBLE | no |  | Porcentaje de IVA que se aplicará; por ejemplo, 21 representa el 21 %. |
| Descripcion | TEXT(100) | no |  | Nombre comprensible del tipo de IVA que se mostrará al operador. |
| Activo | YESNO | no |  | Indica si el tipo de IVA puede seleccionarse en conceptos y líneas de factura. |

Índices:
- PK_TiposDeIVA (clave primaria): Id
- UX_TiposDeIVA_Valor (único): Valor

## TiposFactura

- Dueño funcional: `facturacion/factura-venta`
- Catálogo de tipos de factura admitidos por la AEAT.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| TipoFactura | TEXT(2) | no |  | Código oficial AEAT: F1, F2, F3, R1, R2, R3, R4 o R5. Clave primaria. |
| Descripcion | TEXT(255) | no |  | Descripción fiscal del tipo de factura. |
| EsRectificativa | YESNO | no | False | Indica si el código corresponde a una factura rectificativa: Sí para R1-R5; No para F1-F3. |

Índices:
- PK_TiposFactura (clave primaria): TipoFactura

## TiposOperacion

- Dueño funcional: `facturacion/factura-venta`
- Tipos de operación de IVA (soportado nacional, intracomunitario, importación; repercutido general) con su equivalencia en ContaSol.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdTipoOperacion | COUNTER | no |  | Identificador autonumérico del tipo de operación. |
| Codigo | TEXT(30) | no |  | Código del tipo (p. ej. SOPORTADO_1): libro y código de ContaSol. |
| Nombre | TEXT(150) | no |  | Nombre del tipo de operación. |
| Libro | TEXT(20) | no |  | Libro de IVA al que pertenece: Soportado o Repercutido. |
| CodigoContaSol | LONG | sí |  | Código del tipo de operación en ContaSol (0 nacional, 1 intracomunitaria, 2 importación). |
| EstaActivo | YESNO | no |  | No: el tipo no se ofrece. |

Índices:
- PK_TiposOperacion (clave primaria): IdTipoOperacion
- UX_TiposOperacion_Codigo (único): Codigo

## VentasPorFacturar

- Dueño funcional: `facturacion/reservas`
- Venta registrada antes de facturarla (una reserva, un servicio): se factura después con «Facturar ventas…».

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdVentaPorFacturar | COUNTER | no |  | Identificador de la venta. |
| IdSociedad | TEXT(3) | no |  | Sociedad de la venta. |
| IdOrigenVenta | LONG | no |  | Origen de la venta; con su activo decide la regla de venta (concepto, IVA y cliente por defecto). |
| IdCliente | LONG | sí |  | Cliente propio de la venta (el huésped que pide factura); vacío, el de su regla de venta. |
| IdActivo | LONG | sí |  | Activo relacionado (el piso de la reserva); agrupa las facturas y da el centro de coste de la línea. |
| IdConcepto | LONG | sí |  | Concepto propio de la venta; vacío, el de su regla de venta. |
| FechaReferencia | DATETIME | no |  | Fecha que decide el mes en que se factura: la de entrada del huésped. |
| FechaFin | DATETIME | sí |  | Fecha final (la de salida del huésped). |
| Cantidad | DECIMAL | no |  | Cantidad de la línea (noches). |
| Importe | CURRENCY | no |  | Importe total que se factura: lo que paga el huésped, comisión incluida. |
| Comision | CURRENCY | sí |  | Comisión de la plataforma; no entra en la factura emitida. |
| TipoIva | DECIMAL | sí |  | IVA propio de la venta (%); vacío (y sin causa de exención), el de su regla de venta. |
| CausaExencion | TEXT(2) | sí |  | Causa de exención propia de la venta (E1…E6); vacía (y sin IVA), la de su regla de venta. |
| Descripcion | TEXT(255) | sí |  | Descripción de la línea de factura. |
| Referencia | TEXT(60) | sí |  | Referencia externa (código de la reserva en la plataforma). |
| Titular | TEXT(150) | sí |  | Nombre del huésped o titular. Dato personal: no sale en informes ni diagnósticos. |
| Anulada | YESNO | no |  | Venta anulada (reserva cancelada): no se factura. |
| MotivoAnulacion | TEXT(255) | sí |  | Por qué se anuló. |
| FacturadaFuera | YESNO | no |  | Facturada fuera de ProContaVF (en el ERP): no se vuelve a facturar. |
| IdFactura | LONG | sí |  | Factura (borrador o validada) en la que está; vacío, pendiente. |
| Fuente | TEXT(12) | no |  | De dónde viene: MANUAL, AVAIBOOK o ERP. |
| IdExterno | TEXT(80) | sí |  | Identificador en la fuente (externalId de Avaibook, Id del ERP); reconoce la venta al reimportar. |
| Huella | TEXT(64) | sí |  | Huella de los datos importados, para saber si han cambiado en la fuente. |
| Incidencia | TEXT(255) | sí |  | Último cambio de la fuente que no se ha podido aplicar (venta ya facturada). |
| Notas | LONGTEXT | sí |  | Notas internas. |
| FechaAlta | DATETIME | no |  | Fecha y hora del alta. |
| OperadorAlta | TEXT(100) | sí |  | Operador o proceso que la dio de alta. |
| FechaModificacion | DATETIME | sí |  | Fecha y hora del último cambio. |
| Version | LONG | no |  | Versión de la fila (concurrencia optimista). |
| EmailTitular | TEXT(255) | sí |  | Email del huésped que da Avaibook (dato personal): reconoce al huésped que repite al darlo de alta como cliente. |
| TelefonoTitular | TEXT(50) | sí |  | Teléfono del huésped que da Avaibook (dato personal), que pasa a su ficha de cliente. |

Índices:
- FK_VentasPorFacturar_Activo: IdActivo
- FK_VentasPorFacturar_Cliente: IdCliente
- FK_VentasPorFacturar_Concepto: IdConcepto
- FK_VentasPorFacturar_Origen: IdOrigenVenta
- IX_VentasPorFacturar_Externo: IdSociedad, Fuente, IdExterno
- IX_VentasPorFacturar_Factura: IdFactura
- IX_VentasPorFacturar_Fecha: IdSociedad, FechaReferencia
- PK_VentasPorFacturar (clave primaria): IdVentaPorFacturar

Relaciones:
- FK_VentasPorFacturar_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION
- FK_VentasPorFacturar_Cliente: (IdCliente) → Clientes (IdCliente); borrado NO ACTION, actualización NO ACTION
- FK_VentasPorFacturar_Concepto: (IdConcepto) → Conceptos (IdConcepto); borrado NO ACTION, actualización NO ACTION
- FK_VentasPorFacturar_Origen: (IdOrigenVenta) → OrigenesVenta (IdOrigenVenta); borrado NO ACTION, actualización NO ACTION

## VeriFactuConfiguracion

- Dueño funcional: `facturacion/verifactu`
- Configuración de la integración VeriFactu para cada sociedad y ejercicio.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdVeriFactuConfiguracion | COUNTER | no |  | Identificador autonumérico interno de la configuración VeriFactu. |
| Activo | YESNO | no | False | Indica si la emisión y remisión VeriFactu está habilitada para esta sociedad. |
| Entorno | TEXT(10) | sí | "PRUEBAS" | Entorno de comunicación: PRUEBAS o PRODUCCION. |
| CertificateThumbprint | TEXT(64) | sí |  | Huella digital del certificado instalado en el almacén de certificados de Windows. Método recomendado. |
| CertificateSerial | TEXT(100) | sí |  | Número de serie del certificado instalado; alternativa a CertificateThumbprint. |
| CertificatePath | TEXT(255) | sí |  | Ruta a un certificado PFX; alternativa al certificado instalado en Windows. |
| CertificatePasswordProtegida | LONGTEXT | sí |  | Contraseña cifrada del certificado PFX. Nunca debe almacenarse aquí en texto claro. |
| IDVersion | TEXT(3) | sí | "1.0" | Versión del esquema VeriFactu utilizada para generar los registros. Actualmente 1.0. |
| VeriFactuEndPointPrefix | TEXT(255) | sí | "https://prewww1.aeat.es/wlpl/TIKE-CONT/ws/SistemaFacturacion/VerifactuSOAP" | Endpoint AEAT para enviar registros de alta y anulación. Debe corresponder con el entorno seleccionado. |
| VeriFactuEndPointValidatePrefix | TEXT(255) | sí | "https://prewww2.aeat.es/wlpl/TIKE-CONT/ValidarQR" | Endpoint AEAT para validar el código QR. Debe corresponder con el entorno seleccionado. |
| VeriFactuHashAlgorithm | TEXT(2) | sí | "01" | Tipo de huella: 01=SHA-256, único valor actualmente admitido. |
| VeriFactuHashInputEncoding | TEXT(20) | sí | "UTF-8" | Codificación del texto de entrada empleado para calcular la huella. Valor habitual: UTF-8. |
| SkipNifAeatValidation | YESNO | no | False | Sí=omite la validación en línea del NIF con la AEAT; No=realiza la validación. |
| SkipViesVatNumberValidation | YESNO | no | False | Sí=omite la validación VIES de NIF-IVA intracomunitarios; No=realiza la validación. |
| LoggingEnabled | YESNO | no | True | Indica si la librería debe generar su registro de mensajes. |
| FechaModificacion | DATETIME | sí | Now() | Fecha y hora de la última modificación de esta configuración. |
| OperadorModificacion | TEXT(30) | sí |  | Usuario u operador que realizó la última modificación. |
| ProductorNIF | TEXT(25) | sí |  | NIF de la persona o entidad productora del sistema informático. |
| ProductorNombre | TEXT(200) | sí |  | Nombre o razón social de la persona o entidad productora del sistema informático. |
| NombreSistemaInformatico | TEXT(30) | sí |  | Nombre declarado del sistema informático de facturación. Valor habitual: ProConta. |
| IdSistemaInformatico | TEXT(2) | sí |  | Identificador de dos caracteres declarado para el sistema informático. |
| VersionSistemaInformatico | TEXT(50) | sí |  | Versión instalada del sistema informático que genera el registro. |
| NumeroInstalacion | TEXT(100) | sí |  | Identificador estable y único de esta instalación de ProConta. |
| TipoUsoPosibleSoloVerifactu | TEXT(1) | sí |  | S/N. Indica si el sistema puede funcionar exclusivamente como VeriFactu. |
| TipoUsoPosibleMultiOT | TEXT(1) | sí |  | S/N. Indica si el sistema admite varios obligados tributarios. |
| IndicadorMultiplesOT | TEXT(1) | sí |  | S/N. Indica si esta instalación gestiona varios obligados tributarios. |
| IdSociedad | TEXT(3) | sí |  | Empresa a la que pertenece esta configuración de VeriFactu; vale para todos sus ejercicios. |

Índices:
- FK_Sociedades_VeriFactuConfiguracion: IdSociedad
- PK_VeriFactuConfiguracion (clave primaria): IdVeriFactuConfiguracion
- UX_VeriFactuConfiguracion_IdSociedad (único): IdSociedad

Relaciones:
- FK_Sociedades_VeriFactuConfiguracion: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## VeriFactuEnvios

- Dueño funcional: `facturacion/verifactu`
- Historial inmutable de registros e intentos de envío a VeriFactu.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdEnvio | COUNTER | no |  | Identificador autonumérico del intento de comunicación con VeriFactu. Clave primaria. |
| IdFactura | LONG | no |  | Factura asociada al intento. Referencia a Facturas.IdFactura. |
| TipoRegistro | TEXT(10) | no |  | Operación realizada: ALTA=registro de alta de factura; ANULACION=registro de anulación. |
| NumeroIntento | SHORT | no | 1 | Número correlativo del intento para la factura y tipo de registro, comenzando en 1. |
| Entorno | TEXT(10) | no | "PRUEBAS" | Entorno de destino: PRUEBAS o PRODUCCION. |
| EstadoEnvio | TEXT(30) | no | "PENDIENTE" | Estado técnico del intento: PENDIENTE (registrado, sin respuesta), RESPONDIDO (la AEAT contestó), ENVIANDO (transmitido sin respuesta clara) o ERROR (no salió nada). El resultado está en VeriFactuRespuestas.ResultCode. |
| FechaHoraGeneracion | DATETIME | no | Now() | Fecha y hora local en la que se generó el registro o XML. |
| FechaHoraHusoGenRegistro | TEXT(35) | sí |  | Valor ISO 8601 exacto de FechaHoraHusoGenRegistro, incluida la zona horaria, utilizado en el XML y en la huella. |
| FechaHoraEnvio | DATETIME | sí |  | Fecha y hora en la que se inició la comunicación con la AEAT. |
| Endpoint | TEXT(255) | sí |  | Dirección del servicio AEAT utilizada para el envío. |
| XMLSolicitud | LONGTEXT | sí |  | XML exacto generado y enviado. No debe modificarse después de la emisión. |
| TipoHuella | TEXT(2) | no | "01" | Código AEAT del algoritmo de huella. 01=SHA-256. |
| Huella | TEXT(64) | sí |  | Huella SHA-256 del registro, representada mediante 64 caracteres hexadecimales. |
| HuellaAnterior | TEXT(64) | sí |  | Huella del registro anterior en la cadena del obligado emisor; nulo en el primer registro. |
| URLValidacion | LONGTEXT | sí |  | URL incluida en el código QR para cotejo o remisión de la factura. |
| IdLoteEnvio | LONG | sí |  | Lote o petición AEAT que contiene este intento de envío. Relacionado con VeriFactuLotesEnvio.IdLoteEnvio. |

Índices:
- FK_Facturas_VeriFactuEnvios: IdFactura
- FK_VeriFactuEnvios_Lotes: IdLoteEnvio
- IX_VeriFactuEnvios_Estado: EstadoEnvio
- IX_VeriFactuEnvios_FechaEnvio: FechaHoraEnvio
- IX_VeriFactuEnvios_IdFactura: IdFactura
- IX_VeriFactuEnvios_IdLoteEnvio: IdLoteEnvio
- PK_VeriFactuEnvios (clave primaria): IdEnvio
- UX_VeriFactuEnvios_Intento (único): IdFactura, TipoRegistro, NumeroIntento

Relaciones:
- FK_Facturas_VeriFactuEnvios: (IdFactura) → Facturas (IdFactura); borrado NO ACTION, actualización NO ACTION
- FK_VeriFactuEnvios_Lotes: (IdLoteEnvio) → VeriFactuLotesEnvio (IdLoteEnvio); borrado NO ACTION, actualización NO ACTION

## VeriFactuLotesEnvio

- Dueño funcional: `facturacion/verifactu`
- Peticiones o lotes remitidos a la AEAT, cada uno con uno o varios intentos de envío de facturas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLoteEnvio | COUNTER | no |  | Identificador autonumérico de la petición o lote VeriFactu. |
| FechaHoraGeneracion | DATETIME | sí | Now() | Fecha y hora en que se construyó el XML completo del lote. |
| FechaHoraEnvio | DATETIME | sí |  | Fecha y hora en que se remitió el lote a la AEAT. |
| Entorno | TEXT(10) | no | "PRUEBAS" | Entorno al que se dirige el lote: PRUEBAS o PRODUCCION. |
| Estado | TEXT(15) | no | "PENDIENTE" | Estado del lote: PENDIENTE, GENERADO, ENVIANDO, RESPONDIDO o ERROR. |
| XMLSolicitud | LONGTEXT | sí |  | XML completo e inmutable enviado a la AEAT para este lote. |
| RespuestaCompleta | LONGTEXT | sí |  | Respuesta completa recibida de la AEAT para el lote. |
| Operador | TEXT(30) | sí |  | Usuario u operador que inició el envío. |
| IdSociedadEjercicio | LONG | no |  | Sociedad y obligado tributario al que pertenece la petición AEAT. Un lote no puede mezclar emisores. |

Índices:
- FK_SociedadesEjercicios_VeriFactuLotesEnvio: IdSociedadEjercicio
- IX_VeriFactuLotesEnvio_Estado: Estado
- IX_VeriFactuLotesEnvio_FechaHora: FechaHoraEnvio
- IX_VeriFactuLotesEnvio_IdSociedad: IdSociedadEjercicio
- PK_VeriFactuLotesEnvio (clave primaria): IdLoteEnvio

Relaciones:
- FK_SociedadesEjercicios_VeriFactuLotesEnvio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## VeriFactuRespuestas

- Dueño funcional: `facturacion/verifactu`
- Respuesta técnica y fiscal asociada a un intento de envío VeriFactu.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRespuesta | COUNTER | no |  | Identificador autonumérico de la respuesta procesada. Clave primaria. |
| IdEnvio | LONG | no |  | Intento al que corresponde la respuesta. Referencia única a VeriFactuEnvios.IdEnvio. |
| FechaHoraRespuesta | DATETIME | no | Now() | Fecha y hora local en que se recibió o registró la respuesta. |
| ResultCode | TEXT(50) | sí |  | Resultado del intento: ACEPTADO, ACEPTADO_DUPLICADO, RECHAZADO, ERROR_PREVIO_ENVIO o COMUNICACION_DUDOSA. |
| ResultMessage | LONGTEXT | sí |  | Mensaje devuelto por la clase COM VeriFactu. |
| EstadoRegistro | TEXT(30) | sí |  | Estado AEAT: Correcto, AceptadoConErrores o Incorrecto; nulo si no hubo respuesta fiscal interpretable. |
| CSV | TEXT(100) | sí |  | Código Seguro de Verificación devuelto por la AEAT cuando proceda. |
| CodigoError | TEXT(50) | sí |  | Código de validación o error comunicado por la AEAT. |
| DescripcionError | LONGTEXT | sí |  | Descripción detallada del error comunicado por la AEAT. |
| EsDuplicado | YESNO | no | False | Indica que la AEAT rechazó el reenvío como duplicado y proporcionó el estado del registro almacenado previamente. |
| EstadoRegistroDuplicado | TEXT(30) | sí |  | Estado del registro previamente almacenado: Correcta, AceptadaConErrores o Anulada. |
| TiempoEspera | LONG | no | 0 | Tiempo de espera indicado por la AEAT antes de realizar el siguiente envío, expresado en segundos. |
| RespuestaCompleta | LONGTEXT | sí |  | Contenido completo de la respuesta XML/SOAP devuelta por la AEAT o por la librería. |

Índices:
- FK_VeriFactuEnvios_Respuestas: IdEnvio
- IX_VeriFactuRespuestas_Estado: EstadoRegistro
- PK_VeriFactuRespuestas (clave primaria): IdRespuesta
- UX_VeriFactuRespuestas_IdEnvio (único): IdEnvio

Relaciones:
- FK_VeriFactuEnvios_Respuestas: (IdEnvio) → VeriFactuEnvios (IdEnvio); borrado NO ACTION, actualización NO ACTION

