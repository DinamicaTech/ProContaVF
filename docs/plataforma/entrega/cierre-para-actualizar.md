---
title: Cierre de los puestos para actualizar
depends_on: [architecture, plataforma/contenedor, datos/esquema]
threads:
  - 2026-12-21 11:05 · Decidir cómo trabajar en dos puestos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVKzn6m9867pvaG4A7ak2bQ
  - 2026-12-21 11:50 · Cerrar los otros puestos para actualizar | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GEWsKeawWbhntvdpVNSURrq
---
## Summary
Para instalar una versión o actualizar el esquema hace falta que nadie tenga abierto ProContaVF. El fichero de aviso `ProContaVF-actualizando.txt` (equipo, usuario, hora, proceso y motivo, una clave=valor por línea) lo deja «Actualizar ahora» junto a la BD e `instalar.cmd` junto al programa, porque el script no sabe dónde está la BD; cada ProContaVF mira las dos carpetas, y el otro puesto arranca el programa desde la misma carpeta compartida. Cada ProContaVF abierto lo comprueba cada 10 segundos y muestra un aviso no bloqueante con cuenta atrás de 1 minuto, «Seguir guardando» (lo aparta para guardar; la cuenta sigue en el título de la ventana) y «Cerrar ahora»; al acabar se cierra sin preguntar (lo no guardado se pierde, y el aviso lo dice) y, si algo lo retiene, termina el proceso a los 5 s. Si el aviso desaparece antes, se sigue trabajando. Mientras el fichero existe, el programa no deja entrar, lo explica y entra solo cuando desaparece; si el aviso tiene más de 30 minutos ofrece «Quitar el aviso y entrar». «Actualizar ahora» espera a que la BD se pueda abrir en exclusiva y mientras tanto dice qué equipos siguen dentro según el fichero de bloqueo de Access (.laccdb), que puede incluir alguno que ya salió. `instalar.cmd` deja el aviso siempre, espera hasta 2 minutos a que el ejecutable quede libre (si no, se para sin copiar y dice qué equipos) y lo quita al terminar. Lógica en `AvisoActualizacion` y `BloqueoAccess` (Plataforma.Configuracion) y ventanas en `CierreParaActualizar` (App).
**Aceptación:** con ProContaVF abierto en dos equipos, instalar desde el equipo del propietario cierra el otro en como mucho 1 minuto y 10 segundos (o al pulsar «Cerrar ahora»), la instalación termina sin ficheros bloqueados, y el otro puesto vuelve a entrar con la versión nueva.

## Decisions
- 2026-12-21 11:05 · Creado como borrador en el hilo «Decidir cómo trabajar en dos puestos» (architecture 2026-12-21 11:05). Diseño propuesto en el hilo y ajustado por el propietario (2026-12-21 11:01): comprobación cada 10 s y aviso de 1 minuto con «Cerrar ahora».
- 2026-12-21 11:37 · Diseño aprobado por el propietario: `instalar.cmd` deja el aviso junto al programa y «Actualizar ahora» junto a la BD, y cada ProContaVF mira las dos carpetas; aviso caducado a los 30 minutos con «Quitar el aviso y entrar»; `instalar.cmd` espera hasta 2 minutos y, si sigue abierto, se para sin copiar. El aviso de 1 minuto no bloquea: se puede apartar para acabar de guardar y la cuenta atrás sigue en el título de la ventana.
- 2026-12-21 11:50 · Las versiones de ProContaVF anteriores a esta no atienden el aviso: la primera instalación con un puesto abierto con la versión vieja espera 2 minutos y se para; hay que cerrarlo a mano esa vez. El ActualizadorEsquema tampoco lo atiende y `instalar.cmd` se sigue parando si está abierto.
- 2026-12-22 11:20 · Fusionado por indicación del propietario sin la prueba con dos equipos: sigue en borrador hasta que la haga (instalar con ProContaVF abierto en los dos puestos y comprobar que se cierran en ≤70 s y vuelven a entrar; «Actualizar ahora» con otro puesto dentro, en el próximo cambio de esquema).
- 2026-12-23 14:35 · «Actualizar ahora» se quedaba esperando con «Siguen dentro: RONALD (este equipo)» porque Microsoft Access tenía abierta la BD de producción en el mismo equipo; el aviso solo cierra ProContaVF. Desde ahora la espera separa los otros equipos y dice qué programa de este equipo puede tenerla abierta (Microsoft Access, con su ventana si coincide con la BD; otro ProContaVF; el conector de Claude Desktop; el agente; el ActualizadorEsquema) para cerrarlo a mano. Si no ve a nadie, sugiere una copia de seguridad o un antivirus.
- 2026-12-23 17:15 · Validado por el propietario.

## Requirements
- 2026-12-21 10:54 · Poder cerrar la aplicación remota (mediante un fichero flag?) para poder actualizar la BD
- 2026-12-21 11:01 · Ok, pero el polling del flag cada 10 segundos y el aviso de 1 minuto con una opción de 'cerrar ahora'
- 2026-12-21 11:05 · draft: Cerrar los ProContaVF abiertos en otros puestos antes de instalar o actualizar el esquema mediante un fichero de aviso junto a la BD (comprobado cada 10 s, aviso de 1 minuto con «Cerrar ahora», sin dejar entrar mientras exista), e indicar en «Actualizar ahora» qué equipos siguen dentro.
- 2026-12-21 11:37 · Entiendo que el mensaje se puede cerrar para acabar de guardar en esos 60 segundos lo que haya pendiente
- 2026-12-22 11:20 · Compilo producción en otro hilo, tu solo tienes que fusionar
- 2026-12-23 14:31 · Ok, sí, mejor afinar el aviso. Adelante.
- 2026-12-23 17:15 · Ok, lo damos por validado
