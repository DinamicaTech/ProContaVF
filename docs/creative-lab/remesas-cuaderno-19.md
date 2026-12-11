---
title: Remesas cuaderno 19
status: idea
depends_on: [norma43/remesas, terceros/roles/mandato-sepa, organizacion/formas-pago, facturacion/factura-venta, facturacion/programadas]
threads:
  - 2026-12-11 12:05 · Analizar envío de remesas cuaderno 19 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GKFyujtP2PGPMj2hpi4BiS1
---
## Summary
Emitir desde ProContaVF los ficheros de adeudos domiciliados (cuaderno 19, SEPA Core, XML pain.008.001.08) de las facturas de venta con forma de pago SEPA, para subirlos a la banca electrónica en lugar de mantener a mano la remesa programada en la web del banco. Solo esquema Core; remesas bajo demanda. Cuando salga del laboratorio irá a un nodo nuevo, facturacion/remesas-sepa.
**Análisis (2026-12-11):** el formato vigente es el XML ISO 20022 pain.008.001.08 (el 19.14 plano está en desuso). Desde noviembre de 2026 la dirección postal solo se admite estructurada o híbrida (como mínimo población y país); en adeudos la dirección del deudor solo es obligatoria si su banco está fuera del EEE. Desde 2016 el BIC no es obligatorio y el primer adeudo puede ir como recurrente (RCUR).
Ya existe y encaja: las facturas validadas con forma de pago SEPA (110) y su día de pago, también en programadas y contratos (fecha de cargo); el IBAN validado del cliente y su forma y día de pago por defecto; la cuenta bancaria de cobro de cada forma de pago y empresa (FormasPagoSociedad.IdCuentaBancaria, la cuenta del acreedor); el identificador de acreedor que ya calcula el mandato en PDF; y, del lado del banco, la explosión de remesas, la conciliación de devoluciones y ReintentosSEPA (norma43/remesas). Con una remesa emitida, la explosión de la línea N43 deja de adivinar: casa con la remesa y sus recibos exactos.
Falta:
1. **Mandatos como dato** (hoy solo se imprime el PDF): tabla de mandatos por cliente y empresa con referencia (hasta 35 caracteres, única por acreedor), fecha de firma, IBAN, periódico o único, estado y fecha del último cargo (caduca a los 36 meses sin cargos). Si cambia el IBAN de un mandato vivo, el siguiente recibo lleva la marca de modificación. Se cargan los mandatos que ya conoce el banco con su referencia y fecha de firma, aunque la referencia no sea el código de cliente (respuesta Q1).
2. **Sufijo del identificador de acreedor**: lo asigna el banco con el contrato de adeudos (hoy se fija 000); un campo por empresa, o por cuenta bancaria si hay contratos en varios bancos.
3. **Remesa emitida y sus recibos**: elegir empresa, cuenta y fecha de cargo; la pantalla propone las facturas SEPA pendientes de cobro y las devueltas pendientes de reintentar, y el operador marca las que entran (una remesa puntual o la del mes, bajo demanda). El XML lleva un bloque por fecha de cobro y tipo de secuencia y, por recibo, el número de factura en el concepto, un identificador propio y los datos del mandato. Tabla de remesas (estado borrador, generada, enviada; la cierra la línea N43 al explotarse) y tabla de recibos (factura, remesa, importe, identificador, mandato, número de intento), que convive con Facturas.LineaN43 y ReintentosSEPA.
4. **Plazos**: el banco debe tenerla al menos un día hábil antes del cargo (con su hora de corte, a menudo dos o tres días); la factura hace de preaviso al cliente.
5. **Envío**: se sube a mano en la banca electrónica; la conexión directa con el banco (EBICS, Editran) queda fuera.
Tabla de vencimientos (pregunta abierta, recomendación: no por ahora): con un vencimiento por factura, la fecha de cargo es el día de pago de la factura y la tabla de recibos cubre lo demás. Se añadiría sin rehacer nada si un día se fraccionan facturas o se hace la previsión de tesorería (creative-lab/tesoreria).

## Decisions
- 2026-12-11 12:05 · Creado como idea en el laboratorio, a petición del propietario. No se construye nada mientras sea una idea.
- 2026-12-11 12:05 · Respuestas del propietario (11:59): Q1 se cargan los mandatos que ya tiene el banco con su referencia y fecha de firma, sin pedir mandatos nuevos; Q2 solo SEPA Core; Q3 remesas bajo demanda, desde una pantalla que enseña los recibos pendientes (p. ej. una puntual y, una semana después, la del mes); Q4 al salir del laboratorio irá al nodo nuevo facturacion/remesas-sepa. Queda abierta la pregunta de la tabla de vencimientos (recomendación: no hace falta por ahora).

## Requirements
- 2026-12-11 11:49 · idea: Emitir desde ProContaVF las remesas de recibos domiciliados en formato cuaderno 19 (SEPA Core, XML pain.008) para subirlas al banco, en lugar de mantener la remesa programada en la web del banco.
- 2026-12-11 11:49 · Vamos a hacer un análisis de lo que implica emitir ficheros de domiciliación en formato cuaderno 19
- 2026-12-11 11:59 · answer: ¿Las referencias de mandato del banco se respetan? → Ok (se cargan tal cual con su fecha de firma)
- 2026-12-11 11:59 · answer: ¿Core o también B2B? → Solo core
- 2026-12-11 11:59 · answer: ¿Una remesa al mes o una por día de pago? → Bajo demanda. Entiendo que al entrar en la pantalla de generar remesa aparecerán los vencimientos pendientes, por lo que podría generar una puntual y una semana después hacer la de todo el mes
- 2026-12-11 11:59 · answer: ¿Dónde va al salir del laboratorio? → Ok al nodo (facturacion/remesas-sepa)
- 2026-12-11 11:59 · question: ¿Necesitamos una tabla de Vencimientos o algo parecido? En un principio, una factura tiene solo un vencimiento, pero no tengo claro si esta tabla intermedia nos aporta algún valor añadido. Opciones: (a) sin tabla de vencimientos, solo la de recibos de las remesas ✅ recomendada; (b) tabla de vencimientos ya, pensando en fraccionamientos y previsión de tesorería.
