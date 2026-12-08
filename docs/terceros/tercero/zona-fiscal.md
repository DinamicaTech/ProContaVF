---
title: Zona fiscal del proveedor
status: draft
depends_on: [terceros/tercero, terceros/roles, compras/factura-compra/tipo-de-operacion]
---
## Summary
Campo nuevo del tercero con cuatro valores (Península y Baleares; Canarias, Ceuta y Melilla; Unión Europea; Fuera de la UE) que decide qué tipos de factura de compra se ofrecen (compras/factura-compra/tipo-de-operacion). Hoy el país del tercero no sirve: 291 de 370 proveedores no lo tienen y el resto lleva códigos mezclados (2026-12-07). Entrega 1 de los tipos de factura de compra; sin programar.
**Aceptación:** el alta de un proveedor no se guarda sin zona fiscal y la propone sola por el NIF (y por el código postal en Canarias, Ceuta y Melilla); la ficha de compras la enseña y deja cambiarla; tras la migración, cada proveedor existente tiene la zona que dan su NIF, su VIES y su código postal, y los que no se pueden deducir quedan listados para elegirla a mano.

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde el hilo de tipos de factura de compra, entrega 1 del reparto aprobado por el propietario (2026-12-08 16:37).
- 2026-12-08 16:40 · Diseño (maqueta https://claude.ai/artifact/Vt3Upy1STgNDGALTv4qu4i, «Alta de proveedor»): obligatoria en el alta de proveedor, propuesta por el NIF (español → Península y Baleares, salvo código postal 35, 38, 51 o 52 → Canarias, Ceuta y Melilla; NIF-IVA de un país de la UE → Unión Europea; otro → Fuera de la UE) y editable en la ficha del tercero y en la de la factura de compra (cambia la del tercero). La migración la deduce para los terceros existentes con el mismo criterio.

## Requirements
- 2026-12-07 11:15 · Supongo que un sitio es en la pantalla de alta de proveedor y que sea un dato obligatorio (que puede venir pre-rellenado si por el CIF sabemos el país).
- 2026-12-07 11:15 · Creo que no aporta nada tener una lista de todos los países, solo necesitaríamos: Nacional peninsular, Nacional Canarias/Ceuta/Melilla, UE, no UE
- 2026-12-08 16:40 · draft: Añadir al tercero la zona fiscal (Península y Baleares, Canarias/Ceuta/Melilla, UE, fuera de la UE), obligatoria en el alta de proveedor y propuesta por el NIF y el código postal, editable en la ficha del tercero y en la de compras, con una migración que la deduce para los terceros existentes.
