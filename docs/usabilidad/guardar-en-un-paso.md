---
title: Guardar en un paso
status: draft
depends_on: [plataforma/ui-base, plataforma/contenedor, plataforma/atajos-de-teclado]
threads:
  - 2026-12-06 10:05 · Mejorar la usabilidad de facturas de compra | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHsjpJmvxktctD3g3xf6cp5
---
## Summary
Pendiente: que guardar un cambio sea un solo paso en todas las pantallas. Hoy el botón Guardar solo aparece cuando el campo cambiado pierde el foco, y Ctrl+G no guarda si el cursor sigue en ese campo, porque el programa solo recibe el valor al salir de él. Además, unas pantallas muestran Ctrl+G en su botón Guardar y otras no.
Valoración hecha en el hilo de compras (2026-12-06): la opción A (cada campo pasa su valor mientras se escribe, unos 1.200 campos) se descarta por riesgo alto: importes y fechas se reformatearían a mitad de escribir y algunos campos lanzarían búsquedas al teclear (NIF contra AEAT y VIES, cuenta inexistente que abre el buscador). La opción B, recomendada: Ctrl+G y Guardar recogen primero el campo en edición (cambio central); Guardar se ve y se activa desde la primera tecla; todos los botones Guardar muestran su tecla con el catálogo de atajos y Ctrl+G funciona también en los diálogos. Impacto: la plataforma, unas 15 pantallas con ficha y unos 10 diálogos; cambio mecánico de riesgo bajo-medio que toca código común.
**Aceptación:** en cualquier pantalla con ficha, cambiar un campo y pulsar Ctrl+G sin salir de él guarda el cambio; el botón Guardar se activa al teclear; todos los botones Guardar muestran «Ctrl+G»; Ctrl+G guarda también en los diálogos.

## Decisions
- 2026-12-06 10:30 · Creado como borrador desde el hilo «Mejorar la usabilidad de facturas de compra», con el OK del propietario (punto 4: «Ok, borrador aparte»).

## Requirements
- 2026-12-06 10:05 · No es del todo cómodo que el botón 'Guardar' solo aparezca con el lostfocus de un campo al hacer un cambio ya que para guardar un cambio he de hacer dos pasos. Esto probablemente implica un cambio de comportamiento global y necesito una valoración previa del impacto antes de hacer el cambio. Dentro de este cambio, incluiríamos la homogenización de Ctrl+G en guardar (algunas pantallas lo muestran en el botón y otras no)
- 2026-12-06 10:30 · draft: Guardar en un paso en todas las pantallas (opción B: Ctrl+G y Guardar recogen el campo en edición, Guardar activo desde la primera tecla) y Ctrl+G homogéneo en todos los botones Guardar y diálogos.
