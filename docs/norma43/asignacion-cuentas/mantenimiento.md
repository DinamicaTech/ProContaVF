---
title: Mantenimiento de palabras clave bancarias
status: draft
depends_on: [norma43/asignacion-cuentas, norma43/pantallas, norma43/movimientos-similares, plataforma/mantenimiento]
threads:
  - 2026-12-07 11:52 · Guardar y aplicar una palabra clave | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G4TNWZRVv8VMnZG7wB6yq5c
mockups:
  - 2026-12-07 11:52 · Palabras clave bancarias | https://claude.ai/artifact/5amoHFHqw8SB46FU6Pohjh | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G4TNWZRVv8VMnZG7wB6yq5c | mockups/palabras-clave-bancarias.png
---
## Summary
Pantalla para consultar y mantener todas las palabras clave bancarias de la sociedad (PalabrasClaveBancarias), que hasta ahora solo se veían desde una línea con Ctrl+K. Va en Parámetros y tablas › Bancos › «Palabras clave bancarias» (se encuentra buscando «clave» o «N43»). Lista con la palabra clave y la segunda, banco, movimientos, cuenta, líneas asignadas, líneas sin cuenta y con otra cuenta en que encaja, % de variabilidad (cuánto difieren entre sí los conceptos de las líneas asignadas, con la medida de norma43/movimientos-similares; en ámbar desde el 40 %), último uso y estado; vistas rápidas (Variabilidad alta, Se solapan con otra, Sin usar, Sin cuenta, Desactivadas); ficha con los conceptos agrupados y los que se salen del patrón; acciones sobre lo seleccionado en el menú contextual (ver las líneas asignadas o las que encaja, corregir con el recuento al teclear, aplicar a las pendientes, desactivar, borrar si no ha asignado nada) y «Aplicar a las pendientes…» en la cabecera. Maqueta v1 (`sources/maquetas/PalabrasClave/proconta-palabras-clave.html`), pendiente de la revisión del propietario; sin programar.
**Aceptación:** la pantalla lista todas las palabras clave de la sociedad con sus líneas asignadas, las que encajan sin cuenta y con otra cuenta y su % de variabilidad; «Ver las líneas» abre Líneas N43 filtrada por ellas; corregir, desactivar y borrar funcionan desde el contextual y borrar solo se permite si no ha asignado ninguna línea; tras corregir o aplicar se sigue el flujo de norma43/asignacion-cuentas/guardar-y-aplicar (pregunta y lista previa con Cancelar).

## Decisions
- 2026-12-07 11:52 · Creado como borrador en el hilo «Guardar y aplicar una palabra clave» (propietario 11:40 y 11:46, «2. Ok»). Decidido: variabilidad por el texto de los conceptos (Q5 a), en Parámetros y tablas con palabras de búsqueda «clave» y «N43» y acceso desde Líneas N43 (Q6 a), y se hace en el mismo hilo que guardar-y-aplicar, empezando por la maqueta (Q7 b).
- 2026-12-07 11:52 · Maqueta v1 publicada (artifact https://claude.ai/artifact/5amoHFHqw8SB46FU6Pohjh, copia en `sources/maquetas/PalabrasClave/`): incluye también el diálogo de Líneas N43 con el recuento al guardar, la pregunta de cuatro opciones y las listas previas de guardar-y-aplicar. Supuestos que el propietario tiene que confirmar: «Corregir…» deja escribir el texto de la palabra clave a mano (aquí no hay concepto del que seleccionarlo), con el recuento en vivo; una palabra que ya asignó líneas no se borra, se desactiva; el % de variabilidad es 100 menos la similitud media de los conceptos asignados con el más habitual.

## Requirements
- 2026-12-07 11:40 · No encuentro una pantalla en configuración para poder consultar todas las palabras clave de N43 (he buscado por 'clave'). Si no existe, la necesitaremos para poder hacer mantenimiento. Esta pantalla ha de indicar el número de líneas afectadas (y poderlas consultar), el % de variabilidad de líneas (cómo de homogéneas son las lineas con esa palabra clave asignada) -> Un % algo alto puede ser un buen aviso de una palabra demasiado genérica, poder eliminar, modificar, etc.
- 2026-12-07 11:40 · Necesitaré una maqueta de esta pantalla
- 2026-12-07 11:46 · 2. Ok
- 2026-12-07 11:46 · answer: Q5 cómo medir la variabilidad → a (por el texto de los conceptos)
- 2026-12-07 11:46 · answer: Q6 dónde va la pantalla → a (Parámetros y tablas)
- 2026-12-07 11:46 · answer: Q7 cómo repartirlo → b (las dos partes en este hilo, primero la maqueta)
