---
title: Fecha de compra y nombre del fondo
depends_on: [activos/activos-financieros, contabilidad/centros-coste/mantenimiento]
threads:
  - 2026-11-16 09:45 · Proceso de paso a producción | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6wk4co8EFiPSGMv2WZnjZp
  - 2026-12-23 19:44 · Corregir fecha de compra y nombre del fondo | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GLL5qUw7REvWp8mZ7pABgvP
---
## Summary
Tarea de activos financieros, anotada durante el paso a producción: poder corregir la fecha de compra de un activo financiero después del alta y guardar en el centro de coste (subdepartamento) el nombre del fondo tal como sale en Renta 4.
Programado y validado por el propietario el 2026-12-23: «Cambiar la fecha…» en el menú contextual de una compra (pestaña Operaciones de la ficha) y la descripción del centro de coste (columna ya existente CentrosCoste.Descripcion, sin cambio de esquema) en la ficha y el alta del centro, en su árbol y su búsqueda, en el selector de centros del activo y bajo el centro en la ficha del activo.
**Aceptación:** desde la ficha del activo se corrige la fecha de compra y cambian a la vez la cabecera del activo y la operación de compra del lote, sin tocar asientos; y el centro de coste tiene un campo descripción que se puede rellenar y se ve donde se eligen los centros de inversión.

## Decisions
- 2026-12-23 19:50 · Fecha de compra (propietario 2026-12-23 19:50, «Ok, adelante» al desglose): en la pestaña Operaciones de la ficha, el menú contextual de una compra lleva «Cambiar la fecha…» (operativa sin tecla FichaActivo.CambiarFecha), junto a «Cambiar el importe…». Pide la fecha (no posterior a hoy) y `ServicioActivos.CambiarFechaCompraAsync` cambia en una transacción OperacionesInversion.FechaOperacion y, al recalcular la inversión, Activos.FechaAdquisicion (la de la primera compra); no toca asientos, ni el precio ni la cotización guardados. Se rechaza si con la fecha nueva una venta vendería más participaciones de las que había ese día (dice qué venta) o si cambia el coste medio de una venta ya conciliada con el banco (su asiento lo lleva grabado: se deshace en Líneas N43, se cambia la fecha y se vuelve a conciliar). Una compra conciliada sí se puede mover, y se avisa de que el asiento del banco conserva su fecha. En la pestaña Datos la fecha sigue sin escribirse a mano; la nota dice dónde se cambia. Se descartó editarla en Datos porque, con varios lotes, no quedaría claro qué compra se mueve.
- 2026-12-23 19:50 · Nombre del fondo: CentrosCoste.Descripcion ya existía (LONGTEXT; la importación de ContaSol copia ahí las observaciones del subdepartamento, OBSCDP), así que no cambia el esquema. Se edita en la ficha y en «Nuevo centro…» de Centros de coste (contabilidad/centros-coste/mantenimiento), se ve como columna del árbol y la búsqueda también la encuentra; vacía se guarda como nula. En Activos, el selector de centros la enseña en una segunda línea y busca por ella, y la ficha del activo la enseña bajo su centro.
- 2026-12-23 20:09 · Validado por el propietario (PR #511).

## Requirements
- 2026-11-24 17:45 · Activos financieros: poder corregir la fecha de compra después del alta (el propietario la corrigió a mano en la BD en dos activos).
- 2026-11-24 17:47 · Activos financieros: un campo descripción en el centro de coste (subdepartamento), como en el ERP, con el nombre del fondo en Renta 4, para cuadrar los ETF por nombre.
- 2026-12-17 09:26 · Puedes crear un draft con el punto 1+2 ?
- 2026-12-17 09:27 · draft: En los activos financieros, (1) poder corregir la fecha de compra después del alta, desde la ficha del activo, de forma que cambie a la vez la fecha de la cabecera y la de la operación de compra del lote, sin tocar asientos; y (2) añadir al centro de coste (subdepartamento) un campo descripción, como en el ERP, para guardar el nombre del fondo tal como sale en Renta 4 y poder cuadrar los ETF por nombre.
- 2026-12-23 19:50 · Ok, adelante
- 2026-12-23 20:09 · Ok, validado
