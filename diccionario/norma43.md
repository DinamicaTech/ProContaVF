<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · norma43

## Bancos

- Dueño funcional: `norma43`
- Bancos de cada empresa tal como venían de ContaSol, con su cuenta contable e IBAN. Heredada; las cuentas que usa el programa están en CuentasBancarias. Hoy está vacía.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdBanco | COUNTER | no |  | Identificador autonumérico del banco. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece el banco. |
| CodigoContaSol | TEXT(30) | no |  | Código del banco en ContaSol. |
| Nombre | TEXT(150) | no |  | Nombre del banco. |
| IdCuentaContable | LONG | sí |  | Subcuenta 572 del banco. |
| Iban | TEXT(34) | sí |  | IBAN de la cuenta. |
| Bic | TEXT(20) | sí |  | BIC (SWIFT) de la entidad. |
| Activo | YESNO | no |  | No: el banco ya no se usa. |

Índices:
- FK_Bancos_Cuenta: IdCuentaContable
- FK_Bancos_Sociedad: IdSociedad
- PK_Bancos (clave primaria): IdBanco
- UX_Bancos_SociedadCodigo (único): IdSociedad, CodigoContaSol

Relaciones:
- FK_Bancos_Cuenta: (IdCuentaContable) → CuentasContables (IdCuentaContable); borrado NO ACTION, actualización NO ACTION
- FK_Bancos_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## CobrosParcialesN43

- Dueño funcional: `norma43/conciliacion/plataformas`
- Cobros a trozos de una factura de venta (p. ej. una reserva que la plataforma paga en varias transferencias): cada línea que paga una parte sin completarla; la que completa el cobro va en Facturas.LineaN43.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCobroParcialN43 | COUNTER | no |  | Identificador autonumérico del cobro parcial. |
| IdFactura | LONG | no |  | Factura de venta cobrada en parte. |
| LineaN43 | LONG | no |  | Movimiento bancario que paga esa parte. |
| Importe | CURRENCY | no |  | Parte del movimiento que se aplica a la factura, en euros. |

Índices:
- FK_CobrosParcialesN43_Linea: LineaN43
- IX_CobrosParcialesN43_Linea: LineaN43
- PK_CobrosParcialesN43 (clave primaria): IdCobroParcialN43
- UX_CobrosParcialesN43_FacturaLinea (único): IdFactura, LineaN43

Relaciones:
- FK_CobrosParcialesN43_Linea: (LineaN43) → LineasExtractoBancario (IdLineaExtractoBancario); borrado NO ACTION, actualización NO ACTION

## ComplementosLineaExtractoBancario

- Dueño funcional: `norma43`
- Registros complementarios (tipo 23 y 24) de cada movimiento del fichero N43: conceptos adicionales y equivalencia en divisa.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdComplementoLineaExtracto | COUNTER | no |  | Identificador autonumérico del complemento. |
| IdLineaExtractoBancario | LONG | no |  | Movimiento al que complementa. |
| OrdinalComplemento | LONG | no |  | Orden del complemento dentro del movimiento. |
| NumeroLineaFisica | LONG | no |  | Número de línea en el fichero N43. |
| TipoRegistro | TEXT(2) | no |  | Tipo de registro de la norma 43: 23 (concepto complementario) o 24 (equivalencia de divisa). |
| CodigoDato | TEXT(2) | sí |  | Código de dato del registro complementario (01 a 05). |
| Concepto1 | TEXT(59) | sí |  | Primer bloque de texto del concepto complementario. |
| Concepto2 | TEXT(38) | sí |  | Segundo bloque de texto del concepto complementario. |
| Divisa | TEXT(3) | sí |  | Moneda original, en los registros de equivalencia de divisa. |
| Importe | CURRENCY | sí |  | Importe en la moneda original, en los registros de equivalencia de divisa. |
| TextoOriginal | TEXT(80) | no |  | Línea del fichero tal como venía. |

Índices:
- FK_Complementos_Linea: IdLineaExtractoBancario
- PK_ComplementosLineaExtracto (clave primaria): IdComplementoLineaExtracto
- UX_ComplementosLinea_Ordinal (único): IdLineaExtractoBancario, OrdinalComplemento

Relaciones:
- FK_Complementos_Linea: (IdLineaExtractoBancario) → LineasExtractoBancario (IdLineaExtractoBancario); borrado NO ACTION, actualización NO ACTION

## ConceptosN43

- Dueño funcional: `norma43/conciliacion`
- Tipos de movimiento bancario: traduce cada línea N43 (concepto común, sentido, texto, entidad y cuenta de destino) a su tipo y a la frase de la descripción del asiento.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdConceptoN43 | COUNTER | no |  | Identificador autonumérico del concepto. |
| CodigoConcepto | TEXT(2) | sí |  | Concepto común de la AEB (registro 22 del cuaderno 43, 00-99); vacío = cualquiera. |
| Sentido | TEXT(1) | sí |  | D cargo, H abono; vacío = los dos. |
| Entidad | TEXT(4) | sí |  | Código de la entidad bancaria del extracto (0049 Santander, 2100 La Caixa…); vacío = cualquiera. |
| PatronTexto | TEXT(100) | sí |  | Texto que debe contener el concepto del banco, con * como comodín (sin distinguir mayúsculas); vacío = cualquiera. |
| PrefijoCuenta | TEXT(12) | sí |  | Prefijo de la cuenta de destino (la imputación), p. ej. 465 para las nóminas; vacío = cualquiera. |
| Prioridad | SHORT | no |  | Gana la regla aplicable de mayor prioridad (AEB 100, excepciones 150-210, por cuenta 300). |
| Concepto | TEXT(120) | no |  | Nombre oficial del concepto común de la AEB. |
| ConceptoReducido | TEXT(40) | no |  | Tipo de movimiento que se muestra en la rejilla (Recibo, Transferencia, Tarjeta…). |
| Frase | TEXT(60) | no |  | Principio de la descripción del asiento («Recibo de», «Transferencia a»…), seguido del nombre. |
| NombreDe | TEXT(15) | no |  | Qué nombre sigue a la frase: CONTRAPARTIDA (el tercero de la cuenta o la cuenta) o BANCO (la cuenta bancaria). |
| Activo | YESNO | no |  | Si la regla se aplica. |

Índices:
- PK_ConceptosN43 (clave primaria): IdConceptoN43

## ContabilizacionesLineaExtracto

- Dueño funcional: `norma43`
- Asiento de cada movimiento bancario (línea N43) contabilizado: uno por línea.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdContabilizacionLineaExtracto | COUNTER | no |  | Identificador autonumérico de la contabilización. |
| IdLineaExtractoBancario | LONG | no |  | Movimiento bancario contabilizado (LineasExtractoBancario). |
| IdAsiento | LONG | no |  | Asiento del movimiento: de ProContaVF (lote norma43/conciliacion, LINEA_N43, Id de la línea) o, en lo migrado del ERP, el de ContaSol. |
| Estado | TEXT(20) | no |  | CONTABILIZADA mientras el asiento existe. Deshacer la contabilización borra la fila. |
| VersionProceso | LONG | no |  | Versión de las reglas que generaron el asiento: 1 migrado del ERP, 2 conciliación de ProContaVF. |
| FechaHora | DATETIME | no |  | Cuándo se contabilizó (o se migró). |
| Operador | TEXT(100) | sí |  | Quién lo contabilizó (ERP en lo migrado). |

Índices:
- FK_ContabilizacionesLinea_Asiento: IdAsiento
- FK_Contabilizaciones_Linea: IdLineaExtractoBancario
- IX_Contabilizaciones_Asiento: IdAsiento
- PK_ContabilizacionesLineaExtracto (clave primaria): IdContabilizacionLineaExtracto

Relaciones:
- FK_ContabilizacionesLinea_Asiento: (IdAsiento) → Asientos (IdAsiento); borrado CASCADE, actualización NO ACTION
- FK_Contabilizaciones_Linea: (IdLineaExtractoBancario) → LineasExtractoBancario (IdLineaExtractoBancario); borrado NO ACTION, actualización NO ACTION

## CuentasBancarias

- Dueño funcional: `norma43`
- Cuentas bancarias de cada empresa (las de sus extractos N43 y las de cobro de las formas de pago); valen para todos los ejercicios.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentaBancaria | COUNTER | no |  | Identificador autonumérico de la cuenta bancaria. |
| IdSociedad | TEXT(3) | no |  | Empresa titular de la cuenta. |
| IdEntidadFinanciera | LONG | sí |  | Entidad financiera de la cuenta. |
| EntidadOriginal | TEXT(4) | no |  | Código de entidad (cuatro cifras) tal como viene en el fichero N43. |
| Oficina | TEXT(4) | no |  | Código de oficina (cuatro cifras). |
| Cuenta | TEXT(10) | no |  | Número de cuenta de diez cifras de la norma 43 (no es una cuenta contable). |
| Iban | TEXT(34) | sí |  | IBAN de la cuenta. |
| Divisa | TEXT(3) | no |  | Moneda de la cuenta (código ISO). |
| Nombre | TEXT(150) | sí |  | Nombre de la cuenta para reconocerla en listas. |
| Activa | YESNO | no |  | No: la cuenta no se ofrece al importar ni en las formas de pago. |

Índices:
- FK_CuentasBancarias_Entidad: IdEntidadFinanciera
- FK_CuentasBancarias_Sociedad: IdSociedad
- PK_CuentasBancarias (clave primaria): IdCuentaBancaria
- UX_CuentasBancarias_Coordenadas (único): IdSociedad, EntidadOriginal, Oficina, Cuenta, Divisa

Relaciones:
- FK_CuentasBancarias_Entidad: (IdEntidadFinanciera) → EntidadesFinancieras (IdEntidadFinanciera); borrado NO ACTION, actualización NO ACTION
- FK_CuentasBancarias_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## EntidadesFinancieras

- Dueño funcional: `norma43`
- Entidades financieras (bancos y cajas) por su código de cuatro cifras.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdEntidadFinanciera | COUNTER | no |  | Identificador autonumérico de la entidad. |
| Codigo | TEXT(4) | no |  | Código de la entidad (cuatro cifras, el del IBAN y la norma 43). |
| Nombre | TEXT(150) | sí |  | Nombre de la entidad. |
| Activa | YESNO | no |  | No: la entidad no se ofrece. |

Índices:
- PK_EntidadesFinancieras (clave primaria): IdEntidadFinanciera
- UX_EntidadesFinancieras_Codigo (único): Codigo

## ExtractosBancarios

- Dueño funcional: `norma43`
- Cada extracto (cuenta y periodo) de un fichero N43 importado, con los saldos y totales que declara el banco y los calculados.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdExtractoBancario | COUNTER | no |  | Identificador autonumérico del extracto. |
| IdLoteImportacionBancaria | LONG | no |  | Fichero (lote de importación) del que viene. |
| OrdinalExtracto | LONG | no |  | Orden del extracto dentro del fichero. |
| IdCuentaBancaria | LONG | sí |  | Cuenta bancaria del extracto. |
| Entidad | TEXT(4) | no |  | Código de entidad de la cabecera del extracto. |
| Oficina | TEXT(4) | no |  | Código de oficina de la cabecera del extracto. |
| Cuenta | TEXT(10) | no |  | Número de cuenta (diez cifras) de la cabecera del extracto. |
| Divisa | TEXT(3) | no |  | Moneda del extracto. |
| FechaInicio | DATETIME | no |  | Primer día del periodo del extracto. |
| FechaFin | DATETIME | no |  | Último día del periodo del extracto. |
| SentidoSaldoInicial | TEXT(1) | no |  | Signo del saldo inicial: H acreedor (a favor de la empresa) o D deudor. |
| SaldoInicial | CURRENCY | no |  | Saldo al inicio del periodo, en valor absoluto. |
| Modalidad | TEXT(1) | sí |  | Modalidad de información de la norma 43 (1, 2 o 3). |
| Nombre | TEXT(150) | sí |  | Nombre abreviado del titular de la cuenta en la cabecera. |
| NumeroApuntesDebeDeclarado | LONG | no |  | Número de cargos que declara el registro final del extracto. |
| TotalDebeDeclarado | CURRENCY | no |  | Total de cargos que declara el registro final. |
| NumeroApuntesHaberDeclarado | LONG | no |  | Número de abonos que declara el registro final. |
| TotalHaberDeclarado | CURRENCY | no |  | Total de abonos que declara el registro final. |
| NumeroApuntesDebeCalculado | LONG | no |  | Número de cargos contados al leer los movimientos. |
| TotalDebeCalculado | CURRENCY | no |  | Total de cargos sumado al leer los movimientos. |
| NumeroApuntesHaberCalculado | LONG | no |  | Número de abonos contados al leer los movimientos. |
| TotalHaberCalculado | CURRENCY | no |  | Total de abonos sumado al leer los movimientos. |
| CodigoSeguridad | TEXT(1) | sí |  | Código de seguridad del registro final, si lo trae. |
| SaldoFinal | CURRENCY | no |  | Saldo final que declara el banco. |
| EstadoCuadre | TEXT(20) | no |  | CUADRADO si lo declarado coincide con lo calculado; si no, DESCUADRADO. |
| TextoCabeceraOriginal | TEXT(80) | no |  | Registro de cabecera (11) tal como venía en el fichero. |
| TextoCierreOriginal | TEXT(80) | no |  | Registro final (33) tal como venía en el fichero. |
| IdLineaExtractoOrigen | LONG | sí |  | Línea (remesa o devolución de recibos) que desglosa este extracto ficticio, una línea por recibo. Nulo en los extractos del banco. |

Índices:
- FK_Extractos_Cuenta: IdCuentaBancaria
- FK_Extractos_LineaOrigen: IdLineaExtractoOrigen
- FK_Extractos_Lote: IdLoteImportacionBancaria
- IX_Extractos_CuentaFechas: IdCuentaBancaria, FechaInicio, FechaFin
- IX_Extractos_LineaOrigen: IdLineaExtractoOrigen
- PK_ExtractosBancarios (clave primaria): IdExtractoBancario
- UX_ExtractosBanco_Ordinal (único): IdLoteImportacionBancaria, OrdinalExtracto

Relaciones:
- FK_Extractos_Cuenta: (IdCuentaBancaria) → CuentasBancarias (IdCuentaBancaria); borrado NO ACTION, actualización NO ACTION
- FK_Extractos_LineaOrigen: (IdLineaExtractoOrigen) → LineasExtractoBancario (IdLineaExtractoBancario); borrado NO ACTION, actualización NO ACTION
- FK_Extractos_Lote: (IdLoteImportacionBancaria) → LotesImportacionBancaria (IdLoteImportacionBancaria); borrado NO ACTION, actualización NO ACTION

## ImputacionesLineaExtractoBancario

- Dueño funcional: `norma43`
- Cuenta contrapartida asignada a cada movimiento del extracto (por palabra clave, a mano o del ERP), con su importe y estado.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdImputacionLineaExtractoBancario | COUNTER | no |  | Identificador autonumérico de la imputación. |
| IdLineaExtractoBancario | LONG | no |  | Movimiento al que se asigna la cuenta. |
| IdIdentidadContable | LONG | no |  | Cuenta contrapartida (identidad contable); el asiento usa su código del ejercicio. |
| Rol | TEXT(30) | no |  | Papel de la cuenta en el movimiento: CONTRAPARTIDA. |
| ImporteFirmado | CURRENCY | no |  | Importe imputado con signo (positivo abono, negativo cargo). |
| Origen | TEXT(30) | no |  | Cómo se asignó: PALABRA_CLAVE, MANUAL o ERP (migrada). |
| Confianza | DECIMAL | sí |  | Confianza de la asignación automática (0 a 1). |
| Estado | TEXT(20) | no |  | Estado de la asignación: CONFIRMADA u otra pendiente de revisar. |
| Concepto | LONGTEXT | sí |  | Concepto del apunte que se generará. |
| IdCentroCoste | LONG | sí |  | Centro de coste del apunte; de la misma empresa que el extracto. |
| IdPalabraClaveBancaria | LONG | sí |  | Palabra clave que asignó la cuenta, si fue automática. |

Índices:
- FK_ImputacionesLinea_CentroCoste: IdCentroCoste
- FK_ImputacionesLinea_PalabraClave: IdPalabraClaveBancaria
- FK_Imputaciones_Identidad: IdIdentidadContable
- FK_Imputaciones_Linea: IdLineaExtractoBancario
- IX_ImputacionesLinea_Linea: IdLineaExtractoBancario
- PK_ImputacionesLineaExtracto (clave primaria): IdImputacionLineaExtractoBancario

Relaciones:
- FK_ImputacionesLinea_CentroCoste: (IdCentroCoste) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_ImputacionesLinea_PalabraClave: (IdPalabraClaveBancaria) → PalabrasClaveBancarias (IdPalabraClaveBancaria); borrado NO ACTION, actualización NO ACTION
- FK_Imputaciones_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_Imputaciones_Linea: (IdLineaExtractoBancario) → LineasExtractoBancario (IdLineaExtractoBancario); borrado NO ACTION, actualización NO ACTION

## IncidenciasImportacionBancaria

- Dueño funcional: `norma43`
- Avisos y errores al leer un fichero N43: línea, gravedad y explicación.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdIncidenciaImportacionBancaria | COUNTER | no |  | Identificador autonumérico de la incidencia. |
| IdLoteImportacionBancaria | LONG | no |  | Fichero en el que surgió. |
| NumeroLineaFisica | LONG | sí |  | Línea del fichero afectada. |
| Codigo | TEXT(50) | no |  | Código del tipo de incidencia. |
| Severidad | TEXT(20) | no |  | Gravedad: INFORMATIVA, ADVERTENCIA o ERROR. |
| Mensaje | LONGTEXT | no |  | Qué pasó y qué hacer. |
| RegistroOriginal | TEXT(80) | sí |  | Línea del fichero tal como venía. |
| EstadoResolucion | TEXT(20) | no |  | PENDIENTE de revisar o RESUELTA. |

Índices:
- FK_IncidenciasBanco_Lote: IdLoteImportacionBancaria
- PK_IncidenciasImportacionBancaria (clave primaria): IdIncidenciaImportacionBancaria

Relaciones:
- FK_IncidenciasBanco_Lote: (IdLoteImportacionBancaria) → LotesImportacionBancaria (IdLoteImportacionBancaria); borrado NO ACTION, actualización NO ACTION

## LineasExtractoBancario

- Dueño funcional: `norma43`
- Movimientos (registro 22) de cada extracto N43: fechas, conceptos, importe y referencias.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLineaExtractoBancario | COUNTER | no |  | Identificador autonumérico del movimiento. |
| IdExtractoBancario | LONG | no |  | Extracto al que pertenece. |
| OrdinalMovimiento | LONG | no |  | Orden del movimiento dentro del extracto. |
| NumeroLineaFisica | LONG | no |  | Número de línea en el fichero N43. |
| OficinaOrigen | TEXT(4) | sí |  | Oficina en la que se originó el movimiento. |
| FechaOperacion | DATETIME | no |  | Fecha de la operación. |
| FechaValor | DATETIME | no |  | Fecha valor del movimiento. |
| ConceptoComun | TEXT(2) | sí |  | Concepto común de la norma 43 (dos cifras: 01 talones, 02 abonarés, 04 transferencias…). |
| ConceptoPropio | TEXT(3) | sí |  | Concepto propio de la entidad (tres cifras). |
| Sentido | TEXT(1) | no |  | D cargo (sale dinero) o H abono (entra dinero). |
| Importe | CURRENCY | no |  | Importe del movimiento, en valor absoluto. |
| Documento | TEXT(10) | sí |  | Número de documento del movimiento. |
| Referencia1 | TEXT(12) | sí |  | Primera referencia del movimiento. |
| Referencia2 | TEXT(16) | sí |  | Segunda referencia del movimiento. |
| ConceptoCompleto | LONGTEXT | sí |  | Concepto entero, con los textos de los registros complementarios. |
| EntidadOficinaDestino | TEXT(9) | sí |  | Entidad y oficina de destino, si las trae. |
| TextoOriginal | TEXT(80) | no |  | Registro 22 tal como venía en el fichero. |

Índices:
- FK_LineasExtracto_Extracto: IdExtractoBancario
- PK_LineasExtractoBancario (clave primaria): IdLineaExtractoBancario
- UX_LineasExtracto_Ordinal (único): IdExtractoBancario, OrdinalMovimiento

Relaciones:
- FK_LineasExtracto_Extracto: (IdExtractoBancario) → ExtractosBancarios (IdExtractoBancario); borrado NO ACTION, actualización NO ACTION

## LotesImportacionBancaria

- Dueño funcional: `norma43`
- Cada fichero bancario importado (o migrado del ERP): contenido, recuentos, estado y, si se deshizo, cuándo y por qué.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdLoteImportacionBancaria | COUNTER | no |  | Identificador autonumérico del lote. |
| IdSociedad | TEXT(3) | no |  | Empresa del fichero; un extracto puede abarcar más de un ejercicio. |
| Formato | TEXT(20) | no |  | Formato del fichero: NORMA43. |
| VersionEsquema | TEXT(30) | no |  | Variante del formato leída (ERP en los migrados). |
| NombreFichero | TEXT(255) | no |  | Nombre del fichero importado. |
| RutaOrigen | LONGTEXT | sí |  | Ruta completa del fichero importado. |
| HashSha256Contenido | TEXT(64) | no |  | Huella SHA-256 del contenido; detecta el mismo fichero importado dos veces. |
| TamanoBytes | LONG | no |  | Tamaño del fichero en bytes. |
| Codificacion | TEXT(30) | no |  | Codificación de caracteres del fichero. |
| Estado | TEXT(30) | no |  | IMPORTADO o REVERTIDO (deshecho). |
| FechaHoraInicio | DATETIME | no |  | Fecha y hora en que empezó la importación. |
| FechaHoraFin | DATETIME | sí |  | Fecha y hora en que terminó. |
| NumeroRegistrosDeclarado | LONG | sí |  | Número de registros que declara el fichero en su registro final. |
| NumeroRegistrosLeido | LONG | no |  | Número de registros leídos. |
| NumeroExtractos | LONG | no |  | Extractos que trae el fichero. |
| NumeroMovimientos | LONG | no |  | Movimientos que trae el fichero. |
| NumeroErrores | LONG | no |  | Incidencias de tipo error. |
| NumeroAdvertencias | LONG | no |  | Incidencias de tipo advertencia. |
| FechaHoraReversion | DATETIME | sí |  | Fecha y hora en que se deshizo; vacía si no se ha deshecho. |
| OperadorReversion | TEXT(100) | sí |  | Operador que lo deshizo. |
| MotivoReversion | LONGTEXT | sí |  | Por qué se deshizo. |

Índices:
- FK_LotesBanco_Sociedad: IdSociedad
- PK_LotesImportacionBancaria (clave primaria): IdLoteImportacionBancaria
- UX_LotesBanco_Hash (único): IdSociedad, Formato, HashSha256Contenido

Relaciones:
- FK_LotesBanco_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## PalabrasClaveBancarias

- Dueño funcional: `norma43`
- Palabras que, si aparecen en el concepto de un movimiento del banco, deciden su cuenta contrapartida (por empresa, entidad y sentido).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPalabraClaveBancaria | COUNTER | no |  | Identificador autonumérico de la palabra clave. |
| IdSociedad | TEXT(3) | no |  | Empresa a la que pertenece. |
| Entidad | TEXT(4) | sí |  | Código de la entidad financiera a la que se limita; vacío: cualquiera. |
| Sentido | TEXT(1) | sí |  | Movimientos a los que se aplica: D cargos, H abonos; vacío: ambos. |
| PalabraClave | TEXT(255) | no |  | Texto que tiene que aparecer en el concepto del movimiento. |
| PalabraClave2 | TEXT(255) | sí |  | Segundo texto que también tiene que aparecer; vacío si basta el primero. |
| IdIdentidadContable | LONG | sí |  | Cuenta contrapartida que se asigna al movimiento. |
| Especial | LONG | sí |  | Tratamiento especial: 5 remesa de recibos que se explota después; vacío o 0, ninguno. |
| Activa | YESNO | no |  | No: la palabra clave no se aplica. |

Índices:
- FK_PalabrasClaveBancarias_Identidad: IdIdentidadContable
- FK_PalabrasClaveBancarias_Sociedad: IdSociedad
- IX_PalabrasClaveBancarias_Sociedad: IdSociedad, Entidad
- PK_PalabrasClaveBancarias (clave primaria): IdPalabraClaveBancaria

Relaciones:
- FK_PalabrasClaveBancarias_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_PalabrasClaveBancarias_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## ReintentosSEPA

- Dueño funcional: `norma43/remesas`
- Nuevos intentos de cobro por recibo SEPA de una factura después de una devolución; el primer cobro está en Facturas.LineaN43.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdReintentoSEPA | COUNTER | no |  | Identificador autonumérico del reintento. |
| IdFactura | LONG | no |  | Factura cuyo cobro se vuelve a intentar. |
| Intento | SHORT | no |  | Número del intento de cobro: 2 para el primer reintento (el primero es Facturas.LineaN43). |
| LineaN43 | LONG | no |  | Movimiento bancario del nuevo cobro de la factura. |
| LineaN43Devolucion | LONG | sí |  | Movimiento bancario con que se devolvió ese cobro. Nulo si no se devolvió. |

Índices:
- FK_ReintentosSEPA_Factura: IdFactura
- IX_ReintentosSEPA_Factura (único): IdFactura, Intento
- PK_ReintentosSEPA (clave primaria): IdReintentoSEPA

Relaciones:
- FK_ReintentosSEPA_Factura: (IdFactura) → Facturas (IdFactura); borrado NO ACTION, actualización NO ACTION

