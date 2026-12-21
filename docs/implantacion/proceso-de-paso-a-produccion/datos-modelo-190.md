---
title: Datos del modelo 190
depends_on: [implantacion/proceso-de-paso-a-produccion, contabilidad/modelos-tributarios, contabilidad/modelos-tributarios/modelo-190]
threads:
  - 2026-11-16 09:45 · Proceso de paso a producción | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6wk4co8EFiPSGMv2WZnjZp
  - 2026-12-21 12:50 · Preparar los datos del modelo 190 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GYX6KTpFLphdSk9TBVgGErw
---
## Summary
Datos que hay que rellenar antes de presentar el 190 de 2026 (enero de 2027). Sale del paso J del proceso de paso a producción. Son datos que rellena el propietario en el programa, sin cambios de código, salvo el arreglo de la lista de empleados y de la etiqueta de la subclave 04 (contabilidad/modelos-tributarios/modelo-190 2026-12-21 12:50).
Estado (2026-12-21): el propietario ha rellenado los datos de los empleados y sus familiares; el administrador va con la subclave 04 y Marta, socia que cobra nómina sin ser administradora, en la clave A. Comprobado el 2026-12-21 en producción: el 190 de 2026 sale con cuatro perceptores (Marta y Sylvie en la clave A, el administrador en la E.04 y un profesional en la G.01, todos con NIF válido) y 9.876,01 € retenidos, sin avisos. Terminado.
**Aceptación:** El 190 de 2026 se genera sin pedir ninguna ficha por completar y ningún perceptor sale con la provincia «00».

## Decisions
- 2026-12-21 12:40 · El administrador va en la clave E con la subclave 04: la sociedad factura más de 100.000 € y el administrador cotiza como autónomo, y 04 es «el resto» en el diseño de registro del 190 de 2026 (la etiqueta del programa decía lo contrario y se corrige en modelo-190).
- 2026-12-21 12:46 · Marta, socia al 50 % y autónoma societaria que cobra nómina sin ser administradora, va en la clave A como empleada, sin subclave; solo iría en la E si cobrase por ser administradora. Lo que cobra como dividendos va en el 193.
- 2026-12-21 12:46 · Rubén y Toni, sin el rol Empleado y sin nóminas en 2025 ni 2026, no deben salir en las listas del 190: se arregla la lista en modelo-190.
- 2026-12-21 13:09 · El propietario valida en pantalla el arreglo de la lista de empleados y de la etiqueta de la subclave 04 (PR #467). El nodo sigue en borrador hasta comprobar el 190 de 2026 con los datos de producción.
- 2026-12-21 13:17 · Validado por el propietario: los «Registros del periodo» del 190 de 2026 en producción salen sin avisos, con cuatro perceptores (dos en la clave A, el administrador en la E.04 y un profesional en la G.01) y 9.876,01 € retenidos. El nodo deja de ser borrador.

## Requirements
- 2026-12-17 09:30 · Vale, puedes abrir un draft para cada uno de los puntos de J ?
- 2026-12-17 09:40 · draft: Antes del 190 de 2026, rellenar en Modelos tributarios › Empleados (190) los datos de cada empleado y sus familiares, marcar al administrador con el rol Empleado y subclave 04, completar el código postal de todos los perceptores y corregir el NIF del profesional que no tiene letra.
- 2026-12-21 12:31 · Porqué la subclave 04 ? La facturación es > 100.000 €
- 2026-12-21 12:31 · hay dos empleados que no deberían aparecer (Ruben y Toni) y no sé como quitarlos (ya no tienen el rol de empleado)
- 2026-12-21 12:38 · Marta, que es accionista del 50% la pongo también en 04 ?
- 2026-12-21 12:46 · Ok con el cambio de la lista y etiqueta.
- 2026-12-21 13:09 · Validado.
