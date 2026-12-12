---
title: Cobros del cliente en su ficha
status: draft
depends_on: [facturacion/remesas-sepa, norma43/remesas]
---
## Summary

## Decisions

## Requirements
- 2026-12-12 14:35 · Y una pestaña 'Cobros' que muestre los movimientos N43 enlazados con ese cliente que no sean SEPA y los recibos SEPA (mostrando estos si están conciliados o no) ?
- 2026-12-12 14:36 · draft: Pestaña «Cobros» en la ficha del cliente (empresa activa) con los movimientos N43 enlazados con el cliente que no son de remesa (asignados a su 430 o que cobran o devuelven sus facturas) y sus recibos SEPA, indicando en cada recibo si está conciliado con su línea N43 o no; solo lectura, sin cambios en la base de datos.
