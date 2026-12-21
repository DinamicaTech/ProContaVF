---
title: Cierre de los puestos para actualizar
depends_on: [architecture, plataforma/contenedor, datos/esquema]
status: draft
threads:
  - 2026-12-21 11:05 · Decidir cómo trabajar en dos puestos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVKzn6m9867pvaG4A7ak2bQ
---
## Summary
Pendiente. Para instalar una versión o actualizar el esquema hace falta que nadie tenga abierto ProContaVF. `instalar.cmd` y «Actualizar ahora» crean un fichero de aviso junto a la BD; cada ProContaVF abierto lo comprueba cada 10 segundos y muestra un aviso con cuenta atrás de 1 minuto y el botón «Cerrar ahora»; al acabar se cierra (lo no guardado se pierde, y el aviso lo dice). Mientras el fichero existe, el programa no deja entrar y explica por qué. «Actualizar ahora» dice qué equipos siguen dentro leyendo el fichero de bloqueo de Access (.laccdb). Al terminar, el fichero se borra.
**Aceptación:** con ProContaVF abierto en dos equipos, instalar desde el equipo del propietario cierra el otro en como mucho 1 minuto y 10 segundos (o al pulsar «Cerrar ahora»), la instalación termina sin ficheros bloqueados, y el otro puesto vuelve a entrar con la versión nueva.

## Decisions
- 2026-12-21 11:05 · Creado como borrador en el hilo «Decidir cómo trabajar en dos puestos» (architecture 2026-12-21 11:05). Diseño propuesto en el hilo y ajustado por el propietario (2026-12-21 11:01): comprobación cada 10 s y aviso de 1 minuto con «Cerrar ahora».

## Requirements
- 2026-12-21 10:54 · Poder cerrar la aplicación remota (mediante un fichero flag?) para poder actualizar la BD
- 2026-12-21 11:01 · Ok, pero el polling del flag cada 10 segundos y el aviso de 1 minuto con una opción de 'cerrar ahora'
- 2026-12-21 11:05 · draft: Cerrar los ProContaVF abiertos en otros puestos antes de instalar o actualizar el esquema mediante un fichero de aviso junto a la BD (comprobado cada 10 s, aviso de 1 minuto con «Cerrar ahora», sin dejar entrar mientras exista), e indicar en «Actualizar ahora» qué equipos siguen dentro.
