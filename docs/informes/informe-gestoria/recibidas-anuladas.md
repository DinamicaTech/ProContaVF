---
title: Recibidas anuladas en un trimestre posterior
depends_on: [informes/informe-gestoria, compras/factura-compra]
threads:
  - 2026-12-17 05:00 · Aviso de bases de recibidas y detalle del pasivo deudor | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GAdF9qgYXG5MHdYibmw12zK
---
## Summary
Cuando se anula una factura recibida de un trimestre cerrado (como duplicada o deshaciendo su exportación), su asiento se queda en el libro de soportado de su trimestre y la anulación va al trimestre activo, pero la factura desaparece de Compras. Por eso el aviso «Bases de facturas recibidas frente al libro de soportado» marca una diferencia que el operador no puede resolver (2026, 1T a 3T: −30,63 € por la compra a Bures anulada como duplicada el 16/12). Programado en la PR #434 y validado por el propietario el 2026-12-23.
**Aceptación:** con una copia de producción del 17/12, el aviso de 1T a 3T sale OK y el de 1T a 4T también; la hoja «Recibidas» enseña la factura anulada en su trimestre y en negativo en el de la anulación, marcada como anulada.

## Decisions
- 2026-12-17 05:00 · Creado como borrador desde informes/informe-gestoria a petición del propietario («apunta el cambio como pendiente mientras revisamos otros avisos»).
- 2026-12-17 05:55 · Programado a petición del propietario («ya puedes aplicar todos los cambios pendientes»): El listado de recibidas añade, para cada factura con asiento anulado (IdAsientoAnulado), una fila con su asiento original y la base de su registro en el libro, marcada «(anulada como duplicada)» o «(anulada)», y una fila en negativo por cada registro «ANULACION» del libro en el lote de la factura, marcada «(anulación)»; las dos entran en la hoja «Recibidas» y en el aviso de bases. Con la copia de producción del 17/12 el aviso de 1T a 3T sale OK.
- 2026-12-23 18:48 · Validado por el propietario («Validado»), probado en producción tras instalar la PR #434.

## Requirements
- 2026-12-17 05:00 · Ok, apunta el cambio como pendiente mientras revisamos otros avisos.
- 2026-12-17 05:00 · draft: En la hoja «Recibidas» del informe para la gestoría (y en el aviso de bases de recibidas frente al libro de soportado), una factura recibida anulada después de cerrar su trimestre (como duplicada o deshaciendo la exportación, con contra-asiento en un trimestre posterior) aparece con su base en la fecha de su asiento original y en negativo en la fecha del asiento de anulación, marcada como «Anulada (duplicada)» o «Anulada», para que Compras siga al libro trimestre a trimestre.
