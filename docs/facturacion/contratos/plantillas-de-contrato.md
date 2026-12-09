---
title: Plantillas de contrato
status: draft
depends_on: [facturacion/contratos, plataforma/mantenimiento, datos/esquema]
---
## Summary
Tipos de contrato (de entrada, alquiler de vivienda y alquiler de local), cada uno con su plantilla de alta, su plantilla de baja y sus valores por defecto, y la biblioteca común de cláusulas con campos (fijas, opcionales, automáticas), mantenidos en Parámetros y tablas con vista previa. Incluye la reescritura de los textos de los contratos del propietario en un solo documento con cláusulas numeradas, que él revisa antes de cargarla; solo en castellano. Pendiente.

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde facturacion/contratos (hilo «Plantear la generación de contratos»); el planteamiento común está en su decisión del 2026-12-08 16:34.

- 2026-12-09 19:15 · La biblioteca tiene una cláusula de avalista que se repite una vez por cada avalista del contrato (facturacion/contratos 2026-12-09 19:15); su texto de partida es el del propietario.
- 2026-12-09 20:05 · Entrega 1: tipos, bloques y cláusulas viven en `TiposContrato`, `BloquesContrato` y `ClausulasContrato` (esquema 114), sembrados desde `Semillas/PlantillasContrato.json` (vivienda y local, 11 bloques, 47 cláusulas; condiciones de las automáticas: ConIva, FormaPago=Recibo/Transferencia, Indice=IRAV/IPC, ConIndice, ConGarantia, ConAvalistas, PorCadaAvalista, Tipo=…). Los campos se escriben `{Campo}` en el texto. Retención del local: 19 % en la semilla. El mantenimiento en Parámetros y tablas sigue pendiente: hasta entonces la biblioteca se cambia con una migración.

## Requirements
- 2026-12-08 14:06 · Un contrato puede ser de diversos tipo (alquiler vivienda, alquiler local, ...), cada uno con su propia plantilla y además, tienen su propio contrato de baja.
- 2026-12-08 14:06 · Algunas cláusulas pueden ser opcionales y hay que poder añadir cláusulas personalizadas.
- 2026-12-08 16:34 · 2. Parámetros
- 2026-12-08 16:34 · 3. Vivienda y local
- 2026-12-08 16:34 · 5. Reescritura
- 2026-12-08 16:34 · 6. Castellano
- 2026-12-08 16:40 · draft: Mantenimiento en Parámetros y tablas de los tipos de contrato, la biblioteca de cláusulas y las plantillas de alta y de baja, con los textos reescritos de vivienda y local revisados por el propietario. Hecho cuando una plantilla cambiada en pantalla se ve en la vista previa y en el siguiente contrato generado, sin alterar los ya generados.
- 2026-12-09 18:56 · Faltaría poder incorporar avalistas (fiador solidario) que generarán una cláusula como esta cada uno:
- 2026-12-09 18:56 · Texto de la cláusula que dio el propietario, con el nombre sustituido por el campo: «[Nombre del avalista] firma el presente contrato en calidad de AVALISTA, constituyéndose como fiador personal y solidario de todas las obligaciones derivadas del presente contrato de arrendamiento suscrito entre el arrendador y el arrendatario, comprometiéndose a satisfacer al arrendador, a primer requerimiento y sin que sea necesario agotar la vía contra el arrendatario, cualquier deuda derivada del mismo —incluyendo rentas, suministros, desperfectos y cuantos conceptos puedan corresponder—, así como los gastos judiciales derivados de una eventual reclamación. Dicha fianza permanecerá en vigor durante toda la vigencia del contrato, incluidas prórrogas y, en su caso, la tácita reconducción, hasta la completa extinción y liquidación de todas las obligaciones contractuales. El avalista renuncia expresamente a los beneficios de orden, excusión y división previstos en la legislación vigente.»
