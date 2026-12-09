---
title: Generación de contratos
status: draft
depends_on: [facturacion/contratos, facturacion/contratos/ficha-contratos, facturacion/contratos/plantillas-de-contrato, documentos, correo/envio, informes/reporting, activos, terceros/tercero]
---
## Summary
Pantalla para generar un contrato desde su ficha: datos propuestos desde el activo, el tercero, la sociedad activa y el tipo; cláusulas opcionales marcadas por contrato, automáticas según sus datos y propias escritas para ese contrato; vista del documento al momento; lista de los datos que faltan con acceso a donde se completan; salida en PDF o Word a elección del operador, guardada en el gestor documental, y envío por correo. Maqueta v2 (con avalistas): https://claude.ai/artifact/8Jtr5xLADHyE6BVLjubPbT (`sources/maquetas/GenerarContrato`), pendiente de revisión. La salida en Word usa DocumentFormat.OpenXml (aprobada con la entrega 1). Entrega 1 programada el 2026-12-09, pendiente de validar (ver Hand-over).

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde facturacion/contratos (hilo «Plantear la generación de contratos»); el planteamiento común está en su decisión del 2026-12-08 16:34.

- 2026-12-09 19:15 · La pantalla incorpora los avalistas del contrato, con su cláusula automática por avalista, su mención en «Reunidos» y en notificaciones y su firma (facturacion/contratos 2026-12-09 19:15). Maqueta v2.
- 2026-12-09 20:05 · Entrega 1: el documento se compone en `ComposicionContrato` (título, inmueble, «En …, a …», Reunidos con la sociedad y su administrador, arrendatarios con su representante si son empresa y avalistas como fiadores solidarios, Manifiestan, bloques con su ordinal y cláusulas numeradas n.m, propias al final de su bloque, cierre y firmas); los bloques vacíos no salen. Cifras en letra en mayúsculas («SETECIENTOS OCHENTA EUROS»), fechas largas y mensualidades en letra (`TextosContrato`). Con datos pendientes se puede generar, con la marca «BORRADOR» (marca de agua en PDF y Word) y el contrato queda en estado Borrador; sin datos pendientes pasa a Generado. Al generar se guarda en el gestor documental (tipo CONTRATO, subcarpeta Contratos, versión nueva si se repite el nombre) vinculado al contrato, a cada arrendatario y avalista y al activo, y el texto exacto generado queda copiado en `ContratosAlquiler.DocumentoGenerado` (JSON), así que cambiar después la biblioteca no cambia lo generado. PDF con el conversor HTML de Informes; Word con OpenXml. «Enviar por correo…» abre el redactor con el documento adjunto y los emails de los arrendatarios (ficha y datos de contacto); si no tiene documento, lo genera antes.

## Requirements
- 2026-12-08 14:06 · Los datos del contrato se obtendrán del activo y del tercero, principalmente.
- 2026-12-08 16:34 · 1. PDF y Word (a elección del operador)
- 2026-12-08 16:34 · 4. Sociedad Activa
- 2026-12-08 16:34 · El primer paso sería una maqueta de la pantalla de generación de un contrato.
- 2026-12-08 16:40 · draft: Generar el contrato desde su ficha según la maqueta validada, en PDF o Word, guardarlo en el gestor documental y poder enviarlo por correo. Hecho cuando un contrato de vivienda y uno de local de la BD de pruebas salen completos, con sus cláusulas opcionales y propias, y cambiar después la plantilla no cambia el documento guardado.
- 2026-12-09 18:56 · Faltaría poder incorporar avalistas (fiador solidario) que generarán una cláusula como esta cada uno:

## Hand-over
- 2026-12-09 · Entrega 1 hecha en la rama `claude/project-thread-bhwu54` (esquema 114), sin validar por el propietario. Hecho: esquema y biblioteca sembrada desde `src/ProConta.Datos.Esquema/Semillas/PlantillasContrato.json`, campos nuevos del inmueble en la ficha del activo, composición, salida PDF y Word, gestor documental, copia del texto generado, correo, programada única, pantalla Ventas › Contratos y pruebas (`ContratosTests`, `ContratosAccessTests`, área Facturacion). Fuera de esta entrega: mantenimiento de tipos y cláusulas en Parámetros y tablas (plantillas-de-contrato), contrato de baja (baja-de-contrato) y contabilidad de la fianza. Diccionario de datos sin regenerar (pide permiso escrito para leer la maestra).
