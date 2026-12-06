---
title: Gestión del desarrollo
depends_on: []
status: draft
threads:
  - 2026-12-06 09:26 · Crear el nodo de gestión del desarrollo | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GW3YtqFAjM2APRc9Ekb6emV
---
## Summary
Procedimientos y prompts con los que los hilos de Claude trabajan sobre el código de ProContaVF en el equipo del propietario: preparar su entorno (clon o worktree propio, copia de la BD de pruebas), compilar y probar sin pisar a otros hilos, y dejar limpio lo que crean al terminar.
Incluye los procedimientos que el propietario puede pedir en cualquier hilo con una frase, empezando por «Limpiar carpetas de pruebas». Las carpetas de trabajo de los hilos van todas en `C:\Docs\Codigo\ProContaVF-Hilos`. Las reglas que todo hilo cumple siguen en global-rules; aquí está el cómo. La idea creative-lab/skills trata de cómo empaquetar estos procedimientos y, si se ejecuta, partirá de este nodo.
Sigue en borrador hasta que el propietario valide la primera limpieza hecha con el procedimiento.

## Decisions
- 2026-12-06 09:26 · Creado como hijo de la raíz a petición del propietario. Es la referencia de los procedimientos de los hilos que hoy están repartidos entre la memoria del proyecto, AGENTS.md y global-rules; global-rules lleva una Project rule que manda leerlo (global-rules 2026-12-06 09:26).
- 2026-12-06 09:26 · Procedimiento «Limpiar carpetas de pruebas» (abajo): siempre con inventario previo y OK del propietario antes de borrar nada (regla CVP «Ask before destroying»).
- 2026-12-06 09:40 · Las carpetas de trabajo de los hilos van en `C:\Docs\Codigo\ProContaVF-Hilos\<tema>`, no dentro del clon `ProContaVF`: dentro del clon, un `git clean` borraría el trabajo de todos los hilos y las búsquedas mezclarían el código de varias ramas. El clon principal se queda en `C:\Docs\Codigo\ProContaVF`; moverlo también rompería las carpetas aprobadas, la memoria y la ruta fija de la BD maestra de pruebas (`BdPruebas.RutaMaestraPredeterminada`), y solo se haría sin hilos en marcha y si el propietario lo pide.

## Requirements
- 2026-12-06 09:20 · Este nodo gestionará prompts relacionados con la generación de código por parte de Claude.
- 2026-12-06 09:20 · Por ejemplo, solicitar la limpieza de carpetas de pruebas.
- 2026-12-06 09:24 · Ok a los puntos, y hacemos limpieza
- 2026-12-06 09:31 · Mi idea era que todo el código (con todas las subcarpetas) se hubiesen creado en c:\docs\codigo\ProcontaVF, pero veo que las subcarpetas se han creado en c:\docs\codigo, lo cual ensucia un poco la carpeta en la que pretendía tener una sola carpeta por desarrollo.
- 2026-12-06 09:31 · Necesito una valoración de lo que implica mover todas las subcarpetas a ProcontaVF.
- 2026-12-06 09:40 · Ok, ProContaVF-Hilos

## Procedimientos

### Entorno de un hilo
- Cada hilo trabaja en un clon o worktree propio dentro de `C:\Docs\Codigo\ProContaVF-Hilos\<tema>` (nunca directamente en `C:\Docs\Codigo` ni dentro del clon `C:\Docs\Codigo\ProContaVF`); `C:\Docs\Codigo\ProContaVF` lo comparten varios hilos y solo se usa para actualizarlo (pull) tras fusionar. En `C:\Docs\Codigo` solo quedan `ProContaVF`, `ProContaVF-Hilos` y `ProContaVF-revisiones`.
- Las copias de BD de pruebas van en `C:\Docs\ProContaVF-validacion\copias-<tema>`, copiadas de la BD de pruebas más al día; nunca la BD real.
- Cerrar ProContaVF.exe (y los procesos de prueba propios) antes de compilar; los hilos pueden cerrarlo sin preguntar.
- Si C: se queda sin espacio, se puede trabajar en D: (`D:\Docs\Codigo\...`, copias en `D:\Docs\ProContaVF-validacion`), nunca en `D:\Deporwin`.
- Al terminar (PR fusionada o descartada), el hilo borra su carpeta de trabajo, su worktree (`git worktree remove`) y sus copias de BD, y lo dice en su informe final.

### Limpiar carpetas de pruebas
Se pide en cualquier hilo con «Limpia las carpetas de pruebas». El hilo:
1. Hace inventario, sin borrar nada, de `C:\Docs\Codigo` (`ProContaVF-Hilos\*` y las carpetas `ProContaVF-*` y `artefactos-*` que queden fuera de ella, y logs, parches y capturas sueltos de ProContaVF) y de `C:\Docs\ProContaVF-validacion` (`copias-*`, `capturas-*` y similares): tamaño, última modificación y, si es un repositorio, rama, cambios sin guardar, commits sin subir y si la rama está fusionada o ya no existe.
2. Clasifica cada elemento: borrar (rama fusionada o sin rama, nada sin guardar, sin uso en la última semana), revisar (algo sin guardar, rama sin fusionar o uso reciente) o conservar.
3. No propone nunca: `C:\Docs\Codigo\ProContaVF`, `C:\Docs\Codigo\ProConta`, `C:\Docs\Codigo\ProContaVF-revisiones` (carpeta puente de la revisión visual), producción (`C:\Docs\ProConta`), `D:\Deporwin`, la BD de pruebas más al día ni las carpetas de otros proyectos de `C:\Docs\Codigo`.
4. Enseña la lista al propietario, con el espacio que se liberaría, y espera su OK antes de borrar.
5. Borra lo aprobado; los worktrees, con `git worktree remove` y `git worktree prune` desde el clon principal.
6. Si una carpeta está bloqueada por un proceso colgado, la deja, lo dice y queda para después de reiniciar el equipo.
7. Informa de lo borrado, lo que queda y el espacio libre antes y después.
