---
title: Afinar el aspecto del calendario
depends_on: [facturacion/reservas/planilla-de-reservas, integraciones/nuki]
threads:
  - 2026-12-26 17:05 · Afinar el aspecto del calendario | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G5fNtfECciSPsQBjZf9hS5A
---
## Summary
Pendiente: afinar el aspecto de la pestaña «Calendario» de Ventas por facturar, que el propietario dio por buena en lo funcional pero ve «un poco árida».
Propuesta hecha como versión 3 de la maqueta de la planilla (una sola, con un conmutador «Aspecto actual / Propuesta»), aceptada por el propietario y programada en la pestaña Calendario: reservas con dos líneas y extremos en diagonal, raya de la plataforma, huecos rayados, días grandes con fin de semana tintado y hoy marcado, «Entra / Sale / Cambio» en la cabecera de cada día, indicadores en tarjetas con barra y panel con cabecera del color del estado. Lo que hace la pantalla no cambia, salvo que el menú contextual del calendario recoge también «Crear el código de acceso» y «Enviar el código de acceso al huésped…» de Nuki, como el listado y el planning. Validado por el propietario en producción.
**Aceptación:** el propietario revisa una propuesta visual del calendario (sobre la maqueta de `sources/maquetas/PlanillaReservas`), la valida y la pantalla queda como esa propuesta, sin cambiar lo que hace.

## Decisions
- 2026-12-26 14:39 · Creado como borrador al validar la entrega 1 de facturacion/reservas/planilla-de-reservas.
- 2026-12-26 17:10 · Una sola propuesta, por ser clara, como versión 3 de la maqueta de la planilla (mismo artifact, https://claude.ai/artifact/R1EKVM46AbSQfgoGppkUxb, y `sources/maquetas/PlanillaReservas/proconta-planilla-reservas.html`), con un conmutador «Aspecto actual / Propuesta» solo de la maqueta; la pestaña Planning no cambia.
- 2026-12-26 19:30 · Aspecto del calendario aceptado por el propietario (19:24, «mucho mejor») y programado: carriles de 48 px (62 con un solo piso) con el piso en su color y las reservas de la semana; cada reserva sin borde, con el nombre y debajo «plataforma · noches · personas» (desde dos días y medio en la semana), el dato elegido a la derecha y la marca de la tasa más grande; extremos en diagonal porque se entra por la tarde y se sale por la mañana, rectos por el lado en que sigue en otra semana; la plataforma es una raya de su color al principio de la reserva en lugar del cuadro con la inicial; huecos libres rayados («3 noches libres»); números de día grandes, sábado y domingo tintados y en naranja en la cabecera, hoy con raya naranja y la etiqueta «HOY»; en cada día, «Cambio» si en un mismo piso sale un huésped y entra otro (hay que limpiar) y, si no, «Entra» y «Sale», con el número cuando son varios, y en su ayuda los nombres; semanas separadas por una franja; indicadores en tarjetas: ocupación por piso con barra de su color, «Ingresos del mes» con el número de reservas y barra de neto frente a comisiones, «Tasa turística del mes» con el total y barra de cobrada frente a por cobrar, y «Tasa sin cobrar tras la salida» con el importe y los huéspedes, en rojo si hay alguna; leyenda por grupos (reserva, plataforma, tasa); panel de detalle con cabecera del color del estado (huésped, estado, piso, plataforma, referencia, entrada y salida con las noches), importe grande, teléfono, recuadro de la tasa y los botones «Abrir la reserva» y «Ver en el planning». Sin esquema ni dependencias nuevas. El propietario pide fusionar e instalar en producción al acabar (19:24): se fusiona sin su prueba en pantalla, así que el nodo sigue en borrador hasta que lo vea.

- 2026-12-28 10:08 · Validated by the owner: aspecto del calendario revisado en producción («Revisado en producción. Está ok»), con la excepción de las dos opciones de Nuki del menú contextual, que se añaden en la decisión de 10:15.
- 2026-12-28 10:15 · El menú contextual de una reserva del calendario lleva también «Crear el código de acceso» y «Enviar el código de acceso al huésped…» (integraciones/nuki), con los mismos comandos del listado y visibles solo con la conexión de Nuki, igual que en el listado y el planning: la entrega de Nuki los añadió a esas dos pestañas y no al calendario.

## Requirements
- 2026-12-26 14:39 · Funcionalmente es ok, pero quizá es un poco árida. Ya lo afinaremos más adelante
- 2026-12-26 14:39 · draft: afinar el aspecto de la pestaña «Calendario» de Ventas por facturar, con una propuesta visual que el propietario valide antes de programarla.
- 2026-12-26 17:05 · La idea es una interfaz algo menos árida y más legible.
- 2026-12-26 17:05 · Si tienes una propuesta clara, hacemos una maqueta.
- 2026-12-26 17:05 · Si no, prepara tres maquetas y decidimos
- 2026-12-26 19:24 · Sí, mucho mejor. Adelante. Cuando acabes, fusiona y pasa a producción.
- 2026-12-28 10:08 · Revisado en producción. Está ok excepto que en calendario no aparece el contextual 'crear código' ni 'enviar código', que sí aparecen en las otras dos pestañas.
