---
title: Contratos
status: draft
depends_on: [facturacion/programadas, terceros/roles, correo/envio, pantalla-de-inicio]
threads:
  - 2026-10-28 12:30 · Carga de requisitos | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GRNMH95h9tnQp4dmEPHmw1w
  - 2026-10-31 16:58 · Cerrar preguntas pendientes del proyecto | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G7UyrP5eDJV4Ds6CCBozdbu
---
## Summary
Contratos de la sociedad permanente con cliente y facturación programada, continuidad entre ejercicios y revisión anual IPC/IRAV.
La revisión anual IPC/IRAV vive en la factura programada, sin depender de un contrato (maqueta v2, `sources/maquetas/RevisionIpcIrav`): cada programada guarda su índice (sin revisión, IPC o IRAV), el mes de su próxima revisión (siempre a día 1), cómo se avisa al inquilino (correo o a mano) y qué líneas se revisan. Al abrir el programa, una vez al día, se preparan las revisiones de los próximos 50 días con el último índice publicado por el INE; la pantalla Facturación › «Revisiones IPC/IRAV» y una tarjeta de Inicio las enseñan, con envío del aviso por correo y texto para avisar a mano. El incremento se aplica solo a la primera factura cuyo periodo empiece en el mes de revisión; se puede aplazar un año, aplazar un mes o modificar el porcentaje. En programación (rama claude/project-thread-1rapsk); pendiente la ficha de contratos (hijo facturacion/contratos/ficha-contratos).
**Aceptación:** aviso y aplicación idempotentes por anualidad.

## Decisions
- 2026-10-28 13:30 · Creado en la carga inicial de requisitos.
- 2026-10-31 16:54 · El inmueble del contrato es opcional, una referencia libre hasta que se formalicen los activos (activos) (resuelve RF-CON-01).
- 2026-10-31 16:54 · [replaced by 2026-12-04 19:12] Índices IPC/IRAV del INE; los incrementos reales no se activan hasta validar la fórmula con casos del propietario (resuelve P-06).
- 2026-11-15 21:10 · Recibe de contabilidad (revisión de las incidencias con la gestoría) criterio para las fianzas, sin plazo.

- 2026-12-04 19:12 · Revisión anual IPC/IRAV en la factura programada (propietario 2026-12-04 17:56 a 19:12, maqueta v2 validada para programar; sustituye en lo que toca a la decisión del 2026-10-31 16:54 sobre los índices): (1) cada programada tiene índice (sin revisión / IPC / IRAV), mes de la próxima revisión a día 1 (un año desde la firma; al aplicarse pasa al año siguiente), forma de aviso (Correo / A mano) y una marca «Revisa» por línea, marcada por defecto; los suplidos nunca se revisan; (2) sugerencia de índice: con IVA en la renta es local → IPC; exenta es piso → IPC si el cliente tiene alguna factura anterior al 26/05/2023, si no IRAV; (3) al abrir el programa, una vez al día, se preparan las revisiones cuyo mes cae en los próximos 50 días con el último índice publicado por el INE en ese momento (IPC general, variación anual; IRAV), consultado en el servicio público del INE sin claves, con valor a mano si no responde; (4) nuevo precio por línea = precio sin IVA × (1 + índice), redondeado al céntimo (AwayFromZero); si el índice es negativo, baja; en cada revisión se puede desmarcar una línea solo para esa vez; (5) la fecha de efecto es siempre el día 1 del mes de revisión y el incremento se aplica solo, sin necesitar aviso, a la primera factura cuyo periodo empiece en esa fecha o después, en la misma transacción que la genera; el aviso legal (30 días antes) lo enseña la lista como «avisar antes del»; (6) aviso por correo con plantilla editable a los emails de facturas del cliente; «A mano»: texto corto para copiar y marca opcional de avisado; (7) «Aplazar un año» (el año siguiente solo se aplica el índice de ese año), «Aplazar un mes» (reenvía el aviso; las revisiones siguientes siguen en su mes) y «Modificar incremento» (pide el %, reenvía el aviso); si el incremento ya se había aplicado, lo desaplican o lo cambian en la programada y listan las facturas ya emitidas, sin rectificativas automáticas; (8) cada revisión queda en una tabla propia, una por programada y anualidad (idempotente); (9) la migración del esquema rellena el mes de revisión de las programadas migradas desde la nota del ERP «Revisión del IPC (ERP, Referencia1): MMNOMBREDD» y la migración del ERP lo carga directamente.
- 2026-12-04 19:12 · La ficha de contratos (firma, inmueble, programada enlazada) se separa como borrador facturacion/contratos/ficha-contratos; redactar contratos nuevos lo abrirá el propietario aparte.
## Requirements
- 2026-10-28 12:28 · From sources/01_ESPECIFICACION_FUNCIONAL.docx § 9 RF-CON-01..03: contratos y revisión IPC/IRAV
- 2026-10-28 12:28 · draft: Implementar contratos y su revisión anual IPC/IRAV.
- 2026-10-28 12:28 · [answered 2026-10-31 16:54] question: RF-CON-01 ¿el inmueble es obligatorio? Activos ha pasado al laboratorio (activos). (a) opcional, referencia libre hasta que se rediseñen los activos ✅ (b) obligatorio como hoy
- 2026-10-31 16:54 · 13. a
- 2026-10-31 16:54 · answer: RF-CON-01 inmueble obligatorio → (a) opcional, referencia libre hasta que se rediseñen los activos
- 2026-10-28 12:28 · [answered 2026-10-31 16:54] question: P-06 ¿fuente oficial y fórmula del IPC/IRAV? (a) INE, validar antes de activar incrementos reales ✅
- 2026-10-31 16:54 · 14. a
- 2026-10-31 16:54 · answer: P-06 fuente IPC/IRAV → (a) INE, validar antes de activar incrementos reales
- 2026-11-15 21:10 · Derived from contabilidad: cada fianza se sigue por contrato (recibida, depositada en el organismo, asumida del vendedor, devuelta o retenida, y su subcuenta), separada de la renta y con una sola subcuenta por concepto.
- 2026-12-04 17:56 · Cada contrato tiene su propia fecha de revisión (es un año desde la firma del contrato)
- 2026-12-04 18:24 · a, pero que empiece a avisar 50 días antes ya que por ley hay que avisar con una antelación mínima de 30 días antes de aplicar el cambio.
- 2026-12-04 18:24 · Por defecto todas, pero poder desmarcar alguna línea puntualmente
- 2026-12-04 18:24 · El último publicado en el momento de lanzar el aviso. Ok con la consulta al INE.
- 2026-12-04 18:24 · Sí, si es negativo, se baja
- 2026-12-04 18:24 · Todos los contratos firmados a partir del 26 de Mayo del 2023 (de pisos, los locales siguen por IPC) funcionan por IRAV. Para saber si un inquilino tiene que pagar IPC o IRAV, solo hay que mirar si tiene alguna factura anterior a esa fecha.
- 2026-12-04 18:24 · Será útil una opción de 'Aplazar un año incremento IPC/IRAV' en una factura programada, que lo postergará un año (es lo que nos toca hacer hasta que anulen en enero el decreto de la vivienda que bloquea los incrementos de precio). Si ya se había aplicado el incremento a la factura programada, desaplicarlo.
- 2026-12-04 18:24 · También útil una opción de 'Aplazar un mes incremento IPC/IRAV' por si no se hubiese notificado a tiempo al inquilino. Si ya se había aplicado el incremento a la factura programada, desaplicarlo.
- 2026-12-04 18:24 · Y, finalmente, otra opción 'Modificar incremento IPC/IRAV', que pida un nuevo porcentaje y modifique el que se ha aplicado a la factura programada
- 2026-12-04 18:37 · Aplazar un año: Solo el año nuevo
- 2026-12-04 18:37 · Fecha de efecto: El mes de revisión, si se ha retrasado el aviso ya lo gestiono manualmente y si no puedo, tendremos la opción de retrasar un mes
- 2026-12-04 18:55 · Entiendo que, sin hacer nada más, se aplicarían los incrementos a las facturas, no ? (según el inquilino, le aviso manualmente por Whatsapp)
