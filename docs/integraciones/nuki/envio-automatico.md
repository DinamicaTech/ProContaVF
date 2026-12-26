---
title: Envío automático del código de acceso
depends_on: [integraciones/nuki, plataforma/automatizaciones]
status: draft
---
## Summary
Pendiente: una acción de Automatizaciones que, unos días antes de la entrada, crea en Nuki el código de acceso de las reservas que aún no lo tienen y lo envía al huésped por el chat de Avaibook, una sola vez por reserva, empezando en «preparar y avisar».
**Aceptación:** con la acción activada, las reservas cuya entrada cae dentro del plazo configurado reciben su código y el mensaje una sola vez; en «preparar y avisar» no se envía nada hasta que el operador lo confirma; un fallo de Nuki o de Avaibook queda en el historial y en el correo de aviso.

## Decisions
- 2026-12-26 14:00 · Creado como borrador desde el hilo «Integrar Nuki para los códigos de acceso» con el OK del propietario (14:00) a dejar el envío automático aparte de la integración manual (integraciones/nuki).

## Requirements
- 2026-12-26 14:00 · draft: añadir a Automatizaciones una acción que, unos días antes de la entrada, cree en Nuki el código de acceso de cada reserva que no lo tenga y lo envíe al huésped por el chat de Avaibook, una sola vez por reserva.
