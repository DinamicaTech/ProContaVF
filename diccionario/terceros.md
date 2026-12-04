<!-- Generado por ProConta.Datos.Esquema.Consola (comando «diccionario») desde la maestra. No editar a mano: volver a generarlo. -->

# Diccionario de datos · terceros

## Clientes

- Dueño funcional: `terceros/roles`
- Maestro de clientes de facturación.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCliente | LONG | no |  | Identificador numérico del cliente, asignado manualmente. Clave primaria. |
| IdContrato | LONG | sí |  | Contrato único asociado al cliente. Referencia opcional a Contratos.IdContrato. |
| CuentaContable | TEXT(15) | sí |  | Cuenta contable del cliente, normalmente del grupo 43. |
| Notas | LONGTEXT | sí |  | Observaciones internas sobre el cliente. |
| FechaAlta | DATETIME | sí | Date() | Fecha de alta del cliente en la aplicación. Valor predeterminado: fecha actual. |
| IdTercero | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. FK a Terceros.IdTercero; una identidad por origen sin fusiones. |
| Activo | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. True inicial para clientes existentes; estado operativo nuevo del rol. |
| IBAN | TEXT(34) | sí |  | IBAN del cliente, sin espacios, para los recibos domiciliados; en la factura sale enmascarado (solo los cuatro últimos dígitos). |

Índices:
- FK_Clientes_Contratos: IdContrato
- FK_Clientes_Terceros: IdTercero
- IX_Clientes_CuentaContable: CuentaContable
- PK_Clientes (clave primaria): IdCliente
- UX_Clientes_IdContrato (único): IdContrato
- UX_Clientes_IdTercero (único): IdTercero

Relaciones:
- FK_Clientes_Contratos: (IdContrato) → Contratos (IdContrato); borrado NO ACTION, actualización NO ACTION
- FK_Clientes_Terceros: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## Contactos

- Dueño funcional: `terceros/contactos`
- Rol de contacto asociado a una identidad Terceros; una identidad puede tener varios roles.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdContacto | COUNTER | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| IdTercero | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. FK a Terceros.IdTercero; una identidad por origen sin fusiones. |
| Cargo | TEXT(100) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio False. |
| Departamento | TEXT(100) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio False. |
| NotasContacto | LONGTEXT | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 0, obligatorio False. |
| Activo | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. |

Índices:
- FK_Contactos_Terceros: IdTercero
- PK_Contactos (clave primaria): IdContacto
- UX_Contactos_IdTercero (único): IdTercero

Relaciones:
- FK_Contactos_Terceros: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## ContactosLibresTercero

- Dueño funcional: `terceros/contactos`
- Agrupación libre de datos de contacto de un tercero, sin identidad fiscal ni rol.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdContactoLibre | COUNTER | no |  | Clave autonumérica del grupo libre. |
| IdTercero | LONG | no |  | Titular obligatorio; FK a Terceros.IdTercero. |
| Nombre | TEXT(150) | no |  | Nombre libre de persona o departamento; obligatorio, hasta 150 caracteres. Puede repetirse. |
| Departamento | TEXT(100) | sí |  | Departamento descriptivo opcional, hasta 100 caracteres. |

Índices:
- FK_ContactosLibres_Tercero: IdTercero
- PK_ContactosLibresTercero (clave primaria): IdContactoLibre
- UX_ContactosLibres_Titular (único): IdTercero, IdContactoLibre

Relaciones:
- FK_ContactosLibres_Tercero: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## CuentasClientesSociedad

- Dueño funcional: `terceros/roles`
- Cuentas de un cliente en cada empresa: su subcuenta 430 (clase CLIENTE) y, si se le retiene, la de retención (clase RETENCION), como identidades contables que valen para todos los ejercicios.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentaClienteSociedad | COUNTER | no |  | Identificador autonumérico de la fila. |
| IdCliente | LONG | no |  | Cliente (rol del tercero) al que pertenece la cuenta. |
| IdSociedad | TEXT(3) | no |  | Empresa en la que el cliente usa esta cuenta. |
| IdIdentidadContable | LONG | no |  | Identidad contable de la subcuenta; su código en cada ejercicio está en CuentasContables. |
| Clase | TEXT(10) | no | 'CLIENTE' | Para qué es la cuenta: CLIENTE (la 430 del cliente) o RETENCION (la de las retenciones que practica el cliente). |
| IdFormaPagoDefecto | BYTE | sí |  | Forma de pago por defecto del cliente en la empresa (solo en la fila CLIENTE): la fija el operador en la ficha y se propone en sus facturas nuevas antes que la de su última factura y la del ejercicio. |
| DiaPagoDefecto | BYTE | sí |  | Día de pago por defecto del cliente en la empresa (1 a 31, solo en la fila CLIENTE): se propone en sus facturas nuevas antes que el de su última factura. |

Índices:
- FK_CCS_Cliente: IdCliente
- FK_CCS_FormaPagoDefecto: IdFormaPagoDefecto
- FK_CCS_Identidad: IdIdentidadContable
- FK_CCS_Sociedad: IdSociedad
- PK_CuentasClientesSociedad (clave primaria): IdCuentaClienteSociedad
- UX_CCS_ClienteSociedadClase (único): IdCliente, IdSociedad, Clase

Relaciones:
- FK_CCS_Cliente: (IdCliente) → Clientes (IdCliente); borrado NO ACTION, actualización NO ACTION
- FK_CCS_FormaPagoDefecto: (IdFormaPagoDefecto) → FormasPago (Id); borrado NO ACTION, actualización NO ACTION
- FK_CCS_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_CCS_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## CuentasProveedoresSociedad

- Dueño funcional: `terceros/roles`
- Cuentas y valores por defecto de un proveedor o acreedor en cada empresa: su subcuenta 400/410 y lo que se propone en sus facturas de compra.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdCuentaProveedorSociedad | COUNTER | no |  | Identificador autonumérico de la fila. |
| IdProveedor | LONG | no |  | Proveedor (rol del tercero) al que pertenece la cuenta. |
| IdSociedad | TEXT(3) | no |  | Empresa en la que el proveedor usa esta cuenta. |
| Clase | TEXT(10) | no |  | PROVEEDOR (subcuenta 400, compras de existencias) o ACREEDOR (subcuenta 410, servicios y gastos). |
| IdIdentidadContable | LONG | no |  | Identidad contable de la subcuenta del proveedor; su código en cada ejercicio está en CuentasContables. |
| IdFormaPagoDefecto | BYTE | sí |  | Forma de pago que se propone en sus facturas de compra nuevas. |
| TipoProductoDefecto | BYTE | sí |  | Tipo de producto que se propone en sus facturas: 1 servicios, 2 bienes. Lo recuerda la última factura grabada. |
| IdIdentidadGastoDefecto | LONG | sí |  | Cuenta de gasto (identidad contable) que se propone en sus facturas de compra. |
| IdCentroCosteDefecto | LONG | sí |  | Centro de coste que se propone en sus facturas de compra. |
| ConceptoAbreviadoDefecto | TEXT(60) | sí |  | Concepto abreviado que se propone en sus facturas de compra (el texto corto del asiento). |

Índices:
- FK_CPS_CentroCosteDefecto: IdCentroCosteDefecto
- FK_CPS_FormaPagoDefecto: IdFormaPagoDefecto
- FK_CPS_Identidad: IdIdentidadContable
- FK_CPS_IdentidadGastoDefecto: IdIdentidadGastoDefecto
- FK_CPS_Proveedor: IdProveedor
- FK_CPS_Sociedad: IdSociedad
- PK_CuentasProveedoresSociedad (clave primaria): IdCuentaProveedorSociedad
- UX_CPS_ProveedorSociedadClase (único): IdProveedor, IdSociedad, Clase

Relaciones:
- FK_CPS_CentroCosteDefecto: (IdCentroCosteDefecto) → CentrosCoste (IdCentroCoste); borrado NO ACTION, actualización NO ACTION
- FK_CPS_FormaPagoDefecto: (IdFormaPagoDefecto) → FormasPago (Id); borrado NO ACTION, actualización NO ACTION
- FK_CPS_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_CPS_IdentidadGastoDefecto: (IdIdentidadGastoDefecto) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_CPS_Proveedor: (IdProveedor) → Proveedores (IdProveedor); borrado NO ACTION, actualización NO ACTION
- FK_CPS_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## DatosContacto

- Dueño funcional: `terceros/contactos`
- Datos de contacto adicionales; flags de finalidad solo tras decisión explícita del usuario.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdDatoContacto | COUNTER | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| IdTercero | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. FK a Terceros.IdTercero; una identidad por origen sin fusiones. |
| Tipo | TEXT(20) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 20, obligatorio True. |
| Etiqueta | TEXT(100) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio False. |
| Valor | TEXT(254) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 254, obligatorio True. |
| Activo | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. |
| EnvioFacturas | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. |
| EnviosAdministrativos | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. |
| IdContactoLibre | LONG | sí |  | Grupo opcional del mismo tercero; NULL indica dato general. La aplicación valida la titularidad. |

Índices:
- FK_DatosContacto_Grupo: IdContactoLibre
- FK_DatosContacto_Tercero: IdTercero
- IX_DatosContacto_Grupo: IdTercero, IdContactoLibre
- IX_DatosContacto_Tercero: IdTercero
- PK_DatosContacto (clave primaria): IdDatoContacto

Relaciones:
- FK_DatosContacto_Grupo: (IdContactoLibre) → ContactosLibresTercero (IdContactoLibre); borrado NO ACTION, actualización NO ACTION
- FK_DatosContacto_Tercero: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## DomiciliosTercero

- Dueño funcional: `terceros/tercero`
- Domicilios adicionales de una identidad; el domicilio escalar principal permanece en Terceros.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdDomicilioTercero | COUNTER | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| IdTercero | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. FK a Terceros.IdTercero; una identidad por origen sin fusiones. |
| TipoDomicilio | TEXT(30) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 30, obligatorio True. |
| Direccion | TEXT(255) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 255, obligatorio True. |
| CodigoPostal | TEXT(20) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 20, obligatorio False. |
| Poblacion | TEXT(100) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio False. |
| Provincia | TEXT(100) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio False. |
| Pais | TEXT(3) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 3, obligatorio False. |
| FechaInicio | DATETIME | sí |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio False. |
| FechaFin | DATETIME | sí |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio False. |
| EsPrincipal | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. |
| Activo | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. |

Índices:
- FK_Domicilios_Terceros: IdTercero
- IX_Domicilios_IdTercero: IdTercero
- PK_DomiciliosTercero (clave primaria): IdDomicilioTercero

Relaciones:
- FK_Domicilios_Terceros: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## Empleados

- Dueño funcional: `terceros/roles`
- Rol Empleado de un tercero (terceros/roles): la persona a la que la empresa paga nóminas.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdEmpleado | COUNTER | no |  | Identificador del rol Empleado. |
| IdTercero | LONG | no |  | Tercero que tiene el rol (uno como mucho por tercero). |
| Activo | YESNO | no |  | Si el rol está activo; al quitarlo la fila se conserva. |
| FechaAlta | DATETIME | no |  | Día en que se dio el rol. |
| Notas | LONGTEXT | sí |  | Notas del rol. |
| Nacionalidad | TEXT(50) | sí |  | Nacionalidad de la persona (para el acta del reparto de dividendos si es administrador). |
| Profesion | TEXT(100) | sí |  | Profesión de la persona (para el acta del reparto de dividendos si es administrador). |
| EstadoCivil | TEXT(150) | sí |  | Estado civil y régimen económico de la persona (por ejemplo «casado en régimen de separación de bienes»). |
| AnioNacimiento | SHORT | sí |  | Año de nacimiento del empleado (190). |
| SituacionFamiliar | BYTE | sí |  | Situación familiar del 190: 1 monoparental con descendientes, 2 casado con cónyuge sin rentas superiores al límite, 3 otras. |
| NifConyuge | TEXT(9) | sí |  | NIF del cónyuge, solo con la situación familiar 2 (190). |
| Discapacidad | BYTE | sí |  | Discapacidad del 190: 0 ninguna o menor del 33 %, 1 del 33 al 65 %, 2 del 33 al 65 % con ayuda de terceros o movilidad reducida, 3 del 65 % o más. |
| ContratoRelacion | BYTE | sí |  | Contrato o relación del 190: 1 general, 2 inferior al año, 3 relación laboral especial, 4 peonadas (vacío: 1). |
| MovilidadGeografica | YESNO | no |  | Tiene derecho en el ejercicio al incremento de gastos por movilidad geográfica (190). |

Índices:
- FK_Empleados_Tercero: IdTercero
- PK_Empleados (clave primaria): IdEmpleado
- UX_Empleados_Tercero (único): IdTercero

Relaciones:
- FK_Empleados_Tercero: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## EmpleadosSociedad

- Dueño funcional: `terceros/roles`
- Datos del empleado en cada sociedad: su código en la gestoría y su cuenta 465 (terceros/roles).

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdEmpleadoSociedad | COUNTER | no |  | Identificador de la fila. |
| IdEmpleado | LONG | no |  | Empleado. |
| IdSociedad | TEXT(3) | no |  | Sociedad en la que trabaja. |
| CodigoTrabajador | TEXT(30) | sí |  | Código del trabajador en la gestoría (columna sin cabecera del Excel); con él se reconoce al importar. |
| IdIdentidadContable | LONG | sí |  | Cuenta 465 (remuneraciones pendientes de pago) del empleado; en cada ejercicio se usa la cuenta de esta identidad. |
| Activo | YESNO | no |  | Si sigue trabajando en la sociedad. |
| Administrador | YESNO | no |  | Si el empleado es administrador de la sociedad (sale en el acta del reparto de dividendos). |
| CargoAdministrador | TEXT(50) | sí |  | Cargo del administrador (vacío: Administrador único). |
| SubclaveAdministrador190 | TEXT(2) | sí |  | Subclave de la clave E del 190 (01 a 04) del empleado marcado como administrador en esta sociedad. |

Índices:
- FK_EmpleadosSociedad_Empleado: IdEmpleado
- FK_EmpleadosSociedad_Identidad: IdIdentidadContable
- FK_EmpleadosSociedad_Sociedad: IdSociedad
- IX_EmpleadosSociedad_Codigo: IdSociedad, CodigoTrabajador
- PK_EmpleadosSociedad (clave primaria): IdEmpleadoSociedad
- UX_EmpleadosSociedad_EmpleadoSociedad (único): IdEmpleado, IdSociedad

Relaciones:
- FK_EmpleadosSociedad_Empleado: (IdEmpleado) → Empleados (IdEmpleado); borrado NO ACTION, actualización NO ACTION
- FK_EmpleadosSociedad_Identidad: (IdIdentidadContable) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_EmpleadosSociedad_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION

## HistorialTerceros

- Dueño funcional: `terceros/tercero`
- Auditoría por campo de modificaciones posteriores; la carga histórica VF no inventa eventos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdHistorialTercero | COUNTER | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| IdTercero | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. FK a Terceros.IdTercero; una identidad por origen sin fusiones. |
| IdOperacion | TEXT(36) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 36, obligatorio True. |
| FechaHora | DATETIME | no |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio True. |
| Operador | TEXT(255) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 255, obligatorio True. |
| Entidad | TEXT(50) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 50, obligatorio True. |
| IdRegistro | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| Operacion | TEXT(15) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 15, obligatorio True. |
| Campo | TEXT(64) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 64, obligatorio True. |
| ValorAntiguo | LONGTEXT | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 0, obligatorio False. |
| ValorNuevo | LONGTEXT | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 0, obligatorio False. |

Índices:
- IX_HistorialTerceros_Fecha: IdTercero, FechaHora, IdHistorialTercero
- PK_HistorialTerceros (clave primaria): IdHistorialTercero

## MapasOrigenTerceros

- Dueño funcional: `terceros/tercero`
- Correspondencias de procedencia VF por rol e ID. UNION ALL lógico; la huella evita duplicar el mismo origen.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdMapaOrigenTercero | COUNTER | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| OrigenSistema | TEXT(20) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 20, obligatorio True. |
| ContextoOrigen | TEXT(150) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 150, obligatorio True. |
| TipoEntidad | TEXT(40) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 40, obligatorio True. |
| ClaveOrigen | TEXT(150) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 150, obligatorio True. |
| HuellaOrigen | TEXT(64) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 64, obligatorio True. |
| IdTercero | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. FK a Terceros.IdTercero; una identidad por origen sin fusiones. |
| FechaDecision | DATETIME | no |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio True. |
| CriterioDecision | TEXT(100) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio True. |
| Observaciones | LONGTEXT | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 0, obligatorio False. |

Índices:
- FK_MapasOrigen_Terceros: IdTercero
- IX_MapasOrigenTerceros_IdTercero: IdTercero
- PK_MapasOrigenTerceros (clave primaria): IdMapaOrigenTercero
- UX_MapasOrigenTerceros_Huella (único): HuellaOrigen

Relaciones:
- FK_MapasOrigen_Terceros: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## Perfiles

- Dueño funcional: `terceros/perfiles-notas`
- Catálogo técnico de perfiles de terceros; no concede permisos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPerfil | COUNTER | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| Nombre | TEXT(100) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio True. |
| Descripcion | LONGTEXT | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 0, obligatorio False. |
| Activo | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. |

Índices:
- PK_Perfiles (clave primaria): IdPerfil
- UX_Perfiles_Nombre (único): Nombre

## PerfilesTerceros

- Dueño funcional: `terceros/perfiles-notas`
- Asignaciones de perfiles a terceros; vigencia propia e historial separado.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdPerfilTercero | COUNTER | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| IdTercero | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. FK a Terceros.IdTercero; una identidad por origen sin fusiones. |
| IdPerfil | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| Activo | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. |
| FechaAsignacion | DATETIME | no |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio True. |
| FechaRetirada | DATETIME | sí |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio False. |

Índices:
- FK_PerfilesTerceros_Perfil: IdPerfil
- FK_PerfilesTerceros_Tercero: IdTercero
- IX_PerfilesTerceros_Perfil: IdPerfil
- PK_PerfilesTerceros (clave primaria): IdPerfilTercero
- UX_PerfilesTerceros_Asignacion (único): IdTercero, IdPerfil

Relaciones:
- FK_PerfilesTerceros_Perfil: (IdPerfil) → Perfiles (IdPerfil); borrado NO ACTION, actualización NO ACTION
- FK_PerfilesTerceros_Tercero: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## Proveedores

- Dueño funcional: `terceros/roles`
- Rol de proveedor o acreedor de un tercero. Sus cuentas por empresa están en CuentasProveedoresSociedad.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdProveedor | COUNTER | no |  | Identificador autonumérico del rol de proveedor. |
| Activo | YESNO | no |  | No: el proveedor no se ofrece en las facturas de compra nuevas. |
| IdTercero | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. FK a Terceros.IdTercero; una identidad por origen sin fusiones. |
| NotasProveedor | LONGTEXT | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 0, obligatorio False. |
| EstadoVies | TEXT(10) | sí |  | Resultado de comprobar su NIF comunitario en el VIES: «VIES» (inscrito), «NO VIES» (no inscrito) o vacío (sin comprobar). |
| FechaVies | DATETIME | sí |  | Fecha y hora de la última comprobación en el VIES. |
| PeriodicidadFacturas | BYTE | sí |  | Periodicidad de sus facturas para Compras › Facturas recurrentes pendientes: nula, automática (se deduce de sus facturas); 0, no se controla; 1 mensual; 2 bimestral; 3 trimestral. Igual en todas las sociedades. |

Índices:
- FK_Proveedores_Terceros: IdTercero
- PK_Proveedores (clave primaria): IdProveedor
- UX_Proveedores_IdTercero (único): IdTercero

Relaciones:
- FK_Proveedores_Terceros: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## RelacionesContactos

- Dueño funcional: `terceros/contactos`
- Vínculos explícitos entre contacto y organización, mediante FKs a Contactos y Terceros.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdRelacionContacto | COUNTER | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| IdContacto | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| IdTerceroOrganizacion | LONG | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| TipoRelacion | TEXT(40) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 40, obligatorio True. |
| FechaInicio | DATETIME | sí |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio False. |
| FechaFin | DATETIME | sí |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio False. |
| Observaciones | LONGTEXT | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 0, obligatorio False. |

Índices:
- FK_RelContactos_Contacto: IdContacto
- FK_RelContactos_Organizacion: IdTerceroOrganizacion
- IX_RelContactos_Organizacion: IdTerceroOrganizacion
- PK_RelacionesContactos (clave primaria): IdRelacionContacto
- UX_RelContactos_ContactoOrganizacionTipoInicio (único): IdContacto, IdTerceroOrganizacion, TipoRelacion, FechaInicio

Relaciones:
- FK_RelContactos_Contacto: (IdContacto) → Contactos (IdContacto); borrado NO ACTION, actualización NO ACTION
- FK_RelContactos_Organizacion: (IdTerceroOrganizacion) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## Socios

- Dueño funcional: `terceros/roles`
- Rol Socio de un tercero (terceros/roles): la persona que participa en el capital de una sociedad y cobra dividendos.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSocio | COUNTER | no |  | Identificador del rol Socio. |
| IdTercero | LONG | no |  | Tercero que tiene el rol (uno como mucho por tercero). |
| Activo | YESNO | no |  | Si el rol está activo en alguna sociedad; al quitarlo la fila se conserva. |
| FechaAlta | DATETIME | no |  | Día en que se dio el rol. |
| Notas | LONGTEXT | sí |  | Notas del rol. |

Índices:
- FK_Socios_Tercero: IdTercero
- PK_Socios (clave primaria): IdSocio
- UX_Socios_Tercero (único): IdTercero

Relaciones:
- FK_Socios_Tercero: (IdTercero) → Terceros (IdTercero); borrado NO ACTION, actualización NO ACTION

## SociosSociedad

- Dueño funcional: `terceros/roles`
- Datos del socio en cada sociedad: su % de participación vigente y sus subcuentas 526 y 4751 (terceros/roles). Los cambios del % quedan en el historial de la ficha.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdSocioSociedad | COUNTER | no |  | Identificador de la fila. |
| IdSocio | LONG | no |  | Socio. |
| IdSociedad | TEXT(3) | no |  | Sociedad de la que es socio. |
| Participacion | DECIMAL | sí |  | Participación vigente en el capital, en porcentaje (50 = 50 %). Reparte los dividendos y los pagos entre socios. |
| IdIdentidadDividendos | LONG | sí |  | Subcuenta 526 (dividendo activo a pagar) del socio; en cada ejercicio se usa la cuenta de esta identidad. |
| IdIdentidadRetencion | LONG | sí |  | Subcuenta 4751 (retención de dividendos) del socio; en cada ejercicio se usa la cuenta de esta identidad. |
| Activo | YESNO | no |  | Si es socio de la sociedad; al quitarlo la fila se conserva con sus subcuentas. |
| Participaciones | LONG | sí |  | Número de participaciones sociales del socio (sale en el acta del reparto de dividendos). |
| NumeracionParticipaciones | TEXT(255) | sí |  | Numeración de las participaciones del socio, en texto (por ejemplo «Del 951 al 1.950, ambos inclusive»). |
| CargoJunta | TEXT(20) | sí |  | Cargo del socio en la junta: PRESIDENTE o SECRETARIO (vacío: ninguno). Sale en el acta del reparto de dividendos. |

Índices:
- FK_SociosSociedad_Dividendos: IdIdentidadDividendos
- FK_SociosSociedad_Retencion: IdIdentidadRetencion
- FK_SociosSociedad_Sociedad: IdSociedad
- FK_SociosSociedad_Socio: IdSocio
- PK_SociosSociedad (clave primaria): IdSocioSociedad
- UX_SociosSociedad_SocioSociedad (único): IdSocio, IdSociedad

Relaciones:
- FK_SociosSociedad_Dividendos: (IdIdentidadDividendos) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_SociosSociedad_Retencion: (IdIdentidadRetencion) → IdentidadesContables (IdIdentidadContable); borrado NO ACTION, actualización NO ACTION
- FK_SociosSociedad_Sociedad: (IdSociedad) → Sociedades (IdSociedad); borrado NO ACTION, actualización NO ACTION
- FK_SociosSociedad_Socio: (IdSocio) → Socios (IdSocio); borrado NO ACTION, actualización NO ACTION

## Terceros

- Dueño funcional: `terceros/tercero`
- Identidad común. TipoPersona NULL significa clasificación pendiente; Activo=True indica disponibilidad operativa desde el corte, no estado histórico. NIF no es único.

| Campo | Tipo | Nulo | Por defecto | Descripción |
|---|---|---|---|---|
| IdTercero | COUNTER | no |  | Contrato TERCEROS_VF_1: tipo ACE 3, longitud 0, obligatorio True. |
| TipoPersona | TEXT(10) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 10, obligatorio False. NULL: clasificación pendiente; valores editables FISICA, JURIDICA, ENTIDAD. |
| Nombre | TEXT(200) | no |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 200, obligatorio True. |
| RazonSocial | TEXT(200) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 200, obligatorio False. |
| NIF | TEXT(30) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 30, obligatorio False. |
| Telefono | TEXT(50) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 50, obligatorio False. |
| Email | TEXT(254) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 254, obligatorio False. |
| Direccion | TEXT(255) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 255, obligatorio False. |
| CodigoPostal | TEXT(20) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 20, obligatorio False. |
| Poblacion | TEXT(100) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio False. |
| Provincia | TEXT(100) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio False. |
| Pais | TEXT(3) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 3, obligatorio False. |
| Notas | LONGTEXT | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 0, obligatorio False. |
| Activo | YESNO | no |  | Contrato TERCEROS_VF_1: tipo ACE 11, longitud 0, obligatorio True. True inicial significa disponibilidad operativa, no actividad histórica. |
| FechaAlta | DATETIME | sí |  | Contrato TERCEROS_VF_1: tipo ACE 7, longitud 0, obligatorio False. NULL al migrar: la fecha antigua del cliente sigue en Clientes.FechaAlta. |
| NombrePersona | TEXT(150) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 150, obligatorio False. |
| PrimerApellido | TEXT(100) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio False. |
| SegundoApellido | TEXT(100) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 100, obligatorio False. |
| NombreComercial | TEXT(150) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 150, obligatorio False. |
| TipoIdentificacion | TEXT(30) | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 30, obligatorio False. |
| NotasInternas | LONGTEXT | sí |  | Contrato TERCEROS_VF_1: tipo ACE 130, longitud 0, obligatorio False. |
| Version | LONG | no | 0 | Número de versión de la ficha; sube en cada cambio y evita que dos personas se pisen al guardar a la vez. |

Índices:
- IX_Terceros_NIF: NIF
- IX_Terceros_Nombre: Nombre
- PK_Terceros (clave primaria): IdTercero

