---
title: Mantenimiento de centros de coste
status: draft
depends_on: [datos/esquema, plataforma/contenedor, seguridad/permisos, activos]
threads:
  - 2026-11-28 20:02 · Añadir cuentas bancarias como activos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GS8chqJSgF5js1bFXGhQYta
  - 2026-11-30 10:03 · Maquetar el mantenimiento de centros de coste | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GFVJtmMUSEUerbeuqsgZ6SW
---
## Summary
Borrador en curso: pantalla Datos maestros › Centros de coste para crear, editar, mover, dar de baja, reactivar y eliminar los centros de coste de la sociedad, también los raíz. Maqueta v2 aceptada por el propietario el 2026-11-30 (`sources/maquetas/CentrosCoste/proconta-centros-coste.html`): árbol con código, nombre, actividad de IVA (propia o heredada), imputable, apuntes, activos y estado; ficha del centro seleccionado a la derecha con Guardar y Cancelar al pie; «Nuevo centro…» en la cabecera y el resto en el menú contextual sobre lo seleccionado. Al mover se recodifica con el prefijo del nuevo padre. El código pasa a ser único en la sociedad (cambio de esquema). Falta programarlo y validarlo.

## Decisions
- 2026-11-29 09:22 · Creado como borrador hijo de contabilidad/centros-coste a petición del propietario, desde el hilo de las cuentas corrientes como activos (no se podía crear el centro raíz «5 BANCOS» para los bancos).

- 2026-11-30 10:16 · Maqueta v2 (artifact https://claude.ai/artifact/TMXdRKfj6wzu1z75LMygvf, copia en `sources/maquetas/CentrosCoste/proconta-centros-coste.html`), aceptada por el propietario con las recomendaciones 1 a 7 (2026-11-30 10:14 y 10:15):
  1. Entrada «Centros de coste» en Datos maestros, junto a Activos, con permiso propio que, sin grupos, sigue al de editar Parámetros y tablas.
  2. Mover un centro a otro padre («Cambiar…» en la ficha o «Mover a otro padre…» en el menú) enseña antes la ruta y la actividad de IVA de antes y de después de toda la rama y propone recodificar con el prefijo del nuevo padre (43 → 51, sus hijos 431 → 511), desmarcable. Apuntes, activos y facturas guardan el centro por su Id, así que no se rompe nada; en Activos y en el Mayor se ve el código nuevo.
  3. El código es único en toda la sociedad (índice IdSociedad + Codigo), no solo la ruta, para que un código no signifique dos centros en el Mayor, el Diario, Activos y los selectores, que muestran «código · nombre». Al crear, el código propuesto es el siguiente libre con el prefijo del padre (raíz: 1, 2, 3…).
  4. Los hermanos se ordenan solos por código (RutaOrden recalculada); no hay orden manual.
  5. Dar de baja desactiva el centro con todos sus hijos; apuntes y facturas ya grabados lo conservan y los selectores dejan de ofrecerlo. No se permite si un activo en uso lleva alguno de esos centros (se ofrece ver sus activos). Si es el centro por defecto de subcuentas, conceptos o proveedores, en el mismo diálogo se elige por cuál se sustituye o si se deja vacío. Reactivar un centro reactiva también sus padres de baja.
  6. Eliminar del todo solo un centro sin hijos que nunca se ha usado (sin apuntes, activos, facturas, líneas, programadas, conceptos, subcuentas ni proveedores con él); los demás, solo baja.
  7. Cambiar la actividad de IVA de un centro, o moverlo bajo otro con otra actividad, solo afecta a lo que se grabe después: nada contabilizado se recalcula; se avisa antes de guardar. Quitar la marca de imputable a un centro con apuntes avisa de que dejará de poder elegirse.
  8. No hay arrastrar para mover (propietario: «ya funciona bien con el botón de cambiar de padre»).
  La ficha enseña además dónde se usa el centro: apuntes de todos los ejercicios, activos, conceptos de factura, subcuentas con él por defecto, facturas de compra y venta, programadas y centros hijos.

## Requirements
- 2026-11-29 09:22 · Sí, crea un nuevo borrador para poder gestionar centros de coste, no tiene mucho sentido no dejar que se puedan crear ni editar.
- 2026-11-29 09:22 · draft: Crear la pantalla de mantenimiento de centros de coste de la sociedad (árbol con código, nombre, actividad de IVA, imputable y activo): dar de alta centros raíz e hijos, editar nombre, código, padre, actividad de IVA y marcas, y dar de baja (desactivar) los que no se usen, sin romper la ruta jerárquica ni los apuntes, activos, conceptos y facturas que ya los llevan; botón «Nuevo centro…» en la cabecera y menú contextual solo sobre lo marcado, según las reglas de UI. Hecho cuando en una copia de pruebas se pueda crear el centro raíz «5 BANCOS», mover bajo él el centro de una cuenta corriente y ver el cambio en el listado de activos y en el Mayor.
- 2026-11-30 10:03 · ¿Puedes hacer primero una maqueta para validarla?
- 2026-11-30 10:14 · 1. Ok 2. Ok 3. Dame más datos sobre 4/43 4. Ok 5. Ok 6. Ok 7. Ok 8. No hace falta, ya funciona bien con el botón de cambiar de padre.
- 2026-11-30 10:15 · Ok. Actualmente diría que no hay códigos repetidos.
- 2026-11-30 10:16 · Adelante
