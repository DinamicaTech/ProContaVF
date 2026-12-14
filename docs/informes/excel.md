---
title: Informes en tablas dinámicas Excel
depends_on: [informes/reporting, contabilidad/asientos, contabilidad/balances]
threads:
  - 2026-10-28 12:30 · Carga de requisitos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GRNMH95h9tnQp4dmEPHmw1w
  - 2026-10-31 16:58 · Cerrar preguntas pendientes del proyecto | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G7UyrP5eDJV4Ds6CCBozdbu
  - 2026-11-11 15:00 · Generar balances en Excel | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GRuPaDaEwyqkxbhZeBADiWX
  - 2026-11-12 15:19 · Diseñar el módulo de informes | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GP8fCDxMMPiRJ86PrDVije2
---
## Summary
Informes que el usuario analiza en tablas dinámicas de Excel a partir de los datos contables y de facturación.
Hechos el balance de situación y la cuenta de pérdidas y ganancias (`src/ProConta.Informes/Excel/ExportadorBalanceExcel.cs`, con ClosedXML y sin automatizar Excel): hoja del informe con la tabla dinámica, hoja de datos con un apunte por fila y hoja SinClasificar. Los libros registro de IVA (Excel y PDF) los lleva su hijo informes/excel/libros-registro-iva. Pendientes: pasar el exportador de los balances a un generador genérico sobre el contrato común de informes/reporting (Excel de datos y Excel con tabla dinámica) y, con él, diario y mayor y ventas y compras por tercero y mes, en ese orden.
**Aceptación:** el xlsx abre en Excel con la tabla dinámica lista y cuadra con contabilidad.

## Decisions
- 2026-10-28 13:30 · Creado en la carga inicial de requisitos.
- 2026-10-31 16:54 · Primeros informes Excel: diario/mayor y ventas/compras por tercero y mes.
- 2026-11-11 15:00 · Libro de los balances con el formato de BalancePyG2026_Nuevo.xlsx y BalanceSituacion2026_Nuevo.xlsx (contabilidad/balances 2026-10-31 16:54): hoja «PyG» o «Situacion» con la tabla dinámica (filas: Bloque, solo en situación, › Apartado › Titulo › Cuenta › SubCuenta con subtotales arriba; columnas: Mes; filtros: CentroDeCoste y NombreDepartamento; valor: Suma de Importe), hoja «DatosPyG» o «DatosSituacion» con la tabla TablaDatosBalance (las 19 columnas del libro anterior más Bloque) y hoja «SinClasificar» si hay cuentas sin regla. Se genera con ClosedXML 0.105 (MIT, ya en el proyecto por la exportación de tablas), sin Excel COM; la tabla dinámica se recalcula al abrir. Se guarda en Documentos\ProContaVF\Informes como Balance<Situacion|PyG>_<ejercicio>_<fecha-hora>.xlsx y se abre con Excel.
- 2026-11-12 15:19 · Las salidas Excel de las extracciones (informes 2026-11-12 15:19) son dos y genéricas: Excel de datos (tabla con tipos, filtros y totales) y Excel con tabla dinámica, a partir de las filas del proveedor y de la definición del informe; `ExportadorBalanceExcel` pasa a ser ese generador genérico, sin cambiar los libros de los balances. Orden: diario y mayor, sumas y saldos, ventas y compras por tercero y mes y libros registro de IVA.
- 2026-11-15 19:00 · Cumplida la línea «Derived from informes/informe-gestoria» del 2026-11-15 18:10: `ExportadorInformeGestoriaExcel` genera un libro de doce hojas con formato de informe. Las hojas de cálculo llevan fórmulas vivas sobre las tablas de datos mediante un nombre definido por columna (IVA_Base, IVA_Trim…), porque ClosedXML no admite referencias estructuradas en fórmulas; ClosedXML tampoco crea gráficos, así que la portada usa barras de datos. Los estados van con formato condicional.
- 2026-11-15 19:34 · Cumplida la línea «Derived from informes/informe-gestoria» del 2026-11-15 19:24: el libro del informe para la gestoría pasa a catorce hojas con TDPyG y TDSituación, cada una con su tabla dinámica de ClosedXML sobre la hoja de datos correspondiente (un apunte por fila), con la misma disposición que el libro anterior salvo el nivel de subtítulo.
- 2026-11-18 20:20 · El balance de sumas y saldos tiene su propio Excel (tabla con filtros y totales, `InformeSumasYSaldos.Excel`; ver contabilidad/balances/sumas-y-saldos 2026-11-18 20:20), así que sale de los pendientes de este nodo.
- 2026-11-23 15:27 · Los libros registro de IVA tienen su propio Excel y PDF (`InformeLibrosIva`, una hoja por libro con tabla y totales y una hoja Resumen; ver informes/excel/libros-registro-iva 2026-11-23 15:27), así que salen de los pendientes de este nodo.
- 2026-12-14 10:50 · Impuesto turístico (de facturacion/reservas/impuesto-turistico): `ExportadorImpuestoTuristicoExcel` (ClosedXML) con la hoja «Reservas» (una tabla con total, sin el nombre del huésped) y la hoja «Cifras 950» (por piso y tarifa, con el total a ingresar).

## Requirements
- 2026-10-28 12:28 · From docs/README.md (descripción del propietario): informes en tablas dinámicas Excel
- 2026-10-28 13:14 · Q6) a)
- 2026-10-28 12:28 · draft: Implementar los informes en tablas dinámicas Excel.
- 2026-10-28 12:28 · [answered 2026-10-31 16:54] question: ¿qué informes primero? (a) diario/mayor y ventas/compras por tercero y mes ✅ (b) los describes tú
- 2026-10-31 16:54 · 20. a
- 2026-10-31 16:54 · answer: qué informes primero → (a) diario/mayor y ventas/compras por tercero y mes
- 2026-10-29 17:45 · From sources/proconta-antiguo/menu-principal/ANALISIS-FUNCIONAL.md § 4: listados de Mayor y Diario a Excel del menú antiguo.
- 2026-11-11 15:00 · Derived from contabilidad/balances: libros Excel con tabla dinámica del balance de situación y de la cuenta de pérdidas y ganancias, con el formato de los libros del ProConta anterior.
- 2026-11-12 15:19 · Derived from informes: salidas Excel de datos y Excel con tabla dinámica genéricas sobre el contrato común de las extracciones; primero diario y mayor.
- 2026-11-15 18:10 · Derived from informes/informe-gestoria: libro de varias hojas con formato de informe (portada con cifras clave y gráficos, hojas con fórmulas sobre tablas de datos, formato condicional de estados), además de los libros de tabla dinámica.
- 2026-11-15 19:24 · Derived from informes/informe-gestoria: el libro del informe para la gestoría lleva además las hojas TDPyG y TDSituación con la tabla dinámica de los balances ya configurada, como en el libro anterior.
- 2026-12-14 10:50 · Derived from facturacion/reservas/impuesto-turistico: exportación a Excel del semestre con las reservas y las cifras del modelo 950.
