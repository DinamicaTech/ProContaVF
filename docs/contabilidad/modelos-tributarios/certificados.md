---
title: Certificados para terceros
status: draft
depends_on: [contabilidad/modelos-tributarios, contabilidad/modelos-tributarios/modelo-190, contabilidad/modelos-tributarios/modelo-180, contabilidad/modelos-tributarios/modelo-193, contabilidad/modelos-tributarios/modelo-347, nominas, facturacion/factura-venta, terceros/pantallas, documentos, correo/envio, contabilidad/procesos]
threads:
  - 2026-12-13 19:50 · Proponer funcionalidades que faltan | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc
  - 2026-12-13 20:10 · Diseñar la pantalla de certificados | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G2aVkkWfEZ3JPuKk8qcFnD4
mockups:
  - 2026-12-13 19:56 · Certificados (v2) | https://claude.ai/artifact/Lp2hrNhAKpxacrbe52eaMt | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G2aVkkWfEZ3JPuKk8qcFnD4 | mockups/certificados.png
---
## Summary
Certificados anuales que la sociedad entrega a sus terceros, en PDF de una página, generados desde los datos que el programa ya calcula para los modelos informativos, sin cálculo nuevo: retenciones del trabajo (empleados y administradores) y de profesionales (190), retenciones de dividendos de los socios (193), retenciones de alquileres a arrendadores (180), rentas pagadas por cada inquilino (facturas de venta de sus viviendas) y operaciones de más de 3.005,06 € con cada cliente o proveedor (347), este último para contrastar importes con ellos antes de presentar.
Pantalla «Certificados» con el listado de los certificados del año por tipo y tercero, su estado (sin generar, borrador, definitivo, enviado), la generación de los seleccionados y su envío por correo a cada tercero; además, un acceso desde la ficha del tercero para sacar el suyo. Cada PDF se guarda en el gestor documental vinculado al tercero y al ejercicio. Mientras el modelo anual del que sale no esté presentado, el certificado se genera como borrador y la pantalla avisa, sin impedirlo. Sin firma electrónica.
Pendiente: no hay nada programado.
**Aceptación:** con la copia de pruebas, los importes de cada certificado coinciden con el registro del mismo tercero en el 190, 180, 193 o 347 del año, y el de rentas del inquilino con la suma de sus facturas de alquiler; un certificado generado antes de presentar el modelo sale marcado como borrador y la pantalla lo avisa; el PDF queda en el gestor documental vinculado al tercero y al ejercicio; el envío por correo de varios seleccionados manda a cada tercero solo el suyo y queda en el registro de correo enviado.

## Decisions
- 2026-12-13 19:50 · Creado como borrador hijo de contabilidad/modelos-tributarios, a petición del propietario, desde la revisión de funcionalidades que faltan (punto 8).
- 2026-12-13 19:50 · Seis tipos de certificado: (1) retenciones del trabajo, por empleado y administrador, con retribuciones dinerarias y en especie, retenciones y cotizaciones a cargo del trabajador, desde las percepciones del 190; (2) retenciones a profesionales, desde el 190; (3) retenciones de dividendos, por socio, desde el 193; (4) retenciones de alquileres, por arrendador, desde el 180; (5) rentas del inquilino, lo pagado en el año por cada vivienda, desde sus facturas de venta, con sus retenciones si las hay; (6) operaciones con terceros, por cliente o proveedor que supera el umbral del 347, con el importe anual y por trimestre, para contrastarlo con él.
- 2026-12-13 19:50 · Decisiones del propietario (2026-12-13 19:42): entra el certificado de rentas del inquilino; sin firma electrónica (firma como texto o imagen de la sociedad); si el modelo anual del que sale el certificado no está presentado, el programa avisa y no bloquea.
- 2026-12-13 19:50 · Borrador y definitivo: un certificado se puede generar en cualquier momento del año o antes de presentar el modelo, marcado como borrador (necesario para las retenciones de los inquilinos antes de la primavera de 2027); pasa a definitivo al generarlo con el modelo presentado. Los certificados sin modelo detrás (rentas del inquilino) son definitivos con el ejercicio terminado.
- 2026-12-13 19:50 · Pantalla: listado de certificados por año y tipo con selección normal de Windows, «Generar» y «Enviar por correo» sobre los seleccionados en el menú contextual (regla «Menú contextual»), y acceso desde la ficha del tercero. El envío usa los lotes de correo/envio y los destinatarios de terceros/contactos; los PDF van por el gestor documental (documentos).
- 2026-12-13 20:10 · La pantalla es una entrada propia del menú, Contabilidad › Certificados (propietario 2026-12-13 19:51).
- 2026-12-13 20:10 · El tipo 5 pasa a ser «Alquileres facturados a inquilinos»: no es un certificado sino la relación de las facturas de alquiler emitidas al inquilino en el año (lo facturado, no lo cobrado), con base, IVA, retención y total de cada una, sin texto de «certifica» ni firma. Solo entran las facturas de las actividades marcadas para ello en Catálogos › Actividades (IVA); al crear la marca, solo Locales (propietario 2026-12-13 19:51 y 20:06). Sustituye en eso al tipo (5) de la decisión de las 19:50.
- 2026-12-13 20:10 · Maqueta v2 validada por el propietario (2026-12-13 20:01, con el cambio de las 20:06): https://claude.ai/artifact/Lp2hrNhAKpxacrbe52eaMt, copia en `sources/maquetas/Certificados`. Decisiones: «Enviado» es una columna aparte del estado (un borrador también se envía); marca «Desactualizado» cuando cambian los importes después de generar; un solo correo por tercero con todos sus documentos, y al que no tiene email se le avisa y no se le envía; el correo del 347 lleva un texto propio que pide confirmar los importes.
- 2026-12-13 20:10 · Una sola entrega (propietario 2026-12-13 20:06), caso b: pantalla, generación, guardado en Documentos, envío por correo y botón de la ficha, con una tabla nueva para los certificados generados.

## Requirements
- 2026-12-13 12:54 · Podemos avanzar el punto 8. ¿Puedes detallarlo un poco?
- 2026-12-13 19:42 · Decisiones: Con rentas del inquilino. Sin firma electrónica. Que avise.
- 2026-12-13 19:42 · Entiendo que se podrá generar un borrador antes de primavera del 2027 (importante para el tema de retenciones de inquilinos)
- 2026-12-13 19:42 · Supongo que la idea es un listado de certificados generados con la opción de poderlos enviar por email a cada tercero.
- 2026-12-13 19:42 · Dentro de estos certificados, el de facturación de más de 3.000€ (que entra del 347) también resulta útil para validar con los clientes y proveedores que cuadran los importe (supongo que esto sería un sexto tipo de certificado)
- 2026-12-13 19:42 · ¿Creas un nuevo nodo con toda esta información?
- 2026-12-13 19:50 · draft: Generar, listar y enviar por correo los seis certificados anuales para terceros (retenciones del trabajo, de profesionales, de dividendos y de alquileres, rentas del inquilino y operaciones del 347), en borrador o definitivos.
- 2026-12-13 19:50 · [answered 2026-12-13 19:51] question: ¿Dónde va la pantalla en el menú? (a) Contabilidad › Modelos tributarios, como botón de cabecera «Certificados…»; (b) entrada propia Contabilidad › Certificados. Recomendado: (b), porque también tiene certificados sin modelo detrás.
- 2026-12-13 19:50 · [answered 2026-12-13 19:51] question: En el certificado de rentas del inquilino, ¿se certifica lo facturado o lo cobrado en el año? (a) lo facturado; (b) lo cobrado, según la conciliación bancaria. Recomendado: (a), con una nota de los recibos pendientes si los hay.
- 2026-12-13 19:50 · [answered 2026-12-13 19:51] question: «Retenciones de inquilinos»: ¿son las que los inquilinos de locales practican a la sociedad en sus facturas (y entonces el certificado lo emite el inquilino y el programa solo las contrasta), o las que la sociedad practica como arrendataria? Recomendado: aclararlo al empezar el nodo.
- 2026-12-13 19:51 · answer: ¿Dónde va la pantalla en el menú? → En Contabilidad/Certificados
- 2026-12-13 19:51 · answer: ¿Lo facturado o lo cobrado en el certificado de rentas del inquilino? → Lo facturado
- 2026-12-13 19:51 · answer: ¿Qué son las «retenciones de inquilinos»? → Las que generamos nosotros en nuestras facturas de alquiler. No es un certificado en sí si no una relación de facturas con lo que se ha retenido
- 2026-12-13 19:51 · El primer paso es diseñar una maqueta para validarla
- 2026-12-13 20:06 · Todo en una sola entrega.
- 2026-12-13 20:06 · Solo aplicaremos a Locales, aunque entiendo que eso debería ser un flag en las actividades ...
