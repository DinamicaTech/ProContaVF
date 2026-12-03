# Inventario de mensajes de error pendientes, por área

Lo genera la prueba `MensajesErrorTests` (tests/ProConta.Nucleo.Tests) con `PROCONTA_REGENERAR_PENDIENTES=1`, junto con su lista base
`tests/ProConta.Nucleo.Tests/mensajes-error-pendientes.txt`. Sirve para repartir la revisión por áreas en hilos aparte
(usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida). Cada número es un pendiente de la regla «Mensajes de error»:

- **Sin «qué hacer»**: `new Error(…)` sin AccionCorrectora (o con null o "").
- **Texto técnico**: líneas que usan el `.Message` de una excepción fuera de un detalle o del registro; muchas lo enseñan al operador.

| Módulo | Ficheros | Sin «qué hacer» | Texto técnico |
|---|---:|---:|---:|
| Contabilidad.UI | 27 | 5 | 102 |
| Contabilidad | 20 | 31 | 20 |
| Facturacion | 11 | 27 | 8 |
| Activos.UI | 12 | 0 | 30 |
| App | 5 | 0 | 26 |
| Compras.UI | 5 | 1 | 24 |
| Compras | 7 | 9 | 12 |
| Mantenimiento | 4 | 16 | 0 |
| Activos | 7 | 11 | 3 |
| Facturacion.UI | 6 | 1 | 13 |
| Norma43.UI | 4 | 0 | 11 |
| Terceros.UI | 2 | 1 | 10 |
| Correo.UI | 5 | 0 | 10 |
| Plataforma.Configuracion | 6 | 0 | 10 |
| Correo | 4 | 0 | 9 |
| Norma43 | 4 | 8 | 0 |
| Documentos.UI | 5 | 0 | 7 |
| Implantacion | 4 | 1 | 6 |
| Datos.Esquema | 2 | 0 | 6 |
| Inicio.UI | 3 | 0 | 6 |
| Mantenimiento.UI | 3 | 1 | 5 |
| Terceros | 2 | 6 | 0 |
| Documentos | 2 | 0 | 4 |
| Nominas.UI | 1 | 0 | 4 |
| Inicio | 1 | 0 | 3 |
| Nominas | 3 | 1 | 2 |
| Datos.Persistencia | 1 | 0 | 2 |
| Compras.Regresion | 1 | 0 | 1 |
| Conector | 1 | 0 | 1 |
| Informes | 1 | 0 | 1 |
| Organizacion | 1 | 1 | 0 |
| UI.Base | 1 | 0 | 1 |
| UI.Muestra | 1 | 0 | 1 |
| **Total** | 162 | 120 | 338 |
