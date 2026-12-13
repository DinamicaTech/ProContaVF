---
title: Impuesto turístico de Cataluña
status: draft
depends_on: [facturacion/reservas, activos, plataforma/mantenimiento, pantalla-de-inicio, informes/excel]
threads:
  - 2026-12-13 20:10 · Proponer funcionalidades que faltan | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9xXqgdcsjrscki5aD1tpPc
---
## Summary
Cálculo, desde las reservas de los pisos turísticos (ventas por facturar de facturacion/reservas), del impuesto sobre las estancias en establecimientos turísticos de Cataluña que la sociedad declara cada semestre con el modelo 950. Los pisos están en Castelldefels: tarifa de vivienda de uso turístico del resto de Cataluña, por persona y noche.
Versión ligera acordada: tarifas por fecha en Parámetros y tablas (tarifa y recargo municipal por municipio, con su «desde»), un informe del semestre por piso con las reservas, sus personas, sus noches y su cuota y el total a declarar, y un aviso en Inicio en abril y octubre. No contabiliza ni añade línea a la factura, ni presenta a la Agència Tributària de Catalunya: las cifras se copian en su web.
Pendiente: no hay nada programado.
**Aceptación:** con reservas de prueba de un semestre que cruza un cambio de tarifa, la cuota de cada reserva es personas × noches (con el tope de noches) × la tarifa vigente en cada noche, separando tarifa y recargo; los totales por piso suman las reservas listadas; las reservas marcadas como ingresadas por la plataforma se informan aparte y no suman a lo que se declara; el aviso de Inicio aparece dentro del plazo del semestre.

## Decisions
- 2026-12-13 20:10 · Creado como borrador hijo de facturacion/reservas, con el OK del propietario (2026-12-13 20:05), desde la revisión de funcionalidades que faltan (punto 10).
- 2026-12-13 20:10 · Tarifas de partida (Ley 2/2026, de 6 de marzo, vista en fuentes secundarias el 2026-12-13; comprobar en la Agència Tributària de Catalunya al empezar): vivienda de uso turístico en el resto de Cataluña, 1,75 € por persona y noche del 1/04/2026 al 31/03/2027 y 2,50 € desde el 1/04/2027; cada ayuntamiento puede aprobar desde octubre de 2026 un recargo de hasta 4 € que no supere la tarifa. Sin comprobar: si Castelldefels tiene recargo, el tope de 7 noches por persona, la exención de los menores de 17 años y los plazos del modelo 950 (abril y octubre).
- 2026-12-13 20:10 · Alcance ligero: tarifas por fecha, informe del semestre y aviso en Inicio. La contabilización automática de la cuota, su línea en la factura de la reserva y la presentación directa quedan fuera hasta saber cómo se liquida hoy.
- 2026-12-13 20:10 · Datos que faltan en las reservas: Avaibook da el número de huéspedes pero no sus edades, así que los menores exentos se apuntan a mano en la reserva.

## Requirements
- 2026-12-13 19:54 · Detalla el punto 10 (impuestos de pisos turísticos de Cataluña)
- 2026-12-13 20:02 · En Castelldefels
- 2026-12-13 20:05 · Ok, abre borrador
- 2026-12-13 20:10 · draft: Calcular desde las reservas el impuesto turístico catalán de cada semestre (tarifas por fecha, informe por piso con las cifras del modelo 950 y aviso en Inicio), sin contabilizarlo ni presentarlo.
- 2026-12-13 20:10 · question: ¿Quién declara hoy el impuesto? (a) el propietario; (b) la gestoría. Decide a quién sirve el informe y si conviene enviárselo.
- 2026-12-13 20:10 · question: ¿En las reservas de Airbnb el impuesto lo ingresa Airbnb directamente? (a) sí: esas reservas solo se informan; (b) no: suman a lo que declara la sociedad. Se decide por origen de la reserva.
- 2026-12-13 20:10 · question: ¿Tiene Castelldefels recargo municipal aprobado, de cuánto y desde cuándo? Comprobar en la Agència Tributària de Catalunya.
- 2026-12-13 20:10 · question: ¿Cómo va la cuota en la factura con el IVA al 10 % desde el 1/12/2026 (dentro de la base o aparte)? Para la gestoría; solo importa si más adelante se contabiliza.
