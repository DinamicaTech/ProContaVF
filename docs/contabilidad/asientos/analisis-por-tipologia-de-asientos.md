---
title: Análisis por tipología de asientos
depends_on: [contabilidad/pantalla-de-asientos, contabilidad/plantillas-asiento, facturacion/factura-venta, norma43/conciliacion, implantacion/importador-contasol, implantacion/migracion-erp]
status: draft
threads:
  - 2026-12-04 18:05 · Revisar asientos por tipología | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6sqGb2nkUi9p228iSzj73r
mockups:
  - 2026-12-04 17:55 · Tipologías de asientos | https://claude.ai/artifact/UzMN8V4em9qfFuemA71T58 | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6sqGb2nkUi9p228iSzj73r | mockups/tipologias-asientos.png
---
## Summary
Pantalla para revisar el funcionamiento de los asientos con el mínimo de asientos: agrupa los asientos «iguales» en formas (misma tipología y mismos apuntes por lado y cuenta, no subcuenta) y enseña un asiento de muestra de cada forma con su tipología («Factura de compra nacional con IVA», «Factura de alquiler de vivienda sin IVA»…).
Señala las tipologías que han dado más de una forma y contrasta lo que genera ProConta con lo importado de ContaSol para la misma tipología. Marcar una forma como revisada da por buenos sus asientos y los que vengan con esa forma; una forma que aparece después sale como «Forma nueva».
Maqueta v3: `sources/maquetas/TipologiasAsientos/proconta-tipologias-asientos.html`. Maqueta aprobada; pendiente programarla (caso b).
**Aceptación:** con una copia de la BD de pruebas, dos facturas de compra nacionales con IVA iguales quedan en la misma forma y una con un apunte más en otra forma de la misma tipología, marcada como «con varias formas»; dos tipos de IVA dan otra forma y una remesa de 5 o de 15 recibos, la misma; los asientos de ContaSol enlazados con su factura se clasifican en la misma tipología y se ve si su forma coincide; una forma marcada como revisada sigue revisada al recalcular y una forma nueva aparece como «Forma nueva».

## Decisions
- 2026-12-04 18:05 · Creado a petición del propietario como hijo de contabilidad/asientos (que pasa a ser carpeta, `asientos/README.md`).
- 2026-12-04 18:05 · Forma de un asiento = programa que lo generó (ProConta o ContaSol) + tipología + firma. La firma es el lado y la cuenta de cada apunte, contando cada apunte (dos tipos de IVA son otra forma). Cuenta por defecto: 4 cifras, con los grupos 2, 6 y 7 comparados por grupo (una compra a la 6280 y otra a la 6290 son la misma forma); se puede cambiar a 4 o 3 cifras en la pantalla (propietario 18:02, «1. Ok», «3»).
- 2026-12-04 18:05 · Misma firma con distinta tipología son formas distintas (propietario 18:02, «Son de tipo distinto»): una compra en prorrata y una 100 % deducible se calculan distinto.
- 2026-12-04 18:05 · Tipología: de los datos del documento de origen (factura de compra: operación, ISP, retención y su clase, suplidos, bien de inversión, deducción de la actividad; factura de venta: actividad, exenta, retención, suplidos, rectificativa; línea N43 y su recibo de remesa; nómina; proceso por su motor; manual por su plantilla). La remesa explotada da un asiento por recibo (D 572 / H 430), así que cualquier remesa es la misma forma.
- 2026-12-04 18:05 · Los asientos importados de ContaSol entran por defecto (propietario 18:02: «justo son importantes para poder contrastar lo que ha generado ProConta con lo que había antes»): su tipología sale de la factura o la línea N43 del ERP enlazada y, si no tienen documento, se deduce de las cuentas. Vista «Distintas de ContaSol» y contraste en la ficha con el asiento de muestra del otro programa. Filtro «Generado por».
- 2026-12-04 18:05 · La revisión de una forma se guarda (propietario 18:02, «5. Ok»): tabla nueva con la forma, quién y cuándo la revisó o la marcó para revisar con nota (contabilidad/asientos). Revisada la forma, sus asientos y los futuros de la misma forma quedan revisados; una forma que no existía al revisar su tipología sale como «Forma nueva». Menú contextual sobre la forma: marcar como revisada (F4), para revisar…, quitar la marca, otra muestra, comparar formas, contrastar con ContaSol, ver los asientos en la pantalla Asientos, ver el asiento y su documento, copiar la firma.
- 2026-12-04 18:12 · Los apuntes de ajuste de redondeo no cuentan en la firma (propietario 18:11): los de tipo AjusteRedondeo y, en los importados sin ese tipo, los de las cuentas de redondeo de la sociedad (ConfiguracionesContables.CuentaGastosRedondeo/CuentaIngresosRedondeo, p. ej. 6590001) de hasta 1,00 € en asientos con otros apuntes. No se quitan en los asientos de Céntimos residuales, donde son el apunte principal.
- 2026-12-04 18:12 · Maqueta v3 aprobada (propietario 18:11, «Ok, está perfecto»): https://claude.ai/artifact/UzMN8V4em9qfFuemA71T58.
- 2026-12-04 18:05 · Fusión: caso (b), espera la validación del propietario (pantalla y tabla nuevas).

## Requirements
- 2026-12-04 17:51 · Cara a revisar el funcionamiento de los asientos contables, necesito una pantalla en la que aparezca un asiento de cada tipología (factura de compra nacional, factura de compra importación, factura de compra con retención, ..., factura de venta con IVA, factura de venta sin IVA, factura con retención. ..., nómina, liquidación de IVA, reparto dividendos, etc.).
- 2026-12-04 17:51 · Al final se trata de agrupar asientos 'iguales' y mostrar uno de ellos para revisarlo. Por asiento igual, entendemos el mismo tipo de apuntes contra las mismas cuentas (no subcuentas contables).
- 2026-12-04 17:51 · Si, por ejemplo, dos facturas de compra nacionales con IVA ha generado, por lo que sea, asientos diferentes (por ejemplo, diferente número de apuntes), pertenecerán a dos grupos diferentes.
- 2026-12-04 17:51 · El objetivo es poder revisar que los asientos se estén generando correctamente minimizando el número de asientos a revisar (se supone que si un asiento de un tipo es correcto, automáticamente, el resto de ese tipo lo son).
- 2026-12-04 17:51 · En la pantalla debería aparecer no solo la descripción del asiento si no también su tipología ('Factura de compra nacional con inversión de sujeto pasivo', 'Factura de alquiler sin IVA' ....)
- 2026-12-04 17:51 · Primero una maqueta y sobre eso trabajamos
- 2026-12-04 18:02 · answer: ¿qué es la misma cuenta? → cuenta de 4 cifras con gastos, ingresos e inversión por grupo («Ok»)
- 2026-12-04 18:02 · answer: ¿misma firma y distinta tipología, mismo grupo? → Son de tipo distinto
- 2026-12-04 18:02 · Dos tipos de IVA sería otro grupo. Creo que una remesa de 5 o 15 recibos generan el mismo tipo de asiento con el mismo número de apuntes (2)
- 2026-12-04 18:02 · answer: ¿ContaSol fuera por defecto? → No, justo son importantes para poder contrastar lo que ha generado ProConta con lo que había antes en la contabilidad.
- 2026-12-04 18:02 · answer: ¿guardar la revisión de una forma? → Ok
- 2026-12-04 18:11 · Ok, está perfecto.
- 2026-12-04 18:11 · Lo único es que encontrarás apuntes contra la 6590001 (ajuste de redondeo) que realmente no debería crear otro grupo.
