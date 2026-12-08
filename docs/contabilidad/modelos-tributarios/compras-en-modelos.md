---
title: Compras en los modelos 303 y 347
status: draft
depends_on: [contabilidad/modelos-tributarios/modelo-303, contabilidad/modelos-tributarios/modelo-347, compras/factura-compra/tipo-de-operacion]
---
## Summary
Dos ajustes de los modelos que pidió la gestoría al validar los tipos de factura de compra (2026-12-08): los abonos de compras a las casillas 40-41 del 303 y los servicios de fuera de la UE en el 347. Entrega 4; puede ir en paralelo a las demás. Sin programar.
**Aceptación:** un abono de compra del trimestre sale en las casillas 40 y 41 del 303 (cuota por el porcentaje deducible) y no resta en la 28-29; un prestador de servicios de fuera de la UE con más de 3.005,06 € en el año sale en el 347 con provincia 99 y el código ISO de su país, y una importación de bienes no sale.

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde el hilo de tipos de factura de compra, entrega 4 del reparto aprobado por el propietario (2026-12-08 16:37).

## Requirements
- 2026-12-08 16:29 · Al generar el 303, la rectificación de deducciones se lleva a las casillas 40 y 41, aplicando el porcentaje deducible únicamente a la cuota
- 2026-12-08 16:29 · Esto es más bien de modelos tributarios, pero hay que incluir en el modelo 347 el total de facturas de proveedores fuera de la EEUU si suman más de 3.005€, con el código de provincia 99 y el código ISO del país.
- 2026-12-08 16:33 · Sí, correcto, el 347 sería solo para servicios
- 2026-12-08 16:40 · draft: Llevar al 303 los abonos de compras a las casillas 40 y 41 (con el porcentaje deducible solo sobre la cuota) y añadir al 347 los prestadores de servicios de fuera de la UE que superen 3.005,06 € en el año, con provincia 99 y el código ISO de su país.
