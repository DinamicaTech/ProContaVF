---
title: Cuentas corrientes
status: draft
depends_on: []
---
## Summary
Borrador: el saldo, la rentabilidad anual y los gastos de cada cuenta corriente en el listado de activos. El tipo de activo «Cuenta corriente», su plantilla de subcuentas y el formulario para usar subcuentas que ya existen están en el nodo padre activos (Decisions 2026-11-28 20:07). Hoy la rentabilidad de un activo se calcula sobre su coste de compra y una cuenta corriente no tiene: la propuesta es calcularla como (ingresos − gastos) / saldo medio del ejercicio de su subcuenta 572.

## Decisions
- 2026-11-28 20:07 · Creado como borrador hijo de activos (propietario 2026-11-28 20:07, «incluyendo el nuevo nodo draft»).

## Requirements
- 2026-11-28 20:02 · Quiero añadir las cuentas bancarias como activos, así podré ver el saldo de cada cuenta, la rentabilidad anual, los gastos de cada una de ellas, etc.
- 2026-11-28 20:07 · draft: En el listado de activos, enseñar de cada cuenta corriente (tipo «Cuenta corriente») su saldo (el de su subcuenta con el rol «Valor del bien», la 572), sus gastos e ingresos del ejercicio (las subcuentas de comisiones e intereses de su plantilla, sean nuevas o asignadas a mano como la 7630000, y lo apuntado con su centro de coste) y su rentabilidad anual, calculada como (ingresos − gastos) / saldo medio del ejercicio de la 572 en vez de sobre el coste de compra, con la proyectada como en los demás activos. Hecho cuando el listado muestre esas cifras para una cuenta corriente de la copia de pruebas y cuadren con su Mayor.
