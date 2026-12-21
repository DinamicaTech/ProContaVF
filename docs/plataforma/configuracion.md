---
title: Configuración global
depends_on: [datos/esquema]
threads:
  - 2026-10-28 12:30 · Carga de requisitos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GRNMH95h9tnQp4dmEPHmw1w
  - 2026-10-31 18:40 · Desarrollos base | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GPQZwFm28U4vq3sQdopN45C
---
## Summary
Resolutor único de la ubicación de datos y de la ruta exacta de la BD (CFG-GLOBAL) en `src/ProConta.Plataforma.Configuracion`: precedencia argumento `--bd`, variable `PROCONTA_BD` y configuración local en el perfil del usuario de Windows (`%LocalAppData%\ProContaVF\configuracion.json`), fuera de Access; `ComprobadorArranque` comprueba la versión y la compatibilidad del esquema al arrancar sin crear ninguna BD y, si solo faltan migraciones, ofrece «Actualizar ahora» con copia previa; `SelectorEntorno` decide si se elige el entorno (producción o la copia de pruebas) antes del acceso.
**Aceptación:** la de spec § 4: selección cancelada no altera nada, ruta inválida informa ubicación y acción, el arranque no crea ni migra otra BD.

## Decisions
- 2026-10-28 13:30 · Creado en la carga inicial de requisitos.
- 2026-10-29 16:58 · Las subcuentas de Norma 43 (traspasos, 555, divisiones, banco ficticio de remesas, prefijo de gastos) se parametrizan por sociedad y ejercicio en la configuración global, con los valores por defecto de `norma43/pantallas`; el diálogo de subcuentas de líneas N43 tendrá un botón que salta directamente a esa sección.
- 2026-10-31 18:40 · Precedencia de la ubicación de datos: argumento `--bd <ruta del accdb>`, variable de entorno `PROCONTA_BD` y configuración local del usuario; sin ninguna, se pide elegir la BD. Una fuente prioritaria inválida es un error que nombra la fuente, la ruta y la acción: nunca se pasa en silencio a la siguiente. Dos `--bd` distintos son error. Se simplifica la precedencia antigua de RF-CFG-02 (sin configuración junto al ejecutable ni «última selección» aparte, que aquí es la configuración local).
- 2026-10-31 18:40 · La configuración local es `%LocalAppData%\ProContaVF\configuracion.json` (solo la ruta de la BD, nunca secretos), escrita de forma atómica. Elegir una BD primero la valida (`ValidarSeleccion`) y solo se guarda al confirmar (`GuardarSeleccion`): cancelar no cambia nada. Una configuración dañada se informa y no se borra.
- 2026-10-31 18:40 · [replaced by 2026-11-16 14:05] Al arrancar, `ComprobadorArranque` abre la BD en solo lectura y usa el diagnóstico de datos/esquema: solo una BD actualizada es compatible; con pendientes indica ejecutar el ActualizadorEsquema; más nueva, parcial o ajena se rechaza con su motivo. Nunca crea ni migra una BD.
- 2026-11-01 09:30 · La configuración local del puesto guarda también el último operador que entró (`UltimoOperador`), que el acceso propone; elegir otra BD lo conserva y recordarlo no borra la ubicación de datos.
- 2026-11-01 09:31 · Validado por el propietario (desarrollos base).
- 2026-11-16 14:05 · Al arrancar, `ComprobadorArranque` abre la BD en solo lectura y usa el diagnóstico de datos/esquema: solo una BD actualizada es compatible; más nueva, parcial o ajena se rechaza con su motivo; si solo le faltan migraciones del catálogo, ofrece «Actualizar ahora», que aplica el ActualizadorEsquema con su copia previa en `copias-esquema` junto a la BD y después entra (petición del propietario, plataforma/entorno-pruebas). Nunca crea una BD.
- 2026-11-16 14:05 · La configuración local guarda también la copia de pruebas del puesto (`Pruebas`: su BD, la BD de producción de la que sale y la última dirección de desvío). Con ella, `SelectorEntorno` decide antes del acceso si se pregunta el entorno, y `--entorno produccion|pruebas` lo fija sin preguntar (plataforma/entorno-pruebas).
- 2026-12-03 14:26 · Mensajes de error del área revisados (usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida, rama claude/project-thread-qrxf8s, pendiente de validar): Ubicación de datos, entorno y refresco del entorno de pruebas dicen causa según el fallo y qué hacer, con el texto técnico en el detalle. Solo cambian los textos y cómo se enseñan; sin cambio de esquema ni de comportamiento.
- 2026-12-21 11:53 · `configuracion.json` guarda además, por equipo, dónde ve las dos raíces de documentos (`RaizDocumentos`, `RaizNas`: valor de la BD y valor en este equipo), que se editan en Configuración › «Carpetas en este equipo…»; ver plataforma/configuracion/raices-documentos.

## Requirements
- 2026-10-28 12:28 · From sources/01_ESPECIFICACION_FUNCIONAL.docx § 4 RF-CFG-01..05: resolutor único, precedencia de fuentes, configuración fuera de Access, comprobación de esquema al arrancar
- 2026-10-28 12:28 · From sources/traspaso-2026-10-03/referencias/ConfiguracionGlobal/docs/CONTRATO_PUBLICO.md y CONFIGURACION_DATOS.md: contrato anterior
- 2026-10-28 12:28 · draft: Implementar la resolución de la ruta de datos y la comprobación de compatibilidad del esquema al arrancar.
- 2026-10-29 16:37 · Sí, la configuración de subcuentas desde la configuración global, cuando esté, podremos añadir un botón para que desde el popup de subcuentas se pueda saltar directamente a la configuración de subcuentas.
- 2026-10-31 17:53 · Derived from architecture: el resolutor de la ubicación de datos con la configuración local en el perfil del usuario de Windows y la comprobación de compatibilidad del esquema al arrancar (lógica, sin pantalla).
- 2026-11-01 09:30 · Derived from seguridad/acceso: recordar en cada puesto el último operador que entró.
- 2026-11-16 14:05 · Derived from plataforma/entorno-pruebas: los entornos Producción y Pruebas con su BD en `configuracion.json`, y el arranque que ofrece actualizar el esquema con copia previa.
- 2026-12-03 14:26 · Derived from usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida: los mensajes de error del área dicen por qué pasa y cómo resolverlo y se enseñan con el aviso común

## Hand-over
- 2026-11-01 09:30 · Hecho: resolutor, configuración local (ubicación y último operador) y comprobación de arranque, con 12 pruebas. Pendiente: el modo desatendido y la parametrización de subcuentas de Norma 43 (decisión 2026-10-29 16:58), que se hará con su nodo.
