---
title: Recepción de documentos por WhatsApp
depends_on: [integraciones/whatsapp]
status: draft
threads:
  - 2026-12-27 09:20 · Desarrollar la integración con WhatsApp | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GJXpa4WaUhKrEnujzqPQJ6G
---
## Summary
Pendiente: recibir por WhatsApp facturas y otros documentos y llevarlos al programa como los que llegan por correo (correo/recepcion). Aparcado por poco prioritario; el intermediario de AWS de la entrega 1 ya guarda los ficheros recibidos en el bucket.
**Aceptación:** un documento enviado desde un número autorizado aparece en Compras si es una factura o en «Por clasificar» si no, con el ejercicio deducido de la fecha (decisión de integraciones/whatsapp 2026-11-24 10:16), y el remitente recibe la respuesta por WhatsApp.

## Decisions
- 2026-12-27 09:20 · Creado como borrador desde integraciones/whatsapp: el propietario aparca la recepción de documentos (2026-12-27 09:04) y aprueba el desglose (09:13).

## Requirements
- 2026-12-27 09:04 · De momento dejamos aparcada la recepción de documentos (entrega 2), es poco prioritaria.
- 2026-12-27 09:13 · draft: Recibir por WhatsApp facturas y documentos como por correo (números autorizados, facturas a Compras, el resto a «Por clasificar»)
