---
title: Re-exportar una compra de un trimestre liquidado
depends_on: [compras/factura-compra, contabilidad/procesos/liquidacion-iva]
threads:
  - 2026-12-17 05:25 · Aviso de bases de recibidas y detalle del pasivo deudor | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GAdF9qgYXG5MHdYibmw12zK
---
## Summary
«Re-exportar la factura de compra» vuelve a calcular el asiento con las reglas actuales (cuenta de IVA de la actividad del centro, serie ISP x321…) sin mirar si el trimestre ya está liquidado: el 2026-12-12 las re-exportaciones de facturas del ERP de 1T a 3T movieron IVA de la 4720021 a las series 4726/4727/4728 y de la 4721021 a la 4720321, y las liquidaciones dejaron de cuadrar («Liquidación de IVA incompleta»). La protección del cambio de centro con efecto fiscal (contabilidad/centros-coste, PR #426) no cubre este camino. Programado en la PR #434 y validado por el propietario el 2026-12-23.
**Aceptación:** re-exportar una factura de un trimestre liquidado que cambia alguna cuenta 472/477 pide confirmación diciendo qué cuentas cambian y que habrá que rehacer la liquidación; si solo cambian descripciones o cuentas de gasto, no pregunta.

## Decisions
- 2026-12-17 05:25 · Creado como borrador a petición del propietario («Ok al sexto pendiente»).
- 2026-12-17 05:55 · Programado a petición del propietario («ya puedes aplicar todos los cambios pendientes»): Antes de re-exportar en su sitio (corregir en su trimestre, o cambios en el trimestre del asiento), si el trimestre del asiento tiene la liquidación confirmada y la propuesta cambia alguna 472 o 477, la ficha pregunta «Cambia el IVA de un trimestre liquidado» con las cuentas de antes y de después; «Cancelar» es la opción principal.
- 2026-12-23 18:48 · Validado por el propietario («Validado»), probado en producción tras instalar la PR #434.

## Requirements
- 2026-12-17 05:25 · Ok al sexto pendiente.
- 2026-12-17 05:25 · draft: «Re-exportar» una factura de compra de un trimestre con la liquidación de IVA confirmada avisa y pide confirmación si el asiento nuevo cambia alguna cuenta de IVA (472/477), diciendo las cuentas de antes y de después y que habrá que rehacer la liquidación de ese trimestre, igual que el cambio de centro de coste con efecto fiscal.
