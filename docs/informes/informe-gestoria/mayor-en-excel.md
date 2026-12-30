---
title: Mayor en Excel
depends_on: [contabilidad/balances/sumas-y-saldos]
status: draft
threads:
  - 2026-12-30 12:25 · Mayor en Excel | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G2FFHK82wXRwAEfMjXBWUoP
mockups:
  - 2026-12-30 12:18 · Mayor en Excel para la gestoría | https://claude.ai/artifact/H2nmLypnk6RRCHK5bE6PXg | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G2FFHK82wXRwAEfMjXBWUoP | mockups/mayor-en-excel.png
---
## Summary
Libro Excel aparte con el mayor de todas las subcuentas para la gestoría, desde Informes › «Mayor en Excel…»: Portada (sociedad, periodo, sello y controles), Sumas y saldos de todas las subcuentas con enlace al mayor de cada una, Mayor (una sección plegable por subcuenta con saldo acumulado) y Apuntes (los mismos apuntes en una tabla con filtros).
Maqueta v1 aceptada por el propietario el 2026-12-30; pendiente de programar. Calcula con lo que ya hacen Sumas y saldos (contabilidad/balances/sumas-y-saldos) y el Mayor (contabilidad/mayor), sin reglas contables propias.
**Aceptación:** con una copia de pruebas, el libro abre en Excel sin vínculos externos; el Debe total es igual al Haber; el saldo final de cada subcuenta en Sumas y saldos coincide con el último saldo de su sección del Mayor y con el Mayor de la pantalla en las mismas fechas; los enlaces llevan de cada subcuenta a su sección y de vuelta.

## Decisions
- 2026-12-30 12:25 · Creado como hijo de informes/informe-gestoria desde el hilo «Mayor en Excel», con el OK del propietario al desglose (2026-12-30 12:25). Solo documentación y maqueta; la programación queda pendiente en este mismo nodo, que sigue en borrador.
- 2026-12-30 12:25 · Maqueta v1 (https://claude.ai/artifact/H2nmLypnk6RRCHK5bE6PXg), con datos inventados. Respuestas del propietario a sus cuatro preguntas (2026-12-30 12:25): (1) libro aparte, no hojas dentro del informe trimestral, que ya tiene 16 hojas, en Informes › «Mayor en Excel…»; (2) periodo del 1 de enero al último día del trimestre elegido (por defecto, el último terminado), con Desde/Hasta cambiables y sin el asiento de cierre; (3) las dos hojas, Mayor para leer e imprimir y Apuntes para filtrar; (4) entran las subcuentas con saldo aunque no tengan movimientos en el periodo, con su saldo de apertura.
- 2026-12-30 12:25 · Contenido de la maqueta v1. Portada: sociedad y NIF, periodo, fecha y hora de los datos y último asiento, índice con enlaces y controles (sumas del Debe y del Haber, Debe = Haber, sumas y saldos frente al mayor, apuntes de los grupos 6 y 7 sin centro de coste). Sumas y saldos: Cuenta, Nombre, Saldo inicial (la apertura, aparte de las sumas), Debe, Haber, Saldo deudor, Saldo acreedor y «Ver mayor →», con filas de grupo y de cuenta y esquema de Excel de tres niveles, y total con «Cuadra». Mayor: por subcuenta, cabecera con «↑ Sumas y saldos», «Saldo anterior (apertura)», un apunte por fila (Fecha, Asiento, Concepto, Documento, Contrapartida, Centro de coste, Debe, Haber y Saldo acumulado con fórmula) y total; cada sección es un grupo plegable. Apuntes: tabla TablaMayor con Subcuenta, Nombre, Fecha, Mes, Asiento, Concepto, Documento, Contrapartida, Centro de coste, Debe, Haber, Saldo y Apertura (Sí/No), con filtros y totales SUBTOTAL. La contrapartida es la subcuenta de mayor importe del otro lado del asiento.

## Requirements
- 2026-12-30 12:13 · La gestoría ahora me pide el mayor en Excel.
- 2026-12-30 12:13 · ¿Puedes preparar una maqueta de cómo quedaría?
- 2026-12-30 12:13 · Incluiría una pestaña con sumas y saldos de todas las subcuentas
- 2026-12-30 12:25 · 1. Aparte
- 2026-12-30 12:25 · 2. Ok
- 2026-12-30 12:25 · 3. Las dos
- 2026-12-30 12:25 · 4. Ok
