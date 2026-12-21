---
title: Dividir una línea N43
depends_on: [norma43, norma43/pantallas, norma43/remesas, norma43/bancos, norma43/conciliacion, datos/esquema]
threads:
  - 2026-12-20 20:40 · Dividir una línea N43 en varias | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GLdQm4K3QyBQkreiVpy9RK7
---
## Summary
Divide a mano un movimiento bancario en dos o más partes, cada una con su importe y sus notas, para contabilizar cada parte en su sitio (por ejemplo, un cargo de Amazon que paga facturas de varios proveedores). Es el «SPLITEAR» del ERP.
Hecho y validado por el propietario el 2026-12-21 (PR #448): «Dividir línea…» y «Deshacer división» en el menú contextual de Líneas N43; `DivisionLineaN43.cs` (`ServicioRemesasN43.DividirAsync`, `BloqueoDivision`, `ErrorPartes` y el deshacer) en `src/ProConta.Norma43/Remesas`, sobre el mismo desglose que las remesas (`EscribirExtractoAsync`); diálogo `DivisionN43VM` con `DialogosLineasN43.CrearDividirLinea`; campo «555 de divisiones» en la ficha de Cuentas bancarias. Sin cambio de esquema. Pruebas: `DivisionN43Tests` (sin BD) y `DivisionN43AccessTests`.
**Aceptación:** un cargo de 100 € se divide en partes de 60 € y 40 € con sus notas; las partes salen en Líneas N43 sin cuenta y con sus notas; contabilizado todo, el banco baja 100 €, cada cuenta de gasto sube lo suyo y la 555 de divisiones queda a cero; unas partes que no suman el movimiento no se graban; «Deshacer división» deja el movimiento entero y sin cuenta.

## Decisions
- 2026-12-20 20:40 · Creado en el hilo «Dividir una línea N43 en varias» como nodo hijo de norma43 (el propietario aprueba la propuesta, P1 y P2, 2026-12-20 20:07).
- 2026-12-20 20:40 · Diálogo «Dividir línea» (P2, propietario 2026-12-20 20:07: «Sí, así es ok»): una fila por parte con su importe y sus notas (las de `LineasExtractoBancario.Notas`, hasta 255 caracteres), empieza con dos partes, «Añadir parte» y quitar (quedan dos como mínimo, hasta 50); la última propone lo que falta mientras no se escriba en ella. «Dividir» solo se activa si los importes son positivos con dos decimales y suman el movimiento al céntimo. Las partes no llevan cuenta: se les pone después como a cualquier línea (asignar cuenta, palabras clave, «Buscar por importe», contabilizar).
- 2026-12-20 20:40 · Contabilidad (P1, propietario 2026-12-20 20:07: «Sí, para eso está esa 555. Si no existe, sí, créala»): como en el ERP, el movimiento del banco va a la 555 de divisiones de su banco (`ConfiguracionesContablesCuentaBancaria.IdIdentidadSplit`, la Cuenta555Split del ERP, p. ej. 5550045 y 5550047) y cada parte va de esa 555 a su cuenta; contabilizado todo, queda a cero. Si el banco no la tiene, al dividir se crea la siguiente 555 libre del ejercicio de la línea con el nombre «<banco> divisiones» y se guarda en su configuración; si la tiene pero no existe en ese ejercicio, se da de alta en él. También se elige en la ficha de la cuenta bancaria (Parámetros y tablas › Cobros y pagos › Cuentas bancarias), campo «555 de divisiones».
- 2026-12-20 20:40 · Desglose: como una remesa (norma43/remesas), un lote con formato DIVISION y un extracto ficticio con `IdLineaExtractoOrigen` = el movimiento, con una línea por parte (mismo sentido, fechas, concepto y documento que el movimiento, su importe y sus notas). Va en la cuenta bancaria ficticia de divisiones de su banco, con la misma entidad, oficina y divisa y número de cuenta «D» y las nueve últimas cifras del suyo (no choca con otras cuentas de la misma oficina ni con un fichero Norma 43, que solo trae cifras); su cuenta contable es la 555 de divisiones. Se crea sola la primera vez y, si la 555 del banco cambia, toma la nueva. No se le calcula IBAN.
- 2026-12-20 20:40 · Qué se puede dividir: un movimiento del banco (no una parte de otro desglose), sin desglosar, sin asiento con su cuenta (aparcado en la 555 de pendientes vale: su asiento provisional se sustituye por el de la 555 de divisiones), sin facturas enlazadas (hay que quitar antes el enlace y enlazar luego cada factura con su parte), que no vaya emparejado con PayPal y de un ejercicio abierto.
- 2026-12-20 20:40 · Deshacer división: revierte el lote del extracto ficticio (con fecha, operador y motivo, sin borrar filas), descarta las cuentas de las partes y quita la 555 de divisiones del movimiento, que queda entero y sin cuenta; las notas de las partes se pierden. Se bloquea si alguna parte tiene asiento o facturas enlazadas, o si el movimiento del banco ya tiene asiento: hay que deshacer eso antes. «Deshacer explosión» no vale para un movimiento dividido y lo dice.
- 2026-12-21 09:16 · Validado por el propietario («Funciona perfecto», probado en producción): deja de ser borrador.

## Requirements
- 2026-12-20 20:02 · Poder hacer un 'split' de una línea N43.
- 2026-12-20 20:02 · Necesitaría una opción de hacer un split manual de una línea en dos o mas, pudiendo escribir un texto en cada línea (a través del nuevo campo 'Notas') para poderlas diferenciar más adelante
- 2026-12-20 20:07 · P1: Sí, para eso está esa 555. Si no existe, sí, créala
- 2026-12-20 20:07 · P2: Sí, así es ok
- 2026-12-21 09:16 · Funciona perfecto
