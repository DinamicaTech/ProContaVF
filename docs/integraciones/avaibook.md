---
title: Avaibook
depends_on: [facturacion/reservas, integraciones/whatsapp, integraciones/nuki, plataforma/automatizaciones]
status: draft
threads:
  - 2026-12-28 10:20 · Bloquear reservas del día desde una hora | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G44QKKFUAeNYstps271aK7m
---
## Summary
Lo que ProContaVF hace en Avaibook además de importar las reservas, que sigue en facturacion/reservas. Primer uso: cerrar las reservas del día a partir de una hora (20:00 por defecto), para que nadie reserve para esa misma noche cuando ya no se puede preparar la llegada.
Una acción de Automatizaciones bloquea por el API la noche de hoy en todos los pisos libres, avisa por WhatsApp a los terceros elegidos con el resultado y, al día siguiente, quita solo los bloqueos que puso ella. El comando «bloquea» por WhatsApp, desde un tercero autorizado, hace lo mismo en el momento.
En borrador: entrega 1 (cierre automático, liberación y aviso) y entrega 2 (comando «bloquea»), cada una con su PR y su validación.
**Aceptación:** con la acción activada a las 20:00, a esa hora la noche de hoy queda cerrada en cada piso libre (en Avaibook, y por la sincronización en Airbnb y Booking) y la de mañana sigue abierta; los pisos ya ocupados no se tocan; los destinatarios reciben un WhatsApp con los pisos cerrados, los ya ocupados y los que fallaron; al día siguiente los bloqueos de la acción desaparecen y los cierres del propietario siguen igual; repetir la acción no duplica bloqueos; «bloquea» desde un móvil autorizado cierra la noche y contesta con el resultado, y desde otro móvil no hace nada.

## Decisions
- 2026-12-28 10:20 · Creado como hijo de integraciones con el OK del propietario al desglose (2026-12-27 21:00, opción B, y respuestas del 2026-12-28 10:13). La importación de reservas no se mueve de facturacion/reservas.
- 2026-12-28 10:20 · Se descarta la opción de solo configuración (hora de corte de Airbnb, antelación mínima de Booking y de Avaibook): el propietario prefiere el bloqueo por el API, que vale para todos los canales a la vez (2026-12-27 21:00).
- 2026-12-28 10:20 · Bloqueo: `POST …/calendar/` con la misma fecha de inicio y fin cierra solo esa noche y se replica en Airbnb y Booking; `DELETE …/calendar/` la libera sin tocar los cierres vecinos (prueba en producción del 2026-12-27 20:10, facturacion/reservas/web-de-reservas). Solo se bloquea la noche que empieza hoy, en hora de Madrid: las reservas que entran mañana no se ven afectadas (propietario 2026-12-28 10:13). Cada bloqueo que pone la acción se guarda en la BD con su piso y su fecha, y solo esos se liberan; un cierre del propietario nunca se toca.
- 2026-12-28 10:20 · Pisos: todos los alojamientos de la conexión de Avaibook (propietario 2026-12-28 10:13). Un piso ya ocupado esa noche se salta y sale como «ya ocupado» en el aviso.
- 2026-12-28 10:20 · Destinatarios y permisos: en la pantalla de Integraciones › Nuki (mantenimiento «Nuki · Avisos por WhatsApp» de integraciones/whatsapp, entrega 6, tabla NukiTercerosWhatsApp con columna Funcion) se eligen los terceros que reciben el aviso del cierre y los que pueden mandar comandos (propietario 2026-12-28 10:13). Este nodo añade las funciones AVISO_CIERRE y COMANDOS a esa lista, sin otra tabla ni otra pantalla. Cada tercero necesita la casilla WhatsApp en su móvil.
- 2026-12-28 10:20 · Dónde corre: en el equipo del propietario, que está encendido 24/7 (propietario 2026-12-28 10:13). El cierre lo hace el agente de Automatizaciones; el comando se atiende al recoger los mensajes entrantes (cada 2 minutos con ProContaVF abierto, o en el latido del agente con el programa cerrado). La clave de Avaibook no sale del equipo: no se guarda en AWS.
- 2026-12-28 10:20 · El aviso del cierre inicia la conversación, así que va con una plantilla aprobada por Meta (categoría Utility) que el propietario da de alta; la respuesta al comando va en texto libre, porque el remitente acaba de escribir (ventana de 24 h).

## Requirements
- 2026-12-27 20:53 · Aprovechando la integración con Avaibook, poder bloquear las reservas del día actual a partir de una hora determinada (por ejemplo, las 20:00) a que es un problema logístico que alguien haga una reserva a las 23:00 si no estamos pendientes. Para ello, lo más sencillo es bloquear las reservas del día.
- 2026-12-27 21:00 · Opción B. Con un aviso por Whatsapp para confirmar que se han bloqueado las reservas y poder enviar un comando por whatsapp 'bloquea' que bloquea en ese momento todos los pisos (para ese día)
- 2026-12-28 10:13 · 1) Todos
- 2026-12-28 10:13 · 2) En la pantalla de integración con Nuki se selecciona uno o más terceros que recibirán el aviso y uno o más terceros con permisos de enviar comandos por Whatsapp
- 2026-12-28 10:13 · 3) En un principio está abierto 24/7
- 2026-12-28 10:13 · 4) El bloqueo se supone que es solo del día actual, no debería afectar a reservas del día siguiente
