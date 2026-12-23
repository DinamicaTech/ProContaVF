---
title: Web de huéspedes con cobro por PayPal
depends_on: [architecture, facturacion/reservas/impuesto-turistico, norma43/integracion-con-paypal, informes/mayor-interactivo]
status: idea
threads:
  - 2026-12-23 08:15 · Decidir cómo conectar con la API de La Caixa | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6SDvGk6QCE1aJsRcinTYGM
---
## Summary
Idea: una web pública donde los huéspedes de un piso turístico indican cuántos adultos y menores son y pagan con PayPal (p. ej. la tasa turística), y que ProContaVF recoja después esos datos.
**Valoración inicial (2026-12-22):** no se publica desde el equipo del propietario ni a través del túnel hacia el servidor de la nube (architecture 2026-12-22 11:05): ese túnel solo sirve para salir, y una web exige dejar entrar a internet. La web va fuera de casa, en la misma pieza que el Mayor interactivo (Worker de Cloudflare en el dominio propio), o en su defecto en el servidor de la nube (IIS, a mantener y proteger). El cobro lo hace PayPal (botón de pago), sin datos de tarjeta en la web. ProContaVF nunca recibe conexiones: sale a recoger reserva, huéspedes e importe cobrado, como ya hace con el API de PayPal para el N43. Ojo: el parte de viajeros de Avaibook ya trae las fechas de nacimiento (menores exentos del impuesto turístico), así que quizá solo hace falta la parte de cobro. **Planteamiento (2026-12-23):** solo se cobra la tasa turística. ProContaVF genera para cada reserva un enlace a la web con sus datos básicos (reserva, piso, entrada, salida), de modo que el huésped no la elige; la web pregunta adultos y menores (Avaibook no siempre los da) y calcula el importe con las noches (tarifa del día de entrada, tope de 7 noches, menores de 17 exentos) para cobrarlo con PayPal. El enlace va firmado, para que nadie cambie fechas ni importe, y el importe lo calcula la web, no el navegador del huésped. El pago lleva la referencia de la reserva, que ProContaVF lee con el API de PayPal que ya usa para el N43 y apunta adultos y menores en la reserva. Sigue siendo una idea hasta que el propietario la pase a borrador o la ejecute.

## Decisions
- 2026-12-23 08:15 · Creado como idea en el laboratorio, a petición del propietario (OK 08:15 a la propuesta de las 11:14 del 2026-12-22).
- 2026-12-23 08:29 · Respuestas del propietario: en la web solo se cobra la tasa turística; hay que preguntar adultos y menores porque Avaibook no siempre los da; ProContaVF pasa a la web los datos básicos de la reserva (el huésped no la selecciona) y el importe de PayPal se ajusta a los adultos y las noches. Consecuencias técnicas propuestas: enlace firmado por ProContaVF, importe calculado por la web (pedido de PayPal creado por ella, con la referencia de la reserva) y recogida desde ProContaVF por el API de PayPal.

## Requirements
- 2026-12-22 11:14 · idea: Publicar una web para que los huéspedes de un piso turístico informen de cuántos adultos y niños son, enlazada con una ventana de cobro de PayPal, y que ProContaVF recoja esos datos.
- 2026-12-23 08:15 · [answered 2026-12-23 08:29] question: ¿Qué se cobra en la web? A) solo la tasa turística (recomendada, el resto ya lo cobran las plataformas); B) también extras o la estancia de reservas directas.
- 2026-12-23 08:15 · [answered 2026-12-23 08:29] question: ¿Hace falta preguntar adultos y menores si el parte de viajeros de Avaibook ya los da por fecha de nacimiento? A) no, la web solo cobra con el recuento ya calculado (recomendada); B) sí, para tenerlo antes de la llegada.
- 2026-12-23 08:29 · answer: qué se cobra → Solo la tasa turística.
- 2026-12-23 08:29 · answer: preguntar adultos y menores → Sí, hay que preguntarlo porque no siempre Avaibook nos da la información.
- 2026-12-23 08:29 · La idea es que a la web le podamos pasar los datos básicos de la reserva (el cliente no tiene que seleccionarla) y que en función de los adultos personalice el enlace de PayPal para cobrar el importe que corresponda (según las noches)
