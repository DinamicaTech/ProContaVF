---
title: Certificado de empadronamiento
depends_on: [facturacion/contratos, facturacion/contratos/ficha-contratos, activos, terceros, documentos, correo/envio, integraciones/whatsapp]
status: draft
threads:
  - 2026-12-26 21:05 · Desarrollar la integración con WhatsApp | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GJXpa4WaUhKrEnujzqPQJ6G
---
## Summary
Certificado de alquiler para que los arrendatarios de un contrato se empadronen en la vivienda: un PDF (HTML › PDF con el motor de informes, A4) con los datos de la sociedad y de quien firma por ella, del inmueble (dirección, municipio y referencia catastral), de los arrendatarios (nombre y NIF o NIE) y las fechas del contrato (firma, efectos y vencimiento). Se saca con «Certificado de empadronamiento…» en la ficha del contrato, que lo genera con la fecha del día, lo guarda en el gestor documental y lo abre, o lo manda por correo o por WhatsApp a los arrendatarios. Hecho en la entrega 4 de integraciones/whatsapp (2026-12-27), pendiente de validar.

## Decisions
- 2026-12-27 13:45 · Creado desde integraciones/whatsapp (plan de entregas aprobado por el propietario 2026-12-27 09:13, «Ok al desglose»: «certificado de empadronamiento nuevo en facturacion/contratos/certificado-empadronamiento»), dentro de la primera parte de su entrega 4.
- 2026-12-27 13:45 · Contenido: título «Certificado de alquiler para el empadronamiento»; quien firma (el firmante de la sociedad, un empleado marcado como administrador, el mismo que firma los contratos) en representación de la sociedad con su NIF y domicilio; «CERTIFICA» que los arrendatarios residen en la vivienda (dirección y referencia catastral) en virtud del contrato, con su fecha de firma, de efectos y su vigencia, y que autoriza su inscripción en el Padrón municipal del municipio; lugar (el de firma del contrato o, si no hay, el municipio del inmueble) y fecha del día, y un recuadro para la firma. Sin firma electrónica.
- 2026-12-27 13:45 · No se genera si el contrato es un acuerdo de baja o está de baja, si no tiene inmueble o arrendatarios, o si falta el NIF de la sociedad, quien firma por ella, la dirección o el municipio del inmueble, el NIF o NIE de algún arrendatario o la fecha de inicio: el error dice qué falta y dónde completarlo.
- 2026-12-27 13:45 · Se guarda en Documentos (tipo Certificado, carpeta Contratos, «Certificado empadronamiento <nº de contrato> <arrendatarios>.pdf»), vinculado al contrato, a cada arrendatario y al activo; cada vez que se genera queda una versión nueva del mismo documento. Permiso: el de editar facturas, como el resto de la ficha del contrato.
- 2026-12-27 13:45 · Envío: por correo abre el correo con el PDF para los emails de los arrendatarios (si no tienen, lo dice); por WhatsApp, con una plantilla aprobada con cabecera «Documento», al móvil con la casilla WhatsApp del arrendatario (con varios, pregunta a cuál).
- 2026-12-27 13:45 · Código: `CertificadoEmpadronamiento` (datos que faltan y HTML) y `ServicioContratos.GenerarCertificadoEmpadronamientoAsync` en `src/ProConta.Facturacion/Contratos`; botón y opciones en `FichaContratoVM`. Pruebas: `CertificadoEmpadronamientoTests`.

## Requirements
- 2026-11-24 09:58 · Poder enviar mensajes a clientes (plantillas que hay que validar con Whatsapp) como comunicar el incremento del alquiler (IPC/IRAV), notificación de un recibo bancario devuelto, certificado de alquiler para empadronamiento, mandato SEPA por cambio de datos bancarios, copia del contrato de alquiler (borrador o firmado), etc.
