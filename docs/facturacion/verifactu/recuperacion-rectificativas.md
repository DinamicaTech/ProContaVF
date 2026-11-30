---
title: Recuperación y rectificativas en VeriFactu
status: draft
depends_on: [facturacion/verifactu]
---
## Summary
Pendiente: volver a borrador una factura pendiente solo después de consultar a la AEAT, programadas en lote con VeriFactu y rectificativas con la factura original informada.

## Decisions
- 2026-11-30 10:26 · Creado como borrador al aprobar el propietario el plan de VeriFactu en cuatro entregas (facturacion/verifactu 2026-11-30 10:26).

## Requirements
- 2026-11-30 10:26 · draft: Con VeriFactu activado, permitir volver a borrador una factura pendiente de validar solo después de consultar sus registros en la AEAT (encontrada, sin respuesta, rechazada, no encontrada antes y después de 5 minutos), validar las programadas en lote sin que un rechazo detenga el lote, y enviar las rectificativas R1–R5 con la factura rectificada informada (y el importe rectificado en las de sustitución); borrar el borrador de una rectificativa devuelve la original a Validada. Hecho cuando pasan los casos 8, 12, 13 y 15 de «Lo que necesita el corte» del nodo facturacion/verifactu con la AEAT simulada.
