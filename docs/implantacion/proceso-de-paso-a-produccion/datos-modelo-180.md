---
title: Datos del modelo 180
depends_on: [implantacion/proceso-de-paso-a-produccion, contabilidad/modelos-tributarios]
threads:
  - 2026-11-16 09:45 · Proceso de paso a producción | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6wk4co8EFiPSGMv2WZnjZp
  - 2026-12-21 12:13 · Preparar los datos del modelo 180 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G7FCTs3X4EqUSN9dfkLYC6G
---
## Summary
Datos que hay que comprobar antes de presentar el 180 de 2026 (enero de 2027). Sale del paso J del proceso de paso a producción. Son datos que rellena el propietario en el programa, sin cambios de código.
Resuelto el 2026-12-21: en 2026 la sociedad no paga ningún alquiler con retención (es arrendadora, no arrendataria), así que no presenta el 180 y no hay datos que rellenar. Si algún año pasa a pagar un alquiler con retención, el propio modelo 180 bloquea y dice qué ficha completar (contabilidad/modelos-tributarios/modelo-180).
**Aceptación:** El 180 de 2026 se genera con cada inmueble arrendado identificado por su referencia catastral y dirección.

## Decisions
- 2026-12-21 12:22 · En 2026 no hay 180 (comprobado en producción, solo lectura, con el conector): la 6210000 «Arrendamientos y cánones» no tiene apuntes ni en 2025 ni en 2026; la 4751000 solo recoge nóminas, una factura de un profesional (AlbaTasies, 6231018, va al 111 y al 190) y la tasa turística; las 4751011 y 4751012 son retenciones de dividendos (193); no hay ningún 115 presentado. Las retenciones que practican los inquilinos de los locales van en el 180 de ellos; en los de la sociedad solo cuentan para el 347 y el certificado de rentas por inquilino, cuyos datos de los locales lleva datos-modelo-347. No se guarda borrador para años futuros porque el modelo ya avisa de lo que falta. Acordado con el propietario («Ok, adelante»).
- 2026-12-21 12:22 · Merged without validation (case a): solo documentación.

## Requirements
- 2026-12-17 09:30 · Vale, puedes abrir un draft para cada uno de los puntos de J ?
- 2026-12-17 09:40 · draft: Antes del 180 de 2026, comprobar que cada factura de alquiler con retención lleva el centro de coste del inmueble y que ese inmueble está en Activos con su situación, referencia catastral y dirección.
