---
title: Datos comunes de los modelos
depends_on: [implantacion/proceso-de-paso-a-produccion, contabilidad/modelos-tributarios]
threads:
  - 2026-11-16 09:45 · Proceso de paso a producción | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6wk4co8EFiPSGMv2WZnjZp
  - 2026-12-21 12:25 · Completar teléfono y CNAE de la empresa | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GFowUYe6RAL6SunRsUVvvQs
---
## Summary
Rellenar los datos de la sociedad que piden todos los modelos tributarios. Sale del paso J del proceso de paso a producción. Son datos que rellena el propietario en el programa, sin cambios de código. Hecho: la sociedad 002 de producción tiene el CNAE 6820 (el de los 200 y 202 presentados) y el teléfono en Parámetros y tablas › Empresas.
**Aceptación:** Empresas tiene el teléfono y el CNAE de la sociedad, y ningún modelo se para por faltar alguno de los dos.

## Decisions
- 2026-12-21 12:25 · Sin cambios de código: los campos «CNAE de la actividad principal» (Sociedades.Cnae, esquema 72) y «Teléfono» (Sociedades.Telefono) ya existen en Parámetros y tablas › Empresas y los leen el 200, el 202, el 390 y las informativas (347, 349, 193). El propietario comprobó (captura del 2026-12-21) que en producción la sociedad 002 ya los tiene rellenos: CNAE 6820, que coincide con el del 200 de 2025 y el 202 del 1P de 2026 presentados por la gestoría, y su teléfono. Se cierra la tarea.
- 2026-12-21 12:25 · Merged without validation (case a): solo documentación.

## Requirements
- 2026-12-17 09:30 · Vale, puedes abrir un draft para cada uno de los puntos de J ?
- 2026-12-17 09:40 · draft: Rellenar en Empresas el teléfono y el CNAE de la sociedad, que piden todos los modelos (también el 202).
