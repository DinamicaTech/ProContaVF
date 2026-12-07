---
title: Guardar y aplicar una palabra clave
status: draft
depends_on: [norma43/asignacion-cuentas, norma43/pantallas]
threads:
  - 2026-12-06 10:05 · Mejorar la usabilidad de facturas de compra | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHsjpJmvxktctD3g3xf6cp5
---
## Summary
Pendiente: al crear una palabra clave bancaria, un botón «Guardar y aplicar» que la guarda e intenta aplicarla a todas las líneas N43 que aún no tienen palabra clave ni subcuenta.
**Aceptación:** con líneas N43 sin palabra clave ni subcuenta que contienen el texto de la nueva palabra clave, «Guardar y aplicar» la guarda, les asigna su cuenta y dice cuántas líneas ha cambiado; las líneas que ya tenían palabra clave o subcuenta no cambian.

## Decisions
- 2026-12-06 10:30 · Creado como borrador desde el hilo «Mejorar la usabilidad de facturas de compra», con el OK del propietario (punto 13: «Ok, borrador aparte»).

## Requirements
- 2026-12-06 10:10 · Cuando se crea una palabra clave, un botón 'Guardar y aplicar' que intentará aplicar palabra clave a todas las líneas N43 sin palabra clave ni subcuenta contable
- 2026-12-06 10:30 · draft: Botón «Guardar y aplicar» al crear una palabra clave bancaria, que la aplica a todas las líneas N43 sin palabra clave ni subcuenta contable.
