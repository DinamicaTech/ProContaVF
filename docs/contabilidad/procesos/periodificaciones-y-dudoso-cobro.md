---
title: Periodificaciones y clientes de dudoso cobro
status: draft
depends_on: [contabilidad/procesos, contabilidad/procesos/cierre-ejercicio, contabilidad/procesos/facturas-pendientes-recibir, compras/factura-compra, contabilidad/mayor, facturacion/cobros-cliente, contabilidad/modelos-tributarios]
threads:
  - 2026-12-26 10:55 · Proponer funcionalidades que faltan | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc
  - 2026-12-26 11:00 · Explicar periodificaciones y dudoso cobro | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GBEid4yeG3FSbV2XdGGkMQy
---
## Summary
Dos procesos de fin de ejercicio que hoy se hacen con asientos a mano y que afectan al resultado.
Periodificaciones: los gastos pagados en un ejercicio que corresponden en parte al siguiente (seguros, cuotas y suscripciones anuales) se reparten por días; el proceso propone a 31/12 el traspaso de la parte del año siguiente a gastos anticipados (480) y su reversión en la apertura, como hace facturas-pendientes-recibir con la 4009. Lo mismo, si hace falta, para ingresos anticipados (485).
Dudoso cobro: para los clientes con deuda vencida, el proceso propone pasar el saldo a clientes de dudoso cobro (436), dotar el deterioro (694 contra 490), revertirlo si se cobra (794) y dar de baja el crédito si se pierde (650). Avisa de cuándo el deterioro es deducible en el Impuesto sobre Sociedades y de cuándo se puede recuperar el IVA repercutido con una factura rectificativa.
Aparcado por el propietario el 2026-12-26: no hay datos para periodificar las compras (casi todas son diarias o mensuales) y prefiere mantener la deuda viva en su 430 y, si el cliente resulta moroso definitivo, emitir rectificativas o pasarla a gasto. No existe código de ninguno de los dos.
**Aceptación:** con una póliza de seguro pagada en octubre por un año, el cierre deja en gasto solo la parte del ejercicio y la apertura devuelve el resto; un cliente con una factura impagada de más de seis meses sale propuesto para deterioro y, al cobrarse, el proceso propone la reversión; repetir cualquiera de los dos no duplica asientos.

## Decisions
- 2026-12-26 10:55 · Nodo creado como borrador a petición del propietario, a partir del punto 4 de la puesta al día de funcionalidades de este hilo. Va bajo contabilidad/procesos porque los dos son procesos de fin de ejercicio con propuesta, lote regenerable y reversión, como el resto de la rama.
- 2026-12-26 12:07 · Aparcado por el propietario tras la explicación del proceso (hilo «Explicar periodificaciones y dudoso cobro»): no se programa. Motivos: no hay datos del periodo que cubren las compras y casi todas son diarias o mensuales; y prefiere tener la deuda viva en la 430 del cliente sin pasarla a la 436 y, si es moroso definitivo, generar rectificativas o pasarla a gasto. Las preguntas abiertas siguen abiertas para cuando se retome.

## Requirements
- 2026-12-26 10:52 · Ok, abre un nodo con el punto 4.
- 2026-12-26 10:55 · draft: Proceso de periodificaciones de gastos e ingresos anticipados a 31/12 con su reversión en la apertura, y proceso de clientes de dudoso cobro con traspaso a la 436, deterioro, reversión al cobrar y baja del crédito, con aviso de la deducibilidad en el Impuesto sobre Sociedades y de la recuperación del IVA.
- 2026-12-26 10:55 · question: ¿Las periodificaciones se indican en la factura de compra (fechas «desde» y «hasta» del periodo que cubre) o las detecta el proceso al cierre y el operador las confirma?
- 2026-12-26 10:55 · question: ¿Hay un importe mínimo por debajo del cual no se periodifica?
- 2026-12-26 10:55 · question: ¿Entran los ingresos anticipados (485), por ejemplo las reservas turísticas cobradas en un ejercicio con estancia en el siguiente?
- 2026-12-26 10:55 · question: ¿Qué deuda cuenta como dudosa: la vencida hace más de seis meses (criterio fiscal) o la que marque el operador cliente a cliente?
- 2026-12-26 10:55 · question: ¿La recuperación del IVA de los impagados entra en este nodo o se deja solo como aviso, a consultar con la gestoría?
- 2026-12-26 10:55 · question: ¿Son dos opciones de menú en Fin de ejercicio o dos nodos separados?
- 2026-12-26 12:07 · Ok, de momento aparcamos este desarrollo.
- 2026-12-26 12:07 · Pasar a dudoso cobro tampoco me convence ahora mismo, prefiero tener la deuda 'viva' en su 430 y si finalmente es moroso definitivo, generar rectificativas o pasar a gasto.
