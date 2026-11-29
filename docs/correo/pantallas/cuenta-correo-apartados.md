---
title: Cuenta de correo por apartados
depends_on: [correo/envio, correo/recepcion, plataforma/mantenimiento]
threads:
  - 2026-11-29 14:20 · Rediseñar el motor de Parámetros y tablas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GW6rZZCLSEJG8uehZK32qcn
  - 2026-11-29 16:08 · Rediseñar fichas de correo, integraciones y configuración | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9TDEpMPM9KUPJhRh8dZ8cE
---
## Summary
La ficha «Cuenta de correo» de Parámetros y tablas (Correo › Cuenta de correo) va en tres apartados uno debajo de otro, cada uno con su título y una línea que dice para qué sirve: Cuenta (dirección, remitente, usuario y contraseña), Envío (SMTP) y Recepción (POP3), según la maqueta de Parámetros y tablas (`sources/maquetas/ParametrosYTablas/`). «Probar envío» está en la cabecera del apartado Envío y «Probar recepción» en la de Recepción; las dos siguen también en «Acciones ▾» y funcionan como antes. Construido sobre el motor de plataforma/mantenimiento (apartados con botones, 2026-11-29 16:52).
**Aceptación:** la ficha muestra los tres apartados con el formulario alineado; cada botón «Probar…» está junto a su apartado y sigue funcionando como hoy.

## Decisions
- 2026-11-29 14:20 · Creado como borrador desde el hilo «Rediseñar el motor de Parámetros y tablas», con el OK del propietario (respuesta 2 de las 14:20): queda fuera del rediseño del motor porque es diseño de una pantalla concreta.
- 2026-11-29 16:52 · Hecho (`ProveedorCuentaCorreo` en src/ProConta.Correo/Mantenimiento.cs): `SoloApartados` y los grupos Cuenta, Envío (SMTP) con el botón «Probar envío» y Recepción (POP3) con «Probar recepción» (`GrupoCampos.Acciones`), cada uno con su descripción. Los campos, la contraseña cifrada y las dos pruebas no cambian. Sin cambio de esquema. Lo comprueba `FichasConfiguracionTests` (Facturacion.Tests).
- 2026-11-29 17:43 · Validado por el propietario: «Quítalas de borrador. Si veo que hay algo que no cuadre, ya te aviso.», tras ver las capturas de la PR #211.

## Requirements
- 2026-11-29 14:20 · Ok, mientras crees los borradores.
- 2026-11-29 14:20 · draft: Repartir la ficha «Cuenta de correo» de Parámetros y tablas en tres apartados (Cuenta, Envío y Recepción), con «Probar envío» y «Probar recepción» junto a su apartado, como dibuja la maqueta de Parámetros y tablas.
- 2026-11-29 16:08 · Abre un hilo para terminar las fichas de Parámetros y tablas según la maqueta: Cuenta de correo en apartados, estado de la conexión en AWS y EODHD, y Configuración general por temas
- 2026-11-29 17:43 · Quítalas de borrador. Si veo que hay algo que no cuadre, ya te aviso.
