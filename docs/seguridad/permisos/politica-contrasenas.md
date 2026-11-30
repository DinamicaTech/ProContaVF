---
title: Política de contraseñas
depends_on: [seguridad/acceso, seguridad/pantallas, plataforma/mantenimiento/configuracion-general-temas, datos/esquema]
threads:
  - 2026-11-30 09:50 · Política de contraseñas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GGh84EmuzUyyj8QWWMeEsZc
---
## Summary
Política de contraseñas de los operadores, configurable en Configuración › Parámetros y tablas › General › Acceso con tres parámetros: «Contraseña obligatoria», «Longitud mínima de la contraseña» (0 a 64) y «Tipos de carácter exigidos» (0 a 4, entre mayúsculas, minúsculas, números y símbolos). Por defecto no exige nada, como el criterio anterior. Se aplica al poner o cambiar una contraseña (ficha del tercero, «Cambiar mi contraseña» al pulsar el operador de la cabecera y asistente del primer administrador), con las reglas a la vista marcadas ✓ o ✗, y al entrar: quien no tiene contraseña siendo obligatoria, entra con una que no cumple o tiene una provisional, pone una nueva antes de elegir sociedad. La que un administrador pone a otro operador es provisional. Código: `PoliticaContrasena` (src/ProConta.Seguridad/Permisos), `ServicioOperadores` y `ServicioAcceso`, `VentanaContrasena` (src/ProConta.App).
**Aceptación:** con los parámetros por defecto todo sigue igual que hoy. Con la contraseña obligatoria, un operador sin contraseña no puede elegir sociedad sin definir una que cumpla; una contraseña que no cumple se rechaza en el alta, en el cambio y en el asistente; la que pone un administrador a otro se cambia en la primera entrada. Lo comprueban `PoliticaContrasenaTests` y `PoliticaContrasenasAccessTests` (Seguridad.Tests) y `FichasConfiguracionTests` (Facturacion.Tests).

## Decisions
- 2026-11-14 20:06 · Creado como borrador desde seguridad/permisos, con el visto bueno del propietario.
- 2026-11-30 09:50 · Política acordada con el propietario (propuesta del 2026-11-29 17:45, «Ok» del 2026-11-30 09:30, con Q1 a Q4 según lo recomendado). Sustituye al criterio de seguridad/permisos 2026-11-14 20:06:
  - Parámetros en Configuración general › Acceso, junto a «Ocultar la lista de operadores al entrar» (esquema 90): Configuracion.ContrasenaObligatoria (sí/no), ContrasenaLongitudMinima (0 a 64) y ContrasenaTiposCaracter (0 a 4). Por defecto no, 0 y 0: la contraseña es opcional y cualquiera vale. La ficha no deja exigir más tipos que la longitud mínima. Recomendado al activarla: 8 caracteres y 2 tipos, porque pesa más la longitud que la mezcla.
  - Tipos de carácter (Q1 a): un número de tipos distintos entre mayúsculas, minúsculas, números y símbolos (cualquier otro carácter, espacio incluido).
  - Una contraseña vacía, si no es obligatoria, sigue siendo «sin contraseña» y no se le exigen longitud ni tipos.
  - Al entrar (Q2 a): como solo entonces se conoce la contraseña en claro, `ServicioAcceso` comprueba la escrita contra la política vigente. Si el operador no tiene contraseña y es obligatoria, si la suya no cumple o si es provisional, la sesión queda con `MotivoCambioContrasena` y no da acceso a ninguna sociedad (error Acceso.CambioContrasenaPendiente, comprobado en el servicio) hasta que pone una nueva con `CambiarContrasenaAlEntrarAsync`. Si cancela, no entra.
  - Provisional (Q3 a): la contraseña que un administrador pone a otro operador desde su ficha se guarda con OperadoresSeguridad.PasswordTemporal = sí, y ese operador la cambia en su primera entrada. La que cada uno se pone a sí mismo no es provisional.
  - «Cambiar mi contraseña» (Q4 a): al pulsar el operador de la cabecera de la ventana principal; pide la actual si la tiene.
  - La ventana de contraseña (`VentanaContrasena`, la misma para los tres usos) enseña cada regla con ✓ o ✗ según se escribe y solo activa «Guardar» cuando se cumplen todas y las dos coinciden; el servicio lo vuelve a comprobar (error Seguridad.ContrasenaNoCumple, que dice qué falta).
  - Al activar la contraseña obligatoria no se avisa ni se ofrece ponerla en ese momento, como se propuso: el motor de Parámetros y tablas no tiene avisos al guardar. Quien no la tenga la pone al entrar, y antes puede ponerla con «Cambiar mi contraseña».
  - Siguen fuera (seguridad/permisos 2026-10-31 16:54): bloqueo por intentos, caducidad, segundo factor e historial de contraseñas.
- 2026-11-30 09:59 · Validado por el propietario: «Ok, perfecto. Ya puedes fusionar. Ya he probado la pantalla, está ok.»

## Requirements
- 2026-11-14 20:04 · En fases más avanzadas del proyecto ya lo afinaremos más
- 2026-11-14 20:06 · draft: Definir la política de contraseñas de los operadores (obligatoriedad, longitud y complejidad mínimas) para cuando haya más operadores que el propietario.
- 2026-11-29 17:36 · Configurable por parámetros de seguridad (actualmente, ya tenemos parametrizado mostrar o no los operadores en el login).
- 2026-11-29 17:36 · Haz una primera propuesta
- 2026-11-30 09:30 · Ok.
- 2026-11-30 09:30 · answer: complejidad → (a) un número de tipos exigidos, de 0 a 4
- 2026-11-30 09:30 · answer: operador que no cumple al entrar → (a) la cambia en ese momento; si cancela, no entra
- 2026-11-30 09:30 · answer: contraseña puesta por un administrador a otro → (a) provisional, la cambia en su primera entrada
- 2026-11-30 09:30 · answer: «Cambiar mi contraseña» → (a) sí, para el propio operador
- 2026-11-30 09:59 · Ya puedes fusionar.

## Hand-over
- 2026-11-30 09:50 · Hecho: política, migración del esquema 90, parámetros, ventana de contraseña, cambio obligado al entrar y «Cambiar mi contraseña», con pruebas (rama claude/politica-contrasenas, PR #214). Validado por el propietario el 2026-11-30 09:59; nada pendiente.
