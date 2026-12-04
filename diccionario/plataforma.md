<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · plataforma

## AccesosRapidos

- Dueño funcional: `usabilidad/accesos-rapidos-personalizables`
- Accesos rápidos de cada operador: las opciones del menú lateral que ha marcado con clic derecho para tenerlas como botones en la cabecera de la ventana principal.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdOperador | LONG | no |  | Operador al que pertenece el acceso. |
| IdOpcion | TEXT(100) | no |  | Opción del menú lateral, por su título (por ejemplo «Líneas N43»). Si la opción ya no existe, el acceso no se muestra. |
| Orden | LONG | no |  | Posición del acceso en la cabecera, de izquierda a derecha, empezando por 1 (Alt+1 abre el primero). |

Índices:
- FK_AccesosRapidos_Operador: IdOperador
- PK_AccesosRapidos (clave primaria): IdOperador, IdOpcion

Relaciones:
- FK_AccesosRapidos_Operador: (IdOperador) → OperadoresSeguridad (IdOperador); borrado NO ACTION, actualización NO ACTION

## AliasCamposConfiguracion

- Dueño funcional: `plataforma/mantenimiento`
- Sinónimos para encontrar un campo de la configuración en el buscador del mantenimiento. Heredada del ProConta anterior; el programa actual lleva los sinónimos en el código.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAlias | COUNTER | no |  | Identificador autonumérico del sinónimo. |
| Alias | TEXT(120) | no |  | Palabra o expresión que escribe el operador al buscar. |
| GrupoFuncional | TEXT(50) | no |  | Grupo del mantenimiento al que apunta el sinónimo. |
| Campo | TEXT(100) | sí |  | Campo de la configuración que encuentra el sinónimo. |

Índices:
- IX_AliasCamposConfiguracion_Alias: Alias
- PK_AliasCamposConfiguracion (clave primaria): IdAlias

## AtajosTeclado

- Dueño funcional: `plataforma/atajos-de-teclado`
- Teclas de las operativas que el operador ha cambiado en Parámetros y tablas › General › «Atajos de teclado». Solo las que difieren de la tecla por defecto del catálogo del programa; comunes a todos los operadores.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdOperativa | TEXT(100) | no |  | Id de la operativa en el catálogo de atajos del programa (por ejemplo LineasN43.BuscarPorImporte). |
| Tecla | TEXT(40) | sí |  | Tecla asignada en texto español (por ejemplo Ctrl+Mayús+F4). Vacía: la operativa no tiene tecla y se ejecuta solo desde su menú o botón. |

Índices:
- PK_AtajosTeclado (clave primaria): IdOperativa

## ConexionesAws

- Dueño funcional: `plataforma/mantenimiento/conexion-aws`
- Conexión de una sociedad con Amazon Web Services (Parámetros › Integraciones › «AWS · Conexión»): la usan el OCR de Textract y lo que use AWS después.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSociedad | TEXT(3) | no |  | Sociedad. |
| Region | TEXT(30) | sí |  | Región de AWS (eu-west-1…). Obligatoria si hay clave de acceso. |
| ClaveAcceso | TEXT(128) | sí |  | Clave de acceso (Access key ID) del usuario de AWS del programa. Vacía: cada equipo usa su perfil de AWS. |
| SecretoProtegido | LONGTEXT | sí |  | Clave secreta (Secret access key), cifrada; no se vuelve a mostrar. |

Índices:
- PK_ConexionesAws (clave primaria): IdSociedad

## Configuracion

- Dueño funcional: `plataforma/mantenimiento`
- Configuración general de la aplicación. Debe contener una única fila con IdConfiguracion=1.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConfiguracion | BYTE | no |  | Identificador fijo de la configuración general. Único valor permitido: 1. |
| RutaDatosVeriFactu | TEXT(255) | sí |  | Carpeta raíz de datos VeriFactu. De ella se derivan Inbox, Outbox, Blockchains, Invoices y Log. |
| SistemaInformaticoNombreRazon | TEXT(120) | sí |  | Nombre o razón social del productor del sistema informático de facturación. Máximo 120 caracteres. |
| SistemaInformaticoNIF | TEXT(9) | sí |  | NIF del productor del sistema informático de facturación. Máximo 9 caracteres. |
| SistemaInformaticoNombre | TEXT(30) | sí |  | Nombre dado por el productor al sistema informático de facturación. Máximo 30 caracteres. |
| SistemaId | TEXT(2) | sí |  | Código identificador del sistema informático de facturación. Máximo 2 caracteres. |
| SistemaInformaticoVersion | TEXT(50) | sí |  | Versión instalada del sistema informático de facturación. Máximo 50 caracteres. |
| SistemaInformaticoNumeroInstalacion | TEXT(100) | sí |  | Identificador estable y único de esta instalación del sistema. No debe regenerarse ni reutilizarse en otra instalación. |
| SistemaInformaticoTipoUsoPosibleSoloVerifactu | TEXT(1) | sí |  | S=el sistema solo puede funcionar como VeriFactu; N=admite también modalidad no VeriFactu. |
| SistemaInformaticoTipoUsoPosibleMultiOT | TEXT(1) | sí |  | S=el sistema permite gestionar varios obligados tributarios; N=solo permite uno. |
| FechaModificacion | DATETIME | sí |  | Fecha y hora de la última modificación de la configuración general. |
| OperadorModificacion | TEXT(30) | sí |  | Usuario u operador que realizó la última modificación. |
| EndpointIPC | TEXT(255) | sí |  | Endpoint oficial del INE usado para consultar el IPC interanual. |
| EndpointIRAV | TEXT(255) | sí |  | Endpoint oficial del INE usado para consultar el IRAV. |
| EmailIncidencias | TEXT(255) | sí |  | Dirección que recibe resúmenes de incidencias de procesos desacoplados. Si está vacía, no se intentan enviar avisos automáticos. |
| OcultarListaOperadoresAcceso | YESNO | no | No | Sí: la ventana de entrada no muestra la lista de operadores y cada uno escribe su nombre. Por defecto no. |
| VeriFactuActivo | YESNO | no | No | Sí: las facturas validadas se comunican a la AEAT por VeriFactu y llevan QR. No (por defecto): se validan sin comunicarse y no se envían después. |
| CorreoDesviarA | TEXT(254) | sí |  | Dirección a la que se desvía todo el correo que envía el programa (pruebas). Vacía: cada mensaje va a sus destinatarios reales. |
| UmbralCuadreMayor | CURRENCY | sí |  | Saldo máximo, positivo o negativo, con el que «Reiniciar el cuadre del Mayor» da una subcuenta por cuadrada. Vacío: 0,05 €. |
| EntornoPruebas | YESNO | no | No | Sí si esta BD es la copia de pruebas (la pone el refresco desde producción). En producción, siempre No. |
| CopiaProduccionFecha | DATETIME | sí |  | Fecha y hora en que se copió de producción esta BD de pruebas. Nulo en producción. |
| CopiaProduccionOrigen | TEXT(255) | sí |  | Ruta de la BD de producción de la que sale esta copia de pruebas. Nulo en producción. |
| UrlDatosFiscalesIS | TEXT(255) | sí |  | Página de la Sede de la AEAT con el enlace a los datos fiscales del Impuesto sobre Sociedades (vacía: la de siempre). |
| ContrasenaObligatoria | YESNO | no | No | Sí: todo operador tiene que tener contraseña; quien no la tenga la pone al entrar. Por defecto no. |
| ContrasenaLongitudMinima | SHORT | no | 0 | Caracteres mínimos de una contraseña nueva (0 a 64). 0: sin mínimo. |
| ContrasenaTiposCaracter | SHORT | no | 0 | Cuántos tipos de carácter distintos exige una contraseña nueva (0 a 4) entre mayúsculas, minúsculas, números y símbolos. 0: ninguno. |

Índices:
- PK_Configuracion (clave primaria): IdConfiguracion

