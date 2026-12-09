---
title: Zona fiscal del proveedor
status: draft
depends_on: [terceros/tercero, terceros/roles, compras/factura-compra/tipo-de-operacion, datos/esquema, compras/pantallas, pantalla-de-inicio]
threads:
  - 2026-12-09 09:47 · Añadir la zona fiscal del proveedor | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GKkZkHZ3MDh5bBnkAofJQsr
---
## Summary
Campo nuevo del tercero con cuatro valores (Península y Baleares; Canarias, Ceuta y Melilla; Unión Europea; Fuera de la UE) que decide qué tipos de factura de compra se ofrecen (compras/factura-compra/tipo-de-operacion). Hoy el país del tercero no sirve: 291 de 370 proveedores no lo tienen y el resto lleva códigos mezclados (2026-12-07). Entrega 1 de los tipos de factura de compra: programada (esquema 112, `Terceros.ZonaFiscal`; propuesta en `ZonasFiscales.Proponer`, src/ProConta.Nucleo/Identificacion/ZonaFiscal.cs), pendiente de que el propietario la valide.
**Aceptación:** el alta de un proveedor no se guarda sin zona fiscal y la propone sola por el NIF (y por el código postal en Canarias, Ceuta y Melilla); la ficha de compras la enseña y deja cambiarla; tras la migración, cada proveedor existente tiene la zona que dan su NIF, su VIES y su código postal, y los que no se pueden deducir quedan listados para elegirla a mano.

## Decisions
- 2026-12-08 16:40 · Creado como borrador desde el hilo de tipos de factura de compra, entrega 1 del reparto aprobado por el propietario (2026-12-08 16:37).
- 2026-12-08 16:40 · Diseño (maqueta https://claude.ai/artifact/Vt3Upy1STgNDGALTv4qu4i, «Alta de proveedor»): obligatoria en el alta de proveedor, propuesta por el NIF (español → Península y Baleares, salvo código postal 35, 38, 51 o 52 → Canarias, Ceuta y Melilla; NIF-IVA de un país de la UE → Unión Europea; otro → Fuera de la UE) y editable en la ficha del tercero y en la de la factura de compra (cambia la del tercero). La migración la deduce para los terceros existentes con el mismo criterio.
- 2026-12-09 09:47 · Desglose aprobado por el propietario (2026-12-09 09:39, «Ok, adelante») con sus recomendaciones: (A) obligatoria solo al dar de alta un proveedor, desde Compras o al darle el rol en la ficha; un proveedor antiguo sin zona no impide guardar su ficha y sale en el aviso de Inicio; (B) el alta automática al leer el PDF no conoce el código postal: con NIF español pone Península y la ficha de la factura enseña la zona para cambiarla; (C) la zona existe y se propone para cualquier tercero, pero solo es obligatoria para los proveedores.
- 2026-12-09 09:47 · Propuesta (`ZonasFiscales.Proponer`, Nucleo): NIF español válido (con o sin ES) → Península y Baleares, o Canarias, Ceuta y Melilla si el código postal del domicilio principal (en España o sin país) empieza por 35, 38, 51 o 52; prefijo de un Estado de la UE (EL o GR para Grecia, XI) → Unión Europea; prefijo de un país de fuera conocido (GB, CH, US…) o cualquier prefijo con identificación «VAT» → fuera de la UE; VIES válido → UE; sin NIF que lo diga, el país del domicilio (código numérico ISO o de dos letras; España, por el código postal). Si nada lo dice, sin zona.
- 2026-12-09 09:47 · Guardado: `Terceros.ZonaFiscal` (TEXT(10): PENINSULA, CANARIAS, UE, FUERA_UE; esquema 112). Guardar un tercero sin zona pone la propuesta; una zona guardada no se recalcula al cambiar el NIF o el domicilio. Cambiarla deja su línea «ZonaFiscal» en el historial con los textos. Al fusionar fichas, la buena conserva la suya y, si no tiene, toma la de la repetida.
- 2026-12-09 09:47 · Ficha del tercero, pestaña Identidad: desplegable «Zona fiscal» tras el NIF, con «(propuesta)» y el motivo en la ayuda mientras no se elija a mano; se vuelve a proponer al cambiar el NIF, el tipo de identificación o el país o el código postal del domicilio principal. Con el rol Proveedor recién dado y sin zona, no deja guardar («Elige la zona fiscal del proveedor…»).
- 2026-12-09 09:47 · Compras (compras/pantallas): el diálogo «Dar de alta el proveedor» pide el código postal y la zona fiscal (obligatoria, propuesta por el NIF y el código postal mientras no se elija); `ServicioAltaProveedorCompra.AltaAsync` la guarda (en un tercero que ya existía, la elegida sustituye a la suya) y falla con «AltaProveedor.SinZonaFiscal» si no la hay. La ficha de la factura enseña la zona bajo el proveedor en un desplegable que la cambia en su tercero al momento (`ZonaFiscalAsync`), con «Sin zona: elígela» si no tiene.
- 2026-12-09 09:47 · Inicio (pantalla-de-inicio): aviso de salud «N proveedores sin zona fiscal» (`RevisionProveedoresSinZona`) con los proveedores activos de la empresa sin zona (hasta 10 nombres con su NIF) y el botón que abre Datos maestros › Terceros; no abre cada ficha.

## Requirements
- 2026-12-07 11:15 · Supongo que un sitio es en la pantalla de alta de proveedor y que sea un dato obligatorio (que puede venir pre-rellenado si por el CIF sabemos el país).
- 2026-12-07 11:15 · Creo que no aporta nada tener una lista de todos los países, solo necesitaríamos: Nacional peninsular, Nacional Canarias/Ceuta/Melilla, UE, no UE
- 2026-12-08 16:40 · draft: Añadir al tercero la zona fiscal (Península y Baleares, Canarias/Ceuta/Melilla, UE, fuera de la UE), obligatoria en el alta de proveedor y propuesta por el NIF y el código postal, editable en la ficha del tercero y en la de compras, con una migración que la deduce para los terceros existentes.
- 2026-12-08 16:50 · Arranca la zona fiscal
- 2026-12-09 09:39 · Ok, adelante

