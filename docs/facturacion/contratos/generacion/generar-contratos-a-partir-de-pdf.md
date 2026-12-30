---
title: Generar contratos a partir de PDF
depends_on: [plataforma/conector-claude]
status: draft
threads:
  - 2026-12-28 18:55 · Incorporar contratos firmados en PDF | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GFeTxK1QEG1MM2s3it9zNsC
---
## Summary
Incorporar a ProConta los contratos de alquiler vigentes que ya están firmados en papel (PDF escaneado y, a veces, su Word). Claude lee cada contrato, uno a uno, enseña al propietario los datos que va a cargar y, con su OK, da de alta el contrato con el conector de Claude: estado «Firmado», sin crear programada ni primera factura, enlazado con la factura programada que ya existe y con el PDF firmado guardado en Documentos. El documento del contrato es el PDF firmado: el programa no genera su texto. En la ficha, «Adjuntar el contrato firmado…» y «Enlazar con la programada…» hacen lo mismo a mano. Entrega 1 fusionada (PR #591) e instalada el 2026-12-29 (HEAD.3091), con el conector al día el 2026-12-30. Primer contrato dado de alta en producción el 2026-12-30 (C-0002). Entrega 2 validada y fusionada el 2026-12-30 (PR #600): al dar de alta un contrato, los arrendatarios personas reciben el domicilio del activo, y el conector da de alta los terceros que falten. Sigue en borrador mientras queden contratos por incorporar, uno a uno.

## Decisions
- 2026-12-28 18:55 · Creado como hijo de facturacion/contratos/generacion. Sustituye para los contratos vigentes a la decisión de facturacion/contratos del 2026-12-08 16:34, punto (8) («los contratos vigentes los incorpora el propietario a mano»): los incorpora Claude con el conector.
- 2026-12-28 18:55 · Planteamiento acordado con el propietario (Q1-Q4): (1) los contratos los lee Claude, no una función del programa, porque los firmados son escaneos sin texto; (2) se graban con el conector de Claude (`proponer_contrato` valida sin grabar, `grabar_propuesta_contrato` graba solo con el OK del propietario), no controlando la pantalla; (3) el documento del contrato es el PDF firmado y las cláusulas del tipo no cuentan; (4) los datos de los terceros que no coinciden con el contrato (nombre, documento de identidad, teléfono) se corrigen al darlo de alta, con `proponer_cambio_tercero` y `grabar_cambio_tercero`, también con su OK. Caso b de Fusión: espera la validación del propietario.
- 2026-12-28 18:55 · Los contratos y sus datos personales no se guardan en el repositorio, ni en los nodos ni en las PR.
- 2026-12-28 19:16 · Entrega 1. Estado nuevo «Firmado» (texto en `ContratosAlquiler.Estado`, sin cambio de esquema). `ServicioContratos.AdjuntarFirmadoAsync` comprueba que el fichero existe, es un PDF (cabecera %PDF) y no pasa de 50 MB, lo guarda en Documentos (tipo CONTRATO, subcarpeta Contratos, «<contrato> firmado.pdf», versión nueva si se repite) vinculado al contrato, a cada arrendatario, representante y avalista y al activo, y deja el contrato «Firmado» con ese documento; un contrato de baja sigue de baja. Generar después el documento del programa no le quita el «Firmado» ni cambia su documento. `EnlazarProgramadaAsync` enlaza una programada de la sociedad que no tenga otro contrato, con control de versión y el permiso FacturasEditar; no la modifica. Un contrato ya vigente se guarda sin «Crear la factura programada al guardar», así que no nace otra programada ni la primera factura.
- 2026-12-28 19:16 · Ficha: en «Más ▾», «Adjuntar el contrato firmado…» (guarda antes los cambios y pide el PDF) y «Enlazar con la programada…» (solo sin programada; propone las libres que facturan el activo del contrato, primero las de sus arrendatarios). Listado y ficha enseñan «Firmado».
- 2026-12-28 19:16 · Conector: `proponer_contrato` aplica los valores del tipo a lo que no se indique, valida como la ficha, comprueba terceros, activo, programada libre y PDF, y avisa sin bloquear de lo que conviene mirar (sin PDF, sin programada, importe de la programada distinto de la renta, otro contrato en el mismo activo); `grabar_propuesta_contrato` graba exactamente lo propuesto una sola vez: el contrato, el enlace con la programada y el PDF, y dice lo que haya quedado pendiente. Las notas del contrato llevan «Propuesto por el asistente IA (Claude)». `proponer_cambio_tercero` cambia solo nombre, apellidos, razón social, documento y su tipo, teléfono y correo, valida con las reglas de la ficha del tercero y `grabar_cambio_tercero` lo rechaza si la ficha ha cambiado desde la propuesta. Con la copia de pruebas, el conector desvía como el programa lo que escribiría fuera de su carpeta (plataforma/entorno-pruebas).
- 2026-12-28 20:05 · Pestaña «Documentos» en la ficha del contrato (propietario 2026-12-28 19:50, opción a a las 19:56): el panel común del gestor documental con los documentos del contrato y los de su activo, columna «De» (Contrato, Activo o Contrato y activo); lo que se añade, se suelta o se vincula desde ahí queda vinculado al contrato y al activo, para que el certificado energético o la cédula sirvan al siguiente contrato del piso. «Desvincular de aquí» quita el vínculo con el contrato, o con el activo si el documento solo estaba por él. Sale al guardar el contrato.
- 2026-12-28 20:40 · Panel derecho de la ficha según la pestaña (propietario 2026-12-28 20:30 y 20:34): en Documentos enseña el documento elegido con la vista previa del gestor documental (PDF con el visor de Edge, imágenes; el resto con un aviso para abrirlo) y «Elige un documento de la lista» sin selección; en Tareas no hay panel derecho y la lista ocupa todo el ancho; en Datos, Cláusulas y Faltan sigue el texto del contrato.
- 2026-12-28 20:36 · Fusión de la entrega 1 con el OK del propietario («Ok, adelante la fusión. Aún no instales en producción»). El nodo sigue en borrador hasta instalarla y dar de alta los contratos.
- 2026-12-30 11:39 · Primer contrato incorporado en producción con el OK del propietario (C-0002, «Firmado», enlazado con su programada y con el PDF firmado en Documentos), tras corregir con el conector las fichas de sus cuatro arrendatarios (apellidos, documento y teléfono).
- 2026-12-30 11:48 · Domicilio de los arrendatarios (opción a del propietario): al dar de alta un contrato, `proponer_contrato` propone para cada arrendatario persona física el domicilio del activo (dirección como la escribe el contrato, código postal, municipio, provincia y país 724) con su antes y después en «domicilios», y `grabar_propuesta_contrato` lo graba antes que el contrato con el mismo OK. Las empresas conservan su domicilio fiscal. Sin dirección en el activo, avisa y no cambia nada; `domicilioDelActivo = false` lo omite. `proponer_cambio_tercero` también cambia el domicilio. Caso b de Fusión.
- 2026-12-30 11:57 · Alta de terceros (opción a del propietario): `proponer_alta_tercero` valida sin grabar un tercero nuevo con las reglas de su ficha, sin roles, y rechaza un NIF que ya tiene otro tercero; `grabar_alta_tercero` lo graba una sola vez con el OK del propietario, para los arrendatarios del contrato que no están en ProConta.
- 2026-12-30 11:57 · Un contrato firmado por una sociedad con su denominación anterior se da de alta en la sociedad de ProConta que la sucede: SYSTEMTRONIC SOFTWARE SL es la 002 con otra denominación social.
- 2026-12-30 12:07 · Entrega 2 validada por el propietario y fusionada; se instala en producción.

## Requirements
- 2026-12-28 18:46 · Tengo los contratos de alquiler en formato PDF. Necesito que los proceses (iremos de uno en uno) y generes el contrato en ProConta con los datos del contrato y que adjuntes el contrato firmado a dicho contrato.
- 2026-12-28 18:52 · Q1) a) Mejor tu, que eres más bueno en estas cosas
- 2026-12-28 18:52 · Q2) c) (no puede insertarlo usando la integración con Claude en lugar de controlar remotamente la pantalla?)
- 2026-12-28 18:52 · Q3) a)
- 2026-12-28 18:52 · Q4) Ok
- 2026-12-28 18:55 · Ok, adelante
- 2026-12-28 19:50 · Faltaría una pestaña 'documentos' en la ficha del contrato donde poder consultar y añadir documentos relacionados con el contrato (certificado energético, cédula de habitabilidad, etc.)
- 2026-12-28 19:56 · (a)
- 2026-12-28 20:30 · Bueno, sería útil que al seleccionar un documento, se vea a la derecha en lugar del contrato de alquiler, que no tiene mucha utilidad en esa pestaña
- 2026-12-28 20:34 · Vale, la duda es si realmente hemos de mostrar el 'borrador' del contrato en la pestaña de tareas ...
- 2026-12-28 20:36 · Ok, adelante la fusión. Aún no instales en producción.
- 2026-12-30 11:47 · Ok, al importar un contrato, asigna la dirección de los inquilinos como la del activo.
- 2026-12-30 11:48 · (a) Adelante
- 2026-12-30 11:57 · a) Sí, en la 002, es la misma empresa, solo cambió denominación social
- 2026-12-30 12:07 · Ok, fusiona ya actualiza producción

## Criterios de aceptación
- Proponer un contrato o un cambio de tercero no graba nada; grabar hace exactamente lo propuesto y una sola vez.
- Un contrato con terceros, activo o programada que no existen, una programada de otro contrato, un índice desconocido o un PDF que no existe o no es PDF vuelve con el error y su «Qué hacer».
- El contrato grabado queda «Firmado», enlazado con la programada que ya existía, sin programada ni factura nuevas, y con el PDF en Documentos vinculado al contrato, los firmantes y el activo.
- Generar el documento de un contrato firmado no le quita el «Firmado».
- Al grabar un contrato, sus arrendatarios personas quedan con el domicilio del activo; las empresas no cambian.
- El alta de un tercero con un NIF que ya existe vuelve con el error y dice qué tercero lo tiene.
- Un cambio de tercero no se graba si la ficha ha cambiado desde la propuesta; un NIF español mal escrito no pasa.
- Pruebas: ContratosAccessTests (3 nuevas) y ContratosConectorAccessTests (3), y prueba de punta a punta por MCP con una copia de producción marcada como de pruebas.
