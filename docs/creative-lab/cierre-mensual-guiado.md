---
title: Cierre mensual guiado
status: idea
depends_on: [tareas, pantalla-de-inicio, contabilidad/procesos, norma43, plataforma/automatizaciones]
threads:
  - 2026-12-26 10:55 · Proponer funcionalidades que faltan | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc
  - 2026-12-26 11:50 · Proponer el cierre mensual guiado | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GW1FnEqqYoAUGRzCe4qQQaC
mockups:
  - 2026-12-26 11:43 · Cierre mensual (v1) | https://claude.ai/artifact/F5s1FQR89bYAZi7Hse4xUT | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GW1FnEqqYoAUGRzCe4qQQaC | mockups/cierre-mensual.png
---
## Summary
Una lista de comprobación por mes que guía el cierre mensual de la contabilidad: extractos del banco importados y sin movimientos por asignar, facturas de compra del mes contabilizadas, facturas programadas emitidas, remesa cobrada y explotada, reservas facturadas, nóminas contabilizadas y avisos de salud sin pendientes del mes. Cada punto enseña si está hecho, lo que falta y un acceso a la pantalla donde se resuelve; al completarlos, el mes queda marcado como revisado.
Debatida el 2026-12-26: el propietario elige una pantalla propia «Cierre mensual» en la que el programa comprueba solo cada punto (no basta una tarea repetida en Tareas), con la maqueta v1 `sources/maquetas/CierreMensual/proconta-cierre-mensual.html` y sus propuestas confirmadas (ver Decisions). La automatización (que el agente de plataforma/automatizaciones haga el trabajo mecánico y mande un correo de resumen del cierre) queda para después, por etapas.
Sigue siendo una idea del laboratorio: sin analizar el reparto por nodos ni programar, hasta que el propietario diga de pasarla a borrador o ejecutarla.

## Decisions
- 2026-12-26 10:55 · Idea creada en el laboratorio a petición del propietario, a partir del punto 7 de la puesta al día de funcionalidades de este hilo, para debatirla antes de decidir si se hace.
- 2026-12-26 11:10 · Propuesta enviada al propietario con tres opciones: (A) una tarea mensual repetida en Tareas, que recuerda pero no comprueba; (B) una pantalla «Cierre mensual» con una rejilla de meses por puntos que el programa calcula solo, la lista de lo que falta en cada mes con acceso a la pantalla que lo resuelve, y «Marcar como revisado»; (C) la B más el agente de automatizaciones, que hace el trabajo mecánico y envía un correo de resumen del cierre. Recomendada la B y después la C por etapas, empezando por el correo de resumen, que solo lee.
- 2026-12-26 11:40 · El propietario elige la opción B y pide una maqueta.
- 2026-12-26 11:43 · Maqueta v1 (https://claude.ai/artifact/F5s1FQR89bYAZi7Hse4xUT, `sources/maquetas/CierreMensual/proconta-cierre-mensual.html`).
- 2026-12-26 11:46 · El propietario confirma las propuestas de la maqueta v1 («Ok» a las cuatro): (1) «revisado» es informativo y no bloquea: al grabar un asiento con fecha de un mes revisado el programa avisa y deja grabar, y el mes pasa a «Cambiado tras revisar» hasta que se vuelve a marcar; lo que bloquea sigue siendo el trimestre con el IVA liquidado; (2) la pantalla va en el menú Contabilidad › Cierre mensual, antes de «Fin de trimestre»; (3) sustituye a la rejilla «Estado de los periodos» de Inicio, que queda como una línea por mes con acceso a esta pantalla, sin cambiar los avisos de Salud; (4) los puntos de cada mes son los 14 de la maqueta, de momento sin más.
- 2026-12-26 11:46 · Los 14 puntos, por grupos. Bancos: extractos importados y sin huecos; movimientos bancarios con asiento; bancos cuadrados con su extracto; remesa cobrada y explotada. Compras: facturas de compra contabilizadas; facturas recurrentes de proveedores recibidas. Ventas: facturas programadas emitidas y enviadas; reservas con salida en el mes facturadas; comisiones de las plataformas compensadas. Contabilidad: nóminas y Seguridad Social contabilizadas; amortización contabilizada (solo en los meses que toca según su periodicidad); sin avisos graves de Salud con fecha en el mes. Fin de trimestre (solo en marzo, junio, septiembre y diciembre): modelos del trimestre presentados; IVA del trimestre liquidado.
- 2026-12-26 11:46 · Cada punto de un mes está hecho, falta (con el detalle de lo que falta), dado por bueno a mano con una nota (solo ese mes, con operador y fecha), en curso (el mes no ha terminado) o no toca. Un mes se puede marcar como revisado cuando ha terminado y no le falta ningún punto; la marca guarda operador y fecha y se puede quitar.

## Requirements
- 2026-12-26 10:52 · Luego abre otro nodo con el punto 7 en laboratorio de ideas para poderlo debatir.
- 2026-12-26 10:55 · idea: Un cierre mensual guiado con una lista de comprobación por mes, que diga qué falta y lleve a la pantalla donde se resuelve, y marque el mes como revisado al completarla.
- 2026-12-26 10:55 · [answered 2026-12-26 11:40] question: ¿Basta con una tarea mensual repetida en Tareas, o hace falta una pantalla propia que compruebe cada punto sola?
- 2026-12-26 10:55 · [answered 2026-12-26 11:46] question: ¿Marcar el mes como revisado debe bloquear los asientos de ese mes, o es solo informativo?
- 2026-12-26 10:55 · [answered 2026-12-26 11:46] question: ¿Qué puntos revisa hoy el propietario cada mes y en qué orden?
- 2026-12-26 11:01 · Hazme una propuesta de cómo funcionaría el cierre mensual guiado y/o automatizado
- 2026-12-26 11:40 · La B parece una buena opción. ¿Puedes preparar una maqueta?
- 2026-12-26 11:40 · answer: ¿Tarea repetida en Tareas o pantalla propia? → Pantalla propia que comprueba cada punto sola (opción B).
- 2026-12-26 11:46 · answer: ¿Revisado bloquea los asientos del mes o es informativo? → Informativo: avisa y no bloquea.
- 2026-12-26 11:46 · answer: ¿Qué puntos revisa cada mes? → Los 14 de la maqueta v1; «De momento no se me ocurren más».
- 2026-12-26 11:46 · Adelante con ello
