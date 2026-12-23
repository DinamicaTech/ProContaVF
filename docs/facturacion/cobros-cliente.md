---
title: Cobros del cliente en su ficha
status: stable
depends_on: [facturacion/remesas-sepa, norma43/remesas, terceros/pantallas, norma43/conciliacion]
threads:
  - 2026-12-13 10:23 · Mostrar cobros en la ficha del cliente | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GNmFou1QR9CcNo3PgiXPDX8
mockups:
  - 2026-12-13 10:27 · Pestaña Cobros de la ficha del cliente (v2) | https://claude.ai/artifact/Y7QHouExMf78X7LNrZC9LX | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GNmFou1QR9CcNo3PgiXPDX8 | mockups/terceros-cobros.png
---
## Summary
Pestaña «Cobros» de la ficha del tercero, después de Ventas, con lo que ha cobrado la sociedad activa a ese cliente. Arriba, cuatro cifras del ejercicio elegido (cobrado, pendiente de cobro, recibos sin conciliar y devoluciones). Debajo, dos listas: los movimientos del banco (Líneas N43) enlazados con el cliente que no son de una remesa (llevados a su 430 o que cobran o devuelven sus facturas) y sus recibos SEPA, cada uno con su remesa, su estado y si está conciliado con su línea N43. Desde el menú contextual se puede desenlazar un movimiento (borra su asiento, suelta sus facturas y quita la subcuenta de destino) y marcar un recibo como devuelto. Código en `src/ProConta.Facturacion/CobrosCliente`, `src/ProConta.Facturacion.UI` (CobrosTerceroVM, VistaCobrosTercero) y `src/ProConta.Norma43/Conciliacion/DesenlaceLineaN43.cs`.
**Aceptación:** en la ficha de un cliente con remesas y transferencias, la pestaña Cobros enseña sus movimientos sin la línea de la remesa, sus recibos conciliados o no, las cuatro cifras del ejercicio, y las dos acciones dejan la línea sin cuenta ni facturas y el recibo devuelto. Pruebas: CobrosClienteTests, DesenlaceN43Tests, BusquedaImporteN43AccessTests (desenlazar) y RemesasSepaAccessTests (pestaña).

## Decisions
- 2026-12-12 14:36 · [replaced by 2026-12-13 11:00] Pestaña de solo lectura, sin cambios en la base de datos.
- 2026-12-13 10:51 · Maqueta v2: https://claude.ai/artifact/Y7QHouExMf78X7LNrZC9LX (copia en sources/maquetas/TercerosCobros).
- 2026-12-13 11:00 · Pestaña «Cobros» después de Ventas, solo de la sociedad activa, con el mismo filtro de ejercicios que Ventas y buscador de texto. Sin el rol Cliente, un aviso con «Ir a Roles», como Ventas. Sin esquema nuevo.
- 2026-12-13 11:00 · Dos listas. Movimientos: líneas N43 que no son recibos de una remesa desglosada ni la propia remesa, y que están imputadas a una subcuenta propia del cliente o cobran, cobran en parte o devuelven sus facturas. Tipo: Devolución, Cobro parcial, Cobro, A cuenta (entra dinero sin factura) o Cargo. Una subcuenta que el cliente comparte con otro (la 430 de Airbnb o Booking de los huéspedes) no cuenta como suya, para no traer los cobros de todos.
- 2026-12-13 11:00 · Recibos: los de las remesas de ProContaVF que no están en borrador (Pendiente, Cobrado o Devuelto), conciliados si tienen su línea en la remesa explotada; y los anteriores al 12/12 de remesas del banco desglosadas en Líneas N43, con la remesa «Remesa del banco» y siempre conciliados. La devolución sale como conciliada si tiene su línea N43 o como marcada si solo se marcó.
- 2026-12-13 11:00 · Cifras del ejercicio: Cobrado = movimientos del ejercicio salvo devoluciones más recibos cobrados con cargo en el ejercicio; Pendiente de cobro = el mismo de la pestaña Ventas; Sin conciliar = recibos de ProContaVF sin su línea N43; Devoluciones = recibos devueltos en el ejercicio más devoluciones del banco que no son de ninguno de esos recibos.
- 2026-12-13 11:00 · «Desenlazar la línea…» (un movimiento): borra su asiento con un motivo obligatorio, suelta las facturas que cobra y descarta su subcuenta de destino; si el asiento no se puede borrar, no toca nada. No vale para recibos, remesas, devoluciones (tienen «Deshacer explosión»), cobros de reservas de plataformas, ejercicios cerrados ni asientos del ERP compartidos o bloqueados: el error dice qué acción usar. La línea puede volver a tomar la misma 430 por sus palabras clave al reasignar.
- 2026-12-13 11:00 · «Marcar como devuelto…» (un recibo de una remesa de ProContaVF generada, enviada o cargada que no esté devuelto): pide fecha y motivo y usa la misma marca manual que Remesas SEPA.

- 2026-12-13 12:16 · [replaced by 2026-12-23 19:41] Fusionada con el OK de Ronald («Puedes fusionar») sin validación en pantalla: el nodo sigue en borrador hasta que pruebe la pestaña (listas, cifras, «Desenlazar la línea…» y «Marcar como devuelto…»).
- 2026-12-23 19:41 · Validado por el propietario («Validado!»): el nodo deja de estar en borrador.

## Requirements
- 2026-12-12 14:35 · Y una pestaña 'Cobros' que muestre los movimientos N43 enlazados con ese cliente que no sean SEPA y los recibos SEPA (mostrando estos si están conciliados o no) ?
- 2026-12-12 14:36 · draft: Pestaña «Cobros» en la ficha del cliente (empresa activa) con los movimientos N43 enlazados con el cliente que no son de remesa (asignados a su 430 o que cobran o devuelven sus facturas) y sus recibos SEPA, indicando en cada recibo si está conciliado con su línea N43 o no; solo lectura, sin cambios en la base de datos.
- 2026-12-13 10:24 · El primer paso es diseñar una maqueta de cómo quedaría la pestaña de cobros
- 2026-12-13 10:50 · 2. Dos listas
- 2026-12-13 10:50 · 5. Opción de marcar un recibo como devuelto. Opción de desenlazar una línea N43 (eliminar la subcuenta de destino y des-exportarla).
- 2026-12-13 11:00 · Ok, adelante
- 2026-12-13 12:16 · Puedes fusionar.
- 2026-12-23 19:41 · Validado!
