---
title: Revisión incidencias
depends_on: [contabilidad/procesos/liquidacion-iva, contabilidad/modelos-tributarios/presentacion, pantalla-de-inicio, informes/informe-gestoria]
status: draft
threads:
  - 2026-12-04 09:17 · Cuadrar libro de IVA repercutido con las 477 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GCh8HGqPCQFGef3pwQ92oFZ
---
## Summary
Aquí se resuelven, una a una, las incidencias y avisos de cuadre contable que muestra ProConta (informe para la gestoría, salud de Inicio). Cada incidencia lleva su diagnóstico, el arreglo de datos que toque y, si es un fallo del programa, su corrección en el nodo responsable.
Primera incidencia: aviso 3 del informe (libro de IVA repercutido 1T frente a las 477). Entregas: (1) hecha, código de operación de las compras migradas del ERP (solo datos); (1b) hecha, código de operación del libro de IVA soportado importado de ContaSol (solo datos); (2) pendiente, liquidaciones a 0 € y reconocimiento de la liquidación; (3) pendiente, corregir el IVA de una factura de un trimestre cerrado (Amazon del 26/01/2026).

## Decisions
- 2026-12-04 10:30 · Diagnóstico del aviso 3 (1T 2026: libro 3.325,08 €, 477 −30,37 €): no es un apunte suelto del Diario. Los 303 del 1T y 2T se dieron de alta desde la consulta a la AEAT, que los guarda con resultado 0; la liquidación propuso liquidar 0 € (asientos 12852 y 12853, todo el resultado a la 6391) y el cuadre solo reconoce la liquidación si lleva 4700 o 4750, así que la cuenta como IVA del trimestre. El aviso de Inicio «Liquidar el IVA del 1T» tiene la misma causa. Arreglo en tres entregas en este nodo, en el orden que pidió el propietario.
- 2026-12-04 11:55 · Entrega 1: la migración del ERP copió FacturasCompra.TipoOperacion tal cual, pero en el ERP 1 es importación y 2 intracomunitaria, al revés que en ProContaVF (OperacionCompra: 1 intracomunitaria, 2 importación). En la BD de producción se intercambiaron 1 y 2 en las 257 compras con FuenteImportacion = 'ERP' (ninguna editada después), con copia de seguridad previa; no cambia asientos ni libros de IVA, que vienen de ContaSol con sus cuentas. El migrador no se cambia (decisión del propietario 2026-12-04 11:54: no se volverá a ejecutar).
- 2026-12-04 12:15 · Entrega 1b (propietario 11:57, «soluciona el punto 3. Sin actualizar el importador»; aplicada con su OK de 12:06): el libro de IVA soportado importado de ContaSol traía el tipo de operación cruzado, pero no como un intercambio simple. De sus 284 registros exteriores (OperadorCreacion del importador y MapasIdentidadContaSol), 242 SOPORTADO_2 eran intracomunitarios según su asiento (llevan 477), 13 SOPORTADO_1 eran importaciones (4724 sin 477), 28 ya estaban bien y 1 no tiene evidencia (se deja). Se corrigieron en producción por la evidencia del asiento las 255 contradictorias: IdTipoOperacion, ClaveRegimen (09/13), CalificacionOperacion (S2/S1) y la cuota autorrepercutida del desglose y de la cabecera; copia previa. El 303, los libros y el informe no cambian, porque ya deducían la operación del asiento. El importador no se cambia.

## Requirements
- 2026-12-04 09:17 · En este nodo vamos a ir resolviendo las incidencias y avisos que aparecen en ProConta relacionados con cuadres contables.
- 2026-12-04 09:17 · El primero es uno que aparece en el informe Excel para la gestoría: 3 Libro de IVA repercutido frente a las 477 · 1T 3.325,08 -30,37 3.355,45 Revisar
- 2026-12-04 11:04 · Lo más sencillo es modificarla y marcarla como 'importación' y sin IVA, así debería cuadrarte con lo presentado por la gestoria, no ? (implica eliminar el apunte a la 4724001)
- 2026-12-04 11:51 · Primero arreglemos los '1' y '2' de la importación del ERP. Simplemente modificar el valor de las facturas importadas el ERP.
- 2026-12-04 11:54 · No hace falta actualizar el migrador del ERP.
- 2026-12-04 11:57 · De momento, soluciona el punto 3. Sin actualizar el importador.
- 2026-12-04 12:06 · aplica la corrección del libro de IVA soportado
- **Aceptación:** entrega 1, una compra del ERP de importación (código 1 en el ERP) queda como Importación en Compras y una intracomunitaria (código 2) como Intracomunitaria, en la BD de producción (ejemplos: EtiquetadoraNimbot de Amazon → Importación; AirBnBCadiz02 → Intracomunitaria). Al terminar las tres entregas, el aviso 3 del informe y el aviso de liquidación de Inicio del 1T no salen, y el 303 calculado del 1T coincide con el presentado (1.330,59 €).
