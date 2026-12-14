---
title: Unificar los buscadores de subcuentas
status: draft
depends_on: [contabilidad/cuenta-contable, contabilidad/mayor]
threads:
  - 2026-12-14 10:07 · Encadenar criterios al buscar cuentas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GJMLmVVhcTWBBqzubDoe4yn
---
## Summary
Borrador: hoy hay dos ventanas para buscar subcuentas, el buscador común (`DialogoCuentas`, para elegir la cuenta de un apunte, sobre el plan del ejercicio de trabajo y con «Crear subcuenta») y el selector del Mayor («Elegir la cuenta», `SelectorCuentasVM` en `DialogosMayor`, con saldos y apuntes de varios ejercicios, cuentas que ya no están en el plan, filtros «Con movimientos», «Con saldo sin la apertura» y «No cuadradas», columna de cuadre, «Rellenar recientes» y código corto). Comparten la regla de búsqueda (`BuscadorCuentas.Coincide`) desde el 2026-12-14; la tarea es dejar una sola ventana con dos modos.
**Aceptación:** una sola ventana de búsqueda de subcuentas en todo el programa; el Mayor conserva sus filtros y columnas y las demás pantallas su «Crear subcuenta».

## Decisions
- 2026-12-14 10:07 · Creado como borrador a petición del propietario (hilo «Encadenar criterios al buscar cuentas»), aparte del arreglo del «;» en el selector del Mayor.

## Requirements
- 2026-12-14 10:06 · Y porqué tenemos replicada la pantalla de búsqueda de subcuentas ?
- 2026-12-14 10:07 · draft: Unificar el buscador de subcuentas común (DialogoCuentas) y el selector de cuentas del Mayor («Elegir la cuenta») en una sola ventana con dos modos (elegir la cuenta de un apunte, con «Crear subcuenta»; consultar el Mayor, con saldos de varios ejercicios, sus filtros, el cuadre y «Rellenar recientes»), sin perder ninguna función de las dos.
