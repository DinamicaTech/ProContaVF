---
title: Envío de correo
depends_on: [datos/esquema, datos/persistencia, plataforma/configuracion, documentos, organizacion/sociedades-ejercicios]
threads:
  - 2026-10-28 12:30 · Carga de requisitos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GRNMH95h9tnQp4dmEPHmw1w
  - 2026-10-31 16:58 · Cerrar preguntas pendientes del proyecto | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G7UyrP5eDJV4Ds6CCBozdbu
  - 2026-11-10 19:40 · Desarrollar envío y recepción de correo | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GT4mx65rhF9fy8aRE77SaGH
  - 2026-11-18 19:20 · Diseñar el gestor documental | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GWo8SybrmKimtCP8FKpt7zw
---
## Summary
Cuentas de correo por sociedad y ejercicio, transporte SMTP con evidencia por destinatario y cola durable con intentos, reintentos, lotes y estados que distinguen aceptación, aceptación en parte, fallo e incertidumbre. La procesa la aplicación mientras está abierta, y los adjuntos enviados se conservan como copia inmutable. Código: `src/ProConta.Correo` (`ServicioCorreo`, `TransporteSmtpMailKit`, `CoordinadorCorreo`, `RepositorioCuentasCorreo`, `ServicioPlantillasCorreo`, `ProveedoresCorreo`), migración `20261110_1940_CORREO_SALIENTE` y pruebas en `tests/ProConta.Correo.Tests`.
**Aceptación:** la de spec § 22.

## Decisions
- 2026-10-28 13:30 · Creado en la carga inicial de requisitos.
- 2026-10-31 16:54 · Reintentos automáticos solo ante fallo confirmado; ante incertidumbre nunca se reintenta ni se reenvía automáticamente (resuelve P-11).
- 2026-11-10 19:40 · Cuentas (Q6): una cuenta de correo por sociedad y ejercicio (CuentasCorreo, única por IdSociedadEjercicio), con la dirección que lleva implícito el ejercicio (por ejemplo dinamica2026@proconta.es); la misma cuenta envía (SMTP) y recibe (POP3). Se mantiene en Configuración › Parámetros y tablas, con «Probar envío» y «Probar recepción». La conexión exige cifrado: STARTTLS o TLS implícito; nunca en claro.
- 2026-11-10 19:40 · Contraseñas (Q4): en la propia BD, cifradas con la clave del programa (el mismo cifrado que las claves de AWS de compras), para que funcionen aunque cambie el equipo; nunca vuelven a la pantalla, solo se sustituyen. El propietario acepta que quien tenga la BD y el programa pueda descifrarlas.
- 2026-11-10 19:40 · Aceptación (Q7): un mensaje está «Aceptado» cuando nuestro servidor SMTP lo acepta; la entrega en el buzón del destinatario y los rebotes no se siguen en esta versión. Resultado por destinatario: aceptado o rechazado por el servidor; si se acepta alguno y se rechaza otro, «Aceptado en parte», nunca fallo total. «Incierto» solo cuando la conexión se corta después de enviar el contenido y antes de la respuesta del servidor: no se reintenta solo; el operador lo da por enviado o lo vuelve a enviar aceptando el riesgo de duplicado, con su nombre y motivo.
- 2026-11-10 19:40 · Reintentos (completa la decisión 2026-10-31 16:54, que sigue en vigor): solo ante fallo confirmado y transitorio (respuesta 4xx del servidor o fallo de conexión antes de enviar el contenido), hasta cuatro reintentos a los 5 minutos, 30 minutos, 2 horas y 16 horas, conservando el Message-ID; un rechazo definitivo (5xx) no se reintenta solo. El operador puede reintentar un fallido a mano en cualquier momento.
- 2026-11-10 19:40 · Reenvío: crea un mensaje nuevo, enlazado al original, con su contenido, destinatarios y adjuntos tal como se enviaron, y pide confirmación expresa.
- 2026-11-10 19:40 · Cola durable: cada mensaje se guarda con su Message-ID, destinatarios, contenido y adjuntos antes de conectar con el servidor; la aplicación procesa la cola mientras está abierta (ver correo 2026-11-10 19:40) y, con varias sesiones, una sola la procesa gracias a un turno con caducidad en la BD. Los procesos de más de un correo crean un lote sin abrir ninguna ventana por mensaje y muestran un resumen al final.
- 2026-11-10 19:40 · Adjuntos (Q5): cada adjunto enviado se guarda como copia inmutable con su huella SHA-256 en la carpeta de documentos de la empresa (`<RutaDocumentos>\<ejercicio>\Correo\<mensaje>\`), y la BD guarda su ruta relativa; pasará al motor documental cuando exista. Nunca se modifica el documento original.
- 2026-11-10 19:40 · Desvío de pruebas: parámetro general «Desviar todo el correo a» (Configuracion.CorreoDesviarA); con valor, todo mensaje sale solo a esa dirección, con los destinatarios reales anotados en el propio mensaje y en el registro, y las pantallas lo avisan. En la BD de pruebas se pone a la dirección del propietario.
- 2026-11-10 20:05 · Hecho (entrega 1): esquema (versión 33), cuenta de correo en Parámetros y tablas con «Probar envío» y «Probar recepción», plantillas de correo por empresa, cola durable con turno entre sesiones, reintentos, reenvío, cancelación y resolución de inciertos, desvío de pruebas y transporte SMTP con resultado por destinatario y clasificación por fase. El cifrado de secretos pasa a `ProConta.Nucleo.Seguridad.SecretoProtegido`, compartido con compras. Pruebas: 26 sin BD (con un servidor SMTP local: aceptado, aceptado en parte, rechazo temporal y definitivo, corte tras el contenido = incierto, contraseña mala, sin cifrado no se envía la contraseña) y 14 contra Access. Pendiente de validar con la cuenta real de pruebas.
- 2026-11-11 10:46 · Validado por el propietario con la cuenta de pruebas (correo recibido): el nodo deja de ser borrador.
- 2026-11-16 14:05 · En la copia de pruebas (Configuracion.EntornoPruebas) no sale ningún mensaje sin desvío: queda Fallido con el motivo y cómo poner el desvío (plataforma/entorno-pruebas).
- 2026-12-02 19:34 · Derived from facturacion/pantallas: un mensaje puede tener varios orígenes (varias facturas en un correo). `MensajeNuevo.OrigenesAdicionales`; con alguno, `EncolarAsync` guarda todos (también el primero, que sigue en MensajesCorreo) en la tabla nueva OrigenesMensajeCorreo (migración 20261202_1940_CORREO_VARIOS_ORIGENES); el registro filtrado por origen encuentra el mensaje por cualquiera de ellos y el reenvío los copia.
- 2026-12-13 20:50 · Origen «CERTIFICADO»: contabilidad/modelos-tributarios/certificados envía un correo por tercero con sus documentos por `EnviarLoteAsync` (lote «Certificados <año>»); cada documento es un origen del mensaje y la pantalla anota la fecha de envío cuando el mensaje queda aceptado.
- 2026-12-31 12:20 · Origen «Documento» (integraciones/whatsapp E7c): «Enviar por correo…» de Documentos abre el compositor con un solo mensaje para todos los documentos elegidos (cada uno es un origen, `OrigenesAdicionales`), dirigido al email principal de cada destinatario (Terceros.Email o, si no tiene, el primero activo de sus contactos), que se puede cambiar antes de enviar; si alguno no tiene email, el compositor lo avisa.

## Requirements
- 2026-10-28 12:28 · From sources/01_ESPECIFICACION_FUNCIONAL.docx § 22 RF-COR-04..07: cuentas y secretos, coordinador saliente, reintento/reenvío, no duplicar transporte
- 2026-10-28 12:28 · From sources/traspaso-2026-10-03/referencias/GestorCorreo/docs/: contratos anteriores
- 2026-10-28 12:28 · draft: Implementar el envío de correo y los lotes con seguimiento.
- 2026-10-28 12:28 · [answered 2026-10-31 16:54] question: P-11 ¿política de reintentos automáticos? (a) solo ante fallo confirmado, nunca ante incertidumbre ✅ (b) ninguno automático
- 2026-10-31 16:54 · 6. a
- 2026-10-31 16:54 · answer: P-11 reintentos automáticos → (a) solo ante fallo confirmado, nunca ante incertidumbre
- 2026-11-10 19:26 · answer: Q4 contraseñas → B, en la propia BD para que siga funcionando aunque se cambie de ordenador
- 2026-11-10 19:26 · answer: Q5 adjuntos enviados → A. De hecho, hay que poder consultar los emails enviados y poder acceder a los adjuntos si los hubiesen
- 2026-11-10 19:26 · answer: Q6 cuentas → B, no siempre la fecha de la factura indica el ejercicio y, además, para solicitar, por ejemplo, un balance, hay que poder indicar de alguna forma el ejercicio, por lo que, una de dos, o la cuenta lo lleva implícito (Dinamica2026@procontavf.com) o se explicita en el subject o boy, pero corremos el riesgo de que no se indique el ejercicio y estemos en una zona ambigua a la hora de procesar el correo.
- 2026-11-10 19:26 · answer: Q7 incierto → con el protocolo SMTP sabemos si el correo a sido aceptado por el servidor de correo destinatario, con eso ya tendríamos suficiente, no ?
- 2026-11-10 19:26 · answer: Q10 pruebas → dinamica2026@proconta.es, pop3 server: email.dinamica.tech port 110, smtp server: email.dinamica.tech port 587. Todos los correos redirigidos a <correo del propietario>
- 2026-11-10 19:26 · Reintentos: ok, pero añade un cuarto intento a las 16 horas
- 2026-11-10 19:26 · Reenvios: Ok
- 2026-11-11 10:45 · Ok, pruebas realizadas. Correo recibido. Todo ok.
- 2026-11-16 14:05 · Derived from plataforma/entorno-pruebas: en pruebas, no se envía nada sin desvío.
- 2026-11-18 19:20 · Derived from documentos: los adjuntos guardados de cada mensaje se registran en el gestor documental vinculados al mensaje; si ya son un documento (el PDF de una factura), solo se les añade el vínculo.
- 2026-12-04 19:12 · Derived from facturacion/contratos: envío del aviso de revisión de renta IPC/IRAV a los emails de facturas del cliente, con plantilla editable y su registro.
- 2026-12-11 21:20 · Derived from usabilidad/splash-screen: el envío en lote saca el aviso de espera a los 0,5 s con «Correo n de N · referencia» y el paso (preparar, enviar); si sigue a validar o generar, va en el mismo aviso.
- 2026-12-13 20:06 · Derived from contabilidad/modelos-tributarios/certificados: el envío de certificados es un origen más del correo: un correo por tercero con todos sus documentos, visible en el seguimiento de lotes.
- 2026-12-23 10:45 · Derived from plataforma/automatizaciones: los correos de resumen de las automatizaciones son un origen más del correo (TipoOrigen «Automatizacion»): el agente sin pantalla los encola y los envía en el momento a los administradores, desde la cuenta del ejercicio, con asunto fijo por acción; en la copia de pruebas los desvía el desvío de siempre.
