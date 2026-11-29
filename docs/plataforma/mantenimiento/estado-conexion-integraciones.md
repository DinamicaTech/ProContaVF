---
title: Estado de la conexión en Integraciones
depends_on: [plataforma/mantenimiento, plataforma/mantenimiento/conexion-aws, activos/activos-financieros, facturacion/reservas]
threads:
  - 2026-11-29 14:20 · Rediseñar el motor de Parámetros y tablas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GW6rZZCLSEJG8uehZK32qcn
  - 2026-11-29 16:08 · Rediseñar fichas de correo, integraciones y configuración | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9TDEpMPM9KUPJhRh8dZ8cE
---
## Summary
Las entradas de Integraciones «AWS», «Cotizaciones · EODHD» y «Avaibook» siguen el patrón de la ficha de Avaibook de la maqueta de Parámetros y tablas (`sources/maquetas/ParametrosYTablas/`). Arriba va una banda con el estado de la conexión: un punto de color, el estado, una línea de detalle que se puede copiar y el botón «Probar la conexión». Debajo va el formulario alineado con las claves. Los estados son: gris si no hay datos o la conexión está desactivada, ámbar si hay datos guardados sin probar, verde si la última prueba fue bien y rojo si falló o si lo guardado no se puede leer. La última prueba se recuerda solo mientras el programa está abierto y se olvida al guardar otros datos.
**Aceptación:** en AWS y en EODHD (y en Avaibook) se ve arriba el estado de la conexión y «Probar la conexión» lo actualiza; las claves guardadas siguen funcionando sin volver a escribirlas.

## Decisions
- 2026-11-29 14:20 · Creado como borrador desde el hilo «Rediseñar el motor de Parámetros y tablas», con el OK del propietario (respuesta 2 de las 14:20): Avaibook se hace en el rediseño del motor porque la maqueta lo dibuja entero; AWS y EODHD quedan aquí.
- 2026-11-29 16:52 · La última prueba no se guarda en la BD: se recuerda mientras el programa está abierto (respuesta 1a del propietario). Al abrir el programa, la banda dice qué hay guardado y «Sin probar desde que se abrió el programa». Sin cambio de esquema.
- 2026-11-29 16:52 · La banda también va en Avaibook, que en el programa no la tenía (respuesta 2a del propietario). Su detalle incluye la última importación.
- 2026-11-29 16:52 · Hecho. El motor tiene el contrato `IConEstadoConexion` (src/ProConta.Mantenimiento/Contrato.cs): el proveedor da su acción de prueba y su `EstadoGuardado` según lo guardado. `ServicioMantenimiento.EstadoConexion` le pinta encima la última prueba de esa sociedad: «Conectado» o «La conexión falla», con la hora y el mensaje de la prueba. Esa prueba se olvida al guardar el registro o al ejecutar una acción que modifica, como «Quitar las claves». La vista dibuja la banda arriba de la ficha (`VistaMantenimiento.RefrescarBanda`). Si la prueba va bien, sale un aviso que se va solo; si falla, sale la ventana con qué hacer.
- 2026-11-29 16:52 · Estados de cada integración:
  - AWS sin claves sale ámbar («Sin claves guardadas»), porque se puede probar con el perfil de AWS del equipo. Con claves, enseña la región y la clave de acceso abreviada (AKIA…1234). Si la clave secreta no se puede leer, sale rojo.
  - EODHD sin clave sale gris (solo se usa Yahoo Finance). Con clave y «Consultar EODHD» sin marcar sale ámbar («Clave guardada, consulta desactivada»). Su acción «Probar la clave» pasa a llamarse «Probar la conexión».
  - Avaibook desactivado o sin token sale gris; con token sale ámbar, con la última importación.
- 2026-11-29 16:52 · Lo comprueba `FichasConfiguracionTests` (Facturacion.Tests).
- 2026-11-29 17:43 · Validado por el propietario: «Quítalas de borrador. Si veo que hay algo que no cuadre, ya te aviso.», tras ver las capturas de la PR #211.

## Requirements
- 2026-11-29 14:20 · Ok, mientras crees los borradores.
- 2026-11-29 14:20 · draft: Mostrar en Integraciones › AWS y en Integraciones › Cotizaciones · EODHD el estado de la conexión arriba con «Probar la conexión», como la ficha de Avaibook de la maqueta de Parámetros y tablas.
- 2026-11-29 16:08 · Abre un hilo para terminar las fichas de Parámetros y tablas según la maqueta: Cuenta de correo en apartados, estado de la conexión en AWS y EODHD, y Configuración general por temas
- 2026-11-29 16:52 · 1. a
- 2026-11-29 16:52 · 2. a
- 2026-11-29 16:52 · answer: ¿se guarda el resultado de la última prueba? → (a) solo mientras el programa está abierto, sin cambiar la BD
- 2026-11-29 16:52 · answer: ¿la banda también en Avaibook? → (a) sí, es la misma pieza
- 2026-11-29 17:43 · Quítalas de borrador. Si veo que hay algo que no cuadre, ya te aviso.
