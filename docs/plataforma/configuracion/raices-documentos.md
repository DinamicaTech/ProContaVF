---
title: Raíces de las rutas de documentos
depends_on: [architecture, organizacion, documentos, datos/esquema]
status: draft
threads:
  - 2026-12-21 11:05 · Decidir cómo trabajar en dos puestos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVKzn6m9867pvaG4A7ak2bQ
---
## Summary
Pendiente. Para que el segundo puesto encuentre los ficheros, las rutas de documentos que guarda la BD pasan a ser relativas a dos raíces: la carpeta de documentos de ProConta (hoy `Sociedades.RutaDocumentos`, C:\Docs\ProConta\datos) y la del NAS (carpetas de facturas de compra de cada ejercicio, hoy D:\SynologyBox\SynologyDrive\…). Cada equipo puede indicar en su configuración local dónde ve cada raíz; si no indica nada, vale la guardada en la BD, así que el equipo del propietario no cambia. Una migración convierte a relativas las rutas absolutas que cuelgan de una raíz (unos 15 campos con rutas: PDF de compras, ficheros N43 de origen, correos guardados…; las del gestor documental y las carpetas de bancos y compras ya son relativas) y avisa de las que no. El refresco de la copia de pruebas dejaría de reescribir rutas en todas las columnas.
**Aceptación:** con el segundo puesto apuntando sus raíces a rutas de red, Líneas N43 (carpeta de bancos), el Mayor (Ver la factura) y Facturas pendientes desde el banco abren sus ficheros; en el equipo del propietario todo sigue igual sin tocar su configuración.

## Decisions
- 2026-12-21 11:05 · Creado como borrador en el hilo «Decidir cómo trabajar en dos puestos» (architecture 2026-12-21 11:05). Alternativa provisional mientras no se programe: enlaces simbólicos en el segundo puesto.

## Requirements
- 2026-12-21 10:50 · Bueno, podemos pasar las rutas de los documentos a relativas y la configuración local indicar la raíz de esas relativas, no ?
- 2026-12-21 11:05 · draft: Guardar en la BD las rutas de documentos relativas a dos raíces (carpeta de documentos de ProConta y NAS), que cada equipo puede situar en su configuración local, con una migración que convierta las rutas absolutas existentes y avise de las que no cuelgan de ninguna raíz.
