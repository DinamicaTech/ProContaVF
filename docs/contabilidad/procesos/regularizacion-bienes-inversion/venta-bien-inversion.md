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

## Requirements
- 2026-11-30 10:55 · Ok al borrador de venta de un activo.
- 2026-11-30 10:56 · draft: Regularizar de una vez el IVA de un bien de inversión del libro que se vende o se da de baja dentro de su periodo (art. 110 LIVA), por los años que le quedan, con el 100 % si la venta está sujeta y no exenta o el 0 % si está exenta, en el 303 del trimestre de la venta, desde la baja o venta de activos; y permitir un año de inicio de uso distinto del de compra.
