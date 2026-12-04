---
title: PDF con QR de VeriFactu
depends_on: [facturacion/verifactu, facturacion/factura-venta, facturacion/pantallas, norma43/remesas, documentos]
threads:
  - 2026-12-04 09:25 · VeriFactu: entrega 3 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GCPvCqQVwy7gQoYdnMn2FKy
---
## Summary
Entrega 3 de 4 de VeriFactu, validada por el propietario el 2026-12-04. Con VeriFactu, el PDF de una factura aceptada por la AEAT lleva el QR tributario con la URL de validación de su alta aceptada y la leyenda VERI*FACTU; si se aceptó en el entorno de pruebas, además la marca «PRUEBAS · sin validez fiscal» (y la ficha de la factura, la etiqueta «VeriFactu pruebas» con el CSV). Regenerar el PDF no cambia número, huella ni QR. Una factura numerada pero pendiente de la AEAT no se archiva ni se envía por correo: «PDF» abre uno temporal, sin QR y marcado «Pendiente de la AEAT · sin validez fiscal». Al aceptar las pendientes desde el listado se ofrece enviar por correo las de programadas que lo piden. En las remesas, una rectificativa pendiente detiene la sustitución y una factura nueva pendiente se enlaza igual con el recibo, con aviso.
Código: `AceptacionVeriFactu` y `QrVeriFactu` (src/ProConta.Facturacion/VeriFactu/AceptacionVeriFactu.cs), `VeriFactuPdf` y `ServicioPdfFacturas` (Documentos), `PreparadorCorreoFacturas.MotivoPendienteAeat`, `AjustesCobroFacturas.SustituirAsync`, `AjustesRemesaFacturacion` (App), `ListadoFacturasVM` y `EditorFacturaVM`. Pruebas sin red en `VeriFactuAccessTests` (AEAT simulada) y `PdfFacturasTests`.
**Aceptación:** pasan con la AEAT simulada los casos 16 y 17 (marca de pruebas en pantalla y PDF) de «Lo que necesita el corte» del nodo facturacion/verifactu, y en la copia ProConta-verifactu-01 una factura aceptada por el entorno de pruebas sale con su QR, que abre la página de validación de la AEAT, y una pendiente (sin internet) no sale por correo.

## Decisions
- 2026-11-30 10:26 · Creado como borrador al aprobar el propietario el plan de VeriFactu en cuatro entregas (facturacion/verifactu 2026-11-30 10:26).
- 2026-12-04 09:20 · QR (propietario 2026-12-04 09:20): una factura aceptada por la AEAT (ACEPTADO o ACEPTADO_DUPLICADO) lleva en el PDF el QR con la URL de validación guardada en su último envío aceptado (VeriFactuEnvios.URLValidacion); si ese envío no la guardó, se calcula con la sede de validación de su entorno, el NIF del emisor, el número, la fecha de expedición (dd-MM-aaaa) y el importe total del registro. Regenerar el PDF no cambia número, huella ni QR. Las validadas sin VeriFactu y los borradores no llevan QR.
- 2026-12-04 09:20 · Marca de pruebas: si el envío aceptado fue al entorno de pruebas de la AEAT (VeriFactuEnvios.Entorno = PRUEBAS), el PDF lleva bajo el título «PRUEBAS · sin validez fiscal» y la ficha de la factura la etiqueta «VeriFactu pruebas», con el CSV en su ayuda. Pasar una empresa a producción con confirmación de administrador es de la entrega 4.
- 2026-12-04 09:20 · PDF de una pendiente de la AEAT (propietario 2026-12-04 09:20, P1): «PDF» abre un documento temporal con su número, sin QR y con el aviso «Pendiente de la AEAT · sin validez fiscal»; no se archiva en la carpeta de documentos ni se guarda en Facturas.PDFFactura, para que nadie la entregue sin el QR.
- 2026-12-04 09:20 · Correo: una factura pendiente de la AEAT no se envía por correo (error `Correo.FacturaPendienteAeat`, con «Enviar a VeriFactu» como solución). En la ficha no sale «Enviar por correo…»; en el listado se dejan fuera con su motivo y se ofrece enviar las demás; «Validar y enviar por correo» solo envía las aceptadas.
- 2026-12-04 09:20 · Programadas con «Enviar por correo» que se quedaron pendientes (propietario 2026-12-04 09:20, P2): al aceptarlas la AEAT con «Enviar pendientes a VeriFactu» en el listado de facturas, se ofrece enviarlas por correo en ese momento.
- 2026-12-04 09:20 · Remesas (propietario 2026-12-04 09:20, P3): al asumir una diferencia, si la rectificativa queda pendiente de la AEAT no se emite la factura nueva y se explica qué hacer (`Ajustes.RectificativaPendienteAeat`); si la factura nueva o la de diferencia queda pendiente, se enlaza igual con el recibo y se avisa de que su asiento llegará cuando la AEAT la acepte.
- 2026-12-04 10:35 · El QR de la plantilla es un código de barras de FastReport, que no evalúa «[Factura.QrUrl]» en su texto: el generador le pone la URL directamente (`GeneradorPdfFastReport.AjustarDiseno`); lo comprueba una prueba de Informes.
- 2026-12-04 11:58 · Validado por el propietario (probado en pantalla con ProConta-verifactu-01: QR, marca de pruebas, pendiente sin correo y correo al aceptar).

## Requirements
- 2026-11-30 10:26 · draft: Con VeriFactu activado, poner en el PDF de la factura aceptada el QR con su URL de validación de la AEAT y la leyenda VERI*FACTU, la marca «PRUEBAS, sin validez fiscal» en las de empresas en el entorno de pruebas, y que el correo y la regeneración del PDF no cambien número, huella ni QR. Hecho cuando pasan los casos 1 (PDF), 16 y 17 de «Lo que necesita el corte» del nodo facturacion/verifactu.
- 2026-12-04 09:20 · 1. Ok
- 2026-12-04 09:20 · 2. Ok
- 2026-12-04 09:20 · 3. Ok
- 2026-12-04 11:26 · El QR muestra [Factura.QrUrl], es como si el token no se hubiese substituido por el valor.

## Hand-over
- 2026-12-04 10:00 · Hecho en código (rama claude/project-thread-pmp5mh). Pendiente: compilar y pasar las pruebas en el equipo del propietario, una aceptación real en el entorno de pruebas de la AEAT con su PDF y la validación del propietario con ProConta-verifactu-01.
