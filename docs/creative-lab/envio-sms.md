---
title: Envío SMS
depends_on: [integraciones/whatsapp, plataforma/mantenimiento/conexion-aws]
status: idea
threads:
  - 2027-01-02 12:40 · Analizar el envío de SMS con Amazon | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9GcjjEkyQe9hfLEzMsjokD
---
## Summary
Enviar SMS desde ProContaVF con el servicio de SMS de Amazon (AWS End User Messaging SMS) como canal alternativo a WhatsApp y al correo, para los clientes y huéspedes que no tienen WhatsApp: todo el mundo tiene SMS.
Aprovecharía la conexión con AWS que ya existe (plataforma/mantenimiento/conexion-aws) y el intermediario de AWS de WhatsApp y Nuki, que funciona con el equipo apagado. A diferencia de WhatsApp, el SMS no necesita plantillas aprobadas por nadie.
**Valoración (2027-01-02):** viable y barato en volumen bajo (0,07 $ por SMS a España), pero en España el remitente con nombre exige registro en la CNMC con el certificado de la sociedad, y un SMS no admite ficheros ni conversación. Pendiente de las respuestas del propietario a las preguntas de Requirements.

## Decisions
- 2027-01-02 12:40 · Creado como idea en el laboratorio, a petición del propietario. No se programa nada ni se crea ni cambia nada en AWS mientras sea una idea.
- 2027-01-02 12:40 · Debate, datos de AWS consultados el 2027-01-02 ([registro en España](https://docs.aws.amazon.com/sms-voice/latest/userguide/registrations-spain.html), [remitentes](https://docs.aws.amazon.com/sms-voice/latest/userguide/sender-id.html), [precios](https://aws.amazon.com/end-user-messaging/pricing/) y su CSV por país):
  - **Precio por SMS enviado (USD, cualquier tipo de remitente):** España 0,07; Portugal 0,0303; Reino Unido 0,05; Francia 0,074; Italia 0,08; Alemania 0,107; Países Bajos 0,119. AWS avisa de que cambian a menudo.
  - **Tamaño del mensaje:** un SMS son 160 caracteres con el alfabeto básico, pero 70 si el texto lleva caracteres fuera de él (á, í, ó, ú, emojis…). Un texto largo o con tildes se cobra como varios SMS. Conviene mensajes cortos, sin tildes de las que no están en el alfabeto básico, y con un enlace para el detalle.
  - **Remitente en España:** (1) nombre alfanumérico de 3 a 11 caracteres (p. ej. «EasyBook»), solo de salida: hay que registrarlo antes en el registro de alias de la CNMC con certificado digital de la sociedad, y desde el 15/9/2026 las operadoras bloquean los no registrados (AWS los manda como «NOTICE» y pueden no llegar); la CNMC resuelve en unos 10 días hábiles; el nombre debe identificar a la empresa. (2) Número español propio (long code), unos 20 $ al mes, sin registro en la CNMC, y es el único que permite recibir respuestas. Los números cortos están parados en España.
  - **Al extranjero:** Francia, Alemania, Italia y Países Bajos aceptan el nombre sin registro; Reino Unido exige registro; EE. UU. no admite nombre y pide un número propio de allí.
  - **Lo que no hace un SMS:** no lleva PDF ni imágenes (solo un enlace), no hay estado «leído» (sí entregado o fallido) y, sin número propio, el cliente no puede contestar.
  - **Frente a WhatsApp:** no depende de que Meta apruebe plantillas (hoy rechaza la de cómo entrar en el piso), llega a cualquier móvil, pero cada mensaje cuesta más y no hay conversación.
  - **Cuenta de AWS:** las cuentas nuevas de SMS empiezan en modo de pruebas (solo a números verificados) y con un límite de gasto mensual bajo; hay que pedir a AWS el paso a producción y subir el límite. Dato por confirmar en la consola cuando se construya.
  - **Cómo encajaría:** una opción «SMS» en «Avisos por» de la ficha del tercero y en la reserva, el envío del código de Nuki y del enlace de la tasa por el intermediario de AWS (integraciones/nuki/envio-automatico) cuando el huésped no tiene WhatsApp, y el historial de SMS junto al de WhatsApp. Necesita un permiso más para el usuario de AWS (enviar SMS) y guardar el gasto.

## Requirements
- 2027-01-02 12:33 · idea: Analizar la opción de envío de SMS usando Amazon WS (AWS) desde ProContaVF.
- 2027-01-02 12:36 · Como canal alternativo, no todo el mundo tiene Whatsapp, pero todos tienen SMS.
- 2027-01-02 12:40 · question: ¿Para qué se usaría el SMS? Opciones: (a) solo en las reservas, para el código de Nuki y el enlace de la tasa cuando el huésped no tiene WhatsApp; (b) también para los avisos a clientes, como tercera opción de «Avisos por»; (c) además, de respaldo automático cuando un WhatsApp falla o no se entrega en un tiempo. Recomendación: (a) y (c) primero, que es donde falta hoy un canal; (b) después si hace falta.
- 2027-01-02 12:40 · question: ¿Qué remitente? Opciones: (a) nombre alfanumérico registrado en la CNMC, uno por sociedad o por marca (gratis en AWS, solo salida, trámite con el certificado de la sociedad); (b) número español propio (unos 20 $/mes, sin trámite, permite respuestas); (c) los dos. Recomendación: (a), porque el huésped ya puede contestar por el chat de Avaibook o por WhatsApp y un nombre da más confianza que un número.
- 2027-01-02 12:40 · question: ¿Quién envía? Opciones: (a) el intermediario de AWS, que funciona con el equipo apagado, como el aviso de llegada de Nuki; (b) ProContaVF desde el equipo, como los avisos que pide el operador; (c) los dos según el caso. Recomendación: (c): los envíos automáticos de las reservas desde el intermediario y los que pide el operador desde el programa.
- 2027-01-02 12:40 · question: ¿Textos propios para el SMS o el mismo texto que el WhatsApp? Opciones: (a) texto corto propio por tipo de mensaje y por idioma, con un enlace para el detalle, para que quepa en un SMS; (b) el mismo texto del WhatsApp, aunque ocupe varios SMS. Recomendación: (a).
