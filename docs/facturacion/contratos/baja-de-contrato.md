---
title: Baja de contrato
status: draft
depends_on: [facturacion/contratos, facturacion/contratos/ficha-contratos, facturacion/contratos/plantillas-de-contrato, facturacion/contratos/generacion, facturacion/programadas]
---
## Summary
Acuerdo de baja de un contrato vigente, con la plantilla de baja de su tipo: fecha de efecto, motivo, quién sale, estado del inmueble, liquidación y destino de la fianza (devolución, retención o traspaso a un contrato nuevo). Al confirmarla cierra la factura programada vinculada al contrato, cuya última generación es la del día 1 del mes de la baja, salvo que la baja sea el mismo día 1, y anota el destino de la fianza. Pendiente.

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde facturacion/contratos (hilo «Plantear la generación de contratos»); el planteamiento común está en su decisión del 2026-12-08 16:34.

## Requirements
- 2026-12-08 14:06 · Un contrato puede ser de diversos tipo (alquiler vivienda, alquiler local, ...), cada uno con su propia plantilla y además, tienen su propio contrato de baja.
- 2026-12-08 16:34 · 7. Cierre programada vinculada al contrato (la última generación será la del día 1 del mes de la baja, excepto si la baja es el mismo día 1) y destino de la fianza.
- 2026-12-08 16:40 · draft: Generar el acuerdo de baja desde un contrato vigente, cerrar su factura programada y anotar el destino de la fianza. Hecho cuando una baja a mitad de mes deja como última factura la del día 1 de ese mes, una baja en día 1 no genera la de ese mes, y la fianza queda con su destino.
