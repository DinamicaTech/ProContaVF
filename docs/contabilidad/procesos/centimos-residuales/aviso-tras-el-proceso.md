---
title: Aviso de céntimos tras lanzar el proceso
depends_on: [contabilidad/procesos/centimos-residuales, pantalla-de-inicio]
threads:
  - 2026-12-17 05:05 · Aviso de bases de recibidas y detalle del pasivo deudor | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GAdF9qgYXG5MHdYibmw12zK
---
## Summary
El proceso de céntimos residuales salda las subcuentas con fecha 31/12, pero el aviso de Inicio «subcuentas de clientes o proveedores con céntimos residuales» mira el saldo a la fecha de corte (hoy, en el ejercicio en curso): después de lanzar el proceso el aviso sigue hasta el 31/12 (2026-12-17: 4103280 con 0,01 €, saldada por el asiento 14086 del 31/12). Programado en la PR #434 y validado por el propietario el 2026-12-23.
**Aceptación:** con una copia de producción del 17/12, tras el asiento 14086 el aviso sale OK; una subcuenta con céntimos sin saldar sigue avisando.

## Decisions
- 2026-12-17 05:05 · Creado como borrador a petición del propietario («También como pendiente»).
- 2026-12-17 05:55 · Programado a petición del propietario («ya puedes aplicar todos los cambios pendientes»): La revisión suma a los saldos al corte los apuntes de los asientos del proceso (CodigoProceso CENTIMOS) con fecha posterior al corte. Con la copia de producción del 17/12 el aviso de la 4103280 sale OK.
- 2026-12-23 18:48 · Validado por el propietario («Validado»), probado en producción tras instalar la PR #434.

## Requirements
- 2026-12-17 05:05 · También como pendiente.
- 2026-12-17 05:05 · draft: En el ejercicio en curso, el aviso de céntimos residuales de la salud de Inicio tiene en cuenta también los asientos del proceso de céntimos residuales con fecha posterior al corte (los de 31/12), para que el aviso pase a OK en cuanto se lanza el proceso; el resto de avisos siguen con el saldo al corte.
