---
title: Datos del modelo 200
depends_on: [implantacion/proceso-de-paso-a-produccion, contabilidad/modelos-tributarios]
status: draft
threads:
  - 2026-11-16 09:45 · Proceso de paso a producción | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6wk4co8EFiPSGMv2WZnjZp
  - 2026-12-21 12:50 · Preparar los datos del modelo 200 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GH6p1H2XwfzTzKm1BYZWwXa
---
## Summary
Datos que hay que rellenar antes de presentar el 200 de 2026 (julio de 2027). Sale del paso J del proceso de paso a producción. Son datos que rellena el propietario en el programa, sin cambios de código.
Hecho el 2026-12-21: plantilla media, opción del 0,7 % (sin marcar), cargos y titulares reales, códigos postales y NIF de los socios. Queda para 2027, y por eso sigue en borrador: la «Línea del 200» de cada ajuste del IS de 2026 (se calcula en el cierre), la aplicación del resultado de 2026 si hay dividendos (junta de 2027) y comprobar la aceptación cuando el programa tenga el diseño del 200 de 2026 que publica la AEAT.
**Aceptación:** El 200 de 2026 se genera sin pedir ninguna ficha por completar y cada ajuste del Impuesto sobre Sociedades va a su línea.

## Decisions
- 2026-12-21 12:50 · Datos rellenados por el propietario en producción y revisados en una copia de la BD contra el 200 de 2025 presentado por la gestoría: Ejercicios 2026 (y 2027) con plantilla media fija 1 y no fija 0; Cargos de la empresa con administrador, secretario y representante legal (poder del 28/07/2000, notaría «E V LANZAROT») y los dos socios como titulares reales con su fecha de nacimiento, nacionalidad y residencia ES; NIF y código postal de los socios en Terceros; valor nominal de la participación 10 € en Empresas (lo usa el acta de dividendos, no el 200).
- 2026-12-21 12:47 · La opción del 0,7 % para fines sociales (clave 00073) queda sin marcar en 2026, aunque la gestoría la marcó en el 200 de 2025 (decisión del propietario).
- 2026-12-21 12:50 · Pendiente para 2027: revisar la «Línea del 200» de cada ajuste del IS de 2026 en la pantalla del Impuesto sobre Sociedades, grabar la aplicación del resultado de 2026 si hay dividendos y generar el 200 de 2026 cuando el programa tenga su diseño (contabilidad/modelos-tributarios/modelo-200, «Cambio de ejercicio») para comprobar la aceptación.

## Requirements
- 2026-12-17 09:30 · Vale, puedes abrir un draft para cada uno de los puntos de J ?
- 2026-12-17 09:40 · draft: Antes del 200 de 2026, rellenar en Ejercicios › Impuesto sobre Sociedades la plantilla media y la opción del 0,7 %, los cargos y titulares reales con sus datos, el código postal de socios y administradores, la «Línea del 200» de cada ajuste y la aplicación del resultado si hay dividendos.
- 2026-12-21 12:47 · No, déjalo sin marcar.
