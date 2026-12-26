---
title: Planilla de reservas
depends_on: [facturacion/reservas/impuesto-turistico, facturacion/reservas/impuesto-turistico/enlace-para-el-huesped]
status: draft
threads:
  - 2026-12-26 13:45 · Maquetar la planilla de reservas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GS5KQGpQ3dzDgp7RbGW9aKR
mockups:
  - 2026-12-26 13:15 · Planilla de reservas (v2) | https://claude.ai/artifact/R1EKVM46AbSQfgoGppkUxb | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GS5KQGpQ3dzDgp7RbGW9aKR | mockups/planilla-de-reservas.png
---
## Summary
Dos vistas nuevas de las reservas de los pisos turísticos, como pestañas de Ventas por facturar junto al listado de hoy («Listado», sin cambios): «Calendario», un mes con un carril por piso y cada reserva dibujada de su entrada a su salida, con su plataforma, su huésped, lo cobrado y la marca de la tasa turística; y «Planning», la hoja que hoy se rellena a mano, un bloque por piso con fechas, noches, huésped, personas, teléfono, código de acceso, tasa, hora de llegada y notas.
Entregas: 1) Calendario, en este nodo, sin cambio de esquema (en curso); 2) Planning, con los datos nuevos de la reserva, el cobro de la tasa en metálico y la consulta de las tasas pagadas al abrir (borrador facturacion/reservas/planilla-de-reservas/planning); 3) códigos de acceso con Nuki y su envío al huésped (borrador integraciones/nuki).
**Aceptación (entrega 1):** con reservas de prueba de dos pisos, la pestaña Calendario enseña cada reserva no anulada sobre sus días en el carril de su piso, con huésped e importe; la finalizada (salida anterior a hoy) sale en gris, la que está en curso en verde y la futura en azul; la marca de la tasa distingue cobrada, enlace enviado, pendiente, sin cobrar tras la salida y exenta; los filtros de piso y origen, «Huecos libres», «Anuladas», «Color según» y «En la reserva» cambian lo que se ve; el menú contextual de una reserva ofrece las mismas acciones que el listado y hace lo mismo; el listado no cambia.

## Decisions
- 2026-12-26 13:45 · Creado como hijo de facturacion/reservas (hilo «Maquetar la planilla de reservas»). El fichero del padre no se mueve a `reservas/README.md`: la PR #527 (cierre mensual) lo tiene abierto y la carpeta ya tiene hijos sin ese cambio.
- 2026-12-26 13:45 · Maqueta v2 (https://claude.ai/artifact/R1EKVM46AbSQfgoGppkUxb; `sources/maquetas/PlanillaReservas/proconta-planilla-reservas.html`), con los colores que pidió el propietario al ver la v1: la reserva en curso en verde y las finalizadas en un gris más apagado; la futura, en azul claro. Las dos vistas son pestañas de Ventas por facturar («Listado», «Calendario», «Planning») y comparten los filtros de piso, origen, «Huecos libres» y «Anuladas».
- 2026-12-26 13:45 · Calendario (maqueta v2): mes de lunes a domingo con un carril por piso (activo relacionado con reservas); la reserva va de la tarde de su entrada a la mañana de su salida, de modo que el día de cambio de huésped se ven las dos; cada día enseña sus salidas y entradas. «Color según» estado (finalizada, en curso, futura), origen o tasa; «En la reserva» importe, neto (importe menos comisión) o personas y noches. Arriba, la ocupación del mes por piso, las reservas con entrada en el mes con lo cobrado y lo neto, la tasa del mes cobrada y por cobrar y las que se quedaron sin cobrar tras la salida. Un clic enseña el detalle de la reserva a la derecha; doble clic abre su ficha; el botón derecho, el menú contextual.
- 2026-12-26 13:45 · Estado de la tasa en las dos vistas: cobrada (en la web o en metálico), enlace enviado sin pagar, pendiente sin enviar, sin cobrar con el huésped ya fuera, y exenta. Hoy el programa solo sabe que una tasa se pagó en la web tras «Descargar PayPal…»; el propietario acepta (13:40) que se pregunte al abrir las pestañas y al actualizar (entrega 2).
- 2026-12-26 13:45 · Reparto en entregas (propietario 13:40: «Distribuye el desarrollo y empieza»), todas caso b: 1) Calendario, en este hilo, con lo que la venta ya guarda y las acciones que ya tiene el listado, sin esquema; 2) Planning (borrador hijo `planning`): la tabla por piso, los campos nuevos de la reserva (código de acceso, código enviado, hora de llegada), la tasa cobrada en metálico marcada a mano, sin factura ni asiento, la consulta a la web de huéspedes de las tasas pagadas, «Por hacer» e «Imprimir planilla…»; 3) Nuki (borrador integraciones/nuki): el programa crea el código de acceso de cada estancia en Nuki y lo envía al huésped por el chat de Avaibook.

## Requirements
- 2026-12-26 13:08 · Vamos a aprovechar la información que descargamos de Avaibook para ofrecer un par de vistas diferentes:
- 2026-12-26 13:08 · 1) Modo calendario mensual, mostrando cada reserva en el propio calendario, con el nombre del huésped y el importe cobrado. Una reserva puede estar finalizada (ya ha pasado la fecha de salida), en curso o ser futura. Puede tener las tasas cobradas o pendientes de cobro (no sé si con el desarrollo que hemos hecho con la Web de cobro de tasas podemos saber en tiempo real si se ha cobrado). Contextual sobre una reserva para poder hacer las acciones habituales.
- 2026-12-26 13:08 · 2) Modo planing. Te adjunto lo que estamos haciendo ahora actualmente a mano para que lo puedas replicar.
- 2026-12-26 13:08 · Creo que serían dos pestañas dentro de Ventas por facturar.
- 2026-12-26 13:08 · Puedes preparar las maquetas de las dos pantallas con todas las opciones que veas que pueden ser útiles?
- 2026-12-26 13:40 · Ok a preguntar a PayPal al abrir las pestañas y actualizar
- 2026-12-26 13:40 · El color negro de la reserva en curso, mejor verde
- 2026-12-26 13:40 · Las reservas pasadas con un gris un poco más apagado
- 2026-12-26 13:40 · Distribuye el desarrollo y empieza
