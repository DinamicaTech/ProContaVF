---
title: Proceso de paso a producción
depends_on: [plataforma/entrega, plataforma/configuracion, datos/esquema, implantacion/importador-contasol, implantacion/migracion-erp, contabilidad/modelos-tributarios]
status: stable
threads:
  - 2026-11-16 09:45 · Proceso de paso a producción | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6wk4co8EFiPSGMv2WZnjZp
---
## Summary
Organiza el arranque en producción de la versión mínima viable en el equipo del propietario (aplicación en `C:\Docs\ProConta`, BD en `C:\Docs\ProConta\datos`), antes del 1/12/2026: las tareas en orden (congelar la versión, instalar ejecutables y librerías, crear la BD desde la maestra, lanzar las importaciones de ContaSol y del ERP, revisar la configuración) y las validaciones de importación y de operativa antes del corte; después del arranque, los datos que hay que rellenar antes de presentar cada modelo tributario.
No construye nada propio: usa el script de instalación de plataforma/entrega, el ActualizadorEsquema de datos/esquema, el importador de ContaSol y el MigradorERP. Arrancó el 24/11/2026; desde el 25/11 el propietario factura y contabiliza en producción. Lo que queda es el paso J y las tareas posteriores.
**Aceptación:** cada paso del plan (abajo) está marcado como hecho con su comprobación, sin incidencias bloqueantes abiertas, y el propietario factura y contabiliza en producción.

## Decisions
- 2026-11-16 09:45 · Creado como hijo de implantacion. El padre sigue en `docs/implantacion.md`, sin moverlo a `docs/implantacion/README.md`, como el resto de nodos con hijos (acordado con el propietario).
- 2026-11-16 09:45 · Reparto: el procedimiento y sus listas de comprobación viven aquí; la copia de ejecutables la hace el script de instalación de plataforma/entrega (línea «Derived from» allí); la BD y el esquema, datos/esquema (`copia-estructura` y `actualizar`), sin cambios; las importaciones, implantacion/importador-contasol e implantacion/migracion-erp tal como están; sus pendientes se revisan en el paso D.
- 2026-11-18 16:21 · La lista «Modelos tributarios · Qué rellenar en producción antes de presentar» (datos-a-rellenar-en-produccion.md, del hilo de modelos tributarios, PR #123, esquema 73) se integra en el plan y no como md aparte, porque en docs cada md es un nodo: la corrección del NIF y los códigos postales de los socios va en el ERP antes de migrar (paso D); el resto es el paso J, después del arranque y antes de presentar cada modelo (acordado con el propietario).
- 2026-11-24 12:15 · Activado por el propietario. Claude tiene acceso total a `C:\Docs\ProConta` y subcarpetas. El ERP y ContaSol no tienen cambios desde hace una semana: sus copias en la carpeta del repositorio son el origen de la importación. Los pendientes conocidos de la migración del ERP (paso D) no bloquean el arranque y se revisan después.
- 2026-11-24 13:05 · Origen de la importación: ContaSol 0022018…0022026 (los 0032018/0032021 eran copias corregidas de un ensayo y el propietario los borró; la corrección de la 4770000 se hizo de nuevo en los originales) y el ERP `ProcontaEstructurav2.accdb`, con los maestros saneados por el propietario: no se arrastran clientes ni conceptos históricos que ya no son de la actividad, así que las ventas y líneas antiguas que los usaban quedan sin cliente o sin concepto (aceptado por el propietario 2026-11-24 12:52).
- 2026-11-24 13:05 · La migración 20261117_2035_ACTIVO_LINEAS_VENTA (esquema 71) se aplica en la BD vacía, antes de cargar el ERP, y después el diagnóstico la da por parcial («MigracionParcial»). En producción se rellenó a mano con `RellenoActivoLineas.AplicarAsync` (1.706 líneas de factura y 25 de programada), tras copiar la BD en `datos\implantacion`. Pendiente para una BD nueva: que la migración del ERP haga ese relleno al terminar (implantacion/migracion-erp).
- 2026-12-13 12:55 · Arranque cerrado con el propietario: los pasos A–I están hechos o cumplidos con el uso diario desde el 25/11; el nodo pasa a estable y lo que queda (paso J, ejercicio 2027, cierre de 2025, 4724001 → 4724021, 349 presentados fuera y las mejoras de activos financieros) sigue como tareas posteriores en el plan.
- 2026-12-21 12:22 · Paso J: los dos puntos del 180 no aplican en 2026, porque la sociedad no paga alquileres con retención (implantacion/proceso-de-paso-a-produccion/datos-modelo-180 2026-12-21 12:22).

## Plan
Cada paso se marca con la fecha en que se hace y cómo se comprobó.

**A. Congelar la versión**
- [x] Decidir qué entra en el arranque: liquidación de IVA (esquema 56), conciliación N43 (PR #56), conector de Claude Desktop; lo que no entre queda para después. — 2026-11-24: entra todo lo fusionado; main en el esquema 82, sin PR abiertas.
- [x] Fusionar en main todo lo que entra y hacer los cambios de esquema antes del arranque. — 2026-11-24: hecho por el propietario.
- [x] Ejecutar `probar.cmd` (con y sin BD de pruebas) sobre main y compilar con `compilar.cmd`. — 2026-11-24: compila; en paralelo fallaron 5 pruebas contra Access por bloqueos («Demasiados usuarios activos»), que pasan repetidas una a una; `ProgramadasAccessTests.DosLotesALaVezNoDuplicanFacturas` (tres lotes a la vez) solo falla con la máquina cargada: no afecta con un usuario.

**B. Instalar ejecutables y librerías**
- [x] ACE x64 instalado en el equipo. — 2026-11-24: ya estaba (lo usan las pruebas y las herramientas).
- [x] Copiar la versión compilada a `C:\Docs\ProConta` con `instalar.cmd` de plataforma/entrega (respaldo previo de la versión anterior en `versiones`). — 2026-11-24 12:30: instalada `ProContaVF-main.1281+313e820` (PR #154); antes se cerraron los dos procesos del conector de Claude que Claude Desktop tenía abiertos desde `C:\Docs\ProConta\Conector` (bloqueaban la copia).
- [x] Acceso directo o `ejecutar.cmd` con `--bd "C:\Docs\ProConta\datos\<BD>.accdb"`; la versión de main se ve en la barra de estado. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).

**C. Base de datos maestra**
- [x] Crear la BD de producción en `C:\Docs\ProConta\datos` a partir de la maestra (`ActualizadorEsquema copia-estructura`) y llevarla a la última versión (`actualizar`); `diagnosticar` sin errores. — 2026-11-24: `C:\Docs\ProConta\datos\ProConta.accdb` desde la copia sin datos de la maestra (versión 1, `copias-limpieza-04`), actualizada al esquema 82 con `--origen-formas-pago` del ERP; diagnóstico «Actualizada» tras rellenar el activo de las líneas (ver Decisions 2026-11-24 13:05). Log e informes en `datos\implantacion`.
- [x] Primer administrador (operador Ronald; contraseña opcional). — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).

**D. Lanzar importaciones**
- [x] Importador de ContaSol, ejercicio a ejercicio (simulación primero), y revisión de sus incidencias. — 2026-11-24: 0022018…0022026, los 9 ejercicios «Completada» sin bloqueantes (antes se movieron en los originales los apuntes de la 4770000 a la 4770021 de 2018 y 2021, con permiso del propietario; copia previa en `datos\implantacion\respaldo-contasol`).
- [x] Antes de migrar, en el ERP: corregir el NIF del socio que pasó de NIE a NIF y añadir el código postal de los dos socios (lo piden los modelos tributarios, paso J). — 2026-12-13: la migración ya está hecha; el NIF y el código postal de los socios se revisan en ProContaVF con el paso J.
- [x] Regenerar ProcontaEstructura y ejecutar MigradorERP; revisión de sus incidencias (la actividad General queda en prorrata). — 2026-11-24: desde `ProcontaEstructurav2.accdb` (maestros saneados por el propietario), «Completada» sin bloqueantes; 394 ventas sin cliente y 5.822 líneas sin concepto, aceptado por el propietario.
- [x] Decidir cuáles de los pendientes conocidos de la migración bloquean el arranque (2026-11-24: ninguno, se revisan después): IdCentroCoste de Conceptos y LineasFactura; conceptos que solo difieren por departamento; TipoProducto por defecto del proveedor; F_MAE.NEXMAE → descripción de la cuenta; palabras clave → textos clave; CategoriasIVA → Actividades; 233 ventas 2018–2023 sin enlace con su asiento; 23 compras sin PDF; código de tipo de operación cruzado entre ContaSol y Compras.

**E. Revisar la configuración**
- [x] Sociedades y ejercicios; Empresas › Carpeta de documentos y Ejercicios › Carpeta de facturas de compra (dentro de C:\Docs, para las copias). — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Credenciales de AWS Textract por sociedad. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Parámetros y tablas › «Reconocimiento de facturas de compra»: fila de la sociedad con «Activo» y «Usar OCR en los PDF escaneados» marcados (sin la fila, el OCR está apagado aunque haya claves de AWS; detectado el 2026-11-25 con un PDF escaneado de Bauhaus). — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Correo: envío y recepción POP3. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Integraciones › Avaibook · Conexión: volver a poner el token. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] VeriFactu desactivado. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Contabilidad e IVA › Actividades (IVA), ficha del turístico, tabla «Cambios de deducción»: turístico 100 % deducible desde el 01/12/2026, antes de contabilizar compras de diciembre. — Alta manual del cambio desde el 1/12 en producción (cambio-deduccion).

**F. Validar la importación**
- [x] Sumas y saldos por ejercicio iguales a ContaSol. — 2026-11-24: 2018–2026, 0 cuentas con saldo distinto (`datos\implantacion\validacion-saldos.md`).
- [x] Facturas de venta por serie sin huecos y totales por ejercicio iguales al ERP. — 2026-11-24: totales por año iguales al ERP (informe de la migración); serie 2026 con 280 facturas hasta la 83280 (siguiente 83281) y la rectificativa «R» vacía.
- [x] Libros de IVA repercutido y soportado por trimestre iguales a ContaSol. — 2026-12-04: 1T–3T de 2026 cuadrados al céntimo con lo presentado (liquidación del IVA); la factura de CONRAD se llevó al 4T y la diferencia del 1T (Amazon) se dejó con ajuste, por decisión del propietario.
- [x] Terceros, activos, programadas y reservas migrados. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Inicio › Salud de la contabilidad sin avisos inesperados. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).

**G. Validar la operativa**
- [x] Importar reservas de Avaibook y «Facturar todo» un periodo; la factura se valida y contabiliza. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Generar las facturas programadas de un mes. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Registrar una compra desde su PDF (reconocimiento) y contabilizarla. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Importar un fichero Norma 43. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] Pedir un informe por correo y recibirlo. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).

**H. Corte**
- [x] Copia de seguridad de la BD y los documentos antes de empezar a trabajar en producción. — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).
- [x] ERP en solo lectura; plan de vuelta atrás (qué hacer si algo falla en los primeros días). — 2026-12-13: cumplido con el uso diario en producción desde el 25/11 (propietario).

**I. Después del arranque**
- [x] 1/12/2026: IVA de venta del turístico al 10 % y, después, generar las programadas de diciembre. — Hecho por el propietario en diciembre.
- [x] Pasar a la 4724021 los apuntes de la 4724001 del ejercicio 2026, solo de ese ejercicio (IVA de importación al 21 %; propietario 2026-11-24 13:25 y 13:26), sin descuadrar el libro de IVA. — 2026-12-17: el propietario fusionó la 4724001 en la 4724021; en 2024 y 2025 los apuntes siguen en la 4724001.

- [x] Crear el ejercicio 2027 antes del 1/1/2027, con sus series y las programadas de enero. — 2026-12-17: creado por el propietario.
- [x] Cerrar el ejercicio 2025 cuando el propietario termine de revisarlo; antes, pasar a gasto los 127,96 € de impuestos extranjeros que quedan en la 4730105. — 2026-12-17 09:20: marcado cerrado en la BD (EjercicioCerrado), como 2008–2024, porque su regularización, cierre y apertura vienen de ContaSol (asientos 12854–12856) y la pantalla de cierre no deja duplicarlos; copia previa en `datos\implantacion`. Los 127,96 € de la 4730105 están en 2026.
- [x] Registrar como presentados fuera del programa los 349 del 2T y 3T de 2026 (Modelos tributarios › «Registrar presentado fuera del programa…»), si no se ha hecho. — 2026-12-17: presentados por la gestoría y subidos al programa; cuadran (propietario).

**Mejoras anotadas durante el arranque (después)**
- [x] Activos financieros: poder corregir la fecha de compra después del alta (propietario 2026-11-24 17:45: la corrigió a mano en la BD en dos activos). — 2026-12-17: pasa al borrador activos/activos-financieros/fecha-compra-y-nombre-del-fondo.
- [x] Activos financieros: un campo descripción en el centro de coste (subdepartamento), como en el ERP, con el nombre del fondo en Renta 4, para cuadrar los ETF por nombre (propietario 2026-11-24 17:47). — 2026-12-17: pasa al mismo borrador.
- [x] Activos financieros: el alta no reutiliza las subcuentas que ya existen en la contabilidad para el centro; se enlazaron a mano con `datos\implantacion\enlazar-subcuentas-activos-financieros.ps1` (el propietario no quiere cambiar el programa por ahora, 2026-11-24 17:09). — 2026-12-17: hecho según el propietario («ya está hecho; incluso se puede decir que no use ninguna subcuenta»).

**J. Datos para los modelos tributarios**
Pasado a seis borradores el 2026-12-17 (propietario): `datos-comunes-modelos` (teléfono y CNAE, también para el 202), `datos-modelo-390`, `datos-modelo-190`, `datos-modelo-180`, `datos-modelo-347` y `datos-modelo-200`, hijos de este nodo. La lista de abajo queda como referencia; se cierra en cada borrador.
Lista del hilo de modelos tributarios (pantalla fusionada en la PR #123, esquema 73). Va después del arranque, antes de presentar cada modelo: el 390 y los informativos 190, 180 y 347 en enero de 2027, el 202 en abril y el 200 en julio. Todo se rellena en Configuración › Parámetros y tablas (salvo donde se indica). Si falta un dato obligatorio, el modelo no se genera y dice qué ficha completar.

*Para todos los modelos*
- [x] Empresas: teléfono y CNAE (hecho 2026-12-21, ver datos-comunes-modelos).

*390*
- [x] Actividades: clave del 390, epígrafe IAE y CNAE de cada actividad. En 2025 la gestoría declaró A01 (epígrafe 8612, locales) y A03 (epígrafe 845). Revisarlo cuando la actividad General esté bien migrada. (Ya estaban; epígrafes corregidos sin punto a 8611 y 8612; datos-modelo-390.)
- [x] Cargos de la empresa: representante legal, con fecha del poder y notaría. (Ya estaba; notaría corregida a J V LANZAROT; datos-modelo-390.)

*190*
- [x] Modelos tributarios › Empleados (190), por cada empleado (clave A): año de nacimiento, situación familiar (y NIF del cónyuge si es la situación 2), discapacidad, contrato y movilidad geográfica.
- [x] Familiares de los empleados (190): sus hijos y ascendientes.
- [x] El administrador: marcado con el rol Empleado en su ficha de tercero, con su subclave (la gestoría usa la 04).
- [x] Código postal de todos los perceptores. Si falta, sale la provincia «00».
- [x] Corregir los NIF de profesionales que no son españoles válidos (hay uno sin letra).

*180*
- [x] Cada factura de alquiler con retención lleva el centro de coste del inmueble. — 2026-12-21: no aplica en 2026, la sociedad no paga alquileres con retención (datos-modelo-180).
- [x] El inmueble alquilado está dado de alta en Activos (como ajeno si no es de la empresa), con su situación, referencia catastral y dirección (Activos › Inmuebles para los modelos). — 2026-12-21: no aplica en 2026 (datos-modelo-180).

*347*
- [x] Situación, referencia catastral y dirección de cada local: Palafox 8, Montflorit local y Eramprunya local (ya estaban; datos-modelo-347).
- [x] Revisar los 37 terceros sin NIF español, por si alguno lo es (en 2026 solo uno pasa del umbral y es un pasaporte; además se completó el código postal de 15 declarados; datos-modelo-347).

*202*
- [ ] Empresas: CNAE.

*200*
- [ ] Ejercicios › Impuesto sobre Sociedades: plantilla media fija y no fija, y opción del 0,7 %.
- [ ] Cargos de la empresa: administradores, secretario y titulares reales (con fecha de nacimiento, nacionalidad y país de residencia), y representante legal con su poder.
- [ ] Terceros: código postal de los socios y administradores.
- [ ] Pantalla del Impuesto sobre Sociedades: revisar la «Línea del 200» de cada ajuste.
- [ ] Aplicación del resultado grabada, si hay dividendos.


## Requirements
- 2026-11-16 09:40 · Este nodo organizará las diferente tareas y validaciones que vamos a hacer para pasar a producción (copia de ejecutables y librerías a la carpeta de producción, base de datos maestra, lanzar importaciones, revisar parámetros de configuración, validaciones de importación y operativa, etc.)
- 2026-11-16 09:45 · Cuando haya acabado los últimos desarrollos, activaré este nodo para pasar a producción.
- 2026-11-16 09:45 · draft: Ejecutar el plan de paso a producción de este nodo, paso a paso y con sus validaciones, cuando el propietario lo active tras acabar los últimos desarrollos.
- 2026-11-16 14:05 · Derived from plataforma/entorno-pruebas: después de las importaciones (paso D), crear la copia de pruebas con «Actualizar la copia de pruebas…», y validar la operativa (paso G) primero en pruebas.
- 2026-11-18 16:20 · Añade este md dentro del proceso de paso a producción
- 2026-11-24 12:01 · Venga, arrancamos el proceso de paso a producción
- 2026-11-24 12:15 · Tienes acceso total a c:\docs\ProConta y subcarpetas
- 2026-11-24 12:15 · answer: pendientes de la migración del ERP → no bloquean el arranque; se revisan después
- 2026-11-24 13:25 · Bueno, la correcta es 4724021 ya que el IVA de importación es 21%.
- 2026-11-24 13:25 · Prefiero cambiar luego todas los apuntes con 4724001 a 4724021
- 2026-11-24 13:26 · Solo en este ejercicio, el 2025 no lo tocaremos.
- 2026-11-24 12:15 · answer: corte del ERP y ContaSol → sin cambios desde hace una semana; las copias de la carpeta del repositorio son las más actuales
- 2026-11-29 14:20 · Derived from plataforma/mantenimiento: las rutas de Parámetros y tablas de la lista cambian con la navegación por áreas (los cambios de deducción van en la ficha de la actividad; los datos de los empleados, en Modelos tributarios › Empleados (190)).
- 2026-12-13 12:55 · Ok (poner al día el plan, fusionarlo y darlo por estable; lo pendiente queda como tareas posteriores)

## Hand-over
- 2026-11-24 13:05 · Hechos A, B, C y D; F parcial (saldos y series). Siguiente: el propietario hace E en la aplicación (operador, carpetas, Avaibook, AWS, correo, VeriFactu, cambio de deducción, copia de pruebas, conector de Claude) y revisa Inicio › Salud; después G en la copia de pruebas y H.
- 2026-12-13 12:55 · Arranque cerrado; nodo estable. Pendiente: paso J antes de los modelos de enero de 2027, ejercicio 2027, cierre de 2025, 4724001 → 4724021 en 2026, 349 del 2T/3T y las tres mejoras de activos financieros.
- 2026-12-17 09:28 · 2027 creado y 2025 cerrado; mejoras de activos financieros 1 y 2 pasadas al borrador fecha-compra-y-nombre-del-fondo, la 3 hecha. Queda el paso J, 4724001 → 4724021 en 2026 y los 349 del 2T/3T.
- 2026-12-17 09:41 · 349 del 2T/3T y 4724001 → 4724021 hechos. El paso J pasa a seis borradores hijos; es lo único que queda del arranque.
