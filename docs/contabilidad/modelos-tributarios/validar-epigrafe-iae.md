---
title: Validar el epígrafe del IAE
depends_on: [contabilidad/modelos-tributarios, contabilidad/modelos-tributarios/modelo-390]
status: draft
threads:
  - 2026-12-21 13:10 · Preparar los datos del modelo 390 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GME4Y797PfgFoDPL9zNyGqT
  - 2026-12-23 17:55 · Validar el epígrafe del IAE | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G4CQjCZL2sxGabiV99EaX9a
---
## Summary
El epígrafe del IAE de cada actividad (Catálogos › Actividades (IVA)) son de 1 a 4 cifras sin punto (8611, 8612, 845), porque el fichero del 390 solo tiene 4 posiciones para el epígrafe de los datos estadísticos y un «861.1» saldría cortado como «861.». Al guardar la ficha, un epígrafe con punto, letras o más de 4 caracteres se señala en su campo y no se guarda; el mensaje propone el valor corregido (861.1 → «escribe 8611»). El 390 no se genera si una actividad con clave llega con un epígrafe que no cabe, y dice qué actividad corregir y dónde (cubre las fichas guardadas antes de esta regla). La columna sigue siendo TEXT(10), sin cambio de esquema.
Pendiente de que el propietario lo valide en pantalla (PR en caso b).
**Aceptación:** al guardar una actividad con epígrafe «861.1» el programa lo señala en su campo y explica cómo escribirlo (8611); con 4 cifras (o 3, como el 845) guarda sin aviso; y el 390 bloquea la generación si llega un epígrafe que no cabe.

## Decisions
- 2026-12-21 13:10 · Creado como borrador en el hilo «Preparar los datos del modelo 390»: en producción había epígrafes «861.1» y «861.2» que el programa no detectó (implantacion/proceso-de-paso-a-produccion/datos-modelo-390 2026-12-21 13:05).

- 2026-12-23 17:53 · Regla del epígrafe: de 1 a 4 cifras sin punto, no exactamente 4, para que el 845 de la actividad General siga valiendo (el campo del fichero se rellena por la izquierda). La ficha lo comprueba al guardar (error en su campo con el valor corregido) y el 390 lo vuelve a comprobar como error que impide generarlo; la columna no se recorta a 4 para que «861.1» no se guarde cortado sin aviso. Acordado con el propietario («Ok, adelante»).

## Requirements
- 2026-12-21 13:08 · draft: Al guardar una actividad, avisar si el epígrafe del IAE no tiene 4 caracteres sin punto, porque el fichero del 390 solo admite 4.
