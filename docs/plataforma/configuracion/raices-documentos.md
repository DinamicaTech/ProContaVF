---
title: Raíces de las rutas de documentos
depends_on: [architecture, organizacion, documentos, datos/esquema]
threads:
  - 2026-12-21 11:05 · Decidir cómo trabajar en dos puestos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GVKzn6m9867pvaG4A7ak2bQ
  - 2026-12-21 11:53 · Compartir rutas de documentos entre equipos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GQnRsCYMmVFksHgQiLFCtZY
---
## Summary
Para que el segundo puesto encuentre los ficheros, las rutas de documentos que guarda la BD cuelgan de dos raíces: la carpeta de documentos de ProConta (`Sociedades.RutaDocumentos`, Parámetros y tablas › Empresas) y la carpeta del NAS (`Configuracion.RutaNas`, Configuración general › Carpetas de documentos). Una ruta bajo la carpeta de documentos se guarda relativa, como ya se hacía; bajo el NAS se guarda como `%NAS%\…`; una absoluta antigua bajo la carpeta de documentos que no podía ser relativa, como `%DOCUMENTOS%\…`; fuera de las dos se queda absoluta. Cada equipo puede situar las raíces en Configuración › «Carpetas en este equipo…» (con «Examinar…»), que se guarda solo en su `configuracion.json` junto al valor de la BD al que sustituye; vacío, o si la BD abierta tiene otra raíz (copia de pruebas), vale la de la BD, así que el equipo del propietario no cambia. Una pieza común (`RaicesFicheros`) completa y guarda las rutas en compras, Mayor, bancos N43, facturación (PDF, logo, remesas), correo, modelos y gestor documental; las ventanas de mantenimiento marcan con `ConRaiz` los campos de ruta. La migración del esquema 129 añade `Configuracion.RutaNas`, la deduce de las carpetas de facturas de compra absolutas (lo anterior a `\<año>\Proveedores`), convierte las rutas absolutas de 10 columnas y, al acabar «Actualizar ahora», enseña las que no cuelgan de ninguna raíz y las deja en `rutas-fuera-de-raices-<fecha>.txt` junto a la BD. El refresco de la copia de pruebas no cambia.
**Aceptación:** con el segundo puesto apuntando sus raíces a rutas de red, Líneas N43 (carpeta de bancos), el Mayor (Ver la factura) y Facturas pendientes desde el banco abren sus ficheros; en el equipo del propietario todo sigue igual sin tocar su configuración.

## Decisions
- 2026-12-21 11:05 · Creado como borrador en el hilo «Decidir cómo trabajar en dos puestos» (architecture 2026-12-21 11:05). Alternativa provisional mientras no se programe: enlaces simbólicos en el segundo puesto.

- 2026-12-21 11:53 · Diseño aprobado por el propietario («Ok, adelante», 11:37): dos raíces, marcas `%NAS%` y `%DOCUMENTOS%`, ventana «Carpetas en este equipo» con valor local que solo vale mientras la BD tenga la raíz a la que sustituye (así una copia de pruebas nunca abre ficheros de producción por la configuración local), conversión en la migración con lista de rutas fuera de raíces.
- 2026-12-21 11:53 · Cambio sobre lo planteado: la carpeta del NAS va en Configuración general (`Configuracion.RutaNas`, una por BD) y no en Empresas, porque el NAS es uno para todas las sociedades; y la migración la deduce sola de las carpetas de compras en vez de ofrecer la conversión al guardarla. Si hay varias carpetas de documentos distintas entre sociedades, no convierte las `%DOCUMENTOS%` y avisa. Esquema 129 (datos/esquema).
- 2026-12-21 12:58 · Decisión del propietario: la migración recoloca en `%NAS%\<año>\…` las rutas antiguas que no cuelgan de ninguna raíz (p. ej. D:\SynologyBox\<año>\… sin «SynologyDrive») cuando el mismo fichero existe en la carpeta del NAS a partir de la carpeta del año; las demás siguen en la lista de avisos. Con la copia de producción del 17/12: 370 rutas convertidas y 126 avisadas antes de este arreglo, de las que 110 existen en el NAS.
- 2026-12-21 13:26 · Validado por el propietario («Ok, funciona», probado con la copia de producción del 17/12).

## Requirements
- 2026-12-21 10:50 · Bueno, podemos pasar las rutas de los documentos a relativas y la configuración local indicar la raíz de esas relativas, no ?
- 2026-12-21 11:05 · draft: Guardar en la BD las rutas de documentos relativas a dos raíces (carpeta de documentos de ProConta y NAS), que cada equipo puede situar en su configuración local, con una migración que convierta las rutas absolutas existentes y avise de las que no cuelgan de ninguna raíz.
