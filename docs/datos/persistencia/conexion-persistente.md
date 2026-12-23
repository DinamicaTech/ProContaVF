---
title: Conexión de anclaje en red
depends_on: [architecture, datos/persistencia]
threads:
  - 2026-12-21 11:05 · Decidir cómo trabajar en dos puestos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVKzn6m9867pvaG4A7ak2bQ
  - 2026-12-21 11:35 · Acelerar ProConta por red en el segundo puesto | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G4xUpZ8vT4FxfcXPaGrdxy9
---
## Summary
Medido y descartado (2026-12-21). `BaseDatosAccess` abre y cierra la conexión en cada operación (sin grupo de conexiones, para soltar el fichero) y así se queda. La medición por red en el segundo puesto (PCMARTA, BD compartida en \\ronald\ProConta) dio unos 22-24 ms por apertura por red frente a 2 ms en local; con una conexión de anclaje abierta solo baja unos 2 ms. Cada una de las tres pantallas del segundo puesto (Líneas N43, Mayor, Facturas pendientes desde el banco) abre de 4 a 11 sesiones, así que el anclaje ahorraría 10-60 ms por pantalla, que no compensan tener que soltarlo antes de lo que pide la BD en exclusiva. Lo que pesa por red son las lecturas grandes (el doble que en local); recortarlas queda en el borrador datos/persistencia/lecturas-pantallas-red.

## Decisions
- 2026-12-21 11:05 · Creado como borrador en el hilo «Decidir cómo trabajar en dos puestos» (architecture 2026-12-21 11:05). Valoración pedida por el propietario (2026-12-21 10:54): impacto bajo; se programa solo si la medición por red lo pide.
- 2026-12-21 12:02 · Medido y descartado (propietario, hilo «Acelerar ProConta por red en el segundo puesto»): no se programa la conexión de anclaje. Medición con una copia de pruebas y la misma cadena de conexión que `BaseDatosAccess`, tanda 2, medianas en ms (abrir+cerrar / 50 líneas N43 / 4.168 apuntes de una subcuenta): segundo puesto en local 2,1 / 16,3 / 21,3; por red sin anclaje 23,6 / 41,2 / 42,1; por red con anclaje 21,1 / 33,2 / 38,3. En el equipo del propietario por \\localhost el anclaje bajaba la apertura de 32 a 11 ms, pero esa ruta no pasa por una red real. Sesiones al abrir: Líneas N43 4 (7-11 desde «Ir a la línea N43»), Mayor 4-6 (6-11 desde Líneas N43), Facturas pendientes desde el banco 8. Se guarda como borrador el recorte de las lecturas grandes o repetidas (datos/persistencia/lecturas-pantallas-red). Sin cambio de código: el nodo deja de ser borrador (caso a).

## Requirements
- 2026-12-21 10:54 · Falta valorar el impacto del cuarto punto
- 2026-12-21 11:05 · draft: Medir por red la apertura de Líneas N43, Mayor y Facturas pendientes desde el banco en el segundo puesto y, si es lenta, mantener abierta una conexión de anclaje a la BD mientras el programa está en marcha, soltándola antes de las operaciones que necesitan la BD en exclusiva.
