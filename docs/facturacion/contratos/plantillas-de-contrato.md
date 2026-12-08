---
title: Plantillas de contrato
status: draft
depends_on: [facturacion/contratos, plataforma/mantenimiento, datos/esquema]
---
## Summary
Tipos de contrato (de entrada, alquiler de vivienda y alquiler de local), cada uno con su plantilla de alta, su plantilla de baja y sus valores por defecto, y la biblioteca común de cláusulas con campos (fijas, opcionales, automáticas), mantenidos en Parámetros y tablas con vista previa. Incluye la reescritura de los textos de los contratos del propietario en un solo documento con cláusulas numeradas, que él revisa antes de cargarla; solo en castellano. Pendiente.

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde facturacion/contratos (hilo «Plantear la generación de contratos»); el planteamiento común está en su decisión del 2026-12-08 16:34.

## Requirements
- 2026-12-08 14:06 · Un contrato puede ser de diversos tipo (alquiler vivienda, alquiler local, ...), cada uno con su propia plantilla y además, tienen su propio contrato de baja.
- 2026-12-08 14:06 · Algunas cláusulas pueden ser opcionales y hay que poder añadir cláusulas personalizadas.
- 2026-12-08 16:34 · 2. Parámetros
- 2026-12-08 16:34 · 3. Vivienda y local
- 2026-12-08 16:34 · 5. Reescritura
- 2026-12-08 16:34 · 6. Castellano
- 2026-12-08 16:40 · draft: Mantenimiento en Parámetros y tablas de los tipos de contrato, la biblioteca de cláusulas y las plantillas de alta y de baja, con los textos reescritos de vivienda y local revisados por el propietario. Hecho cuando una plantilla cambiada en pantalla se ve en la vista previa y en el siguiente contrato generado, sin alterar los ya generados.
