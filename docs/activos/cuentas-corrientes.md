---
title: Cuentas corrientes
depends_on: []
---
## Summary
El saldo, el resultado y la rentabilidad de cada cuenta corriente en el listado de activos y en su ficha, de forma análoga al resto de activos. El tipo de activo «Cuenta corriente», su plantilla de subcuentas y el formulario para usar subcuentas que ya existen están en el nodo padre activos (Decisions 2026-11-28 20:07). En la columna «Coste» se ve el último saldo disponible de su 572; Ingresos, Gastos y Resultado son los de los grupos 7 y 6 como en los demás; la rentabilidad es el resultado entre el saldo medio del ejercicio de la 572, proyectada × 365 / días. Sin cambio de esquema.

## Decisions
- 2026-11-28 20:07 · Creado como borrador hijo de activos (propietario 2026-11-28 20:07, «incluyendo el nuevo nodo draft»).
- 2026-11-28 21:50 · Indicadores de una cuenta corriente (propietario 2026-11-28 21:04 y 21:05; rentabilidad elegida a las 21:50 entre resultado / saldo medio, resultado / último saldo o dejarla vacía). En el listado de activos, en las mismas columnas que los demás: «Coste» enseña el último saldo disponible de su subcuenta con el rol «Valor del bien» (la 572; con varias, la suma y se nombra la primera): todos los apuntes en firme del ejercicio de trabajo, la apertura incluida, sin regularización ni cierre, igual que el saldo del apartado Subcuentas de la ficha; al pasar el ratón, «Saldo de la 5720xxx al dd/mm/aaaa (último apunte)», y se ordena por él. «Compra» es la fecha de apertura y «Amortizado» queda vacío. Ingresos, Gastos y Resultado no cambian (grupos 7 y 6 de sus subcuentas y su centro). «Rent.» = resultado / saldo medio de la 572, la media del saldo de cada día del 1 de enero (o de la fecha de apertura, si es posterior) a hoy (o al 31 de diciembre si el ejercicio ha terminado); sin saldo medio positivo no hay rentabilidad. «Proyectada» = × 365 / días del periodo, como en los financieros; con el ejercicio completo es la real. El pie suma aparte «Bancos» (los saldos), fuera de «Inmovilizado»; la cabecera del grupo enseña «saldo» en vez de «coste» y la rentabilidad del grupo es la suma de resultados entre la suma de saldos medios. En la ficha, los indicadores son Saldo, Saldo medio, Ingresos, Gastos y Resultado con la rentabilidad sobre el saldo medio.

- 2026-11-29 08:04 · Validado por el propietario («Ok, ya puedes fusionar»): deja de ser borrador.

## Requirements
- 2026-11-28 20:02 · Quiero añadir las cuentas bancarias como activos, así podré ver el saldo de cada cuenta, la rentabilidad anual, los gastos de cada una de ellas, etc.
- 2026-11-28 20:07 · draft: En el listado de activos, enseñar de cada cuenta corriente (tipo «Cuenta corriente») su saldo (el de su subcuenta con el rol «Valor del bien», la 572), sus gastos e ingresos del ejercicio (las subcuentas de comisiones e intereses de su plantilla, sean nuevas o asignadas a mano como la 7630000, y lo apuntado con su centro de coste) y su rentabilidad anual, calculada como (ingresos − gastos) / saldo medio del ejercicio de la 572 en vez de sobre el coste de compra, con la proyectada como en los demás activos. Hecho cuando el listado muestre esas cifras para una cuenta corriente de la copia de pruebas y cuadren con su Mayor.
- 2026-11-28 21:04 · Ahora falta cómo mostrar los indicadores. La idea es mostrar el último saldo disponible y un sumatorio de ingresos (7XX) y gastos (6XX) del banco como resultado.
- 2026-11-28 21:05 · (en el listado de activos, de forma análoga al resto de activos)
