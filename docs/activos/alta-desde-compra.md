---
title: Activo desde la factura de compra
depends_on: [activos, compras/factura-compra/tipo-de-operacion, contabilidad/cuenta-contable]
threads:
  - 2026-12-09 12:49 · Programar tipos de operación y alta de activos en compras | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHxqTvDj11pewujAyw94Rqt
---
## Summary
Casilla «¿Es activo?» en la imputación de la factura de compra y asistente que crea el activo (ficha, plan de amortización y subcuentas) o enlaza la compra con uno existente como mejora. Entrega 3 de los tipos de factura de compra; programada con la 2 y validada por el propietario (PR #316, esquema 113).
**Aceptación:** marcar «¿Es activo?» y terminar el asistente deja el activo con su plan y sus subcuentas (propias o comunes) y la factura con la subcuenta de rol ACTIVO; sin terminarlo la factura no se exporta; desmarcarla deshace el activo y sus subcuentas si no tienen apuntes ni amortizaciones; por debajo del importe mínimo la casilla sale sin marcar.

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde el hilo de tipos de factura de compra, entrega 3 del reparto aprobado por el propietario (2026-12-08 16:37).
- 2026-12-08 16:40 · Diseño (maqueta v5 https://claude.ai/artifact/Vt3Upy1STgNDGALTv4qu4i, casos «Servidor», «Portátil» y «Disco duro»): casilla «¿Es activo?» justo antes de la cuenta, con botón «Asistente…» y un tooltip que explique qué se considera activo contablemente. Asistente en 3 pasos: qué es (activo nuevo, mejora de uno existente o no es un activo), datos (tipo de activo, nombre, centro, amortización y subcuentas propias o comunes como 2170000/2817000/6817000) y repaso. Al confirmar crea el activo, su plan y sus subcuentas en ese momento con la plantilla del tipo; la factura toma la subcuenta de rol ACTIVO. Con la casilla marcada y el asistente sin terminar, la cuenta queda pendiente y la factura no se exporta. Desmarcar pide confirmación y deshace activo y subcuentas solo si no tienen apuntes ni amortizaciones; si la factura ya está exportada, antes hay que deshacer la exportación o re-exportar.
- 2026-12-08 16:40 · Parámetro nuevo de la sociedad «Importe mínimo para activar», 300 € por defecto: la casilla sale marcada si la cuenta propuesta es del grupo 2 y la base lo supera. Faltan tipos de activo para mobiliario (216) y equipos informáticos (217), que se dan de alta en Parámetros › Tipos de activo con su plantilla.

- 2026-12-09 12:49 · Se programa junto con la entrega 2 (compras/factura-compra/tipo-de-operacion 2026-12-09 12:49), en la misma PR. Desglose aprobado por el propietario: la factura guarda `FacturasCompra.EsActivo` y `FacturasCompra.IdActivo` (el activo creado o enlazado); el importe mínimo es un parámetro de la sociedad; la migración da de alta los tipos de activo de mobiliario (216, 10 años) y equipos para procesos de información (217, 4 años) con su plantilla.

- 2026-12-09 13:45 · Programado reutilizando ProConta.Activos (`ServicioActivos.AltaDesdeCompraAsync`, `MejoraDesdeCompraAsync`, `DeshacerDesdeCompraAsync`). El activo creado lleva en su descripción la marca de la factura que lo dio de alta: desmarcar la casilla solo borra el activo de esa factura (una mejora solo se desenlaza, y no cambia el coste ni el plan del activo mejorado). Deshacer se bloquea si otra factura o línea usa el activo, si hay amortizaciones contabilizadas o si sus subcuentas propias tienen apuntes, con el qué / por qué / qué hacer; las subcuentas comunes (2170000/2817000/6817000 y las del 216) nunca se borran. El asistente graba el enlace de la factura (`EsActivo`, `IdActivo`, cuenta) al confirmar, sin esperar al Guardar de la ficha. Tipos de activo de la migración: `MOBILIARIO` (216/2816/6816, 10 %) e `INFORMATICA` (217/2817/6817, 25 %); el asistente propone el tipo por la cuenta y no ofrece inmuebles, inversiones ni cuentas corrientes, que tienen su propia alta.
- 2026-12-09 18:27 · Validado por el propietario (entregas 2 y 3, PR #316).

## Requirements
- 2026-12-08 11:49 · Y si añadimos una marca '¿Es activo?' justo antes de la cuenta de gasto ? Eso incluso nos permitiría una pequeña pantalla de asistente para la creación del activo (o vinculación) y cuenta de gasto, con lo que la pantalla de facturas quedaría más limpia.
- 2026-12-08 11:49 · Un botón al lado de '¿Es activo?' para poder abrir el asistente para corregir o modificar alguna cosa.
- 2026-12-08 11:49 · El asistente, una vez creado el activo, generaría las subcuentas en ese momento. Si luego el operador cambia de opinión, habrá que deshacer el activo y subcuentas creadas.
- 2026-12-08 16:40 · draft: Casilla «¿Es activo?» con asistente en la factura de compra que crea el activo con su plan y subcuentas (o lo enlaza a uno existente) y lo deshace al desmarcarla, con el parámetro «Importe mínimo para activar» (300 €) y los tipos de activo de las cuentas 216 y 217.
- 2026-12-09 12:49 · answer: tipos de activo 216 y 217 creados por la migración con su plantilla → Ok
