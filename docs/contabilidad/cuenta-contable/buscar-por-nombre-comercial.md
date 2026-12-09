---
title: Buscar subcuentas por nombre comercial
depends_on: [contabilidad/cuenta-contable, terceros/tercero, terceros/roles]
threads:
  - 2026-12-06 10:05 · Mejorar la usabilidad de facturas de compra | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHsjpJmvxktctD3g3xf6cp5
  - 2026-12-07 11:45 · Buscar subcuentas por nombre comercial | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GRfN3LBeVEcJHUqsGw2CXjV
---
## Summary
El nombre comercial del tercero va en la descripción de las subcuentas de sus roles (cliente 430, proveedor 400, acreedor 410 y empleado 465), no en el nombre: el buscador de subcuentas ya busca en la descripción, y la descripción no sale en apuntes ni libros. `DescripcionSubcuentas` (src/ProConta.Terceros/Roles) la pone al asignar la subcuenta a un rol, desde cualquier pantalla, si está vacía, y la sigue cuando cambia el nombre comercial en la ficha, salvo que se haya escrito a mano. La migración del esquema 109 rellena las descripciones vacías de las subcuentas que ya existían.
**Aceptación:** escribir el nombre comercial de un tercero en el buscador de subcuentas encuentra su subcuenta.

## Decisions
- 2026-12-06 10:30 · Creado como borrador desde el hilo «Mejorar la usabilidad de facturas de compra», con el OK del propietario (punto 14: «Igualmente, lo acabamos de debatir en un borrador aparte»).
- 2026-12-07 11:18 · Opción elegida por el propietario: el nombre comercial en la descripción de la subcuenta, no en el nombre ni enlazando el buscador con la ficha del tercero. En el recuento de una copia de producción del 5/12, 209 de las 225 subcuentas de proveedor o acreedor de 2026 con nombre comercial ya lo llevaban en la descripción (venía del ERP) y 14 la tenían vacía; las subcuentas nuevas nacían sin descripción.
- 2026-12-07 11:45 · Regla en vigor: vale para las subcuentas de cliente (430), proveedor (400), acreedor (410) y empleado (465), no para la de retención (473) ni las del socio. Al asignar una subcuenta a uno de esos roles (ficha del tercero, alta de proveedor desde Compras, facturación…), si el tercero tiene nombre comercial y la subcuenta tiene la descripción vacía en algún ejercicio, se pone ahí. Al guardar la ficha con otro nombre comercial, en las subcuentas de sus roles la descripción vacía o igual al anterior pasa al nuevo, y se vacía si se quita; una descripción distinta, escrita a mano, no se toca. Se recorta a 255 caracteres. Esquema 109 (migración 20261207_1200_NOMBRE_COMERCIAL_SUBCUENTAS): rellena con el nombre comercial las descripciones vacías de las subcuentas ya asignadas, sin pisar ninguna escrita.

- 2026-12-09 18:57 · Validado por el propietario.
## Requirements
- 2026-12-06 10:10 · Poder buscar subcuentas por el nombre comercial. Por ejemplo, Poolaria tiene una razón social que no tiene nada que ver, por lo que resulta complicado encontrarla. Lo más sencillo sería incorporar el nombre comercial a la descripción de la subcuenta o que el nombre de la subcuenta contenga: [Razon Social] & ([Nombre comercial])
- 2026-12-06 10:30 · No me convence ligar la búsqueda de subcuentas con la ficha del proveedor. Y la opción de añadir el nombre comercial a la descripción ? Igualmente, lo acabamos de debatir en un borrador aparte
- 2026-12-06 10:30 · draft: Debatir y hacer la búsqueda de subcuentas por nombre comercial del tercero (en el buscador o en la descripción de la subcuenta, «Razón social (Nombre comercial)»).
- 2026-12-07 11:18 · Ok a la descripción de la subcuenta
- 2026-12-07 11:18 · Ok, lo generalizamos a 430 y 465, daño no hace.
- 2026-12-09 18:57 · Probado, está ok
