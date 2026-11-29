---
title: Usabilidad
depends_on: []
threads:
  - 2026-11-29 09:36 · Crear el nodo de usabilidad | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GHe8xHjEg5C9poabFfre1z1
---
## Summary
Mejoras de usabilidad de ProConta, tanto transversales (comunes a todas las pantallas: navegación, teclado, selección, mensajes, tamaño de campos) como de pantallas concretas. Recoge las peticiones, las prioriza y sigue su estado.
Lo transversal se resuelve aquí, apoyándose en la base visual (`plataforma/ui-base`) y en el criterio de UI de las reglas globales (menú contextual solo para acciones sobre los seleccionados, acciones generales en la cabecera, Guardar y Cancelar al pie, selección múltiple por casilla); lo específico de una pantalla se deriva al nodo de esa pantalla.
Aún no tiene mejoras recogidas; cada petición de mejora abre su hilo desde este nodo.

## Decisions
- 2026-11-29 09:35 · Nodo creado en la raíz a petición del propietario (opción 1 del hilo «Crear el nodo de usabilidad»), en lugar de `plataforma/usabilidad` o de llevarlo en `plataforma/ui-base`. Reparto: las mejoras transversales se hacen desde este nodo; las de una pantalla concreta se anotan en el nodo de esa pantalla con una línea «Derived from usabilidad: …», para que cada pantalla conserve en un solo sitio todo lo suyo.
- 2026-11-29 09:48 · Validado por el propietario: el nodo deja de ser borrador.

## Requirements
- 2026-11-29 09:34 · Este nodo gestionará todas las mejoras transversales o específicas de usabilidad de ProConta
- 2026-11-29 09:48 · Ya puedes quitar el 'Draft' del nodo de usabilidad
