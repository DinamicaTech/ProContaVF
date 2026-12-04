<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · documentos

## Documentos

- Dueño funcional: `documentos`
- Documentos de cada sociedad (documentos): el documento lógico; sus ficheros están en DocumentosVersiones y sus vínculos en DocumentosVinculos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdDocumento | COUNTER | no |  | Identificador del documento. |
| IdSociedad | TEXT(3) | no |  | Sociedad dueña del documento. |
| Tipo | TEXT(20) | sí |  | Tipo de documento (TiposDocumento). Vacío mientras está por clasificar y no se ha propuesto. |
| Titulo | TEXT(200) | no |  | Título; es también el nombre del fichero archivado. |
| FechaDocumento | DATETIME | sí |  | Fecha del propio documento (la de presentación, la de la notificación, la de la escritura…). |
| Ejercicio | SHORT | sí |  | Año del documento, para filtrar y para la subcarpeta del año. |
| Estado | TEXT(15) | no |  | POR_CLASIFICAR: añadido, pendiente de revisar y archivar (bandeja); ARCHIVADO: en su carpeta definitiva. |
| Origen | TEXT(20) | no |  | Quién lo produjo: MANUAL (subido por el operador) o el módulo que lo generó (FACTURA_VENTA, PRESENTACION…). |
| Notas | LONGTEXT | sí |  | Notas libres del operador. |
| Propuesta | LONGTEXT | sí |  | Lo que el programa leyó del fichero al añadirlo: grado de confianza (ALTA, MEDIA, NINGUNA, COMPRA) y el motivo, para la bandeja. |
| FechaAlta | DATETIME | no |  | Cuándo se añadió. |
| OperadorAlta | TEXT(100) | sí |  | Operador que lo añadió. |
| FechaModificacion | DATETIME | sí |  | Último cambio de sus datos o vínculos. |
| OperadorModificacion | TEXT(100) | sí |  | Operador del último cambio. |

Índices:
- FK_Documentos_Tipo: Tipo
- IX_Documentos_SociedadEstado: IdSociedad, Estado, FechaDocumento
- PK_Documentos (clave primaria): IdDocumento

Relaciones:
- FK_Documentos_Tipo: (Tipo) → TiposDocumento (Codigo); borrado NO ACTION, actualización NO ACTION

## DocumentosVersiones

- Dueño funcional: `documentos`
- Versiones de cada documento (documentos): cada una es un fichero inmutable en disco; los envíos apuntan a la versión exacta.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdVersionDocumento | COUNTER | no |  | Identificador de la versión. |
| IdDocumento | LONG | no |  | Documento. |
| NumeroVersion | SHORT | no |  | Número de versión (1, 2…); la mayor es la vigente. |
| Ruta | TEXT(255) | no |  | Ruta del fichero, relativa a la carpeta de documentos de la empresa (Sociedades.RutaDocumentos); completa solo si el fichero está fuera de ella. |
| NombreOriginal | TEXT(255) | sí |  | Nombre del fichero tal como llegó. |
| Extension | TEXT(10) | sí |  | Extensión del fichero (.pdf, .jpg…). |
| TamanoBytes | LONG | no |  | Tamaño del fichero en bytes. |
| Huella | TEXT(64) | no |  | SHA-256 del contenido en hexadecimal: detecta duplicados y comprueba que el fichero no ha cambiado. |
| FechaAlta | DATETIME | no |  | Cuándo se guardó la versión. |
| Operador | TEXT(100) | sí |  | Operador que la guardó. |
| Motivo | TEXT(255) | sí |  | Motivo de la versión («Alta», «Versión firmada»…). |

Índices:
- FK_DocumentosVersiones_Documento: IdDocumento
- IX_DocumentosVersiones_Huella: Huella
- PK_DocumentosVersiones (clave primaria): IdVersionDocumento
- UX_DocumentosVersiones_Numero (único): IdDocumento, NumeroVersion

Relaciones:
- FK_DocumentosVersiones_Documento: (IdDocumento) → Documentos (IdDocumento); borrado NO ACTION, actualización NO ACTION

## DocumentosVinculos

- Dueño funcional: `documentos`
- Vínculos de los documentos con otros registros (documentos): una sola tabla con el tipo de entidad y su Id o su clave.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdVinculoDocumento | COUNTER | no |  | Identificador del vínculo. |
| IdDocumento | LONG | no |  | Documento. |
| TipoEntidad | TEXT(20) | no |  | EMPRESA, EJERCICIO, MODELO, TERCERO, ACTIVO, FACTURA_VENTA, FACTURA_COMPRA, ASIENTO… |
| IdEntidad | LONG | sí |  | Id del registro vinculado (IdSociedadEjercicio, IdTercero, IdActivo, IdFactura, IdRegistro, IdAsiento…). |
| ClaveEntidad | TEXT(40) | sí |  | Clave del registro cuando no tiene Id: «modelo\|ejercicio\|periodo» en un modelo (303\|2026\|2T) y el código de la sociedad en la empresa. |
| Etiqueta | TEXT(200) | sí |  | Texto del registro vinculado al vincularlo (por ejemplo «303 · 2T 2026»), para enseñarlo aunque el registro cambie o desaparezca. |
| FechaAlta | DATETIME | no |  | Cuándo se vinculó. |
| Operador | TEXT(100) | sí |  | Operador que lo vinculó. |

Índices:
- FK_DocumentosVinculos_Documento: IdDocumento
- IX_DocumentosVinculos_Clave: TipoEntidad, ClaveEntidad
- IX_DocumentosVinculos_Documento: IdDocumento
- IX_DocumentosVinculos_Id: TipoEntidad, IdEntidad
- PK_DocumentosVinculos (clave primaria): IdVinculoDocumento

Relaciones:
- FK_DocumentosVinculos_Documento: (IdDocumento) → Documentos (IdDocumento); borrado NO ACTION, actualización NO ACTION

## TiposDocumento

- Dueño funcional: `documentos`
- Tipos de documento del gestor documental (documentos): su nombre, la subcarpeta donde se archivan los que se suben a mano y el orden.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| Codigo | TEXT(20) | sí |  | Código estable del tipo (MODELO, NOTIFICACION, ESCRITURA, ACTA, CONTRATO, CERTIFICADO, FACTURA_VENTA…). |
| Nombre | TEXT(60) | no |  | Nombre que ve el operador. |
| Carpeta | TEXT(60) | no |  | Subcarpeta de «Documentos» (dentro de la carpeta de documentos de la empresa) donde se archivan los que se suben a mano. |
| Orden | SHORT | no |  | Orden en las listas. |
| PorAnio | YESNO | no |  | Si se archivan en una subcarpeta por año (Documentos › año › Modelos) o en una común a todos los años (Documentos › Empresa). |
| Manual | YESNO | no |  | Si el operador puede elegirlo al subir un documento; los demás los pone el módulo que produce el documento. |
| Activo | YESNO | no |  | Si el tipo se puede usar. |

Índices:
- PK_TiposDocumento (clave primaria): Codigo

