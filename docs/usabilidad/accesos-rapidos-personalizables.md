---
title: Accesos rápidos personalizables
depends_on: [datos/esquema, seguridad/acceso]
threads:
  - 2026-12-04 14:55 · Maquetar accesos rápidos personalizables | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GQT9nmD1U8UunJsYaho82aH
mockups:
  - 2026-12-04 14:28 · Accesos rápidos | https://claude.ai/artifact/6Cffa9oeG8X22ejGP1co2z | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GQT9nmD1U8UunJsYaho82aH | mockups/accesos-rapidos.png
---
## Summary
Cada operador puede marcar con clic derecho las opciones del menú lateral que más usa («Añadir a accesos rápidos») y tenerlas como botones en la cabecera de la ventana principal, a la derecha del trimestre activo, con el icono de su área y su título. Un clic abre la pantalla; clic derecho para moverlos o quitarlos, o arrastrarlos para ordenarlos; Alt+1…9 abre los nueve primeros, y los que no caben pasan a «Más ▾».
Se guardan en la base de datos por operador (tabla `AccesosRapidos`), así que le siguen en cualquier equipo. Lo pinta la ventana principal (plataforma/contenedor); las teclas son operativas del catálogo de plataforma/atajos-de-teclado.
Maqueta v1 aceptada por el propietario (2026-12-04 14:45): `sources/maquetas/AccesosRapidos/`. Programado el 2026-12-04 (rama claude/project-thread-z5hniv): lista y fila con «Más» en `src/ProConta.UI.Base/Navegacion` (`ListaAccesosRapidos`, `PanelDesbordable`), tabla en `src/ProConta.Mantenimiento/AccesosRapidos`, cabecera y menú en `src/ProConta.App/VentanaPrincipal.AccesosRapidos.cs`. Fusionado (PR #266, esquema 100) y validado por el propietario el 2026-12-04 18:05; sin instalar en producción.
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

- 2026-12-04 16:10 · Hecho (rama claude/project-thread-z5hniv): migración 20261204_1500_ACCESOS_RAPIDOS al final del catálogo (esquema 100 en la rama; si otra rama con esquema se fusiona antes, pasa al siguiente libre al mezclar main). La opción marcable es la que no tiene hijas en el menú y abre algo; si sale en dos sitios, el acceso usa la ruta y el icono del menos profundo (Líneas N43 en Bancos, Nóminas en su área). La tabla enlaza con OperadoresSeguridad sin borrado en cascada: los operadores no se borran, se desactivan. Compilado y probado en el equipo del propietario: 521 pruebas de las áreas tocadas bien (la batería completa queda pendiente porque toca código compartido); comprobado en pantalla añadir, abrir, Alt+1, mover, quitar, «Más» con la ventana estrecha y que siguen al volver a entrar.
- 2026-12-04 18:05 · Validado por el propietario (PR #266).
- 2026-12-11 11:40 · Como el acceso se guarda por el título de la opción, al leer los de un operador se traducen los nombres antiguos de las opciones renombradas el 2026-12-11 (plataforma/contenedor) a los nuevos y se guardan así; las dos opciones de facturas pendientes de Compras quedan en una.

## Requirements
- 2026-12-04 14:25 · Poder marcar ciertas opciones de menú como con acceso rápido (botón derecho) y que eso muestre un acceso en la barra de arriba (Ejercicio, trimestre activo, etc.).
- 2026-12-04 14:25 · Primero una maqueta
- 2026-12-04 14:45 · answer: ¿te vale la posición, entre el trimestre y el operador? → Ok
- 2026-12-04 14:45 · answer: ¿accesos con icono y título, o solo icono? → Icono y título
- 2026-12-04 14:45 · answer: ¿Alt+1…9 abre el acceso de esa posición? → Ok
- 2026-12-04 14:45 · answer: ¿guardarlos en las preferencias del equipo o en la BD? → En la BD
- 2026-12-04 14:45 · Adelante
- 2026-12-04 17:33 · Ya puedes fusionar
- 2026-12-04 18:05 · Probado. Todo perfecto.
- 2026-12-11 11:40 · Derived from plataforma/contenedor: los accesos guardados con el nombre antiguo de una opción renombrada siguen funcionando.
