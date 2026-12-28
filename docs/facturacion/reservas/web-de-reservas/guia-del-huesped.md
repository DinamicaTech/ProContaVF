---
title: Guía del huésped
depends_on: [facturacion/reservas/web-de-reservas/web-de-contenidos]
status: draft
---
## Summary
Pendiente: usar easybookspain.com también como páginas de ayuda para el huésped de cada piso, y sacar de ese mismo contenido los PDF que se adjuntan a los mensajes de Avaibook (facturacion/reservas/mensajes-a-huespedes).
Web «oculta»: no se enlaza desde la web de reservas ni se indexa en buscadores; se llega por el enlace de los mensajes, por el PDF y por un QR dentro del piso. Oculta no es privada: quien tenga el enlace la ve, así que no lleva códigos de acceso, wifi ni datos del huésped. Una portada por piso con acceso a sus subpáginas: cómo entrar (fotos y vídeos), parking, normas de la comunidad, comercios, restaurantes, actividades, cómo llegar a Barcelona, salida y contacto. Direcciones cortas en minúsculas, con el idioma delante salvo en español (`/castelldefels133/`, `/castelldefels133/shopping`, `/en/castelldefels133/activities`). Los dos pisos están en Castelldefels: lo común se escribe una vez y se enseña dentro de la guía de cada piso; restaurantes y comercios cercanos cambian algo de uno a otro. En español, inglés, alemán, francés e italiano, con el inglés cuando falte uno. PDF por piso e idioma, de 1 a 3 MB como mucho: «Guía de llegada» (acceso, parking, wifi, teléfono y normas de la comunidad), «Normas» e «Instrucciones de salida».
**Aceptación:** el enlace de un piso abre su portada y sus subpáginas en el idioma del navegador; ninguna aparece en buscadores ni enlazada desde la web de reservas; los tres PDF de cada piso e idioma salen del mismo contenido y caben en el límite de Avaibook.

## Decisions
- 2026-12-28 14:45 · Creado como borrador al salir del laboratorio la idea de los mensajes a huéspedes (facturacion/reservas/mensajes-a-huespedes 2026-12-28 14:45), con el OK del propietario al desglose (14:34). Recoge lo decidido allí: web oculta sin códigos ni wifi, direcciones cortas en minúsculas, cinco idiomas, contenido común de Castelldefels escrito una vez, y tres PDF. Sin diseñar: dónde se escriben los contenidos (en principio, ficheros de la web, como los textos propios de web-de-contenidos), cómo se generan los PDF y el wifi en el PDF de llegada (el PDF va por el canal privado de la reserva; la web no lo lleva).

## Requirements
- 2026-12-28 14:09 · Aprovechar easybookspain.com no solo para reserva de pisos si no como páginas de ayuda para el huésped (instrucciones de cómo abrir la puerta, aparcar, normas de la comunidad, restaurantes cercanos, comercios cercanos, actividades que hacer, etc.). La idea es que sea una web oculta: una portada por piso con acceso a todas las subpáginas, y subpáginas de comercios (shopping), actividades en el municipio (activities), cómo llegar a Barcelona, etc.
- 2026-12-28 14:09 · Poder adjuntar PDFs bonitos a alguno de estos mensajes
- 2026-12-28 14:22 · PDF: Si ese incluye también las normas de la comunidad, ok
- 2026-12-28 14:22 · Sí, los dos están en Castelldefels. Diferirán un poco en restaurantes y comercios cercanos, lo demás puede ser igual (no sé si URL compartida o replicada)
- 2026-12-28 14:45 · draft: montar en easybookspain.com la guía del huésped de cada piso (web oculta con portada y subpáginas, en cinco idiomas) y generar de su contenido los PDF de llegada, normas y salida que se adjuntan a los mensajes de Avaibook.
