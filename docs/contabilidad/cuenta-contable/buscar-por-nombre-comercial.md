---
title: Buscar subcuentas por nombre comercial
status: draft
depends_on: [contabilidad/cuenta-contable, terceros/tercero, terceros/roles]
threads:
  - 2026-12-06 10:05 · Mejorar la usabilidad de facturas de compra | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHsjpJmvxktctD3g3xf6cp5
---
## Summary
Pendiente de debatir: poder encontrar la subcuenta de un tercero por su nombre comercial cuando la razón social no se parece (p. ej. Poolaria). Opciones: (1) el buscador de cuentas busca también por el nombre comercial del tercero de la subcuenta, sin cambiar los nombres (la propuesta del hilo de compras, que el propietario no ve clara porque liga la búsqueda con la ficha del proveedor); (2) incorporar el nombre comercial a la descripción de la subcuenta, «Razón social (Nombre comercial)», que es la idea del propietario: hay que valorar que ese texto sale en apuntes, mayores y libros y qué pasa cuando cambia el nombre comercial.
**Aceptación:** escribir el nombre comercial de un tercero en el buscador de subcuentas encuentra su subcuenta.

## Decisions
- 2026-12-06 10:30 · Creado como borrador desde el hilo «Mejorar la usabilidad de facturas de compra», con el OK del propietario (punto 14: «Igualmente, lo acabamos de debatir en un borrador aparte»).

## Requirements
- 2026-12-06 10:10 · Poder buscar subcuentas por el nombre comercial. Por ejemplo, Poolaria tiene una razón social que no tiene nada que ver, por lo que resulta complicado encontrarla. Lo más sencillo sería incorporar el nombre comercial a la descripción de la subcuenta o que el nombre de la subcuenta contenga: [Razon Social] & ([Nombre comercial])
- 2026-12-06 10:30 · No me convence ligar la búsqueda de subcuentas con la ficha del proveedor. Y la opción de añadir el nombre comercial a la descripción ? Igualmente, lo acabamos de debatir en un borrador aparte
- 2026-12-06 10:30 · draft: Debatir y hacer la búsqueda de subcuentas por nombre comercial del tercero (en el buscador o en la descripción de la subcuenta, «Razón social (Nombre comercial)»).
