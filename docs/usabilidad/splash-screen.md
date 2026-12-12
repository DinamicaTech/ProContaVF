---
title: Splash screen
depends_on: []
threads:
  - 2026-12-11 19:30 · Avisar de lo que hace el programa en esperas largas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVnAkU8J79eCEoTbbmwpb83
mockups:
  - 2026-12-11 19:30 · Aviso de espera | https://claude.ai/artifact/W4nqWRrat5bEyofX1Wv4U4 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVnAkU8J79eCEoTbbmwpb83 | mockups/aviso-espera.png
  - 2026-12-11 21:02 · Aviso de espera v2 (fase 2) | https://claude.ai/artifact/W4nqWRrat5bEyofX1Wv4U4 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVnAkU8J79eCEoTbbmwpb83 | mockups/aviso-espera-v2.png
---
## Summary
Aviso de espera: cuando una pantalla o un proceso tarda más de 2 segundos, una ventanita centrada sobre ProConta dice qué está haciendo el programa y cuánto lleva, y se cierra sola al terminar. Va en su propio hilo de interfaz para que se mueva aunque la ventana principal esté ocupada (la lectura de Access bloquea la ventana).
Fase 1: un vigilante detecta cualquier espera de más de 2 s, saca el aviso genérico («Trabajando en <pantalla>…») y la anota en un registro de esperas (CSV mensual en Documentos\ProContaVF\Registro de esperas). Fase 2: con lo que diga el registro, mensajes concretos con contador o pasos en los puntos lentos.
Estado: fase 1 validada por el propietario (2026-12-11 20:59). Código en `src/ProConta.UI.Base/Espera` (`VigilanteEsperas`, `VentanaEspera`, `RegistroEsperas`); lo arranca `App.OnStartup`. Fase 2 validada por el propietario (2026-12-12 08:39; maqueta v2 aceptada 2026-12-11 21:03): validar facturas, enviar a VeriFactu, generar programadas, envío de facturas por correo y contabilizar líneas N43 sacan ellos mismos el aviso a los 0,5 s con el contador, el paso y la barra de progreso (`ProcesoEspera`).

## Decisions
- 2026-12-11 19:30 · Enfoque acordado con el propietario (respuestas 19:27 a la propuesta del hilo): dos fases. Fase 1, aviso común y vigilante que detecta cualquier espera de más de 2 s y la anota; fase 2, mensajes concretos («X de Y», pasos) en los puntos que señale el registro, y propuestas aparte donde la lentitud se arregle barata. Sin botón Cancelar en la fase 1 (cortar a medias una contabilización es arriesgado). El registro de esperas es un fichero en el equipo, sin tocar la BD.
- 2026-12-11 19:30 · El aviso es una ventana propia en un hilo de interfaz aparte: las lecturas de Access (OleDb) son síncronas aunque se llamen con await, así que la ventana principal no se repinta mientras esperan y un aviso dentro de ella se quedaría congelado (como hoy la barra de «Cargando» de VistaEstado).
- 2026-12-11 19:30 · Maqueta v1: `sources/maquetas/AvisoEspera/proconta-aviso-espera.html`, artifact https://claude.ai/artifact/W4nqWRrat5bEyofX1Wv4U4. Tres casos: A genérico del vigilante (fase 1), B proceso con contador y barra (contabilizar líneas N43, generar programadas), C cálculo por pasos (modelos tributarios). Aviso blanco centrado sin oscurecer la ventana de detrás, sin botones, con los segundos que lleva. Registro CSV con fecha y hora, pantalla, qué hacía y segundos.
- 2026-12-11 19:45 · Maqueta v1 aceptada por el propietario («Ok, perfecto», 19:31): aviso blanco centrado sin oscurecer la ventana de detrás, umbral de 2 s, y registro con fecha y hora, pantalla, qué hacía y segundos (sin operador ni equipo).
- 2026-12-11 19:45 · Fase 1 programada:
  - Vigilante (`VigilanteEsperas`): un hilo aparte manda cada 200 ms una tarea vacía a la ventana con la prioridad del teclado y el ratón; si pasa más de 2 s sin hacerse, saca el aviso, y al hacerse lo cierra y anota la espera. La duración se mide desde que se mandó la tarea, así que puede quedarse corta en unas décimas.
  - Texto del aviso: título «Trabajando en <pantalla activa>…» («Trabajando…» si aún no hay pantalla); debajo, por este orden, el texto que se haya puesto en la barra de estado durante la espera (se actualiza en el aviso), «Abriendo la pantalla» si la opción pulsada se llama como la pantalla, «Opción «<opción pulsada>»» o «Un momento, por favor». La pantalla activa la pone el área de pestañas; las opciones pulsadas (botones, opciones de menú, Intro, teclas de función y Ctrl/Alt+tecla) se recogen solas en todas las ventanas.
  - Aviso (`VentanaEspera`): ventana propia en un hilo de interfaz aparte, sin foco ni botones, que pertenece a la ventana de ProConta que está delante (se centra sobre ella y se esconde con ella); si ProConta no está delante, va centrada en la pantalla y encima de todo.
  - Registro (`RegistroEsperas`): `Documentos\ProContaVF\Registro de esperas\esperas-aaaa-mm.csv`, punto y coma, UTF-8 con BOM y coma decimal para abrirlo en Excel; columnas «Fecha y hora;Pantalla;Qué hacía;Segundos». Si el fichero está abierto en Excel, las líneas esperan en memoria y se escriben en la siguiente espera.
  - Lo que no detecta: las esperas en que la ventana sigue respondiendo (trabajos ya hechos en segundo plano, con su propia barra de «Cargando»); no congelan el programa.
- 2026-12-11 21:00 · Fase 1 validada por el propietario («Probado. Funciona.», 20:57; «Ya puedes fusionar», 20:59).
- 2026-12-11 21:00 · El vigilante no ve las esperas de validar facturas ni de generar programadas: casi todo su tiempo es la respuesta de la AEAT (VeriFactu), los PDF y los correos, que corren en segundo plano con la ventana respondiendo (el registro del propietario solo anotó 2,8 s de «Emitir igualmente» y nada de validar). Fase 2 redefinida con el propietario: esos procesos sacan el aviso ellos mismos, a los 0,5 s (no a los 2 s, para no parpadear en lo que acaba enseguida), y le pasan el paso, el contador y la barra de progreso; sin contador, queda la barra indeterminada. Procesos: validar facturas (una o varias), generar programadas, enviar y reenviar a VeriFactu, envío de facturas por correo y contabilizar líneas N43. Sigue sin Cancelar y sin bloquear la ventana. Maqueta antes de programar.
- 2026-12-11 21:02 · Maqueta v2 (fase 2), mismo fichero y artifact que la v1: casos validar varias facturas («Factura 3 de 10 · F-2026-0143», paso «Esperando respuesta de la AEAT», barra que se llena), validar una factura (sin contador, barra que va y viene), generar programadas (crear, AEAT, PDF), enviar por correo y contabilizar líneas N43; el genérico de la fase 1 se queda igual. Preguntas abiertas: textos, si el correo que sigue a validar o generar va en el mismo aviso o en uno propio, y si estos procesos se anotan en el registro.

- 2026-12-11 21:20 · Maqueta v2 aceptada por el propietario (21:03): textos de cada caso; el envío por correo que sigue a validar o generar va en el mismo aviso; estos procesos también se anotan en el registro de esperas con el número de elementos.
- 2026-12-11 21:20 · Fase 2 programada:
  - `ProcesoEspera` (`VigilanteEsperas.Proceso`): el proceso dice título, total y unidad, y va pasando el elemento y el paso. El aviso sale a los 0,5 s; con total, «Factura 3 de 10 · F-2026-0143», el paso debajo y la barra llena en proporción; sin total, el paso y la barra que va y viene. Un proceso dentro de otro (el correo tras generar) cambia el texto del mismo aviso. Un diálogo modal abierto encima (resumen, compositor, preguntas) lo esconde, y ese tiempo no cuenta en el registro. Si la ventana se congela dentro de un proceso, sigue su aviso y no se anota aparte.
  - Dónde: Facturas (validar y «Enviar a VeriFactu») y la ficha de la factura (validar y reenviar a la AEAT); Facturas programadas (generar vencidas y seleccionadas, con el envío por correo que sigue); el envío de correos en lote; Líneas N43 (contabilizar). Generar programadas y contabilizar líneas N43 informan del avance desde su servicio con un parámetro opcional.
  - Registro: «Qué hacía» es el proceso con el número de elementos («Validar facturas (10)»).
- 2026-12-12 08:40 · Fase 2 validada por el propietario («Ok, fusiona y pasa a producción», 08:39).

## Requirements
- 2026-12-11 16:47 · Hay pantallas (por ejemplo, modelos tributarios, facturas pendientes, etc.) y procesos (contabilizar varias líneas N43, generar facturas programadas, etc.) que tardan más de dos segundos. Valorar la posibilidad de una splash screen que informe de lo que está haciendo el programa en el tiempo de espera.
- 2026-12-11 16:47 · Quizá lo más complicado es detectar todos los puntos del programa donde hay retrasos de más de dos segundos.
- 2026-12-11 19:27 · answer: ¿enfoque en dos fases, vigilante y registro primero y mensajes concretos después? → Ok
- 2026-12-11 19:27 · answer: ¿botón Cancelar en el aviso? → Ok (sin Cancelar en la fase 1)
- 2026-12-11 19:27 · answer: ¿dónde se guarda el registro de esperas? → Ok, sería una especie de LOG (fichero en el equipo)
- 2026-12-11 19:31 · answer: ¿aspecto del aviso, umbral de 2 s y columnas del registro? → Ok, perfecto
- 2026-12-11 20:57 · Probado. Funciona. En otras pantallas (generar facturas programadas, validar facturas...) no aparece el splash
- 2026-12-11 20:59 · Ok, si el splash se genera 'voluntariamente', no hace falta esperar 2 segundos, no ? Y quizá el invocador del splash puede alimentarlo con información de progreso.
- 2026-12-11 20:59 · answer: ¿el aviso voluntario sale a los 0,5 s o al instante? → Ok, 0,5 segundos
- 2026-12-11 20:59 · answer: ¿fase 1 validada y se fusiona? → Ya puedes fusionar y vamos a por la fase 2
- 2026-12-11 21:03 · answer: ¿textos de cada caso de la maqueta v2? → Ok
- 2026-12-11 21:03 · answer: ¿el correo que sigue a validar o generar, en el mismo aviso o en uno propio? → El mismo aviso
- 2026-12-11 21:03 · answer: ¿se anotan estos procesos en el registro de esperas? → Ok
- 2026-12-12 08:39 · Ok, fusiona y pasa a producción

**Aceptación (fase 1):** abrir Modelos tributarios (unos 5 s) muestra el aviso genérico pasados 2 s, con la animación moviéndose y los segundos contando, y se cierra al abrirse la pantalla; una acción rápida no lo muestra; cada espera de más de 2 s deja una línea en el CSV del mes con fecha y hora, pantalla, acción y segundos.

**Aceptación (fase 2):** validar varias facturas en Facturas saca el aviso a los 0,5 s con «Factura n de N · número», el paso y la barra que se llena, y se cierra antes del resumen; validar una factura en su ficha lo saca sin contador; generar programadas lo saca con «Programada n de N» y, si alguna se envía por correo, el mismo aviso pasa a «Correo n de N»; contabilizar varias líneas N43 lo saca con «Línea n de N»; lo que acaba antes de 0,5 s no lo saca; cada uno de estos procesos de más de 2 s deja su línea en el CSV con el número de elementos.
