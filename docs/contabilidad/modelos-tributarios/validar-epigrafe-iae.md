---
title: Validar el epígrafe del IAE
depends_on: [contabilidad/modelos-tributarios, contabilidad/modelos-tributarios/modelo-390]
status: draft
threads:
  - 2026-12-21 13:10 · Preparar los datos del modelo 390 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GME4Y797PfgFoDPL9zNyGqT
---
## Summary
Pendiente: que la ficha de la actividad (Actividades (IVA)) avise al guardar un epígrafe del IAE que no sean 4 caracteres sin punto, porque el fichero del 390 solo admite 4 en el epígrafe de los datos estadísticos y un «861.1» saldría cortado como «861.».
**Aceptación:** al guardar una actividad con epígrafe «861.1» el programa lo señala en su campo y explica cómo escribirlo (8611); con 4 caracteres guarda sin aviso; y el 390 bloquea la generación si llega un epígrafe que no cabe.

## Decisions
- 2026-12-21 13:10 · Creado como borrador en el hilo «Preparar los datos del modelo 390»: en producción había epígrafes «861.1» y «861.2» que el programa no detectó (implantacion/proceso-de-paso-a-produccion/datos-modelo-390 2026-12-21 13:05).

## Requirements
- 2026-12-21 13:08 · draft: Al guardar una actividad, avisar si el epígrafe del IAE no tiene 4 caracteres sin punto, porque el fichero del 390 solo admite 4.
