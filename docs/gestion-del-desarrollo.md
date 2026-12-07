---
title: Gestión del desarrollo
depends_on: []
threads:
  - 2026-12-06 09:26 · Crear el nodo de gestión del desarrollo | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GW3YtqFAjM2APRc9Ekb6emV
---
## Summary
Procedimientos y prompts con los que los hilos de Claude trabajan sobre el código de ProContaVF en el equipo del propietario: preparar su entorno (clon o worktree propio, copia de la BD de pruebas), compilar y probar sin pisar a otros hilos, y dejar limpio lo que crean al terminar.
Incluye los procedimientos que el propietario puede pedir en cualquier hilo con una frase, empezando por «Limpiar carpetas de pruebas». Las carpetas de trabajo de los hilos van todas en `C:\Docs\Codigo\ProContaVF-Hilos`. Las reglas que todo hilo cumple siguen en global-rules; aquí está el cómo. Los pasos de «Entorno de un hilo» están, como prueba, en la skill `.claude/skills/entorno-hilo/SKILL.md` (idea creative-lab/skills).
Validado por el propietario tras la primera limpieza (2026-12-06).

## Decisions
- 2026-12-06 09:26 · Creado como hijo de la raíz a petición del propietario. Es la referencia de los procedimientos de los hilos que hoy están repartidos entre la memoria del proyecto, AGENTS.md y global-rules; global-rules lleva una Project rule que manda leerlo (global-rules 2026-12-06 09:26).
- 2026-12-06 09:26 · Procedimiento «Limpiar carpetas de pruebas» (abajo): siempre con inventario previo y OK del propietario antes de borrar nada (regla CVP «Ask before destroying»).
- 2026-12-06 09:40 · Las carpetas de trabajo de los hilos van en `C:\Docs\Codigo\ProContaVF-Hilos\<tema>`, no dentro del clon `ProContaVF`: dentro del clon, un `git clean` borraría el trabajo de todos los hilos y las búsquedas mezclarían el código de varias ramas. El clon principal se queda en `C:\Docs\Codigo\ProContaVF`; moverlo también rompería las carpetas aprobadas, la memoria y la ruta fija de la BD maestra de pruebas (`BdPruebas.RutaMaestraPredeterminada`), y solo se haría sin hilos en marcha y si el propietario lo pide.
- 2026-12-06 09:50 · Los pasos de «Entorno de un hilo» pasan a la skill de prueba `.claude/skills/entorno-hilo/SKILL.md` (creative-lab/skills 2026-12-06 09:35) y aquí queda el enlace, para no tener el mismo texto en dos sitios. Es una prueba: si los hilos nuevos no la cargan solos, los pasos vuelven a este nodo.
- 2026-12-06 10:25 · Tres skills más a petición del propietario (creative-lab/skills 2026-12-06 10:10): probar-en-pantalla, instalar-en-produccion y cambio-de-esquema. La de entorno deja de cerrar el ProContaVF de producción al cerrar las instancias de pruebas.
- 2026-12-06 09:55 · Primera limpieza hecha con el procedimiento, con el OK del propietario: 317 elementos y 54,7 GB borrados sin fallos (C: de 18,3 a 72,5 GB libres; ProContaVF-validacion de 36,4 a 11,0 GB). En `C:\Docs\Codigo` quedan ProContaVF, ProContaVF-revisiones y tres carpetas en uso (paypal-cuadre, tipologias, pasoprod), que no se mueven a ProContaVF-Hilos porque hay hilos trabajando en ellas: desaparecen cuando sus hilos terminen. El script (`-Ejecutar`; sin él solo simula) y el inventario quedaron en `C:\Docs\Codigo`. Algunos nodos citan como «BD de validación» copias que se han borrado (p. ej. ProConta-diario-01, -mayor-02, -modelo303-01): esas referencias son históricas.
- 2026-12-06 09:57 · Validado por el propietario («Ok, perfecto. El disco duro ya vuelve a respirar.»), tras la primera limpieza.

## Requirements
- 2026-12-06 09:20 · Este nodo gestionará prompts relacionados con la generación de código por parte de Claude.
- 2026-12-06 09:20 · Por ejemplo, solicitar la limpieza de carpetas de pruebas.
- 2026-12-06 09:24 · Ok a los puntos, y hacemos limpieza
- 2026-12-06 09:31 · Mi idea era que todo el código (con todas las subcarpetas) se hubiesen creado en c:\docs\codigo\ProcontaVF, pero veo que las subcarpetas se han creado en c:\docs\codigo, lo cual ensucia un poco la carpeta en la que pretendía tener una sola carpeta por desarrollo.
- 2026-12-06 09:31 · Necesito una valoración de lo que implica mover todas las subcarpetas a ProcontaVF.
- 2026-12-06 09:40 · Ok, ProContaVF-Hilos
- 2026-12-06 09:41 · Derived from creative-lab/skills: los pasos de «Entorno de un hilo» se empaquetan como skill de prueba en el repositorio.

## Procedimientos

### Entorno de un hilo
Los pasos están en la skill `.claude/skills/entorno-hilo/SKILL.md` (raíz del repositorio), que el hilo carga cuando va a tocar código, compilar, probar o abrir el programa en el equipo del propietario, y al terminar: carpeta propia en `C:\Docs\Codigo\ProContaVF-Hilos\<tema>` creada con `git worktree add` desde el clon compartido, copia de la BD de pruebas en `C:\Docs\ProContaVF-validacion\copias-<tema>`, cerrar ProContaVF.exe antes de compilar, trabajar en D: si falta espacio, y limpieza al terminar (`git worktree remove`, copias de BD y pull del clon). El procedimiento se escribe solo ahí; las decisiones que lo motivan siguen en este nodo.

### Otras skills de los hilos
Con el mismo criterio (los pasos, en la skill; las decisiones, en los nodos), en `.claude/skills/` de la raíz del repositorio:
- `probar-en-pantalla`: abrir el programa en el equipo del propietario con el uso del ordenador, pedir el permiso y dejar capturas.
- `instalar-en-produccion`: instalar en `C:\Docs\ProConta` cuando el propietario lo pide (plataforma/entrega).
- `cambio-de-esquema`: añadir una migración (datos/esquema).

### Limpiar carpetas de pruebas
Se pide en cualquier hilo con «Limpia las carpetas de pruebas». El hilo:
1. Hace inventario, sin borrar nada, de `C:\Docs\Codigo` (`ProContaVF-Hilos\*` y las carpetas `ProContaVF-*` y `artefactos-*` que queden fuera de ella, y logs, parches y capturas sueltos de ProContaVF) y de `C:\Docs\ProContaVF-validacion` (`copias-*`, `capturas-*` y similares): tamaño, última modificación y, si es un repositorio, rama, cambios sin guardar, commits sin subir y si la rama está fusionada o ya no existe.
2. Clasifica cada elemento: borrar (rama fusionada o sin rama, nada sin guardar, sin uso en la última semana), revisar (algo sin guardar, rama sin fusionar o uso reciente) o conservar.
3. No propone nunca: `C:\Docs\Codigo\ProContaVF`, `C:\Docs\Codigo\ProConta`, `C:\Docs\Codigo\ProContaVF-revisiones` (carpeta puente de la revisión visual), producción (`C:\Docs\ProConta`), `D:\Deporwin`, la BD de pruebas más al día ni las carpetas de otros proyectos de `C:\Docs\Codigo`.
4. Enseña la lista al propietario, con el espacio que se liberaría, y espera su OK antes de borrar.
5. Borra lo aprobado; los worktrees, con `git worktree remove` y `git worktree prune` desde el clon principal.
6. Si una carpeta está bloqueada por un proceso colgado, la deja, lo dice y queda para después de reiniciar el equipo.
7. Informa de lo borrado, lo que queda y el espacio libre antes y después.
