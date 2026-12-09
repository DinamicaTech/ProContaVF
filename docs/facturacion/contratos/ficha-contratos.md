---
title: Ficha de contratos
status: draft
depends_on: [facturacion/contratos, facturacion/programadas, activos]
---
## Summary
Pantalla de contratos de alquiler con su fecha de firma, inmueble y factura programada enlazada; la fecha de revisión IPC/IRAV de la programada sale de la firma más un año. Pendiente.

## Decisions
- 2026-12-04 19:12 · Creado como borrador desde facturacion/contratos (hilo «Revisar IPC/IRAV de contratos y programadas»): la revisión IPC/IRAV se hizo antes en la programada para no depender de los contratos.

## Requirements
- 2026-12-04 17:56 · Cada contrato tiene su propia fecha de revisión (es un año desde la firma del contrato)
- 2026-12-04 19:12 · draft: Pantalla de contratos con fecha de firma, inmueble y programada enlazada; la fecha de revisión de la programada sale de la firma más un año.
- 2026-12-08 16:34 · Derived from facturacion/contratos: la ficha guarda lo que necesita la generación de contratos: tipo de contrato, uno o varios arrendatarios con quién firma por cada uno, fechas de firma, inicio y vencimiento, renta, fianza y garantía adicional, forma de pago, gastos a cargo de cada parte, índice de revisión, actividad del local y las cláusulas marcadas y propias; y pide a activos (superficie útil y construida, cédula de habitabilidad, certificado energético) y a la sociedad (quién firma por ella) los datos que hoy faltan.
- 2026-12-08 16:34 · 8. Los incorporaré manualmente
- 2026-12-09 18:56 · Derived from facturacion/contratos: la ficha guarda los avalistas del contrato (ninguno, uno o varios terceros).
