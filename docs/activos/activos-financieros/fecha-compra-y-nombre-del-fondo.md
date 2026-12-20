---
title: Fecha de compra y nombre del fondo
depends_on: [activos/activos-financieros]
status: draft
threads:
  - 2026-11-16 09:45 · Proceso de paso a producción | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6wk4co8EFiPSGMv2WZnjZp
---
## Summary
Tarea pendiente de activos financieros, anotada durante el paso a producción: poder corregir la fecha de compra de un activo financiero después del alta y guardar en el centro de coste (subdepartamento) el nombre del fondo tal como sale en Renta 4.
**Aceptación:** desde la ficha del activo se corrige la fecha de compra y cambian a la vez la cabecera del activo y la operación de compra del lote, sin tocar asientos; y el centro de coste tiene un campo descripción que se puede rellenar y se ve donde se eligen los centros de inversión.

## Decisions

## Requirements
- 2026-11-24 17:45 · Activos financieros: poder corregir la fecha de compra después del alta (el propietario la corrigió a mano en la BD en dos activos).
- 2026-11-24 17:47 · Activos financieros: un campo descripción en el centro de coste (subdepartamento), como en el ERP, con el nombre del fondo en Renta 4, para cuadrar los ETF por nombre.
- 2026-12-17 09:26 · Puedes crear un draft con el punto 1+2 ?
- 2026-12-17 09:27 · draft: En los activos financieros, (1) poder corregir la fecha de compra después del alta, desde la ficha del activo, de forma que cambie a la vez la fecha de la cabecera y la de la operación de compra del lote, sin tocar asientos; y (2) añadir al centro de coste (subdepartamento) un campo descripción, como en el ERP, para guardar el nombre del fondo tal como sale en Renta 4 y poder cuadrar los ETF por nombre.
