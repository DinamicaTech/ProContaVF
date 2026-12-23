---
title: Mensajes del cuadre de PayPal más directos
depends_on: [norma43/integracion-con-paypal, pantalla-de-inicio]
threads:
  - 2026-12-17 05:20 · Aviso de bases de recibidas y detalle del pasivo deudor | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GAdF9qgYXG5MHdYibmw12zK
---
## Summary
El aviso de Inicio del cuadre de PayPal dice solo el motivo agrupado («La línea del banco no es un traspaso: 1») y el operador no sabe qué mirar (2026-12-17: abono del Santander del 06/11 de 1.135,03 € de una retirada de PayPal, imputado a la 5550017 en vez de a la 5729999). Programado en la PR #434 y validado por el propietario el 2026-12-23.
**Aceptación:** con un descuadre de ese tipo, el aviso de Inicio y la vista del cuadre dicen la fecha, el importe, el banco, la cuenta que lleva la línea y la que debería llevar, y cómo cambiarla.

## Decisions
- 2026-12-17 05:20 · Creado como borrador a petición del propietario («mejora la descripción del mensaje (quinto cambio pendiente)»).
- 2026-12-17 05:55 · Programado a petición del propietario («ya puedes aplicar todos los cambios pendientes»): Con hasta tres descuadres, el aviso de Inicio dice cada uno con su texto completo y, con uno, empieza «Cómo se resuelve» por su qué hacer; el de «La línea del banco no es un traspaso» dice cargo o abono, banco, fecha, importe, la cuenta que lleva y la cuenta puente. Con más de tres, sigue agrupando por motivo.
- 2026-12-23 18:48 · Validado por el propietario («Validado»), probado en producción tras instalar la PR #434.

## Requirements
- 2026-12-17 05:20 · Y sí, mejora la descripción del mensaje (quinto cambio pendiente)
- 2026-12-17 05:20 · draft: El aviso del cuadre de PayPal de la salud de Inicio y la vista «Comprobar el cuadre con el banco…» describen cada descuadre con su fecha, importe, banco o PayPal, la cuenta que lleva ahora la línea y la que debería llevar (p. ej. «El abono del Santander del 06/11 de 1.135,03 € (retirada de PayPal) va a la 5550017; debe ir a la 5729999 como traspaso»), y qué hacer en una frase.
