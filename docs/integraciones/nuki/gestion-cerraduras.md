---
title: Gestión de las cerraduras Nuki
depends_on: [integraciones/nuki, facturacion/reservas/planilla-de-reservas/planning, pantalla-de-inicio]
status: draft
threads:
  - 2026-12-26 16:34 · Integrar Nuki para los códigos de acceso | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9sTZCgU6T5JKmxGKuLMQTb
  - 2026-12-26 17:05 · Gestionar las cerraduras Nuki | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GK1jGnzCWjTUNFWY7iqX7N7
mockups:
  - 2026-12-26 16:36 · Cerraduras Nuki (v2) | https://claude.ai/artifact/2FG69piiZz69VZFTnkLCui | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G9sTZCgU6T5JKmxGKuLMQTb | mockups/cerraduras-nuki.png
---
## Summary
Pendiente: una pestaña «Cerraduras» en Ventas por facturar para gestionar las cerraduras Nuki de los pisos con su API: una tarjeta por cerradura (estado, puerta, conexión, batería de la cerradura y del teclado, última actividad, ajustes), la tabla de códigos de acceso de cada cerradura (vigencia, reserva, estado, último uso, contador de los 200 que caben; copiar, ver la reserva, cambiar fechas, desactivar, enviar al huésped, borrar; «Nuevo código…» sin reserva y «Borrar caducados» en la cabecera) y el registro de accesos (quién, cuándo, cómo). Sin abrir ni cerrar a distancia. Además: avisos en Inicio (batería baja, cerradura sin conexión, reserva de mañana sin código) y el primer uso del código del huésped propuesto como hora de llegada en el Planning. Los datos se leen al abrir la pestaña y con «Actualizar de Nuki» (los webhooks de Nuki necesitan una dirección pública que el programa no tiene). Maqueta v2 en `sources/maquetas/CerradurasNuki`. Se programa después de integraciones/nuki (códigos por reserva).
**Aceptación:** la pestaña enseña el estado y la batería reales de las dos cerraduras, sus códigos con su reserva y el registro de accesos; las acciones del menú contextual cambian el código en Nuki y lo reflejan al actualizar; «Nuevo código…» crea un código sin reserva; con la batería baja o una cerradura sin conexión sale el aviso en Inicio; el primer uso del código de un huésped aparece como hora de llegada propuesta en el Planning.

## Decisions
- 2026-12-26 16:36 · Creado como borrador desde el hilo «Integrar Nuki para los códigos de acceso» con el OK del propietario (16:37) sobre la maqueta v2 (https://claude.ai/artifact/2FG69piiZz69VZFTnkLCui, `sources/maquetas/CerradurasNuki/proconta-cerraduras-nuki.html`): «Está perfecto». Respuestas: borrador aparte, sí; abrir y cerrar a distancia desde el programa, no (la maqueta v1 los tenía y la v2 los quita); avisos en Inicio y hora de llegada desde el registro de accesos, sí.

- 2026-12-26 17:05 · Desglose aprobado por el propietario (17:03), caso b. Piezas: (1) este nodo: la pestaña «Cerraduras» según la maqueta v2; (2) integraciones/nuki: leer de Nuki el estado y la batería de cada cerradura y su registro de accesos, y activar o desactivar un código; (3) pantalla-de-inicio: los tres avisos de salud (su línea se escribe cuando se fusione o cierre la PR #527, que tiene su md sin fusionar); (4) planning: la hora de llegada propuesta. Respuestas: la hora del primer uso del código rellena la columna Hora del Planning solo si está vacía y nunca pisa la escrita a mano; Inicio no llama a Nuki: el último estado leído se guarda en la BD (columnas nuevas en CerradurasNuki) y se pone al día al abrir la pestaña, con «Actualizar de Nuki» y tras cada importación de Avaibook, también la del agente, y el aviso dice cuándo se leyó; «Borrar caducados» borra todos los códigos de teclado caducados, de reserva o no, tras enseñar la lista y pedir confirmación, y los de reserva se quedan anotados en ella como histórico. Pruebas con Nuki real: solo lecturas, y las acciones sobre un código «PRUEBA ProContaVF» de marzo de 2027 creado y borrado por el hilo.

## Requirements
- 2026-12-26 16:34 · Y una pestaña adicional en la misma pantalla para poder gestionar los Nukis ? (consultar códigos, saber si han accedido, estado de la batería, etc.)
- 2026-12-26 16:34 · La idea sería poder usar las diferentes funcionalidades que ofrece el API.
- 2026-12-26 16:34 · El primer paso sería una maqueta
- 2026-12-26 16:37 · answer: abrir y cerrar a distancia desde el programa → No.
- 2026-12-26 16:37 · answer: avisos en Inicio y hora de llegada desde el registro de accesos → Sí.
- 2026-12-26 16:37 · draft: añadir a Ventas por facturar una pestaña «Cerraduras» para gestionar las cerraduras Nuki con su API: estado y batería, códigos de acceso y registro de accesos, sin abrir ni cerrar a distancia, con avisos en Inicio y la hora de llegada propuesta desde el primer uso del código.
- 2026-12-26 17:03 · answer: hora de llegada desde el primer uso del código → rellenar la columna Hora del Planning si está vacía, sin pisar la escrita a mano (A).
- 2026-12-26 17:03 · answer: avisos de Inicio con el último estado guardado en la BD, sin llamar a Nuki desde Inicio → Ok.
- 2026-12-26 17:03 · answer: «Borrar caducados» borra todos los códigos de teclado caducados, con lista y confirmación → Ok.
