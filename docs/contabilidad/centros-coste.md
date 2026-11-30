---
title: Centros de coste
depends_on: [contabilidad/cuenta-contable]
threads:
  - 2026-10-28 12:30 · Carga de requisitos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GRNMH95h9tnQp4dmEPHmw1w
  - 2026-10-31 19:05 · Desarrollos base | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GPQZwFm28U4vq3sQdopN45C
---
## Summary
Centros de coste jerárquicos por sociedad y revisiones de cuenta a fecha de corte; saldos como cachés reconstruibles (la reconstrucción de saldos de cuentas está en contabilidad/cuenta-contable). Contrato `ICatalogoCentrosCoste` (src/ProConta.Contabilidad/CentrosCoste): listar la jerarquía, comprobar que un centro admite apuntes y dar de alta con su ruta jerárquica.
**Aceptación:** la caché reconstruida coincide con los apuntes.

## Decisions
- 2026-10-28 13:30 · Creado en la carga inicial de requisitos.
- 2026-10-31 19:05 · [replaced by 2026-11-30 11:25] El contexto de los centros de coste es la sociedad (CentrosCoste.IdSociedad), no el ejercicio. La ruta jerárquica es «CÓDIGO/CÓDIGO…» (única por sociedad, índice existente), con nivel, orden entre hermanos, ruta de orden y raíz calculados al dar de alta. Un centro admite apuntes si es de la sociedad, está activo y es imputable.
- 2026-10-31 19:05 · F_CDP y F_DEP (vinculadas) son los centros de coste y departamentos del ERP; siguen vinculadas y su traspaso a CentrosCoste queda para la migración del ERP.
- 2026-11-01 09:31 · Validado por el propietario (desarrollos base).
- 2026-11-08 10:08 · Derived from contabilidad/procesos: cada centro de coste puede tener una actividad a efectos de IVA (CentrosCoste.IdActividad, versión 31); los centros sin actividad propia usan la del nodo más cercano por encima que la tenga.
- 2026-11-08 11:45 · Derived from facturacion/factura-venta/contabilizacion: `LectorActividadesIva` da la actividad que aplica a cada centro de la sociedad, con su herencia, y la comparten compras y ventas.
- 2026-11-15 21:10 · Recibe de contabilidad (revisión de las incidencias con la gestoría) el aviso de salud S7: el reparto por actividad del cálculo del IS necesita centro en todos los gastos e ingresos, no solo en las líneas de IVA.
- 2026-11-30 11:25 · Derived from contabilidad/centros-coste/mantenimiento: el contrato se amplía con `IMantenimientoCentrosCoste : ICatalogoCentrosCoste` (MantenimientoCentrosCosteAccess): leer los centros con su actividad propia y dónde se usan, crear, modificar (código, nombre, actividad de IVA, imputable), mover con recodificación opcional por el prefijo del nuevo padre, dar de baja con los hijos (bloqueada si un activo en uso lleva alguno; sustituye el centro por defecto de subcuentas, conceptos y proveedores), reactivar con los padres y eliminar solo sin hijos ni ningún uso. Las reglas puras del árbol están en `ArbolCentrosCoste` (orden natural de códigos, siguiente código libre, plan de movimiento). El código es único en la sociedad (esquema 92) y los hermanos se ordenan solos por código: el alta y cada cambio recalculan ruta, nivel, orden, ruta de orden y raíz de toda la sociedad. Sigue igual el resto de la regla del 2026-10-31 19:05: el contexto de los centros es la sociedad (CentrosCoste.IdSociedad), la ruta jerárquica «CÓDIGO/CÓDIGO…» también es única en la sociedad y un centro admite apuntes si es de la sociedad, está activo y es imputable.

## Requirements
- 2026-10-28 12:28 · From sources/01_ESPECIFICACION_FUNCIONAL.docx § 15 RF-CUE-03: revisiones, cachés y centros de coste
- 2026-10-28 12:28 · draft: Implementar centros de coste y revisiones de cuenta.
- 2026-10-29 17:45 · From sources/proconta-antiguo/menu-principal/ANALISIS-FUNCIONAL.md § 0, 3.12: «Regenera saldos» recalcula los saldos por periodo (0 apertura, 1-12 meses, 13 regularización, 14 cierre) a partir de los apuntes; es la reconstrucción de la caché de saldos.
- 2026-10-31 17:53 · Derived from architecture: el catálogo de centros de coste que necesita el motor de asientos (comprobar centro imputable) y su alta jerárquica.
- 2026-11-15 21:10 · Derived from contabilidad: aviso de salud S7 «Gastos e ingresos sin centro de coste» (gravedad atención): apuntes contabilizados del ejercicio en cuentas de los grupos 6 y 7 sin centro de coste, sin regularización ni cierre; número e importe, por cuenta; abre el Mayor de esas cuentas.
- 2026-11-30 10:16 · Derived from contabilidad/centros-coste/mantenimiento: modificar (código, nombre, actividad de IVA, imputable), mover a otro padre recalculando ruta, nivel, orden y raíz de toda la rama, dar de baja con sus hijos, reactivar y eliminar centros sin ningún uso, en el contrato `ICatalogoCentrosCoste`.

## Hand-over
- 2026-10-31 19:05 · Hecho: contrato y alta jerárquica, con pruebas (ruta y nivel, repetido, padre de otra sociedad, imputable o no). Pendiente: revisiones de cuenta a fecha de corte (falta su tabla), modificación y baja de centros, saldos por centro.
