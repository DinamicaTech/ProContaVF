---
title: Venta de un bien de inversión en su periodo
status: draft
depends_on: [contabilidad/procesos/regularizacion-bienes-inversion, activos]
---
## Summary
Regularización única del IVA de un bien de inversión que se vende o se da de baja dentro de su periodo de regularización (art. 110 LIVA): por los años que le quedan, con un 100 % si la venta está sujeta y no exenta o un 0 % si está exenta, en el 303 del trimestre de la venta. Va con la baja o venta de activos (activos). También queda aquí el año de inicio de uso distinto del de compra, que el libro de bienes de inversión aún no admite.
**Aceptación:** al vender dentro del periodo un bien del libro, el programa calcula la regularización única de los años que le quedan, la lleva al 303 del trimestre de la venta y al libro, y el bien deja de regularizarse en los años siguientes.

## Decisions
- 2026-11-30 10:56 · Creado como borrador hijo de contabilidad/procesos/regularizacion-bienes-inversion, con el OK del propietario (2026-11-30 10:55). La columna BienesInversion.FechaTransmision ya existe (esquema 91) y el menú contextual del libro tiene «Registrar la venta…» desactivado.

- 2026-12-02 20:30 · Enganche con la baja de activos (activos 2026-12-02 20:30), acordado con el hilo de este nodo el 2026-11-30: al grabar la baja de un activo con bienes del libro en periodo, la baja ya ha puesto FechaTransmision a los que salen sin venta; si hay venta, los deja sin ella y llama a `ContextoActivos.RegistrarVentaBienInversion` con `TransmisionBienInversion` (IdActivo, fecha, VentaSujeta o VentaExenta e IdFactura opcional), que este nodo conecta a «Registrar la venta…». «Deshacer la baja» quita la FechaTransmision igual a la fecha de baja; la regularización grabada la deshace este nodo.

## Requirements
- 2026-11-30 10:55 · Ok al borrador de venta de un activo.
- 2026-11-30 10:56 · draft: Regularizar de una vez el IVA de un bien de inversión del libro que se vende o se da de baja dentro de su periodo (art. 110 LIVA), por los años que le quedan, con el 100 % si la venta está sujeta y no exenta o el 0 % si está exenta, en el 303 del trimestre de la venta, desde la baja o venta de activos; y permitir un año de inicio de uso distinto del de compra.
- 2026-12-02 20:30 · Derived from activos: abrir «Registrar la venta…» desde la baja de un activo con los datos de `TransmisionBienInversion` y deshacer su regularización cuando se deshace la baja.
