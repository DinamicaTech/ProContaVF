<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · datos

## LogMigracionesEsquema

- Dueño funcional: `datos/esquema`
- Registro de cada intento de aplicar una migración del esquema, termine bien o no. Sirve para saber qué falló y qué copia restaurar.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdEjecucion | COUNTER | no |  | Identificador autonumérico del intento. |
| IdMigracion | TEXT(100) | no |  | Migración que se intentó aplicar (el Id del catálogo, p. ej. 20261124_1800_RELACIONES_PENDIENTES). |
| FechaHoraInicio | DATETIME | no |  | Fecha y hora local en que empezó el intento. |
| FechaHoraFin | DATETIME | sí |  | Fecha y hora local en que terminó el intento; vacía si se cortó. |
| Estado | TEXT(20) | no |  | Estado del intento: INICIADA, COMPLETADA o ERROR. |
| PasoActual | TEXT(255) | sí |  | Último paso de la migración que se estaba aplicando (el que falló, si acabó en ERROR). |
| DescripcionError | LONGTEXT | sí |  | Resumen del error que impidió completar la migración. |
| DetalleTecnico | LONGTEXT | sí |  | Detalle técnico del error para diagnosticar y recuperar. |
| VersionAplicacion | TEXT(100) | sí |  | Versión del programa que hizo el intento. |
| Equipo | TEXT(100) | sí |  | Nombre del equipo desde el que se hizo el intento. |
| Operador | TEXT(100) | sí |  | Operador o usuario de Windows que lanzó la actualización. |
| CopiaSeguridad | TEXT(255) | sí |  | Ruta de la copia hecha antes de actualizar, la que hay que restaurar si el intento falla. |

Índices:
- IX_LogMigracionesEsquema_Migracion: IdMigracion
- PK_LogMigracionesEsquema (clave primaria): IdEjecucion

## VersionesEsquema

- Dueño funcional: `datos/esquema`
- Migraciones del esquema aplicadas a esta BD, una fila por migración terminada. Su número de filas propias da la versión del esquema.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdMigracion | TEXT(100) | no |  | Identificador inmutable de la migración aplicada (fecha, hora y nombre). |
| OrdenMigracion | LONG | no |  | Posición de la migración en el catálogo; la mayor es la versión del esquema de la BD. |
| Descripcion | TEXT(255) | no |  | Para qué sirve la migración, en palabras (informativo). |
| FechaHoraAplicacion | DATETIME | no |  | Fecha y hora local en que terminó de aplicarse. |
| VersionAplicacion | TEXT(100) | sí |  | Versión del programa que la aplicó. |
| HashMigracion | TEXT(64) | sí |  | SHA-256 de la definición de la migración; si el programa trae otra con el mismo Id y otro hash, la BD no es compatible. |
| DuracionMilisegundos | LONG | sí |  | Tiempo que tardó en aplicarse, en milisegundos. |
| CopiaSeguridad | TEXT(255) | sí |  | Ruta de la copia de la BD hecha justo antes de aplicarla. |

Índices:
- PK_VersionesEsquema (clave primaria): IdMigracion
- UX_VersionesEsquema_Orden (único): OrdenMigracion

