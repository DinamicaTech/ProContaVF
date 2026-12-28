---
title: Confirmar las personas de la reserva
depends_on: [facturacion/reservas/impuesto-turistico/enlace-para-el-huesped, facturacion/reservas/mensajes-a-huespedes]
status: draft
---
## Summary
Pendiente: que el huésped pueda indicar en la web de huéspedes cuántos son (adultos, menores de 17, bebés y mascotas) sin tener que pagar la tasa, y que ProContaVF lo recoja en la reserva.
La página se abre con lo que ya se sabe de la reserva (por ejemplo, 2 adultos y 1 menor de 17), que viaja en el enlace firmado, para que el huésped lo corrija o lo confirme con un botón propio; bebés y mascotas salen vacíos, porque Avaibook no los da. ProContaVF lo lee como lee hoy las tasas pagadas y lo apunta en la reserva sin pisar lo escrito a mano. Avaibook no se entera: su API no modifica reservas. El enlace lo envía ProContaVF en el mensaje «¿Cuántos sois?» (facturacion/reservas/mensajes-a-huespedes), y es el mismo que sirve después para pagar la tasa. Pide dos datos nuevos en la reserva (bebés y mascotas), es decir, esquema.
**Aceptación:** con el enlace de una reserva, el huésped ve las personas conocidas, las cambia y confirma sin pagar; al actualizar, ProContaVF enseña en la reserva adultos, menores, bebés y mascotas; lo apuntado a mano no se pisa; la tasa se sigue pudiendo pagar con el mismo enlace y se calcula con las personas confirmadas.

## Decisions
- 2026-12-28 19:10 · Creado como borrador a petición del propietario (19:07: «Sí, crea el borrador»), desde facturacion/reservas/mensajes-a-huespedes. Sin diseñar: dónde guarda la web lo confirmado, si la confirmación cambia el importe de una tasa ya pagada, y si el mensaje 1 de Avaibook deja de pedir las personas.
- 2026-12-28 19:50 · Maqueta v1 (el propietario, 19:45: «El primer paso es una maqueta de la web»): https://claude.ai/artifact/HRCq8Lb8sAqaz8xd1zb76a (`sources/maquetas/ConfirmarPersonas/confirmar-personas.html`). Misma web y estilo de la tasa; estados por confirmar, confirmada y tasa pagada; adultos (mínimo los reservados), niños 2-16, bebés <2 con cuna, mascotas, tope de plazas, importe de la tasa sin pagar y «Pagar ahora» opcional. Siete preguntas abiertas en la maqueta, sin respuesta: bebés aparte, menos adultos, plazas por piso, mascotas, cuna, pagar ya y cambios después.

## Requirements
- 2026-12-28 19:04 · ¿Sería viable una URL para introducir el número de viajeros y adultos/niños? (no sé si nosotros podemos informar a Avaibook si conseguimos la información por nuestra cuenta)
- 2026-12-28 19:07 · Entiendo que sería una URL que mostraría por defecto la información que tenemos (por ejemplo, 2 adultos, un <17 años y sin mascotas) para que el usuario la acabase de rellenar/confirmar.
- 2026-12-28 19:10 · draft: añadir a la web de huéspedes la confirmación de las personas de la reserva (adultos, menores de 17, bebés y mascotas) sin pagar, con los valores conocidos ya puestos, y recogerla en la reserva de ProContaVF.
