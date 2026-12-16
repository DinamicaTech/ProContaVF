---
title: Tareas y recordatorios
depends_on: [pantalla-de-inicio, activos, terceros/tercero, facturacion/contratos, terceros/pantallas, documentos, datos/esquema, plataforma/contenedor]
threads:
  - 2026-12-15 19:55 · Proponer funcionalidades que faltan | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc
  - 2026-12-15 20:34 · Tareas y recordatorios | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GCYPpbED7j9y5J3SKko6qoc
mockups:
  - 2026-12-15 20:34 · Tareas (v2) | https://claude.ai/artifact/Fsimqp5qhPdXw7RVbBdnV8 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GCYPpbED7j9y5J3SKko6qoc | mockups/tareas.png
---
## Summary
Lista de tareas de la sociedad, que apunta el operador, con su fecha de vencimiento y su propia antelación de aviso: hasta que entra en ese plazo la tarea solo está en la lista; desde entonces sale en la pantalla de inicio como aviso, y destacada si ya ha vencido. Cada tarea puede ir suelta o vinculada a un activo, a un tercero o a un contrato, puede repetirse (al marcarla como hecha, la periódica crea la siguiente) y puede llevar un documento del gestor documental. Sirve, entre otras cosas, para los vencimientos de cada inmueble (seguros, certificado energético, cédula, licencia turística, revisiones) y de los vehículos (ITV).
Pantalla «Tareas» con la lista, filtros por estado y por vínculo y las acciones sobre la selección en el menú contextual (hecha, aplazar, editar, eliminar); las tareas en plazo de aviso se ven en la agenda de Inicio y las de cada activo, en su ficha. Fuera de este nodo: asignar tareas a otros operadores, avisar por correo y generar tareas solas desde los procesos contables o los plazos fiscales, que ya cubren la agenda y la salud de Inicio. Las plantillas de tareas por tipo de activo quedan para una segunda fase.
Programada según la maqueta v2 (`src/ProConta.Tareas` y `src/ProConta.Tareas.UI`, esquema 122). El tercero se elige en la ventana común «Buscar tercero», que desde este cambio usan también el resto de selectores de terceros (terceros/pantallas). Validada por el propietario el 2026-12-16.
**Aceptación:** una tarea con vencimiento dentro de 40 días y antelación de 30 no sale en Inicio hoy y sale dentro de 10 días (con la fecha del reloj de pruebas); una vencida sale destacada; al marcar como hecha una tarea anual desaparece de Inicio y queda creada la del año siguiente con la misma antelación y el mismo vínculo; una tarea vinculada a un activo se ve en la ficha de ese activo y no en la de otro; una tarea sin vínculo se ve en la lista y en Inicio.

## Decisions
- 2026-12-15 19:55 · Creado como borrador de primer nivel, con el OK del propietario (2026-12-15 19:50), desde la revisión de funcionalidades que faltan (la propuesta 7, «vencimientos por inmueble», generalizada por el propietario a una lista de tareas).
- 2026-12-15 19:55 · La tarea: título, notas, fecha de vencimiento, antelación de aviso en días (propia de cada tarea), vínculo opcional, repetición opcional (ninguna, anual o cada N meses), documento opcional y estado (pendiente, hecha con su fecha). Es de una sociedad y no de un ejercicio: una tarea sigue viva al cambiar de año.
- 2026-12-15 19:55 · Vínculo (propietario, 2026-12-15 19:50): a un activo, a un tercero o a un contrato, o ninguno.
- 2026-12-15 19:55 · Aviso: una tarea pendiente pasa a aviso cuando faltan para su vencimiento los días de su antelación o menos; sale en la agenda de Inicio (pantalla-de-inicio) y, vencida, destacada. No se puede silenciar: se marca como hecha o se aplaza cambiando su fecha.
- 2026-12-15 19:55 · Segunda fase (propietario, 2026-12-15 19:50): plantillas de tareas por tipo de activo, que proponen las habituales al dar de alta un activo.
- 2026-12-15 19:55 · Necesita una tabla nueva (datos/esquema) y una pantalla: espera la validación del propietario (caso b).
- 2026-12-15 20:34 · Maqueta v1 (https://claude.ai/artifact/Fsimqp5qhPdXw7RVbBdnV8, `sources/maquetas/Tareas/proconta-tareas.html`), pendiente de la revisión del propietario: pantalla Tareas, ventana de edición, agenda de Inicio y apartado «Tareas» en las tres fichas, con las opciones recomendadas de las preguntas abiertas.
- 2026-12-15 22:30 · Respuestas del propietario a la maqueta v1 (2026-12-15 22:28, «Ok»): entrada propia «Tareas» de primer nivel en el menú, apartado «Tareas» en las tres fichas y la siguiente periódica contada desde el vencimiento anterior.
- 2026-12-15 22:30 · Maqueta v2 (mismo enlace), pendiente del visto bueno del propietario: el tercero de una tarea se elige en una ventana modal de búsqueda rápida y no en un desplegable. Se abre al marcar «Tercero», con «Buscar…», con F4 o con Intro tras escribir parte del nombre o del NIF; busca mientras se escribe en los mismos datos que el buscador de Terceros y enseña nombre, nombre comercial, NIF, roles y población. Propuesta: ventana común en `ProConta.Terceros.UI` sobre `IBuscadorTerceros`, que Tareas es la primera en usar; los buscadores de proveedor (Compras) y de cliente (Ventas) y la ventana completa de vincular y fusionar fichas no cambian.
- 2026-12-15 22:33 · El propietario da el visto bueno a la maqueta v2 y amplía el encargo: el resto de selectores de terceros usan la nueva ventana de búsqueda. Sustituye lo dicho a las 22:30 de que Compras, Ventas y vincular y fusionar fichas no cambiaban; el detalle de la ventana y de las pantallas que la usan está en terceros/pantallas.
- 2026-12-15 23:35 · Hecho, pendiente de validar (rama claude/tareas-recordatorios, esquema 122): `src/ProConta.Tareas` (reglas y servicio) y `src/ProConta.Tareas.UI` (pantalla, ventana de edición y apartado de las fichas). Aplazar mueve solo esa vez: la siguiente periódica sale de la fecha que le tocaba, y si cae en el pasado se crea en la primera fecha futura. «Deshacer» deja la tarea como estaba tras marcarla, aplazarla o eliminarla. En los meses sin ese día (31, 29 de febrero) vence el último día. Sin acción de permiso nueva: las tareas las ve y las cambia todo operador con acceso a la sociedad. Pruebas en `tests/ProConta.Tareas.Tests`, `Fase4Tests` y `BajasFusionesAccessTests`.
- 2026-12-16 08:37 · Validado por el propietario («Probado. Puedes fusionar.»): el nodo deja de ser borrador y se fusiona la PR #403. Queda para una segunda fase, sin nodo propio, lo de las plantillas de tareas por tipo de activo.

## Requirements
- 2026-12-15 19:49 · El punto 7 es interesante y se podría hacer algo más genérico. Una task-list que puede estar vinculada o no a un activo y aprovechar el panel de Inicio como lugar de recordatorio. La propia tarea configura la antelación para pasar a ser aviso.
- 2026-12-15 19:50 · 1. Ok a los tres
- 2026-12-15 19:50 · 2. Segunda fase
- 2026-12-15 19:50 · Adelante como nuevo borrador
- 2026-12-15 19:55 · draft: Lista de tareas con vencimiento, antelación de aviso propia, vínculo opcional a un activo, tercero o contrato y repetición, con su pantalla, su aviso en Inicio y su apartado en la ficha del activo.
- 2026-12-15 19:55 · [answered 2026-12-15 22:30] question: ¿Dónde va la pantalla en el menú? (a) entrada propia de primer nivel «Tareas»; (b) dentro de Datos maestros. Recomendado: (a).
- 2026-12-15 19:55 · [answered 2026-12-15 22:30] question: ¿Las tareas vinculadas se ven también en la ficha del tercero y del contrato, o solo en la del activo? Recomendado: en las tres, con el mismo apartado.
- 2026-12-15 19:55 · [answered 2026-12-15 22:30] question: Al marcar como hecha una periódica, ¿la siguiente vence contando desde el vencimiento anterior o desde el día en que se hizo? Recomendado: desde el vencimiento anterior.
- 2026-12-15 22:28 · Ok. Lo único es que un desplegable para buscar un tercero no es lo más cómodo. Creo que necesitamos una ventana modal para búsqueda rápida de un tercero.
- 2026-12-15 22:28 · answer: dónde va en el menú → (a) entrada propia de primer nivel «Tareas»
- 2026-12-15 22:28 · answer: en qué fichas se ven → en las tres (activo, tercero y contrato)
- 2026-12-15 22:28 · answer: desde cuándo cuenta la siguiente periódica → desde el vencimiento anterior
- 2026-12-15 22:33 · Ok y aprovecha para que el resto de selectores de terceros usen la nueva pantalla de búsqueda.
- 2026-12-16 08:37 · Probado. Puedes fusionar.
