---
title: Mayor interactivo para la gestoría
status: draft
depends_on: [informes, contabilidad/mayor, contabilidad/asientos, contabilidad/balances/sumas-y-saldos, plataforma/mantenimiento]
threads:
  - 2026-12-19 14:50 · Proponer funcionalidades que faltan | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc
mockups:
  - 2026-12-19 14:45 · Mayor interactivo (v2) | https://claude.ai/artifact/6yHP9KfGHaAFThafXtqMzy | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc | mockups/mayor-interactivo.png
---
## Summary
Informes › «Mayor interactivo…» genera un único fichero web (HTML con los datos dentro, sin servidor) con todos los mayores de la sociedad en dos ejercicios, para que la gestoría los consulte en su navegador: cuentas con su saldo y buscador, mayor de la cuenta elegida con saldo acumulado, filtro por fechas y por texto o importe, el asiento completo al pulsar un apunte (con salto al mayor de cualquiera de sus cuentas), sumas y saldos y un buscador en todos los apuntes. Es de solo lectura y sale de los apuntes contabilizados, como el Mayor del programa.
Los datos van cifrados dentro del fichero con una contraseña: sin ella solo se ve la pantalla de acceso. El programa lo sube solo a una página web (GitHub Pages) cada vez que se actualiza. Sin enlaces a los PDF de las facturas, de momento.
Maqueta v2 (2026-12-19) en `sources/maquetas/MayorInteractivo/`, pendiente de la validación del propietario. No hay nada programado.
**Aceptación:** en la copia de pruebas, el saldo de cada cuenta del fichero coincide con el Mayor y con sumas y saldos del programa en los dos ejercicios; cada asiento que se abre cuadra; con una contraseña equivocada el fichero no enseña ningún dato y el texto del fichero no contiene nombres ni importes legibles; tras «Publicar», la página en línea muestra la fecha y hora de la contabilidad recién generada.

## Decisions
- 2026-12-19 14:50 · Creado como borrador hijo de informes, a petición del propietario (la gestoría pide un listado con todos los mayores), con la maqueta v1.
- 2026-12-19 14:50 · Decisiones del propietario (2026-12-19 14:37 y 14:39): dos ejercicios con selector; de momento sin acceso a los PDF; datos cifrados con contraseña dentro del fichero (opción A); subida automática desde ProContaVF, porque se actualizará muchas veces; primero, la maqueta.
- 2026-12-19 14:50 · Publicación: GitHub Pages no tiene modo oculto (la página de un repositorio privado es pública para quien tenga la dirección, salvo en el plan Enterprise; dicho de memoria, comprobar al empezar), por eso los datos van cifrados. El fichero publicado lleva datos reales cifrados y va a un repositorio aparte, nunca al de ProContaVF (regla «Real data»). La conexión con GitHub se configura en Parámetros y tablas › Integraciones (regla «Integraciones»), con su token cifrado en la BD como las demás credenciales.
- 2026-12-19 14:50 · Cifrado: en el navegador con la API de cifrado estándar (clave derivada de la contraseña y cifrado autenticado), sin librerías externas; el fichero no carga nada de fuera.
- 2026-12-19 19:40 · Maqueta v2 (propietario, 2026-12-19 19:33): en el mayor, la contrapartida enseña el código y el nombre de su subcuenta; con varias contrapartidas, «Varias (n)» con sus nombres en el tooltip.
- 2026-12-19 19:40 · Clave en el enlace (propietario, 2026-12-19 19:33): la empresa envía a la gestoría el enlace completo con la clave al final, tras «#» y no tras «?» (lo que va tras «#» no viaja al servidor ni queda en sus registros); con él se entra sin escribir nada y la dirección sin la clave no sirve para nada. La pantalla de contraseña queda para quien abre la dirección sin clave. La clave del enlace es la misma que descifra los datos: quien tenga el enlace completo lo ve todo, y cambiarla deja sin acceso los enlaces anteriores.

## Requirements
- 2026-12-19 14:34 · La gestoría me pide un listado con todos los mayores. Quizá podemos montar una web interactiva autocontenida que también muestre asientos?
- 2026-12-19 14:37 · 1. Dos ejercicios
- 2026-12-19 14:37 · 2. De momento sin acceso a los PDFs
- 2026-12-19 14:37 · La idea sería subirla a github pages (oculta?)
- 2026-12-19 14:39 · A
- 2026-12-19 14:39 · Con subida automática desde Proconta, que habrá que actualizarlo muchas veces.
- 2026-12-19 14:39 · El primer paso es una maqueta para ver cómo quedaría
- 2026-12-19 14:50 · draft: Generar y publicar el mayor interactivo cifrado de dos ejercicios (cuentas, mayor, asiento, sumas y saldos y buscador), según la maqueta.
- 2026-12-19 14:50 · question: ¿Qué dos ejercicios lleva? (a) el de trabajo y el anterior, siempre; (b) los que se elijan al generar. Recomendado: (a).
- 2026-12-19 14:50 · question: ¿Cuándo se sube? (a) con un botón «Publicar» en la pantalla; (b) solo, al cerrar el programa o una vez al día si hubo cambios. Recomendado: (a) primero y (b) después, cuando se vea que funciona.
- 2026-12-19 14:50 · question: ¿La contraseña la escribe el propietario una vez y el programa la guarda cifrada, o la pide cada vez? Recomendado: guardarla cifrada, para poder publicar solo.
- 2026-12-19 14:50 · question: ¿Entran los asientos de regularización y cierre, o se ven aparte como en sumas y saldos? Recomendado: una casilla «Incluir el cierre», desmarcada por defecto.
- 2026-12-19 19:33 · Solo me falta la descripción de la subcuenta de destino
- 2026-12-19 19:33 · La contraseña se podría pasar como ?XXXX a la URL ? De esa forma, la URL por si misma sigue sin servir para nada y no les obligamos a recordar la contraseña
