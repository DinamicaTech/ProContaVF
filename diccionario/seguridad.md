<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · seguridad

## AccesoSociedadesGrupo

- Dueño funcional: `seguridad/permisos`
- Sociedades a las que puede entrar cada grupo de operadores. Un operador ve las sociedades de sus grupos activos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdGrupoOperadores | LONG | no |  | Grupo de operadores al que se da acceso. |
| IdSociedad | TEXT(3) | no |  | Sociedad a la que puede entrar el grupo (todas sus ejercicios). |

Índices:
- FK_AccesoSociedadesGrupo_Grupo: IdGrupoOperadores
- FK_AccesoSociedadesGrupo_Sociedad: IdSociedad
- IX_AccesoSociedadesGrupo_Sociedad: IdSociedad
- PK_AccesoSociedadesGrupo (clave primaria): IdGrupoOperadores, IdSociedad

Relaciones:
- FK_AccesoSociedadesGrupo_Grupo: (IdGrupoOperadores) → GruposOperadores (IdGrupoOperadores); borrado NO ACTION, actualización NO ACTION
- FK_AccesoSociedadesGrupo_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## AuditoriaSeguridad

- Dueño funcional: `seguridad/acceso`
- Registro de los eventos de seguridad: entradas, salidas, intentos fallidos, cambios de contraseña y de operadores. Nunca guarda contraseñas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdAuditoriaSeguridad | COUNTER | no |  | Identificador autonumérico del evento. |
| FechaHora | DATETIME | no |  | Fecha y hora local del evento. |
| TipoEvento | TEXT(40) | no |  | Qué pasó: LOGIN_CORRECTO, LOGIN_FALLIDO, LOGOUT, CONTEXTO_SELECCIONADO, PRIMER_ADMINISTRADOR, CONTRASENA_QUITADA, OPERADOR_MOVIDO… |
| CodigoOperador | TEXT(50) | sí |  | Operador afectado por el evento, como texto (se conserva aunque el operador cambie o desaparezca). |
| Actor | TEXT(50) | sí |  | Operador o proceso que provocó el evento, si no es el mismo afectado. |
| Resultado | TEXT(30) | no |  | Resultado del evento (p. ej. CORRECTO o el motivo del rechazo). |
| Detalle | TEXT(255) | sí |  | Información adicional del evento, como la sociedad y el ejercicio elegidos. |

Índices:
- IX_AuditoriaSeguridad_FechaHora: FechaHora
- PK_AuditoriaSeguridad (clave primaria): IdAuditoriaSeguridad

## GruposOperadores

- Dueño funcional: `seguridad/permisos`
- Grupos de operadores. Los permisos de acciones y el acceso a sociedades se dan a grupos, no a operadores sueltos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdGrupoOperadores | COUNTER | no |  | Identificador autonumérico del grupo. |
| Codigo | TEXT(50) | no |  | Código estable del grupo (p. ej. ADMINISTRADORES); el programa lo usa para reconocer los grupos técnicos. |
| Nombre | TEXT(100) | no |  | Nombre del grupo que ve el operador. |
| Descripcion | TEXT(255) | sí |  | Para qué sirve el grupo. |
| Activo | YESNO | no |  | No: el grupo no da ningún permiso ni acceso a sus miembros. |

Índices:
- PK_GruposOperadores (clave primaria): IdGrupoOperadores
- UX_GruposOperadores_Codigo (único): Codigo

## OperadoresGrupos

- Dueño funcional: `seguridad/permisos`
- Grupos a los que pertenece cada operador.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdOperador | LONG | no |  | Operador miembro del grupo. |
| IdGrupoOperadores | LONG | no |  | Grupo al que pertenece. |

Índices:
- FK_OperadoresGrupos_Grupo: IdGrupoOperadores
- FK_OperadoresGrupos_Operador: IdOperador
- PK_OperadoresGrupos (clave primaria): IdOperador, IdGrupoOperadores

Relaciones:
- FK_OperadoresGrupos_Grupo: (IdGrupoOperadores) → GruposOperadores (IdGrupoOperadores); borrado NO ACTION, actualización NO ACTION
- FK_OperadoresGrupos_Operador: (IdOperador) → OperadoresSeguridad (IdOperador); borrado NO ACTION, actualización NO ACTION

## OperadoresSeguridad

- Dueño funcional: `seguridad/acceso`
- Rol «Operador ProConta» de un tercero persona física: con qué tercero entra, si está activo y su contraseña (hash). El nombre de acceso sale del nombre de pila del tercero, con los apellidos si otro operador se llama igual.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdOperador | COUNTER | no |  | Identificador autonumérico del operador. |
| Activo | YESNO | no |  | No: el operador no puede entrar en el programa. |
| HashPassword | BINARY(32) | sí |  | Resumen PBKDF2-SHA256 de la contraseña. Vacío: el operador no tiene contraseña y entra con ella en blanco. |
| SaltPassword | BINARY(16) | sí |  | Sal aleatoria propia del operador para calcular el resumen de la contraseña. |
| IteracionesPassword | LONG | sí |  | Iteraciones de PBKDF2 con que se calculó el resumen de la contraseña. |
| PasswordTemporal | YESNO | no |  | Sí: la contraseña es provisional y el operador debe cambiarla al entrar. |
| FechaHoraPassword | DATETIME | sí |  | Fecha y hora en que se puso o cambió la contraseña por última vez. |
| IdTercero | LONG | no |  | Tercero persona física que es este operador (uno por tercero). Su nombre y su correo son los del tercero. |

Índices:
- FK_OperadoresSeguridad_Tercero: IdTercero
- PK_OperadoresSeguridad (clave primaria): IdOperador
- UX_OperadoresSeguridad_IdTercero (único): IdTercero

Relaciones:
- FK_OperadoresSeguridad_Tercero: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## PermisosAccionesGrupo

- Dueño funcional: `seguridad/permisos`
- Grupos autorizados para cada acción protegida (p. ej. FACTURAS.VALIDAR). Una acción sin filas la puede hacer cualquier operador; con alguna, solo los grupos que la tienen.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPermisoAccion | COUNTER | no |  | Identificador autonumérico del permiso. |
| CodigoAccion | TEXT(60) | no |  | Código de la acción protegida (FACTURAS.EDITAR, FACTURAS.VALIDAR, MANTENIMIENTO.EDITAR, SEGURIDAD.OPERADORES…). |
| IdGrupoOperadores | LONG | no |  | Grupo que puede hacer la acción. |

Índices:
- FK_PermisosAcciones_Grupo: IdGrupoOperadores
- PK_PermisosAccionesGrupo (clave primaria): IdPermisoAccion
- UX_PermisosAcciones_AccionGrupo (único): CodigoAccion, IdGrupoOperadores

Relaciones:
- FK_PermisosAcciones_Grupo: (IdGrupoOperadores) → GruposOperadores (IdGrupoOperadores); borrado NO ACTION, actualización NO ACTION

## PreferenciasAccesoEjercicio

- Dueño funcional: `seguridad/acceso`
- Último ejercicio que eligió cada operador en cada sociedad, para proponerlo al volver a entrar. No da permisos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdOperador | LONG | no |  | Operador al que pertenece la preferencia. |
| IdSociedad | TEXT(3) | no |  | Sociedad a la que se refiere. |
| IdSociedadEjercicio | LONG | no |  | Último ejercicio elegido; al recuperarlo se vuelve a comprobar que el operador tiene acceso. |

Índices:
- FK_PreferenciasAccesoEjercicio_Ejercicio: IdSociedadEjercicio
- FK_PreferenciasAccesoEjercicio_Operador: IdOperador
- FK_PreferenciasAccesoEjercicio_Sociedad: IdSociedad
- PK_PreferenciasAccesoEjercicio (clave primaria): IdOperador, IdSociedad

Relaciones:
- FK_PreferenciasAccesoEjercicio_Ejercicio: (IdSociedadEjercicio) → SociedadesEjercicios (IdSociedadEjercicio); borrado NO ACTION, actualización NO ACTION
- FK_PreferenciasAccesoEjercicio_Operador: (IdOperador) → OperadoresSeguridad (IdOperador); borrado NO ACTION, actualización NO ACTION
- FK_PreferenciasAccesoEjercicio_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## PreferenciasAccesoOperador

- Dueño funcional: `seguridad/acceso`
- Última sociedad en la que entró cada operador, para proponerla al volver a entrar. No da permisos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdOperador | LONG | no |  | Operador al que pertenece la preferencia. |
| IdSociedad | TEXT(3) | no |  | Última sociedad elegida por el operador. |

Índices:
- FK_PreferenciasAccesoOperador_Operador: IdOperador
- FK_PreferenciasAccesoOperador_Sociedad: IdSociedad
- PK_PreferenciasAccesoOperador (clave primaria): IdOperador

Relaciones:
- FK_PreferenciasAccesoOperador_Operador: (IdOperador) → OperadoresSeguridad (IdOperador); borrado NO ACTION, actualización NO ACTION
- FK_PreferenciasAccesoOperador_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## RestriccionesReportsGrupo

- Dueño funcional: `seguridad/permisos`
- Informes que un grupo no puede sacar (restricción por denegación heredada del ProConta anterior). El programa actual todavía no la usa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdGrupoOperadores | LONG | no |  | Grupo al que se le niega el informe. |
| CodigoReport | TEXT(100) | no |  | Código del informe denegado. |

Índices:
- FK_RestriccionesReports_Grupo: IdGrupoOperadores
- PK_RestriccionesReportsGrupo (clave primaria): IdGrupoOperadores, CodigoReport

Relaciones:
- FK_RestriccionesReports_Grupo: (IdGrupoOperadores) → GruposOperadores (IdGrupoOperadores); borrado NO ACTION, actualización NO ACTION

