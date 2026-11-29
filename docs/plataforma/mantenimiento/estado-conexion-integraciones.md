---
title: Estado de la conexión en Integraciones
status: draft
depends_on: [plataforma/mantenimiento, plataforma/mantenimiento/conexion-aws, activos/activos-financieros]
threads:
  - 2026-11-29 14:20 · Rediseñar el motor de Parámetros y tablas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GW6rZZCLSEJG8uehZK32qcn
---
## Summary
Borrador: las entradas de Integraciones «AWS» y «Cotizaciones · EODHD» siguen el patrón de la ficha de Avaibook de la maqueta de Parámetros y tablas (`sources/maquetas/ParametrosYTablas/`): arriba, el estado de la conexión (si hay claves guardadas y el resultado de la última prueba) y el botón «Probar la conexión»; debajo, el formulario alineado con las claves.
**Aceptación:** en AWS y en EODHD se ve arriba el estado de la conexión y «Probar la conexión» lo actualiza; las claves guardadas siguen funcionando sin volver a escribirlas.

## Decisions
- 2026-11-29 14:20 · Creado como borrador desde el hilo «Rediseñar el motor de Parámetros y tablas», con el OK del propietario (respuesta 2 de las 14:20): Avaibook se hace en el rediseño del motor porque la maqueta lo dibuja entero; AWS y EODHD quedan aquí.

## Requirements
- 2026-11-29 14:20 · Ok, mientras crees los borradores.
- 2026-11-29 14:20 · draft: Mostrar en Integraciones › AWS y en Integraciones › Cotizaciones · EODHD el estado de la conexión arriba con «Probar la conexión», como la ficha de Avaibook de la maqueta de Parámetros y tablas.
