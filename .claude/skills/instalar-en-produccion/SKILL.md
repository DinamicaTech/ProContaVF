---
name: instalar-en-produccion
description: Instala en producción (C:\Docs\ProConta) la versión de ProContaVF fusionada en main, con respaldo de la anterior. Úsala solo cuando el propietario pida instalar, pasar a producción o actualizar el programa que él usa; nunca por iniciativa propia al fusionar una PR.
---

# Instalar en producción

Producción es el programa con el que el propietario lleva su contabilidad real: `C:\Docs\ProConta`, con la BD en `C:\Docs\ProConta\datos`. Instalar no se puede deshacer con un clic, así que se hace solo cuando él lo pide en el hilo.

## Antes

1. **Qué se instala.** Solo lo que está fusionado en `main`. Si el propietario quiere instalar una rama sin fusionar, confírmalo con él antes: lo normal es fusionar primero.
2. **Desde dónde.** Una carpeta de trabajo propia (ver `entorno-hilo`) puesta en `origin/main` actualizado y sin cambios sin guardar. No instales desde el clon compartido `C:\Docs\Codigo\ProContaVF` si otro hilo lo está usando.
3. **Qué trae.** Mira qué PR entran desde la última instalación y si alguna cambia el esquema de la BD. Díselo al propietario en una línea antes de instalar («entran las PR tal y tal; el esquema pasa de X a Y»).
4. **Programa cerrado.** `instalar.cmd` se para si ProContaVF está abierto desde `C:\Docs\ProConta`. No lo cierres tú: pide al propietario que lo cierre y espera.
5. **Conector de Claude.** Si Claude Desktop tiene abierto el conector, se instala todo menos la carpeta `Conector`, y el script lo avisa. No pidas cerrar Claude Desktop mientras haya hilos trabajando en el equipo: los corta. El conector se pone al día en otra instalación, con Claude Desktop cerrado y sin hilos en marcha.

## Instalar

Desde la raíz de tu carpeta:

```
instalar.cmd
```

Compila en Release x64, guarda en `C:\Docs\ProConta\versiones\<fecha-hora>` los ficheros que va a sustituir y copia el programa y el ActualizadorEsquema. No toca las carpetas de datos. Si la compilación falla, no copia nada: arregla el fallo y repite.

Apunta lo que escribe al final: la versión instalada (`main.<número>+<commit>`), la carpeta de respaldo y si el conector quedó sin actualizar.

## Después

1. **Esquema.** El script no actualiza la BD. Si la versión trae migraciones, el programa ofrecerá «Actualizar ahora», con copia previa, la primera vez que el propietario abra producción. Avísale de que le saldrá y de que tiene que aceptarlo; no abras tú la BD de producción para hacerlo.
2. **Díselo al propietario** en un mensaje corto: versión instalada, qué PR incluye, dónde está el respaldo, si tiene que aceptar la actualización de la BD y si el conector queda pendiente.
3. **Anótalo en la memoria del proyecto:** versión instalada y fecha, y quita la marca «sin instalar» de los cambios que ya han entrado.
4. **Si algo va mal** al abrir la versión nueva, la anterior está en `versiones\<fecha-hora>`: propón al propietario volver a ella y espera su OK antes de copiar nada encima de producción.

## No hagas nunca

- Instalar sin que el propietario lo haya pedido en este hilo.
- Abrir, copiar encima o modificar `C:\Docs\ProConta\datos`. Si hace falta analizar datos reales, se trabaja sobre una copia en `C:\Docs\ProContaVF-validacion` y con su permiso.
- Cerrar a la fuerza el ProContaVF de producción o Claude Desktop.
- Borrar carpetas de `versiones`.
