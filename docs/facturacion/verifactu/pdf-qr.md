---
title: PDF con QR de VeriFactu
status: draft
depends_on: [facturacion/verifactu]
---
## Summary
Pendiente: QR tributario en el PDF tras la aceptación, marca de pruebas y envío por correo de las facturas aceptadas.

## Decisions
- 2026-11-30 10:26 · Creado como borrador al aprobar el propietario el plan de VeriFactu en cuatro entregas (facturacion/verifactu 2026-11-30 10:26).

## Requirements
- 2026-11-30 10:26 · draft: Con VeriFactu activado, poner en el PDF de la factura aceptada el QR con su URL de validación de la AEAT y la leyenda VERI*FACTU, la marca «PRUEBAS, sin validez fiscal» en las de empresas en el entorno de pruebas, y que el correo y la regeneración del PDF no cambien número, huella ni QR. Hecho cuando pasan los casos 1 (PDF), 16 y 17 de «Lo que necesita el corte» del nodo facturacion/verifactu.
