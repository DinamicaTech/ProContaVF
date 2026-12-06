---
title: Tipo de operación automático
status: draft
depends_on: [compras/factura-compra, compras/pantallas, terceros/roles, contabilidad/modelos-tributarios, informes/informe-gestoria]
threads:
  - 2026-12-06 10:05 · Mejorar la usabilidad de facturas de compra | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHsjpJmvxktctD3g3xf6cp5
---
## Summary
Pendiente de revisar a fondo: poner sola la operación de una factura de compra según el NIF del proveedor y su VIES, y separar las operaciones que hoy se confunden. Propuesta del hilo de compras (2026-12-06), sin decidir:
- NIF español: nacional (Canarias, Ceuta y Melilla tienen NIF español y son importación: a mano). NIF de otro país de la UE en VIES: intracomunitaria, bienes y servicios. De fuera de la UE con producto Bienes: importación de bienes. De fuera de la UE con producto Servicios: no es importación sino inversión del sujeto pasivo (472/477, casillas 12 y 13 del 303).
- Lista de operaciones: Nacional, Intracomunitaria, Importación de bienes, Servicios de fuera de la UE y Con IVA de otro país (proveedor de la UE sin VIES que cobra el IVA de su país: todo al gasto, sin línea en el libro de IVA ni en el 303; ese IVA se puede pedir con el modelo 360). Son valores nuevos de la operación: hay que revisar el 303, los libros de IVA, el 347/349, el informe de la gestoría, los filtros y el aviso V1.
- La operación solo se pone sola si el operador no la ha cambiado a mano.
**Aceptación:** al elegir un proveedor, la operación se propone según su NIF y su VIES y el producto; las operaciones nuevas salen bien en el libro de IVA, el 303 y el informe de la gestoría.

## Decisions
- 2026-12-06 11:15 · Creado como borrador desde el hilo «Mejorar la usabilidad de facturas de compra», con el OK del propietario.

## Requirements
- 2026-12-06 10:05 · Si un proveedor es intracomunitario, el tipo de operación (nacional/intracomunitaria/importación) debería asignarse automáticamente (imagino que si no tiene VIES, debería marcarse como importación?)
- 2026-12-06 10:28 · En el caso de NIF de la UE sin VIES, el proveedor cobrará con IVA, pero no es deducible por lo que se contabilizaría el importe total con un 0% de IVA como si fuese una importación. ¿Es correcto?. En la importación de servicios, resulta confuso que ponga 'Nacional'. ¿Separamos el tipo en Importación bienes/Importación servicios ?
- 2026-12-06 11:15 · El punto 6 lo abrimos en un draft, que tiene miga y hay que revisarlo bien.
- 2026-12-06 11:15 · draft: Operación automática de la factura de compra por NIF, VIES y producto, y separar Importación de bienes, Servicios de fuera de la UE y Con IVA de otro país, revisando 303, libros de IVA, 347/349, informe de la gestoría, filtros y aviso V1.
