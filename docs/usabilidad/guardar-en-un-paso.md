---
title: Guardar en un paso
status: draft
depends_on: [plataforma/ui-base, plataforma/contenedor, plataforma/atajos-de-teclado, compras/pantallas, terceros/pantallas, plataforma/mantenimiento]
threads:
  - 2026-12-06 10:05 · Mejorar la usabilidad de facturas de compra | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHsjpJmvxktctD3g3xf6cp5
  - 2026-12-07 11:18 · Guardar en un paso en todas las pantallas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GBj4xQbv9pfqco3aST7Fmze
---
## Summary
Guardar un cambio es un solo paso en todas las pantallas (opción B del hilo de compras, opciones «a» del debate del 2026-12-07). Un detector común (UI.Base, `EdicionCampos`) se entera de la primera tecla en un campo de texto cuyo valor aún no ha pasado al programa (los campos pasan su valor al salir de ellos) y se lo dice a la pantalla (`IEdicionEnCurso.CampoEnEdicion`), que lo cuenta como cambio pendiente: Guardar aparece o se activa al momento y la pestaña enseña su punto. Si al salir el valor no ha cambiado, se apaga.
Ctrl+G y toda tecla de guardar («Guardar y exportar»…) recogen antes el campo en edición, y la fila de una tabla en edición, como si se saliera de él; si el campo no acepta su valor, no se guarda y la barra de estado dice qué corregir. Con el ratón, el botón ya lo recogía al quitarle el foco. Cerrar la pestaña, cerrar todas o salir también recogen el campo antes del aviso de cambios.
Los diálogos cuyo botón principal es de guardar lo marcan como `BotonGuardar` de `DialogoProConta`: Ctrl+G lo pulsa tras recoger el campo y su ayuda enseña la tecla; Enter recoge el campo antes de aceptar. Son 12 diálogos y la ventana de contraseña.
Pantallas con campos que pasan su valor al salir y ahora activan Guardar con la primera tecla: Facturas recibidas (en una contabilizada, un campo que toca el asiento enseña «Guardar y re-exportar» desde la primera tecla; las notas no), editor de facturas de venta, asiento manual, plantillas de asiento (los datos del ejemplo no cuentan), ficha de activo y ficha de tercero. El resto de fichas (Ventas, Diario, Plan de cuentas, Centros de coste, Parámetros y tablas…) ya pasaba cada tecla y no cambia.
Pies homogéneos: «Cancelar» y luego «Guardar» abajo a la derecha, con la tecla Guardar del catálogo de atajos en la ayuda (sigue la tecla si el operador la cambia). Terceros, Parámetros y tablas, Reglas de venta y el editor de facturas pasan de «Descartar» a «Cancelar».
**Aceptación:** en cualquier pantalla con ficha, cambiar un campo y pulsar Ctrl+G sin salir de él guarda el cambio; el botón Guardar se activa al teclear; todos los botones Guardar muestran «Ctrl+G»; Ctrl+G guarda también en los diálogos.

## Decisions
- 2026-12-06 10:30 · Creado como borrador desde el hilo «Mejorar la usabilidad de facturas de compra», con el OK del propietario (punto 4: «Ok, borrador aparte»).
- 2026-12-07 10:55 · Opciones elegidas por el propietario («todo a»): (1) un detector común marca el campo en edición y la pantalla lo cuenta como cambio, en lugar de dejar Guardar siempre activo; (2) si al recoger el campo este pide algo o no acepta su valor, no se guarda y se queda en él; (3) Ctrl+G solo en los diálogos cuyo botón principal es de guardar (Enter ya acepta los demás); (4) la tecla en la ayuda de todos los Guardar, tomada del catálogo, y los pies con «Cancelar» y luego «Guardar» a la derecha, con el mismo nombre en todas las pantallas.
- 2026-12-07 11:18 · El campo en edición se detecta por el enlace «sucio» del texto (valor escrito que aún no ha pasado), no por cada tecla: así no cuentan los cambios que hace el programa ni los campos que ya pasan cada tecla. Cada pantalla decide qué campos no cuentan (el ejemplo de las plantillas; en compras, las notas no tocan el asiento).
- 2026-12-07 11:18 · Las teclas de guardar se reconocen por su operativa: `Contenedor.Guardar` y toda operativa cuyo id contiene «.Guardar» (`EscuchaAtajos.EsDeGuardar`). Una operativa nueva de guardar recoge el campo sola si sigue ese nombre.

## Requirements
- 2026-12-06 10:05 · No es del todo cómodo que el botón 'Guardar' solo aparezca con el lostfocus de un campo al hacer un cambio ya que para guardar un cambio he de hacer dos pasos. Esto probablemente implica un cambio de comportamiento global y necesito una valoración previa del impacto antes de hacer el cambio. Dentro de este cambio, incluiríamos la homogenización de Ctrl+G en guardar (algunas pantallas lo muestran en el botón y otras no)
- 2026-12-06 10:30 · draft: Guardar en un paso en todas las pantallas (opción B: Ctrl+G y Guardar recogen el campo en edición, Guardar activo desde la primera tecla) y Ctrl+G homogéneo en todos los botones Guardar y diálogos.
- 2026-12-07 10:50 · Primero debatimos opciones
- 2026-12-07 10:55 · todo a. No hay ninguna PR abierta por lo que tienes vía libre.
