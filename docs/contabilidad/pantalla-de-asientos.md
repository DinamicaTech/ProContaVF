---
title: Pantalla de asientos
depends_on: [contabilidad/asientos, contabilidad/diario, contabilidad/mayor, contabilidad/pantallas, contabilidad/plantillas-asiento, datos/esquema, plataforma/contenedor, plataforma/ui-base]
status: draft
threads:
  - 2026-12-04 11:00 · Diseñar la pantalla de asientos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G3acSGWQor99cADVLVxpVB3
mockups:
  - 2026-12-04 10:25 · Pantalla de asientos | https://claude.ai/artifact/VE88MgdqtP94tFj61cfxFE | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G3acSGWQor99cADVLVxpVB3 | mockups/asientos.png
---
## Summary
Pantalla Contabilidad › Asientos para consultar y revisar los asientos del ejercicio de trabajo y del anterior con una fila por asiento (el Diario los enseña por apunte): vistas rápidas por fecha de grabación (hoy, ayer, esta semana, este mes) y «Para revisar», filtros por tipo, operador, fecha contable y fecha de grabación, agrupación por día de grabación, tipo o lote, y el asiento elegido debajo de la lista con sus apuntes, su origen y sus cambios.
Cada asiento lleva una marca de revisión (revisado, marcado para revisar o sin revisar) que guarda el motor de asientos. El menú contextual actúa sobre lo seleccionado y es el mismo, en lo que toca al origen, que el del Diario, el Mayor y la ventana «Ver asiento».
Maqueta v3: `sources/maquetas/Asientos/proconta-asientos.html`. Programada en la rama `claude/project-thread-ldwx83` (esquema 98): el núcleo sin pantalla en `src/ProConta.Contabilidad/ListaAsientos` (`CalculadoraAsientos` con las vistas, filtros, recuentos, agrupación y la fecha de Madrid; `ColumnasAsientos` y su exportación; `AnulacionAsiento`), la pantalla en `src/ProConta.Contabilidad.UI/ListaAsientos` (`PantallaListaAsientos`, `ListaAsientosVM`, `ModuloListaAsientos`) y la entrada Contabilidad › Asientos detrás del Diario. Lee con `FuenteDiarioAccess`, como el Diario, sin permiso propio (el Diario no lo tiene). Borrador: falta que el propietario la valide.
**Aceptación:** con una copia de la BD de pruebas, «Hoy» lista solo los asientos grabados ese día; un asiento manual marcado como revisado sale de «Sin revisar» y vuelve al modificarlo; un automático sin tocar no aparece en «Sin revisar»; «Marcar para revisar…» guarda su nota y lo lleva a «Marcados para revisar»; desde el asiento de una compra, de una venta y de un banco se abre el PDF de la factura y se salta a su pantalla o a la línea N43; «Anular…» graba el asiento inverso de un manual, cuadrado y con su motivo; «Eliminar…» solo se ofrece en manuales que el trimestre cerrado no impide.

## Decisions
- 2026-12-04 10:12 · Pantalla propia y no una vista más del Diario (propietario: maqueta primero «para ver si funcionalmente aporta lo suficiente como para tener entidad propia»; la da por buena al pedir cambios sobre ella y aprobar el desglose a las 10:57). El Diario es el libro por apunte, con edición rápida y punteo; Asientos es la lista por asiento para revisar lo trabajado. El nodo va en contabilidad/, junto al Diario, y no en la raíz como proponía el arranque del hilo.
- 2026-12-04 10:57 · Maqueta v3 (https://claude.ai/artifact/VE88MgdqtP94tFj61cfxFE, `sources/maquetas/Asientos/proconta-asientos.html`): vistas rápidas a la izquierda, lista en el centro y el asiento elegido debajo de la lista a todo el ancho (datos, apuntes y cambios en tres columnas); con varios seleccionados, resumen por tipo. Cabecera con las acciones generales («+ Nuevo asiento», «Exportar…», «Asientos borrados…», «Columnas…»); selección normal de Windows sin casillas.
- 2026-12-04 10:57 · Vistas rápidas, con su recuento. «Grabados» (por Asientos.FechaHoraCreacion): Hoy, Ayer, Esta semana (desde el lunes), Este mes y Todos. «Para revisar», solo con lo que no está revisado: Marcados para revisar, Modificados (cambiados después de grabarse), Corregidos a mano (CorregidoAMano), Fecha en otro trimestre (fecha contable de un trimestre anterior al día de grabación) y Manuales. «Revisión»: Sin revisar y Revisados.
- 2026-12-04 10:57 · Filtros: búsqueda (número, descripción, documento, subcuentas e importes), Tipo (los orígenes del Diario: Manual, Ventas, Compras, Bancos, Nóminas, ContaSol y Procesos, y dentro de Procesos el proceso concreto), Operador que lo grabó, fecha contable desde/hasta y fecha de grabación desde/hasta. «Agrupar»: sin agrupar, por día de grabación, por tipo o por lote, con subtotal; «ver el lote» filtra por los asientos del lote.
- 2026-12-04 10:57 · Marca de revisión (propietario 10:54, «1. Sí», «2. Sí»): la guarda el motor (contabilidad/asientos 2026-12-04 10:57). Menú contextual, con uno o varios asientos: «Marcar como revisado» (F4), «Marcar para revisar…» (nota opcional) y «Quitar la marca de revisión». Modificar un asiento revisado le quita el revisado. Los asientos automáticos que nadie ha tocado cuentan como revisados de entrada (no necesitan revisión): solo quedan «Sin revisar» los manuales y los automáticos modificados o corregidos a mano.
- 2026-12-04 10:57 · Menú contextual (propietario 10:54 y 10:57): «Ver el asiento», «Modificar el asiento…», «Usar como base de uno nuevo…»; la revisión; según el tipo, «Ver la factura de compra» e «Ir a la factura de compra», «Ver la factura de venta» e «Ir a la factura de venta», «Ir a la línea N43», «Ir a la importación de nóminas» e «Ir al proceso»; «Ver en el Diario», «Ver los demás asientos del lote», «Copiar»; «Anular…» y «Eliminar…». Solo se enseñan las opciones de origen del tipo del asiento. Las mismas opciones de origen sustituyen a «Abrir el origen», «Ver la factura» y «Ver la línea N43» en el Diario, el Mayor y la ventana «Ver asiento».
- 2026-12-04 10:57 · «Anular…»: solo asientos manuales; crea el asiento inverso con la plantilla «Anular asiento» (contabilidad/plantillas-asiento), pidiendo fecha y motivo. «Eliminar…»: solo asientos manuales y con la regla del Diario (contabilidad/diario 2026-11-14 21:50): un manual de un trimestre cerrado se elimina si no toca cuentas fiscales (propietario 10:57, «Dejarlo»).
- 2026-12-04 10:57 · Fusión: caso (b), espera la validación del propietario (pantalla y esquema nuevos).

## Requirements
- 2026-12-04 10:05 · Plantear una pantalla de Asientos en la que poder consultar y trabajar con asientos. Algunos filtros  de utilidad pueden ser 'Asientos creados hoy' , 'ayer', 'esta semana', por fecha, por tipo de asiento ...
- 2026-12-04 10:05 · Puedes diseñar una maqueta para revisarlo ?
- 2026-12-04 10:12 · Haz primero una maqueta de una pantalla nueva para ver si funcionalmente aporta lo suficiente como para tener entidad propia.
- 2026-12-04 10:20 · La composición no me acaba de convencer, quizá la pastilla de Asiento puede ir debajo de la de lista de asientos.
- 2026-12-04 10:20 · La opción 'para revisar' es buena idea, pero cómo marco un asiento como revisado (o como pendiente de revisar) ?
- 2026-12-04 10:54 · answer: ¿modificar un asiento revisado le quita el revisado? → Sí
- 2026-12-04 10:54 · answer: ¿los automáticos sin tocar cuentan como revisados de entrada? → Sí
- 2026-12-04 10:54 · En el contextual (de aquí y de la pantalla de diario): Ver factura de compra (cuando sea un asiento de compra)
- 2026-12-04 10:54 · Ver factura de venta
- 2026-12-04 10:54 · Ir a la factura de compra (abre la pantalla de facturas recibidas y se posiciona en esta)
- 2026-12-04 10:54 · Ir a la factura de venta
- 2026-12-04 10:54 · Ir a la línea N43
- 2026-12-04 10:54 · Anular (crea un asiento inverso). Solo aplicable a asientos manuales
- 2026-12-04 10:54 · Eliminar. Solo asientos manuales de un trimestre no cerrado
- 2026-12-04 10:57 · answer: ¿se mantienen «Ir a la importación de nóminas» e «Ir al proceso»? → Ok a nóminas
- 2026-12-04 10:57 · answer: ¿el menú nuevo va también en el Mayor y en la ventana «Ver asiento»? → Sí
- 2026-12-04 10:57 · answer: Eliminar un manual de un trimestre cerrado sin cuentas fiscales, ¿se deja como hoy o se prohíbe? → Dejarlo
