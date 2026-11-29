---
title: Usabilidad
depends_on: [plataforma/ui-base, plataforma/atajos-de-teclado]
threads:
  - 2026-11-29 09:52 · Exportar cualquier tabla a Excel con F11 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G8o9PtkJg83TXMnMV2YvTwy
  - 2026-11-29 09:36 · Crear el nodo de usabilidad | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHe8xHjEg5C9poabFfre1z1
---
## Summary
Mejoras de usabilidad de ProConta, tanto transversales (comunes a todas las pantallas: navegación, teclado, selección, mensajes, tamaño de campos) como de pantallas concretas. Recoge las peticiones, las prioriza y sigue su estado.
Lo transversal se resuelve aquí, apoyándose en la base visual (`plataforma/ui-base`) y en el criterio de UI de las reglas globales (menú contextual solo para acciones sobre los seleccionados, acciones generales en la cabecera, Guardar y Cancelar al pie, selección múltiple por casilla); lo específico de una pantalla se deriva al nodo de esa pantalla.
Primera mejora hecha y validada por el propietario (2026-11-29 10:08): F11 exporta a Excel cualquier tabla del programa (la tabla común y los DataGrid simples de procesos y diálogos), lo guarda en Documentos\ProContaVF\Exportaciones y lo abre, con importes, fechas y porcentajes como valores que Excel suma y filtra. Código en `src/ProConta.UI.Base/Tablas` (`ExportacionTablas`, `ExportadorExcel`).
**Aceptación (F11):** F11 exporta desde cualquier tabla de cualquier pantalla; en el Excel los importes se suman con Autosuma y tienen formato de moneda, las fechas se filtran por mes; el menú de la cabecera de la tabla muestra «F11».

## Decisions
- 2026-11-29 09:35 · Nodo creado en la raíz a petición del propietario (opción 1 del hilo «Crear el nodo de usabilidad»), en lugar de `plataforma/usabilidad` o de llevarlo en `plataforma/ui-base`. Reparto: las mejoras transversales se hacen desde este nodo; las de una pantalla concreta se anotan en el nodo de esa pantalla con una línea «Derived from usabilidad: …», para que cada pantalla conserve en un solo sitio todo lo suyo.
- 2026-11-29 09:48 · Validado por el propietario: el nodo deja de ser borrador.
- 2026-11-29 09:52 · Exportar a Excel con F11 (hilo «Exportar cualquier tabla a Excel con F11»), acordado con el propietario (respuestas 09:51):
  - F11 es la operativa `Tabla.ExportarExcel` del futuro catálogo de plataforma/atajos-de-teclado; hasta que exista el catálogo, la tecla está fija en el código (`ExportacionTablas.Tecla`) y se muestra en el menú de la cabecera de la tabla común («Exportar a Excel · F11»).
  - Un único punto de escucha para todas las ventanas: F11 exporta la tabla que tiene el foco; si el foco no está en una tabla, la única tabla visible de la ventana; con varias, la barra de estado pide hacer clic en la que se quiere exportar. Vale para la tabla común (`TablaProConta`) y para cualquier DataGrid simple, sin tocar las pantallas.
  - Se exportan todas las filas de la vista (lo filtrado), aunque haya filas seleccionadas, con las columnas visibles en su orden. El libro se guarda sin preguntar en Documentos\ProContaVF\Exportaciones como «<título de la pantalla>_<aaaammdd-hhmmss>.xlsx» y se abre en Excel; el resultado sale en la barra de estado. «Exportar a Excel» del menú de la cabecera hace lo mismo (antes preguntaba dónde guardar).
  - Importes, fechas y porcentajes van como valores: importe con el formato de moneda euro de Excel (`#,##0.00 [$€-C0A]`), fecha como fecha, porcentaje con formato %. Si la columna muestra un texto ya formateado y ordena por un número o una fecha (SortMemberPath), se exporta ese valor. Como red de seguridad, un texto con forma de importe («1.234,56 €»), porcentaje («21 %») o fecha («05/11/2026») se convierte al exportar; cualquier otro texto (códigos de cuenta, NIF) se queda como texto.
- 2026-11-29 10:08 · Validado por el propietario (exportación a Excel con F11, PR #192).

## Requirements
- 2026-11-29 09:34 · Este nodo gestionará todas las mejoras transversales o específicas de usabilidad de ProConta
- 2026-11-29 09:48 · Ya puedes quitar el 'Draft' del nodo de usabilidad
- 2026-11-29 09:48 · Exportación de tablas a Excel.
- 2026-11-29 09:48 · 1- Que todas las tablas puedan ser exportadas a Excel con F11 (para no tener que añadir un botón de exportar en todas las pantallas). Este F11 es configurable con el nodo de Accesos directos
- 2026-11-29 09:48 · 2- La exportación de monedas a Excel no va muy fina ya que se exporta con ' €' y eso es algo que Excel no reconoce
- 2026-11-29 09:51 · answer: ¿qué hace F11 con el fichero? → A (guardarlo directamente en Documentos\ProContaVF\Exportaciones con el nombre de la pantalla y la fecha, y abrirlo en Excel)
- 2026-11-29 09:51 · answer: ¿con filas seleccionadas se exportan solo esas? → Todo (siempre todo lo filtrado)
- 2026-11-29 09:51 · answer: ¿red de seguridad que convierte textos con forma de importe, porcentaje o fecha? → Ok
