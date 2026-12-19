---
title: Mayor interactivo para la gestoría
status: draft
depends_on: [informes, contabilidad/mayor, contabilidad/asientos, contabilidad/balances/sumas-y-saldos, plataforma/mantenimiento, datos/esquema]
threads:
  - 2026-12-19 14:50 · Proponer funcionalidades que faltan | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc
  - 2026-12-19 19:40 · Publicar el mayor interactivo para la gestoría | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GLHUYX5rz1tuLGtCiaocYYM
mockups:
  - 2026-12-19 14:45 · Mayor interactivo (v2) | https://claude.ai/artifact/6yHP9KfGHaAFThafXtqMzy | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc | mockups/mayor-interactivo.png
---
## Summary
Informes › «Publicar Mayor (web)» genera un único fichero web (HTML con los datos dentro, sin servidor) con todos los mayores de la sociedad en el ejercicio de trabajo y el anterior, lo sube a GitHub Pages y abre en el navegador el enlace completo, con la clave al final tras «#», que además deja copiado para enviarlo a la gestoría. La página es la de la maqueta v2: cuentas con su saldo y buscador, mayor de la cuenta elegida con saldo acumulado, filtro por fechas y por texto o importe, el asiento completo al pulsar un apunte (con salto al mayor de cualquiera de sus cuentas), sumas y saldos y un buscador en todos los apuntes. Lleva todos los asientos contabilizados y una casilla «Incluir regularización y cierre», desmarcada, que decide si se suman los de regularización y cierre. Es de solo lectura y no carga nada de fuera.
Los datos van comprimidos y cifrados dentro del fichero (AES-GCM con clave derivada por PBKDF2-SHA256 de la clave de acceso, descifrado en el navegador con la API estándar): sin la clave solo se ve la pantalla de acceso. La clave la genera el programa (24 caracteres aleatorios), se guarda cifrada y se cambia con «Cambiar la clave». La conexión (repositorio público aparte y token de GitHub limitado a él) está en Parámetros y tablas › Integraciones › «GitHub Pages · Conexión» (tabla ConexionesGitHubPages, esquema 127), que enseña el enlace y deja probar la conexión. Cada publicación deja el repositorio con un solo commit, sin historial. Código en `src/ProConta.Informes/MayorWeb`. Sin enlaces a los PDF de las facturas, de momento; la publicación automática queda para después.
**Aceptación:** en la copia de pruebas, el saldo de cada cuenta del fichero coincide con el Mayor y con sumas y saldos del programa en los dos ejercicios; cada asiento que se abre cuadra; con una clave equivocada el fichero no enseña ningún dato y el texto del fichero no contiene nombres ni importes legibles; tras «Publicar Mayor (web)», la página en línea muestra la fecha y hora de la contabilidad recién generada.

## Decisions
- 2026-12-19 14:50 · Creado como borrador hijo de informes, a petición del propietario (la gestoría pide un listado con todos los mayores), con la maqueta v1.
- 2026-12-19 14:50 · Decisiones del propietario (2026-12-19 14:37 y 14:39): dos ejercicios con selector; de momento sin acceso a los PDF; datos cifrados con contraseña dentro del fichero (opción A); subida automática desde ProContaVF, porque se actualizará muchas veces; primero, la maqueta.
- 2026-12-19 14:50 · Publicación: GitHub Pages no tiene modo oculto (la página de un repositorio privado es pública para quien tenga la dirección, salvo en el plan Enterprise; dicho de memoria, comprobar al empezar), por eso los datos van cifrados. El fichero publicado lleva datos reales cifrados y va a un repositorio aparte, nunca al de ProContaVF (regla «Real data»). La conexión con GitHub se configura en Parámetros y tablas › Integraciones (regla «Integraciones»), con su token cifrado en la BD como las demás credenciales.
- 2026-12-19 14:50 · Cifrado: en el navegador con la API de cifrado estándar (clave derivada de la contraseña y cifrado autenticado), sin librerías externas; el fichero no carga nada de fuera.
- 2026-12-19 19:40 · Maqueta v2 (propietario, 2026-12-19 19:33): en el mayor, la contrapartida enseña el código y el nombre de su subcuenta; con varias contrapartidas, «Varias (n)» con sus nombres en el tooltip.
- 2026-12-19 19:40 · Clave en el enlace (propietario, 2026-12-19 19:33): la empresa envía a la gestoría el enlace completo con la clave al final, tras «#» y no tras «?» (lo que va tras «#» no viaja al servidor ni queda en sus registros); con él se entra sin escribir nada y la dirección sin la clave no sirve para nada. La pantalla de contraseña queda para quien abre la dirección sin clave. La clave del enlace es la misma que descifra los datos: quien tenga el enlace completo lo ve todo, y cambiarla deja sin acceso los enlaces anteriores.

- 2026-12-19 20:15 · Programación (hilo «Publicar el mayor interactivo para la gestoría», respuestas del propietario de 2026-12-19 19:39 y 19:45): opción Informes › «Publicar Mayor (web)» que genera, sube a GitHub Pages, espera a que GitHub la sirva (hasta 3 minutos) y abre la dirección con «#clave», que también copia. Ejercicios: el de trabajo y el anterior, siempre. Clave aleatoria generada por el programa (144 bits, 24 caracteres), guardada cifrada como las demás credenciales y con «Cambiar la clave»; el fichero publicado es descargable por cualquiera, así que una clave corta escrita a mano se podría adivinar. Regularización y cierre: la página lleva todos los asientos y la casilla «Incluir regularización y cierre», desmarcada por defecto (sin marcar, la página deja fuera también la regularización, a diferencia de sumas y saldos del programa, que solo deja fuera el cierre).
- 2026-12-19 20:15 · Publicación: GitHub Pages solo tiene páginas privadas en Enterprise Cloud (comprobado en la documentación de GitHub); con el plan gratuito el repositorio debe ser público. Repositorio público aparte, creado por el propietario, con un nombre neutro y sin descripción, y token de grano fino solo de ese repositorio con «Contents» y «Pages» en lectura y escritura. Cada publicación crea un commit sin padres (index.html y .nojekyll) y lo fuerza sobre la rama, para que el repositorio no guarde las versiones anteriores; un repositorio vacío se inicia con el API de contenidos. GitHub Pages se activa la primera vez sobre la raíz de la rama por defecto.
- 2026-12-19 20:15 · Formato de la página: plantilla `MayorWeb/PlantillaMayorWeb.html` (recurso de ProConta.Informes), copia de la maqueta v2 sin barra de maqueta, sin datos ficticios y sin fuentes de Google (las del sistema). Datos en JSON (importes en céntimos, redondeo a 2 decimales lejos del cero; el concepto del apunte se omite si es la descripción del asiento), comprimidos con gzip y cifrados: versión, iteraciones (200.000), sal, IV y datos con su etiqueta. El número de asiento es su IdAsiento; «‹ ›» del asiento recorren el ejercicio por orden.
- 2026-12-19 20:15 · Esquema 127: migración `20261219_2000_CONEXIONES_GITHUB_PAGES` con la tabla ConexionesGitHubPages (repositorio, token y clave cifrados, dirección de la página y última publicación), sin relación con Sociedades (límite de Access).

## Requirements
- 2026-12-19 14:34 · La gestoría me pide un listado con todos los mayores. Quizá podemos montar una web interactiva autocontenida que también muestre asientos?
- 2026-12-19 14:37 · 1. Dos ejercicios
- 2026-12-19 14:37 · 2. De momento sin acceso a los PDFs
- 2026-12-19 14:37 · La idea sería subirla a github pages (oculta?)
- 2026-12-19 14:39 · A
- 2026-12-19 14:39 · Con subida automática desde Proconta, que habrá que actualizarlo muchas veces.
- 2026-12-19 14:39 · El primer paso es una maqueta para ver cómo quedaría
- 2026-12-19 14:50 · draft: Generar y publicar el mayor interactivo cifrado de dos ejercicios (cuentas, mayor, asiento, sumas y saldos y buscador), según la maqueta.
- 2026-12-19 14:50 · [answered 2026-12-19 19:45] question: ¿Qué dos ejercicios lleva? (a) el de trabajo y el anterior, siempre; (b) los que se elijan al generar. Recomendado: (a).
- 2026-12-19 14:50 · [answered 2026-12-19 19:39] question: ¿Cuándo se sube? (a) con un botón «Publicar» en la pantalla; (b) solo, al cerrar el programa o una vez al día si hubo cambios. Recomendado: (a) primero y (b) después, cuando se vea que funciona.
- 2026-12-19 14:50 · [answered 2026-12-19 19:45] question: ¿La contraseña la escribe el propietario una vez y el programa la guarda cifrada, o la pide cada vez? Recomendado: guardarla cifrada, para poder publicar solo.
- 2026-12-19 14:50 · [answered 2026-12-19 19:45] question: ¿Entran los asientos de regularización y cierre, o se ven aparte como en sumas y saldos? Recomendado: una casilla «Incluir el cierre», desmarcada por defecto.
- 2026-12-19 19:33 · Solo me falta la descripción de la subcuenta de destino
- 2026-12-19 19:33 · La contraseña se podría pasar como ?XXXX a la URL ? De esa forma, la URL por si misma sigue sin servir para nada y no les obligamos a recordar la contraseña
- 2026-12-19 19:39 · Según la última maqueta generada y con #XXXXX para poder entrar directamente.
- 2026-12-19 19:39 · Será una opción de menú dentro de Informes: Publicar Mayor (web), que actualice la página en Github y abra la URL con el #
- 2026-12-19 19:39 · answer: ¿Cuándo se sube? → con la opción de menú Informes › «Publicar Mayor (web)»; la subida automática queda para después.
- 2026-12-19 19:45 · 1- Trabajo y anterior
- 2026-12-19 19:45 · 2- Aleatoria. Ok a cambiar clave.
- 2026-12-19 19:45 · 3- Ok
- 2026-12-19 19:45 · 4- Ok, creo un nuevo repositorio.
- 2026-12-19 19:45 · answer: ¿Qué dos ejercicios? → el de trabajo y el anterior, siempre.
- 2026-12-19 19:45 · answer: ¿Contraseña guardada o pedida cada vez? → aleatoria, generada por el programa y guardada cifrada, con un botón «Cambiar la clave».
- 2026-12-19 19:45 · answer: ¿Entran la regularización y el cierre? → la página los lleva con la casilla «Incluir regularización y cierre», desmarcada por defecto.
- 2026-12-19 19:45 · answer: ¿Repositorio? → público, aparte, creado por el propietario; cada publicación sin historial.
