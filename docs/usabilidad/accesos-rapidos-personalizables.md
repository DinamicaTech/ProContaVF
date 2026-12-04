---
title: Accesos rápidos personalizables
depends_on: [datos/esquema, seguridad/acceso]
status: draft
threads:
  - 2026-12-04 14:55 · Maquetar accesos rápidos personalizables | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GQT9nmD1U8UunJsYaho82aH
mockups:
  - 2026-12-04 14:28 · Accesos rápidos | https://claude.ai/artifact/6Cffa9oeG8X22ejGP1co2z | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GQT9nmD1U8UunJsYaho82aH | mockups/accesos-rapidos.png
---
## Summary
Cada operador puede marcar con clic derecho las opciones del menú lateral que más usa («Añadir a accesos rápidos») y tenerlas como botones en la cabecera de la ventana principal, a la derecha del trimestre activo, con el icono de su área y su título. Un clic abre la pantalla; clic derecho para moverlos o quitarlos, o arrastrarlos para ordenarlos; Alt+1…9 abre los nueve primeros, y los que no caben pasan a «Más ▾».
Se guardan en la base de datos por operador (tabla `AccesosRapidos`), así que le siguen en cualquier equipo. Lo pinta la ventana principal (plataforma/contenedor); las teclas son operativas del catálogo de plataforma/atajos-de-teclado.
Maqueta v1 aceptada por el propietario (2026-12-04 14:45): `sources/maquetas/AccesosRapidos/`. Pendiente: programarlo y que el propietario lo valide.
**Aceptación:** clic derecho en una opción del menú que abre una pantalla ofrece «Añadir a accesos rápidos» (o «Quitar…» si ya está) y los títulos de grupo no lo ofrecen; el acceso sale en la cabecera y la opción lleva una estrella en el menú; clic en el acceso abre la pantalla; clic derecho en el acceso permite abrir, mover a la izquierda o a la derecha y quitar; arrastrarlo cambia el orden; Alt+1…9 abre el de esa posición; con muchos accesos, los que no caben salen en «Más ▾»; al salir y volver a entrar (o cambiar de ejercicio) los accesos y su orden siguen igual.

## Decisions
- 2026-12-04 14:45 · Accesos rápidos en la cabecera, acordado con el propietario sobre la maqueta v1 (https://claude.ai/artifact/6Cffa9oeG8X22ejGP1co2z, respuestas 14:45):
  - Se marca cualquier opción del menú lateral que abre una pantalla o un proceso, con clic derecho («Añadir a accesos rápidos» / «Quitar de accesos rápidos»). Los títulos de grupo (Contabilidad, Fin de ejercicio…) y la pestaña Inicio, que está siempre abierta, no se marcan.
  - El acceso es a la opción, no a su sitio en el menú: una opción que sale en dos sitios (Líneas N43 en Bancos y en Fin de trimestre) es un solo acceso, y se identifica por su título. Si una opción desaparece o cambia de nombre, su acceso deja de verse.
  - Los accesos van en la cabecera, entre el trimestre activo y el operador, con el icono de su área y el título de la opción; el tooltip dice la ruta del menú, qué hace y su tecla. La opción marcada lleva una estrella en el menú lateral.
  - Clic en un acceso abre su pantalla (o va a su pestaña si ya está abierta). Clic derecho: Abrir, Mover a la izquierda, Mover a la derecha y Quitar de accesos rápidos. También se ordenan arrastrándolos.
  - Lo que no cabe en la cabecera pasa a un botón «Más ▾» con el resto.
  - Alt+1 … Alt+9 abren el acceso de esa posición: son nueve operativas globales del catálogo de atajos (`Contenedor.AccesoRapido1` … `9`), que se pueden cambiar como las demás.
  - Se guardan en la base de datos, por operador (tabla `AccesosRapidos`: IdOperador, IdOpcion y Orden), para que sigan al operador en otro equipo. Sin accesos, la cabecera enseña una pista de cómo añadirlos.

## Requirements
- 2026-12-04 14:25 · Poder marcar ciertas opciones de menú como con acceso rápido (botón derecho) y que eso muestre un acceso en la barra de arriba (Ejercicio, trimestre activo, etc.).
- 2026-12-04 14:25 · Primero una maqueta
- 2026-12-04 14:45 · answer: ¿te vale la posición, entre el trimestre y el operador? → Ok
- 2026-12-04 14:45 · answer: ¿accesos con icono y título, o solo icono? → Icono y título
- 2026-12-04 14:45 · answer: ¿Alt+1…9 abre el acceso de esa posición? → Ok
- 2026-12-04 14:45 · answer: ¿guardarlos en las preferencias del equipo o en la BD? → En la BD
- 2026-12-04 14:45 · Adelante
