---
title: Unificar los buscadores de subcuentas
depends_on: [contabilidad/cuenta-contable, contabilidad/mayor]
threads:
  - 2026-12-14 10:07 · Encadenar criterios al buscar cuentas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GJMLmVVhcTWBBqzubDoe4yn
  - 2026-12-16 09:00 · Unificar los buscadores de subcuentas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVYYSvGNuxMiEJwkg1xU17g
---
## Summary
Una sola ventana de búsqueda de subcuentas en todo el programa (`VentanaCuentas`, en `src/ProConta.Contabilidad.UI`), con dos modos que comparten el cuadro de búsqueda, las casillas de filtro, la línea de estado, la tabla (columnas Cuenta, Nombre, Descripción y Centro de coste, que se ordenan, se redimensionan y se recuerdan) y el teclado (↓ a la tabla, Intro o doble clic para elegir):
- **Apunte** (`DialogoCuentas`, el que abren asientos, Diario, compras, facturación, Norma 43, terceros, plantillas, mantenimiento y el menú): las subcuentas del plan del ejercicio de trabajo con su saldo inicial y actual guardados, el filtro de grupos de la pantalla y «Solo con saldo», y «Crear subcuenta…». Preferencias de la tabla: `cuentas.buscador`.
- **Mayor** (`DialogosMayor`, «Elegir la cuenta», «Añadir una cuenta a la vista», el cambio de subcuenta y «Rellenar con…» de las recientes): saldos y apuntes de los ejercicios elegidos en el Mayor, sus filtros, el cuadre, el código corto y «Rellenar la lista». Preferencias de la tabla: `mayor.selector`.
Los modelos de vista de cada modo (`BuscadorCuentasVM` y `SelectorCuentasVM`) no cambian de reglas; las pantallas que abren la ventana no cambian.
Fusionado (PR #404) e instalado el 2026-12-16; validado por el propietario el 2026-12-16.
**Aceptación:** una sola ventana de búsqueda de subcuentas en todo el programa; el Mayor conserva sus filtros y columnas y las demás pantallas su «Crear subcuenta».

## Decisions
- 2026-12-14 10:07 · Creado como borrador a petición del propietario (hilo «Encadenar criterios al buscar cuentas»), aparte del arreglo del «;» en el selector del Mayor.
- 2026-12-16 08:38 · Una sola ventana con dos modos (opción A de la valoración del 2026-12-15, propietario «Ok, adelante»): `VentanaCuentas` construye la ventana (búsqueda, casillas, estado, tabla `TablaProConta` y botones) y cada modo pone sus filtros, sus columnas de saldos y sus botones. El modo «apunte» pasa de una lista de columnas fijas a la tabla del Mayor: sus columnas se ordenan, se redimensionan y se recuerdan (`cuentas.buscador`); un saldo cero sigue viéndose vacío. Sigue enseñando solo subcuentas salvo en las pantallas que piden una cuenta de agrupación (como hasta ahora). El modo «Mayor» conserva todo lo que tenía (filtros, columnas, cuadre, código corto, «Rellenar la lista»); el doble clic no rellena. Los saldos de cada modo no cambian de origen: el modo «apunte», los guardados del ejercicio de trabajo; el modo «Mayor», los de los ejercicios elegidos, sumados sin el asiento de cierre y con la apertura aparte (los guardados incluyen el cierre y no separan la apertura). Las firmas que usan las pantallas no cambian. Cambio de pantalla: caso b de Fusión.
- 2026-12-16 09:30 · Fusionado a petición del propietario («Ok, ya puedes fusionar») sin decir que lo haya probado: el nodo sigue en borrador hasta su prueba (regla «Validación de un borrador»).
- 2026-12-16 16:46 · Validado por el propietario («buscar busca bien»).

## Requirements
- 2026-12-14 10:06 · Y porqué tenemos replicada la pantalla de búsqueda de subcuentas ?
- 2026-12-14 10:07 · draft: Unificar el buscador de subcuentas común (DialogoCuentas) y el selector de cuentas del Mayor («Elegir la cuenta») en una sola ventana con dos modos (elegir la cuenta de un apunte, con «Crear subcuenta»; consultar el Mayor, con saldos de varios ejercicios, sus filtros, el cuadre y «Rellenar recientes»), sin perder ninguna función de las dos.
- 2026-12-15 19:51 · Primero valorar pros y contras de tener la pantalla replicada
- 2026-12-16 08:38 · Ok, adelante
- 2026-12-16 09:30 · Ok, ya puedes fusionar
- 2026-12-16 16:46 · Supongo que funciona, tampoco sé distinguir si es la misma pantalla o no, pero buscar busca bien.
