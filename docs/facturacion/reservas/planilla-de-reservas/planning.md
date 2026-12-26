---
title: Planning de reservas
depends_on: [facturacion/reservas/planilla-de-reservas, datos/esquema, integraciones/nuki]
status: draft
---
## Summary
Pendiente (entrega 2 de facturacion/reservas/planilla-de-reservas): la pestaña «Planning» de Ventas por facturar, que sustituye a la hoja que hoy se rellena a mano. Un bloque por piso con una fila por reserva: plataforma, fechas, noches, huésped, personas, teléfono, código de acceso y si se ha enviado, tasa turística, enlace enviado, cobrada (en la web o en metálico), hora de llegada, notas y lo que queda por hacer; el código, la hora y las notas se escriben en la propia celda. Maqueta v2 en `sources/maquetas/PlanillaReservas`.
Trae consigo: campos nuevos en la venta (código de acceso, código enviado, hora de llegada; cambio de esquema en facturacion/reservas), la tasa cobrada en metálico marcada a mano, sin factura ni asiento (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped), y la consulta a la web de huéspedes de qué tasas están pagadas al abrir las pestañas y al actualizar (dirección nueva y firmada en DinamicaTech/web-huespedes), que también usa el calendario.
**Aceptación:** la pestaña enseña por piso las reservas por atender con los datos de la maqueta; lo escrito en código, hora de llegada y notas y las marcas de «enviado» y «cobrada en metálico» se guardan y no se pierden al reimportar de Avaibook; una tasa pagada en la web aparece como cobrada al abrir la pestaña sin pasar por «Descargar PayPal…»; el informe del impuesto turístico cuenta lo cobrado en metálico; «Imprimir planilla…» saca un PDF apaisado con un bloque por piso.

## Decisions
- 2026-12-26 13:45 · Creado como borrador al repartir en entregas la planilla de reservas (facturacion/reservas/planilla-de-reservas 2026-12-26 13:45). Respuestas del propietario (13:40): «Enviar el código al huésped» por el chat de Avaibook, sí; marcar a mano la tasa cobrada en metálico, sin factura ni asiento, sí; preguntar por las tasas pagadas al abrir las pestañas y al actualizar, sí.
- 2026-12-26 13:55 · Campos acordados con el hilo de integraciones/nuki: esta entrega crea en VentasPorFacturar `CodigoAcceso` TEXT(10), `CodigoAccesoEnviado` DATETIME (vacío = nunca, como `EnlaceTasaEnviado`) y `HoraLlegada` TEXT(5) «HH:mm», los tres fuera de lo que pisa la reimportación de Avaibook, y un método en el repositorio de ventas para marcar el envío del código, que reutiliza Nuki. Nuki añade después, con su propia migración, `IdAutorizacionNuki` y sus tablas de conexión y cerraduras.

## Requirements
- 2026-12-26 13:08 · 2) Modo planing. Te adjunto lo que estamos haciendo ahora actualmente a mano para que lo puedas replicar.
- 2026-12-26 13:40 · Ok a preguntar a PayPal al abrir las pestañas y actualizar
- 2026-12-26 13:40 · answer: enviar el código al huésped por el chat de Avaibook, igual que el enlace de la tasa → Sí
- 2026-12-26 13:40 · answer: marcar a mano la tasa cobrada en metálico, sin factura ni asiento, como la de la web → Sí
- 2026-12-26 13:45 · draft: programar la pestaña «Planning» de Ventas por facturar según la maqueta v2, con los campos nuevos de la reserva (código de acceso, código enviado, hora de llegada), la tasa cobrada en metálico, la consulta a la web de huéspedes de las tasas pagadas al abrir y al actualizar, la columna «Por hacer» e «Imprimir planilla…».
