# Inventario de mensajes de error pendientes, por área

Lo genera la prueba `MensajesErrorTests` (tests/ProConta.Nucleo.Tests) con `PROCONTA_REGENERAR_PENDIENTES=1`, junto con su lista base
`tests/ProConta.Nucleo.Tests/mensajes-error-pendientes.txt`. Sirve para repartir la revisión por áreas en hilos aparte
(usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida). Cada número es un pendiente de la regla «Mensajes de error»:

- **Sin «qué hacer»**: `new Error(…)` sin AccionCorrectora (o con null o "").
- **Texto técnico**: líneas que usan el `.Message` de una excepción fuera de un detalle o del registro; muchas lo enseñan al operador.

| Módulo | Ficheros | Sin «qué hacer» | Texto técnico |
|---|---:|---:|---:|
| **Total** | 0 | 0 | 0 |
