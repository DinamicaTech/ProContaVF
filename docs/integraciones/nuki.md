---
title: Nuki
depends_on: [facturacion/reservas/planilla-de-reservas/planning, plataforma/automatizaciones]
status: draft
---
## Summary
Pendiente (entrega 3 de facturacion/reservas/planilla-de-reservas): integración con Nuki, la cerradura de los pisos turísticos, para que el programa cree el código de acceso de cada estancia (válido de la entrada a la salida), lo guarde en la reserva y lo envíe al huésped por el chat de Avaibook, en lugar de crearlo y apuntarlo a mano. La conexión se configura en Parámetros y tablas › Integraciones › «Nuki · Conexión», con la cerradura de cada piso.
**Aceptación:** con la conexión guardada y la cerradura de cada piso vinculada, «Crear el código de acceso» de una reserva futura crea en Nuki un código válido solo durante la estancia y lo deja en la reserva; «Enviar el código al huésped…» enseña el mensaje, pide confirmación y lo deja en el chat de Avaibook; anular la reserva o cambiar sus fechas actualiza o borra el código; si Nuki no responde, el programa dice por qué y el código se puede seguir apuntando a mano.

## Decisions
- 2026-12-26 13:45 · Creado como borrador (propietario 13:40: «Si podemos integrarnos con Nuki ya sería perfecto»), al repartir en entregas la planilla de reservas. Antes de programar: comprobar en la documentación de Nuki qué permite su API con las cerraduras y el teclado del propietario, y qué cuenta y permisos hacen falta.

## Requirements
- 2026-12-26 13:40 · Si podemos integrarnos con Nuki ya sería perfecto.
- 2026-12-26 13:45 · draft: integrar ProContaVF con Nuki para crear el código de acceso de cada reserva, guardarlo en la reserva y enviarlo al huésped por el chat de Avaibook.
