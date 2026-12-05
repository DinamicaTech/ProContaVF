---
title: Integración con PayPal
depends_on: [norma43/asignacion-cuentas, norma43/bancos, norma43/pantallas, plataforma/mantenimiento]
status: draft
threads:
  - 2026-12-05 09:15 · Cruzar movimientos de PayPal con el N43 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GRCeScudkdWm8fRXnt2yu61
---
## Summary
PayPal se lleva como una cuenta bancaria más de la sociedad, con su 572 propia y su extracto descargado del API de PayPal (Transaction Search) desde el 1/1/2026, solo con los movimientos de empresa. El cargo de PayPal en Santander pasa a ser un traspaso 572 Santander → 572 PayPal y cada compra va desde la línea de PayPal a la 410 del comercio por palabra clave.
Entrega 1 (en curso): conexión en Integraciones › «PayPal · Conexión», descarga a una tabla de movimientos de PayPal y vista previa, sin tocar la contabilidad. Entrega 2 (pendiente, cuando se vean los datos reales): filtro de movimientos de empresa, extracto en las tablas N43, palabra clave de traspaso y reasignación de las líneas de PayPal de 2026.
**Aceptación:** la descarga repetida no duplica movimientos; solo entran los movimientos de empresa; las líneas de PayPal de Santander de 2026 quedan como traspaso a la 572 PayPal y cada compra en la 410 de su comercio, con la 572 PayPal cuadrada con los movimientos de empresa importados.

## Decisions
- 2026-12-05 08:45 · Datos de partida (copia ProConta-pendientesbanco-01 del 4/12): 192 líneas de PayPal desde 2022, todas en Santander; 176 son cargos SEPA de PayPal (mandato `5VE22254269KL`) de una sola compra cada uno, sin el comercio en el texto. En 2026, 55 líneas, 34 de ellas (6.726,95 €) en la 5550017 de pendientes. El ERP asignaba esos cargos con su tabla N43PayPal (correo del comercio → palabra clave), que no se migró (implantacion/migracion-erp, tabla 20).
- 2026-12-05 08:55 · Se descartan completar el texto de las líneas de Santander (no recoge lo que pasa por PayPal sin tocar el banco) y aparcar en una 572 con remesa N43 (la remesa va atada a facturas SEPA): PayPal se trata como una cuenta con extracto (propietario, tarjeta de decisión).
- 2026-12-05 09:10 · Nodo hijo de norma43 y no de norma43/asignacion-cuentas, porque la tarea es importar el extracto de otra entidad (propietario: «Ok»). norma43/asignacion-cuentas no cambia: sus palabras clave se aplican tal cual a las líneas de PayPal.
- 2026-12-05 09:10 · Desde el 1/1/2026; los ejercicios anteriores no se tocan. El saldo de PayPal no se refleja: para la empresa siempre es 0, porque no se paga con saldo; la 572 PayPal cuadra con los movimientos de empresa importados, no con el saldo de PayPal. Los cobros de la tasa turística por PayPal no se contabilizan (el pago a la Generalitat sí, como ahora).
- 2026-12-05 09:10 · Solo se importan los movimientos de empresa: la cuenta PayPal mezcla formas de pago de empresa (una cuenta bancaria y una tarjeta) y personales (dos tarjetas). Un parámetro de la conexión dice qué formas de pago son de empresa; cómo se reconocen se decide al ver los datos reales.
- 2026-12-05 09:10 · Los cobros en otra moneda entran por su importe en euros según la conversión de PayPal.
- 2026-12-05 09:10 · Reasignación de 2026: las líneas de PayPal de Santander pasan a traspaso 572 Santander → 572 PayPal y la compra va desde la línea de PayPal a su 410; las que tienen asiento se deshacen y se rehacen (una 410 se puede cambiar en un trimestre cerrado), y si alguna está conciliada con su factura de compra, el enlace pasa a la línea de PayPal. Se desactivan las palabras clave que contienen «PayPal» y se crea una de traspaso por el mandato.
- 2026-12-05 09:10 · Dos entregas, las dos caso b (esperan la validación del propietario): 1) nodo, conexión, descarga a una tabla de movimientos de PayPal y vista previa, sin tocar la contabilidad; 2) filtro de empresa, extracto, traspaso y reasignación de 2026.

## Requirements
- 2026-12-05 08:42 · Hay bastantes movimientos de PayPal en las líneas N43 sin información para saber a qué subcuenta enviarlos.
- 2026-12-05 08:42 · La idea sería descargar todos los movimientos y cruzarlos con las líneas N43 de PayPal.
- 2026-12-05 08:54 · PayPal como cuenta con extracto
- 2026-12-05 09:05 · Sí, 1/1/2026. El saldo, de momento, no lo reflejamos
- 2026-12-05 09:05 · No estamos contabilizando el ingreso pero si el pago a la Generalitat y ya va bien mantenerlo así.
- 2026-12-05 09:05 · A la hora de importar, habrá que filtrar solo los movimientos de empresa (cuando tengamos acceso a los datos ya veremos cómo diferenciarlos). Probablemente esto implique algún parámetro adicional de integración.
- 2026-12-05 09:05 · Creo que es preferible enviarlos a la 572 de PayPal y de ahí a su 410. Eso implica hacer una reasignación de líneas N43 y desactivar las palabras clave actuales con 'PayPal'
- 2026-12-05 09:08 · No me importa, realmente, cara a la contabilidad, el saldo de PayPal es siempre 0 (no se usa saldo para pagar gastos de empresa)
- 2026-12-05 09:08 · 1. Ok 2. Ok 3. Ok 4. Ok 5. Ok
- 2026-12-05 09:08 · Adelante.
