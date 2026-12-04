<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · implantacion

## ConfiguracionContaSol

- Dueño funcional: `implantacion/importador-contasol`
- Dónde está ContaSol para la pantalla «Importar ContaSol»: una sola fila, común a todos los operadores.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConfiguracionContaSol | LONG | no |  | Siempre 1: la tabla tiene una sola fila. |
| RutaEjecutable | TEXT(255) | sí |  | Ruta completa de contasol.exe. De ella salen Datos\Datos generales\General.accdb (empresas, F_EMP) y Datos\CS (una BD por empresa y ejercicio). |

Índices:
- PK_ConfiguracionContaSol (clave primaria): IdConfiguracionContaSol

## FasesImportacionContaSol

- Dueño funcional: `implantacion/importador-contasol`
- Fases de cada importación de ContaSol (cuentas, centros, terceros, asientos, iva, conciliación) con su resultado y recuentos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdFaseImportacionContaSol | COUNTER | no |  | Identificador autonumérico de la fase. |
| IdImportacionContaSol | LONG | no |  | Importación a la que pertenece la fase. |
| CodigoFase | TEXT(50) | no |  | Qué importa la fase: cuentas, centros, terceros, asientos, iva o conciliacion. |
| Estado | TEXT(30) | no |  | Estado de la fase: INICIADA, COMPLETADA o ERROR. |
| FechaHoraInicio | DATETIME | no |  | Fecha y hora en que empezó la fase. |
| FechaHoraFin | DATETIME | sí |  | Fecha y hora en que terminó la fase. |
| FilasLeidas | LONG | no |  | Filas leídas de ContaSol en esta fase. |
| FilasCreadas | LONG | no |  | Filas creadas en ProContaVF en esta fase. |
| FilasOmitidas | LONG | no |  | Filas leídas que no se crearon (ya existían o no aplicaban); el motivo va en las incidencias. |

Índices:
- FK_Fases_Importacion: IdImportacionContaSol
- PK_FasesImportacionContaSol (clave primaria): IdFaseImportacionContaSol
- UX_FasesContaSol_Codigo (único): IdImportacionContaSol, CodigoFase

Relaciones:
- FK_Fases_Importacion: (IdImportacionContaSol) → ImportacionesContaSol (IdImportacionContaSol); borrado NO ACTION, actualización NO ACTION

## ImportacionesContaSol

- Dueño funcional: `implantacion/importador-contasol`
- Cada importación de un ejercicio de ContaSol: origen, quién y cuándo la hizo y cómo acabó.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdImportacionContaSol | COUNTER | no |  | Identificador autonumérico de la importación. |
| IdSociedad | TEXT(3) | no |  | Empresa en la que se importó. |
| IdSociedadEjercicio | LONG | no |  | Ejercicio importado; tiene que ser de la misma empresa. |
| RutaOrigen | TEXT(255) | no |  | Carpeta o fichero de ContaSol del que se leyó. |
| HuellaOrigen | TEXT(64) | no |  | Huella SHA-256 del origen, para saber qué datos exactos se importaron. |
| VersionImportador | TEXT(30) | no |  | Versión del importador que hizo la importación. |
| FechaHoraInicio | DATETIME | no |  | Fecha y hora en que empezó la importación. |
| FechaHoraFin | DATETIME | sí |  | Fecha y hora en que terminó. |
| Operador | TEXT(100) | sí |  | Operador o usuario que lanzó la importación. |
| Estado | TEXT(30) | no |  | Estado de la importación: INICIADA, COMPLETADA o ERROR. |
| Resumen | LONGTEXT | sí |  | Resumen de lo importado y de las incidencias. |

Índices:
- FK_Importaciones_Ejercicio: IdSociedadEjercicio
- FK_Importaciones_Sociedad: IdSociedad
- PK_ImportacionesContaSol (clave primaria): IdImportacionContaSol

Relaciones:
- FK_Importaciones_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION
- FK_Importaciones_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## IncidenciasImportacionContaSol

- Dueño funcional: `implantacion/importador-contasol`
- Avisos de la importación de ContaSol: datos que no se pudieron traer tal cual, con el valor original y su explicación.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIncidenciaImportacionContaSol | COUNTER | no |  | Identificador autonumérico de la incidencia. |
| IdImportacionContaSol | LONG | no |  | Importación en la que surgió. |
| Fase | TEXT(50) | sí |  | Fase en la que surgió (cuentas, terceros, asientos…). |
| TablaOrigen | TEXT(100) | sí |  | Tabla de ContaSol de la que viene el dato. |
| ClaveOrigen | TEXT(150) | sí |  | Clave del registro en ContaSol. |
| CampoOrigen | TEXT(100) | sí |  | Campo de ContaSol afectado. |
| Codigo | TEXT(50) | no |  | Código del tipo de incidencia. |
| Severidad | TEXT(20) | no |  | Gravedad: INFORMATIVA, ADVERTENCIA o ERROR. |
| Explicacion | LONGTEXT | no |  | Qué pasó y qué se hizo con el dato. |
| ValorOriginal | LONGTEXT | sí |  | Valor tal como estaba en ContaSol. |
| Estado | TEXT(20) | no |  | PENDIENTE de revisar o REVISADA. |

Índices:
- FK_Incidencias_Importacion: IdImportacionContaSol
- PK_IncidenciasContaSol (clave primaria): IdIncidenciaImportacionContaSol

Relaciones:
- FK_Incidencias_Importacion: (IdImportacionContaSol) → ImportacionesContaSol (IdImportacionContaSol); borrado NO ACTION, actualización NO ACTION

## IncidenciasMigracionERP

- Dueño funcional: `implantacion/migracion-erp`
- Avisos de la migración desde el ERP: datos que no se pudieron traer tal cual, con el valor original y su explicación.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIncidenciaMigracionERP | COUNTER | no |  | Identificador autonumérico de la incidencia. |
| IdMigracionERP | LONG | no |  | Migración en la que surgió. |
| Fase | TEXT(50) | sí |  | Fase en la que surgió (terceros, facturas, compras, N43…). |
| TablaOrigen | TEXT(100) | sí |  | Tabla del ERP de la que viene el dato. |
| ClaveOrigen | TEXT(150) | sí |  | Clave del registro en el ERP. |
| CampoOrigen | TEXT(100) | sí |  | Campo del ERP afectado. |
| Codigo | TEXT(50) | no |  | Código del tipo de incidencia. |
| Severidad | TEXT(15) | no |  | Gravedad: INFORMATIVA, ADVERTENCIA o ERROR. |
| Explicacion | LONGTEXT | no |  | Qué pasó y qué se hizo con el dato. |
| ValorOriginal | LONGTEXT | sí |  | Valor tal como estaba en el ERP. |
| Estado | TEXT(15) | no |  | PENDIENTE de revisar o REVISADA. |

Índices:
- FK_IncidenciasMigracionERP_Migracion: IdMigracionERP
- IX_IncidenciasMigracionERP_Migracion: IdMigracionERP, Codigo
- PK_IncidenciasMigracionERP (clave primaria): IdIncidenciaMigracionERP

Relaciones:
- FK_IncidenciasMigracionERP_Migracion: (IdMigracionERP) → MigracionesERP (IdMigracionERP); borrado NO ACTION, actualización NO ACTION

## MapasIdentidadContaSol

- Dueño funcional: `implantacion/importador-contasol`
- Equivalencia entre cada registro de ContaSol y el que se creó en ProContaVF; evita duplicar al repetir una importación.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdMapaIdentidadContaSol | COUNTER | no |  | Identificador autonumérico de la equivalencia. |
| IdImportacionContaSol | LONG | no |  | Importación que creó el registro. |
| TipoEntidad | TEXT(50) | no |  | Qué es el registro: CUENTA, CENTRO, CLIENTE, PROVEEDOR, ASIENTO, IVA_REPERCUTIDO o IVA_SOPORTADO. |
| ClaveOrigen | TEXT(150) | no |  | Clave del registro en ContaSol, única por tipo e importación. |
| IdDestino | LONG | no |  | Identificador del registro creado en ProContaVF. |

Índices:
- FK_Mapas_Importacion: IdImportacionContaSol
- PK_MapasIdentidadContaSol (clave primaria): IdMapaIdentidadContaSol
- UX_MapasContaSol_EntidadClave (único): IdImportacionContaSol, TipoEntidad, ClaveOrigen

Relaciones:
- FK_Mapas_Importacion: (IdImportacionContaSol) → ImportacionesContaSol (IdImportacionContaSol); borrado NO ACTION, actualización NO ACTION

## MapasIdentidadERP

- Dueño funcional: `implantacion/migracion-erp`
- Equivalencia entre cada registro del ERP y el que se creó en ProContaVF; evita duplicar al repetir la migración.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdMapaIdentidadERP | COUNTER | no |  | Identificador autonumérico de la equivalencia. |
| IdMigracionERP | LONG | no |  | Migración que creó el registro. |
| TipoEntidad | TEXT(30) | no |  | Qué es el registro: PERSONA, CLIENTE, FACTURA, COMPRA, ACTIVO, LINEA_N43, SERIE, CONCEPTO… |
| ClaveOrigen | TEXT(150) | no |  | Clave del registro en el ERP. |
| IdDestino | LONG | no |  | Identificador del registro creado en ProContaVF. |

Índices:
- FK_MapasIdentidadERP_Migracion: IdMigracionERP
- PK_MapasIdentidadERP (clave primaria): IdMapaIdentidadERP
- UX_MapasIdentidadERP_Clave (único): IdMigracionERP, TipoEntidad, ClaveOrigen

Relaciones:
- FK_MapasIdentidadERP_Migracion: (IdMigracionERP) → MigracionesERP (IdMigracionERP); borrado NO ACTION, actualización NO ACTION

## MigracionesERP

- Dueño funcional: `implantacion/migracion-erp`
- Cada migración de datos desde el ERP (ProcontaEstructura): origen, quién y cuándo la hizo y cómo acabó.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdMigracionERP | COUNTER | no |  | Identificador autonumérico de la migración. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que se migraron los datos. |
| RutaOrigen | TEXT(255) | no |  | BD del ERP de la que se leyó. |
| HuellaOrigen | TEXT(64) | no |  | Huella SHA-256 de la BD del ERP, para saber qué datos exactos se migraron. |
| RutaDirecciones | TEXT(255) | sí |  | Fichero CSV de direcciones que completó los domicilios de los terceros. |
| HuellaDirecciones | TEXT(64) | sí |  | Huella SHA-256 del fichero de direcciones. |
| VersionMigrador | TEXT(10) | no |  | Versión del migrador que hizo la migración. |
| FechaHoraInicio | DATETIME | no |  | Fecha y hora en que empezó la migración. |
| FechaHoraFin | DATETIME | sí |  | Fecha y hora en que terminó. |
| Operador | TEXT(100) | sí |  | Operador o usuario que lanzó la migración. |
| Estado | TEXT(20) | no |  | Estado de la migración: INICIADA, COMPLETADA o ERROR. |
| Resumen | LONGTEXT | sí |  | Resumen de lo migrado y de las incidencias. |

Índices:
- FK_MigracionesERP_Sociedad: IdSociedad
- PK_MigracionesERP (clave primaria): IdMigracionERP

Relaciones:
- FK_MigracionesERP_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

