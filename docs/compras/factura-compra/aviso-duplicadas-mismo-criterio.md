---
title: Mismo criterio de duplicadas en el aviso y en Compras
depends_on: [compras/factura-compra, pantalla-de-inicio]
threads:
  - 2026-12-17 05:10 · Aviso de bases de recibidas y detalle del pasivo deudor | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GAdF9qgYXG5MHdYibmw12zK
---
## Summary
El aviso S10 de Inicio («posibles compras duplicadas») busca mismo proveedor y mismo total con fechas a menos de 7 días, o mismo número; la pantalla de Compras («Posibles duplicadas», criterio del propietario del 2026-12-12) busca mismo número, o mismo total (±0,02) en la misma fecha. El aviso enseña pares que la pantalla no lista y no se pueden resolver desde ella (2026-12-17: Soluciones Corporativas IP, DD202613888 del 22/01 y DD202617810 del 28/01, 12,10 €). Programado en la PR #434 y validado por el propietario el 2026-12-23.
**Aceptación:** con una copia de producción del 17/12, el aviso y el filtro «Posibles duplicadas» dan las mismas facturas; el par de Soluciones Corporativas IP no avisa.

## Decisions
- 2026-12-17 05:10 · Creado como borrador a petición del propietario («Apunta como tercer punto pendiente»).
- 2026-12-17 05:55 · Programado a petición del propietario («ya puedes aplicar todos los cambios pendientes»): El aviso agrupa las facturas enlazadas por ValidacionesCompra.DuplicadasDeCada (la función del filtro de la pantalla) frente a las de todos los ejercicios; el número de otro ejercicio lleva «(de AAAA)». Con la copia de producción del 17/12 el par de Soluciones Corporativas IP ya no avisa.
- 2026-12-23 18:48 · Validado por el propietario («Validado»), probado en producción tras instalar la PR #434.

## Requirements
- 2026-12-17 05:10 · Apunta como tercer punto pendiente.
- 2026-12-17 05:10 · draft: El aviso de posibles compras duplicadas de la salud de Inicio usa el mismo criterio que el filtro «Posibles duplicadas» de Compras › Facturas de compra (mismo proveedor y mismo número, o mismo total ±0,02 en la misma fecha; sin las marcadas como duplicadas ni las revisadas como correctas), con una sola función para los dos.
