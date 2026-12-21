---
title: Pantalla de compensación de comisiones
depends_on: [facturacion/reservas/compensacion-comision, norma43/conciliacion/plataformas, facturacion/reservas, compras/factura-compra, contabilidad/mayor]
status: draft
threads:
  - 2026-12-21 09:10 · Revisar compensación de comisiones de AirBnB y Booking | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GTXfaw1jes51PYi9m8ritH7
mockups:
  - 2026-12-21 09:10 · Compensación de comisiones (v1) | https://claude.ai/artifact/Wja7iBmksx8fQtSDrwubqr | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GTXfaw1jes51PYi9m8ritH7 | mockups/compensacion-comisiones.png
---
## Summary
Borrador, solo maqueta (v1, pendiente de la opinión del propietario; nada programado). Pantalla propia «Compensación de comisiones» que sustituye al diálogo del aviso de Inicio: por plataforma, enfrenta sus facturas de comisión (410) con las facturas de venta de sus reservas (430), propone el cruce de cada comisión con sus facturas de venta, deja corregirlo y graba el asiento de compensación con la factura de compra en el apunte de la 410 y la factura de venta en cada apunte de la 430. Cada factura de venta enseña cómo se salda (cobro del banco, comisión compensada y lo que queda pendiente), para ver cuáles no han quedado compensadas. Maqueta en `sources/maquetas/CompensacionComisiones/proconta-compensacion-comisiones.html`.
**Aceptación:** por decidir con el propietario al aprobar el desglose de la programación.

## Decisions
- 2026-12-21 09:10 · Creado como borrador desde facturacion/reservas/compensacion-comision, a petición del propietario (2026-12-21 09:01).
- 2026-12-21 09:10 · Maqueta v1 (https://claude.ai/artifact/Wja7iBmksx8fQtSDrwubqr), con datos ficticios: selector de plataforma con lo que le queda sin compensar; cinco cifras (facturado, cobrado, comisión compensada, comisión sin compensar y pendiente en la 430); lista de facturas de comisión y lista de facturas de venta con total, cobrado, comisión prevista (Avaibook), comisión compensada, pendiente y estado; al elegir una fila se iluminan sus parejas en la otra lista. Debajo, el cruce de la comisión elegida (reparto editable entre una o varias facturas de venta, con el motivo de la propuesta y el asiento que se grabará) o, para una factura de venta, cómo se salda. Cabecera: «Proponer cruces», «Compensar las propuestas (n)» (solo las seguras) y «Exportar a Excel». Menú contextual: compensar, deshacer la compensación, añadir una factura de venta al cruce y accesos a la factura, el asiento, el Mayor y la línea N43.

## Requirements
- 2026-12-21 09:01 · draft: Pantalla propia para la compensación de comisiones de las plataformas, con el apunte de la 430 enlazado a la factura de venta.
- 2026-12-21 09:01 · lo único es que el asiento enlaza los dos apuntes por la factura del proveedor. Creo que sería útil que el apunte a la 43 vaya con la factura de venta y el apunte del 41 a la factura de compra (esto ya lo hace ahora) para tener mejor trazabilidad (así puedo ver qué facturas de venta no han quedado compensadas)
- 2026-12-21 09:01 · Por otro lado, ahora mismo esta conciliación se hace a través de un mensaje pop-up, creo que se merece una pantalla propia que nos permita una gestión más completa de la conciliación.
- 2026-12-21 09:01 · ¿Puedes hacer una maqueta de cómo podría ser esta pantalla?
- 2026-12-21 09:10 · question: una factura de comisión puede cubrir varias facturas de venta (Booking factura por meses) y una factura de venta mensual, varias comisiones. Opciones: (a) el asiento lleva un apunte de la 430 por factura de venta, como en la maqueta (recomendado); (b) un solo apunte de la 430 y el reparto guardado aparte.
- 2026-12-21 09:10 · question: las 20 compensaciones de 2026 ya grabadas el 21/12 llevan la factura de compra en los dos apuntes. Opciones: (a) rehacerlas desde la pantalla nueva con su factura de venta (recomendado); (b) dejarlas como están.
- 2026-12-21 09:10 · question: cuando la comisión facturada no coincide con la prevista por Avaibook. Opciones: (a) proponerla igual si cuadra con lo que falta por cobrar de la factura y marcarla dudosa si no (recomendado, como en la maqueta); (b) no proponer nada y cruzar a mano.
