<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · contabilidad

## Actividades

- Dueño funcional: `contabilidad/procesos`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdActividad | COUNTER | no |  |  |
| IdSociedad | TEXT(3) | no |  |  |
| Codigo | TEXT(10) | no |  |  |
| Nombre | TEXT(100) | no |  |  |
| Deducible | BYTE | no |  |  |
| SerieCuentaIva | TEXT(4) | sí |  |  |
| Activa | YESNO | no |  |  |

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

## Apuntes

- Dueño funcional: `contabilidad/asientos`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdApunte | COUNTER | no |  |  |
| IdAsiento | LONG | no |  |  |
| Orden | SHORT | no |  |  |
| CuentaContable | TEXT(20) | no |  |  |
| ImporteDebe | CURRENCY | sí |  | Importe positivo o nulo; exactamente un lado del apunte debe estar informado. |
| ImporteHaber | CURRENCY | sí |  | Importe positivo o nulo; exactamente un lado del apunte debe estar informado. |
| Descripcion | TEXT(255) | sí |  |  |
| NumeroDocumento | TEXT(100) | sí |  |  |
| Documento | LONGTEXT | sí |  |  |
| IdCliente | LONG | sí |  |  |
| IdProveedor | LONG | sí |  |  |
| FechaVencimiento | DATETIME | sí |  |  |
| IdCentroCoste | LONG | sí |  | Único nodo analítico; su ruta determina todos los niveles superiores. |
| TipoApunte | BYTE | no |  | Distingue movimientos ordinarios y ajustes técnicos de redondeo. |
| GeneradoAutomaticamente | YESNO | no |  |  |
| MotivoGeneracion | TEXT(255) | sí |  |  |
| DiferenciaOrigen | CURRENCY | sí |  | Descuadre previo que justificó un ajuste automático. |
| Punteado | YESNO | no | No |  |

Índices:
- FK_Apuntes_Asientos: IdAsiento
- FK_Apuntes_CentrosCoste: IdCentroCoste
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

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAsiento | COUNTER | no |  |  |
| IdSociedadEjercicio | LONG | no |  |  |
| FechaContable | DATETIME | no |  | Fecha efectiva que determina ejercicio, períodos y obligaciones afectadas. |
| Descripcion | TEXT(255) | no |  |  |
| TipoAsiento | BYTE | no |  |  |
| TipoAsientoManual | BYTE | sí |  |  |
| Notas | LONGTEXT | sí |  |  |
| EstadoAsiento | BYTE | no |  |  |
| OperadorCreacion | TEXT(100) | no |  |  |
| FechaHoraCreacion | DATETIME | no |  |  |
| OperadorModificacion | TEXT(100) | sí |  |  |
| FechaHoraModificacion | DATETIME | sí |  |  |
| OperadorContabilizacion | TEXT(100) | sí |  |  |
| FechaHoraContabilizacion | DATETIME | sí |  |  |
| TotalDebe | CURRENCY | no |  | Instantánea de control recalculada desde los apuntes. |
| TotalHaber | CURRENCY | no |  | Instantánea de control recalculada desde los apuntes. |
| IdLoteProceso | LONG | sí |  |  |
| Version | LONG | no |  | Número de concurrencia optimista incrementado en cada revisión. |
| EsAutomatico | YESNO | no | No |  |
| MotorPropietario | TEXT(50) | sí |  |  |
| CodigoProceso | TEXT(100) | sí |  |  |
| ClaveEjecucion | TEXT(150) | sí |  |  |
| IdPlantillaAsiento | LONG | sí |  | Plantilla de asiento con la que se creó el asiento; vacío si no se usó ninguna. |
| CorregidoAMano | YESNO | no | No | Asiento automático cuyas cuentas o importes se han corregido a mano; se quita al regenerar su origen. |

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

## CentrosCoste

- Dueño funcional: `contabilidad/centros-coste`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCentroCoste | COUNTER | no |  |  |
| IdSociedad | TEXT(3) | no |  |  |
| IdCentroCostePadre | LONG | sí |  | Nodo superior; nulo para una raíz. |
| Codigo | TEXT(30) | no |  | Código del centro (no es una cuenta contable), único en la empresa: en el Mayor, el Diario y Activos se ve «código · nombre». |
| Nombre | TEXT(150) | no |  |  |
| Descripcion | LONGTEXT | sí |  |  |
| EsImputable | YESNO | no |  | Indica si el nodo puede asignarse directamente a un apunte. |
| EstaActivo | YESNO | no |  |  |
| Orden | SHORT | no |  |  |
| Nivel | BYTE | no |  | Profundidad derivada; cero identifica una raíz. |
| RutaJerarquica | TEXT(255) | no |  | Ruta materializada de identidades para consultar descendientes sin recursividad. |
| RutaOrden | TEXT(255) | no |  | Ruta materializada de órdenes para mostrar el árbol con ORDER BY. |
| IdCentroCosteRaiz | LONG | sí |  |  |
| IdActividad | LONG | sí |  |  |

Índices:
- FK_CentrosCoste_Actividad: IdActividad
- FK_CentrosCoste_Padre: IdCentroCostePadre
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
- FK_CentrosCoste_Sociedades: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## CodigosContablesReservados

- Dueño funcional: `contabilidad/cuenta-contable`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCodigoContableReservado | COUNTER | no |  |  |
| IdSociedad | TEXT(3) | no |  |  |
| Codigo | TEXT(30) | no |  | Código que no puede asignarse históricamente a otra identidad de la sociedad. |
| IdIdentidadContable | LONG | no |  |  |
| FechaPrimeraAsignacion | DATETIME | no |  |  |

Índices:
- PK_CodigosContablesReservados (clave primaria): IdCodigoContableReservado
- UX_CodigosReservados_SociedadCodigo (único): IdSociedad, Codigo

## ConfiguracionesContables

- Dueño funcional: `contabilidad/procesos`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSociedad | TEXT(3) | no |  |  |
| ToleranciaRedondeo | CURRENCY | no |  | Diferencia máxima en euros que CAsiento puede cuadrar automáticamente. |
| CuentaGastosRedondeo | TEXT(20) | no |  | Cuenta utilizada en el Debe cuando el Haber supera al Debe dentro de la tolerancia. |
| CuentaIngresosRedondeo | TEXT(20) | no |  | Cuenta utilizada en el Haber cuando el Debe supera al Haber dentro de la tolerancia. |
| PermitirAjusteAutomatico | YESNO | no |  |  |
| PoliticaModificacionAsientos | BYTE | no |  | Política de edición: estricta o flexible con auditoría, según el catálogo de dominio. |

Índices:
- FK_ConfiguracionesContables_Sociedades: IdSociedad
- PK_ConfiguracionesContables (clave primaria): IdSociedad

Relaciones:
- FK_ConfiguracionesContables_Sociedades: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## ConfiguracionesContablesCuentaBancaria

- Dueño funcional: `contabilidad/procesos`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConfiguracionCuentaBancaria | COUNTER | no |  |  |
| IdCuentaBancaria | LONG | no |  |  |
| IdIdentidadContableBanco | LONG | no |  |  |
| IdIdentidadCuentaPuente | LONG | sí |  |  |
| IdIdentidadSplit | LONG | sí |  |  |
| IdIdentidadGastosDivisa | LONG | sí |  |  |
| FechaDesde | DATETIME | no |  |  |
| FechaHasta | DATETIME | sí |  |  |

Índices:
- FK_ConfigBanco_Cuenta: IdCuentaBancaria
- FK_ConfigBanco_Identidad: IdIdentidadContableBanco
- PK_ConfigCuentaBancaria (clave primaria): IdConfiguracionCuentaBancaria

Relaciones:
- FK_ConfigBanco_Cuenta: (IdCuentaBancaria) → CuentasBancarias (IdCuentaBancaria); borrado NO ACTION, actualización NO ACTION
- FK_ConfigBanco_Identidad: (IdIdentidadContableBanco) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION

## CuadresCuentas

- Dueño funcional: `contabilidad/mayor`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuadreCuenta | COUNTER | no |  |  |
| IdSociedadEjercicio | LONG | no |  |  |
| CuentaContable | TEXT(20) | no |  |  |
| Cuadrada | YESNO | no |  |  |
| Saldo | CURRENCY | sí |  |  |
| Notas | LONGTEXT | sí |  |  |
| Operador | TEXT(30) | no |  |  |
| FechaHora | DATETIME | no |  |  |

Índices:
- FK_CuadresCuentas_SociedadEjercicio: IdSociedadEjercicio
- PK_CuadresCuentas (clave primaria): IdCuadreCuenta
- UX_CuadresCuentas_EjercicioCuenta (único): IdSociedadEjercicio, CuentaContable

Relaciones:
- FK_CuadresCuentas_SociedadEjercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## CuentasContables

- Dueño funcional: `contabilidad/cuenta-contable`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentaContable | COUNTER | no |  |  |
| IdIdentidadContable | LONG | no |  |  |
| IdSociedadEjercicio | LONG | no |  |  |
| IdCuentaPadre | LONG | sí |  | Cuenta superior del mismo ejercicio; no exige niveles intermedios. |
| Codigo | TEXT(30) | no |  | Número visible único dentro del ejercicio. |
| Nombre | TEXT(150) | no |  |  |
| Descripcion | LONGTEXT | sí |  |  |
| EstaActiva | YESNO | no |  |  |
| EstaBloqueada | YESNO | no |  |  |
| EsImputable | YESNO | no |  |  |
| IdCentroCostePredeterminado | LONG | sí |  |  |
| SaldoInicial | CURRENCY | no |  | Caché reconstruible desde el asiento de apertura. |
| SaldoActual | CURRENCY | no |  | Caché reconstruible que excluye el asiento de cierre. |
| NumeroApuntes | LONG | no |  | Caché reconstruible para selección y diagnóstico. |

Índices:
- IX_Cuentas_IdentidadEjercicio: IdIdentidadContable, IdSociedadEjercicio
- IX_Cuentas_Padre: IdCuentaPadre
- PK_CuentasContables (clave primaria): IdCuentaContable
- UX_Cuentas_EjercicioCodigo (único): IdSociedadEjercicio, Codigo

## CuentasContablesLegacy

- Dueño funcional: `contabilidad/cuenta-contable`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| Codigo | TEXT(10) | sí |  |  |
| Descripcion | TEXT(255) | sí |  |  |

## CuentasPlanContable

- Dueño funcional: `contabilidad/cuenta-contable`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentaPlanContable | COUNTER | no |  |  |
| IdPlanContable | LONG | no |  |  |
| IdCuentaPadre | LONG | sí |  |  |
| IdTipoCuentaContable | LONG | sí |  |  |
| Codigo | TEXT(30) | no |  |  |
| Nombre | TEXT(150) | no |  |  |
| Descripcion | LONGTEXT | sí |  |  |
| Naturaleza | BYTE | no |  |  |
| EsImputable | YESNO | no |  |  |

Índices:
- PK_CuentasPlanContable (clave primaria): IdCuentaPlanContable
- UX_CuentasPlan_Codigo (único): IdPlanContable, Codigo

## DesglosesIVASoportado

- Dueño funcional: `contabilidad/procesos`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdDesgloseIVASoportado | COUNTER | no |  |  |
| IdIVASoportado | LONG | no |  |  |
| Orden | LONG | no |  |  |
| ClaveRegimen | TEXT(10) | sí |  |  |
| CalificacionOperacion | TEXT(30) | no |  |  |
| CausaExencion | TEXT(10) | sí |  |  |
| BaseImponible | CURRENCY | no |  |  |
| TipoIVA | DECIMAL | no |  |  |
| CuotaSoportada | CURRENCY | no |  |  |
| CuotaDevengadaAutorrepercutida | CURRENCY | no |  |  |
| PorcentajeDeducible | DECIMAL | no |  |  |
| CuotaDeducible | CURRENCY | no |  |  |
| IdCuentaIVASoportado | LONG | sí |  |  |
| IdCuentaIVARepercutido | LONG | sí |  |  |

Índices:
- FK_DetIVAS_Cabecera: IdIVASoportado
- PK_DesglosesIVASoportado (clave primaria): IdDesgloseIVASoportado

Relaciones:
- FK_DetIVAS_Cabecera: (IdIVASoportado) → IVASoportado (IdIVASoportado); borrado NO ACTION, actualización NO ACTION

## F_CDP

- Dueño funcional: `contabilidad/centros-coste`
- Tabla **vinculada** a otro fichero: su estructura no se lee desde la maestra.

## F_DEP

- Dueño funcional: `contabilidad/centros-coste`
- Tabla **vinculada** a otro fichero: su estructura no se lee desde la maestra.

## IdentidadesContables

- Dueño funcional: `contabilidad/cuenta-contable`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIdentidadContable | COUNTER | no |  | Identidad estable que enlaza cuentas equivalentes entre ejercicios. |
| IdSociedad | TEXT(3) | no |  |  |
| IdTipoCuentaContable | LONG | sí |  |  |
| Naturaleza | BYTE | no |  |  |
| FechaAlta | DATETIME | no |  |  |
| FechaBaja | DATETIME | sí |  |  |

Índices:
- PK_IdentidadesContables (clave primaria): IdIdentidadContable

## IVARepercutido

- Dueño funcional: `contabilidad/procesos`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIVARepercutido | COUNTER | no |  |  |
| IdSociedadEjercicio | LONG | no |  |  |
| IdCliente | LONG | sí |  |  |
| IdAsiento | LONG | sí |  |  |
| FechaExpedicion | DATETIME | no |  |  |
| FechaOperacion | DATETIME | no |  |  |
| FechaHoraRegistroContable | DATETIME | no |  |  |
| IdPeriodoIVA | LONG | no |  |  |
| NumeroFactura | TEXT(100) | sí |  |  |
| NombreCliente | TEXT(150) | sí |  |  |
| IdentificacionFiscalCliente | TEXT(30) | sí |  |  |
| PaisCliente | TEXT(3) | sí |  |  |
| IdTipoOperacion | LONG | no |  |  |
| ImporteTotalFactura | CURRENCY | no |  |  |
| BaseImponibleTotal | CURRENCY | no |  |  |
| CuotaRepercutidaTotal | CURRENCY | no |  |  |
| RecargoEquivalenciaTotal | CURRENCY | no |  |  |
| IncluidoModelo347 | YESNO | no |  |  |
| Estado | TEXT(20) | no |  |  |
| Descripcion | LONGTEXT | sí |  |  |
| OperadorCreacion | TEXT(100) | sí |  |  |
| FechaHoraCreacion | DATETIME | no |  |  |
| IdFactura | LONG | sí |  |  |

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

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIVASoportado | COUNTER | no |  |  |
| IdSociedadEjercicio | LONG | no |  |  |
| IdProveedor | LONG | sí |  |  |
| IdAsiento | LONG | sí |  |  |
| FechaExpedicion | DATETIME | no |  |  |
| FechaOperacion | DATETIME | no |  |  |
| FechaHoraRegistroContable | DATETIME | no |  |  |
| IdPeriodoIVA | LONG | no |  |  |
| NumeroFactura | TEXT(100) | sí |  |  |
| NombreProveedor | TEXT(150) | sí |  |  |
| IdentificacionFiscalProveedor | TEXT(30) | sí |  |  |
| PaisProveedor | TEXT(3) | sí |  |  |
| IdTipoOperacion | LONG | no |  |  |
| TipoBienServicio | TEXT(20) | sí |  |  |
| InversionSujetoPasivo | YESNO | no |  |  |
| ImporteTotalFactura | CURRENCY | no |  |  |
| BaseImponibleTotal | CURRENCY | no |  |  |
| CuotaSoportadaTotal | CURRENCY | no |  |  |
| CuotaDevengadaAutorrepercutidaTotal | CURRENCY | no |  |  |
| CuotaDeducibleTotal | CURRENCY | no |  |  |
| IncluidoModelo347 | YESNO | no |  |  |
| Estado | TEXT(20) | no |  |  |
| Descripcion | LONGTEXT | sí |  |  |
| OperadorCreacion | TEXT(100) | sí |  |  |
| FechaHoraCreacion | DATETIME | no |  |  |
| BienInversion | YESNO | no |  |  |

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
- FK_LiquidacionesIva_Ejercicio: IdSociedadEjercicio
- PK_LiquidacionesIva (clave primaria): IdLiquidacionIva
- UX_LiquidacionesIva_Trimestre (único): IdSociedadEjercicio, Trimestre

Relaciones:
- FK_LiquidacionesIva_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## ModelosBalance

- Dueño funcional: `contabilidad/balances`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdModeloBalance | COUNTER | no |  |  |
| Codigo | TEXT(40) | no |  | Código estable y versionado del modelo normativo. |
| Nombre | TEXT(150) | no |  |  |
| TipoBalance | BYTE | no |  | 1: Pérdidas y ganancias; 2: Balance de situación. |
| VersionNormativa | TEXT(30) | no |  |  |
| FechaVigenciaDesde | DATETIME | no |  |  |
| FechaVigenciaHasta | DATETIME | sí |  |  |
| FuenteNormativa | TEXT(255) | no |  |  |
| EstaActivo | YESNO | no |  |  |

Índices:
- PK_ModelosBalance (clave primaria): IdModeloBalance
- UX_ModelosBalance_Codigo (único): Codigo

## NodosBalance

- Dueño funcional: `contabilidad/balances`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdNodoBalance | COUNTER | no |  |  |
| IdModeloBalance | LONG | no |  |  |
| IdNodoPadre | LONG | sí |  | Nodo superior; nulo únicamente para las raíces. |
| Codigo | TEXT(60) | no |  |  |
| Nombre | TEXT(255) | no |  |  |
| TipoNodo | BYTE | no |  |  |
| Orden | LONG | no |  | Orden oficial de presentación dentro del modelo. |
| Nivel | BYTE | no |  |  |
| Multiplicador | SHORT | no |  |  |
| MostrarSiEsCero | YESNO | no |  |  |
| EstaActivo | YESNO | no |  |  |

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

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPeriodoIVA | COUNTER | no |  |  |
| IdSociedadEjercicio | LONG | no |  |  |
| Numero | BYTE | no |  |  |
| FechaInicio | DATETIME | no |  |  |
| FechaFin | DATETIME | no |  |  |
| Estado | TEXT(20) | no |  |  |

Índices:
- FK_PeriodosIVA_Ejercicio: IdSociedadEjercicio
- PK_PeriodosIVA (clave primaria): IdPeriodoIVA
- UX_PeriodosIVA_EjercicioNumero (único): IdSociedadEjercicio, Numero

Relaciones:
- FK_PeriodosIVA_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## PlanesContables

- Dueño funcional: `contabilidad/cuenta-contable`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlanContable | COUNTER | no |  |  |
| Codigo | TEXT(30) | no |  |  |
| Nombre | TEXT(150) | no |  |  |
| VersionPlan | TEXT(30) | sí |  |  |
| EstaActivo | YESNO | no |  |  |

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

Índices:
- FK_PlantillasAsiento_Sociedad: IdSociedad
- IX_PlantillasAsiento_Nombre: Nombre
- PK_PlantillasAsiento (clave primaria): IdPlantillaAsiento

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

## PresentacionesTributarias

- Dueño funcional: `contabilidad/modelos-tributarios`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPresentacionTributaria | COUNTER | no |  |  |
| IdSociedadEjercicio | LONG | no |  |  |
| TipoPresentacion | TEXT(20) | no |  | Modelo u obligación que puede condicionar modificaciones contables. |
| Periodicidad | BYTE | no |  |  |
| FechaDesde | DATETIME | no |  | Primer día contable protegido por la presentación. |
| FechaHasta | DATETIME | no |  | Último día contable protegido por la presentación. |
| EstadoPresentacion | BYTE | no |  |  |
| NumeroJustificante | TEXT(100) | sí |  |  |
| FechaHoraPresentacion | DATETIME | sí |  |  |
| Operador | TEXT(100) | sí |  |  |
| IdPresentacionRectificada | LONG | sí |  |  |
| Observaciones | LONGTEXT | sí |  |  |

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

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCambioApunte | COUNTER | no |  |  |
| IdLote | TEXT(36) | no |  |  |
| FechaHora | DATETIME | no |  |  |
| Operador | TEXT(100) | no |  |  |
| Motivo | LONGTEXT | no |  |  |
| IdAsiento | LONG | no |  |  |
| IdApunte | LONG | sí |  |  |
| Orden | SHORT | sí |  |  |
| Operacion | TEXT(15) | no |  |  |
| Campo | TEXT(64) | no |  |  |
| ValorAntiguo | LONGTEXT | sí |  |  |
| ValorNuevo | LONGTEXT | sí |  |  |

Índices:
- IX_RegistroCambiosApuntes_Asiento: IdAsiento
- IX_RegistroCambiosApuntes_Lote: IdLote
- PK_RegistroCambiosApuntes (clave primaria): IdCambioApunte

## ReglasCuentasBalance

- Dueño funcional: `contabilidad/balances`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdReglaCuentaBalance | COUNTER | no |  |  |
| IdNodoBalance | LONG | no |  |  |
| TipoCoincidencia | BYTE | no |  |  |
| CuentaDesde | TEXT(20) | sí |  |  |
| CuentaHasta | TEXT(20) | sí |  |  |
| PrefijoCuenta | TEXT(20) | sí |  | Prefijo que clasifica automáticamente nuevas subcuentas. |
| EsInclusion | YESNO | no |  |  |
| Multiplicador | SHORT | no |  | Signo aplicado al saldo Debe menos Haber. |
| Prioridad | SHORT | no |  | Gana la regla aplicable con mayor prioridad y prefijo más específico. |
| Descripcion | TEXT(255) | sí |  |  |

Índices:
- FK_ReglasBalance_Nodo: IdNodoBalance
- IX_ReglasBalance_Nodo: IdNodoBalance
- IX_ReglasBalance_Prefijo: PrefijoCuenta, Prioridad
- PK_ReglasCuentasBalance (clave primaria): IdReglaCuentaBalance

Relaciones:
- FK_ReglasBalance_Nodo: (IdNodoBalance) → NodosBalance (IdNodoBalance); borrado NO ACTION, actualización NO ACTION

## RelacionesAsientos

- Dueño funcional: `contabilidad/asientos`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRelacionAsiento | COUNTER | no |  |  |
| IdAsientoOrigen | LONG | no |  |  |
| IdAsientoDestino | LONG | no |  |  |
| TipoRelacion | TEXT(30) | no |  |  |
| Motivo | LONGTEXT | sí |  |  |

Índices:
- FK_RelAsiento_Destino: IdAsientoDestino
- FK_RelAsiento_Origen: IdAsientoOrigen
- PK_RelacionesAsientos (clave primaria): IdRelacionAsiento

Relaciones:
- FK_RelAsiento_Destino: (IdAsientoDestino) → Asientos (IdAsiento); borrado NO ACTION, actualización NO ACTION
- FK_RelAsiento_Origen: (IdAsientoOrigen) → Asientos (IdAsiento); borrado NO ACTION, actualización NO ACTION

## RelacionesCalculoBalance

- Dueño funcional: `contabilidad/balances`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRelacionCalculoBalance | COUNTER | no |  |  |
| IdNodoResultado | LONG | no |  |  |
| IdNodoComponente | LONG | no |  |  |
| Multiplicador | SHORT | no |  |  |
| Orden | SHORT | no |  |  |

Índices:
- FK_RelacionesBalance_Componente: IdNodoComponente
- FK_RelacionesBalance_Resultado: IdNodoResultado
- PK_RelacionesCalculoBalance (clave primaria): IdRelacionCalculoBalance
- UX_RelacionesBalance (único): IdNodoResultado, IdNodoComponente

Relaciones:
- FK_RelacionesBalance_Componente: (IdNodoComponente) → NodosBalance (IdNodoBalance); borrado NO ACTION, actualización NO ACTION
- FK_RelacionesBalance_Resultado: (IdNodoResultado) → NodosBalance (IdNodoBalance); borrado NO ACTION, actualización NO ACTION

## RevisionesAsientos

- Dueño funcional: `contabilidad/asientos`

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRevisionAsiento | COUNTER | no |  |  |
| IdAsiento | LONG | no |  |  |
| NumeroRevision | LONG | no |  |  |
| TipoOperacion | BYTE | no |  |  |
| Motivo | LONGTEXT | no |  |  |
| Operador | TEXT(100) | no |  |  |
| FechaHora | DATETIME | no |  |  |
| IdLoteProceso | LONG | sí |  |  |
| AdvertenciasAceptadas | LONGTEXT | sí |  |  |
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

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdTipoCuentaContable | COUNTER | no |  |  |
| Codigo | TEXT(30) | no |  |  |
| Nombre | TEXT(100) | no |  |  |
| Prefijo | TEXT(20) | sí |  |  |
| LongitudPredeterminada | BYTE | sí |  |  |
| Naturaleza | BYTE | no |  |  |
| EsImputable | YESNO | no |  |  |
| EstaActivo | YESNO | no |  |  |

Índices:
- PK_TiposCuentaContable (clave primaria): IdTipoCuentaContable
- UX_TiposCuentaContable_Codigo (único): Codigo

