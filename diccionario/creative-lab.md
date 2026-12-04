<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · creative-lab

## ConversacionesIA

- Dueño funcional: `creative-lab/asistente-ia`
- Conversaciones con el asistente de IA dentro del programa, por empresa. Heredada del ProConta anterior; el programa actual no la usa (el asistente va por el conector de Claude Desktop).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConversacion | COUNTER | no |  | Identificador autonumérico de la conversación. |
| IdSociedad | TEXT(3) | no |  | Empresa de la conversación; no depende del ejercicio. |
| Titulo | TEXT(150) | no |  | Título de la conversación. |
| FechaCreacion | DATETIME | no |  | Fecha y hora en que empezó. |
| FechaActualizacion | DATETIME | no |  | Fecha y hora del último mensaje. |
| EstaActiva | YESNO | no |  | No: la conversación está archivada. |

Índices:
- IX_ConversacionesIA_SociedadFecha: IdSociedad, FechaActualizacion
- PK_ConversacionesIA (clave primaria): IdConversacion

## MensajesConversacionIA

- Dueño funcional: `creative-lab/asistente-ia`
- Mensajes de cada conversación con el asistente de IA. Heredada del ProConta anterior; el programa actual no la usa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdMensaje | COUNTER | no |  | Identificador autonumérico del mensaje. |
| IdConversacion | LONG | no |  | Conversación a la que pertenece. |
| OrdenMensaje | LONG | no |  | Posición del mensaje en la conversación. |
| Rol | BYTE | no |  | Quién escribe el mensaje (operador o asistente). |
| Contenido | LONGTEXT | no |  | Texto del mensaje. |
| FechaHora | DATETIME | no |  | Fecha y hora del mensaje. |

Índices:
- FK_MensajesConversacionIA_Conversacion: IdConversacion
- PK_MensajesConversacionIA (clave primaria): IdMensaje
- UX_MensajesConversacionIA_Orden (único): IdConversacion, OrdenMensaje

Relaciones:
- FK_MensajesConversacionIA_Conversacion: (IdConversacion) → ConversacionesIA (IdConversacion); borrado NO ACTION, actualización NO ACTION

