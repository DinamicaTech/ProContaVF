---
title: Aviso al grabar en un mes revisado
status: draft
depends_on: [contabilidad/asientos]
---
## Summary
Pendiente, sin analizar ni programar: avisar al operador cuando graba un asiento con fecha de un mes marcado como revisado en el Cierre mensual, dejándole grabar. Hoy ese cambio ya se ve después: el mes pasa a «Cambiado tras revisar» en la pantalla Cierre mensual y en la línea de meses de Inicio, con el asiento que lo provocó. Hacer el aviso obliga a tocar el motor de asientos, que usan todas las pantallas que graban; por eso se decide si hace falta después de usar el Cierre mensual un tiempo.
**Aceptación:** al grabar, desde cualquier pantalla, un asiento con fecha de un mes revisado, el programa avisa de que el mes está revisado y deja grabar o cancelar; si se graba, el mes pasa a «Cambiado tras revisar»; en un mes sin revisar no avisa; los procesos que graban en bloque avisan una sola vez.

## Decisions
- 2026-12-28 11:10 · Creado como borrador hijo de contabilidad/procesos/cierre-mensual para guardar la parte de su entrega 2 que quedó sin hacer, y así cerrar el nodo padre como estable (ver su decisión del 2026-12-28 11:10). Se diseñó en la maqueta v1 del Cierre mensual (`sources/maquetas/CierreMensual/proconta-cierre-mensual.html`, botón «Simular un asiento en octubre (revisado)»): el aviso es informativo y no bloquea; lo que bloquea sigue siendo el trimestre con el IVA liquidado.

## Requirements
- 2026-12-28 11:10 · Derived from contabilidad/procesos/cierre-mensual: el aviso al grabar un asiento en un mes revisado, que su entrega 2 dejó pendiente de decidir.
- 2026-12-28 11:10 · draft: Avisar al grabar un asiento con fecha de un mes marcado como revisado en el Cierre mensual, sin bloquear, cuando el propietario confirme que hace falta tras usar la pantalla.
