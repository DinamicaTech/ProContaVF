---
title: Tareas y recordatorios
status: draft
depends_on: [pantalla-de-inicio, activos, terceros/tercero, facturacion/contratos, documentos, datos/esquema, plataforma/contenedor]
threads:
  - 2026-12-15 19:55 · Proponer funcionalidades que faltan | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc
  - 2026-12-15 20:34 · Tareas y recordatorios | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GCYPpbED7j9y5J3SKko6qoc
mockups:
  - 2026-12-15 20:34 · Tareas (v1) | https://claude.ai/artifact/Fsimqp5qhPdXw7RVbBdnV8 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GCYPpbED7j9y5J3SKko6qoc | mockups/tareas.png
---
## Summary
Lista de tareas de la sociedad, que apunta el operador, con su fecha de vencimiento y su propia antelación de aviso: hasta que entra en ese plazo la tarea solo está en la lista; desde entonces sale en la pantalla de inicio como aviso, y destacada si ya ha vencido. Cada tarea puede ir suelta o vinculada a un activo, a un tercero o a un contrato, puede repetirse (al marcarla como hecha, la periódica crea la siguiente) y puede llevar un documento del gestor documental. Sirve, entre otras cosas, para los vencimientos de cada inmueble (seguros, certificado energético, cédula, licencia turística, revisiones) y de los vehículos (ITV).
Pantalla «Tareas» con la lista, filtros por estado y por vínculo y las acciones sobre la selección en el menú contextual (hecha, aplazar, editar, eliminar); las tareas en plazo de aviso se ven en la agenda de Inicio y las de cada activo, en su ficha. Fuera de este nodo: asignar tareas a otros operadores, avisar por correo y generar tareas solas desde los procesos contables o los plazos fiscales, que ya cubren la agenda y la salud de Inicio. Las plantillas de tareas por tipo de activo quedan para una segunda fase.
Pendiente: la maqueta v1 espera la revisión del propietario; no hay nada programado.
**Aceptación:** una tarea con vencimiento dentro de 40 días y antelación de 30 no sale en Inicio hoy y sale dentro de 10 días (con la fecha del reloj de pruebas); una vencida sale destacada; al marcar como hecha una tarea anual desaparece de Inicio y queda creada la del año siguiente con la misma antelación y el mismo vínculo; una tarea vinculada a un activo se ve en la ficha de ese activo y no en la de otro; una tarea sin vínculo se ve en la lista y en Inicio.

## Decisions
- 2026-12-15 19:55 · Creado como borrador de primer nivel, con el OK del propietario (2026-12-15 19:50), desde la revisión de funcionalidades que faltan (la propuesta 7, «vencimientos por inmueble», generalizada por el propietario a una lista de tareas).
- 2026-12-15 19:55 · La tarea: título, notas, fecha de vencimiento, antelación de aviso en días (propia de cada tarea), vínculo opcional, repetición opcional (ninguna, anual o cada N meses), documento opcional y estado (pendiente, hecha con su fecha). Es de una sociedad y no de un ejercicio: una tarea sigue viva al cambiar de año.
- 2026-12-15 19:55 · Vínculo (propietario, 2026-12-15 19:50): a un activo, a un tercero o a un contrato, o ninguno.
- 2026-12-15 19:55 · Aviso: una tarea pendiente pasa a aviso cuando faltan para su vencimiento los días de su antelación o menos; sale en la agenda de Inicio (pantalla-de-inicio) y, vencida, destacada. No se puede silenciar: se marca como hecha o se aplaza cambiando su fecha.
- 2026-12-15 19:55 · Segunda fase (propietario, 2026-12-15 19:50): plantillas de tareas por tipo de activo, que proponen las habituales al dar de alta un activo.
- 2026-12-15 19:55 · Necesita una tabla nueva (datos/esquema) y una pantalla: espera la validación del propietario (caso b).
- 2026-12-15 20:34 · Maqueta v1 (https://claude.ai/artifact/Fsimqp5qhPdXw7RVbBdnV8, `sources/maquetas/Tareas/proconta-tareas.html`), pendiente de la revisión del propietario: pantalla Tareas, ventana de edición, agenda de Inicio y apartado «Tareas» en las tres fichas, con las opciones recomendadas de las preguntas abiertas.

## Requirements
- 2026-12-15 19:49 · El punto 7 es interesante y se podría hacer algo más genérico. Una task-list que puede estar vinculada o no a un activo y aprovechar el panel de Inicio como lugar de recordatorio. La propia tarea configura la antelación para pasar a ser aviso.
- 2026-12-15 19:50 · 1. Ok a los tres
- 2026-12-15 19:50 · 2. Segunda fase
- 2026-12-15 19:50 · Adelante como nuevo borrador
- 2026-12-15 19:55 · draft: Lista de tareas con vencimiento, antelación de aviso propia, vínculo opcional a un activo, tercero o contrato y repetición, con su pantalla, su aviso en Inicio y su apartado en la ficha del activo.
- 2026-12-15 19:55 · question: ¿Dónde va la pantalla en el menú? (a) entrada propia de primer nivel «Tareas»; (b) dentro de Datos maestros. Recomendado: (a).
- 2026-12-15 19:55 · question: ¿Las tareas vinculadas se ven también en la ficha del tercero y del contrato, o solo en la del activo? Recomendado: en las tres, con el mismo apartado.
- 2026-12-15 19:55 · question: Al marcar como hecha una periódica, ¿la siguiente vence contando desde el vencimiento anterior o desde el día en que se hizo? Recomendado: desde el vencimiento anterior.
