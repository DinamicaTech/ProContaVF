---
title: Mantenimiento de centros de coste
status: draft
depends_on: []
threads:
  - 2026-11-28 20:02 · Añadir cuentas bancarias como activos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GS8chqJSgF5js1bFXGhQYta
---
## Summary
Borrador: una pantalla para crear, editar y dar de baja los centros de coste de la sociedad, también los raíz. Hoy solo se crean desde el alta de un activo (un hijo con el nombre corto del activo bajo un padre que ya existe) y en la migración; no se puede crear un centro raíz como «5 BANCOS» ni cambiar el nombre, el padre, la actividad de IVA o la marca de imputable de uno existente. El contrato `ICatalogoCentrosCoste` ya da la jerarquía y el alta con su ruta; faltan la modificación y la baja (Hand-over del padre, 2026-10-31).

## Decisions
- 2026-11-29 09:22 · Creado como borrador hijo de contabilidad/centros-coste a petición del propietario, desde el hilo de las cuentas corrientes como activos (no se podía crear el centro raíz «5 BANCOS» para los bancos).

## Requirements
- 2026-11-29 09:22 · Sí, crea un nuevo borrador para poder gestionar centros de coste, no tiene mucho sentido no dejar que se puedan crear ni editar.
- 2026-11-29 09:22 · draft: Crear la pantalla de mantenimiento de centros de coste de la sociedad (árbol con código, nombre, actividad de IVA, imputable y activo): dar de alta centros raíz e hijos, editar nombre, código, padre, actividad de IVA y marcas, y dar de baja (desactivar) los que no se usen, sin romper la ruta jerárquica ni los apuntes, activos, conceptos y facturas que ya los llevan; botón «Nuevo centro…» en la cabecera y menú contextual solo sobre lo marcado, según las reglas de UI. Hecho cuando en una copia de pruebas se pueda crear el centro raíz «5 BANCOS», mover bajo él el centro de una cuenta corriente y ver el cambio en el listado de activos y en el Mayor.
