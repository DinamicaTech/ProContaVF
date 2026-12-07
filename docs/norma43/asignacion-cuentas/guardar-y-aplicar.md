---
title: Guardar y aplicar una palabra clave
status: draft
depends_on: [norma43/asignacion-cuentas, norma43/pantallas, norma43/asignacion-cuentas/mantenimiento]
threads:
  - 2026-12-06 10:05 · Mejorar la usabilidad de facturas de compra | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHsjpJmvxktctD3g3xf6cp5
  - 2026-12-07 10:52 · Guardar y aplicar una palabra clave | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G4TNWZRVv8VMnZG7wB6yq5c
---
## Summary
Aplicar una palabra clave después de crearla o corregirla, sin cerrar los ojos a lo que cambia. En lugar de un botón «Guardar y aplicar», el diálogo «Palabras clave de la línea…» (Ctrl+K) y la pantalla de mantenimiento (norma43/asignacion-cuentas/mantenimiento) preguntan siempre, tras guardar, a qué aplicarla: «A esta línea» (también si la línea está contabilizada o en la 555), «A todas las pendientes» (las líneas sin cuenta de la sociedad), «Aplicar a todas» (solo si ha cambiado la cuenta: la cuenta nueva a todas las líneas que asignó esa palabra clave) o «Ahora no». «A todas las pendientes» y «Aplicar a todas» enseñan antes la lista de líneas afectadas con «Aplicar» y «Cancelar». Al guardar, el diálogo dice con cuántas líneas encaja (sin cuenta, con otra cuenta, ya con esta) con un enlace para verlas. Maqueta v1 en la pantalla de mantenimiento (Decisions 2026-12-07 11:52). Pendiente de programar.
**Aceptación:** crear una palabra clave desde una línea contabilizada o en la 555 enseña la pregunta al cerrar; al guardar, el diálogo da el recuento de líneas en que encaja y las enseña; «A todas las pendientes» y «Aplicar a todas» enseñan la lista y «Cancelar» no cambia nada; «Aplicar a todas» pone la cuenta nueva a las líneas que asignó la palabra clave, regenerando sus asientos con el criterio de «Asignar cuenta…» (mismo número; sustituido si es del ERP; reclasificado desde la 555 en un trimestre cerrado con cuenta fiscal; nada en un ejercicio cerrado, y lo dice), y no toca las líneas con cuenta puesta a mano.

## Decisions
- 2026-12-06 10:30 · Creado como borrador desde el hilo «Mejorar la usabilidad de facturas de compra», con el OK del propietario (punto 13: «Ok, borrador aparte»).

- 2026-12-07 11:52 · Diagnóstico de por qué no salía la pregunta al crear una palabra clave: `LineasN43VM.PalabrasClaveAsync` solo la enseña si la línea desde la que se abrió el diálogo no tiene asiento; con una línea contabilizada o en la 555 (que tienen asiento) se la salta sin avisar. La pregunta pasa a salir siempre que se crea o corrige una palabra clave.
- 2026-12-07 11:52 · Decidido con el propietario (11:46, «1. Ok»): no hay botón «Guardar y aplicar»; tras guardar, la pregunta con cuatro opciones (A esta línea, A todas las pendientes, Aplicar a todas, Ahora no), «Aplicar a todas» solo cuando cambia la cuenta y con el criterio de «Asignar cuenta…» (`ServicioLineasN43.AsignarCuentaAsync` y la recontabilización de `ConciliacionN43`), lista previa con Cancelar en las dos opciones masivas y recuento de líneas en que encaja al guardar, con enlace para verlas. «A todas las pendientes» usa el motor completo (`AsignadorCuentasN43.AsignarAsync`), como hasta ahora.
- 2026-12-07 11:52 · Cambio de comportamiento y de pantalla: caso b de Fusión, espera la validación del propietario.

## Requirements
- 2026-12-06 10:10 · Cuando se crea una palabra clave, un botón 'Guardar y aplicar' que intentará aplicar palabra clave a todas las líneas N43 sin palabra clave ni subcuenta contable
- 2026-12-06 10:30 · draft: Botón «Guardar y aplicar» al crear una palabra clave bancaria, que la aplica a todas las líneas N43 sin palabra clave ni subcuenta contable.
- 2026-12-07 11:26 · Bueno, con el comportamiento que describes en 'Cómo funciona hoy' ya estaría bien.
- 2026-12-07 11:40 · Si modifico un filtro cambiando la subcuenta de destino, se podrían todas las las líneas de ese filtro ? (con el criterio de siempre, que no sea un asiento fiscal o que sea de un trimestre abierto). Eso sería una cuarta opción 'Aplicar a todas' y activar la de 'A esta línea'
- 2026-12-07 11:40 · Activar a todas y a toda las pendientes debería mostrar una lista de todas las líneas n43 que se verían afectadas con la opción de cancelar.
- 2026-12-07 11:40 · En el formulario de crear la palabra clave, al guardarla (antes de cerrar el formulario), indicar a cuantas líneas N43 afectaría con la opción de verlas.
- 2026-12-07 11:46 · 1. Ok
