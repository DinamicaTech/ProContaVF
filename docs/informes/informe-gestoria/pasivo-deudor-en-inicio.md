---
title: Pasivo deudor de Inicio con el saldo de hoy
depends_on: [informes/informe-gestoria, pantalla-de-inicio]
threads:
  - 2026-12-17 05:15 · Aviso de bases de recibidas y detalle del pasivo deudor | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GAdF9qgYXG5MHdYibmw12zK
---
## Summary
La salud de Inicio enseña el control «Pasivo corriente con saldo deudor» del último trimestre terminado, con los saldos a su fin. Muchas subcuentas que eran deudoras entonces ya están cuadradas porque sus facturas entraron después (2026-12-17, 3T: 51 subcuentas y −92.731,71 €; hoy siguen deudoras 17, −18.812,52 €; las otras 34 son pagos cuyas facturas se contabilizaron el 01/10). El operador abre el Mayor, las ve cuadradas y no sabe qué corregir. Programado en la PR #434 y validado por el propietario el 2026-12-23.
**Aceptación:** con una copia de producción del 17/12, el aviso de Inicio lista solo las 17 subcuentas que siguen deudoras hoy; el informe para la gestoría del 3T sigue con las 51 a 30/09.

## Decisions
- 2026-12-17 05:15 · Creado como borrador a petición del propietario («Sí, cuarto cambio pendiente»).
- 2026-12-17 05:55 · Programado a petición del propietario («ya puedes aplicar todos los cambios pendientes»): En Inicio, el control se rehace con las subcuentas que siguen deudoras al corte (saldo de hoy) y la nota empieza diciendo cuántas eran deudoras a fin de trimestre y cuántas ya están cuadradas; el informe no cambia. Con la copia de producción del 17/12: 51 a 30/09, 24 siguen deudoras hoy.
- 2026-12-23 18:48 · Validado por el propietario («Validado»), probado en producción tras instalar la PR #434.

## Requirements
- 2026-12-17 05:15 · Sí, cuarto cambio pendiente
- 2026-12-17 05:15 · draft: En la salud de Inicio, el aviso «Pasivo corriente con saldo deudor» del informe para la gestoría cuenta solo las subcuentas que, además de ser deudoras al fin del trimestre, siguen deudoras a la fecha de corte de Inicio (hoy); el informe para la gestoría sigue con los saldos al fin del trimestre.
