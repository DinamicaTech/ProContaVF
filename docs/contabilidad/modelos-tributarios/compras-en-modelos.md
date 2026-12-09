---
title: Compras en los modelos 303 y 347
status: draft
depends_on: [contabilidad/modelos-tributarios/modelo-303, contabilidad/modelos-tributarios/modelo-347, compras/factura-compra/tipo-de-operacion]
threads:
  - 2026-12-09 12:55 · Llevar las compras a los modelos 303 y 347 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GB2asfMrQk4wuu9iy8dybXb
---
## Summary
Dos ajustes de los modelos que pidió la gestoría al validar los tipos de factura de compra (2026-12-08): los abonos de compras a las casillas 40-41 del 303 (y lo autorrepercutido de los intracomunitarios o con ISP a las 14-15; también en el 390 y en el informe para la gestoría) y los servicios de fuera de la UE en el 347 con provincia 99 y su país. Entrega 4, en paralelo a las demás. Programado (`Calculo303`, `Modelo303`, `Modelo390`, `Modelo347`, `Servicio347`, `ClasificadorLineasIva`, hoja «IVA 303»), sin cambio de esquema; pendiente de que el propietario lo valide.
**Aceptación:** un abono de compra del trimestre sale en las casillas 40 y 41 del 303 (cuota por el porcentaje deducible) y no resta en la 28-29; un prestador de servicios de fuera de la UE con más de 3.005,06 € en el año sale en el 347 con provincia 99 y el código ISO de su país, y una importación de bienes no sale.

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde el hilo de tipos de factura de compra, entrega 4 del reparto aprobado por el propietario (2026-12-08 16:37).
- 2026-12-09 12:55 · Abono de compra = registro de IVA soportado de una factura de compra enlazada a la que rectifica (FacturasCompra.IdRegistroFacturaRectificada, por su asiento) o con la base total negativa. La anulación que graba el contra-asiento al deshacer una exportación (Estado ANULACION) va con el signo cambiado, así que se mira al revés: es de un abono si su base es positiva; así factura y anulación caen siempre en las mismas casillas. Sirve también para lo importado de ContaSol y del ERP.
- 2026-12-09 12:55 · 303: los abonos de compras salen de las casillas 28 a 39 y van a la 40 (la base entera de lo deducible, 100 % y prorrata, con su signo) y a la 41 (la cuota 100 % deducible entera más Redondear(cuota en prorrata × prorrata provisional, 2), una vez por trimestre). Lo no deducible y lo sin clasificar no entran (siguen en el informativo). La parte de prorrata cuenta como deducida con la provisional para la regularización anual.
- 2026-12-09 12:55 · Abonos de compras intracomunitarias o con inversión del sujeto pasivo: lo autorrepercutido va a las casillas 14 y 15 (modificación de bases y cuotas, con signo) y no a las 10 a 13, que no admiten negativos; lo deducible, a la 40 y la 41. Propuesta aceptada por el propietario (2026-12-09 12:49).
- 2026-12-09 12:55 · 390: la rectificación de deducciones va en las casillas 639 (base) y 62 (cuota), la suma de las 40 y 41 de los cuatro 303; los abonos no entran en los grupos de lo deducible por tipo ni en las intracomunitarias devengadas (van en la 29/30 con la modificación). Informe para la gestoría: línea «Rectificación de deducciones (abonos de compras)» en la hoja «IVA 303», con fórmulas sobre la columna Rectificativa de «Datos IVA», que ahora también marca los abonos de compras.
- 2026-12-09 12:55 · 347: los proveedores con zona fiscal «Fuera de la UE» (Terceros.ZonaFiscal FUERA_UE) entran por todas sus compras menos las importaciones de bienes (las que no autorrepercuten el IVA) y las que llevan retención, por la base y con la marca de inversión del sujeto pasivo, si pasan de 3.005,06 € en el año (abonos con su signo). En el fichero, sin NIF español (posiciones 18-26 en blanco), provincia 99 y código ISO del país (77-80). País: el de la ficha (código numérico ISO 3166, alfa-3 o alfa-2), si no el prefijo del NIF y si no el del libro de IVA; sin ninguno, error que manda a la ficha del tercero. No se mira la marca «no incluir en el 347» del libro: las compras grabadas antes de los tipos de factura la tienen solo por no ser nacionales. El hilo de las entregas 2-3 graba esa marca a verdadero en el tipo «Servicios de fuera de la UE» sin retención.

## Requirements
- 2026-12-08 16:29 · Al generar el 303, la rectificación de deducciones se lleva a las casillas 40 y 41, aplicando el porcentaje deducible únicamente a la cuota
- 2026-12-08 16:29 · Esto es más bien de modelos tributarios, pero hay que incluir en el modelo 347 el total de facturas de proveedores fuera de la EEUU si suman más de 3.005€, con el código de provincia 99 y el código ISO del país.
- 2026-12-08 16:33 · Sí, correcto, el 347 sería solo para servicios
- 2026-12-08 16:40 · draft: Llevar al 303 los abonos de compras a las casillas 40 y 41 (con el porcentaje deducible solo sobre la cuota) y añadir al 347 los prestadores de servicios de fuera de la UE que superen 3.005,06 € en el año, con provincia 99 y el código ISO de su país.
- 2026-12-09 12:49 · Ok con la propuesta del abono intracomunitario
