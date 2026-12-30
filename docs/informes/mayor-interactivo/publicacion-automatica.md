---
title: Publicación automática del Mayor interactivo
depends_on: [plataforma/automatizaciones]
threads:
  - 2026-12-30 14:17 · Actualización Mayor interactivo | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6krnunKgrfp41sAZbWqsq6
---
## Summary
Acción del motor de automatizaciones «Publicar el Mayor (web)» (código MAYORWEB) que mantiene al día la página del Mayor interactivo de la gestoría sin pulsar Informes › «Publicar Mayor (web)». El agente la mira cada hora y solo publica si la contabilidad ha cambiado desde la última publicación (manual o automática), con la misma conexión y la misma clave, así que el enlace de la gestoría no cambia. Publica el año en curso y el anterior. Nace apagada; se activa en Configuración › Automatizaciones.
Construido el 2026-12-30 (PR #606), instalado en producción y validado por el propietario el mismo día: acción `AccionPublicarMayorWeb` en `src/ProConta.Informes/MayorWeb`, enganchada en el agente y en la pantalla; huella en `GeneradorMayorWeb.Huella`; esquema 153 (columna ConexionesGitHubPages.HuellaPublicada). Cambiar la clave, el repositorio o la dirección de la conexión olvida la huella, así que la pasada siguiente vuelve a publicar.
**Aceptación:** en una copia de pruebas con la acción activada, la primera pasada publica; una segunda sin cambios no publica ni deja línea en el historial; tras grabar, cambiar o borrar un asiento de cualquiera de los dos ejercicios, la siguiente pasada publica; sin conexión o sin token, la acción falla con un mensaje que dice dónde configurarla; la publicación manual también deja la huella, así que la pasada siguiente no repite la publicación.

## Decisions
- 2026-12-30 14:17 · Creado como borrador hijo de informes/mayor-interactivo, con el OK del propietario (opción A del enrutado: cada acción del motor se define en el nodo de su área, como TASAWEB y CIERREDIA). El encargo proponía plataforma/automatizaciones/actualizacion-mayor-interactivo.
- 2026-12-30 14:17 · Frecuencia (propietario 14:17): cada hora y solo si hay cambios, no cada 15 minutos. Cada publicación es un commit en el repositorio y una compilación del Worker de Cloudflare; 96 al día serían unas 2.900 al mes, en el límite de 3.000 minutos de compilación al mes del plan gratuito de Workers Builds, y la gestoría no necesita los cambios al minuto.
- 2026-12-30 14:17 · Ejercicios (propietario 14:17, opción a): el año en curso y el anterior, porque el agente no tiene ejercicio de trabajo; desde el 1 de enero pasan solos al año nuevo.
- 2026-12-30 14:17 · Cambios: el programa guarda una huella (SHA-256) de los datos publicados, sin la hora de generación ni el cifrado, y la acción solo publica si la huella de ahora es distinta; así cuenta también los asientos borrados. La huella se guarda en ConexionesGitHubPages (cambio de esquema), y la publicación manual la guarda también.
- 2026-12-30 14:17 · Configuración por defecto: apagada, nivel automática sin «preparar y avisar» (cada publicación sustituye a la anterior y no se envía nada a nadie), cada hora, correo solo si falla.
- 2026-12-30 14:40 · Construido (pendiente de validar). Supuestos: si el año en curso aún no tiene ejercicio creado, publica el último ejercicio anterior y el suyo anterior (el 1 de enero, antes de crear 2027, sigue con 2026 y 2025); «Cambiar la clave» y cambiar el repositorio o la dirección en la conexión olvidan la huella para que se vuelva a publicar; el historial y el correo dicen ejercicios, asientos y dirección de la página, nunca el enlace con la clave; la empresa es la razón social de la sociedad. Esquema 153: migración `20261230_1420_HUELLA_MAYOR_WEB`.
- 2026-12-30 18:38 · Validado por el propietario («Ok, puesta en producción y todo parece ok»), tras instalarla en producción.

## Requirements
- 2026-12-30 14:14 · Actualizar periódicamente el Mayor interactivo (cada 15 minutos?)
- 2026-12-30 14:17 · Ok a la propuesta de cada hora y solo si hay cambios
- 2026-12-30 14:17 · a) (año en curso y anterior)
- 2026-12-30 18:38 · Ok, puesta en producción y todo parece ok
