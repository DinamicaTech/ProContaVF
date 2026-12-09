---
title: Ficha de contratos
status: draft
depends_on: [facturacion/contratos, facturacion/programadas, activos]
---
## Summary
Pantalla de contratos de alquiler con su fecha de firma, inmueble y factura programada enlazada; la fecha de revisión IPC/IRAV de la programada sale de la firma más un año. Entrega 1 programada el 2026-12-09, pendiente de validar: Ventas › Contratos (listado con «Nuevo contrato» en la cabecera y en el menú contextual Abrir, Generar el documento en PDF, Ver su factura programada y Eliminar; selección estándar) y ficha en pestaña con Datos, Cláusulas y Faltan a la izquierda y el documento en vivo a la derecha (generacion). Tabla nueva `ContratosAlquiler` (no la `Contratos` heredada del ERP, que no se toca) con sus hijas `ContratosAlquilerPersonas`, `ContratosAlquilerClausulas` y `ContratosAlquilerPropias` (esquema 114). Código en `src/ProConta.Facturacion/Contratos` y `src/ProConta.Facturacion.UI` (FichaContratoVM, ListadoContratosVM).

## Decisions
- 2026-12-04 19:12 · Creado como borrador desde facturacion/contratos (hilo «Revisar IPC/IRAV de contratos y programadas»): la revisión IPC/IRAV se hizo antes en la programada para no depender de los contratos.

- 2026-12-09 20:05 · Entrega 1 (hilo «Contratos: entrega 1», aprobado por el propietario el 2026-12-09 19:17): al guardar por primera vez con «Crear la factura programada al guardar» marcado se crea su programada mensual, día 1, desde el inicio, con la renta (IVA y retención si el tipo los lleva, exenta E1 si no), la forma de pago, el índice y la primera revisión (día 1 del mes de inicio del año siguiente), y se enlaza con `ContratosAlquiler.IdFacturaProgramada`; nunca se crea otra. Si el arrendatario no tiene rol de cliente o falta algo para activarla, queda pausada y se explica qué completar. `FacturasProgramadas.IdContrato` (FK a la tabla heredada) se deja vacío. Un arrendatario empresa elige quién firma por ella (primero sus administradores y representantes de RelacionesContactos). Permiso: FacturasEditar. Lo que falta se completa donde vive el dato (ficha del activo, del tercero, Empresas o Cuenta de correo) y «Volver a leer los datos» lo recoge.
- 2026-12-09 20:10 · Arrendatario empresa con representante (propietario 2026-12-09 20:10, dentro de la entrega 1): cada arrendatario es un tercero, persona o empresa; una empresa lleva su representante, que es otro tercero persona física elegido en la ficha del contrato (no texto libre). En «Reunidos» la empresa sale «representada por» esa persona con su DNI, y firma esa persona («Nombre, por Empresa»). Sin representante, sale en «Faltan». Se puede partir de la persona: al añadir como arrendataria a una persona física, «Actúa en representación de» elige la empresa, que pasa a ser la arrendataria con esa persona como representante. Prueba: ContratosTests.Empresa_arrendataria_firma_su_representante.

## Requirements
- 2026-12-04 17:56 · Cada contrato tiene su propia fecha de revisión (es un año desde la firma del contrato)
- 2026-12-04 19:12 · draft: Pantalla de contratos con fecha de firma, inmueble y programada enlazada; la fecha de revisión de la programada sale de la firma más un año.
- 2026-12-08 16:34 · Derived from facturacion/contratos: la ficha guarda lo que necesita la generación de contratos: tipo de contrato, uno o varios arrendatarios con quién firma por cada uno, fechas de firma, inicio y vencimiento, renta, fianza y garantía adicional, forma de pago, gastos a cargo de cada parte, índice de revisión, actividad del local y las cláusulas marcadas y propias; y pide a activos (superficie útil y construida, cédula de habitabilidad, certificado energético) y a la sociedad (quién firma por ella) los datos que hoy faltan.
- 2026-12-08 16:34 · 8. Los incorporaré manualmente
- 2026-12-09 18:56 · Derived from facturacion/contratos: la ficha guarda los avalistas del contrato (ninguno, uno o varios terceros).
- 2026-12-09 20:10 · «un arrendatario puede ser un tercero (una persona física) que represente a una persona jurídica (lo habitual en alquiler de locales, por ejemplo)»
