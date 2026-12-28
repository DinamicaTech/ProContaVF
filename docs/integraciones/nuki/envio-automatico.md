---
title: Envío automático del código de acceso
depends_on: [integraciones/nuki, plataforma/automatizaciones, integraciones/whatsapp]
status: draft
threads:
  - 2026-12-28 14:45 · Mejorar los mensajes a los huéspedes | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G1eoDGQGQKAbTa2TbE6Ru5d
---
## Summary
Pendiente: crear en Nuki el código de acceso de cada reserva que aún no lo tenga y enviarlo al huésped, una sola vez por reserva, sin que dependa de que el equipo del propietario esté encendido ni de nadie. Regla del propietario (2026-12-28): 24 horas antes de la hora de entrada, o al momento si la reserva llega más tarde (por ejemplo, 15 horas antes de la entrada, o minutos antes).
Camino propuesto, sin diseñar: que lo haga el intermediario de AWS, que ya mira Nuki cada 2 minutos con el programa cerrado (integraciones/whatsapp, entrega 6): mirar también las reservas nuevas de Avaibook, crear el código, enviarlo por el chat de Avaibook y por WhatsApp, y que ProContaVF lo recoja después para la reserva. Pide guardar en AWS el acceso a Avaibook. Sustituye al planteamiento inicial de una acción de Automatizaciones en el equipo.
**Aceptación:** con el programa cerrado y el equipo apagado, una reserva recibe su código y su mensaje una sola vez, 24 horas antes de la entrada o al momento si llega más tarde; ProContaVF enseña después el código y el envío en la reserva; un fallo de Nuki o de Avaibook queda registrado y avisa.

## Decisions
- 2026-12-26 14:00 · Creado como borrador desde el hilo «Integrar Nuki para los códigos de acceso» con el OK del propietario (14:00) a dejar el envío automático aparte de la integración manual (integraciones/nuki).
- 2026-12-28 14:45 · El envío automático no puede depender de Marta ni del equipo del propietario (propietario 14:22 y 14:29, desde facturacion/reservas/mensajes-a-huespedes): lo hará el intermediario de AWS, con la regla de 24 horas antes de la hora de entrada o al momento si la reserva llega más tarde. Sustituye en eso al planteamiento del 2026-12-26 14:00 (acción de Automatizaciones, «unos días antes»). Queda por diseñar: cómo ve AWS las reservas nuevas de Avaibook, dónde guarda su acceso, cómo recoge ProContaVF el código y qué pasa con los cambios de fechas y las anulaciones. Sin programar.

## Requirements
- 2026-12-26 14:00 · draft: añadir a Automatizaciones una acción que, unos días antes de la entrada, cree en Nuki el código de acceso de cada reserva que no lo tenga y lo envíe al huésped por el chat de Avaibook, una sola vez por reserva.
- 2026-12-28 14:22 · el código Nuki no debería depender de Marta, se supone que lo debemos enviar de forma automática.
- 2026-12-28 14:29 · Aunque faltaría ver qué reglas aplica AWS para enviar el código. Lo normal sería 24 horas antes de la hora de entrada o inmediato si la reserva es posterior a ese momento (por ejemplo, 15 horas antes de la entrada)
- 2026-12-28 14:45 · Derived from facturacion/reservas/mensajes-a-huespedes: el mensaje «código de la puerta» de la secuencia sale solo, 24 horas antes de la entrada o al momento, también con el equipo apagado.
