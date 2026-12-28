---
title: Generar contratos a partir de PDF
depends_on: [plataforma/conector-claude]
status: draft
threads:
  - 2026-12-28 18:55 · Incorporar contratos firmados en PDF | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GFeTxK1QEG1MM2s3it9zNsC
---
## Summary
Incorporar a ProConta los contratos de alquiler vigentes que ya están firmados en papel (PDF escaneado y, a veces, su Word). Claude lee cada contrato, uno a uno, enseña al propietario los datos que va a cargar y, con su OK, da de alta el contrato con el conector de Claude: estado «Firmado», sin crear programada ni primera factura, enlazado con la factura programada que ya existe y con el PDF firmado guardado en Documentos. El documento del contrato es el PDF firmado: el programa no genera su texto. En la ficha, «Adjuntar el contrato firmado…» y «Enlazar con la programada…» hacen lo mismo a mano. En curso (rama claude/contratos-firmados).

## Decisions
- 2026-12-28 18:55 · Creado como hijo de facturacion/contratos/generacion. Sustituye para los contratos vigentes a la decisión de facturacion/contratos del 2026-12-08 16:34, punto (8) («los contratos vigentes los incorpora el propietario a mano»): los incorpora Claude con el conector.
- 2026-12-28 18:55 · Planteamiento acordado con el propietario (Q1-Q4): (1) los contratos los lee Claude, no una función del programa, porque los firmados son escaneos sin texto; (2) se graban con el conector de Claude (`proponer_contrato` valida sin grabar, `grabar_propuesta_contrato` graba solo con el OK del propietario), no controlando la pantalla; (3) el documento del contrato es el PDF firmado y las cláusulas del tipo no cuentan; (4) los datos de los terceros que no coinciden con el contrato (nombre, documento de identidad, teléfono) se corrigen al darlo de alta, con `proponer_cambio_tercero` y `grabar_cambio_tercero`, también con su OK. Caso b de Fusión: espera la validación del propietario.
- 2026-12-28 18:55 · Los contratos y sus datos personales no se guardan en el repositorio, ni en los nodos ni en las PR.

## Requirements
- 2026-12-28 18:46 · Tengo los contratos de alquiler en formato PDF. Necesito que los proceses (iremos de uno en uno) y generes el contrato en ProConta con los datos del contrato y que adjuntes el contrato firmado a dicho contrato.
- 2026-12-28 18:52 · Q1) a) Mejor tu, que eres más bueno en estas cosas
- 2026-12-28 18:52 · Q2) c) (no puede insertarlo usando la integración con Claude en lugar de controlar remotamente la pantalla?)
- 2026-12-28 18:52 · Q3) a)
- 2026-12-28 18:52 · Q4) Ok
- 2026-12-28 18:55 · Ok, adelante
