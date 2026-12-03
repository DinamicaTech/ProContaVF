---
title: Implantación
depends_on: []
threads:
  - 2026-10-28 12:30 · Carga de requisitos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GRNMH95h9tnQp4dmEPHmw1w
---
## Summary
Carga inicial de datos de negocio: migración única desde el ERP actual e importación reutilizable de ContaSol. No confundir con datos/esquema, que evoluciona estructuras.
El hijo proceso-de-paso-a-produccion (borrador) organiza las tareas y validaciones del arranque en producción.

## Decisions
- 2026-10-28 13:30 · Creado en la carga inicial de requisitos.
- 2026-11-16 09:45 · Nuevo hijo implantacion/proceso-de-paso-a-produccion para el paso a producción; este fichero no se mueve a implantacion/README.md (acordado con el propietario).
- 2026-12-03 14:26 · Mensajes de error del área revisados (usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida, rama claude/project-thread-qrxf8s, pendiente de validar): Importación de ContaSol y migración del ERP: las incidencias de parada ya no llevan el texto técnico (va al valor original de la incidencia); abrir la BD del ERP y las direcciones vacías dicen causa y qué hacer. Solo cambian los textos y cómo se enseñan; sin cambio de esquema ni de comportamiento.

## Requirements
- 2026-10-28 12:28 · From sources/01_ESPECIFICACION_FUNCIONAL.docx § 2 RF-GEN-05: dos migraciones distintas: ERP única y ContaSol reutilizable
- 2026-12-03 14:26 · Derived from usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida: los mensajes de error del área dicen por qué pasa y cómo resolverlo y se enseñan con el aviso común
