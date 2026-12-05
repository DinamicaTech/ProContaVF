<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · contabilidad

## Actividades

- Dueño funcional: `contabilidad/procesos`
- Actividades de IVA de cada empresa (general, viviendas, locales, turístico…): su deducción y la serie de subcuentas de IVA soportado. Los centros de coste se asignan a una actividad.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdActividad | COUNTER | no |  | Identificador autonumérico de la actividad. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece. |
| Codigo | TEXT(10) | no |  | Código de la actividad, único en la empresa (p. ej. GENERAL, VIVIENDAS). |
| Nombre | TEXT(100) | no |  | Nombre de la actividad (p. ej. «Alquileres turísticos»). |
| Deducible | BYTE | no |  | Deducción del IVA soportado antes de cualquier cambio por fecha: 0 no deducible, 1 por prorrata, 2 deducible al 100 %. |
| SerieCuentaIva | TEXT(4) | sí |  | Prefijo de las subcuentas de IVA soportado de la actividad (p. ej. 4720, 4725). |
| Activa | YESNO | no |  | No: la actividad no se aplica y sus centros usan las cuentas generales. |
| BonificacionIS | YESNO | no |  | Sus rentas tienen la bonificación del Impuesto sobre Sociedades por alquiler de viviendas; su renta neta propone la bonificación. |
| Clave390 | TEXT(3) | sí |  | Clave de la actividad en los datos estadísticos del 390 (A01 empresarial, A03 profesional…); vacía: la actividad no va al 390. |
| EpigrafeIae | TEXT(10) | sí |  | Epígrafe del IAE de la actividad para el 390 (por ejemplo 8612). |
| Cnae | TEXT(4) | sí |  | CNAE de la actividad (cuatro cifras); el 390 lo usa en la prorrata. Vacío: el de la sociedad. |
| Orden390 | SHORT | sí |  | Orden de la actividad en el 390: la de menor orden es la principal. Varias actividades con la misma clave y epígrafe van una sola vez. |

Índices:
- FK_Actividades_Sociedad: IdSociedad
- PK_Actividades (clave primaria): IdActividad
- UX_Actividades_SociedadCodigo (único): IdSociedad, Codigo

Relaciones:
- FK_Actividades_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## ActividadesDeduccion

- Dueño funcional: `contabilidad/procesos/cambio-deduccion-actividad`
- Cambios de deducción de una actividad de IVA desde una fecha. Antes del primer cambio vale Actividades.Deducible. Cada factura se clasifica por su fecha de expedición.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdActividadDeduccion | COUNTER | no |  | Identificador del cambio. |
| IdActividad | LONG | no |  | Actividad que cambia. |
| FechaDesde | DATETIME | no |  | Primer día en que vale la deducción nueva (sin hora). |
| Deducible | BYTE | no |  | Deducción desde esa fecha: 0 no deducible, 1 por prorrata, 2 deducible al 100 %. |

Índices:
- FK_ActividadesDeduccion_Actividad: IdActividad
- PK_ActividadesDeduccion (clave primaria): IdActividadDeduccion
- UX_ActividadesDeduccion_Fecha (único): IdActividad, FechaDesde

Relaciones:
- FK_ActividadesDeduccion_Actividad: (IdActividad) → Actividades (IdActividad); borrado NO ACTION, actualización NO ACTION

## AmortizacionExclusiones

- Dueño funcional: `contabilidad/procesos/amortizacion-de-activos`
- Activos que el operador deja fuera de la propuesta de amortización de un ejercicio.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAmortizacionExclusion | COUNTER | no |  | Identificador de la exclusión. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio de la propuesta. |
| IdActivo | LONG | no |  | Activo excluido: no entra en la amortización de ese ejercicio mientras no se vuelva a marcar. |
| Operador | TEXT(100) | sí |  | Operador que lo excluyó. |
| FechaHora | DATETIME | no |  | Fecha y hora de la exclusión. |

Índices:
- FK_AmortizacionExclusiones_Activo: IdActivo
- FK_AmortizacionExclusiones_Ejercicio: IdSociedadEjercicio
- PK_AmortizacionExclusiones (clave primaria): IdAmortizacionExclusion
- UX_AmortizacionExclusiones_Activo (único): IdSociedadEjercicio, IdActivo

Relaciones:
- FK_AmortizacionExclusiones_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION
- FK_AmortizacionExclusiones_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## AplicacionesResultado

- Dueño funcional: `contabilidad/procesos/aplicacion-resultado`
- Aplicación del resultado de un ejercicio, grabada en el siguiente: la 129 a la 121, a reserva legal, a dividendos y a voluntarias (lote contabilidad/procesos/aplicacion-resultado · APLICACION · año del resultado).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAplicacionResultado | COUNTER | no |  | Identificador de la aplicación. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio en que se graba (el siguiente al del resultado). |
| EjercicioResultado | LONG | no |  | Año del resultado que se aplica. |
| Fecha | DATETIME | no |  | Fecha de la aplicación (la de la junta) y de su asiento. |
| Resultado | CURRENCY | no |  | Resultado aplicado: saldo acreedor de la cuenta de resultados (negativo si hubo pérdida). |
| Compensacion | CURRENCY | no |  | Parte del beneficio que compensa resultados negativos de ejercicios anteriores (121). |
| ReservaLegal | CURRENCY | no |  | Parte del beneficio que va a reserva legal (112). |
| Dividendos | CURRENCY | no |  | Parte del beneficio que va a dividendos (bruto), con su reparto en RepartosDividendos. |
| Voluntarias | CURRENCY | no |  | Resto del beneficio, a reservas voluntarias (113). |
| CuentaResultado | TEXT(10) | no |  | Cuenta de resultados que se salda (129). |
| CuentaReservaLegal | TEXT(10) | no |  | Cuenta de reserva legal usada. |
| CuentaVoluntarias | TEXT(10) | no |  | Cuenta de reservas voluntarias usada. |
| CuentaResultadosNegativos | TEXT(10) | no |  | Cuenta de resultados negativos de ejercicios anteriores usada (121). |
| IdRepartoDividendos | LONG | sí |  | Reparto de dividendos con cargo al resultado que se hizo con la aplicación (vacío: sin dividendos). |
| IdAsiento | LONG | sí |  | Asiento de la aplicación. |
| Motivo | TEXT(255) | sí |  | Motivo de la última corrección. |
| Operador | TEXT(100) | sí |  | Operador que la confirmó o corrigió por última vez. |
| FechaHoraConfirmacion | DATETIME | no |  | Fecha y hora de la última confirmación. |

Índices:
- FK_AplicacionesResultado_Asiento: IdAsiento
- FK_AplicacionesResultado_Ejercicio: IdSociedadEjercicio
- FK_AplicacionesResultado_Reparto: IdRepartoDividendos
- PK_AplicacionesResultado (clave primaria): IdAplicacionResultado
- UX_AplicacionesResultado_Ejercicio (único): IdSociedadEjercicio, EjercicioResultado

Relaciones:
- FK_AplicacionesResultado_Asiento: (IdAsiento) → Asientos (IdAsiento); borrado SET NULL, actualización NO ACTION
- FK_AplicacionesResultado_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION
- FK_AplicacionesResultado_Reparto: (IdRepartoDividendos) → RepartosDividendos (IdRepartoDividendos); borrado SET NULL, actualización NO ACTION

## Apuntes

- Dueño funcional: `contabilidad/asientos`
- Líneas (apuntes) de cada asiento: cuenta, Debe, Haber y descripción.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdApunte | COUNTER | no |  | Identificador autonumérico del apunte. |
| IdAsiento | LONG | no |  | Asiento al que pertenece. |
| Orden | SHORT | no |  | Orden del apunte dentro del asiento. |
| CuentaContable | TEXT(20) | no |  | Código de la subcuenta tal como era al contabilizar. |
| ImporteDebe | CURRENCY | sí |  | Importe positivo o nulo; exactamente un lado del apunte debe estar informado. |
| ImporteHaber | CURRENCY | sí |  | Importe positivo o nulo; exactamente un lado del apunte debe estar informado. |
| Descripcion | TEXT(255) | sí |  | Concepto del apunte. |
| NumeroDocumento | TEXT(100) | sí |  | Número del documento que justifica el apunte (factura, recibo…). |
| Documento | LONGTEXT | sí |  | Documento adjunto o su referencia (heredado del ProConta anterior; sin uso). |
| IdCliente | LONG | sí |  | Cliente del apunte (heredado del ProConta anterior; sin uso). |
| IdProveedor | LONG | sí |  | Proveedor del apunte (heredado del ProConta anterior; sin uso). |
| FechaVencimiento | DATETIME | sí |  | Vencimiento del apunte (heredado del ProConta anterior; sin uso). |
| IdCentroCoste | LONG | sí |  | Único nodo analítico; su ruta determina todos los niveles superiores. |
| TipoApunte | BYTE | no |  | Distingue movimientos ordinarios y ajustes técnicos de redondeo. |
| GeneradoAutomaticamente | YESNO | no |  | Sí: el apunte lo añadió un proceso (p. ej. el ajuste de redondeo), no el operador. |
| MotivoGeneracion | TEXT(255) | sí |  | Por qué el proceso añadió el apunte. |
| DiferenciaOrigen | CURRENCY | sí |  | Descuadre previo que justificó un ajuste automático. |
| Punteado | YESNO | no | No | Sí: el apunte está punteado (comprobado contra su documento o su contrapartida). |

Índices:
- FK_Apuntes_Asientos: IdAsiento
- FK_Apuntes_CentrosCoste: IdCentroCoste
- FK_Apuntes_Cliente: IdCliente
- FK_Apuntes_Proveedor: IdProveedor
- IX_Apuntes_CentroCoste: IdCentroCoste
- IX_Apuntes_Cliente: IdCliente
- IX_Apuntes_CuentaAsiento: CuentaContable, IdAsiento
- IX_Apuntes_Proveedor: IdProveedor
- IX_Apuntes_Vencimiento: FechaVencimiento
- PK_Apuntes (clave primaria): IdApunte
- UX_Apuntes_AsientoOrden (único): IdAsiento, Orden

Relaciones:
- FK_Apuntes_Asientos: (IdAsiento) → Asientos (IdAsiento); borrado CASCADE, actualización NO ACTION
- FK_Apuntes_CentrosCoste: (IdCentroCoste) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_Apuntes_Cliente: (IdCliente) → Clientes (IdCliente); borrado NO ACTION, actualización NO ACTION
- FK_Apuntes_Proveedor: (IdProveedor) → Proveedores (IdProveedor); borrado NO ACTION, actualización NO ACTION

## ApuntesBorrados

- Dueño funcional: `contabilidad/asientos`
- Apuntes de los asientos de AsientosBorrados, tal como estaban al borrarlos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdApunteBorrado | COUNTER | no |  | Identificador de la copia. |
| IdAsientoBorrado | LONG | no |  | Asiento borrado al que pertenece. |
| IdApunte | LONG | no |  | Identificador que tenía el apunte (Apuntes.IdApunte). |
| IdAsiento | LONG | no |  | Número del asiento que lo contenía. |
| Orden | SHORT | no |  | Orden dentro del asiento. |
| CuentaContable | TEXT(20) | no |  | Subcuenta. |
| ImporteDebe | CURRENCY | sí |  | Importe al Debe. |
| ImporteHaber | CURRENCY | sí |  | Importe al Haber. |
| Descripcion | TEXT(255) | sí |  | Concepto del apunte. |
| NumeroDocumento | TEXT(100) | sí |  | Número de factura o documento. |
| IdCliente | LONG | sí |  | Cliente del apunte. |
| IdProveedor | LONG | sí |  | Proveedor del apunte. |
| FechaVencimiento | DATETIME | sí |  | Vencimiento. |
| IdCentroCoste | LONG | sí |  | Centro de coste. |
| TipoApunte | BYTE | no |  | Ordinario o ajuste de redondeo. |
| Punteado | YESNO | no |  | Si estaba punteado. |

Índices:
- FK_ApuntesBorrados_AsientoBorrado: IdAsientoBorrado
- PK_ApuntesBorrados (clave primaria): IdApunteBorrado

Relaciones:
- FK_ApuntesBorrados_AsientoBorrado: (IdAsientoBorrado) → AsientosBorrados (IdAsientoBorrado); borrado NO ACTION, actualización NO ACTION

## Asientos

- Dueño funcional: `contabilidad/asientos`
- Cabeceras de los asientos contables de cada ejercicio: fecha, descripción, tipo, estado, quién los hizo y qué proceso los generó.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAsiento | COUNTER | no |  | Identificador autonumérico del asiento; es también su número. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio del asiento. |
| FechaContable | DATETIME | no |  | Fecha efectiva que determina ejercicio, períodos y obligaciones afectadas. |
| Descripcion | TEXT(255) | no |  | Descripción del asiento. |
| TipoAsiento | BYTE | no |  | Tipo: 0 ordinario, 1 apertura, 2 regularización, 3 cierre, 4 rectificación. |
| TipoAsientoManual | BYTE | sí |  | Subtipo de asiento manual (heredado del ProConta anterior; vacío en todos). |
| Notas | LONGTEXT | sí |  | Notas del asiento. |
| EstadoAsiento | BYTE | no |  | Estado: 0 borrador, 1 contabilizado, 2 anulado. Los informes solo suman los contabilizados. |
| OperadorCreacion | TEXT(100) | no |  | Operador o proceso que lo creó. |
| FechaHoraCreacion | DATETIME | no |  | Fecha y hora en que se creó. |
| OperadorModificacion | TEXT(100) | sí |  | Operador que lo cambió por última vez. |
| FechaHoraModificacion | DATETIME | sí |  | Fecha y hora del último cambio. |
| OperadorContabilizacion | TEXT(100) | sí |  | Operador que lo contabilizó. |
| FechaHoraContabilizacion | DATETIME | sí |  | Fecha y hora en que se contabilizó. |
| TotalDebe | CURRENCY | no |  | Instantánea de control recalculada desde los apuntes. |
| TotalHaber | CURRENCY | no |  | Instantánea de control recalculada desde los apuntes. |
| IdLoteProceso | LONG | sí |  | Lote del proceso que lo generó (heredado; sin uso). |
| Version | LONG | no |  | Número de concurrencia optimista incrementado en cada revisión. |
| EsAutomatico | YESNO | no | No | Sí: lo generó un proceso; no se edita a mano, se corrige rehaciendo el proceso. |
| MotorPropietario | TEXT(50) | sí |  | Proceso dueño del asiento (p. ej. implantacion/importador-contasol), el único que puede rehacerlo. |
| CodigoProceso | TEXT(100) | sí |  | Paso concreto del proceso que lo generó. |
| ClaveEjecucion | TEXT(150) | sí |  | Clave de la ejecución del proceso, para no generar el mismo asiento dos veces. |
| IdPlantillaAsiento | LONG | sí |  | Plantilla de asiento con la que se creó el asiento; vacío si no se usó ninguna. |
| CorregidoAMano | YESNO | no | No | Asiento automático cuyas cuentas o importes se han corregido a mano; se quita al regenerar su origen. |
| RevisadoPor | TEXT(100) | sí |  | Operador que marcó el asiento como revisado (pantalla Asientos, F4). Vacío: sin la marca. Cualquier cambio del asiento la quita. |
| FechaHoraRevisado | DATETIME | sí |  | Cuándo se marcó como revisado. Marcarlo no cambia la versión ni la fecha de modificación. |
| ParaRevisarPor | TEXT(100) | sí |  | Operador que lo marcó para revisar. Vacío: sin la marca. Marcarlo como revisado la quita. |
| FechaHoraParaRevisar | DATETIME | sí |  | Cuándo se marcó para revisar. |
| NotaParaRevisar | TEXT(255) | sí |  | Nota opcional de «Marcar para revisar…»: qué hay que mirar. |
| ModificadoAMano | YESNO | no | False | Sí: alguien lo cambió a mano después de grabarlo (modificar, corregir, cambiar cuenta o datos de apuntes). Regenerarlo desde su proceso lo vuelve a No. Un automático con No y sin CorregidoAMano cuenta como revisado. |

Índices:
- FK_Asientos_PlantillaAsiento: IdPlantillaAsiento
- FK_Asientos_SociedadesEjercicios: IdSociedadEjercicio
- IX_Asientos_Diario: IdSociedadEjercicio, FechaContable, IdAsiento
- IX_Asientos_Estado: IdSociedadEjercicio, EstadoAsiento
- IX_Asientos_Lote: IdLoteProceso
- IX_Asientos_Plantilla: IdPlantillaAsiento
- IX_Asientos_PropiedadAutomatica: EsAutomatico, MotorPropietario, CodigoProceso, IdSociedadEjercicio, ClaveEjecucion
- PK_Asientos (clave primaria): IdAsiento

Relaciones:
- FK_Asientos_PlantillaAsiento: (IdPlantillaAsiento) → PlantillasAsiento (IdPlantillaAsiento); borrado NO ACTION, actualización NO ACTION
- FK_Asientos_SociedadesEjercicios: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## AsientosBorrados

- Dueño funcional: `contabilidad/asientos`
- Copia de los asientos manuales eliminados, con cuándo, quién y por qué. Solo se consulta (Diario › «Asientos borrados…»).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAsientoBorrado | COUNTER | no |  | Identificador de la copia. |
| IdAsiento | LONG | no |  | Número que tenía el asiento (Asientos.IdAsiento); no se reutiliza. |
| IdSociedadEjercicio | LONG | no |  | Sociedad y ejercicio del asiento. |
| FechaContable | DATETIME | no |  | Fecha contable que tenía. |
| Descripcion | TEXT(255) | no |  | Descripción que tenía. |
| TipoAsiento | BYTE | no |  | Tipo de asiento que tenía. |
| Notas | LONGTEXT | sí |  | Notas que tenía. |
| OperadorCreacion | TEXT(100) | sí |  | Quién lo grabó. |
| FechaHoraCreacion | DATETIME | sí |  | Cuándo se grabó. |
| OperadorModificacion | TEXT(100) | sí |  | Quién lo cambió por última vez. |
| FechaHoraModificacion | DATETIME | sí |  | Cuándo se cambió por última vez. |
| TotalDebe | CURRENCY | no |  | Total del Debe. |
| TotalHaber | CURRENCY | no |  | Total del Haber. |
| Version | LONG | no |  | Versión que tenía al borrarlo. |
| IdPlantillaAsiento | LONG | sí |  | Plantilla con la que se creó, si la hubo. |
| FechaHoraBorrado | DATETIME | no |  | Cuándo se borró. |
| OperadorBorrado | TEXT(100) | no |  | Quién lo borró. |
| MotivoBorrado | LONGTEXT | no |  | Motivo que se dio al borrarlo (obligatorio). |

Índices:
- IX_AsientosBorrados_Asiento: IdAsiento
- IX_AsientosBorrados_Ejercicio: IdSociedadEjercicio, FechaHoraBorrado
- PK_AsientosBorrados (clave primaria): IdAsientoBorrado

## BienesInversion

- Dueño funcional: `contabilidad/procesos/regularizacion-bienes-inversion`
- Libro registro de bienes de inversión (obligatorio con prorrata): una fila por compra de un bien de inversión de una actividad en prorrata, o por compra del grupo 2 marcada como «no es bien de inversión» con su motivo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdBienInversion | COUNTER | no |  | Identificador del bien en el libro. |
| IdSociedad | TEXT(3) | no |  | Sociedad que compró el bien (sin relación declarada: la tabla Sociedades ya tiene el máximo de índices de Access). |
| IdIVASoportado | LONG | sí |  | Registro del libro de IVA soportado de la compra (sin restricción: el registro puede rehacerse al recontabilizar la factura). |
| IdAsientoCompra | LONG | sí |  | Asiento de la compra. |
| FechaCompra | DATETIME | no |  | Fecha de expedición de la factura de compra (o, sin ella, la del asiento). |
| Proveedor | TEXT(120) | sí |  | Nombre del proveedor, copiado del libro de IVA. |
| NumeroFactura | TEXT(60) | sí |  | Número de la factura de compra. |
| CuentaContable | TEXT(10) | sí |  | Cuenta de inmovilizado (20 a 23) a la que se cargó la compra. |
| IdCentroCoste | LONG | sí |  | Centro de coste de la compra: el de las líneas 6391/6341 del asiento de regularización. |
| Descripcion | TEXT(255) | no |  | Qué es el bien (por defecto, la cuenta de inmovilizado y el proveedor). |
| IdActivo | LONG | sí |  | Activo de la pantalla Activos al que pertenece, si lo tiene. |
| EsInmueble | YESNO | no |  | Es un inmueble: se regulariza durante 10 años en vez de 5 (art. 107 LIVA). |
| AnoInicioUso | SHORT | no |  | Año en que se empezó a usar el bien, el primero de su periodo de regularización: el de compra o uno posterior (entonces se regularizan los 5 o 10 años desde él, art. 107 LIVA). |
| BaseImponible | CURRENCY | no |  | Base imponible de la compra. |
| CuotaSoportada | CURRENCY | no |  | IVA soportado de la compra. |
| PorcentajeInicial | DECIMAL | no |  | Prorrata con la que se dedujo el IVA el año de compra, en porcentaje (14 = 14 %): la definitiva de ese año, corregible. |
| EsBienInversion | YESNO | no |  | Falso si el operador la marcó como «no es bien de inversión» (un servicio, menos de 3.005,06 €…): no se regulariza. |
| MotivoExclusion | TEXT(255) | sí |  | Por qué no es un bien de inversión, cuando no lo es. |
| FechaTransmision | DATETIME | sí |  | Fecha de venta o baja del bien: desde ese año ya no tiene regularización anual (la venta lleva su regularización única, art. 110 LIVA). |
| Operador | TEXT(100) | sí |  | Operador que lo dio de alta o lo cambió por última vez. |
| FechaHoraAlta | DATETIME | no |  | Fecha y hora del alta en el libro. |
| TipoTransmision | TEXT(10) | sí |  | Cómo salió del libro: SUJETA (venta sujeta y no exenta, regulariza al 100 %), EXENTA (al 0 %) o SIN_VENTA (baja sin venta, sin regularizar). Vacía con fecha de transmisión: la baja sin venta de su activo. |

Índices:
- FK_BienesInversion_Activo: IdActivo
- IX_BienesInversion_Registro: IdSociedad, IdIVASoportado
- PK_BienesInversion (clave primaria): IdBienInversion

Relaciones:
- FK_BienesInversion_Activo: (IdActivo) → Activos (IdActivo); borrado NO ACTION, actualización NO ACTION

## CentimosResidualesExclusiones

- Dueño funcional: `contabilidad/procesos/centimos-residuales`
- Subcuentas que el operador deja fuera de la propuesta de céntimos residuales de un ejercicio.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCentimosResidualesExclusion | COUNTER | no |  | Identificador de la exclusión. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio de la propuesta. |
| CuentaContable | TEXT(30) | no |  | Subcuenta excluida: no se salda en ese ejercicio mientras no se vuelva a marcar. |
| Operador | TEXT(100) | sí |  | Operador que la excluyó. |
| FechaHora | DATETIME | no |  | Fecha y hora de la exclusión. |

Índices:
- FK_CentimosResidualesExclusiones_Ejercicio: IdSociedadEjercicio
- PK_CentimosResidualesExclusiones (clave primaria): IdCentimosResidualesExclusion
- UX_CentimosResidualesExclusiones_Cuenta (único): IdSociedadEjercicio, CuentaContable

Relaciones:
- FK_CentimosResidualesExclusiones_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## CentrosCoste

- Dueño funcional: `contabilidad/centros-coste`
- Árbol de centros de coste de cada empresa (departamentos y subdepartamentos): reparten ingresos y gastos, y deciden la actividad de IVA.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCentroCoste | COUNTER | no |  | Identificador autonumérico del centro. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece. |
| IdCentroCostePadre | LONG | sí |  | Nodo superior; nulo para una raíz. |
| Codigo | TEXT(30) | no |  | Código del centro (no es una cuenta contable), único en la empresa: en el Mayor, el Diario y Activos se ve «código · nombre». |
| Nombre | TEXT(150) | no |  | Nombre del centro. |
| Descripcion | LONGTEXT | sí |  | Para qué sirve el centro. |
| EsImputable | YESNO | no |  | Indica si el nodo puede asignarse directamente a un apunte. |
| EstaActivo | YESNO | no |  | No: el centro no se ofrece en apuntes ni facturas nuevas. |
| Orden | SHORT | no |  | Orden del centro entre sus hermanos. |
| Nivel | BYTE | no |  | Profundidad derivada; cero identifica una raíz. |
| RutaJerarquica | TEXT(255) | no |  | Ruta materializada de identidades para consultar descendientes sin recursividad. |
| RutaOrden | TEXT(255) | no |  | Ruta materializada de órdenes para mostrar el árbol con ORDER BY. |
| IdCentroCosteRaiz | LONG | sí |  | Centro raíz del árbol al que pertenece (de la misma empresa). |
| IdActividad | LONG | sí |  | Actividad de IVA del centro; vacía: la hereda del centro padre o la general. |

Índices:
- FK_CentrosCoste_Actividad: IdActividad
- FK_CentrosCoste_Padre: IdCentroCostePadre
- FK_CentrosCoste_Raiz: IdCentroCosteRaiz
- FK_CentrosCoste_Sociedades: IdSociedad
- IX_CentrosCoste_Raiz: IdCentroCosteRaiz
- IX_CentrosCoste_RutaOrden: IdSociedad, RutaOrden
- IX_CentrosCoste_SociedadPadre: IdSociedad, IdCentroCostePadre, Orden
- PK_CentrosCoste (clave primaria): IdCentroCoste
- UX_CentrosCoste_Codigo (único): IdSociedad, Codigo
- UX_CentrosCoste_Ruta (único): IdSociedad, RutaJerarquica

Relaciones:
- FK_CentrosCoste_Actividad: (IdActividad) → Actividades (IdActividad); borrado NO ACTION, actualización NO ACTION
- FK_CentrosCoste_Padre: (IdCentroCostePadre) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_CentrosCoste_Raiz: (IdCentroCosteRaiz) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_CentrosCoste_Sociedades: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## CodigosContablesReservados

- Dueño funcional: `contabilidad/cuenta-contable`
- Códigos de subcuenta que ya se usaron en una empresa: no pueden darse nunca a otra cuenta distinta, aunque la original se borre.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCodigoContableReservado | COUNTER | no |  | Identificador autonumérico de la reserva. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece. |
| Codigo | TEXT(30) | no |  | Código que no puede asignarse históricamente a otra identidad de la sociedad. |
| IdIdentidadContable | LONG | no |  | Cuenta (identidad contable) a la que pertenece el código. |
| FechaPrimeraAsignacion | DATETIME | no |  | Fecha en que se usó el código por primera vez. |

Índices:
- FK_CodigosReservados_Identidad: IdIdentidadContable
- PK_CodigosContablesReservados (clave primaria): IdCodigoContableReservado
- UX_CodigosReservados_SociedadCodigo (único): IdSociedad, Codigo

Relaciones:
- FK_CodigosReservados_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION

## ConfiguracionesContables

- Dueño funcional: `contabilidad/procesos`
- Política contable de cada empresa: tolerancia y cuentas del ajuste de redondeo y cómo se pueden modificar los asientos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece la política. |
| ToleranciaRedondeo | CURRENCY | no |  | Diferencia máxima en euros que CAsiento puede cuadrar automáticamente. |
| CuentaGastosRedondeo | TEXT(20) | no |  | Cuenta utilizada en el Debe cuando el Haber supera al Debe dentro de la tolerancia. |
| CuentaIngresosRedondeo | TEXT(20) | no |  | Cuenta utilizada en el Haber cuando el Debe supera al Haber dentro de la tolerancia. |
| PermitirAjusteAutomatico | YESNO | no |  | Sí: un asiento descuadrado dentro de la tolerancia se cuadra solo con un apunte de redondeo. |
| PoliticaModificacionAsientos | BYTE | no |  | Política de edición: estricta o flexible con auditoría, según el catálogo de dominio. |

Índices:
- FK_ConfiguracionesContables_Sociedades: IdSociedad
- PK_ConfiguracionesContables (clave primaria): IdSociedad

Relaciones:
- FK_ConfiguracionesContables_Sociedades: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## ConfiguracionesContablesCuentaBancaria

- Dueño funcional: `contabilidad/procesos`
- Cuentas contables de cada cuenta bancaria por periodo (banco, puente, reparto y gastos de divisa). Heredada del ProConta anterior; el programa actual no la usa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConfiguracionCuentaBancaria | COUNTER | no |  | Identificador autonumérico de la configuración. |
| IdCuentaBancaria | LONG | no |  | Cuenta bancaria configurada. |
| IdIdentidadContableBanco | LONG | no |  | Subcuenta 572 del banco. |
| IdIdentidadCuentaPuente | LONG | sí |  | Cuenta puente para movimientos pendientes de imputar. |
| IdIdentidadSplit | LONG | sí |  | Cuenta para repartir un movimiento entre varias contrapartidas. |
| IdIdentidadGastosDivisa | LONG | sí |  | Cuenta de las diferencias y gastos de cambio de divisa. |
| FechaDesde | DATETIME | no |  | Primer día en que vale esta configuración. |
| FechaHasta | DATETIME | sí |  | Último día en que vale; vacía: sin límite. |

Índices:
- FK_CCCB_IdentidadCuentaPuente: IdIdentidadCuentaPuente
- FK_CCCB_IdentidadGastosDivisa: IdIdentidadGastosDivisa
- FK_CCCB_IdentidadSplit: IdIdentidadSplit
- FK_ConfigBanco_Cuenta: IdCuentaBancaria
- FK_ConfigBanco_Identidad: IdIdentidadContableBanco
- PK_ConfigCuentaBancaria (clave primaria): IdConfiguracionCuentaBancaria

Relaciones:
- FK_CCCB_IdentidadCuentaPuente: (IdIdentidadCuentaPuente) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_CCCB_IdentidadGastosDivisa: (IdIdentidadGastosDivisa) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_CCCB_IdentidadSplit: (IdIdentidadSplit) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_ConfigBanco_Cuenta: (IdCuentaBancaria) → CuentasBancarias (IdCuentaBancaria); borrado NO ACTION, actualización NO ACTION
- FK_ConfigBanco_Identidad: (IdIdentidadContableBanco) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION

## CuadresCuentas

- Dueño funcional: `contabilidad/mayor`
- Marca de «Cuadrada» de cada subcuenta en el Mayor por ejercicio, con el saldo que tenía y las notas que la justifican.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuadreCuenta | COUNTER | no |  | Identificador autonumérico del cuadre. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio. |
| CuentaContable | TEXT(20) | no |  | Código de la subcuenta. |
| Cuadrada | YESNO | no |  | Sí: el saldo está comprobado y justificado. |
| Saldo | CURRENCY | sí |  | Saldo de la subcuenta cuando se marcó; si cambia, el cuadre deja de valer. |
| Notas | LONGTEXT | sí |  | Notas que justifican el saldo (se heredan del ejercicio anterior). |
| Operador | TEXT(30) | no |  | Operador que hizo el último cambio. |
| FechaHora | DATETIME | no |  | Fecha y hora del último cambio. |

Índices:
- FK_CuadresCuentas_SociedadEjercicio: IdSociedadEjercicio
- PK_CuadresCuentas (clave primaria): IdCuadreCuenta
- UX_CuadresCuentas_EjercicioCuenta (único): IdSociedadEjercicio, CuentaContable

Relaciones:
- FK_CuadresCuentas_SociedadEjercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## CuentasAnualesMemoria

- Dueño funcional: `contabilidad/procesos/cuentas-anuales`
- Texto de un apartado de la memoria de las cuentas anuales de un ejercicio, escrito o corregido por el operador (sin fila: el texto que propone el programa).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentasAnualesMemoria | COUNTER | no |  | Identificador del texto. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio de las cuentas anuales. |
| Apartado | TEXT(10) | no |  | Número del apartado de la memoria del modelo pymes (1 a 11). |
| Texto | LONGTEXT | no |  | Texto del apartado. |
| Operador | TEXT(100) | sí |  | Operador que lo guardó por última vez. |
| FechaHora | DATETIME | no |  | Fecha y hora en que se guardó por última vez. |

Índices:
- FK_CuentasAnualesMemoria_Ejercicio: IdSociedadEjercicio
- PK_CuentasAnualesMemoria (clave primaria): IdCuentasAnualesMemoria
- UX_CuentasAnualesMemoria_Apartado (único): IdSociedadEjercicio, Apartado

Relaciones:
- FK_CuentasAnualesMemoria_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## CuentasContables

- Dueño funcional: `contabilidad/cuenta-contable`
- Subcuentas de cada ejercicio, ligadas a su identidad contable permanente. Un mismo código en ejercicios distintos son filas distintas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentaContable | COUNTER | no |  | Identificador autonumérico de la cuenta del ejercicio. |
| IdIdentidadContable | LONG | no |  | Identidad contable que da continuidad a la cuenta entre ejercicios. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio en que está vigente. |
| IdCuentaPadre | LONG | sí |  | Cuenta superior del mismo ejercicio; no exige niveles intermedios. |
| Codigo | TEXT(30) | no |  | Número visible único dentro del ejercicio. |
| Nombre | TEXT(150) | no |  | Nombre de la subcuenta. |
| Descripcion | LONGTEXT | sí |  | Notas sobre la subcuenta. |
| EstaActiva | YESNO | no |  | No: la subcuenta no se ofrece en apuntes nuevos. |
| EstaBloqueada | YESNO | no |  | Sí: no admite apuntes nuevos (la usa solo un proceso o está cerrada). |
| EsImputable | YESNO | no |  | Sí: es subcuenta y admite apuntes; no: es una cuenta de agrupación. |
| IdCentroCostePredeterminado | LONG | sí |  | Centro de coste que se propone en los apuntes de esta subcuenta. |
| SaldoInicial | CURRENCY | no |  | Caché reconstruible desde el asiento de apertura. |
| SaldoActual | CURRENCY | no |  | Caché reconstruible que excluye el asiento de cierre. |
| NumeroApuntes | LONG | no |  | Caché reconstruible para selección y diagnóstico. |

Índices:
- FK_CuentasContables_CentroCoste: IdCentroCostePredeterminado
- FK_CuentasContables_Identidad: IdIdentidadContable
- FK_CuentasContables_Padre: IdCuentaPadre
- IX_Cuentas_IdentidadEjercicio: IdIdentidadContable, IdSociedadEjercicio
- IX_Cuentas_Padre: IdCuentaPadre
- PK_CuentasContables (clave primaria): IdCuentaContable
- UX_Cuentas_EjercicioCodigo (único): IdSociedadEjercicio, Codigo

Relaciones:
- FK_CuentasContables_CentroCoste: (IdCentroCostePredeterminado) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_CuentasContables_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_CuentasContables_Padre: (IdCuentaPadre) → CuentasContables (IdCuentaContable); borrado NO ACTION, actualización NO ACTION

## CuentasContablesLegacy

- Dueño funcional: `contabilidad/cuenta-contable`
- Códigos de cuenta del plan contable antiguo, como referencia. Hoy está vacía.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| Codigo | TEXT(10) | sí |  | Código de la cuenta antigua. |
| Descripcion | TEXT(255) | sí |  | Nombre de la cuenta antigua. |

## CuentasPlanContable

- Dueño funcional: `contabilidad/cuenta-contable`
- Cuentas del plan contable de referencia (PGC): código, nombre, naturaleza y jerarquía.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentaPlanContable | COUNTER | no |  | Identificador autonumérico de la cuenta del plan. |
| IdPlanContable | LONG | no |  | Plan contable al que pertenece. |
| IdCuentaPadre | LONG | sí |  | Cuenta superior en el mismo plan. |
| IdTipoCuentaContable | LONG | sí |  | Tipo de cuenta (cliente, proveedor, banco…), si lo tiene. |
| Codigo | TEXT(30) | no |  | Código de la cuenta en el plan. |
| Nombre | TEXT(150) | no |  | Nombre de la cuenta en el plan. |
| Descripcion | LONGTEXT | sí |  | Definición y movimiento de la cuenta según el plan. |
| Naturaleza | BYTE | no |  | Saldo normal de la cuenta: 0 sin definir, 1 deudora, 2 acreedora. |
| EsImputable | YESNO | no |  | Sí: admite apuntes directamente. |

Índices:
- FK_CuentasPlanContable_Padre: IdCuentaPadre
- FK_CuentasPlanContable_Plan: IdPlanContable
- FK_CuentasPlanContable_Tipo: IdTipoCuentaContable
- PK_CuentasPlanContable (clave primaria): IdCuentaPlanContable
- UX_CuentasPlan_Codigo (único): IdPlanContable, Codigo

Relaciones:
- FK_CuentasPlanContable_Padre: (IdCuentaPadre) → CuentasPlanContable (IdCuentaPlanContable); borrado NO ACTION, actualización NO ACTION
- FK_CuentasPlanContable_Plan: (IdPlanContable) → PlanesContables (IdPlanContable); borrado NO ACTION, actualización NO ACTION
- FK_CuentasPlanContable_Tipo: (IdTipoCuentaContable) → TiposCuentaContable (IdTipoCuentaContable); borrado NO ACTION, actualización NO ACTION

## DesglosesIVASoportado

- Dueño funcional: `contabilidad/procesos`
- Desglose por tipo de IVA de cada registro del libro de IVA soportado (IVASoportado): base, cuota y parte deducible.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdDesgloseIVASoportado | COUNTER | no |  | Identificador autonumérico del desglose. |
| IdIVASoportado | LONG | no |  | Registro del libro de IVA soportado al que pertenece. |
| Orden | LONG | no |  | Orden del desglose dentro del registro. |
| ClaveRegimen | TEXT(10) | sí |  | Clave de régimen de la operación según la AEAT (01 régimen general…). |
| CalificacionOperacion | TEXT(30) | no |  | Calificación de la operación según la AEAT (S1 sujeta y no exenta, S2 inversión del sujeto pasivo…). |
| CausaExencion | TEXT(10) | sí |  | Causa de exención (E1 a E6) si la operación está exenta. |
| BaseImponible | CURRENCY | no |  | Base imponible a este tipo, en euros. |
| TipoIVA | DECIMAL | no |  | Tipo de IVA, en porcentaje (21 = 21 %). |
| CuotaSoportada | CURRENCY | no |  | Cuota de IVA soportada, en euros. |
| CuotaDevengadaAutorrepercutida | CURRENCY | no |  | Cuota autorrepercutida (intracomunitarias e inversión del sujeto pasivo), en euros. |
| PorcentajeDeducible | DECIMAL | no |  | Parte deducible de la cuota (%): 100, 0 o la prorrata de la actividad. |
| CuotaDeducible | CURRENCY | no |  | Cuota que se deduce, en euros. |
| IdCuentaIVASoportado | LONG | sí |  | Subcuenta 472 del desglose; del mismo ejercicio que el registro. |
| IdCuentaIVARepercutido | LONG | sí |  | Subcuenta 477 de la autorrepercusión, si la hay; del mismo ejercicio que el registro. |

Índices:
- FK_DetIVAS_Cabecera: IdIVASoportado
- PK_DesglosesIVASoportado (clave primaria): IdDesgloseIVASoportado

Relaciones:
- FK_DetIVAS_Cabecera: (IdIVASoportado) → IVASoportado (IdIVASoportado); borrado NO ACTION, actualización NO ACTION

## FacturasPendientesAjustes

- Dueño funcional: `contabilidad/procesos/facturas-pendientes-recibir`
- Lo que el operador cambió a mano en la propuesta de facturas pendientes de recibir de un ejercicio: proveedores excluidos y bases escritas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdFacturaPendienteAjuste | COUNTER | no |  | Identificador del ajuste. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio de la propuesta. |
| CuentaProveedor | TEXT(30) | no |  | Subcuenta del proveedor o acreedor (40 o 41) a la que se refiere. |
| Excluido | YESNO | no |  | Sí: el proveedor no entra en la provisión aunque cumpla las condiciones. |
| BaseManual | CURRENCY | sí |  | Base escrita a mano en lugar de la calculada; vacía: la calculada. |
| Operador | TEXT(100) | sí |  | Operador que hizo el cambio. |
| FechaHora | DATETIME | no |  | Fecha y hora del cambio. |

Índices:
- FK_FacturasPendientesAjustes_Ejercicio: IdSociedadEjercicio
- PK_FacturasPendientesAjustes (clave primaria): IdFacturaPendienteAjuste
- UX_FacturasPendientesAjustes_Cuenta (único): IdSociedadEjercicio, CuentaProveedor

Relaciones:
- FK_FacturasPendientesAjustes_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## F_CDP

- Dueño funcional: `contabilidad/centros-coste`
- Tabla **vinculada** a otro fichero: su estructura no se lee desde la maestra.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| DEPCDP | LONG | sí |  |  |
| CODCDP | LONG | sí |  |  |
| DENCDP | TEXT(50) | sí |  |  |
| OBSCDP | LONGTEXT | sí |  |  |

## F_DEP

- Dueño funcional: `contabilidad/centros-coste`
- Tabla **vinculada** a otro fichero: su estructura no se lee desde la maestra.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| CODDEP | LONG | sí |  |  |
| DENDEP | TEXT(50) | sí |  |  |
| OBSDEP | LONGTEXT | sí |  |  |

## IdentidadesContables

- Dueño funcional: `contabilidad/cuenta-contable`
- Identidad permanente de cada cuenta de una empresa: la que da continuidad a la subcuenta entre ejercicios aunque cambie su código.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIdentidadContable | COUNTER | no |  | Identidad estable que enlaza cuentas equivalentes entre ejercicios. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece. |
| IdTipoCuentaContable | LONG | sí |  | Tipo de cuenta (cliente, proveedor, banco, gasto, ingreso o manual). |
| Naturaleza | BYTE | no |  | Saldo normal: 0 sin definir, 1 deudora, 2 acreedora. |
| FechaAlta | DATETIME | no |  | Fecha en que se creó la cuenta. |
| FechaBaja | DATETIME | sí |  | Fecha en que se dio de baja; vacía si sigue vigente. |

Índices:
- FK_IdentidadesContables_Tipo: IdTipoCuentaContable
- PK_IdentidadesContables (clave primaria): IdIdentidadContable

Relaciones:
- FK_IdentidadesContables_Tipo: (IdTipoCuentaContable) → TiposCuentaContable (IdTipoCuentaContable); borrado NO ACTION, actualización NO ACTION

## ImpuestosSociedades

- Dueño funcional: `contabilidad/procesos/impuesto-sociedades`
- Impuesto sobre Sociedades confirmado de un ejercicio: el cálculo (como la hoja de la gestoría) y su asiento (lote contabilidad/procesos/impuesto-sociedades).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdImpuestoSociedades | COUNTER | no |  | Identificador del cálculo. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio del impuesto (uno por ejercicio). |
| ResultadoContable | CURRENCY | no |  | Resultado contable antes del impuesto: grupos 6 y 7 sin las 630, 633 y 638, sin regularización ni cierre (positivo, beneficio). |
| AjustesAumentos | CURRENCY | no |  | Suma de los ajustes (permanentes y temporales) que aumentan el resultado. |
| AjustesDisminuciones | CURRENCY | no |  | Suma de los ajustes (permanentes y temporales) que lo disminuyen. |
| BasesNegativas | CURRENCY | no |  | Compensación de bases imponibles negativas de ejercicios anteriores. |
| BaseImponible | CURRENCY | no |  | Base imponible: resultado + aumentos − disminuciones − bases negativas (negativa si hay pérdida fiscal). |
| TipoGeneral | DECIMAL | no |  | Tipo general aplicado, en porcentaje (25 = 25 %). |
| LimiteTramoReducido | CURRENCY | sí |  | Base hasta la que se aplicó el tipo reducido; vacía sin tramo. |
| TipoTramoReducido | DECIMAL | sí |  | Tipo del tramo reducido, en porcentaje; vacío sin tramo. |
| CuotaIntegra | CURRENCY | no |  | Cuota íntegra: la base por los tipos de sus tramos (0 si la base no es positiva). |
| Bonificaciones | CURRENCY | no |  | Bonificaciones aplicadas (la del alquiler de viviendas). |
| Deducciones | CURRENCY | no |  | Deducciones aplicadas (doble imposición, inversión…). |
| CuotaCalculada | CURRENCY | no |  | Cuota líquida calculada: cuota íntegra − bonificaciones − deducciones, nunca negativa. |
| CuotaLiquida | CURRENCY | no |  | Cuota líquida contabilizada en la 6300: la calculada o la que fijó el operador. |
| Retenciones | CURRENCY | no |  | Retenciones y pagos a cuenta deducidos: lo que va al Haber de las 473 (detalle en ImpuestosSociedadesRetenciones). |
| CreditoPerdidas | CURRENCY | no |  | Crédito por pérdidas aplicado (6301 al Debe y 4745 al Haber). |
| Resultado | CURRENCY | no |  | Cuota líquida − retenciones: positivo a ingresar (4752), negativo a devolver (4709). |
| Motivo | TEXT(255) | sí |  | Motivo que dio el operador al confirmar (obligatorio si se repite, si la cuota no es la calculada o antes de terminar el ejercicio). |
| IdAsiento | LONG | sí |  | Asiento del impuesto. |
| Operador | TEXT(100) | sí |  | Operador que lo confirmó. |
| FechaHoraConfirmacion | DATETIME | no |  | Fecha y hora de la confirmación. |
| SaldoRetenciones | CURRENCY | no |  | Suma de los saldos deudores de las 473 a 31/12 al confirmar; si cambia, el impuesto queda desactualizado. |
| BasesNegativasAeat | CURRENCY | sí |  | Bases negativas pendientes de compensar según los datos fiscales de la AEAT; vacía si no se importaron ni escribieron. |
| ResultadoPresentadoAeat | CURRENCY | sí |  | Resultado de la declaración ya presentada (casilla 621 del modelo 200) según los datos fiscales de la AEAT. |
| RentaViviendas | CURRENCY | no |  | Renta de viviendas aplicada en la bonificación (la calculada o la escrita). |
| RentaViviendasCalculada | CURRENCY | no |  | Renta de viviendas calculada: ingresos − gastos directos − indirectos en proporción a los ingresos ordinarios. |

Índices:
- FK_ImpuestosSociedades_Asiento: IdAsiento
- FK_ImpuestosSociedades_Ejercicio: IdSociedadEjercicio
- PK_ImpuestosSociedades (clave primaria): IdImpuestoSociedades
- UX_ImpuestosSociedades_Ejercicio (único): IdSociedadEjercicio

Relaciones:
- FK_ImpuestosSociedades_Asiento: (IdAsiento) → Asientos (IdAsiento); borrado SET NULL, actualización NO ACTION
- FK_ImpuestosSociedades_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## ImpuestosSociedadesAjustes

- Dueño funcional: `contabilidad/procesos/impuesto-sociedades`
- Líneas de ajuste al resultado contable de un cálculo del Impuesto sobre Sociedades, como las escribió el operador.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdImpuestoSociedadesAjuste | COUNTER | no |  | Identificador de la línea. |
| IdImpuestoSociedades | LONG | no |  | Cálculo al que pertenece. |
| Orden | LONG | no |  | Orden de la línea en la pantalla. |
| Temporal | YESNO | no |  | Sí: ajuste temporal; no: permanente. |
| Aumento | YESNO | no |  | Sí: aumenta el resultado; no: lo disminuye. |
| Descripcion | TEXT(255) | no |  | Texto del ajuste (por ejemplo «Multas y sanciones» o «Ajuste art. 21.3»). |
| Cuenta | TEXT(10) | sí |  | Cuenta de la que sale, si se añadió desde los posibles ajustes. |
| Importe | CURRENCY | no |  | Importe del ajuste, positivo. |
| Linea200 | TEXT(30) | sí |  | Línea del detalle de correcciones del 200 del ajuste: EXENCION_ART21 (transmisión de valores de entidades residentes) u OTRAS. |

Índices:
- FK_ImpuestosSociedadesAjustes_Impuesto: IdImpuestoSociedades
- IX_ImpuestosSociedadesAjustes_Impuesto: IdImpuestoSociedades, Orden
- PK_ImpuestosSociedadesAjustes (clave primaria): IdImpuestoSociedadesAjuste

Relaciones:
- FK_ImpuestosSociedadesAjustes_Impuesto: (IdImpuestoSociedades) → ImpuestosSociedades (IdImpuestoSociedades); borrado NO ACTION, actualización NO ACTION

## ImpuestosSociedadesDatosAeat

- Dueño funcional: `contabilidad/procesos/impuesto-sociedades`
- Retenciones y pagos a cuenta de los datos fiscales de la AEAT usados en un cálculo del Impuesto sobre Sociedades (sin el fichero).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdImpuestoSociedadesDatoAeat | COUNTER | no |  | Identificador de la línea. |
| IdImpuestoSociedades | LONG | no |  | Cálculo al que pertenece. |
| Orden | LONG | no |  | Orden de la línea. |
| Modelo | TEXT(10) | no |  | Modelo que la informa: 202 (pago fraccionado), 193 (capital mobiliario), 180 (alquiler de locales)… |
| Nif | TEXT(20) | sí |  | NIF del pagador, si lo trae. |
| Nombre | TEXT(120) | no |  | Nombre del pagador o concepto. |
| Importe | CURRENCY | no |  | Retención o pago a cuenta según la AEAT. |
| Cuenta | TEXT(10) | sí |  | Subcuenta 473 a la que corresponde; vacía si está sin asignar (no se deduce). |

Índices:
- FK_ImpuestosSociedadesDatosAeat_Impuesto: IdImpuestoSociedades
- IX_ImpuestosSociedadesDatosAeat_Impuesto: IdImpuestoSociedades, Orden
- PK_ImpuestosSociedadesDatosAeat (clave primaria): IdImpuestoSociedadesDatoAeat

Relaciones:
- FK_ImpuestosSociedadesDatosAeat_Impuesto: (IdImpuestoSociedades) → ImpuestosSociedades (IdImpuestoSociedades); borrado NO ACTION, actualización NO ACTION

## ImpuestosSociedadesRetenciones

- Dueño funcional: `contabilidad/procesos/impuesto-sociedades`
- Contraste de retenciones de un cálculo del Impuesto sobre Sociedades: por pagador, Hacienda frente a contabilidad y el valor usado.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdImpuestoSociedadesRetencion | COUNTER | no |  | Identificador de la línea. |
| IdImpuestoSociedades | LONG | no |  | Cálculo al que pertenece. |
| Clave | TEXT(80) | no |  | Clave de la fila: «cuenta\|NIF o pagador» si la contabilidad la tiene, «AEAT\|modelo\|pagador» si solo la conoce Hacienda. |
| Pagador | TEXT(120) | no |  | Pagador (o la 473 si sus apuntes no tienen pagador). |
| Nif | TEXT(20) | sí |  | NIF del pagador, si se conoce. |
| Cuenta | TEXT(10) | sí |  | Subcuenta 473 a cuyo Haber va el valor; vacía si no se eligió. |
| Hacienda | CURRENCY | sí |  | Lo que dicen los datos fiscales de la AEAT; vacío sin datos fiscales. |
| Contable | CURRENCY | no |  | Lo contabilizado en la 473 para ese pagador (Debe − Haber de sus apuntes). |
| Propuesto | CURRENCY | no |  | Lo propuesto: lo de Hacienda o, sin datos fiscales, lo contabilizado. |
| Valor | CURRENCY | no |  | Valor usado en el IS (Haber de la 473 en el asiento); lo que no se usa se queda en la cuenta. |
| Escrito | YESNO | no |  | Sí si el operador escribió o copió el valor en lugar del propuesto. |
| Justificacion | TEXT(255) | sí |  | Por qué el valor no es el de Hacienda (por ejemplo, el certificado del pagador). |

Índices:
- FK_ImpuestosSociedadesRetenciones_Impuesto: IdImpuestoSociedades
- IX_ImpuestosSociedadesRetenciones_Impuesto: IdImpuestoSociedades, Clave
- PK_ImpuestosSociedadesRetenciones (clave primaria): IdImpuestoSociedadesRetencion

Relaciones:
- FK_ImpuestosSociedadesRetenciones_Impuesto: (IdImpuestoSociedades) → ImpuestosSociedades (IdImpuestoSociedades); borrado NO ACTION, actualización NO ACTION

## IVARepercutido

- Dueño funcional: `contabilidad/procesos`
- Libro registro de IVA repercutido (facturas emitidas): una fila por factura con sus totales; el desglose por tipo está en DesglosesIVARepercutido.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIVARepercutido | COUNTER | no |  | Identificador autonumérico del registro. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio del libro. |
| IdCliente | LONG | sí |  | Cliente de la factura. |
| IdAsiento | LONG | sí |  | Asiento de la factura. |
| FechaExpedicion | DATETIME | no |  | Fecha de expedición de la factura. |
| FechaOperacion | DATETIME | no |  | Fecha de la operación, si es distinta de la de expedición. |
| FechaHoraRegistroContable | DATETIME | no |  | Fecha y hora en que se anotó en el libro. |
| IdPeriodoIVA | LONG | no |  | Periodo de IVA (trimestre) en que se declara; del mismo ejercicio. |
| NumeroFactura | TEXT(100) | sí |  | Número de la factura. |
| NombreCliente | TEXT(150) | sí |  | Nombre o razón social del cliente en la factura. |
| IdentificacionFiscalCliente | TEXT(30) | sí |  | NIF o identificación fiscal del cliente. |
| PaisCliente | TEXT(3) | sí |  | País del cliente (código ISO). |
| IdTipoOperacion | LONG | no |  | Tipo de operación (TiposOperacion). |
| ImporteTotalFactura | CURRENCY | no |  | Total de la factura. |
| BaseImponibleTotal | CURRENCY | no |  | Suma de las bases imponibles. |
| CuotaRepercutidaTotal | CURRENCY | no |  | Suma de las cuotas de IVA. |
| RecargoEquivalenciaTotal | CURRENCY | no |  | Suma de las cuotas de recargo de equivalencia. |
| IncluidoModelo347 | YESNO | no |  | Sí: cuenta para la declaración de operaciones con terceros (347). |
| Estado | TEXT(20) | no |  | Estado del registro: REGISTRADO. |
| Descripcion | LONGTEXT | sí |  | Descripción de la operación. |
| OperadorCreacion | TEXT(100) | sí |  | Operador o proceso que creó el registro. |
| FechaHoraCreacion | DATETIME | no |  | Fecha y hora en que se creó. |
| IdFactura | LONG | sí |  | Factura de venta del programa; vacía en las importadas de ContaSol. |

Índices:
- FK_IVAR_Asiento: IdAsiento
- FK_IVAR_Cliente: IdCliente
- FK_IVAR_Ejercicio: IdSociedadEjercicio
- FK_IVAR_Periodo: IdPeriodoIVA
- FK_IVAR_Tipo: IdTipoOperacion
- IX_IVAR_Factura: IdFactura
- PK_IVARepercutido (clave primaria): IdIVARepercutido

Relaciones:
- FK_IVAR_Asiento: (IdAsiento) → Asientos (IdAsiento); borrado NO ACTION, actualización NO ACTION
- FK_IVAR_Cliente: (IdCliente) → Clientes (IdCliente); borrado NO ACTION, actualización NO ACTION
- FK_IVAR_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION
- FK_IVAR_Periodo: (IdPeriodoIVA) → PeriodosIVA (IdPeriodoIVA); borrado NO ACTION, actualización NO ACTION
- FK_IVAR_Tipo: (IdTipoOperacion) → TiposOperacion (IdTipoOperacion); borrado NO ACTION, actualización NO ACTION

## IVASoportado

- Dueño funcional: `contabilidad/procesos`
- Libro registro de IVA soportado (facturas recibidas): una fila por factura con sus totales; el desglose por tipo está en DesglosesIVASoportado.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIVASoportado | COUNTER | no |  | Identificador autonumérico del registro. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio del libro. |
| IdProveedor | LONG | sí |  | Proveedor de la factura. |
| IdAsiento | LONG | sí |  | Asiento de la factura. |
| FechaExpedicion | DATETIME | no |  | Fecha de expedición de la factura. |
| FechaOperacion | DATETIME | no |  | Fecha de la operación, si es distinta. |
| FechaHoraRegistroContable | DATETIME | no |  | Fecha y hora en que se anotó en el libro. |
| IdPeriodoIVA | LONG | no |  | Periodo de IVA (trimestre) en que se declara; del mismo ejercicio. |
| NumeroFactura | TEXT(100) | sí |  | Número de la factura del proveedor. |
| NombreProveedor | TEXT(150) | sí |  | Nombre o razón social del proveedor. |
| IdentificacionFiscalProveedor | TEXT(30) | sí |  | NIF o identificación fiscal del proveedor. |
| PaisProveedor | TEXT(3) | sí |  | País del proveedor (código ISO). |
| IdTipoOperacion | LONG | no |  | Tipo de operación (TiposOperacion): nacional, intracomunitaria o importación. |
| TipoBienServicio | TEXT(20) | sí |  | Si se compran bienes o servicios. |
| InversionSujetoPasivo | YESNO | no |  | Sí: con inversión del sujeto pasivo (el IVA se autorrepercute). |
| ImporteTotalFactura | CURRENCY | no |  | Total de la factura. |
| BaseImponibleTotal | CURRENCY | no |  | Suma de las bases imponibles. |
| CuotaSoportadaTotal | CURRENCY | no |  | Suma de las cuotas de IVA soportadas. |
| CuotaDevengadaAutorrepercutidaTotal | CURRENCY | no |  | Suma de las cuotas autorrepercutidas. |
| CuotaDeducibleTotal | CURRENCY | no |  | Suma de las cuotas deducibles. |
| IncluidoModelo347 | YESNO | no |  | Sí: cuenta para la declaración de operaciones con terceros (347). |
| Estado | TEXT(20) | no |  | Estado del registro: REGISTRADO. |
| Descripcion | LONGTEXT | sí |  | Descripción de la operación. |
| OperadorCreacion | TEXT(100) | sí |  | Operador o proceso que creó el registro. |
| FechaHoraCreacion | DATETIME | no |  | Fecha y hora en que se creó. |
| BienInversion | YESNO | no |  | Sí: es un bien de inversión (cuenta del grupo 2); va aparte en el libro y en la prorrata. |

Índices:
- FK_IVAS_Asiento: IdAsiento
- FK_IVAS_Ejercicio: IdSociedadEjercicio
- FK_IVAS_Periodo: IdPeriodoIVA
- FK_IVAS_Proveedor: IdProveedor
- FK_IVAS_Tipo: IdTipoOperacion
- PK_IVASoportado (clave primaria): IdIVASoportado

Relaciones:
- FK_IVAS_Asiento: (IdAsiento) → Asientos (IdAsiento); borrado NO ACTION, actualización NO ACTION
- FK_IVAS_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION
- FK_IVAS_Periodo: (IdPeriodoIVA) → PeriodosIVA (IdPeriodoIVA); borrado NO ACTION, actualización NO ACTION
- FK_IVAS_Proveedor: (IdProveedor) → Proveedores (IdProveedor); borrado NO ACTION, actualización NO ACTION
- FK_IVAS_Tipo: (IdTipoOperacion) → TiposOperacion (IdTipoOperacion); borrado NO ACTION, actualización NO ACTION

## LiquidacionesIva

- Dueño funcional: `contabilidad/procesos/liquidacion-iva`
- Liquidación del IVA de un trimestre del ejercicio: lo calculado desde los libros, lo liquidado y su asiento (lote contabilidad/procesos/liquidacion-iva).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLiquidacionIva | COUNTER | no |  | Identificador de la liquidación. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio liquidado. |
| Trimestre | BYTE | no |  | Trimestre liquidado, de 1 a 4. |
| Prorrata | DECIMAL | sí |  | Prorrata provisional usada, en tanto por uno (0,15 = 15 %). |
| ResultadoCalculado | CURRENCY | no |  | Resultado del 303 calculado desde los libros de IVA: positivo a ingresar, negativo a compensar, antes de compensar trimestres anteriores. |
| ImporteLiquidado | CURRENCY | no |  | Resultado con el que se liquidó: el calculado o el que fijó el operador para ajustarlo a lo presentado. |
| Compensado | CURRENCY | no |  | Crédito de la 4700 de trimestres anteriores aplicado en esta liquidación. |
| Ajuste | CURRENCY | no |  | Línea de ajuste del asiento: positiva a la 6391 (sale a pagar menos), negativa a la 6341 (sale a pagar más). |
| Motivo | TEXT(255) | sí |  | Motivo que dio el operador al confirmar (obligatorio con ajuste o en un trimestre cerrado). |
| IdAsiento | LONG | sí |  | Asiento de la liquidación. |
| Operador | TEXT(100) | sí |  | Operador que confirmó la liquidación. |
| FechaHoraConfirmacion | DATETIME | no |  | Fecha y hora de la confirmación. |

Índices:
- FK_LiquidacionesIva_Asiento: IdAsiento
- FK_LiquidacionesIva_Ejercicio: IdSociedadEjercicio
- PK_LiquidacionesIva (clave primaria): IdLiquidacionIva
- UX_LiquidacionesIva_Trimestre (único): IdSociedadEjercicio, Trimestre

Relaciones:
- FK_LiquidacionesIva_Asiento: (IdAsiento) → Asientos (IdAsiento); borrado SET NULL, actualización NO ACTION
- FK_LiquidacionesIva_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## ModelosBalance

- Dueño funcional: `contabilidad/balances`
- Modelos de los estados financieros (balance de situación y pérdidas y ganancias del PGC de pymes) con su vigencia.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdModeloBalance | COUNTER | no |  | Identificador autonumérico del modelo. |
| Codigo | TEXT(40) | no |  | Código estable y versionado del modelo normativo. |
| Nombre | TEXT(150) | no |  | Nombre del modelo. |
| TipoBalance | BYTE | no |  | 1: Pérdidas y ganancias; 2: Balance de situación. |
| VersionNormativa | TEXT(30) | no |  | Norma de la que sale (p. ej. PGC Pymes 2008). |
| FechaVigenciaDesde | DATETIME | no |  | Primer día en que vale el modelo. |
| FechaVigenciaHasta | DATETIME | sí |  | Último día en que vale; vacío: vigente. |
| FuenteNormativa | TEXT(255) | no |  | Referencia de la norma publicada. |
| EstaActivo | YESNO | no |  | No: el modelo no se ofrece. |

Índices:
- PK_ModelosBalance (clave primaria): IdModeloBalance
- UX_ModelosBalance_Codigo (único): Codigo

## ModelosSociedad

- Dueño funcional: `contabilidad/modelos-tributarios`
- Modelos que presenta cada sociedad: los que salen en Contabilidad › Modelos tributarios, en sus plazos y en los avisos de Inicio (contabilidad/modelos-tributarios).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdModeloSociedad | COUNTER | no |  | Identificador. |
| IdSociedad | TEXT(3) | no |  | Sociedad. |
| Modelo | TEXT(3) | no |  | Número del modelo (303, 111, 190…). |
| Visible | YESNO | no |  | Si el modelo sale en la pantalla, los plazos y los avisos de esta sociedad. |

Índices:
- PK_ModelosSociedad (clave primaria): IdModeloSociedad
- UX_ModelosSociedad_Modelo (único): IdSociedad, Modelo

## NodosBalance

- Dueño funcional: `contabilidad/balances`
- Partidas de cada modelo de balance (bloques, apartados y líneas) en su orden oficial de presentación.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdNodoBalance | COUNTER | no |  | Identificador autonumérico de la partida. |
| IdModeloBalance | LONG | no |  | Modelo al que pertenece. |
| IdNodoPadre | LONG | sí |  | Nodo superior; nulo únicamente para las raíces. |
| Codigo | TEXT(60) | no |  | Código de la partida en el modelo oficial (p. ej. A.I.1). |
| Nombre | TEXT(255) | no |  | Nombre de la partida. |
| TipoNodo | BYTE | no |  | Nivel de la partida en el modelo: 0 raíz, 1 bloque, 2 apartado, 3 línea. |
| Orden | LONG | no |  | Orden oficial de presentación dentro del modelo. |
| Nivel | BYTE | no |  | Profundidad de la partida en el árbol. |
| Multiplicador | SHORT | no |  | Signo con que la partida suma a su superior: 1 o -1. |
| MostrarSiEsCero | YESNO | no |  | Sí: la partida sale aunque su importe sea cero. |
| EstaActivo | YESNO | no |  | No: la partida no sale. |

Índices:
- FK_NodosBalance_Modelo: IdModeloBalance
- FK_NodosBalance_Padre: IdNodoPadre
- IX_NodosBalance_PadreOrden: IdModeloBalance, IdNodoPadre, Orden
- PK_NodosBalance (clave primaria): IdNodoBalance
- UX_NodosBalance_Codigo (único): IdModeloBalance, Codigo

Relaciones:
- FK_NodosBalance_Modelo: (IdModeloBalance) → ModelosBalance (IdModeloBalance); borrado NO ACTION, actualización NO ACTION
- FK_NodosBalance_Padre: (IdNodoPadre) → NodosBalance (IdNodoBalance); borrado NO ACTION, actualización NO ACTION

## PeriodosIVA

- Dueño funcional: `contabilidad/procesos`
- Periodos de declaración del IVA (trimestres) de cada ejercicio.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPeriodoIVA | COUNTER | no |  | Identificador autonumérico del periodo. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio del periodo. |
| Numero | BYTE | no |  | Número del periodo en el ejercicio (1 a 4 los trimestres). |
| FechaInicio | DATETIME | no |  | Primer día del periodo. |
| FechaFin | DATETIME | no |  | Último día del periodo. |
| Estado | TEXT(20) | no |  | Estado del periodo: ABIERTO o CERRADO (ya declarado). |

Índices:
- FK_PeriodosIVA_Ejercicio: IdSociedadEjercicio
- PK_PeriodosIVA (clave primaria): IdPeriodoIVA
- UX_PeriodosIVA_EjercicioNumero (único): IdSociedadEjercicio, Numero

Relaciones:
- FK_PeriodosIVA_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## PlanesContables

- Dueño funcional: `contabilidad/cuenta-contable`
- Planes contables de referencia (PGC general, de pymes…). Hoy está vacía.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlanContable | COUNTER | no |  | Identificador autonumérico del plan. |
| Codigo | TEXT(30) | no |  | Código del plan (no es un número de cuenta). |
| Nombre | TEXT(150) | no |  | Nombre del plan. |
| VersionPlan | TEXT(30) | sí |  | Versión del plan (p. ej. 2008). |
| EstaActivo | YESNO | no |  | No: el plan no se ofrece. |

Índices:
- PK_PlanesContables (clave primaria): IdPlanContable
- UX_PlanesContables_Codigo (único): Codigo

## PlantillasAsiento

- Dueño funcional: `contabilidad/plantillas-asiento`
- Plantillas de asiento: recetas de apuntes con fórmulas que proponen uno o varios asientos (contabilidad/plantillas-asiento).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlantillaAsiento | COUNTER | no |  | Identificador de la plantilla. |
| Nombre | TEXT(100) | no |  | Nombre de la plantilla que ve el usuario (p. ej. «Anular asiento»). |
| Descripcion | LONGTEXT | sí |  | Explicación para el usuario de qué asiento genera y cuándo usarla. |
| Tipo | TEXT(10) | no |  | USUARIO: se ofrece en el asiento manual y en el Mayor. SISTEMA: solo la ejecuta su proceso (p. ej. la nómina). |
| IdSociedad | TEXT(3) | sí |  | Empresa a la que pertenece; vacío = todas las empresas. |
| Origen | TEXT(10) | no |  | Qué necesita: NINGUNO, ASIENTO (un asiento entero), APUNTE (un apunte), SUBCUENTA (una subcuenta y su saldo) o PROCESO (registros de un proceso). |
| ClaveProceso | TEXT(50) | sí |  | Con origen PROCESO, el proceso que la ejecuta (p. ej. nominas). |
| ReglaFecha | TEXT(20) | no |  | TRIMESTRE_ACTIVO: primer día del trimestre activo o la fecha del origen si es posterior. FECHA_ORIGEN: la fecha del origen. |
| AgruparPorCuenta | YESNO | no |  | Sí: suma en una línea los importes de la misma cuenta y genera un solo asiento para todos los registros del proceso. |
| Activa | YESNO | no |  | Solo las activas se ofrecen y se ejecutan. |
| MotivoPropuesto | TEXT(255) | sí |  | Texto que se propone como motivo del cambio (el motivo es obligatorio al ejecutar). |
| Ejemplo | LONGTEXT | sí |  | Ejemplo ficticio en JSON (origen y datos de entrada) del que sale la vista previa de la plantilla. |
| Orden | SHORT | no |  | Orden en que se ofrece la plantilla en las listas. |
| Clase | TEXT(12) | sí |  | CORRECCION: corrige un asiento, un apunte o una subcuenta desde el Mayor. GUIA: explicación y asiento de ejemplo. ASISTENTE: pide datos y propone un asiento. PROCESO: la ejecuta un proceso. |
| ClaveSerie | TEXT(50) | sí |  | Clave fija de una plantilla que viene con el programa (p. ej. anular-asiento); vacía en las creadas por el usuario. Sirve para «Volver a la versión de serie» y para que la siembra no la duplique ni la pise. |

Índices:
- FK_PlantillasAsiento_Sociedad: IdSociedad
- IX_PlantillasAsiento_Nombre: Nombre
- PK_PlantillasAsiento (clave primaria): IdPlantillaAsiento
- UX_PlantillasAsiento_ClaveSerie (único): ClaveSerie

Relaciones:
- FK_PlantillasAsiento_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## PlantillasAsientoDatos

- Dueño funcional: `contabilidad/plantillas-asiento`
- Datos de entrada que pide cada plantilla antes de proponer el asiento.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlantillaAsientoDato | COUNTER | no |  | Identificador del dato. |
| IdPlantillaAsiento | LONG | no |  | Plantilla a la que pertenece. |
| Orden | SHORT | no |  | Orden en que se pide el dato. |
| Nombre | TEXT(50) | no |  | Nombre con que lo usan las fórmulas, sin espacios (p. ej. NuevaCuenta). |
| Etiqueta | TEXT(100) | no |  | Texto con que se pide al usuario. |
| Tipo | TEXT(10) | no |  | IMPORTE, CUENTA, TEXTO o FECHA. |
| ValorPropuesto | TEXT(255) | sí |  | Fórmula del valor que se propone (p. ej. Importe o UltimaUsada()). |
| FiltroCuenta | TEXT(30) | sí |  | En un dato de cuenta, prefijo de las cuentas que admite y que ofrece el buscador (p. ej. 551). |
| Ayuda | TEXT(255) | sí |  | Ayuda para el usuario sobre el dato. |
| Obligatorio | YESNO | no |  | Sí: no se propone el asiento sin este dato. |

Índices:
- FK_PlantillasAsientoDatos_Plantilla: IdPlantillaAsiento
- PK_PlantillasAsientoDatos (clave primaria): IdPlantillaAsientoDato
- UX_PlantillasAsientoDatos_Nombre (único): IdPlantillaAsiento, Nombre

Relaciones:
- FK_PlantillasAsientoDatos_Plantilla: (IdPlantillaAsiento) → PlantillasAsiento (IdPlantillaAsiento); borrado NO ACTION, actualización NO ACTION

## PlantillasAsientoLineas

- Dueño funcional: `contabilidad/plantillas-asiento`
- Líneas de cada plantilla: un apunte de uno de sus asientos, con fórmulas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlantillaAsientoLinea | COUNTER | no |  | Identificador de la línea. |
| IdPlantillaAsiento | LONG | no |  | Plantilla a la que pertenece. |
| NumeroAsiento | SHORT | no |  | Asiento de la plantilla al que va la línea (una plantilla puede generar varios: 1, 2…). |
| Orden | SHORT | no |  | Orden de la línea dentro de su asiento. |
| PorCadaApunte | YESNO | no |  | Sí: la línea se repite por cada apunte del asiento de origen (anular, rehacer) con los campos de ese apunte. |
| FormulaCuenta | TEXT(255) | no |  | Fórmula de la cuenta: un campo, un dato, CuentaCuadres, CuentaTesoreria, un código entre comillas o un prefijo terminado en ?. |
| Lado | TEXT(255) | no |  | D, H, SIGNO (positivo al Haber), MISMO o CONTRARIO (al lado del apunte de origen), o una fórmula que dé uno de ellos. |
| FormulaImporte | TEXT(255) | no |  | Fórmula del importe (decimal, redondeado a 2 decimales); 0 = no se crea la línea; negativo = cambia de lado. |
| FormulaConcepto | TEXT(255) | sí |  | Fórmula del concepto del apunte (p. ej. "Anulación: " & Concepto). |
| FormulaCentro | TEXT(255) | sí |  | Fórmula del centro de coste (p. ej. Centro, el del apunte de origen); vacío = sin centro. |
| Condicion | TEXT(255) | sí |  | Fórmula que, si da falso, hace que no se cree la línea; vacío = siempre. |

Índices:
- FK_PlantillasAsientoLineas_Plantilla: IdPlantillaAsiento
- PK_PlantillasAsientoLineas (clave primaria): IdPlantillaAsientoLinea
- UX_PlantillasAsientoLineas_Orden (único): IdPlantillaAsiento, NumeroAsiento, Orden

Relaciones:
- FK_PlantillasAsientoLineas_Plantilla: (IdPlantillaAsiento) → PlantillasAsiento (IdPlantillaAsiento); borrado NO ACTION, actualización NO ACTION

## PresentacionesAeat

- Dueño funcional: `contabilidad/modelos-tributarios/presentacion`
- Modelo presentado a la AEAT desde el programa: la respuesta aceptada (CSV, justificante) y su PDF (contabilidad/modelos-tributarios/presentacion).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPresentacionAeat | COUNTER | no |  | Identificador de la presentación. |
| IdSociedad | TEXT(3) | no |  | Sociedad declarante. |
| Modelo | TEXT(3) | no |  | Modelo presentado (303, 390, 111…). |
| Ejercicio | SHORT | no |  | Ejercicio de devengo. |
| Periodo | TEXT(2) | no |  | Periodo como lo escribe la AEAT: 1T a 4T, 01 a 12 o 0A. |
| Entorno | TEXT(10) | no |  | PRUEBAS (entorno de pruebas de la AEAT, sin efectos) o PRODUCCION, el de la BD. |
| FechaHora | DATETIME | no |  | Fecha y hora de la presentación según la AEAT. |
| Csv | TEXT(16) | no |  | Código seguro de verificación de la declaración. |
| Expediente | TEXT(25) | sí |  | Número de expediente de la AEAT. |
| Justificante | TEXT(13) | no |  | Número de justificante de la declaración (13 cifras). |
| ComplementariaDe | TEXT(13) | sí |  | En una rectificativa (complementaria), el justificante de la declaración anterior. |
| FormaPago | TEXT(1) | sí |  | Forma de pago según la AEAT: U domiciliación, I ingreso con NRC, C a compensar, N sin resultado… |
| Importe | CURRENCY | no |  | Importe a ingresar según la AEAT (0 si no sale a ingresar). |
| Resultado | CURRENCY | no |  | Resultado del modelo que se liquida en la contabilidad (en el 303, la casilla 66, antes de compensar). |
| NifPresentador | TEXT(9) | sí |  | NIF del presentador (el titular del certificado). |
| Presentador | TEXT(120) | sí |  | Nombre del presentador (el titular del certificado). |
| Operador | TEXT(100) | sí |  | Operador del programa que dio la conformidad y presentó. |
| Fichero | LONGTEXT | no |  | Fichero enviado, con el diseño de registro del modelo. |
| Respuesta | LONGTEXT | sí |  | Respuesta JSON de la AEAT. |
| Avisos | LONGTEXT | sí |  | Avisos y advertencias de la AEAT, uno por línea. |
| UrlPdf | TEXT(255) | sí |  | Dirección de descarga del PDF justificante que dio la AEAT. |
| RutaPdf | TEXT(255) | sí |  | PDF justificante archivado en la carpeta de documentos de la empresa (vacío si no se pudo descargar). |
| Origen | TEXT(10) | sí |  | PROGRAMA: presentada desde el programa (vacío en las anteriores al esquema 73); AEAT: presentada fuera del programa y traída por «Consultar a la AEAT» (sin importe ni fichero). |
| IdDocumento | LONG | sí |  | Documento del gestor documental con el PDF justificante (tipo «Modelo presentado», vinculado al modelo y periodo); RutaPdf guarda su ruta. |
| CasillasJustificante | LONGTEXT | sí |  | Casillas con importe leídas del PDF justificante de la AEAT («27=2384.87;45=404.53», punto decimal); vacía si no se ha leído. Se comparan con lo calculado: si alguna difiere, el periodo sale «Desactualizado». |

Índices:
- FK_PresentacionesAeat_Documento: IdDocumento
- FK_PresentacionesAeat_Sociedad: IdSociedad
- IX_PresentacionesAeat_Periodo: IdSociedad, Modelo, Ejercicio, Periodo
- PK_PresentacionesAeat (clave primaria): IdPresentacionAeat

Relaciones:
- FK_PresentacionesAeat_Documento: (IdDocumento) → Documentos (IdDocumento); borrado SET NULL, actualización NO ACTION
- FK_PresentacionesAeat_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## PresentacionesTributarias

- Dueño funcional: `contabilidad/modelos-tributarios`
- Presentaciones de modelos tributarios de cada ejercicio: periodo, estado, justificante y rectificaciones.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPresentacionTributaria | COUNTER | no |  | Identificador autonumérico de la presentación. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio de la obligación presentada. |
| TipoPresentacion | TEXT(20) | no |  | Modelo u obligación que puede condicionar modificaciones contables. |
| Periodicidad | BYTE | no |  | Periodicidad del modelo (trimestral, mensual, anual). |
| FechaDesde | DATETIME | no |  | Primer día contable protegido por la presentación. |
| FechaHasta | DATETIME | no |  | Último día contable protegido por la presentación. |
| EstadoPresentacion | BYTE | no |  | Estado de la presentación (preparada, presentada, rectificada…). |
| NumeroJustificante | TEXT(100) | sí |  | Número de justificante que da la AEAT. |
| FechaHoraPresentacion | DATETIME | sí |  | Fecha y hora de la presentación. |
| Operador | TEXT(100) | sí |  | Operador que la presentó. |
| IdPresentacionRectificada | LONG | sí |  | Presentación anterior a la que corrige (complementaria o sustitutiva). |
| Observaciones | LONGTEXT | sí |  | Notas de la presentación. |

Índices:
- FK_Presentaciones_Ejercicios: IdSociedadEjercicio
- FK_Presentaciones_Rectificada: IdPresentacionRectificada
- IX_Presentaciones_Periodo: IdSociedadEjercicio, FechaDesde, FechaHasta
- IX_Presentaciones_Tipo: TipoPresentacion, EstadoPresentacion
- PK_PresentacionesTributarias (clave primaria): IdPresentacionTributaria

Relaciones:
- FK_Presentaciones_Ejercicios: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION
- FK_Presentaciones_Rectificada: (IdPresentacionRectificada) → PresentacionesTributarias (IdPresentacionTributaria); borrado NO ACTION, actualización NO ACTION

## RegistroCambiosApuntes

- Dueño funcional: `contabilidad/asientos`
- Historial de cambios de los apuntes, campo a campo: qué cambió, de qué valor a cuál, quién y por qué.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCambioApunte | COUNTER | no |  | Identificador autonumérico del cambio. |
| IdLote | TEXT(36) | no |  | Identificador común de los cambios hechos a la vez. |
| FechaHora | DATETIME | no |  | Fecha y hora del cambio. |
| Operador | TEXT(100) | no |  | Operador o proceso que lo hizo. |
| Motivo | LONGTEXT | no |  | Por qué se hizo. |
| IdAsiento | LONG | no |  | Asiento afectado. |
| IdApunte | LONG | sí |  | Apunte afectado. |
| Orden | SHORT | sí |  | Orden del apunte en el asiento. |
| Operacion | TEXT(15) | no |  | Qué se hizo con el apunte: ALTA, CAMBIO o BAJA. |
| Campo | TEXT(64) | no |  | Campo que cambió (vacío en altas y bajas). |
| ValorAntiguo | LONGTEXT | sí |  | Valor antes del cambio. |
| ValorNuevo | LONGTEXT | sí |  | Valor después del cambio. |

Índices:
- IX_RegistroCambiosApuntes_Asiento: IdAsiento
- IX_RegistroCambiosApuntes_Lote: IdLote
- PK_RegistroCambiosApuntes (clave primaria): IdCambioApunte

## ReglasCuentasBalance

- Dueño funcional: `contabilidad/balances`
- Qué cuentas van a cada partida del balance, por prefijo de cuenta, con su signo y prioridad.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdReglaCuentaBalance | COUNTER | no |  | Identificador autonumérico de la regla. |
| IdNodoBalance | LONG | no |  | Partida del balance a la que suman las cuentas. |
| TipoCoincidencia | BYTE | no |  | Cómo se comparan las cuentas: por prefijo (2) o por rango (CuentaDesde a CuentaHasta). |
| CuentaDesde | TEXT(20) | sí |  | Primera cuenta del rango, si la regla es por rango. |
| CuentaHasta | TEXT(20) | sí |  | Última cuenta del rango, si la regla es por rango. |
| PrefijoCuenta | TEXT(20) | sí |  | Prefijo que clasifica automáticamente nuevas subcuentas. |
| EsInclusion | YESNO | no |  | Sí: las cuentas suman a la partida; no: se excluyen de ella. |
| Multiplicador | SHORT | no |  | Signo aplicado al saldo Debe menos Haber. |
| Prioridad | SHORT | no |  | Gana la regla aplicable con mayor prioridad y prefijo más específico. |
| Descripcion | TEXT(255) | sí |  | Explicación de la regla. |

Índices:
- FK_ReglasBalance_Nodo: IdNodoBalance
- IX_ReglasBalance_Nodo: IdNodoBalance
- IX_ReglasBalance_Prefijo: PrefijoCuenta, Prioridad
- PK_ReglasCuentasBalance (clave primaria): IdReglaCuentaBalance

Relaciones:
- FK_ReglasBalance_Nodo: (IdNodoBalance) → NodosBalance (IdNodoBalance); borrado NO ACTION, actualización NO ACTION

## RegularizacionesBienesInversion

- Dueño funcional: `contabilidad/procesos/regularizacion-bienes-inversion`
- Lo regularizado de cada bien de inversión en el asiento del 31/12 de un ejercicio (casilla 43 del 303 del 4T) o en el de su venta (casilla 43 del trimestre de la venta).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRegularizacionBienInversion | COUNTER | no |  | Identificador de la regularización. |
| IdBienInversion | LONG | no |  | Bien regularizado. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio de la regularización (sin relación declarada: SociedadesEjercicios ya tiene el máximo de índices de Access). |
| PorcentajeDefinitivo | DECIMAL | no |  | Prorrata definitiva del ejercicio con la que se regularizó, en porcentaje; en una venta, 100 (sujeta) o 0 (exenta). |
| Importe | CURRENCY | no |  | Regularización del bien: positiva a favor (más IVA deducible), negativa en contra. |
| IdAsiento | LONG | sí |  | Asiento de la regularización del ejercicio. |
| EsVenta | YESNO | no | False | Sí: regularización única de la venta del bien en su asiento propio (casilla 43 del 303 del trimestre de la venta). No: regularización anual del asiento del 31/12. |

Índices:
- FK_RegularizacionesBienesInversion_Bien: IdBienInversion
- PK_RegularizacionesBienesInversion (clave primaria): IdRegularizacionBienInversion
- UX_RegularizacionesBienesInversion_Bien (único): IdBienInversion, IdSociedadEjercicio

Relaciones:
- FK_RegularizacionesBienesInversion_Bien: (IdBienInversion) → BienesInversion (IdBienInversion); borrado NO ACTION, actualización NO ACTION

## RelacionesAsientos

- Dueño funcional: `contabilidad/asientos`
- Relaciones entre asientos (p. ej. un asiento de corrección y el asiento que corrige).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRelacionAsiento | COUNTER | no |  | Identificador autonumérico de la relación. |
| IdAsientoOrigen | LONG | no |  | Asiento de origen (el corregido). |
| IdAsientoDestino | LONG | no |  | Asiento relacionado (el que corrige). |
| TipoRelacion | TEXT(30) | no |  | Tipo de relación: CORRECCION… |
| Motivo | LONGTEXT | sí |  | Por qué se relacionan. |

Índices:
- FK_RelAsiento_Destino: IdAsientoDestino
- FK_RelAsiento_Origen: IdAsientoOrigen
- PK_RelacionesAsientos (clave primaria): IdRelacionAsiento

Relaciones:
- FK_RelAsiento_Destino: (IdAsientoDestino) → Asientos (IdAsiento); borrado NO ACTION, actualización NO ACTION
- FK_RelAsiento_Origen: (IdAsientoOrigen) → Asientos (IdAsiento); borrado NO ACTION, actualización NO ACTION

## RelacionesCalculoBalance

- Dueño funcional: `contabilidad/balances`
- Partidas del balance que se calculan sumando otras (p. ej. el resultado del ejercicio), con su signo y orden.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRelacionCalculoBalance | COUNTER | no |  | Identificador autonumérico de la relación. |
| IdNodoResultado | LONG | no |  | Partida calculada. |
| IdNodoComponente | LONG | no |  | Partida que suma a la calculada. |
| Multiplicador | SHORT | no |  | Signo con que suma: 1 o -1. |
| Orden | SHORT | no |  | Orden del componente en el cálculo. |

Índices:
- FK_RelacionesBalance_Componente: IdNodoComponente
- FK_RelacionesBalance_Resultado: IdNodoResultado
- PK_RelacionesCalculoBalance (clave primaria): IdRelacionCalculoBalance
- UX_RelacionesBalance (único): IdNodoResultado, IdNodoComponente

Relaciones:
- FK_RelacionesBalance_Componente: (IdNodoComponente) → NodosBalance (IdNodoBalance); borrado NO ACTION, actualización NO ACTION
- FK_RelacionesBalance_Resultado: (IdNodoResultado) → NodosBalance (IdNodoBalance); borrado NO ACTION, actualización NO ACTION

## RepartosDividendos

- Dueño funcional: `contabilidad/procesos/aplicacion-resultado`
- Reparto de dividendos confirmado: su fecha, retención, cuenta de reservas, totales y su asiento (lote contabilidad/procesos/aplicacion-resultado · DIVIDENDOS · IdRepartoDividendos).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRepartoDividendos | COUNTER | no |  | Identificador del reparto; es la clave del lote de su asiento. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio en que se reparte. |
| Fecha | DATETIME | no |  | Fecha del reparto y de su asiento. |
| PorcentajeRetencion | DECIMAL | no |  | Retención aplicada, en porcentaje (19 = 19 %). |
| CuentaReservas | TEXT(10) | no |  | Cuenta de reservas que se carga por el bruto. |
| Neto | CURRENCY | no |  | Suma de lo que perciben los socios. |
| Bruto | CURRENCY | no |  | Suma de los brutos de los socios: lo que sale de reservas. |
| Retencion | CURRENCY | no |  | Suma de las retenciones de los socios (a ingresar en Hacienda). |
| Motivo | TEXT(255) | sí |  | Motivo de la última corrección (vacío en el primer reparto). |
| IdAsiento | LONG | sí |  | Asiento del reparto. |
| Operador | TEXT(100) | sí |  | Operador que lo confirmó o corrigió por última vez. |
| FechaHoraConfirmacion | DATETIME | no |  | Fecha y hora de la última confirmación. |
| CuentaAnticipo | TEXT(10) | sí |  | Cuenta de anticipos de dividendos imputada en el reparto (vacía: sin anticipo). |
| IdSocioAnticipo | LONG | sí |  | Socio a cuya 526 se imputa todo el anticipo (Socios.IdSocio). Vacío con anticipo: «Todos, por participación», repartido por el % de los socios del reparto (ver RepartosDividendosSocios.AnticipoImputado). |
| ImporteAnticipo | CURRENCY | sí |  | Importe total del anticipo imputado en el reparto (al Haber de la cuenta de anticipos); cada socio lleva su parte en RepartosDividendosSocios.AnticipoImputado. |

Índices:
- FK_RepartosDividendos_Asiento: IdAsiento
- FK_RepartosDividendos_Ejercicio: IdSociedadEjercicio
- IX_RepartosDividendos_Ejercicio: IdSociedadEjercicio, Fecha
- PK_RepartosDividendos (clave primaria): IdRepartoDividendos

Relaciones:
- FK_RepartosDividendos_Asiento: (IdAsiento) → Asientos (IdAsiento); borrado SET NULL, actualización NO ACTION
- FK_RepartosDividendos_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## RepartosDividendosSocios

- Dueño funcional: `contabilidad/procesos/aplicacion-resultado`
- Detalle por socio de un reparto de dividendos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRepartoDividendosSocio | COUNTER | no |  | Identificador de la fila. |
| IdRepartoDividendos | LONG | no |  | Reparto. |
| IdSocio | LONG | no |  | Socio. |
| Participacion | DECIMAL | sí |  | Participación del socio al repartir, en porcentaje. |
| Neto | CURRENCY | no |  | Lo que percibe el socio. |
| Bruto | CURRENCY | no |  | Neto / (1 − retención), redondeado al céntimo (al alza en el medio céntimo). |
| Retencion | CURRENCY | no |  | Bruto − neto. |
| CuentaDividendos | TEXT(10) | no |  | Subcuenta 526 del socio usada en el asiento. |
| CuentaRetencion | TEXT(10) | no |  | Subcuenta 4751 del socio usada en el asiento. |
| PagadoACuenta | CURRENCY | sí |  | Pagos a cuenta (y anticipo) que el reparto imputa al socio, como mucho su neto. Neto − PagadoACuenta es lo que quedó pendiente de pago en su 526. |
| AnticipoImputado | CURRENCY | sí |  | Parte del anticipo de la cuenta de anticipos de dividendos (551) que el reparto imputa al socio: va al Debe de su 526 y está incluida en PagadoACuenta. Vacío: ninguna. |

Índices:
- FK_RepartosDividendosSocios_Reparto: IdRepartoDividendos
- FK_RepartosDividendosSocios_Socio: IdSocio
- PK_RepartosDividendosSocios (clave primaria): IdRepartoDividendosSocio
- UX_RepartosDividendosSocios_RepartoSocio (único): IdRepartoDividendos, IdSocio

Relaciones:
- FK_RepartosDividendosSocios_Reparto: (IdRepartoDividendos) → RepartosDividendos (IdRepartoDividendos); borrado NO ACTION, actualización NO ACTION
- FK_RepartosDividendosSocios_Socio: (IdSocio) → Socios (IdSocio); borrado NO ACTION, actualización NO ACTION

## RevisionesAsientos

- Dueño funcional: `contabilidad/asientos`
- Historial de cada asiento: alta, modificación, baja o generación por lote, con el contenido antes y después.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRevisionAsiento | COUNTER | no |  | Identificador autonumérico de la revisión. |
| IdAsiento | LONG | no |  | Asiento revisado. |
| NumeroRevision | LONG | no |  | Número de la revisión del asiento (1 la primera). |
| TipoOperacion | BYTE | no |  | Qué se hizo: 0 alta, 1 modificación, 2 baja, 3 generado por un lote de un proceso. |
| Motivo | LONGTEXT | no |  | Por qué se hizo. |
| Operador | TEXT(100) | no |  | Operador o proceso que lo hizo. |
| FechaHora | DATETIME | no |  | Fecha y hora de la revisión. |
| IdLoteProceso | LONG | sí |  | Lote del proceso que lo generó (heredado; sin uso). |
| AdvertenciasAceptadas | LONGTEXT | sí |  | Advertencias que el operador aceptó al guardar. |
| ContenidoAnterior | LONGTEXT | sí |  | Instantánea JSON anterior; nula en la creación. |
| ContenidoPosterior | LONGTEXT | no |  | Instantánea JSON resultante de la operación. |

Índices:
- FK_RevisionesAsientos_Asientos: IdAsiento
- PK_RevisionesAsientos (clave primaria): IdRevisionAsiento
- UX_RevisionesAsientos_Numero (único): IdAsiento, NumeroRevision

Relaciones:
- FK_RevisionesAsientos_Asientos: (IdAsiento) → Asientos (IdAsiento); borrado NO ACTION, actualización NO ACTION

## TiposCuentaContable

- Dueño funcional: `contabilidad/cuenta-contable`
- Tipos de cuenta (proveedor, acreedor, cliente, banco, gasto, ingreso, manual) con su prefijo, longitud y naturaleza por defecto.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdTipoCuentaContable | COUNTER | no |  | Identificador autonumérico del tipo. |
| Codigo | TEXT(30) | no |  | Código del tipo (PROVEEDOR, ACREEDOR, CLIENTE, BANCO, GASTO, INGRESO, MANUAL). |
| Nombre | TEXT(100) | no |  | Nombre del tipo. |
| Prefijo | TEXT(20) | sí |  | Prefijo que se propone al crear una cuenta del tipo (p. ej. 430). |
| LongitudPredeterminada | BYTE | sí |  | Número de dígitos de las subcuentas del tipo (7). |
| Naturaleza | BYTE | no |  | Saldo normal: 0 sin definir, 1 deudora, 2 acreedora. |
| EsImputable | YESNO | no |  | Sí: las cuentas del tipo admiten apuntes. |
| EstaActivo | YESNO | no |  | No: el tipo no se ofrece. |

Índices:
- PK_TiposCuentaContable (clave primaria): IdTipoCuentaContable
- UX_TiposCuentaContable_Codigo (único): Codigo

