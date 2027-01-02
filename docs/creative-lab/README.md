---
title: Laboratorio creativo
depends_on: []
---
## Summary
El espacio de ideas del proyecto: aquí se debaten mejoras y nuevos desarrollos antes de decidir si se hacen.
Cada idea es un nodo hijo del laboratorio (`status: idea`), el paso previo a un borrador; mientras se debate no se enruta a su nodo funcional.
Sale del laboratorio cuando el propietario lo decide: se convierte en borrador o se ejecuta, y se mueve a su lugar funcional. Una idea descartada se queda en el laboratorio con una decisión que lo indica.

## Decisions
- 2026-10-28 12:30 · Creado con el proyecto.
- 2026-11-01 09:35 · La idea «Humor en los mensajes al operador» (creative-lab/humor-mensajes) sale del laboratorio ejecutada en versión reducida, sin humor de serie: ahora es plataforma/ui-base/mensajes.
- 2026-11-12 10:00 · La idea «Activos» (creative-lab/activos) sale del laboratorio como borrador: ahora es el nodo de primer nivel `activos`. Las inversiones financieras (ETFs) siguen en el laboratorio para una segunda fase, todavía sin nodo propio.
- 2026-11-12 10:30 · Nueva idea creative-lab/inversiones-financieras: la segunda fase de activos (ETFs y fondos), con las tablas heredadas de inversiones.
- 2026-11-12 20:25 · Nueva idea creative-lab/asistentes-plantillas-asiento: plantillas asistente que proponen asientos complejos (p. ej. el reparto de dividendos), aparcadas desde contabilidad/plantillas-asiento.
- 2026-11-13 11:40 · Nueva idea creative-lab/sincronizacion-contasol: mantener ContaSol al día y en solo lectura desde ProContaVF mientras la gestoría se acostumbra.
- 2026-11-16 09:40 · La idea creative-lab/asistente-ia se amplía a «Asistente IA»: prompts a Claude que consultan la BD y proponen correcciones, mediante un conector local de Claude Desktop.
- 2026-11-16 09:58 · El conector de la idea «Asistente IA» sale del laboratorio ejecutado: ahora es plataforma/conector-claude. Las ampliaciones (subcuentas, avisos de salud, facturas, documentos) siguen en creative-lab/asistente-ia.
- 2026-11-17 17:50 · La idea «Inversiones financieras» (creative-lab/inversiones-financieras) sale del laboratorio como borrador: ahora es activos/activos-financieros.
- 2026-11-24 10:01 · El laboratorio pasa a ser una carpeta (creative-lab/README.md); la ruta del nodo no cambia. Nueva idea creative-lab/integracion-con-whatsapp: recibir documentos y enviar avisos con plantillas a los clientes por WhatsApp, con un número por sociedad.
- 2026-12-06 09:20 · Nueva idea creative-lab/skills: valorar si los hilos de Claude deben usar skills, importadas de catálogos externos (skills.sh) o propias del proyecto, sin sobrecarga.
- 2026-12-23 08:15 · Nueva idea creative-lab/web-huespedes-cobro-paypal: web pública, fuera del equipo del propietario, donde los huéspedes indican adultos y menores y pagan con PayPal, y ProContaVF recoge los datos.
- 2026-12-23 10:05 · La idea creative-lab/web-huespedes-cobro-paypal sale del laboratorio para ejecutarse: pasa a facturacion/reservas/impuesto-turistico/enlace-para-el-huesped.
- 2026-12-11 12:05 · Nueva idea creative-lab/remesas-cuaderno-19: emitir las remesas de recibos domiciliados en cuaderno 19 (SEPA Core, pain.008) desde ProContaVF; al salir del laboratorio irá a facturacion/remesas-sepa.
- 2026-12-11 12:20 · La idea «Remesas cuaderno 19» (creative-lab/remesas-cuaderno-19) sale del laboratorio como borrador: ahora es facturacion/remesas-sepa.
- 2026-12-26 10:55 · Nueva idea creative-lab/cierre-mensual-guiado: lista de comprobación por mes que guía el cierre mensual; a debatir si basta con la salud de Inicio y una tarea repetida.
- 2026-12-26 11:52 · La idea creative-lab/cierre-mensual-guiado sale del laboratorio como borrador contabilidad/procesos/cierre-mensual.
- 2026-12-26 21:05 · La idea «Integración con Whatsapp» (creative-lab/integracion-con-whatsapp) sale del laboratorio para ejecutarse: ahora es integraciones/whatsapp.
- 2026-12-27 15:12 · Nueva idea creative-lab/web-de-reservas-de-pisos-turisticos: web propia de reserva directa de los pisos turísticos, enlazada con Avaibook para no perder Airbnb ni Booking; a debatir frente al motor de reservas de Avaibook, que tiene coste anual.
- 2026-12-27 20:30 · La idea «Web de reservas de pisos turísticos» (creative-lab/web-de-reservas-de-pisos-turisticos) sale del laboratorio como borrador: ahora es facturacion/reservas/web-de-reservas.
- 2026-12-27 20:30 · Nueva idea creative-lab/firma-digital-pdf: firmar electrónicamente desde ProContaVF, con el certificado digital de la sociedad, los certificados en PDF que lo requieran.
- 2026-12-27 20:44 · La idea «Firma digital PDF» (creative-lab/firma-digital-pdf) sale del laboratorio como borrador: ahora es contabilidad/modelos-tributarios/certificados/firma-digital-pdf.
- 2026-12-28 10:25 · Nueva idea creative-lab/mensajes-de-bienvenida-avaibook: mejorar los mensajes a los huéspedes de los pisos turísticos (textos, quién los envía, Avaibook o ProContaVF, y una guía por piso en easybookspain.com).
- 2026-12-28 14:45 · La idea «Mensajes de bienvenida Avaibook» (creative-lab/mensajes-de-bienvenida-avaibook) sale del laboratorio como borrador: ahora es facturacion/reservas/mensajes-a-huespedes; el código de la puerta va a integraciones/nuki/envio-automatico y la guía del huésped a facturacion/reservas/web-de-reservas/guia-del-huesped.
- 2027-01-02 12:40 · Nueva idea creative-lab/envio-sms: enviar SMS con el servicio de SMS de AWS como canal alternativo a WhatsApp, para quien no lo tiene.
