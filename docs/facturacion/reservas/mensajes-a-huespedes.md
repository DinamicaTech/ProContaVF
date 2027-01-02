---
title: Mensajes a huéspedes
depends_on: [facturacion/reservas/impuesto-turistico/enlace-para-el-huesped, facturacion/reservas/planilla-de-reservas, facturacion/reservas/web-de-reservas/guia-del-huesped, integraciones/whatsapp, integraciones/nuki/envio-automatico]
status: draft
threads:
  - 2026-12-28 10:25 · Mejorar los mensajes a los huéspedes | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G1eoDGQGQKAbTa2TbE6Ru5d
mockups:
  - 2026-12-28 14:40 · Mensajes a huéspedes · pestaña (v2) | https://claude.ai/artifact/6mdvPbBjmUpDP42sXiHZ4q | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G1eoDGQGQKAbTa2TbE6Ru5d | mockups/mensajes-a-huespedes.png
---
## Summary
Borrador. Desde el 2026-12-31 la pantalla no está en Ventas › Avaibook: es la pestaña «Mensajes a huéspedes» de la ficha de Avaibook en Parámetros y tablas › Integraciones (validada por el propietario el 2027-01-02). Programada el 2026-12-29 la pestaña «Mensajes» de Ventas › Avaibook (esquema 152), validada por el propietario en producción el 2026-12-30; las traducciones siguen pendientes. Los mensajes que recibe el huésped de un piso turístico desde que reserva hasta que se va: su secuencia, quién envía cada uno y cuándo, sus textos, y una pestaña «Mensajes» en Ventas › Avaibook que los reúne y ayuda a copiarlos a Avaibook. Viene de la idea del laboratorio creative-lab/mensajes-de-bienvenida-avaibook.
Decidido (2026-12-28): siete mensajes cortos en lugar de los de hoy. Los fijos por piso los envía Avaibook con sus plantillas automáticas (con formato HTML, un idioma por huésped, atadas a la reserva confirmada, al check-in y al check-out, y con PDF adjunto en tres de ellos), sin depender del equipo del propietario; ProContaVF envía solo lo que nadie más sabe: «¿cuántos sois?», el enlace de la tasa y el código de la puerta (integraciones/nuki/envio-automatico). La tasa se paga en el check-in; no se pide foto del documento; en una reserva para el mismo día salen todos de golpe. Avaibook no tiene API para sus plantillas, así que se pegan a mano: la pestaña «Mensajes» es un asistente de copiar y pegar, con el texto base en español, los datos fijos de cada piso y las traducciones.
Hecho: la propuesta de los siete mensajes en español (página «Mensajes a huéspedes · propuesta», `sources/maquetas/MensajesHuespedes`), con el HTML del primero para probar el formato en Avaibook. Probado por el propietario (2026-12-28): la plantilla de Avaibook llega con formato y con emojis. Las personas de la reserva ya no se piden en las plantillas de Avaibook: las pide ProContaVF con un enlace (mensaje 1b). Pendiente: que el propietario revise los textos (v2, con emojis) y vea cómo llega el formato a un huésped de Airbnb y de Booking; que revise la maqueta de la pestaña «Mensajes» (v2); las traducciones (inglés, alemán, francés e italiano); y programar la pestaña, en otro hilo y con validación. La guía del huésped y sus PDF son facturacion/reservas/web-de-reservas/guia-del-huesped.
**Aceptación:** el propietario da por buenos los textos y la secuencia; un envío de prueba desde Avaibook llega con formato; la pestaña «Mensajes» enseña cada mensaje con quién lo envía y cuándo, y deja copiar asunto y cuerpo de cada piso e idioma para pegarlos en Avaibook.

## Propuesta de textos (v2, 2026-12-28; la versión en vigor, con formato y numeración del 1 al 7, es la página «Mensajes a huéspedes · propuesta»)
Texto plano, sin HTML ni emojis (Avaibook los rompe); «▶» y rayas como únicos adornos. Entre corchetes, lo que cambia en cada reserva o piso. Los mensajes de Avaibook (A) se escriben una vez por idioma en su plantilla y el huésped recibe solo el suyo; los de ProContaVF (P) llevan el inglés y debajo el español. Quien envía: A = automático de Avaibook, P = ProContaVF.

**1 · Al reservar (A)**
```
Hola [nombre]:

Gracias por tu reserva. Será un placer recibiros en [piso].

▶ TU RESERVA
Entrada: [fecha], a partir de las 15:00 h
Salida: [fecha], hasta las 11:00 h

▶ QUÉ NECESITAMOS DE TI
Dinos cuántos vendréis: adultos, niños (con su edad), bebés y mascotas.

▶ A TENER EN CUENTA
- La entrada es autónoma, con un código que recibirás el día de llegada.
- Puedes entrar hasta las 23:00 h. Más tarde no podemos garantizar que nos localices si surge algo.
- La tasa turística no está incluida y se paga en el check-in.
[- Aviso temporal: obras en las zonas comunes del edificio, no en el piso.]

Unos días antes de llegar te enviaremos las instrucciones.

Marta
```

**1b · Recordatorio «¿cuántos sois?» (P, solo si la reserva sigue sin personas a [n] días de la entrada)**
```
Hola [nombre]:

Para preparar el piso necesitamos saber cuántos vendréis: adultos, niños (con su edad), bebés y mascotas. Gracias.

Marta
```

**2 · Registro de viajeros, unos 5 días antes (A, el Fast Check-in de Avaibook tal como sale hoy)**
Sin cambios; si Avaibook deja editar el texto, acortarlo a: para qué es, el enlace y que se puede rellenar en varias veces.

**3 · Preparación de la llegada, 2 días antes (A)**
```
Hola [nombre]:

En dos días os esperamos en [municipio].

▶ HORA DE LLEGADA
¿A qué hora pensáis llegar? Así estaremos pendientes del teléfono.

▶ REGISTRO DE VIAJEROS
Si aún no lo has hecho, completa el Fast Check-in que te enviamos: es obligatorio para todos los huéspedes.

▶ TASA TURÍSTICA
No está incluida en la reserva y se paga en el check-in.
Si prefieres dejarla pagada antes de llegar, recibirás un enlace para pagarla con tarjeta o PayPal.

▶ GUÍA DEL PISO
Cómo llegar, vídeos del acceso y del parking, y todo lo del piso:
https://easybookspain.com/[piso]

El día de llegada recibirás el código de acceso.

Marta
```

**4 · Acceso, el día de llegada por la mañana (A; el código de la puerta lo envía P en un mensaje aparte)**
```
▶ CÓMO ENTRAR EN [PISO]

[dirección, escalera y puerta]
[enlace de Google Maps]
Entrada a partir de las 15:00 h

▶ 1. PUERTA DE LA CALLE
Abre la caja de llaves con el código [código de la caja] y abre con esa llave la puerta peatonal.
IMPORTANTE: devuelve la llave a la caja, ciérrala y mueve los números. Tu llave está dentro del piso.

▶ 2. PUERTA DEL PISO
[escalera, planta y puerta]
Teclea en el teclado negro de la pared el código de 6 cifras que recibirás en otro mensaje.

▶ 3. DENTRO
En el mueble del comedor están la llave del recinto y el mando del parking.

▶ 4. PARKING (plaza [n])
Recoge antes el mando dentro del piso. [cómo aparcar, en una línea]
En nuestra calle solo aparcan residentes; en las calles cercanas hay zona verde.

▶ WIFI
Red: [red]
Contraseña: [contraseña]
Llega hasta la puerta del piso, por si te quedas sin datos al entrar.

▶ SI NECESITAS AYUDA
Marta: [teléfono], hasta las 23:00 h

Guarda una captura de este mensaje por si llegas sin conexión.
Vídeos y fotos del acceso: https://easybookspain.com/[piso]
```

**4b · Código de acceso (P, como hoy, por Avaibook y WhatsApp)**
```
Tu código para la puerta del piso: [código de Nuki]
Vale desde las [hora] del [fecha] hasta las [hora] del [fecha].
```

**5 · Bienvenida y normas, la tarde de la llegada (A)**
```
Bienvenidos. Esperamos que ya estéis instalados.

▶ WIFI
Red: [red]
Contraseña: [contraseña]

▶ NORMAS BÁSICAS
- No se fuma dentro del piso; en el balcón sí.
- Sin ruido a partir de las 22:00 h, también en la piscina.
- Prohibido saltar del balcón a la piscina.
- La puerta de la comunidad, siempre cerrada.
- La basura, a los contenedores de la calle, nunca en el recinto.
- Con el aire acondicionado encendido, ventanas cerradas; apágalo si salís varias horas.
- Las toallas no salen del piso.
- Las mascotas no suben al sofá.

El resto (electrodomésticos, alrededores, transporte) está en la guía:
https://easybookspain.com/[piso]

Y la norma principal: disfrutad de la estancia.

Marta
```

**6 · Salida, el día anterior (A)**
```
Hola [nombre]:

Mañana es vuestra salida, hasta las 11:00 h.

- Tirad la basura y las botellas en los contenedores de la calle.
- Dejad las llaves y el mando del parking en el mueble del comedor.
- Cerrad ventanas y apagad el aire acondicionado.
[- Si la tasa turística sigue pendiente: cómo pagarla.]

Gracias por alojaros con nosotros y buen viaje.

Marta
```

**Guía del piso en easybookspain.com (pública, sin códigos, wifi ni datos del huésped):** cómo llegar y mapa; acceso paso a paso con fotos y vídeos; parking y zona verde con sus horarios; normas completas; electrodomésticos y aire acondicionado; contenedores; piscina; supermercados, restaurantes, farmacia y urgencias; transporte a Barcelona y al aeropuerto; salida; contacto. En español, inglés, alemán, francés e italiano, con el inglés cuando falte uno. Un QR dentro del piso lleva a ella.

## Propuesta de conjunto (v1, 2026-12-28)
Cuatro piezas, a debatir; nada se programa mientras sea una idea.

**1 · Secuencia, disparador y canal.** A = plantilla automática de Avaibook (correo y conversación de la reserva, en el idioma del huésped); P = ProContaVF (chat de Avaibook y WhatsApp).

| Nº | Mensaje | Quién | Disparador | Adjunto |
|---|---|---|---|---|
| 1 | Confirmación | A | Reserva confirmada, en el momento | — |
| 1b | «¿Cuántos sois?» | P | Unos días antes de la entrada, solo si la reserva no tiene personas | — |
| 2 | Registro de viajeros | A | El Fast Check-in de Avaibook, como hoy | — |
| 3 | Preparación de la llegada | A | Check-in, 2 días antes, por la mañana | — |
| 3b | Enlace de la tasa | P | Automatización ya hecha (X días antes) | — |
| 4 | Acceso | A | Check-in, el mismo día, a primera hora, con «enviar aunque la reserva llegue con menos antelación» | PDF «Guía de llegada» |
| 4b | Código de la puerta | P | Al crearse el código de Nuki | — |
| 5 | Bienvenida y normas | A | Check-in, el mismo día, por la tarde | — |
| 6 | Salida | A | Check-out, 1 día antes, por la tarde | — |

Reserva para el mismo día (puede llegar minutos antes de la entrada), decidido el 2026-12-28 14:22: se envían todos los mensajes que tocarían, de golpe (el 3 y el 4 con «enviar aunque la reserva llegue con menos antelación»). El código de Nuki no puede depender de Marta ni de que el equipo esté encendido: ver la decisión del 2026-12-28 14:35 y su pregunta.

**2 · Dónde se escriben los mensajes (decidido: asistente de copiar y pegar).** El API de Avaibook no tiene llamadas para sus plantillas, así que el texto se pega a mano en su editor, por piso y por idioma (unos 6 mensajes × 2 pisos × 5 idiomas). Los textos viven en ficheros del repositorio: el mensaje base en español con formato, sus parámetros de Avaibook, lo fijo de cada piso (caja de llaves, wifi, parking) y las traducciones, escritas una vez con ayuda de Claude y revisadas. De ellos se genera una página con la vista previa de cada mensaje y un botón «Copiar» por piso e idioma (asunto y cuerpo en HTML), más el recordatorio del evento y la programación que hay que elegir en Avaibook. Una pantalla dentro de ProContaVF queda para más adelante, si esto se queda corto.

**3 · PDF adjuntos (decidido).** Por piso e idioma: «Guía de llegada» en el mensaje 4 (cómo entrar con fotos, parking, wifi, teléfono y las normas de la comunidad), normas en el mensaje 5 e instrucciones de salida en el 6. Pensados para verlos sin conexión. Sin códigos de Nuki (el adjunto es fijo de la plantilla). Salen del mismo contenido que la guía web, para no escribirlo dos veces. Límite de 1 a 3 MB, que obliga a fotos ligeras.

**4 · Guía del huésped en easybookspain.com.** Web «oculta»: páginas que no se enlazan desde la web de reservas ni se indexan en buscadores, a las que se llega por el enlace de los mensajes, el PDF y un QR dentro del piso. Oculta no es privada: quien tenga el enlace la ve, así que sigue sin códigos ni wifi. Estructura por piso: portada con acceso a las subpáginas (cómo entrar, parking, normas de la comunidad, comercios, restaurantes, actividades, cómo llegar a Barcelona, salida, contacto). Direcciones cortas y en minúsculas, con el idioma delante salvo en español: `/castelldefels133/`, `/castelldefels133/shopping`, `/en/castelldefels133/activities`. Los dos pisos están en Castelldefels: lo común (actividades, cómo llegar a Barcelona, transporte) se escribe una sola vez y se enseña dentro de la guía de cada piso, con su propia dirección, para que el huésped no salga de la guía de su piso; restaurantes y comercios cercanos tienen su parte común y lo propio de cada piso. Contenido en ficheros de la web, como los textos propios de la web de contenidos (sin gestor), en sus cinco idiomas con el inglés de reserva.

## Decisions
- 2026-12-28 10:25 · Creado como idea en el laboratorio, a petición del propietario. No se construye nada mientras sea una idea.
- 2026-12-28 10:25 · Punto de partida: el análisis de ChatGPT que aporta el propietario (conversación compartida «Organizar mensaje de reserva», leída entera el 2026-12-28). Lo que propone: separar la información por momentos (al reservar, registro de viajeros unos 5 días antes, preparación de la llegada 2 días antes con tasa y hora de llegada, acceso el día de la llegada, bienvenida y normas después de entrar, salida el día anterior); un solo idioma por huésped; solo el nombre de pila; el importe de la tasa ya calculado; el mensaje de acceso autosuficiente (dirección, códigos, pasos, parking, teléfono) por si llegan sin cobertura, con los códigos repetidos dentro de los pasos; la pregunta «¿cuántos sois?» solo como recordatorio si no han contestado; el aviso de obras como bloque temporal; y una guía web por piso con URL corta y fija, pública, sin códigos, que se pueda consultar sin conexión, más un QR dentro del piso.
- 2026-12-28 10:25 · Comprobado por el propietario en Avaibook (según esa conversación): el HTML se ve bien en el chat, pero el correo que avisa del mensaje lo enseña sin interpretar, así que los mensajes van en texto plano; los emojis (caracteres de 4 bytes) salen como «????»; «▶» y los caracteres del plano básico sí salen; las URL escritas tal cual salen como enlaces.
- 2026-12-28 10:25 · Lo que ya existe y condiciona la idea: ProContaVF ya envía el enlace de la tasa (con el importe calculado en la web de huéspedes) y el código de acceso de Nuki por el chat de Avaibook y por WhatsApp a la vez (integraciones/whatsapp entrega 5, PR 551), y lee la conversación de Avaibook de cada reserva; el envío automático lo hace el agente de plataforma/automatizaciones, que necesita el equipo del propietario encendido; el intermediario de AWS de WhatsApp funciona sin el equipo, pero hoy solo recibe; los mensajes automáticos de Avaibook salen desde su nube sin depender de nada nuestro; las plantillas de WhatsApp sí admiten emojis y negrita, así que el mismo mensaje tendría dos formatos; la web de contenidos se rellena de Avaibook, que no tiene los textos de una guía de llegada (acceso, parking, normas), y la web de huéspedes de la tasa está en inglés, francés, alemán, italiano, portugués y español.
- 2026-12-28 10:25 · Postura de partida del hilo sobre quién envía: reparto. Avaibook envía solo lo que es texto fijo por piso (confirmación, registro de viajeros, preparación de la llegada, acceso con la caja de llaves y los pasos, normas, salida); ProContaVF envía solo lo que nadie más sabe (código de Nuki y enlace de la tasa con su importe). Si el equipo está apagado, el huésped recibe igualmente cómo entrar y solo falta el código, que se puede mandar a mano. Llevar el envío de ProContaVF a la nube (AWS) quitaría ese riesgo, pero es bastante más trabajo y queda como alternativa.
- 2026-12-28 10:25 · Correcciones del hilo a los textos propuestos: el mensaje de la tasa debe llevar el enlace de cobro propio, no el Bizum y el PayPal genéricos (y decidir si el metálico sigue ofreciéndose); hoy un mensaje dice que la tasa se paga en el check-in y otro que antes de llegar, hay que dejar un solo criterio; la foto del DNI por WhatsApp duplica el Fast Check-in de Avaibook. Sin comprobar por el hilo: lo que dice ChatGPT sobre la AEPD y las fotos de documentos, y sobre la tarifa de la tasa desde abril de 2027 (la tarifa la lleva ya el impuesto turístico por fechas).
- 2026-12-28 10:50 · Respuestas del propietario (10:40): envío repartido (Avaibook lo fijo; ProContaVF el código de Nuki, el enlace de la tasa y el recordatorio de «¿cuántos sois?» cuando la reserva no tiene personas); idioma del huésped si se tiene y, si no, inglés y español en el mismo mensaje con el inglés primero; la tasa se paga en el check-in; se deja de pedir la foto del documento y queda el Fast Check-in; guía pública por piso en easybookspain.com sin códigos ni wifi, en español, inglés, alemán, francés e italiano. Sustituye a la postura de partida del hilo en la tasa (proponía pagar antes de llegar) y en los idiomas de la guía (proponía dos).
- 2026-12-28 10:50 · Idioma del huésped, comprobado en la especificación del API de Avaibook (Owner API 1.0, leída el 2026-12-28 sin token ni llamadas): la reserva que se lee no trae el idioma; `travellerLanguage` (Spanish, English, Catalan, German, French, Italian, Portuguese, Dutch, Russian) solo existe al crear una reserva. ProContaVF no lo tiene, salvo aproximarlo por el prefijo del móvil, como ya hace WhatsApp (+34 español, el resto inglés). Para los mensajes que envía Avaibook, depende de si su panel deja un texto por idioma: lo tiene que mirar el propietario. Mientras tanto, inglés y español en el mismo mensaje.
- 2026-12-28 10:50 · Primera versión de los textos en español, en el apartado «Propuesta de textos»: seis mensajes (reserva, registro, preparación, acceso, bienvenida, salida) más el recordatorio de personas y el del código. El mensaje de acceso no lleva el código de Nuki, que sale aparte desde ProContaVF; lleva todo lo demás para entrar sin conexión. Sin datos reales en el repositorio: dirección, códigos y teléfonos van entre corchetes.
- 2026-12-28 11:00 · Respuestas del propietario (10:54): el mensaje de dos días antes ofrece el enlace de cobro de la tasa a quien quiera dejarla pagada, aunque la tasa se paga en el check-in; el wifi va en los mensajes y además antes de entrar, en el de acceso, por si el huésped se queda bloqueado en la puerta (se repite en el de bienvenida). Textos pasados a v2.
- 2026-12-28 11:00 · Idioma en Avaibook, comprobado por el propietario en su panel (captura de «Nueva plantilla»): cada plantilla de mensaje automático tiene una pestaña por idioma, nueve en total (español, inglés, italiano, portugués, catalán, francés, alemán, neerlandés y ruso), con asunto y descripción propios, así que los mensajes que envía Avaibook van en un solo idioma, el del huésped. Sustituye en eso a «inglés y español en el mismo mensaje» del 2026-12-28 10:50, que queda solo para los mensajes de ProContaVF. La plantilla tiene además destinatarios con parámetros automáticos (botón «#»), un editor con formato y código HTML, y adjunto en PDF de hasta 3 MB; según lo que ha visto el propietario, el HTML no llega formateado al gestor de correo del huésped y el adjunto tampoco llega, por lo que se mantiene el texto plano y no se cuenta con adjuntos. Sin comprobar: qué idioma recibe un huésped cuyo idioma está vacío en la plantilla.
- 2026-12-28 11:10 · Ayuda de Avaibook leída a petición del propietario (artículos «Mensajes automáticos: cómo crear y configurar plantillas», del 7/09/2026, y «Parámetros para personalizar plantillas de email», del 15/01/2026). Lo que da para esta idea: a) cada plantilla es un correo al viajero (`#viajero_email#`), automática o manual (las automáticas también se pueden enviar a mano desde la ficha de la reserva); b) una plantilla, un solo evento: reserva confirmada, reserva cancelada, check-in, check-out o registro de huéspedes completado; en check-in y check-out se elige «X días antes o después» y la hora aproximada, y en el check-in «enviar aunque la reserva llegue con menos antelación»; en los otros, en el momento o X días y horas después; c) cada plantilla se asocia a todos los alojamientos o a los elegidos, y a los orígenes (manuales, motor, canales, con elección de canal), así que caben plantillas distintas por piso con sus datos fijos; d) idioma por pestañas, sin traducción automática; e) no se pueden duplicar plantillas; f) hay «envío de prueba» a un correo, con datos ficticios y sin adjunto; g) adjunto en PDF de 1 MB según el artículo (3 MB según la pantalla).
- 2026-12-28 11:10 · Parámetros de Avaibook útiles para los textos (se insertan con «#»): `#viajero_solo_nombre#`, `#f_entrada#`, `#f_salida#`, `#hora_check_in#`, `#hora_check_out#`, `#numero_noches#`, `#ocupacion#`, `#idioma_reserva#`, `#nombre_alojamiento#`, `#direccion_alojamiento#`, `#localidad#`, `#mapa_alojamiento#`, `#enlace_fastcheckin#`, `#tasa_turística#`, `#codigo_acceso#`, `#link_acceso#`, `#notas_internas#` y `#url_conversacion#`. Con ellos el flujo propuesto cabe entero en Avaibook: 1 al confirmarse la reserva; 2 su Fast Check-in; 3 dos días antes del check-in; 4 el día del check-in por la mañana; 5 el día del check-in por la tarde; 6 un día antes del check-out. Los corchetes de los textos pasan a parámetros donde existen; los datos fijos del piso (caja de llaves, wifi, parking) se escriben en la plantilla de cada piso.
- 2026-12-28 11:10 · Sin resolver sobre el código: `#codigo_acceso#` existe como parámetro, pero la ayuda no dice si es un dato fijo del alojamiento o de cada reserva ni dónde se rellena. Si fuera de la reserva y ProContaVF pudiera escribirlo, Avaibook enviaría también el código de Nuki desde su nube; el API de propietario (leído el 2026-12-28) no tiene ninguna llamada para modificar una reserva existente (solo crear, confirmar y rechazar), así que por el API no se puede y el código sigue saliendo de ProContaVF. Tampoco se sabe si `#tasa_turística#` da un importe aprovechable con la configuración actual: se ve con un envío de prueba.
- 2026-12-28 14:05 · El código de acceso de Nuki no pasa por Avaibook (propietario 13:58: sería dar un rodeo, porque primero habría que informar del código a Avaibook): sigue saliendo de ProContaVF. Se descarta el parámetro `#codigo_acceso#`.
- 2026-12-28 14:05 · Las plantillas de mensajes automáticos de Avaibook sí envían HTML, comprobado por el propietario: el HTML que genera su editor (párrafos con estilo, p. ej. `<p style="line-height: normal;">Hello <strong>world</strong></p>`) llega bien formateado en el correo; lo que salía sin interpretar era HTML escrito a mano en un mensaje del chat. Los textos de las plantillas de Avaibook pueden llevar formato (negrita, títulos, listas, enlaces con texto). Sustituye, para esas plantillas, a «se mantiene el texto plano» del 2026-12-28 11:00; los mensajes que deja ProContaVF en el chat de la reserva siguen en texto plano. Sin comprobar: cómo llega una plantilla con formato a un huésped de Airbnb o de Booking (que reciben por el buzón de su plataforma), y si los emojis llegan bien por esta vía. El propietario no ve en pantalla cómo insertar parámetros en el cuerpo; según la ayuda se escribe «#» dentro de la descripción y sale la lista.
- 2026-12-28 14:20 · Comprobado por el propietario (14:09): el «#» dentro del cuerpo de la plantilla enseña todos los parámetros (no en el asunto, ni con el editor en modo HTML); el editor no deja insertar emojis, falta probarlos escribiéndolos en HTML; la plantilla puede llevar un PDF adjunto. La prueba de cómo llega el formato se hará con un mensaje y un inquilino de prueba.
- 2026-12-28 14:20 · El propietario amplía la idea (14:09) a cuatro piezas: la secuencia de mensajes con el disparador y el canal de cada uno, incluido el caso de la reserva para el mismo día; una pantalla donde configurar los mensajes base en español con formato, que sirva de asistente para crearlos en los demás idiomas; PDF adjuntos cuidados; y easybookspain.com como páginas de ayuda del huésped, en una web oculta por piso con subpáginas. El hilo lo ordena en el apartado «Propuesta de conjunto», con sus recomendaciones. Supuesto del propietario, sin comprobar: si el idioma del huésped no está en la plantilla, Avaibook envía el inglés.
- 2026-12-28 14:20 · Si la idea sale del laboratorio, lo hará en piezas separadas: los textos y su alta en Avaibook (sin programar), la guía del huésped (hija de facturacion/reservas/web-de-reservas/web-de-contenidos), el PDF, y la pantalla o página de mensajes.
- 2026-12-28 14:35 · Respuestas del propietario (14:22). Secuencia: conforme. Reserva para el mismo día: se envían todos los mensajes que tocarían, de golpe. Mensajes: asistente de copiar y pegar, con los textos en ficheros del repositorio y una página con botones de copiar por piso e idioma. PDF: la guía de llegada, que incluye las normas de la comunidad, y también PDF de normas y de salida en sus mensajes. Direcciones de la guía cortas y en minúsculas. Los dos pisos están en Castelldefels y comparten casi todo el entorno; cambian algo restaurantes y comercios cercanos. Sustituye a las recomendaciones del hilo del 14:20 en la reserva del mismo día (proponía solo el acceso) y en los PDF (proponía uno).
- 2026-12-28 14:35 · El código de Nuki se envía siempre de forma automática, sin depender de Marta (propietario 14:22). Hoy lo crea y lo envía ProContaVF, con el equipo encendido. Camino que propone el hilo: llevarlo al intermediario de AWS, que ya mira Nuki cada 2 minutos con el programa cerrado (integraciones/whatsapp entrega 6): que mire también las reservas nuevas de Avaibook, cree el código en Nuki y lo envíe por el chat de Avaibook y por WhatsApp, y que ProContaVF recoja después el código para la reserva. Pide guardar en AWS el acceso a Avaibook, además del de Nuki que ya tiene. Encaja en el borrador integraciones/nuki/envio-automatico, que hoy lo plantea como acción del agente del equipo. Alternativa barata y parcial: que el agente del equipo importe las reservas cada pocos minutos; sigue dependiendo de que esté encendido.
- 2026-12-28 14:45 · Leaves the lab: draft. El propietario lo saca del laboratorio (14:29: «Sí, salimos del laboratorio») y aprueba el desglose (14:34). El nodo pasa de creative-lab/mensajes-de-bienvenida-avaibook a facturacion/reservas/mensajes-a-huespedes, en borrador. Reparto: aquí, la secuencia, los textos y la pestaña «Mensajes» de Ventas › Avaibook; el envío del código de la puerta sin el equipo encendido, en integraciones/nuki/envio-automatico; la guía del huésped en easybookspain.com y sus PDF, en el borrador nuevo facturacion/reservas/web-de-reservas/guia-del-huesped. Lo de este hilo (documentación y maquetas) fusiona solo (caso a); programar la pestaña será caso b, en otro hilo.
- 2026-12-28 14:45 · El asistente de copiar y pegar es una pestaña «Mensajes» dentro de Ventas › Avaibook, junto a Listado, Calendario y Planning (propietario 14:29). Sustituye a «ficheros en el repositorio y una página con botones de copiar» del 2026-12-28 14:35: la página queda como propuesta de textos y la herramienta de trabajo será la pestaña.
- 2026-12-28 14:45 · Página «Mensajes a huéspedes · propuesta» (v1): https://claude.ai/artifact/SX3YXGKRHBhiagTYS9ma36 (`sources/maquetas/MensajesHuespedes/propuesta-mensajes.html`). Enseña los siete mensajes y los tres de ProContaVF como llegarían, con quién los envía, cuándo y su adjunto; el primero lleva su HTML (el que genera el editor de Avaibook, párrafos con `line-height: normal`) y una prueba de emojis para pegar en una plantilla. Numeración en vigor: 1 confirmación, 1b «¿cuántos sois?», 2 registro, 3 preparación, 3b enlace de la tasa, 4 código de la puerta, 5 cómo entrar, 6 bienvenida y normas, 7 salida. Los asuntos no llevan parámetros, porque Avaibook no los admite ahí. El texto dice ya que el código llega el día antes.
- 2026-12-28 14:50 · Maqueta de la pestaña «Mensajes» (v1): https://claude.ai/artifact/6mdvPbBjmUpDP42sXiHZ4q (`sources/maquetas/MensajesHuespedes/proconta-mensajes-huespedes.html`), pendiente de la revisión del propietario. Cuarta pestaña de Ventas por facturar. Izquierda: la secuencia, con quién envía cada mensaje, cuándo y cuántas de sus plantillas están pegadas y al día. Derecha, el mensaje elegido: evento y programación que hay que escoger en Avaibook, adjunto, piso, idioma (con un punto de estado: al día, cambiado desde que se pegó, sin pegar, sin traducir), el texto base en español al lado de la traducción, parámetros de Avaibook y datos fijos del piso resaltados, y «Copiar el asunto», «Copiar el cuerpo» (HTML como el del editor de Avaibook) y «Marcar como pegado en Avaibook». Debajo, los datos fijos de cada piso (portal, caja de llaves, cómo llegar a la puerta, parking, wifi, teléfono, guía), que se insertan solos y dejan «cambiados» los mensajes que los usan, y la tabla de qué está pegado por piso e idioma. Los mensajes de ProContaVF solo enseñan su texto. En la cabecera, «Abrir las plantillas de Avaibook» y «Cómo se pega en Avaibook». Programarla pedirá esquema (textos, datos del piso y marcas de pegado), sin decidir.
- 2026-12-28 19:10 · El propietario pregunta (19:04) por una URL donde el huésped indique cuántos viajeros son, adultos y niños. Respuesta del hilo: viable sobre la web de huéspedes de la tasa (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped), que ya pregunta adultos y menores de 17 y cuyo dato ya recoge ProContaVF, hoy solo al pagar; faltaría poder confirmar las personas sin pagar y que ProContaVF lo lea como lee las tasas pagadas. Avaibook no se entera: su API no modifica reservas. El enlace es firmado y de cada reserva, así que lo envía ProContaVF en el mensaje 1b («¿cuántos sois?»), y el mensaje 1 de Avaibook dejaría de pedir las personas. Sin decidir ni programar.
- 2026-12-28 19:12 · La confirmación de las personas por enlace pasa al borrador facturacion/reservas/impuesto-turistico/enlace-para-el-huesped/confirmar-personas (propietario 19:07). Cuando exista, el mensaje 1b llevará ese enlace.
- 2026-12-28 19:20 · Prueba del propietario en Avaibook (19:11): el HTML del mensaje 1 llega con formato y los emojis se ven bien, tanto escritos tal cual como en código (`&#128273;`). Los mensajes pueden llevar emojis. Sin probar aún con un huésped de Airbnb o de Booking.
- 2026-12-28 19:20 · Las plantillas de Avaibook no piden las personas (propietario 19:11): el enlace para confirmarlas es de cada reserva y va firmado, así que no cabe en una plantilla fija y lo envía ProContaVF. El mensaje 1 solo anuncia que llegará ese enlace; el 1b («¿cuántos sois?») lo lleva y sale al entrar la reserva en ProContaVF, con un recordatorio unos días antes de la entrada si siguen sin confirmar (el momento exacto lo propone el hilo, sin confirmar por el propietario). Sustituye al 1b «solo si la reserva no tiene personas» del 2026-12-28 10:50. Depende del borrador facturacion/reservas/impuesto-turistico/enlace-para-el-huesped/confirmar-personas; hasta que exista, el 1b pide contestar por escrito.
- 2026-12-28 19:20 · Textos y maqueta en v2 (los mismos enlaces): mensaje 1 sin la petición de personas, 1b con el enlace, y emojis en los títulos de los apartados.
- 2026-12-28 20:02 · Cambios del propietario al mensaje 1 (19:59): el icono de «A tener en cuenta» pasa a una i dentro de un círculo (ⓘ), porque el emoji de información llegaba como una i suelta; y la frase de la hora dice que se puede entrar cuando se quiera, pero que a partir de las 23:00 no estamos localizables. Aplicado en la propuesta y en la maqueta.
- 2026-12-28 20:05 · «A tener en cuenta» del mensaje 1 lleva el mismo icono de aviso (⚠️) que «Importante» del mensaje 5 (propietario 20:03). Sustituye a la i en círculo del 2026-12-28 20:02.
- 2026-12-29 10:15 · Programada la pestaña «Mensajes» de Ventas › Avaibook (propietario 08:24: maqueta ok, adelante, fusionar e instalar). Esquema 152 (`MigracionesVentas.MensajesHuespedes`, solo añade): `TextosMensajesHuespedes` (texto por mensaje e idioma; sin fila vale el de fábrica del programa), `DatosPisoMensajes` (datos fijos por piso) y `MensajesHuespedesPegados` (marca por mensaje, piso e idioma con la huella de lo pegado). Los pisos son los activos de los alojamientos de Avaibook en uso.
- 2026-12-29 10:15 · Diferencias con la maqueta v2, decididas por el hilo al programar: (1) el cuerpo se escribe con marcas sencillas (línea en blanco entre párrafos, `**negrita**`, líneas con «- » para listas, `#parametro#`, `{Dato del piso}`) en una caja de texto, con la vista previa «Así llegará» al lado; los botones N, Lista, # Parámetro y Dato del piso ponen las marcas. (2) Los mensajes que envía ProContaVF (1b, 3b, 4) no se editan aquí: se explican y se dice dónde está su texto (Integraciones › «Web de huéspedes» y «Nuki · Conexión»), para no tener dos textos. (3) «Copiar el cuerpo» y «Marcar como pegado» no se ofrecen si falta algún dato del piso que el mensaje usa o hay una marca `{…}` desconocida. (4) Botón «Guardar», además del guardado al cambiar de mensaje, idioma, piso o pestaña, y «Quitar la marca». (5) «Abrir Avaibook» abre app.avaibook.com: no se conoce la dirección directa de sus plantillas. (6) Un estado es «cambiado» cuando la huella de asunto y cuerpo (con los datos del piso) difiere de la pegada, así que cambiar un dato solo afecta a los mensajes que lo usan. La pestaña va después de «Cerraduras».
- 2026-12-29 10:15 · Textos de fábrica: los seis mensajes de Avaibook en español (v2 de la propuesta) y el 1 en inglés; el resto de idiomas, sin traducir. Los emojis se ven en blanco y negro dentro del programa (límite de la pantalla), pero se copian tal cual.
- 2026-12-30 12:45 · Ajustes de la pestaña «Mensajes» tras probarla el propietario (12:10 y OK a la reformulación 12:16). (1) Los mensajes que envía ProContaVF (1b, 3b, 4) enseñan su texto, con una vista «Así llegará» con datos de ejemplo, y se cambian ahí mismo con «Guardar» y «Volver al texto de fábrica»; sustituye a la decisión del 29/12 de solo explicarlos. El 3b y el 4 leen y guardan el mismo «Texto del mensaje» de su conexión (web de huéspedes y Nuki), sin copia; sin conexión dada de alta no se pueden cambiar. El 1b, que tenía el texto fijo en el programa, guarda el suyo en `TextosMensajesHuespedes` (código 1b), y de ahí lo lee el envío: no ha hecho falta cambio de esquema, en contra de lo anunciado al propietario (esquema 153). (2) Paso 0 «Datos de cada piso» al principio de la lista, con su cuenta de datos rellenados; los datos fijos ya no aparecen debajo de cada mensaje. (3) «Qué está pegado en Avaibook» es una franja a todo el ancho bajo la lista y el contenido, plegable.
- 2026-12-30 18:39 · El propietario valida en producción la pestaña «Mensajes» con los ajustes del 30/12 (textos de ProContaVF editables, paso 0 y franja de lo pegado). Siguen pendientes las traducciones y su visto bueno a los textos en español.
- 2026-12-31 11:15 · Texto propio por piso (propietario 10:52 y OK a la reformulación): los dos pisos difieren en párrafos enteros (parking, piscina, caja de llaves en la entrada), así que un dato fijo más no basta. Cada mensaje de Avaibook conserva su texto común y cada piso puede tener el suyo por mensaje e idioma: «Texto propio de este piso» parte del común y «Volver al texto común» lo borra, con confirmación. Sin texto propio en un idioma, el piso usa el común; un idioma aún sin traducir nace propio si el español del piso lo es. El estado de lo pegado compara con el texto que usa cada piso. Sustituye a «un texto por mensaje e idioma» del 29/12. Los mensajes de ProContaVF siguen con texto único. Esquema 154 (`MigracionesVentas.TextosMensajesPiso`, solo añade): tabla `TextosMensajesHuespedesPiso`.
- 2026-12-31 12:55 · La pantalla pasa de Ventas › Avaibook a Parámetros y tablas › Integraciones › Avaibook, como pestaña «Mensajes a huéspedes» de esa ficha (propietario 12:40 y 12:42: es parametrización, no uso diario, y como pestaña para no añadir otra entrada al menú). La pestaña «Mensajes» de Ventas › Avaibook desaparece. Es la misma pantalla, sin su cabecera (la pone Parámetros y tablas) y con «Abrir Avaibook» y «Cómo se pega en Avaibook» arriba a la derecha; los textos siguen guardándose solos al cambiar de mensaje, idioma, piso o pestaña, sin el «Guardar» del pie. Quién puede cambiarlos: quien puede cambiar Parámetros y tablas (antes, quien podía cambiar las ventas por facturar). Los pisos salen de los alojamientos de Avaibook en uso. Sin cambio de esquema. Usa la pieza de pestañas de ficha de plataforma/mantenimiento (`ProveedorMensajesHuespedes`, clave `mensajeshuespedes`).
- 2027-01-02 08:56 · El propietario valida la pestaña «Mensajes a huéspedes» dentro de la ficha de Avaibook (PR 618), ya instalada. Siguen pendientes las traducciones y su visto bueno a los textos en español.

## Requirements
- 2026-12-28 10:20 · idea: Mejorar los mensajes que enviamos a los huéspedes de los pisos turísticos: reorganizarlos para que sean más digeribles, decidir si se configuran en Avaibook para su envío automático (como hasta ahora) o los envía ProContaVF, que tiene el riesgo de no poder estar operativo, y alinearlo con alimentar easybookspain.com con información común para los viajeros.
- 2026-12-28 10:20 · Este nodo es para mejorar los mensajes que enviamos a los huéspedes.
- 2026-12-28 10:20 · Falta ver si configuramos los mensajes en Avaibook para su envío automático (como hasta ahora) o por ProConta, que tiene el riesgo de no poder estar operativo.
- 2026-12-28 10:20 · Y está alineado con alimentar easybookspain.com con información común para los viajeros
- 2026-12-28 10:25 · [answered 2026-12-28 10:40] question: ¿Quién envía cada mensaje? a) Reparto: Avaibook lo fijo y ProContaVF solo el código de Nuki y el enlace de la tasa (recomendada: lo vital no depende del equipo). b) Todo en Avaibook, y el código y la tasa a mano o como hoy. c) Todo desde ProContaVF: textos en un solo sitio y con datos de la reserva, pero nada sale si el equipo está apagado. d) Todo desde ProContaVF llevado a la nube (AWS): sin ese riesgo, con bastante más desarrollo.
- 2026-12-28 10:25 · [answered 2026-12-28 10:40] question: ¿Un solo idioma por huésped o los dos como hoy? a) Un idioma, el del huésped, si Avaibook deja elegir la plantilla por idioma (recomendada; hay que comprobar que lo permite). b) Español e inglés en el mismo mensaje, como hoy.
- 2026-12-28 10:25 · [answered 2026-12-28 10:40] question: ¿Cómo se paga la tasa turística según los mensajes? a) Antes de llegar, con el enlace de cobro, y en metálico solo como último recurso (recomendada). b) Enlace, Bizum o metálico a elegir, como hoy. c) En el check-in.
- 2026-12-28 10:25 · [answered 2026-12-28 10:40] question: ¿Se deja de pedir la foto del DNI o pasaporte por WhatsApp y se usa solo el Fast Check-in de Avaibook? a) Sí (recomendada). b) No, se sigue pidiendo.
- 2026-12-28 10:25 · [answered 2026-12-28 10:40] question: ¿Dónde vive la guía del piso? a) Página pública por piso en easybookspain.com, dentro de la web de contenidos, sin códigos ni wifi, con sus textos escritos aparte porque no están en Avaibook (recomendada). b) En la web de huéspedes de la tasa, con el enlace firmado de cada reserva, que permitiría enseñar también códigos. c) Sin guía: solo mensajes.
- 2026-12-28 10:25 · [answered 2026-12-28 10:40] question: ¿En qué idiomas se escribe la guía? a) Español e inglés para empezar (recomendada). b) Los cinco de la web de reservas (español, inglés, alemán, francés e italiano).
- 2026-12-28 10:25 · [answered 2026-12-28 10:40] question: ¿El mensaje «¿cuántos sois?» pasa a ser un recordatorio automático solo cuando la reserva no tiene las personas apuntadas? a) Sí, desde ProContaVF, que es quien lo sabe (recomendada). b) Sigue a mano.
- 2026-12-28 10:40 · Lo ideal sería el idioma del huésped, pero no sé si tenemos esa información. Si no, un mensaje en español e inglés. Primero el de inglés.
- 2026-12-28 10:40 · answer: ¿Quién envía cada mensaje? → a) Reparto: Avaibook lo fijo y ProContaVF solo el código de Nuki y el enlace de la tasa.
- 2026-12-28 10:40 · answer: ¿Un solo idioma por huésped o los dos? → El del huésped si tenemos ese dato; si no, un mensaje en inglés y español, primero el inglés.
- 2026-12-28 10:40 · answer: ¿Cómo se paga la tasa turística según los mensajes? → c) En el check-in.
- 2026-12-28 10:40 · answer: ¿Se deja de pedir la foto del DNI por WhatsApp? → a) Sí, solo el Fast Check-in de Avaibook.
- 2026-12-28 10:40 · answer: ¿Dónde vive la guía del piso? → a) Página pública por piso en easybookspain.com, sin códigos ni wifi.
- 2026-12-28 10:40 · answer: ¿En qué idiomas se escribe la guía? → b) Los cinco de la web de reservas (español, inglés, alemán, francés e italiano).
- 2026-12-28 10:40 · answer: ¿«¿Cuántos sois?» como recordatorio automático? → a) Sí, desde ProContaVF, solo si la reserva no tiene las personas apuntadas.
- 2026-12-28 10:50 · [answered 2026-12-28 10:54] question: La tasa «en el check-in»: ¿el mensaje de preparación de la llegada sigue ofreciendo el enlace de cobro para quien quiera dejarla pagada antes? a) Sí: «se paga a la llegada; si prefieres dejarla pagada, usa el enlace que recibirás» (recomendada: el enlace ya se envía solo y ahorra el cobro en mano). b) No: los mensajes solo dicen que se paga en el check-in y el enlace se manda después de entrar.
- 2026-12-28 10:50 · [answered 2026-12-28 10:54] question: ¿Puedes mirar en el panel de Avaibook si los mensajes automáticos dejan poner un texto distinto por idioma del huésped? a) Sí deja: un idioma por huésped. b) No deja: inglés y español en el mismo mensaje, primero el inglés (lo que se hará mientras no se sepa).
- 2026-12-28 10:50 · [answered 2026-12-28 10:54] question: ¿Se añade la contraseña del wifi al mensaje de bienvenida (después de entrar)? a) Sí (recomendada: va por el chat privado de la reserva, no por la web pública). b) No, solo en un cartel dentro del piso.
- 2026-12-28 10:54 · answer: ¿El mensaje de preparación de la llegada sigue ofreciendo el enlace de cobro? → Ok, sí.
- 2026-12-28 10:54 · answer: ¿El panel de Avaibook deja un texto por idioma del huésped? → Sí, admite mensajes en 9 idiomas.
- 2026-12-28 10:54 · answer: ¿Se añade el wifi al mensaje de bienvenida? → Sí, de hecho es bueno que tengan la clave Wifi antes de entrar por si se quedan bloqueados en la puerta.
- 2026-12-28 10:54 · En el editor veo que se pueden adjuntar ficheros y parece que se puede trabajar con código HTML, pero por lo que he visto, no lo formatean para que el gestor de correo lo interprete como HTML ni tampoco llega el adjunto
- 2026-12-28 11:00 · question: ¿En qué idiomas se escriben las plantillas de Avaibook? a) Los cinco de la guía: español, inglés, alemán, francés e italiano (recomendada). b) Los nueve que admite. c) Solo español e inglés.
- 2026-12-28 11:10 · [answered 2026-12-28 13:58] question: En el panel de Avaibook, ¿dónde se rellena el «código de acceso» que usa el parámetro #codigo_acceso#: en la ficha del alojamiento (fijo) o en cada reserva? a) En cada reserva: se puede valorar que el código de Nuki viaje en los mensajes de Avaibook. b) En el alojamiento: serviría para el código de la caja de llaves. c) No aparece.
- 2026-12-28 13:58 · answer: ¿Dónde se rellena el código de acceso de #codigo_acceso#? → No veo cómo insertar tags en el cuerpo del mensaje; de todas formas sería dar un rodeo, ya que primero deberíamos informar del código de acceso a Avaibook.
- 2026-12-28 13:58 · Lo que sí que he visto es que la plantilla sí permite enviar HTML [...] Ya se renderiza bien en el email que envía.
- 2026-12-28 14:05 · [answered 2026-12-28 14:09] question: ¿Cómo llega una plantilla con formato (y con un emoji) a un huésped de Airbnb y a uno de Booking? a) Bien: los textos se pasan a HTML con formato. b) Sin formato o con las etiquetas a la vista: texto plano para los canales y formato solo para las reservas directas.
- 2026-12-28 14:09 · answer: ¿Cómo llega una plantilla con formato a un huésped de Airbnb y de Booking? → Ok, lo probamos con un mensaje de test y un inquilino de test. El editor no me permite insertar emojis, quizá por HTML directo sí funcione.
- 2026-12-28 14:09 · También he visto que se puede enviar un fichero adjunto (PDF), lo cual abre la opción de adjuntar un documento formateado 'bonito' con información.
- 2026-12-28 14:09 · Organizar la secuencia de mensajes y el 'trigger' de cada uno así como el canal de envío. Un caso especial es el de reservas en el mismo día en las que quizá nos llega una reserva 10 minutos antes de la hora de entrada de los huéspedes.
- 2026-12-28 14:09 · Una pantalla donde configurar todos los mensajes base (en Español) en formato 'bonito'. Esa misma pantalla servirá como asistente/ayuda para ir creando los mensajes en diferentes idiomas. Se supone que si el huésped no tiene un idioma de la lista, se le envía en inglés
- 2026-12-28 14:09 · Poder adjuntar PDFs bonitos a alguno de estos mensajes
- 2026-12-28 14:09 · Aprovechar easybookspain.com no solo para reserva de pisos si no como páginas de ayuda para el huésped (instrucciones de cómo abrir la puerta, aparcar, normas de la comunidad, restaurantes cercanos, comercios cercanos, actividades que hacer, etc.). La idea es que sea una web oculta: una portada por piso con acceso a todas las subpáginas, y subpáginas de comercios (shopping), actividades en el municipio (activities), cómo llegar a Barcelona, etc.
- 2026-12-28 14:20 · [answered 2026-12-28 14:22] question: Reserva para el mismo día: a) solo el mensaje de acceso se envía aunque la reserva llegue tarde, más un aviso a Marta para el código (recomendada). b) Se envían todos los que tocarían, de golpe. c) Un mensaje especial «de última hora» que envía ProContaVF cuando importa la reserva.
- 2026-12-28 14:20 · [answered 2026-12-28 14:22] question: Dónde se escriben los mensajes: a) ficheros en el repositorio y una página con botones de copiar por piso e idioma, y la pantalla más adelante si hace falta (recomendada). b) Pantalla en ProContaVF desde el principio.
- 2026-12-28 14:20 · [answered 2026-12-28 14:22] question: PDF adjunto: a) uno solo, «Guía de llegada», en el mensaje de acceso (recomendada). b) También normas y salida en sus mensajes. c) Ninguno: basta con la web.
- 2026-12-28 14:20 · [answered 2026-12-28 14:22] question: Dirección de la guía: a) nombre corto en minúsculas por piso, con el idioma delante salvo en español, p. ej. /castelldefels133/ y /en/castelldefels133/shopping (recomendada: las direcciones distinguen mayúsculas y se teclean mejor). b) Tal como la escribes, /AvCastelldefels133/.
- 2026-12-28 14:20 · [answered 2026-12-28 14:22] question: ¿Los dos pisos están en el mismo municipio, para compartir las páginas de comercios, actividades y Barcelona? a) Sí. b) No, cada uno las suyas.
- 2026-12-28 14:22 · Secuencia: Ok, pero el código Nuki no debería depender de Marta, se supone que lo debemos enviar de forma automática.
- 2026-12-28 14:22 · Pantalla: Sí, esa es la idea, un asistente de copy-paste
- 2026-12-28 14:22 · PDF: Si ese incluye también las normas de la comunidad, ok
- 2026-12-28 14:22 · answer: Reserva para el mismo día → b) Se envían todos los que tocarían, de golpe.
- 2026-12-28 14:22 · answer: Dónde se escriben los mensajes → a) Ficheros en el repositorio y una página con botones de copiar.
- 2026-12-28 14:22 · answer: PDF adjunto → b) También normas y salida en sus mensajes; la guía de llegada incluye las normas de la comunidad.
- 2026-12-28 14:22 · answer: Dirección de la guía → a) Nombre corto en minúsculas por piso.
- 2026-12-28 14:22 · answer: ¿Los dos pisos están en el mismo municipio? → Sí, los dos están en Castelldefels. Diferirán un poco en restaurantes y comercios cercanos, lo demás puede ser igual (no sé si URL compartida o replicada).
- 2026-12-28 14:35 · [answered 2026-12-28 14:29] question: Código de Nuki sin depender del equipo ni de Marta: a) el intermediario de AWS crea y envía el código al ver la reserva nueva en Avaibook (recomendada; es desarrollo, iría al borrador integraciones/nuki/envio-automatico). b) El agente del equipo importa las reservas cada pocos minutos y envía el código; depende de que el equipo esté encendido. c) b ahora y a después.
- 2026-12-28 14:35 · [answered 2026-12-28 14:29] question: ¿Por dónde empieza a salir del laboratorio? a) Los textos y la página de copiar y pegar, que no tocan el programa, y después la guía web con sus PDF (recomendada). b) Todo sigue como idea de momento.
- 2026-12-28 14:29 · answer: Código de Nuki sin depender del equipo ni de Marta → a) El intermediario de AWS. Aunque faltaría ver qué reglas aplica AWS para enviar el código. Lo normal sería 24 horas antes de la hora de entrada o inmediato si la reserva es posterior a ese momento (por ejemplo, 15 horas antes de la entrada).
- 2026-12-28 14:29 · answer: ¿Por dónde empieza a salir del laboratorio? → Sí, salimos del laboratorio.
- 2026-12-28 14:29 · El primer paso es mostrar todos los mensajes a enviar y una propuesta HTML del primero para validar que llegue con formato. Luego una maqueta de la pantalla de mensajes (dentro de menú Avaibook, una nueva pestaña: mensajes)
- 2026-12-28 14:45 · draft: dejar listos los mensajes a huéspedes: textos validados por el propietario y probados en Avaibook, sus traducciones, y la pestaña «Mensajes» de Ventas › Avaibook (maqueta y, después, programarla) como asistente para copiarlos a las plantillas de Avaibook.
- 2026-12-28 19:04 · ¿Sería viable una URL para introducir el número de viajeros y adultos/niños? (no sé si nosotros podemos informar a Avaibook si conseguimos la información por nuestra cuenta)
- 2026-12-28 19:10 · [answered 2026-12-28 19:07] question: Personas de la reserva por enlace: a) borrador propio bajo facturacion/reservas/impuesto-turistico/enlace-para-el-huesped (confirmar personas sin pagar y recogerlo en ProContaVF), para otro hilo (recomendada). b) Se queda apuntado aquí sin borrador. c) No hace falta: basta con que contesten al mensaje.
- 2026-12-28 19:07 · answer: Personas de la reserva por enlace → a) Sí, crea el borrador.
- 2026-12-28 19:11 · Entiendo que esta URL la tenemos que enviar desde ProConta ya que no la podemos inyectar en las plantillas de Avaibook al ser parametrizada.
- 2026-12-28 19:11 · Siendo así, puedes actualizar las plantillas para no pedir los huéspedes en las plantillas de Avaibook y hacer que la de solicitud de huéspedes venga de ProConta ?
- 2026-12-28 19:11 · La prueba del HTML ha funcionado y los emojis se ven correctamente, lo cual nos permite dar algo más de vistosidad a los mensajes.
- 2026-12-28 19:59 · El icono de i en 'A tener en cuenta' no queda del todo bien. ¿Alguno que esté dentro de un círculo?
- 2026-12-28 19:59 · Cambiar «Puedes entrar hasta las 23:00 h. Más tarde no podemos garantizar que nos localices si surge algo.» por «Puedes entrar cuando quieras, pero a partir de las 23:00 no estaremos localizables (por si te surge alguna incidencia), si puedes, pasa antes de esa hora para verificar que todo esté correcto.»
- 2026-12-28 20:03 · Creo que quedará mejor con el icono de 'Importante' que hay en el mensaje 5
- 2026-12-29 08:24 · La maqueta está ok, adelante con el desarrollo. Cuando acabes, fusiona y actualiza producción.
- 2026-12-30 12:10 · No sé cómo ver ni modificar los mensajes a los huéspedes que envía ProContaVF. Veo la lista de parámetros que creo que debería ser un paso 0 en lugar de replicarlo en 1b, 3b y 4. El 'Qué está pegado' debería ser una pastilla horizontal completa fuera de la lista de mensajes y el contenido de mensajes ya que no depende de un mensaje concreto.
- 2026-12-30 18:39 · Ok, probado en producción. Ok.
- 2026-12-31 10:48 · Una duda. Los mensajes de Avaibook son individuales por piso, no ? Es que acabo de modificar el mensaje 7 para el piso de Cadiz y al selecionar el de Av Castelldefels, me aparece el modificado, no el original.
- 2026-12-31 10:52 · Bueno, es que un piso tiene parking, piscina y caja de llaves en la entrada, el otro no, por lo que resulta complicado encajar los mensajes.
- 2026-12-31 12:40 · Puedes mover la pestaña de mensajes a la pantalla de configuración de Avaibook ? Creo que es más coherente ponerla ahí ya que no es algo de uso diario, solo de parametrización.
- 2026-12-31 12:42 · Prefiero una pestaña dentro de la pantalla de configuración de Avaibook para no sobrecargar con más submenús (el de Whatsapp lo voy a fusionar también)
- 2027-01-02 08:56 · Probado, está ok
