---
title: Libro de actas
depends_on: [contabilidad/procesos/legalizacion-libros, contabilidad/procesos/aplicacion-resultado, documentos]
status: draft
threads:
  - 2026-12-13 10:46 · Generar el libro de actas | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GH9Bw6yWCc2ZZKk9h44bY1M
---
## Summary
Componer el libro de actas de la junta de cada ejercicio con las actas firmadas a lo largo del año, en el formato de legalización telemática del Registro Mercantil (`ACTASCON_001.pdf` con su huella SHA-256), para presentarlo junto al Diario y al de Inventarios antes del 30 de abril del año siguiente.
Lo genera la pantalla Legalización de libros como tercer libro, con las actas del gestor documental (tipo Acta, por la fecha de la junta) en su versión firmada.
Análisis hecho y aceptado por el propietario (2026-12-13); falta programarlo.
**Aceptación:** con dos actas del ejercicio en el gestor documental (una firmada y otra sin firmar), la pantalla genera `ACTASCON_001.pdf` con portada, índice y las dos actas en orden de fecha, folio al pie de cada página y su huella, y avisa de la que no tiene versión firmada; un acta de otro ejercicio no entra.

## Decisions
- 2026-12-13 11:05 · Creado como borrador desde contabilidad/procesos a petición del propietario (hilo «Generar el libro de actas»).
- 2026-12-13 11:05 · Marco legal (Instrucción de la DGRN de 12/02/2015, apartados séptima, octava y Anexo I; art. 18 de la Ley 14/2013): las actas de los órganos colegiados se llevan en soporte electrónico y se legalizan por vía telemática dentro de los cuatro meses siguientes al cierre del ejercicio (30 de abril con ejercicio natural); cada año se legaliza un libro con las actas del ejercicio anterior, que refleja las fechas de apertura y cierre del ejercicio; no se legalizan libros en blanco. Nombre oficial del fichero del libro de actas de la junta: `ACTASCON_NNN` (el del consejo, `ACTALCON`, no aplica con administrador único). Huella SHA-256 en base64, como el Diario. La sociedad del propietario ha legalizado el libro de actas cada año, así que no hay que recoger actas antiguas (apartado decimoquinta).
- 2026-12-13 11:05 · Presentación (propietario Q4, «suponiendo que el procedimiento es el mismo»): el mismo que el Diario y el de Inventarios (contabilidad/procesos/legalizacion-libros 2026-11-23 17:30): el programa genera el PDF y su huella, y el propietario lo sube en el mismo envío de Legalia / sede de registradores.org, que hace la solicitud, el ZIP con NOMBRES.TXT y DATOS.TXT (número de libro correlativo incluido) y la firma.
- 2026-12-13 11:05 · Actas que entran (propietario Q1 a): todas las del gestor documental de tipo Acta (`ACTA`) de la sociedad con fecha del documento (la de la junta) dentro del ejercicio, tanto las que genera el programa como las subidas a mano, en orden de fecha. Un acta sin fecha no entra y la pantalla lo avisa.
- 2026-12-13 11:05 · Firma (propietario Q2 a): de cada acta se usa su versión «Firmada»; si no la tiene, entra la última versión y la pantalla avisa de que falta la firmada (se puede generar igualmente como borrador, como los otros libros). Las actas reales del propietario son PDF firmados digitalmente por presidente y secretario; al unirlas en el libro se conserva la imagen de la firma, pero no su validez electrónica individual: la del libro la da la firma de la presentación.
- 2026-12-13 11:05 · Contenido del PDF: portada (sociedad, CIF, «Libro de actas de la Junta General», ejercicio con sus fechas de apertura y cierre, número de actas y fecha de generación), índice (nº de orden, fecha, título del acta y folio en que empieza) y cada acta con sus páginas originales; al pie de cada página, la sociedad, el libro y «Folio n de N», como el Diario (PdfPig, ya en el proyecto; sin librería nueva).
- 2026-12-13 11:05 · Dónde (propietario Q4 a): en Contabilidad › Fin de ejercicio › Legalización de libros, como tercer libro junto al Diario y al de Inventarios, en la misma carpeta de cada generación y con sus comprobaciones (actas encontradas, sin versión firmada, sin fecha).
- 2026-12-13 11:05 · Acta de la junta ordinaria (aprobación de las cuentas anuales, de la gestión del administrador y aplicación del resultado; propietario Q3 «La genera el programa»): la genera el programa, como el acta del reparto de dividendos; es una tarea propia, aparte de este libro (ver Requirements).

## Requirements
- 2026-12-13 10:46 · Generar un libro de actas. Este se compondrá de las diversas actas que se han firmado a lo largo del año. Analiza primero en qué formato y cómo se ha de presentar.
- 2026-12-13 10:59 · Q1. a
- 2026-12-13 10:59 · Q2. a
- 2026-12-13 10:59 · Q3. La genera el programa
- 2026-12-13 10:59 · Q4. a (suponiendo que el procedimiento para presentarlo es el mismo que los otros dos documentos)
- 2026-12-13 10:59 · Q5. Sí, cada año se han presentado
