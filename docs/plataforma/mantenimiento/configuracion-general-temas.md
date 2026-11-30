---
title: Configuración general por temas
depends_on: [plataforma/mantenimiento, facturacion/verifactu]
threads:
  - 2026-11-29 16:08 · Rediseñar fichas de correo, integraciones y configuración | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9TDEpMPM9KUPJhRh8dZ8cE
---
## Summary
La ficha «Configuración general» de Parámetros y tablas (General › Configuración general) va por temas, según la maqueta de Parámetros y tablas (`sources/maquetas/ParametrosYTablas/`):
- Contabilidad: el umbral para reiniciar el cuadre del Mayor.
- Correo: el correo para incidencias y «Desviar todo el correo a».
- Acceso: ocultar la lista de operadores al entrar.
- Servicios externos: las direcciones del IPC, del IRAV y de los datos fiscales del IS. Vacías, se usa la oficial.
- VeriFactu: activarlo y la carpeta de datos.

Al final va «Identificación del sistema informático», plegada, con una línea de resumen (nombre, versión, instalación y NIF del productor). Se abre con un clic. «Modificado el / por» ya no está en la ficha: va en el pie («Sin cambios · Modificado el 27/11/2026 por Ronald»).
**Aceptación:** la ficha muestra los cinco temas en ese orden, con el formulario alineado, y la identificación del sistema plegada con su resumen; el pie dice cuándo y quién la cambió; guardar sigue funcionando igual y no se pierde ningún valor.

## Decisions
- 2026-11-29 16:52 · Creado a petición del propietario desde el hilo «Rediseñar fichas de correo, integraciones y configuración» (16:08), con el reparto que confirmó a las 16:52.
- 2026-11-29 16:52 · «Modificado el / por» va al pie, como en la maqueta (respuesta 3a del propietario). Los dos campos siguen leyéndose y guardándose, pero no se ven en la ficha (`CampoMantenimiento.Oculto`).
- 2026-11-29 16:52 · Hecho (`ProveedorConfiguracionGeneral`, src/ProConta.Mantenimiento/ServicioMantenimiento.cs). Grupos «con», «cor», «acc», «ext», «vf» y «sis»:
  - «ext» y «vf» llevan la explicación de la maqueta.
  - «sis» va plegado, con su resumen.
  - La ficha usa `SoloApartados`, es decir, apartados en vez de pestañas aunque haya seis grupos.
  - Etiquetas según la maqueta: «Servicio del IPC (INE)», «Servicio del IRAV (INE)», «Datos fiscales del IS (AEAT)» y «Carpeta de datos».
  - Notas: «Solo para una base de datos de pruebas» en el desvío, «Aún no disponible en esta versión» en VeriFactu y la del botón del Impuesto sobre Sociedades.

  Los dos «Tipo de uso posible» siguen siendo desplegables S/N porque así se guardan. Sin cambio de esquema. Lo comprueba `FichasConfiguracionTests` (Facturacion.Tests).
- 2026-11-29 17:43 · Validado por el propietario: «Quítalas de borrador. Si veo que hay algo que no cuadre, ya te aviso.», tras ver las capturas de la PR #211.
- 2026-11-30 09:50 · El tema Acceso lleva también la política de contraseñas (seguridad/permisos/politica-contrasenas): «Contraseña obligatoria», «Longitud mínima de la contraseña» (0 a 64) y «Tipos de carácter exigidos» (0 a 4), detrás de «Ocultar la lista de operadores al entrar». La ficha no deja exigir más tipos que la longitud mínima, y vacíos se guardan como 0.

## Requirements
- 2026-11-29 16:08 · Abre un hilo para terminar las fichas de Parámetros y tablas según la maqueta: Cuenta de correo en apartados, estado de la conexión en AWS y EODHD, y Configuración general por temas
- 2026-11-29 16:52 · 3. a
- 2026-11-29 16:52 · answer: «Modificado el / por» de Configuración general → (a) al pie, como en la maqueta
- 2026-11-29 17:43 · Quítalas de borrador. Si veo que hay algo que no cuadre, ya te aviso.
- 2026-11-30 09:50 · Derived from seguridad/permisos/politica-contrasenas: los tres parámetros de la política de contraseñas en el tema Acceso.
