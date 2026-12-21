---
title: Conexión de anclaje en red
depends_on: [architecture, datos/persistencia]
status: draft
threads:
  - 2026-12-21 11:05 · Decidir cómo trabajar en dos puestos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVKzn6m9867pvaG4A7ak2bQ
---
## Summary
Pendiente y condicionado a una medición. `BaseDatosAccess` abre y cierra la conexión en cada operación (sin grupo de conexiones, para soltar el fichero); por red eso puede hacer lenta sobre todo Líneas N43. Antes de programar se mide en el segundo puesto. Si hace falta, el programa mantiene abierta una conexión de anclaje mientras está en marcha (las demás siguen abriendo y cerrando, pero la BD ya está abierta en el proceso) y la suelta antes de lo que necesita la BD en exclusiva (actualizar el esquema, refresco de pruebas, cambio de BD). Impacto bajo: una clase de la capa común; por ser código compartido, la batería completa queda pendiente.
**Aceptación:** medición antes y después de abrir Líneas N43, el Mayor y Facturas pendientes desde el banco en el segundo puesto; «Actualizar ahora» y el refresco de pruebas siguen obteniendo la BD en exclusiva.

## Decisions
- 2026-12-21 11:05 · Creado como borrador en el hilo «Decidir cómo trabajar en dos puestos» (architecture 2026-12-21 11:05). Valoración pedida por el propietario (2026-12-21 10:54): impacto bajo; se programa solo si la medición por red lo pide.

## Requirements
- 2026-12-21 10:54 · Falta valorar el impacto del cuarto punto
- 2026-12-21 11:05 · draft: Medir por red la apertura de Líneas N43, Mayor y Facturas pendientes desde el banco en el segundo puesto y, si es lenta, mantener abierta una conexión de anclaje a la BD mientras el programa está en marcha, soltándola antes de las operaciones que necesitan la BD en exclusiva.
