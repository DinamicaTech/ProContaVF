---
title: Lecturas de las pantallas por red
depends_on: [architecture, datos/persistencia, datos/persistencia/conexion-persistente]
status: draft
---
## Summary
Pendiente. Por red las lecturas tardan el doble que en local (medición de datos/persistencia/conexion-persistente, 2026-12-21), así que lo que hace lentas las pantallas del segundo puesto es lo que leen, no las aperturas. Este borrador recorta las lecturas grandes o repetidas al abrir Líneas N43, el Mayor y Facturas pendientes desde el banco; acelera también el puesto principal.
**Aceptación:** tiempo de apertura de las tres pantallas medido en el segundo puesto antes y después, con los mismos datos que muestran hoy.

## Decisions
- 2026-12-21 12:02 · Creado como borrador en el hilo «Acelerar ProConta por red en el segundo puesto» (datos/persistencia/conexion-persistente 2026-12-21 12:02), con el OK del propietario.

## Requirements
- 2026-12-21 12:02 · Descartar y guardar borrador
- 2026-12-21 12:02 · draft: Cronometrar en el segundo puesto la apertura de Líneas N43, el Mayor y Facturas pendientes desde el banco y, si va lenta, recortar sus lecturas grandes o repetidas: Ejercicios leído dos veces y la segunda conexión de ConceptosN43 en Líneas N43; la relectura de los documentos de origen de toda la BD (DocumentosOrigenAsiento.TodosAsync) tras cada carga del Mayor; las tablas enteras de FacturasCompra, Proveedores y los apuntes de las 40/41 de tres ejercicios en Facturas pendientes desde el banco.
