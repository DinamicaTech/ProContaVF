---
title: Splash screen
depends_on: []
status: draft
threads:
  - 2026-12-11 19:30 · Avisar de lo que hace el programa en esperas largas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVnAkU8J79eCEoTbbmwpb83
mockups:
  - 2026-12-11 19:30 · Aviso de espera | https://claude.ai/artifact/W4nqWRrat5bEyofX1Wv4U4 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVnAkU8J79eCEoTbbmwpb83 | mockups/aviso-espera.png
---
## Summary
Aviso de espera: cuando una pantalla o un proceso tarda más de 2 segundos, una ventanita centrada sobre ProConta dice qué está haciendo el programa y cuánto lleva, y se cierra sola al terminar. Va en su propio hilo de interfaz para que se mueva aunque la ventana principal esté ocupada (la lectura de Access bloquea la ventana).
Fase 1: un vigilante detecta cualquier espera de más de 2 s, saca el aviso genérico («Trabajando en <pantalla>…») y la anota en un registro de esperas (CSV mensual en Documentos\ProContaVF\Registro de esperas). Fase 2: con lo que diga el registro, mensajes concretos con contador o pasos en los puntos lentos.
Estado: maqueta v1 pendiente de validar por el propietario; nada programado aún.

## Decisions
- 2026-12-11 19:30 · Enfoque acordado con el propietario (respuestas 19:27 a la propuesta del hilo): dos fases. Fase 1, aviso común y vigilante que detecta cualquier espera de más de 2 s y la anota; fase 2, mensajes concretos («X de Y», pasos) en los puntos que señale el registro, y propuestas aparte donde la lentitud se arregle barata. Sin botón Cancelar en la fase 1 (cortar a medias una contabilización es arriesgado). El registro de esperas es un fichero en el equipo, sin tocar la BD.
- 2026-12-11 19:30 · El aviso es una ventana propia en un hilo de interfaz aparte: las lecturas de Access (OleDb) son síncronas aunque se llamen con await, así que la ventana principal no se repinta mientras esperan y un aviso dentro de ella se quedaría congelado (como hoy la barra de «Cargando» de VistaEstado).
- 2026-12-11 19:30 · Maqueta v1: `sources/maquetas/AvisoEspera/proconta-aviso-espera.html`, artifact https://claude.ai/artifact/W4nqWRrat5bEyofX1Wv4U4. Tres casos: A genérico del vigilante (fase 1), B proceso con contador y barra (contabilizar líneas N43, generar programadas), C cálculo por pasos (modelos tributarios). Aviso blanco centrado sin oscurecer la ventana de detrás, sin botones, con los segundos que lleva. Registro CSV con fecha y hora, pantalla, qué hacía y segundos.

## Requirements
- 2026-12-11 16:47 · Hay pantallas (por ejemplo, modelos tributarios, facturas pendientes, etc.) y procesos (contabilizar varias líneas N43, generar facturas programadas, etc.) que tardan más de dos segundos. Valorar la posibilidad de una splash screen que informe de lo que está haciendo el programa en el tiempo de espera.
- 2026-12-11 16:47 · Quizá lo más complicado es detectar todos los puntos del programa donde hay retrasos de más de dos segundos.
- 2026-12-11 19:27 · answer: ¿enfoque en dos fases, vigilante y registro primero y mensajes concretos después? → Ok
- 2026-12-11 19:27 · answer: ¿botón Cancelar en el aviso? → Ok (sin Cancelar en la fase 1)
- 2026-12-11 19:27 · answer: ¿dónde se guarda el registro de esperas? → Ok, sería una especie de LOG (fichero en el equipo)

**Aceptación (fase 1):** abrir Modelos tributarios (unos 5 s) muestra el aviso genérico pasados 2 s, con la animación moviéndose y los segundos contando, y se cierra al abrirse la pantalla; una acción rápida no lo muestra; cada espera de más de 2 s deja una línea en el CSV del mes con fecha y hora, pantalla, acción y segundos.
