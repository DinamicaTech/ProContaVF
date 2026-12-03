---
title: Mensajes de error que no lleven a callejón sin salida
depends_on: [datos/persistencia, plataforma/registro-errores, facturacion/factura-venta]
status: draft
threads:
  - 2026-12-03 08:40 · Hacer útiles los mensajes de error | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6Y8uvJAmoGhUGrTL6Q33Fw
---
## Summary
Todo error que ve el operador dice qué ha pasado, por qué y qué hacer para resolverlo, y cuando se puede ofrece la solución; ninguno lo deja sin salida. Concreta en ProConta la regla CVP «No dead ends in errors» con la regla de proyecto «Mensajes de error» (global-rules).
Se propaga en dos pasos: primero lo central (el traductor de errores de la BD, el registro de los que no se saben traducir, un único aviso de errores para todas las pantallas y una prueba que vigila los errores sin «qué hacer»); después, la revisión por áreas con la lista que saca esa prueba, en hilos aparte.
En curso en el hilo «Hacer útiles los mensajes de error»: lo central y el contraejemplo (guardar un borrador de factura sin descripción).

## Decisions
- 2026-12-03 08:40 · Nodo creado como hijo de usabilidad (que pasa a carpeta, `usabilidad/README.md`), con el desglose aceptado por el propietario (08:39):
  - La regla de proyecto «Mensajes de error» va en global-rules y concreta la regla CVP «No dead ends in errors».
  - Lo central se hace en este hilo: el traductor de errores de Access reconoce también campo obligatorio vacío, texto demasiado largo, valor no válido y regla de validación, y nombra el campo (datos/persistencia); el error de BD sin traducción se guarda en el registro de errores (plataforma/registro-errores); un único aviso de errores para todas las pantallas enseña siempre causa, qué hacer y «Copiar detalle» (plataforma/ui-base); el borrador de factura se guarda con la «Descripción general» vacía (facturacion/factura-venta); una prueba automática impide añadir errores sin «qué hacer» y saca la lista de los que hoy no lo tienen.
  - No se revisa nodo a nodo leyendo mensajes como primer paso (unos 800 errores definidos y unos 335 sitios que enseñan el texto técnico, en unos 30 módulos): la revisión por áreas se hace después con la lista de la prueba, en hilos aparte que abre el propietario, empezando por lo de uso diario (Facturas, Compras, Líneas N43, Diario).
  - Fusión: caso b, espera la validación del propietario.

## Requirements
- 2026-12-03 07:55 · Los mensajes de error tienen que ser explicativos y ofreciendo suficiente información al usuario para saber cómo resolverlo. El contra-ejemplo es este mensaje que no me deja guardar un borrador de factura por no tener descripción.
- 2026-12-03 07:55 · No sé cómo hay que propagar esta directiva. ¿Cada nodo revisar los mensajes de error que muestra?
- 2026-12-03 07:55 · Y añadir una directiva de proyecto para que nuevos hilos sigan esta directriz.
- 2026-12-03 08:39 · answer: ¿confirmas el desglose y el texto de la regla? → Ok al desglose
- 2026-12-03 08:39 · answer: ¿el arreglo del borrador lo hago aquí o lo lleva el hilo «Dar de baja o vender un activo»? → Aquí
