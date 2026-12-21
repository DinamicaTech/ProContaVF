---
title: Datos del modelo 347
depends_on: [implantacion/proceso-de-paso-a-produccion, contabilidad/modelos-tributarios]
threads:
  - 2026-11-16 09:45 · Proceso de paso a producción | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6wk4co8EFiPSGMv2WZnjZp
  - 2026-12-21 12:15 · Preparar los datos del modelo 347 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G99XxKUaEwQwNobFfLzFVz3
---
## Summary
Datos que hay que rellenar antes de presentar el 347 de 2026 (febrero de 2027). Sale del paso J del proceso de paso a producción. Son datos que rellena el propietario en el programa, sin cambios de código.
Hecho el 2026-12-21 sobre la BD de producción: los tres locales ya estaban completos; de los terceros sin NIF español solo uno pasa del umbral en 2026 y es un pasaporte; y se rellenó la dirección de los 15 terceros declarados que no tenían código postal (11 inquilinos con la de su piso y 4 proveedores por el propietario).
**Aceptación:** El 347 de 2026 se genera con los locales identificados y sin terceros españoles marcados como extranjeros por error.

## Decisions
- 2026-12-21 12:15 · Revisión sobre una copia de la BD de producción del 2026-12-21: los locales Palafox 8, Montflorit local y Eramprunya local ya tienen situación 1, referencia catastral (dígitos de control correctos) y dirección completa en Activos › Inmuebles para los modelos; no hay que rellenar nada. Los 37 terceros sin NIF español eran de 2025 y en su mayoría NIF sin letra, ya corregidos (esquema 123). En 2026 solo pasa de 3.005,06 € uno sin NIF español, un inquilino con pasaporte (10.494,65 €); los demás no llegan al umbral y Airbnb va marcado «no incluir en el 347».
- 2026-12-21 12:56 · El inquilino con pasaporte no tiene NIF español (propietario): queda fuera del 347 como extranjero, sin cambios en su ficha.
- 2026-12-21 12:56 · Código postal de los declarados (propietario): 15 terceros que pasan del umbral en 2026 tenían el código postal vacío o «Indef», y sin él el 347 no se genera. A los 11 inquilinos se les graba directamente en la BD de producción la dirección completa del piso o local que alquilan según sus facturas (dirección, código postal, población y provincia, con su línea en el historial del tercero, operador «proceso:Claude-347», y copia previa ProConta-antes-347-20261221.accdb); los 4 proveedores los actualizó el propietario. Grabado: 11 terceros actualizados.
- 2026-12-21 13:05 · Fusionado sin validación (caso a): solo documentación; los datos ya están en producción.

## Requirements
- 2026-12-17 09:30 · Vale, puedes abrir un draft para cada uno de los puntos de J ?
- 2026-12-17 09:40 · draft: Antes del 347 de 2026, rellenar la situación, la referencia catastral y la dirección de los locales Palafox 8, Montflorit y Eramprunya, y revisar los 37 terceros sin NIF español por si alguno lo es.
- 2026-12-21 12:56 · Ok al CP del piso que alquila. De paso, rellena directamente en la BD la dirección completa, no solo el CP.
