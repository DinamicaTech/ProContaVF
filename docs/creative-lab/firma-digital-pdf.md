---
title: Firma digital PDF
depends_on: [contabilidad/modelos-tributarios/certificados, facturacion/contratos/certificado-empadronamiento, contabilidad/modelos-tributarios/presentacion/aviso-certificado]
status: idea
threads:
  - 2026-12-27 20:30 · Valorar firma digital de certificados PDF | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GX64zrRS49QEBwJ2HdLcK1k
---
## Summary
Valorar si ProContaVF firma electrónicamente, con el certificado digital de la sociedad, los certificados en PDF que lo piden (p. ej. el de empadronamiento cuando se presenta por sede electrónica, o un certificado de retenciones que el tercero sube a otra administración), en lugar de firmarlos a mano o con AutoFirma fuera del programa.
Reabre la decisión «sin firma electrónica» de Contabilidad › Certificados (2026-12-13) y del certificado de empadronamiento (2026-12-27).
**Valoración (2026-12-27):** es viable y de impacto acotado. ProContaVF ya lee el certificado del almacén de Windows para presentar a la AEAT y para VeriFactu, así que la firma usaría el mismo, sin pedir otro. Lo que falta es una librería que escriba la firma dentro del PDF (PdfPig, la que hay, solo lee). Ninguna norma obliga a firmar electrónicamente los certificados de retenciones; la firma sirve cuando el documento se va a presentar por medios electrónicos o el tercero la pide. **Decidido (2026-12-27):** se firmarían las retenciones del trabajo, profesionales, dividendos y alquileres, y el certificado de alquiler para el empadronamiento; dentro de ProContaVF con PDFsharp (librería nueva, tras validarla en VALIDe; AutoFirma como plan B), con el certificado de la presentación a la AEAT, al generar el definitivo si se activa en Parámetros (nunca los borradores) y con una acción «Firmar» para los ya generados. Sigue siendo una idea hasta que el propietario la pase a borrador o a ejecución; al salir irá a contabilidad/modelos-tributarios/certificados.

## Decisions
- 2026-12-27 20:30 · Creado como idea en el laboratorio, a petición del propietario. No se construye nada mientras sea una idea.
- 2026-12-27 20:30 · Opciones técnicas estudiadas: (a) firmar dentro de ProContaVF con PDFsharp, de licencia MIT, que desde la versión 6.2 firma con un X509Certificate2 (firma CMS; falta comprobar que la valida VALIDe como PAdES y la licencia de la 6.5 en adelante); (b) llamar a AutoFirma instalada en el equipo, por su línea de comandos (`sign -format pades -store windows`), sin librería nueva pero con una dependencia de un programa externo; (c) librerías comerciales o AGPL (iText, Syncfusion, Aspose), descartadas por licencia y coste. La firma va en el recuadro de firma que ya llevan los documentos, y un PDF firmado no se puede retocar después: volver a generarlo crea una versión nueva y la firma otra vez.
- 2026-12-27 20:36 · Respuestas del propietario a las cuatro preguntas: la opción recomendada en todas; el certificado de empadronamiento entra. PDFsharp queda aceptada como dependencia nueva para cuando se programe.

## Requirements
- 2026-12-27 20:23 · idea: Algunos certificados en PDF requieren firma electrónica (mediante certificado digital). Valorar la opción de firmarlos directamente desde ProContaVF, con el certificado digital de la sociedad.
- 2026-12-27 20:30 · [answered 2026-12-27 20:36] question: ¿Qué documentos se firman? Opciones: (a) los que certifican algo en nombre de la sociedad: retenciones del trabajo, profesionales, dividendos y alquileres, y empadronamiento; no la relación de facturas de los inquilinos ni las operaciones del 347, que no son certificados; (b) todos los de Contabilidad › Certificados; (c) además, cualquier PDF del gestor documental con una acción «Firmar». Recomendación: (a).
- 2026-12-27 20:30 · [answered 2026-12-27 20:36] question: ¿Cómo se firma? Opciones: (a) dentro de ProContaVF con PDFsharp (librería nueva, MIT), tras una prueba que la valide en VALIDe; (b) llamando a AutoFirma, que tendría que estar instalada en el equipo; (c) no se firma desde ProContaVF y se sigue con AutoFirma a mano. Recomendación: (a), con (b) como plan B si la prueba falla.
- 2026-12-27 20:30 · [answered 2026-12-27 20:36] question: ¿Con qué certificado? Opciones: (a) el mismo de la presentación a la AEAT (representante de la sociedad), que ya vigila la etiqueta del certificado en Inicio; (b) uno propio para firmar, elegido en Parámetros. Recomendación: (a).
- 2026-12-27 20:30 · [answered 2026-12-27 20:36] question: ¿Cuándo se firma? Opciones: (a) al generar el definitivo, si una casilla de Parámetros lo activa (los borradores nunca se firman); (b) solo con una acción «Firmar» en el menú contextual de Certificados; (c) las dos. Recomendación: (a), y la acción «Firmar» para los ya generados.
- 2026-12-27 20:36 · 1) Ok, pero incluyendo el certificado de alquiler para el empadronamiento
- 2026-12-27 20:36 · answer: qué documentos se firman → (a) los que certifican en nombre de la sociedad: retenciones del trabajo, profesionales, dividendos y alquileres, y el certificado de alquiler para el empadronamiento.
- 2026-12-27 20:36 · answer: cómo se firma → (a) dentro de ProContaVF con PDFsharp, tras una prueba que la valide en VALIDe; AutoFirma como plan B.
- 2026-12-27 20:36 · answer: con qué certificado → (a) el mismo de la presentación a la AEAT.
- 2026-12-27 20:36 · answer: cuándo se firma → (a) al generar el definitivo si una casilla de Parámetros lo activa, sin firmar nunca los borradores, y una acción «Firmar» para los ya generados.
