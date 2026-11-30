---
title: Grupos de operadores y sus permisos
depends_on: [seguridad/pantallas, seguridad/permisos]
threads:
  - 2026-11-30 09:50 · Diseñar la pantalla de grupos y permisos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G8ZCEZP8HgZwNA41xVCqmdq
---
## Summary
Configuración › Grupos y permisos: crear, renombrar, duplicar y desactivar grupos de operadores y darles acciones protegidas (PermisosAccionesGrupo), sociedades (AccesoSociedadesGrupo) y miembros (OperadoresGrupos). Vista por grupo (Acciones, Sociedades, Operadores; doble clic en un operador abre su ficha de Terceros en la pestaña Roles) y vista Matriz. «Quién la puede ahora» aplica en vivo la regla común con los respaldos; «Guardar» enseña antes quién gana y quién pierde cada permiso y no deja quedarse sin quien gestione la seguridad. Solo para quien tiene SEGURIDAD.OPERADORES. Código: `ReglasGruposPermisos`, `ServicioGruposPermisos` y `CatalogoAcciones` (src/ProConta.Seguridad/Permisos/GruposPermisos.cs) y `PestanaGruposPermisos` (src/ProConta.App). Maqueta: sources/maquetas/GruposPermisos (v1).
**Aceptación:** un administrador crea un grupo, le asigna sociedades y acciones, y un operador de ese grupo solo ve esas sociedades y solo puede esas acciones.

## Decisions
- 2026-11-24 11:20 · Creado como borrador desde seguridad/pantallas (operadores como rol de terceros), con el OK del propietario a dejarlo para más adelante.
- 2026-11-29 17:46 · Maqueta v1 aprobada por el propietario («Está perfecto»): https://claude.ai/artifact/NhpxZMCBQkY5sXqQs8wQdp (copia en sources/maquetas/GruposPermisos/proconta-grupos-permisos.html).
- 2026-11-30 09:50 · Pantalla Configuración › «Grupos y permisos» (opción hija de Configuración): solo la abre quien tiene SEGURIDAD.OPERADORES; mientras esa acción no tenga grupos, solo los administradores (respuesta 1). A la izquierda la lista de grupos (nombre, código, miembros activos, estado; «Ver inactivos»); su menú contextual: Renombrar (F2), Duplicar como grupo nuevo… y Desactivar/Activar. «Nuevo grupo…» en la cabecera, con nombre, código (se propone desde el nombre, mayúsculas sin acentos y «_», fijo una vez creado), descripción y «Copiar permisos de» otro grupo (acciones y sociedades, no miembros). Los grupos no se borran, solo se desactivan; Administradores no se puede desactivar (respuesta 4).
- 2026-11-30 09:50 · Pestañas del grupo: Acciones (por áreas, con casilla, código y «Quién la puede ahora»; qué permite cada una va en el tooltip), Sociedades (casilla, NIF y quién entra) y Operadores. Las casillas son una asignación, como los grupos en la ficha del tercero, no una lista de trabajo. Los miembros se cambian aquí también («Añadir operadores…» elige operadores existentes; «Quitar del grupo», Supr) y son las mismas filas de OperadoresGrupos que marca la ficha: no hay otra tabla de operadores (respuesta 2). Esta pantalla no crea operadores: se crean dando el rol «Operador ProConta» en Terceros. Doble clic o Intro en un operador abre su ficha en la pestaña Roles.
- 2026-11-30 09:50 · Vista Matriz (respuesta 5): todas las acciones y sociedades frente a todos los grupos, editable, con «Quién la puede ahora». Las dos vistas comparten los cambios sin guardar.
- 2026-11-30 09:50 · Los cambios se acumulan en pantalla (punto naranja en el grupo y la fila; pie con el resumen) y se guardan juntos en una transacción con Guardar (Ctrl+G) o se descartan con Cancelar. Antes de grabar, un resumen dice, para cada acción y sociedad que cambia, quién la puede antes y después, qué operadores activos la pierden y cuáles la ganan, y avisa de las acciones que solo tienen grupos inactivos y de los operadores que se quedan sin sociedad. Quitar el último grupo de una acción la deja libre para todos, por la regla común, y el resumen lo enseña (respuesta 3).
- 2026-11-30 09:50 · No se guarda (y el servicio lo vuelve a comprobar con la BD de ese momento): si ningún operador activo podría gestionar la seguridad, si el que guarda se quita a sí mismo SEGURIDAD.OPERADORES o el grupo Administradores, si Administradores se queda sin operadores activos o se desactiva, o con nombres vacíos o repetidos y códigos no válidos o repetidos. Los dos primeros casos ofrecen «Dar la acción a Administradores». El servicio guarda la diferencia entre lo que leyó la pantalla y lo que deja, sin pisar lo que otro haya cambiado mientras; anota GRUPO_ALTA, GRUPO_CAMBIADO, GRUPO_ACTIVADO/DESACTIVADO y PERMISOS_GRUPOS en la auditoría de seguridad.
- 2026-11-30 09:59 · Validado por el propietario (probó la pantalla; PR #213).

## Requirements
- 2026-11-24 10:07 · 3. Sí, el mantenimiento de permisos por grupo lo podemos añadir a posteriori
- 2026-11-24 11:20 · draft: Mantenimiento de grupos de operadores y de sus permisos: crear, renombrar y desactivar grupos y asignarles las sociedades (AccesoSociedadesGrupo) y las acciones (PermisosAccionesGrupo, p. ej. SEGURIDAD.OPERADORES), con la pantalla y los permisos que acuerde el propietario.
- 2026-11-29 17:33 · Primero diseña una maqueta para asignar los permisos por grupo de operadores.
- 2026-11-29 17:33 · El mantenimiento de operadores se hace a través de terceros, pero no está de más poder ver los operadores de cada grupo y poderlo editar (doble click abre su pestaña de rol en terceros)
- 2026-11-29 17:46 · 1. Solo administrador
- 2026-11-29 17:46 · 3. Ok
- 2026-11-29 17:46 · 4. Ok
- 2026-11-29 17:46 · 5. Está perfecta
- 2026-11-30 09:30 · Pregunta 1: Ok, seguridad.operadores es el permiso para editar operadores

## Hand-over
- 2026-11-30 09:50 · Hecho: reglas y servicio con pruebas (ReglasGruposPermisosTests sin BD y ServicioGruposPermisosTests contra Access), pantalla y opción de menú. Probado con capturas en una copia de pruebas con grupos y operadores inventados. Validado por el propietario el 2026-11-30 09:59.
