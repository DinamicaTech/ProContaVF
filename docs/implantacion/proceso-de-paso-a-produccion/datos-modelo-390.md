---
title: Datos del modelo 390
depends_on: [implantacion/proceso-de-paso-a-produccion, contabilidad/modelos-tributarios]
threads:
  - 2026-11-16 09:45 · Proceso de paso a producción | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6wk4co8EFiPSGMv2WZnjZp
  - 2026-12-21 13:10 · Preparar los datos del modelo 390 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GME4Y797PfgFoDPL9zNyGqT
---
## Summary
Datos que hay que rellenar antes de presentar el 390 de 2026 (enero de 2027). Sale del paso J del proceso de paso a producción. Son datos que rellena el propietario en el programa, sin cambios de código.
Hecho el 2026-12-21 sobre la BD de producción: las actividades ya tenían clave, epígrafe y orden, y el representante legal estaba dado de alta; el propietario corrigió los epígrafes con punto (861.1 → 8611, 861.2 → 8612) y la notaría (J V LANZAROT).
**Aceptación:** El 390 de 2026 se genera sin pedir ninguna ficha por completar.

## Decisions
- 2026-12-21 13:02 · Revisión sobre una copia de la BD de producción del 2026-12-21: Actividades ya tiene clave del 390, epígrafe y orden (Viviendas A01 orden 1, Locales A01 orden 2, Turístico A01 orden 3, General A03 845 orden 4, Servicios informáticos A03 845 orden 6; ETFs y Fondos de capital riesgo sin clave); la empresa tiene CNAE 6820, que es el que usa la prorrata, así que el CNAE de cada actividad no hace falta. General conserva de momento su clave, epígrafe y CNAE (propietario). En Cargos de la empresa, el propietario figura como representante legal con su NIF actual y poder del 28/07/2000. Los datos estadísticos salen en tres líneas: A01 8611 (Viviendas y Turístico), A01 8612 (Locales) y A03 845 (General y Servicios informáticos).
- 2026-12-21 13:05 · El propietario corrigió en producción los epígrafes «861.1» y «861.2» a 8611 y 8612 (el fichero del 390 solo admite 4 caracteres en el epígrafe) y la notaría de sus cargos, de «E V LANZAROT» a «J V LANZAROT», como en el 390 de 2025. Comprobado en una copia nueva de la BD a las 13:07.
- 2026-12-21 13:10 · Fusionado sin validación (caso a): solo documentación; los datos ya están en producción.

## Requirements
- 2026-12-17 09:30 · Vale, puedes abrir un draft para cada uno de los puntos de J ?
- 2026-12-17 09:40 · draft: Antes del 390 de 2026, rellenar en Actividades la clave del 390, el epígrafe IAE y el CNAE de cada actividad, y en Cargos de la empresa el representante legal con la fecha del poder y la notaría.
