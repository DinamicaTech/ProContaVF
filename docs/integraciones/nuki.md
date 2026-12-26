---
title: Nuki
depends_on: [facturacion/reservas/planilla-de-reservas/planning, plataforma/automatizaciones]
status: draft
threads:
  - 2026-12-26 13:52 · Integrar Nuki para los códigos de acceso | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9sTZCgU6T5JKmxGKuLMQTb
---
## Summary
Pendiente (entrega 3 de facturacion/reservas/planilla-de-reservas): integración con Nuki, la cerradura de los pisos turísticos, para que el programa cree el código de acceso de cada estancia (válido de la entrada a la salida), lo guarde en la reserva y lo envíe al huésped por el chat de Avaibook, en lugar de crearlo y apuntarlo a mano. La conexión se configura en Parámetros y tablas › Integraciones › «Nuki · Conexión», con la cerradura de cada piso.
Desglose aprobado el 2026-12-26 (caso b, sin librerías nuevas): API web de Nuki (api.nuki.io) con un token de Nuki Web; código al azar de 6 cifras válido de 15:00 del día de llegada a 12:00 del de salida (configurable); se actualiza al cambiar las fechas, se borra al anular y los caducados se borran unos días después de la salida. Se programa después de la entrega 2 (Planning), que crea los campos de la reserva. El envío automático antes de la entrada es el borrador integraciones/nuki/envio-automatico.
**Aceptación:** con la conexión guardada y la cerradura de cada piso vinculada, «Crear el código de acceso» de una reserva futura crea en Nuki un código válido solo durante la estancia y lo deja en la reserva; «Enviar el código al huésped…» enseña el mensaje, pide confirmación y lo deja en el chat de Avaibook; anular la reserva o cambiar sus fechas actualiza o borra el código; si Nuki no responde, el programa dice por qué y el código se puede seguir apuntando a mano.

## Decisions
- 2026-12-26 13:45 · Creado como borrador (propietario 13:40: «Si podemos integrarnos con Nuki ya sería perfecto»), al repartir en entregas la planilla de reservas. Antes de programar: comprobar en la documentación de Nuki qué permite su API con las cerraduras y el teclado del propietario, y qué cuenta y permisos hacen falta.

- 2026-12-26 13:52 · API de Nuki (documentación oficial docs.nuki.io y foro de desarrolladores; sin llamadas reales todavía): API web en https://api.nuki.io con un token generado en Nuki Web › API › «Generar token de API» (cabecera Bearer; no hace falta OAuth2 ni su dirección de redirección, que es solo para aplicaciones de terceros); la cerradura debe estar en Nuki Web, conectada por wifi o Bridge y con el Keypad emparejado. Códigos de teclado = autorizaciones de tipo 13 (`PUT /smartlock/{id}/auth`, cambio con `POST /smartlock/{id}/auth/{idAuth}`, borrado con `DELETE`), con `allowedFromDate`/`allowedUntilDate`; 6 cifras del 1 al 9, sin empezar por «12» y sin repetir en la cerradura; nombre de hasta 20 caracteres. La API es asíncrona (responde al validar la petición; el resultado se comprueba con GET unos segundos después, sin sondear por debajo de 30 s) y cada cerradura guarda como mucho 200 autorizaciones.
- 2026-12-26 14:00 · Desglose aprobado por el propietario (respuestas 14:00): las dos cerraduras son iguales, con Keypad y wifi, y Nuki Web está activado; el código vale de 15:00 del día de llegada a 12:00 del de salida, configurable; el programa elige el código al azar; el envío automático va en un borrador aparte (integraciones/nuki/envio-automatico). Piezas: (1) «Nuki · Conexión» en Integraciones con el token cifrado por sociedad, «Probar la conexión» y la cerradura de cada piso (activo); (2) «Crear el código de acceso» de una reserva; (3) al reimportar, si cambian las fechas se cambia el código en Nuki, si la reserva se anula se borra, y los caducados se borran unos días después de la salida; (4) «Enviar el código al huésped…» por el API de mensajes de Avaibook, como el enlace de la tasa. Caso b.
- 2026-12-26 14:00 · Reparto de campos con facturacion/reservas/planilla-de-reservas/planning (acordado con su hilo): la entrega 2 crea en VentasPorFacturar CodigoAcceso TEXT(10), CodigoAccesoEnviado DATETIME (vacío, nunca) y HoraLlegada TEXT(5), que no pisa la reimportación, y un método del repositorio de ventas para marcar el envío; este nodo añade después, con su propia migración, VentasPorFacturar.IdAutorizacionNuki (vacío = código apuntado a mano) y las tablas de la conexión y de las cerraduras por piso. Por eso se programa cuando la entrega 2 esté fusionada.
- 2026-12-26 14:00 · El token de pruebas está en un fichero local TokenNuki.txt en el clon del propietario; se añade a .gitignore con los demás ficheros de credenciales locales. En el programa el token se escribe en la conexión y se guarda cifrado.

## Requirements
- 2026-12-26 13:40 · Si podemos integrarnos con Nuki ya sería perfecto.
- 2026-12-26 13:45 · draft: integrar ProContaVF con Nuki para crear el código de acceso de cada reserva, guardarlo en la reserva y enviarlo al huésped por el chat de Avaibook.
- 2026-12-26 14:00 · answer: cerraduras de los pisos → las dos son iguales, tienen Keypad y están conectadas a la wifi; Nuki Web activado.
- 2026-12-26 14:00 · answer: horas de validez del código → de 15:00 a 12:00, configurable (Ok).
- 2026-12-26 14:00 · answer: código elegido al azar por el programa → Ok.
- 2026-12-26 14:00 · answer: envío automático como borrador aparte → Ok.
