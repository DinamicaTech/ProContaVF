---
title: Generación de contratos
status: draft
depends_on: [facturacion/contratos, facturacion/contratos/ficha-contratos, facturacion/contratos/plantillas-de-contrato, documentos, correo/envio, informes/reporting, activos, terceros/tercero]
---
## Summary
Pantalla para generar un contrato desde su ficha: datos propuestos desde el activo, el tercero, la sociedad activa y el tipo; cláusulas opcionales marcadas por contrato, automáticas según sus datos y propias escritas para ese contrato; vista del documento al momento; lista de los datos que faltan con acceso a donde se completan; salida en PDF o Word a elección del operador, guardada en el gestor documental, y envío por correo. Maqueta v2 (con avalistas): https://claude.ai/artifact/8Jtr5xLADHyE6BVLjubPbT (`sources/maquetas/GenerarContrato`), pendiente de revisión. La salida en Word necesita una biblioteca nueva, a aprobar por el propietario al programarla. Pendiente.

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde facturacion/contratos (hilo «Plantear la generación de contratos»); el planteamiento común está en su decisión del 2026-12-08 16:34.

- 2026-12-09 19:15 · La pantalla incorpora los avalistas del contrato, con su cláusula automática por avalista, su mención en «Reunidos» y en notificaciones y su firma (facturacion/contratos 2026-12-09 19:15). Maqueta v2.
## Requirements
- 2026-12-08 14:06 · Los datos del contrato se obtendrán del activo y del tercero, principalmente.
- 2026-12-08 16:34 · 1. PDF y Word (a elección del operador)
- 2026-12-08 16:34 · 4. Sociedad Activa
- 2026-12-08 16:34 · El primer paso sería una maqueta de la pantalla de generación de un contrato.
- 2026-12-08 16:40 · draft: Generar el contrato desde su ficha según la maqueta validada, en PDF o Word, guardarlo en el gestor documental y poder enviarlo por correo. Hecho cuando un contrato de vivienda y uno de local de la BD de pruebas salen completos, con sus cláusulas opcionales y propias, y cambiar después la plantilla no cambia el documento guardado.
- 2026-12-09 18:56 · Faltaría poder incorporar avalistas (fiador solidario) que generarán una cláusula como esta cada uno:
