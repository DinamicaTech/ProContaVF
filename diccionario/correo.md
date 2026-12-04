<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · correo

## AdjuntosMailDispatcher

- Dueño funcional: `correo`
- Adjuntos de los mensajes que leía el buzón receptor del ProConta anterior (Mail Dispatcher). El programa actual no la usa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAdjuntoMail | COUNTER | no |  | Identificador autonumérico del adjunto. |
| IdProcesamientoMail | LONG | no |  | Mensaje procesado al que pertenece. |
| Ordinal | LONG | no |  | Orden del adjunto en el mensaje. |
| NombreOriginal | TEXT(255) | no |  | Nombre del fichero adjunto tal como venía. |
| HashContenido | TEXT(64) | no |  | Huella SHA-256 del contenido del adjunto. |
| TipoDetectado | TEXT(40) | sí |  | Tipo de documento reconocido en el adjunto. |
| Estado | TEXT(40) | no |  | Estado del procesamiento del adjunto. |
| RutaMaterializada | LONGTEXT | sí |  | Ruta en la que se guardó el adjunto. |
| Detalle | LONGTEXT | sí |  | Detalle del resultado o del error. |

Índices:
- FK_AdjuntoMail_Proceso: IdProcesamientoMail
- PK_AdjuntosMail (clave primaria): IdAdjuntoMail
- UX_AdjuntosMail_Ordinal (único): IdProcesamientoMail, Ordinal

Relaciones:
- FK_AdjuntoMail_Proceso: (IdProcesamientoMail) → ProcesamientosMailDispatcher (IdProcesamientoMail); borrado NO ACTION, actualización NO ACTION

## AdjuntosMensajeCorreo

- Dueño funcional: `correo/envio`
- Adjuntos de cada correo enviado: copia inmutable del fichero, con su huella, guardada en la carpeta de documentos de la empresa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAdjuntoMensaje | COUNTER | no |  | Identificador autonumérico del adjunto. |
| IdMensajeCorreo | LONG | no |  | Mensaje al que pertenece. |
| Ordinal | SHORT | no |  | Orden del adjunto en el mensaje. |
| Nombre | TEXT(255) | no |  | Nombre del fichero tal como lo ve el destinatario. |
| TipoContenido | TEXT(100) | no |  | Tipo MIME del adjunto (p. ej. application/pdf). |
| TamanoBytes | LONG | no |  | Tamaño en bytes. |
| Huella | TEXT(64) | no |  | Huella SHA-256 del contenido; prueba que lo enviado es lo que se guardó. |
| RutaRelativa | TEXT(255) | no |  | Ruta de la copia del adjunto, relativa a la carpeta de documentos de la empresa. |

Índices:
- FK_AdjuntosMensaje_Mensaje: IdMensajeCorreo
- PK_AdjuntosMensajeCorreo (clave primaria): IdAdjuntoMensaje
- UX_AdjuntosMensaje_Ordinal (único): IdMensajeCorreo, Ordinal

Relaciones:
- FK_AdjuntosMensaje_Mensaje: (IdMensajeCorreo) → MensajesCorreo (IdMensajeCorreo); borrado NO ACTION, actualización NO ACTION

## AdjuntosRecibidosCorreo

- Dueño funcional: `correo/recepcion`
- Adjuntos de cada correo recibido: tipo reconocido, estado y lo que generaron (factura de compra, asiento).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAdjuntoRecibido | COUNTER | no |  | Identificador autonumérico del adjunto. |
| IdMensajeRecibido | LONG | no |  | Mensaje recibido al que pertenece. |
| Ordinal | SHORT | no |  | Orden del adjunto en el mensaje. |
| Nombre | TEXT(255) | no |  | Nombre del fichero tal como venía. |
| TamanoBytes | LONG | no |  | Tamaño en bytes. |
| Huella | TEXT(64) | no |  | Huella SHA-256 del contenido. |
| RutaRelativa | TEXT(255) | no |  | Ruta de la copia guardada, relativa a la carpeta de documentos de la empresa. |
| Tipo | TEXT(20) | no |  | Tipo reconocido: FacturaCompra, Norma43, Nomina o NoReconocido. |
| Estado | TEXT(20) | no |  | Pendiente, Procesado, Revisar, MotorPendiente (aún no hay proceso para ese tipo), NoReconocido o Error. |
| IdFacturaCompra | LONG | sí |  | Factura de compra que se registró con el adjunto. |
| IdAsiento | LONG | sí |  | Asiento que generó el adjunto. |
| Detalle | LONGTEXT | sí |  | Detalle del resultado o del error. |

Índices:
- FK_AdjuntosRecibidosCorreo_Asiento: IdAsiento
- FK_AdjuntosRecibidosCorreo_FacturaCompra: IdFacturaCompra
- FK_AdjuntosRecibidos_Mensaje: IdMensajeRecibido
- PK_AdjuntosRecibidosCorreo (clave primaria): IdAdjuntoRecibido
- UX_AdjuntosRecibidos_Ordinal (único): IdMensajeRecibido, Ordinal

Relaciones:
- FK_AdjuntosRecibidosCorreo_Asiento: (IdAsiento) → Asientos (IdAsiento); borrado SET NULL, actualización NO ACTION
- FK_AdjuntosRecibidosCorreo_FacturaCompra: (IdFacturaCompra) → FacturasCompra (IdRegistro); borrado SET NULL, actualización NO ACTION
- FK_AdjuntosRecibidos_Mensaje: (IdMensajeRecibido) → MensajesRecibidosCorreo (IdMensajeRecibido); borrado NO ACTION, actualización NO ACTION

## ConfiguracionCorreo

- Dueño funcional: `correo`
- Configuración del motor de envío de correo para cada empresa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConfiguracionCorreo | COUNTER | no |  | Identificador autonumérico interno de la configuración de correo. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece la cuenta remitente. Solo puede existir una configuración por empresa. |
| Activo | YESNO | no | False | Indica si el envío de correo está habilitado para esta empresa. |
| MotorCorreo | TEXT(15) | no | "CDO" | Motor utilizado para enviar: inicialmente CDO; permite sustituirlo en el futuro. |
| ServidorSMTP | TEXT(255) | no | "email.dinamica.tech" | Nombre DNS o dirección del servidor SMTP. |
| PuertoSMTP | SHORT | no | 587 | Puerto TCP del servidor SMTP; actualmente 587. |
| TipoSeguridad | TEXT(10) | no | "STARTTLS" | Seguridad de transporte: NINGUNA, STARTTLS o SSL. |
| TipoAutenticacion | TEXT(10) | no | "BASICA" | Autenticación SMTP: ANONIMA, BASICA o NTLM. |
| UsuarioSMTP | TEXT(255) | sí |  | Nombre de usuario utilizado para autenticarse en SMTP. |
| PasswordProtegida | LONGTEXT | sí |  | Contraseña SMTP cifrada mediante DPAPI. Nunca debe contener texto claro. |
| Remitente | TEXT(255) | sí |  | Dirección de correo utilizada en el encabezado From. |
| NombreRemitente | TEXT(120) | sí |  | Nombre visible asociado a la dirección remitente. |
| ResponderA | TEXT(255) | sí |  | Dirección Reply-To opcional. |
| CCPredeterminado | TEXT(255) | sí |  | Destinatarios en copia aplicados de forma predeterminada. |
| CCOPredeterminado | TEXT(255) | sí |  | Destinatarios en copia oculta aplicados de forma predeterminada. |
| AsuntoPlantilla | TEXT(255) | sí |  | Plantilla predeterminada del asunto; puede contener variables como {NumeroFactura} o {NombreEmpresa}. |
| CuerpoPlantilla | LONGTEXT | sí |  | Plantilla predeterminada del cuerpo del mensaje. |
| FormatoCuerpo | TEXT(5) | no | "HTML" | Formato del mensaje: TEXTO o HTML. |
| TimeoutSegundos | SHORT | sí | 60 | Tiempo máximo de espera de la operación SMTP, en segundos. |
| FechaModificacion | DATETIME | sí | Now() | Fecha y hora de la última modificación. |
| OperadorModificacion | TEXT(30) | sí |  | Usuario u operador que realizó la última modificación. |

Índices:
- FK_Sociedades_ConfiguracionCorreo: IdSociedad
- PK_ConfiguracionCorreo (clave primaria): IdConfiguracionCorreo
- UX_ConfiguracionCorreo_IdEmpresa (único): IdSociedad

Relaciones:
- FK_Sociedades_ConfiguracionCorreo: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## ConfiguracionMailDispatcher

- Dueño funcional: `correo`
- Buzón receptor del ProConta anterior (Mail Dispatcher) por ejercicio: servidores, límites y frecuencia. El programa actual no la usa; la cuenta de correo está en CuentasCorreo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConfiguracionMail | COUNTER | no |  | Identificador autonumérico de la configuración. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio del buzón. |
| Activo | YESNO | no |  | No: el buzón no se lee. |
| DireccionReceptora | TEXT(254) | no |  | Dirección del buzón que recibe los documentos. |
| NombreVisible | TEXT(150) | sí |  | Nombre que acompaña a la dirección. |
| ServidorPop3 | TEXT(255) | no |  | Servidor POP3 del buzón. |
| PuertoPop3 | LONG | no |  | Puerto POP3. |
| TlsPop3 | TEXT(30) | no |  | Cifrado de la conexión POP3. |
| UsuarioPop3 | TEXT(254) | no |  | Usuario del buzón POP3. |
| ServidorSmtp | TEXT(255) | no |  | Servidor SMTP para responder. |
| PuertoSmtp | LONG | no |  | Puerto SMTP. |
| TlsSmtp | TEXT(30) | no |  | Cifrado de la conexión SMTP. |
| AutenticarSmtp | YESNO | no |  | Sí: el servidor SMTP pide usuario y contraseña. |
| UsuarioSmtp | TEXT(254) | sí |  | Usuario del servidor SMTP. |
| ReferenciaSecreto | TEXT(255) | no |  | Referencia a la contraseña guardada fuera de la BD; la BD no contiene la contraseña. |
| DireccionRemitente | TEXT(254) | no |  | Dirección desde la que se responde. |
| DireccionRespuesta | TEXT(254) | sí |  | Dirección a la que se piden las respuestas. |
| IntervaloMinutos | LONG | no |  | Cada cuántos minutos se lee el buzón. |
| EliminarTrasProcesar | YESNO | no |  | Sí: borra del servidor los mensajes procesados. |
| TiempoEsperaSegundos | LONG | no |  | Segundos de espera máxima de las conexiones. |
| TamanoMaximoMensajeBytes | LONG | no |  | Tamaño máximo de un mensaje que se procesa. |
| NumeroMaximoAdjuntos | LONG | no |  | Número máximo de adjuntos que se procesan por mensaje. |
| TamanoMaximoAdjuntoBytes | LONG | no |  | Tamaño máximo de un adjunto que se procesa. |

Índices:
- FK_ConfigMail_SociedadEjercicio: IdSociedadEjercicio
- PK_ConfiguracionMail (clave primaria): IdConfiguracionMail
- UX_ConfigMail_DireccionActiva (único): DireccionReceptora
- UX_ConfigMail_SociedadEjercicio (único): IdSociedadEjercicio

Relaciones:
- FK_ConfigMail_SociedadEjercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## CuentasCorreo

- Dueño funcional: `correo/envio`
- Cuenta de correo de cada empresa y ejercicio: envía por SMTP y recibe por POP3, con la contraseña cifrada.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentaCorreo | COUNTER | no |  | Identificador autonumérico de la cuenta. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio de la cuenta. |
| Activa | YESNO | no |  | No: no se envía ni se recibe nada con esta cuenta; los correos pendientes esperan. |
| Direccion | TEXT(254) | no |  | Dirección de correo de la cuenta; es el remitente de los mensajes. |
| NombreVisible | TEXT(150) | sí |  | Nombre que ve el destinatario junto a la dirección. |
| Usuario | TEXT(254) | sí |  | Usuario para iniciar sesión en los servidores; vacío: la propia dirección. |
| SecretoProtegido | LONGTEXT | sí |  | Contraseña cifrada con la protección de datos de Windows; no se puede leer fuera de este equipo y usuario. |
| ResponderA | TEXT(254) | sí |  | Dirección a la que se piden las respuestas; vacía: la de la cuenta. |
| ServidorSmtp | TEXT(255) | sí |  | Servidor de correo saliente. |
| PuertoSmtp | LONG | no |  | Puerto SMTP (587 con STARTTLS, 465 con TLS). |
| SeguridadSmtp | TEXT(15) | no |  | Cifrado de la conexión SMTP: StartTls o Tls. Nunca sin cifrar. |
| ServidorPop3 | TEXT(255) | sí |  | Servidor de correo entrante; vacío: la cuenta no recibe. |
| PuertoPop3 | LONG | no |  | Puerto POP3 (110 con STARTTLS, 995 con TLS). |
| SeguridadPop3 | TEXT(15) | no |  | Cifrado de la conexión POP3: StartTls o Tls. Nunca sin cifrar. |
| EliminarTrasProcesar | YESNO | no |  | Sí: borra del servidor los mensajes recibidos ya procesados. |
| IntervaloRecepcionMinutos | LONG | no |  | Cada cuántos minutos se lee el buzón. |
| TiempoEsperaSegundos | LONG | no |  | Segundos de espera máxima de las conexiones con los servidores. |
| Version | LONG | no |  | Número de versión de la cuenta; sube en cada cambio y evita que dos personas se pisen al guardar a la vez. |
| FechaModificacion | DATETIME | sí |  | Fecha y hora del último cambio. |
| OperadorModificacion | TEXT(30) | sí |  | Operador que hizo el último cambio. |

Índices:
- FK_CuentasCorreo_SociedadEjercicio: IdSociedadEjercicio
- PK_CuentasCorreo (clave primaria): IdCuentaCorreo
- UX_CuentasCorreo_SociedadEjercicio (único): IdSociedadEjercicio

Relaciones:
- FK_CuentasCorreo_SociedadEjercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## DestinatariosMensajeCorreo

- Dueño funcional: `correo/envio`
- Destinatarios de cada correo enviado, con el campo en que van y lo que respondió el servidor.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdDestinatarioMensaje | COUNTER | no |  | Identificador autonumérico del destinatario. |
| IdMensajeCorreo | LONG | no |  | Mensaje al que pertenece. |
| Tipo | TEXT(4) | no |  | Campo en que va: Para, Cc o Cco. |
| Direccion | TEXT(254) | no |  | Dirección del destinatario (la real, aunque el correo se desvíe en pruebas). |
| Nombre | TEXT(150) | sí |  | Nombre del destinatario. |
| Resultado | TEXT(15) | no |  | Resultado en el último intento: SinResultado, Aceptado o Rechazado. |
| RespuestaServidor | TEXT(255) | sí |  | Respuesta del servidor SMTP para este destinatario. |

Índices:
- FK_DestinatariosMensaje_Mensaje: IdMensajeCorreo
- IX_DestinatariosMensaje_Mensaje: IdMensajeCorreo
- PK_DestinatariosMensajeCorreo (clave primaria): IdDestinatarioMensaje

Relaciones:
- FK_DestinatariosMensaje_Mensaje: (IdMensajeCorreo) → MensajesCorreo (IdMensajeCorreo); borrado NO ACTION, actualización NO ACTION

## EnviosCorreo

- Dueño funcional: `correo`
- Historial general de intentos de envío de correo realizados por ProConta.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdEnvioCorreo | COUNTER | no |  | Identificador autonumérico del intento de envío. |
| IdSociedad | TEXT(3) | no |  | Empresa remitente del correo. |
| TipoCorreo | TEXT(20) | no | "FACTURA" | Finalidad del mensaje, definida en TiposCorreo. |
| IdFactura | LONG | sí |  | Factura relacionada cuando TipoCorreo=FACTURA; puede quedar vacío para otros mensajes. |
| NumeroIntento | SHORT | no | 1 | Número correlativo de intento para la factura o comunicación. |
| FechaHoraPreparacion | DATETIME | sí | Now() | Fecha y hora en que se preparó el mensaje. |
| FechaHoraEnvio | DATETIME | sí |  | Fecha y hora en que el motor confirmó el envío al servidor SMTP. |
| Remitente | TEXT(255) | sí |  | Dirección remitente congelada para este intento. |
| Destinatario | TEXT(255) | no |  | Destinatario o destinatarios principales congelados para este intento. |
| CC | TEXT(255) | sí |  | Destinatarios en copia congelados. |
| CCO | TEXT(255) | sí |  | Destinatarios en copia oculta congelados. |
| Asunto | TEXT(255) | no |  | Asunto definitivo enviado. |
| Cuerpo | LONGTEXT | sí |  | Cuerpo definitivo enviado. |
| FormatoCuerpo | TEXT(5) | no | "HTML" | Formato del cuerpo: TEXTO o HTML. |
| ArchivoAdjunto | TEXT(255) | sí |  | Ruta del archivo adjunto principal utilizado en el envío. |
| Estado | TEXT(10) | no | "PENDIENTE" | Estado del intento: PENDIENTE, ENVIANDO, ENVIADO, ERROR o CANCELADO. |
| MotorCorreo | TEXT(15) | sí | "CDO" | Motor que realizó el intento, inicialmente CDO. |
| IdMensajeServidor | TEXT(255) | sí |  | Identificador del mensaje si el motor o servidor SMTP lo proporciona. |
| DescripcionError | LONGTEXT | sí |  | Detalle completo del error producido durante la preparación o el envío. |
| Operador | TEXT(30) | sí |  | Usuario u operador que inició el envío. |
| IdPlantillaCorreo | LONG | sí |  | Plantilla especifica utilizada para generar el mensaje; queda vacio si se usaron los valores predeterminados o un contenido proporcionado por el emisor. |
| IdContrato | LONG | sí |  | Contrato al que corresponde el correo, cuando se trate de un aviso contractual. |

Índices:
- FK_EnviosCorreo_Contratos: IdContrato
- FK_EnviosCorreo_Facturas: IdFactura
- FK_EnviosCorreo_PlantillasCorreo: IdPlantillaCorreo
- FK_EnviosCorreo_TiposCorreo: TipoCorreo
- FK_Sociedades_EnviosCorreo: IdSociedad
- IX_EnviosCorreo_Estado: Estado
- IX_EnviosCorreo_FechaHoraEnvio: FechaHoraEnvio
- IX_EnviosCorreo_IdEmpresa: IdSociedad
- IX_EnviosCorreo_IdFactura: IdFactura
- IX_EnviosCorreo_IdPlantillaCorreo: IdPlantillaCorreo
- PK_EnviosCorreo (clave primaria): IdEnvioCorreo
- UX_EnviosCorreo_FacturaIntento (único): IdFactura, NumeroIntento

Relaciones:
- FK_EnviosCorreo_Contratos: (IdContrato) → Contratos (IdContrato); borrado NO ACTION, actualización NO ACTION
- FK_EnviosCorreo_Facturas: (IdFactura) → Facturas (IdFactura); borrado NO ACTION, actualización NO ACTION
- FK_EnviosCorreo_PlantillasCorreo: (IdPlantillaCorreo) → PlantillasCorreo (IdPlantillaCorreo); borrado NO ACTION, actualización NO ACTION
- FK_EnviosCorreo_TiposCorreo: (TipoCorreo) → TiposCorreo (TipoCorreo); borrado NO ACTION, actualización NO ACTION
- FK_Sociedades_EnviosCorreo: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## IntentosMensajeCorreo

- Dueño funcional: `correo/envio`
- Cada intento de enviar un correo: cuándo, hasta qué fase llegó y qué respondió el servidor.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIntentoMensaje | COUNTER | no |  | Identificador autonumérico del intento. |
| IdMensajeCorreo | LONG | no |  | Mensaje que se intentó enviar. |
| Numero | LONG | no |  | Número del intento (1 el primero). |
| Inicio | DATETIME | no |  | Fecha y hora en que empezó. |
| Fin | DATETIME | sí |  | Fecha y hora en que terminó; vacía si se cortó. |
| Resultado | TEXT(20) | no |  | Resultado del intento: EnCurso, Aceptado, AceptadoEnParte, Fallido o Incierto. |
| Fase | TEXT(20) | sí |  | Fase a la que llegó: Preparación, conexión, autenticación, envío… |
| RespuestaServidor | TEXT(255) | sí |  | Última respuesta del servidor SMTP. |
| Detalle | LONGTEXT | sí |  | Detalle técnico del resultado o del error. |
| Operador | TEXT(30) | sí |  | Operador de la sesión que hizo el intento. |

Índices:
- FK_IntentosMensaje_Mensaje: IdMensajeCorreo
- PK_IntentosMensajeCorreo (clave primaria): IdIntentoMensaje
- UX_IntentosMensaje_Numero (único): IdMensajeCorreo, Numero

Relaciones:
- FK_IntentosMensaje_Mensaje: (IdMensajeCorreo) → MensajesCorreo (IdMensajeCorreo); borrado NO ACTION, actualización NO ACTION

## LotesCorreo

- Dueño funcional: `correo/envio`
- Envíos de varios correos de una vez (p. ej. las facturas de un mes), para ver su resumen conjunto.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLoteCorreo | COUNTER | no |  | Identificador autonumérico del lote. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio del lote. |
| Descripcion | TEXT(255) | no |  | Qué se envió en el lote. |
| Origen | TEXT(30) | no |  | Proceso que creó el lote (p. ej. el envío de facturas). |
| FechaCreacion | DATETIME | no |  | Fecha y hora en que se creó. |
| Operador | TEXT(30) | no |  | Operador que lo lanzó. |

Índices:
- FK_LotesCorreo_SociedadEjercicio: IdSociedadEjercicio
- PK_LotesCorreo (clave primaria): IdLoteCorreo

Relaciones:
- FK_LotesCorreo_SociedadEjercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## MensajesCorreo

- Dueño funcional: `correo/envio`
- Cola y registro de los correos enviados por el programa: remitente, asunto, cuerpo, origen (factura, tercero…) y estado del envío.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdMensajeCorreo | COUNTER | no |  | Identificador autonumérico del mensaje. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio desde los que se envía; no cambia aunque luego se cambie de empresa activa. |
| IdCuentaCorreo | LONG | sí |  | Cuenta de correo que lo envía. |
| IdLoteCorreo | LONG | sí |  | Lote al que pertenece; vacío si se envió solo. |
| TipoCorreo | TEXT(20) | no |  | Tipo de correo (TiposCorreo): FACTURA, OTRO… |
| TipoOrigen | TEXT(20) | sí |  | Qué lo originó («Factura», «Tercero»…), para abrirlo desde el registro. |
| IdOrigen | LONG | sí |  | Identificador del registro que lo originó. |
| ReferenciaOrigen | TEXT(150) | sí |  | Texto con que se reconoce el origen (número de factura, nombre del tercero). |
| MessageId | TEXT(255) | no |  | Identificador Message-ID del mensaje en internet. |
| Remitente | TEXT(254) | no |  | Dirección del remitente. |
| NombreRemitente | TEXT(150) | sí |  | Nombre del remitente. |
| ResponderA | TEXT(254) | sí |  | Dirección a la que se piden las respuestas. |
| Asunto | TEXT(255) | no |  | Asunto del mensaje. |
| CuerpoHtml | LONGTEXT | sí |  | Cuerpo del mensaje en HTML. |
| CuerpoTexto | LONGTEXT | sí |  | Cuerpo del mensaje en texto plano. |
| Estado | TEXT(20) | no |  | Estado del envío (no de la entrega en el buzón): Pendiente, EnProceso, Aceptado, AceptadoEnParte, Fallido, Incierto o Cancelado. |
| NumeroIntentos | LONG | no |  | Intentos de envío hechos. |
| ProximoIntento | DATETIME | sí |  | Cuándo se volverá a intentar, si está pendiente de reintento. |
| FechaCreacion | DATETIME | no |  | Fecha y hora en que se puso en la cola. |
| FechaAceptacion | DATETIME | sí |  | Fecha y hora en que el servidor SMTP lo aceptó. |
| Operador | TEXT(30) | no |  | Operador que lo envió. |
| IdMensajeOriginal | LONG | sí |  | Mensaje del que es reenvío o respuesta. |
| DesviadoA | TEXT(254) | sí |  | Dirección a la que se desvió en pruebas (Configuracion.CorreoDesviarA); vacía si salió a sus destinatarios. |
| UltimoError | LONGTEXT | sí |  | Último error de envío. |
| ResueltoPor | TEXT(30) | sí |  | Operador que dio por resuelto un envío fallido o incierto. |
| FechaResolucion | DATETIME | sí |  | Fecha y hora en que se dio por resuelto. |
| MotivoResolucion | TEXT(255) | sí |  | Por qué se dio por resuelto. |
| Version | LONG | no |  | Número de versión del mensaje; evita que dos sesiones lo procesen a la vez. |

Índices:
- FK_MensajesCorreo_Cuenta: IdCuentaCorreo
- FK_MensajesCorreo_Lote: IdLoteCorreo
- FK_MensajesCorreo_Original: IdMensajeOriginal
- FK_MensajesCorreo_SociedadEjercicio: IdSociedadEjercicio
- FK_MensajesCorreo_Tipo: TipoCorreo
- IX_MensajesCorreo_Cola: Estado, ProximoIntento
- IX_MensajesCorreo_Origen: TipoOrigen, IdOrigen
- IX_MensajesCorreo_SociedadEjercicio: IdSociedadEjercicio, FechaCreacion
- PK_MensajesCorreo (clave primaria): IdMensajeCorreo
- UX_MensajesCorreo_MessageId (único): MessageId

Relaciones:
- FK_MensajesCorreo_Cuenta: (IdCuentaCorreo) → CuentasCorreo (IdCuentaCorreo); borrado NO ACTION, actualización NO ACTION
- FK_MensajesCorreo_Lote: (IdLoteCorreo) → LotesCorreo (IdLoteCorreo); borrado NO ACTION, actualización NO ACTION
- FK_MensajesCorreo_Original: (IdMensajeOriginal) → MensajesCorreo (IdMensajeCorreo); borrado NO ACTION, actualización NO ACTION
- FK_MensajesCorreo_SociedadEjercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION
- FK_MensajesCorreo_Tipo: (TipoCorreo) → TiposCorreo (TipoCorreo); borrado NO ACTION, actualización NO ACTION

## MensajesRecibidosCorreo

- Dueño funcional: `correo/recepcion`
- Correos recibidos en el buzón POP3 de cada cuenta, con su copia .eml y sus hitos (procesado, respondido, borrado del servidor).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdMensajeRecibido | COUNTER | no |  | Identificador autonumérico del mensaje recibido. |
| IdCuentaCorreo | LONG | no |  | Cuenta que lo recibió. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio de la cuenta. |
| Uidl | TEXT(255) | no |  | Identificador del mensaje en el servidor POP3; con la cuenta evita descargarlo dos veces. |
| MessageId | TEXT(255) | sí |  | Identificador Message-ID del mensaje. |
| Remitente | TEXT(254) | sí |  | Dirección del remitente. |
| NombreRemitente | TEXT(150) | sí |  | Nombre del remitente. |
| Asunto | TEXT(255) | sí |  | Asunto del mensaje. |
| FechaMensaje | DATETIME | sí |  | Fecha que lleva el mensaje. |
| FechaRecepcion | DATETIME | no |  | Fecha y hora en que se descargó. |
| TamanoBytes | LONG | no |  | Tamaño del mensaje en bytes. |
| Huella | TEXT(64) | no |  | Huella SHA-256 del mensaje. |
| RutaEml | TEXT(255) | no |  | Ruta de la copia .eml, relativa a la carpeta de documentos de la empresa. |
| Estado | TEXT(25) | no |  | Descargado, Procesado, EnEspera, ConIncidencia, NoAutorizado (remitente no autorizado) o Ignorado. |
| Resumen | LONGTEXT | sí |  | Resumen de lo que se hizo con el mensaje. |
| IdMensajeRespuesta | LONG | sí |  | Correo de respuesta enviado al remitente. |
| EliminadoServidor | YESNO | no |  | Sí: ya se borró del servidor POP3. |
| FechaEliminacion | DATETIME | sí |  | Fecha y hora en que se borró del servidor. |
| FechaProceso | DATETIME | sí |  | Fecha y hora en que se procesó. |
| Version | LONG | no |  | Número de versión del mensaje; evita que dos sesiones lo procesen a la vez. |

Índices:
- FK_MensajesRecibidos_Cuenta: IdCuentaCorreo
- FK_MensajesRecibidos_Respuesta: IdMensajeRespuesta
- FK_MensajesRecibidos_SociedadEjercicio: IdSociedadEjercicio
- IX_MensajesRecibidos_SociedadEjercicio: IdSociedadEjercicio, FechaRecepcion
- PK_MensajesRecibidosCorreo (clave primaria): IdMensajeRecibido
- UX_MensajesRecibidos_CuentaUidl (único): IdCuentaCorreo, Uidl

Relaciones:
- FK_MensajesRecibidos_Cuenta: (IdCuentaCorreo) → CuentasCorreo (IdCuentaCorreo); borrado NO ACTION, actualización NO ACTION
- FK_MensajesRecibidos_Respuesta: (IdMensajeRespuesta) → MensajesCorreo (IdMensajeCorreo); borrado NO ACTION, actualización NO ACTION
- FK_MensajesRecibidos_SociedadEjercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## OrigenesMensajeCorreo

- Dueño funcional: `correo/envio`
- Todo lo que originó un correo cuando son varias cosas (varias facturas en un mismo mensaje); el primero también está en MensajesCorreo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdOrigenMensajeCorreo | COUNTER | no |  | Identificador autonumérico. |
| IdMensajeCorreo | LONG | no |  | Mensaje de correo (MensajesCorreo). |
| TipoOrigen | TEXT(20) | no |  | Qué lo originó («Factura»…), para encontrar el correo desde ese registro. |
| IdOrigen | LONG | no |  | Identificador del registro que lo originó. |
| ReferenciaOrigen | TEXT(150) | sí |  | Texto con que se reconoce (número de factura). |

Índices:
- FK_OrigenesMensaje_Mensaje: IdMensajeCorreo
- IX_OrigenesMensaje_Mensaje: IdMensajeCorreo
- IX_OrigenesMensaje_Origen: TipoOrigen, IdOrigen
- PK_OrigenesMensajeCorreo (clave primaria): IdOrigenMensajeCorreo

Relaciones:
- FK_OrigenesMensaje_Mensaje: (IdMensajeCorreo) → MensajesCorreo (IdMensajeCorreo); borrado NO ACTION, actualización NO ACTION

## PlantillasCorreo

- Dueño funcional: `correo`
- Plantillas especificas de asunto y cuerpo por empresa y tipo de correo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPlantillaCorreo | COUNTER | no |  | Identificador autonumerico interno de la plantilla. |
| IdSociedad | TEXT(3) | no |  | Empresa propietaria de la plantilla. |
| TipoCorreo | TEXT(20) | no |  | Finalidad del mensaje a la que se aplica la plantilla. |
| Asunto | TEXT(255) | no |  | Plantilla del asunto. Puede contener variables entre llaves reconocidas por el emisor. |
| Cuerpo | LONGTEXT | sí |  | Plantilla del cuerpo. Puede contener variables entre llaves reconocidas por el emisor. |
| FormatoCuerpo | TEXT(5) | no | "HTML" | Formato del cuerpo: TEXTO o HTML. |
| Activo | YESNO | no | True | Indica si la plantilla se utiliza. Si esta inactiva se usan los valores predeterminados de ConfiguracionCorreo. |
| FechaModificacion | DATETIME | sí | Now() | Fecha y hora de la ultima modificacion de la plantilla. |
| OperadorModificacion | TEXT(30) | sí |  | Usuario u operador que realizo la ultima modificacion. |

Índices:
- FK_PlantillasCorreo_TiposCorreo: TipoCorreo
- FK_Sociedades_PlantillasCorreo: IdSociedad
- IX_PlantillasCorreo_TipoCorreo: TipoCorreo
- PK_PlantillasCorreo (clave primaria): IdPlantillaCorreo
- UX_PlantillasCorreo_EmpresaTipo (único): IdSociedad, TipoCorreo

Relaciones:
- FK_PlantillasCorreo_TiposCorreo: (TipoCorreo) → TiposCorreo (TipoCorreo); borrado NO ACTION, actualización NO ACTION
- FK_Sociedades_PlantillasCorreo: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## ProcesamientosMailDispatcher

- Dueño funcional: `correo`
- Mensajes procesados por el buzón receptor del ProConta anterior (Mail Dispatcher). El programa actual no la usa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdProcesamientoMail | COUNTER | no |  | Identificador autonumérico del procesamiento. |
| ClaveIdempotencia | TEXT(255) | no |  | Clave única para reanudar un mensaje sin procesarlo dos veces. |
| UidlPop3 | TEXT(255) | sí |  | Identificador del mensaje en el servidor POP3. |
| MessageId | TEXT(255) | sí |  | Identificador Message-ID del mensaje. |
| HashContenido | TEXT(64) | no |  | Huella SHA-256 del mensaje. |
| IdConfiguracionMail | LONG | no |  | Buzón que lo recibió. |
| Estado | TEXT(40) | no |  | Estado del procesamiento. |
| EsErrorTransitorio | YESNO | no |  | Sí: el error puede resolverse reintentando. |
| FechaHoraInicio | DATETIME | no |  | Fecha y hora en que empezó a procesarse. |
| FechaHoraFin | DATETIME | sí |  | Fecha y hora en que terminó. |
| Remitente | TEXT(254) | sí |  | Dirección del remitente. |
| Asunto | LONGTEXT | sí |  | Asunto del mensaje. |
| Detalle | LONGTEXT | sí |  | Detalle del resultado o del error. |

Índices:
- FK_ProcesamientoMail_Config: IdConfiguracionMail
- PK_ProcesamientosMail (clave primaria): IdProcesamientoMail
- UX_ProcesamientosMail_Clave (único): ClaveIdempotencia
- UX_ProcesamientosMail_Uidl (único): IdConfiguracionMail, UidlPop3

Relaciones:
- FK_ProcesamientoMail_Config: (IdConfiguracionMail) → ConfiguracionMailDispatcher (IdConfiguracionMail); borrado NO ACTION, actualización NO ACTION

## RemitentesAutorizadosCorreo

- Dueño funcional: `correo/recepcion`
- Remitentes de los que se aceptan correos en cada ejercicio, con permisos separados para importar documentos y para pedir informes.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRemitenteAutorizado | COUNTER | no |  | Identificador autonumérico del remitente. |
| IdSociedadEjercicio | LONG | no |  | Empresa y ejercicio en el que está autorizado. |
| Direccion | TEXT(254) | no |  | Dirección de correo autorizada. |
| Nombre | TEXT(150) | sí |  | Nombre del remitente. |
| PuedeImportar | YESNO | no |  | Sí: sus adjuntos se procesan (facturas, extractos…). |
| PuedePedirInformes | YESNO | no |  | Sí: puede pedir informes por correo. |
| Activo | YESNO | no |  | No: sus correos se tratan como de un remitente no autorizado. |

Índices:
- FK_Remitentes_SociedadEjercicio: IdSociedadEjercicio
- PK_RemitentesAutorizadosCorreo (clave primaria): IdRemitenteAutorizado
- UX_Remitentes_EjercicioDireccion (único): IdSociedadEjercicio, Direccion

Relaciones:
- FK_Remitentes_SociedadEjercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION

## TiposCorreo

- Dueño funcional: `correo`
- Catalogo de finalidades admitidas para los mensajes enviados por ProConta.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| TipoCorreo | TEXT(20) | no |  | Codigo estable del tipo de mensaje: FACTURA, CONTRATO, INCREMENTO IPC, AVISO u OTRO. |
| Descripcion | TEXT(120) | no |  | Descripcion funcional del tipo de correo. |
| Activo | YESNO | no | True | Indica si el tipo se puede seleccionar para nuevos mensajes. |

Índices:
- PK_TiposCorreo (clave primaria): TipoCorreo

## TurnosCorreo

- Dueño funcional: `correo/envio`
- Turno que impide que dos sesiones procesen a la vez la cola de salida o la de entrada del correo.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| Clave | TEXT(30) | no |  | Cola a la que se refiere: COLA_SALIDA o COLA_ENTRADA. |
| Propietario | TEXT(100) | no |  | Sesión (equipo y proceso) que tiene el turno. |
| CaducaEn | DATETIME | no |  | Hasta cuándo vale el turno; pasada esa hora, otra sesión puede quedárselo. |

Índices:
- PK_TurnosCorreo (clave primaria): Clave

