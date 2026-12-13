---
title: Certificados para terceros
status: draft
depends_on: [contabilidad/modelos-tributarios, contabilidad/modelos-tributarios/modelo-190, contabilidad/modelos-tributarios/modelo-180, contabilidad/modelos-tributarios/modelo-193, contabilidad/modelos-tributarios/modelo-347, nominas, facturacion/factura-venta, terceros/pantallas, documentos, correo/envio]
threads:
  - 2026-12-13 19:50 · Proponer funcionalidades que faltan | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc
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

## Requirements
- 2026-12-13 12:54 · Podemos avanzar el punto 8. ¿Puedes detallarlo un poco?
- 2026-12-13 19:42 · Decisiones: Con rentas del inquilino. Sin firma electrónica. Que avise.
- 2026-12-13 19:42 · Entiendo que se podrá generar un borrador antes de primavera del 2027 (importante para el tema de retenciones de inquilinos)
- 2026-12-13 19:42 · Supongo que la idea es un listado de certificados generados con la opción de poderlos enviar por email a cada tercero.
- 2026-12-13 19:42 · Dentro de estos certificados, el de facturación de más de 3.000€ (que entra del 347) también resulta útil para validar con los clientes y proveedores que cuadran los importe (supongo que esto sería un sexto tipo de certificado)
- 2026-12-13 19:42 · ¿Creas un nuevo nodo con toda esta información?
- 2026-12-13 19:50 · draft: Generar, listar y enviar por correo los seis certificados anuales para terceros (retenciones del trabajo, de profesionales, de dividendos y de alquileres, rentas del inquilino y operaciones del 347), en borrador o definitivos.
- 2026-12-13 19:50 · question: ¿Dónde va la pantalla en el menú? (a) Contabilidad › Modelos tributarios, como botón de cabecera «Certificados…»; (b) entrada propia Contabilidad › Certificados. Recomendado: (b), porque también tiene certificados sin modelo detrás.
- 2026-12-13 19:50 · question: En el certificado de rentas del inquilino, ¿se certifica lo facturado o lo cobrado en el año? (a) lo facturado; (b) lo cobrado, según la conciliación bancaria. Recomendado: (a), con una nota de los recibos pendientes si los hay.
- 2026-12-13 19:50 · question: «Retenciones de inquilinos»: ¿son las que los inquilinos de locales practican a la sociedad en sus facturas (y entonces el certificado lo emite el inquilino y el programa solo las contrasta), o las que la sociedad practica como arrendataria? Recomendado: aclararlo al empezar el nodo.
