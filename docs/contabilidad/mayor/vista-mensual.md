---
title: Vista mensual del Mayor
status: draft
depends_on: [contabilidad/procesos/numerar-facturas]
threads:
  - 2026-12-10 12:46 · Visión del mayor por meses | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GUJV34XbEXCjP5Krqw2wm2V
mockups:
  - 2026-12-10 12:32 · Mayor · vista mensual | https://claude.ai/artifact/BsjpQUEusGavKpwfP3Thbq | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GUJV34XbEXCjP5Krqw2wm2V | mockups/mayor-mensual.png
---
## Summary
Vista «Mensual» del Mayor para clientes y proveedores que funcionan por meses (alquileres, suministros): una fila por mes de factura con lo facturado, lo cobrado o pagado, lo pendiente y su estado, para ver de un vistazo qué meses están bien y decir a un inquilino qué meses debe. Los movimientos que no se sabe de qué mes son se enseñan aparte.
Borrador: la maqueta (versión 2 del 2026-12-10, `sources/maquetas/MayorMensual/`) está validada por el propietario. Falta, con la numeración automática de facturas (contabilidad/procesos/numerar-facturas) instalada en producción, el análisis de mayores con facturación cíclica y, con su resultado, programar la vista.
**Aceptación:** en cada subcuenta, la suma del pendiente de los meses más el neto de los movimientos sin mes es igual al saldo del Mayor con los mismos ejercicios; los meses que la vista da por pendientes en los mayores cíclicos analizados coinciden con los que el propietario reclamaría.

## Decisions
- 2026-12-10 12:46 · Creado como borrador hijo de contabilidad/mayor (propietario 12:46, «Ok, adelante»). Este hilo entrega solo la maqueta; el análisis de mayores cíclicos y la programación van después, en este mismo nodo.
- 2026-12-10 12:46 · Maqueta «Mayor · vista mensual», versión 2 del 2026-12-10: https://claude.ai/artifact/BsjpQUEusGavKpwfP3Thbq, con copia en `sources/maquetas/MayorMensual/proconta-mayor-mensual.html` (datos ficticios; dos casos: cliente de alquiler con devoluciones y proveedor con recibo mensual). Pendiente de validar.
- 2026-12-10 12:46 · Lo que propone la maqueta. «Mensual» es una vista más del selector de vistas del Mayor (Normal, Compacto, Solo pendientes, Agrupar 700, Mensual), también en el Mayor embebido de la ficha de terceros. El mes de un movimiento es el de la fecha de su factura, no el del cobro ni el de la fecha contable del asiento; un cobro, pago o devolución entra en el mes de la factura cuyo número lleva. Columnas: Mes, Factura (la primera y «+N» si hay más), Facturado, Cobrado o Pagado (neto, ya descontadas las devoluciones), Devoluciones (cuántos recibos devueltos; solo en clientes), Pendiente (Facturado − Cobrado), Estado y Último cobro o pago (con los días desde la factura si pasan de 31). Cada mes se despliega y enseña sus movimientos (factura, cobro, devolución) con el importe debajo de la columna a la que suma. Con varios ejercicios, un separador por año.
- 2026-12-10 12:46 · Estados del mes: «Cobrado» o «Pagado» (pendiente entre −0,05 € y 0,05 €), «Pendiente» (nada cobrado), «Parcial» (cobrado en parte), «Cobrado de más» o «Pagado de más» (pendiente negativo; propietario 12:43) y «Sin factura» (un mes sin factura entre la primera y la última de la vista: sirve para ver que falta registrar una factura de proveedor; propietario 12:43, «Sin factura está perfecto»). El mes cuenta como pendiente desde que se emite la factura: no hay estado «En curso» para el mes actual (propietario 12:43).
- 2026-12-10 12:46 · Filtro «Todos los meses» / «Solo incidencias (N)», junto al selector de vistas (propietario 12:43): «Solo incidencias» oculta los meses con pendiente 0,00 € y deja los pendientes, parciales, cobrados de más y sin factura.
- 2026-12-10 12:46 · Resumen encima de la tabla: la frase «Están pendientes N meses · importe» con una etiqueta por mes pendiente o parcial (y, aparte, los cobrados de más y sin factura), que lleva al mes, y un calendario con una fila por ejercicio y un color por estado. «Copiar meses pendientes» es un botón de la cabecera (acción general, regla «Menú contextual»): da un texto con cada mes pendiente, su importe y su factura, y el total, listo para un correo.
- 2026-12-10 12:46 · «Movimientos sin mes», debajo de los meses: los apuntes sin número de factura o con uno que no es de ninguna factura de la vista, y la apertura que trae saldo de ejercicios que no están en la vista (su texto invita a añadir el ejercicio anterior). Cada uno dice por qué está ahí y, si se puede, propone un mes («Asignar a julio 2025»: mismo importe que su pendiente, o el mes con pendiente). Asignar a un mes es poner al apunte el número de la factura de ese mes, como «Asignar número de factura…» (Ctrl+N), marcado como puesto a mano. Menú contextual, solo sobre la fila elegida: en un mes, ver o plegar sus movimientos, copiar el mes pendiente, verlo en la vista Normal y ver la factura; en un movimiento, asignar al mes propuesto, asignar o cambiar de mes, quitar del mes, ver asiento e ir a la línea N43.
- 2026-12-10 12:46 · Cuadre al pie: pendiente por meses + neto de los movimientos sin mes = saldo del Mayor, siempre.
- 2026-12-10 12:46 · Previsión, a confirmar al programar: sin cambio de esquema; la vista se calcula con `Apuntes.NumeroDocumento` y la fecha de la factura (la de expedición del libro de IVA, o `Facturas.Fecha` / `FacturasCompra.Fecha`).
- 2026-12-10 13:07 · Maqueta validada por el propietario (versión 2). El nodo sigue en borrador: faltan el análisis de mayores con facturación cíclica, que espera a que la numeración automática de facturas esté instalada en producción, y programar la vista.

## Requirements
- 2026-12-10 12:26 · Muchos clientes y proveedores funcionan por meses (factura mensual, pago mensual). Normalmente es bastante limpio (una factura y cobro en el mismo mes), pero otras veces es complicado tener una visión limpia de cada mes (por ejemplo, 4300012).
- 2026-12-10 12:26 · El objetivo es tener una vista alternativa de un mayor en la que se trabaje por meses, sumarizando los movimientos de cada mes. La base de trabajo es la factura (el mes en el que se ha emitido) y ahí hay que 'agrupar' los movimientos bancarios para ver si un mes está OK o no. Para reclamar pagos a un inquilino, necesito decirle: Están pendientes los meses de julio 2025 y noviembre 2026.
- 2026-12-10 12:26 · Con el hilo de asignación automática de número de factura se puede cuadrar bastante, pero puede haber movimientos que no se vea claro a qué mes corresponden. Se mostrarán aparte.
- 2026-12-10 12:26 · El primer paso es plantear una maqueta de cómo se visualizaría un mayor en 'modo mensual'
- 2026-12-10 12:26 · El segundo paso, una vez validada la maqueta y tener la parte de números de facturas en producción, es que hagas un análisis de mayores con facturación cíclica (clientes de alquiler, Movistar, Gas Natural, etc.) para ver si puedes sumarizarlos correctamente.
- 2026-12-10 12:26 · draft: Vista «Mensual» del Mayor: validar la maqueta; después, con la numeración automática de facturas en producción, analizar los mayores con facturación cíclica (clientes de alquiler, Movistar, Gas Natural…) para ver si se sumarizan bien por meses, y programar la vista (una fila por mes de factura con facturado, cobrado, pendiente y estado, sus movimientos desplegables y los movimientos sin mes aparte).
- 2026-12-10 12:43 · Cuenta desde que se emite la factura
- 2026-12-10 12:43 · Cobrado de más
- 2026-12-10 12:43 · Sin factura está perfecto
- 2026-12-10 12:43 · Solo me falta la opción de poder filtrar los meses con pendiente 0€ para tener en pantalla solo las incidencias.
- 2026-12-10 12:46 · Ok, adelante
- 2026-12-10 13:07 · Maqueta validada
