using ProConta.Nucleo.Identificacion;
using System.Globalization;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Roles;

namespace ProConta.Terceros;

/// <summary>Un uso de la ficha que se cuenta antes de eliminarla o fusionarla («12 facturas de venta»).</summary>
public sealed record UsoTercero(string Texto, int Numero);

/// <summary>
/// Lo que tiene una ficha de tercero: sus usos (facturas, apuntes, subcuentas…), lo que impide eliminarla y su peso (cuánto se
/// usa), para proponer la ficha que se queda al fusionar.
/// </summary>
public sealed record DiagnosticoTercero(int IdTercero, string Nombre, string? Nif, bool Activo, IReadOnlyList<UsoTercero> Usos, IReadOnlyList<string> Impedimentos, int Peso)
{
    public bool SePuedeEliminar => Impedimentos.Count == 0;

    /// <summary>Resumen de una línea de sus usos («3 facturas de venta, 6 apuntes») o «Sin facturas ni apuntes».</summary>
    public string ResumenUsos => Usos.Count == 0 ? "Sin facturas, apuntes ni otros usos" : string.Join(", ", Usos.Select(u => u.Texto));
}

/// <summary>Lo que hará la fusión de una o varias fichas repetidas en la buena, para enseñarlo antes de confirmar.</summary>
public sealed record PropuestaFusion(DiagnosticoTercero Buena, IReadOnlyList<DiagnosticoTercero> Repetidas, IReadOnlyList<string> Impedimentos, IReadOnlyList<string> Detalles)
{
    public bool SePuedeFusionar => Impedimentos.Count == 0;
}

/// <summary>Resultado de eliminar varias fichas: cuáles se han eliminado y, de las demás, por qué no.</summary>
public sealed record ResultadoBaja(IReadOnlyList<int> Eliminadas, IReadOnlyList<string> Textos);

/// <summary>Resultado de una fusión, con los textos para el aviso.</summary>
public sealed record ResultadoFusion(int IdTercero, IReadOnlyList<int> Fusionadas, IReadOnlyList<string> Textos);

/// <summary>
/// Eliminar y fusionar fichas de terceros (terceros/tercero 2026-11-30). Nunca se fusiona solo por NIF o nombre: el operador elige
/// las fichas. Eliminar solo borra una ficha que nada usa (facturas, apuntes, subcuentas propias con apuntes, nóminas, socio,
/// operador, cargo, documentos…), con sus datos de contacto, domicilios, perfiles y subcuentas propias sin apuntes. Fusionar pasa a la
/// ficha buena todo lo de la repetida, en una transacción: sus roles (o lo que cuelga de ellos si la buena ya los tiene), facturas,
/// apuntes, documentos, mapas de la migración e historial; la identidad de la buena se conserva y lo que tiene vacío se completa
/// con la repetida. Después, si las dos tenían subcuenta propia distinta en un rol, los apuntes de la repetida pasan a la de la buena
/// con el cambio de subcuenta (terceros/roles/cambio-subcuenta), en los ejercicios abiertos. Las facturas emitidas conservan los
/// datos con que se emitieron: solo cambia la ficha a la que están enlazadas.
/// </summary>
public sealed class BajasFusionesTerceros(IBaseDatos bd, ICatalogoCuentas cuentas, CambioSubcuentaTercero? cambioSubcuenta = null,
    Func<Task<bool>>? autorizado = null, IReloj? reloj = null)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    /// <summary>
    /// Columnas de otras tablas que apuntan a un tercero o a uno de sus roles y que eliminar y fusionar tratan. Una prueba compara
    /// esta lista con las relaciones de la BD y con las columnas Id* de los roles: si aparece una tabla nueva, falla hasta tratarla aquí.
    /// </summary>
    public static IReadOnlyList<(string Tabla, string Columna, string Apunta)> Referencias { get; } =
    [
        ("Clientes", "IdTercero", "Terceros"), ("Proveedores", "IdTercero", "Terceros"), ("Contactos", "IdTercero", "Terceros"),
        ("Empleados", "IdTercero", "Terceros"), ("Socios", "IdTercero", "Terceros"), ("OperadoresSeguridad", "IdTercero", "Terceros"),
        ("CargosSociedad", "IdTercero", "Terceros"), ("ContactosLibresTercero", "IdTercero", "Terceros"), ("DatosContacto", "IdTercero", "Terceros"),
        ("DomiciliosTercero", "IdTercero", "Terceros"), ("PerfilesTerceros", "IdTercero", "Terceros"), ("MapasOrigenTerceros", "IdTercero", "Terceros"),
        ("HistorialTerceros", "IdTercero", "Terceros"), ("RelacionesContactos", "IdTerceroOrganizacion", "Terceros"),
        ("ContratosAlquilerPersonas", "IdTercero", "Terceros"), ("ContratosAlquilerPersonas", "IdTerceroRepresentante", "Terceros"), ("Tareas", "IdTercero", "Terceros"),
        ("CertificadosTerceros", "IdTercero", "Terceros"), ("Clientes", "IdTerceroTitularIban", "Terceros"), ("MensajesWhatsApp", "IdTercero", "Terceros"),
        ("Apuntes", "IdCliente", "Clientes"), ("ApuntesBorrados", "IdCliente", "Clientes"), ("Contratos", "IdCliente", "Clientes"),
        ("CuentasClientesSociedad", "IdCliente", "Clientes"), ("Facturas", "IdCliente", "Clientes"), ("FacturasProgramadas", "IdCliente", "Clientes"),
        ("FacturasProgramadasBak", "IdCliente", "Clientes"), ("IVARepercutido", "IdCliente", "Clientes"), ("ReglasVenta", "IdCliente", "Clientes"),
        ("VentasPorFacturar", "IdCliente", "Clientes"), ("MandatosSEPA", "IdCliente", "Clientes"),
        ("Apuntes", "IdProveedor", "Proveedores"), ("ApuntesBorrados", "IdProveedor", "Proveedores"), ("CuentasProveedoresSociedad", "IdProveedor", "Proveedores"),
        ("FacturasCompra", "IdProveedor", "Proveedores"), ("FacturasRecurrentesDescartadas", "IdProveedor", "Proveedores"), ("IVASoportado", "IdProveedor", "Proveedores"),
        ("ReglasVenta", "IdAcreedor", "Proveedores"), ("TextosClaveCompra", "IdProveedor", "Proveedores"),
        ("RelacionesContactos", "IdContacto", "Contactos"),
        ("EmpleadosSociedad", "IdEmpleado", "Empleados"), ("FamiliaresEmpleado", "IdEmpleado", "Empleados"), ("Nominas", "IdEmpleado", "Empleados"),
        ("SociosSociedad", "IdSocio", "Socios"), ("RepartosDividendosSocios", "IdSocio", "Socios"), ("RepartosDividendos", "IdSocioAnticipo", "Socios"),
        ("OperadoresGrupos", "IdOperador", "OperadoresSeguridad"), ("PreferenciasAccesoEjercicio", "IdOperador", "OperadoresSeguridad"),
        ("PreferenciasAccesoOperador", "IdOperador", "OperadoresSeguridad"), ("AccesosRapidos", "IdOperador", "OperadoresSeguridad"),
    ];

    /// <summary>Usos que impiden eliminar la ficha: tabla, columna del rol y texto en singular y plural.</summary>
    private static readonly (string Tabla, string Columna, char Rol, string Uno, string Varios)[] Bloqueos =
    [
        ("Facturas", "IdCliente", 'C', "factura de venta", "facturas de venta"),
        ("FacturasProgramadas", "IdCliente", 'C', "factura programada", "facturas programadas"),
        ("Contratos", "IdCliente", 'C', "contrato", "contratos"),
        ("MandatosSEPA", "IdCliente", 'C', "mandato SEPA", "mandatos SEPA"),
        ("VentasPorFacturar", "IdCliente", 'C', "venta por facturar", "ventas por facturar"),
        ("ReglasVenta", "IdCliente", 'C', "regla de venta como cliente", "reglas de venta como cliente"),
        ("IVARepercutido", "IdCliente", 'C', "registro de IVA repercutido", "registros de IVA repercutido"),
        ("Apuntes", "IdCliente", 'C', "apunte con su código de cliente", "apuntes con su código de cliente"),
        ("FacturasCompra", "IdProveedor", 'P', "factura de compra", "facturas de compra"),
        ("IVASoportado", "IdProveedor", 'P', "registro de IVA soportado", "registros de IVA soportado"),
        ("ReglasVenta", "IdAcreedor", 'P', "regla de venta como acreedor", "reglas de venta como acreedor"),
        ("Apuntes", "IdProveedor", 'P', "apunte con su código de proveedor", "apuntes con su código de proveedor"),
        ("Nominas", "IdEmpleado", 'E', "nómina", "nóminas"),
        ("RepartosDividendosSocios", "IdSocio", 'S', "reparto de dividendos", "repartos de dividendos"),
    ];

    private sealed record RolesTercero(int? Cliente, int? Proveedor, int? Contacto, int? Empleado, int? Socio, int? Operador);

    /// <summary>Subcuenta asignada a un rol de la ficha: de quién es (clase y sociedad), su identidad y si la usa otro tercero.</summary>
    private sealed record SubcuentaPropia(ClaseCuentaRol Clase, string IdSociedad, int Identidad, bool Compartida, string Codigo, int Apuntes);

    private sealed record FilaTercero(int Id, string Nombre, string? Tipo, string? NombrePersona, string? PrimerApellido, string? SegundoApellido,
        string? RazonSocial, string? NombreComercial, string? Nif, string? TipoIdentificacion, string? Telefono, string? Email, string? Direccion,
        string? CodigoPostal, string? Poblacion, string? Provincia, string? Pais, string? Notas, string? NotasInternas, bool Activo, string? ZonaFiscal = null,
        DateTime? FechaNacimiento = null);

    /// <summary>Texto clave en minúsculas, sin acentos y con los espacios seguidos reducidos a uno (como ReglasTextosClave.Plano de Compras).</summary>
    private static string TextoClavePlano(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return "";
        var sb = new System.Text.StringBuilder(texto.Length);
        var espacio = false;
        foreach (var ch in texto.Normalize(System.Text.NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(ch)) { espacio = true; continue; }
            if (espacio && sb.Length > 0) sb.Append(' ');
            espacio = false;
            sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    // ---------- diagnóstico ----------

    /// <summary>Lo que tiene cada ficha (en el orden pedido; las que ya no existen no salen).</summary>
    public Task<IReadOnlyList<DiagnosticoTercero>> DiagnosticarAsync(IReadOnlyList<int> ids) =>
        bd.EjecutarAsync<IReadOnlyList<DiagnosticoTercero>>(async s =>
        {
            var r = new List<DiagnosticoTercero>();
            foreach (var id in ids.Distinct())
                if (await DiagnosticarAsync(s, id) is { } d) r.Add(d.Diagnostico);
            return r;
        });

    private async Task<(DiagnosticoTercero Diagnostico, RolesTercero Roles, IReadOnlyList<SubcuentaPropia> Subcuentas)?> DiagnosticarAsync(ISesionDatos s, int id)
    {
        var t = await LeerAsync(s, id);
        if (t is null) return null;
        var roles = await RolesAsync(s, id);
        var usos = new List<UsoTercero>();
        var impedimentos = new List<string>();
        var peso = 0;
        foreach (var (tabla, columna, rol, uno, varios) in Bloqueos)
        {
            var idRol = rol switch { 'C' => roles.Cliente, 'P' => roles.Proveedor, 'E' => roles.Empleado, _ => roles.Socio };
            if (idRol is not int valor) continue;
            var n = await N(s, $"SELECT COUNT(*) FROM {tabla} WHERE {columna} = ?", valor);
            if (n == 0) continue;
            var texto = Plural(n, uno, varios);
            usos.Add(new UsoTercero(texto, n));
            impedimentos.Add($"Tiene {texto}.");
            peso += n;
        }
        var subcuentas = await SubcuentasAsync(s, id, roles);
        foreach (var sc in subcuentas.Where(x => !x.Compartida && x.Apuntes > 0))
        {
            var texto = $"{Plural(sc.Apuntes, "apunte", "apuntes")} en su {ServicioRoles.Describir(sc.Clase)} {sc.Codigo}";
            usos.Add(new UsoTercero(texto, sc.Apuntes));
            impedimentos.Add($"Su {ServicioRoles.Describir(sc.Clase)} {sc.Codigo} tiene {Plural(sc.Apuntes, "apunte o saldo inicial", "apuntes o saldos iniciales")}.");
            peso += sc.Apuntes;
        }
        if (roles.Socio is not null)
        {
            usos.Add(new UsoTercero("es socio", 1));
            impedimentos.Add("Es socio de una sociedad: su participación la usan los repartos y los modelos tributarios.");
            peso++;
        }
        if (roles.Operador is not null)
        {
            usos.Add(new UsoTercero("entra en ProContaVF como operador", 1));
            impedimentos.Add("Entra en ProContaVF como operador: un operador no se elimina (desmarca «Ficha activa» o pasa el operador a otra ficha con «Pasar aquí un operador…»).");
            peso++;
        }
        var cargos = await N(s, "SELECT COUNT(*) FROM CargosSociedad WHERE IdTercero = ?", id);
        if (cargos > 0)
        {
            var texto = Plural(cargos, "cargo en una sociedad", "cargos en sociedades");
            usos.Add(new UsoTercero(texto, cargos));
            impedimentos.Add($"Tiene {texto} (administrador, representante…), que usan los modelos tributarios.");
            peso += cargos;
        }
        // Contratos de alquiler (facturacion/contratos): firma como arrendatario o avalista, o por una empresa arrendataria como representante.
        var contratos = await N(s, "SELECT COUNT(*) FROM (SELECT DISTINCT IdContratoAlquiler FROM ContratosAlquilerPersonas WHERE IdTercero = ? OR IdTerceroRepresentante = ?)", id, id);
        if (contratos > 0)
        {
            var texto = Plural(contratos, "contrato de alquiler firmado", "contratos de alquiler firmados");
            usos.Add(new UsoTercero(texto, contratos));
            impedimentos.Add($"Tiene {texto} (como arrendatario, avalista o representante de la empresa arrendataria).");
            peso += contratos;
        }
        var documentos = await N(s, "SELECT COUNT(*) FROM DocumentosVinculos WHERE TipoEntidad = 'TERCERO' AND IdEntidad = ?", id);
        if (documentos > 0)
        {
            var texto = Plural(documentos, "documento vinculado", "documentos vinculados");
            usos.Add(new UsoTercero(texto, documentos));
            impedimentos.Add($"Tiene {texto} en el gestor documental.");
            peso += documentos;
        }
        var tareas = await N(s, "SELECT COUNT(*) FROM Tareas WHERE IdTercero = ?", id);
        if (tareas > 0)
        {
            var texto = Plural(tareas, "tarea vinculada", "tareas vinculadas");
            usos.Add(new UsoTercero(texto, tareas));
            impedimentos.Add($"Tiene {texto}: elimínalas o quítales el vínculo en la pestaña Tareas de su ficha.");
            peso += tareas;
        }
        // Certificados generados (contabilidad/modelos-tributarios/certificados; propietario 2026-12-16, Q1 a): son documentos fiscales emitidos a la
        // ficha, así que impiden eliminarla; al fusionar pasan a la buena.
        var certificados = await N(s, "SELECT COUNT(*) FROM CertificadosTerceros WHERE IdTercero = ?", id);
        if (certificados > 0)
        {
            var texto = Plural(certificados, "certificado generado", "certificados generados");
            usos.Add(new UsoTercero(texto, certificados));
            impedimentos.Add($"Tiene {texto} (retenciones, alquileres o 347) en Contabilidad › Certificados, que se han emitido con sus datos.");
            peso += certificados;
        }
        // Titular del IBAN de otro cliente (terceros/roles 2026-12-26): sus mandatos y recibos van a su nombre.
        var titularDe = await N(s, "SELECT COUNT(*) FROM Clientes WHERE IdTerceroTitularIban = ? AND IdTercero <> ?", id, id);
        if (titularDe > 0)
        {
            var texto = Plural(titularDe, "cliente del que es titular de la cuenta", "clientes de los que es titular de la cuenta");
            usos.Add(new UsoTercero(texto, titularDe));
            impedimentos.Add($"Es titular de la cuenta (IBAN) de {(titularDe == 1 ? "un cliente" : $"{titularDe} clientes")}: sus mandatos y recibos SEPA van a su nombre. " +
                "Quítalo antes en «Titular de la cuenta» (Roles › Cliente de la ficha de ese cliente) o fusiónalo con su ficha buena.");
            peso += titularDe;
        }
        var diag = new DiagnosticoTercero(id, t.Nombre, t.Nif, t.Activo, usos, impedimentos, peso);
        return (diag, roles, subcuentas);
    }

    // ---------- eliminar ----------

    /// <summary>
    /// Elimina las fichas que se pueden eliminar, cada una en su transacción, y explica por qué no las demás. Con sus subcuentas
    /// propias sin apuntes, que se borran del plan. El historial de la ficha se conserva en la BD con una línea de baja.
    /// </summary>
    public async Task<Resultado<ResultadoBaja>> EliminarAsync(IReadOnlyList<int> ids, Actor actor)
    {
        if (await NoAutorizadoAsync() is { } error) return Resultado<ResultadoBaja>.Fallo(error);
        var eliminadas = new List<int>();
        var textos = new List<string>();
        foreach (var id in ids.Distinct())
        {
            List<SubcuentaPropia>? subcuentas = null;
            string nombre = $"Tercero {id}";
            var r = await bd.EnTransaccionAsync(async s =>
            {
                var d = await DiagnosticarAsync(s, id);
                if (d is null) return Resultado.Fallo(new Error("Terceros.NoExiste", $"El tercero {id} ya no existe.", $"Tercero {id}", "Otra persona lo ha eliminado o fusionado.",
                    "Actualiza la lista de terceros: si ya no aparece, no hace falta hacer nada más."));
                nombre = d.Value.Diagnostico.Nombre;
                if (!d.Value.Diagnostico.SePuedeEliminar)
                    return Resultado.Fallo(new Error("Terceros.EnUso", $"{nombre} no se puede eliminar.", $"Tercero {id}",
                        string.Join(" ", d.Value.Diagnostico.Impedimentos),
                        "Si ya no lo usas, desmarca «Ficha activa» en su ficha para que no se ofrezca más; si está repetido, únelo a la ficha buena con «Fusionar…»."));
                subcuentas = d.Value.Subcuentas.Where(x => !x.Compartida).ToList();
                await BorrarFichaAsync(s, id, d.Value.Roles);
                await RepositorioTercerosAccess.HistorialAsync(s, id, Guid.NewGuid().ToString(), _reloj.Ahora, actor, "Tercero", id, "BAJA", "Nombre", nombre, null);
                return Resultado.Correcto();
            });
            if (!r.EsCorrecto) { textos.Add(r.Error!.Mensaje); continue; }
            eliminadas.Add(id);
            var borradas = new List<string>();
            foreach (var sc in subcuentas!)
            {
                var b = await cuentas.EliminarSinApuntesAsync(await ContextoDeAsync(sc.IdSociedad), sc.Identidad);
                if (b.EsCorrecto) borradas.Add(sc.Codigo);
                else textos.Add($"La subcuenta {sc.Codigo} de {nombre} se conserva: {b.Error!.Mensaje}");
            }
            textos.Add(borradas.Count == 0 ? $"He eliminado {nombre}." : $"He eliminado {nombre} y su subcuenta {Unir(borradas)}.");
        }
        return Resultado<ResultadoBaja>.Correcto(new ResultadoBaja(eliminadas, textos));
    }

    /// <summary>Borra la ficha y lo suyo (sin usos fuera de Terceros, comprobado antes). El historial se conserva.</summary>
    private static async Task BorrarFichaAsync(ISesionDatos s, int id, RolesTercero roles)
    {
        await s.EjecutarAsync("DELETE FROM DatosContacto WHERE IdTercero = ?", id);
        await s.EjecutarAsync("DELETE FROM ContactosLibresTercero WHERE IdTercero = ?", id);
        await s.EjecutarAsync("DELETE FROM DomiciliosTercero WHERE IdTercero = ?", id);
        await s.EjecutarAsync("DELETE FROM PerfilesTerceros WHERE IdTercero = ?", id);
        await s.EjecutarAsync("DELETE FROM RelacionesContactos WHERE IdTerceroOrganizacion = ?", id);
        await s.EjecutarAsync("DELETE FROM MapasOrigenTerceros WHERE IdTercero = ?", id);
        await s.EjecutarAsync("DELETE FROM MapasIdentidadERP WHERE TipoEntidad = 'PERSONA' AND IdDestino = ?", id);
        if (roles.Cliente is int c)
        {
            await s.EjecutarAsync("DELETE FROM CuentasClientesSociedad WHERE IdCliente = ?", c);
            await s.EjecutarAsync("DELETE FROM MapasIdentidadERP WHERE TipoEntidad = 'CLIENTE' AND IdDestino = ?", c);
            await s.EjecutarAsync("DELETE FROM MapasIdentidadContaSol WHERE TipoEntidad = 'CLIENTE' AND IdDestino = ?", c);
            await s.EjecutarAsync("DELETE FROM Clientes WHERE IdCliente = ?", c);
        }
        if (roles.Proveedor is int p)
        {
            await s.EjecutarAsync("DELETE FROM CuentasProveedoresSociedad WHERE IdProveedor = ?", p);
            await s.EjecutarAsync("DELETE FROM FacturasRecurrentesDescartadas WHERE IdProveedor = ?", p);
            await s.EjecutarAsync("DELETE FROM TextosClaveCompra WHERE IdProveedor = ?", p);
            await s.EjecutarAsync("DELETE FROM MapasIdentidadContaSol WHERE TipoEntidad = 'PROVEEDOR' AND IdDestino = ?", p);
            await s.EjecutarAsync("DELETE FROM Proveedores WHERE IdProveedor = ?", p);
        }
        if (roles.Contacto is int k)
        {
            await s.EjecutarAsync("DELETE FROM RelacionesContactos WHERE IdContacto = ?", k);
            await s.EjecutarAsync("DELETE FROM Contactos WHERE IdContacto = ?", k);
        }
        if (roles.Empleado is int e)
        {
            await s.EjecutarAsync("DELETE FROM FamiliaresEmpleado WHERE IdEmpleado = ?", e);
            await s.EjecutarAsync("DELETE FROM EmpleadosSociedad WHERE IdEmpleado = ?", e);
            await s.EjecutarAsync("DELETE FROM MapasIdentidadERP WHERE TipoEntidad = 'EMPLEADO' AND IdDestino = ?", e);
            await s.EjecutarAsync("DELETE FROM Empleados WHERE IdEmpleado = ?", e);
        }
        // Los WhatsApp se conservan como constancia, sin ficha (integraciones/whatsapp E2).
        await s.EjecutarAsync("UPDATE MensajesWhatsApp SET IdTercero = NULL WHERE IdTercero = ?", id);
        await s.EjecutarAsync("DELETE FROM Terceros WHERE IdTercero = ?", id);
    }

    // ---------- fusionar ----------

    /// <summary>Qué pasaría al fusionar <paramref name="repetidas"/> en <paramref name="buena"/>, sin cambiar nada.</summary>
    public Task<Resultado<PropuestaFusion>> ProponerFusionAsync(int buena, IReadOnlyList<int> repetidas) =>
        bd.EjecutarAsync(s => ProponerAsync(s, buena, repetidas));

    private async Task<Resultado<PropuestaFusion>> ProponerAsync(ISesionDatos s, int buena, IReadOnlyList<int> repetidas)
    {
        var otras = repetidas.Distinct().Where(r => r != buena).ToList();
        if (otras.Count == 0)
            return Resultado<PropuestaFusion>.Fallo(new Error("Terceros.FusionSinRepetidas", "Para fusionar hacen falta al menos dos fichas distintas.", null, null,
                "Selecciona en la lista las fichas repetidas y la buena, o usa «Fusionar…» con una y elige la otra."));
        var b = await DiagnosticarAsync(s, buena);
        if (b is null)
            return Resultado<PropuestaFusion>.Fallo(new Error("Terceros.NoExiste", $"El tercero {buena} ya no existe.", $"Tercero {buena}", "Otra persona lo ha eliminado o fusionado.", "Vuelve a buscarlo."));
        var tb = (await LeerAsync(s, buena))!;
        var impedimentos = new List<string>();
        var detalles = new List<string>();
        var diags = new List<DiagnosticoTercero>();
        var rolesB = b.Value.Roles;
        foreach (var id in otras)
        {
            var r = await DiagnosticarAsync(s, id);
            if (r is null) { impedimentos.Add($"El tercero {id} ya no existe."); continue; }
            diags.Add(r.Value.Diagnostico);
            var n = r.Value.Diagnostico.Nombre;
            var rr = r.Value.Roles;
            if (rr.Empleado is not null && rolesB.Empleado is not null)
                impedimentos.Add($"{n} y {tb.Nombre} son empleados los dos: las nóminas y las 465 no se mezclan solas. Deja el rol Empleado en una sola ficha (quítalo en la otra) y vuelve a fusionar.");
            if (rr.Socio is not null && rolesB.Socio is not null)
                impedimentos.Add($"{n} y {tb.Nombre} son socios los dos: la participación y los repartos no se mezclan solos. Deja el rol Socio en una sola ficha y vuelve a fusionar.");
            if (rr.Operador is not null && rolesB.Operador is not null)
                impedimentos.Add($"{n} y {tb.Nombre} entran los dos en ProContaVF como operadores: quita el rol Operador a uno de ellos y vuelve a fusionar.");
            if (rr.Operador is not null && rolesB.Operador is null && !string.Equals(tb.Tipo, "FISICA", StringComparison.OrdinalIgnoreCase))
                impedimentos.Add($"{n} entra en ProContaVF como operador y {tb.Nombre} no es una persona física: elige como ficha buena una persona física.");
            // Un mismo rol en dos fichas que se fusionan entre sí (repetidas con el mismo rol de empleado, socio u operador).
            if (rr.Empleado is not null) rolesB = rolesB with { Empleado = rolesB.Empleado ?? rr.Empleado };
            if (rr.Socio is not null) rolesB = rolesB with { Socio = rolesB.Socio ?? rr.Socio };
            if (rr.Operador is not null) rolesB = rolesB with { Operador = rolesB.Operador ?? rr.Operador };

            var partes = r.Value.Diagnostico.Usos.Select(u => u.Texto).ToList();
            detalles.Add(partes.Count == 0
                ? $"{n} (Id {id}): pasan a {tb.Nombre} sus datos de contacto, domicilios y perfiles, y luego se elimina."
                : $"{n} (Id {id}): pasan a {tb.Nombre} {Unir(partes)}, con sus datos de contacto, domicilios y perfiles, y luego se elimina.");
            foreach (var sc in r.Value.Subcuentas.Where(x => !x.Compartida))
            {
                var suya = b.Value.Subcuentas.FirstOrDefault(x => x.Clase == sc.Clase && string.Equals(x.IdSociedad, sc.IdSociedad, StringComparison.OrdinalIgnoreCase));
                if (suya is not null && suya.Identidad != sc.Identidad && CambioSubcuentaTercero.SeTraslada(sc.Clase))
                    detalles.Add($"Su {ServicioRoles.Describir(sc.Clase)} {sc.Codigo} es distinta de la {suya.Codigo} de {tb.Nombre}: sus apuntes de los ejercicios abiertos pasan a la {suya.Codigo} " +
                        "y después la " + sc.Codigo + " se borra si se queda sin movimientos recientes.");
            }
        }
        detalles.Add($"{tb.Nombre} conserva su nombre, NIF y domicilio principal; lo que tenga vacío se completa con la otra ficha. Las facturas emitidas no cambian: conservan los datos con que se emitieron.");
        return Resultado<PropuestaFusion>.Correcto(new PropuestaFusion(b.Value.Diagnostico, diags, impedimentos, detalles));
    }

    /// <summary>
    /// Fusiona las repetidas en la buena, una a una, cada una en su transacción; después pasa los apuntes de las subcuentas propias
    /// distintas con el cambio de subcuenta. <paramref name="trabajo"/> es el ejercicio de trabajo (para borrar las subcuentas que sobran).
    /// </summary>
    public async Task<Resultado<ResultadoFusion>> FusionarAsync(int buena, IReadOnlyList<int> repetidas, Actor actor, ContextoSociedadEjercicio trabajo)
    {
        if (await NoAutorizadoAsync() is { } error) return Resultado<ResultadoFusion>.Fallo(error);
        var propuesta = await ProponerFusionAsync(buena, repetidas);
        if (!propuesta.EsCorrecto) return Resultado<ResultadoFusion>.Fallo(propuesta.Errores);
        if (!propuesta.Valor.SePuedeFusionar)
            return Resultado<ResultadoFusion>.Fallo(new Error("Terceros.FusionImposible", "No puedo fusionar estas fichas.", $"Tercero {buena}",
                string.Join(" ", propuesta.Valor.Impedimentos), "Resuelve lo que dice la causa en las fichas afectadas y vuelve a pulsar «Fusionar…»."));
        var textos = new List<string>();
        var hechas = new List<int>();
        var cambios = new List<SubcuentaCambiada>();
        foreach (var id in repetidas.Distinct().Where(r => r != buena))
        {
            var pendientes = new List<SubcuentaCambiada>();
            string nombre = $"Tercero {id}";
            var r = await bd.EnTransaccionAsync(async s =>
            {
                var rp = await ProponerAsync(s, buena, [id]);
                if (!rp.EsCorrecto) return Resultado.Fallo(rp.Errores);
                if (!rp.Valor.SePuedeFusionar) return Resultado.Fallo(new Error("Terceros.FusionImposible", "No puedo fusionar esta ficha.", $"Tercero {id}",
                    string.Join(" ", rp.Valor.Impedimentos), "Resuelve lo que dice la causa en las fichas afectadas y vuelve a pulsar «Fusionar…»."));
                nombre = rp.Valor.Repetidas[0].Nombre;
                await FusionarUnaAsync(s, buena, id, actor, pendientes, rp.Valor.Repetidas[0]);
                return Resultado.Correcto();
            });
            if (!r.EsCorrecto) { textos.Add($"No he fusionado {nombre}: {r.Error!.TextoOperador()}"); continue; }
            hechas.Add(id);
            cambios.AddRange(pendientes);
            textos.Add($"He fusionado {nombre} en {propuesta.Valor.Buena.Nombre}.");
        }
        foreach (var c in cambios)
            textos.AddRange(await PasarApuntesAsync(c, propuesta.Valor.Buena.Nombre, actor, trabajo));
        if (hechas.Count == 0) return Resultado<ResultadoFusion>.Fallo(new Error("Terceros.FusionFallida", "No he fusionado ninguna ficha.", $"Tercero {buena}",
            string.Join(" ", textos), "Resuelve lo que dice la causa de cada ficha y vuelve a pulsar «Fusionar…»; no se ha cambiado nada."));
        return Resultado<ResultadoFusion>.Correcto(new ResultadoFusion(buena, hechas, textos));
    }

    /// <summary>Pasa los apuntes de la subcuenta de la ficha repetida a la de la buena (terceros/roles/cambio-subcuenta).</summary>
    private async Task<IReadOnlyList<string>> PasarApuntesAsync(SubcuentaCambiada c, string nombre, Actor actor, ContextoSociedadEjercicio trabajo)
    {
        if (cambioSubcuenta is null)
            return [$"Los apuntes de la {ServicioRoles.Describir(c.Clase)} de la ficha repetida siguen en su subcuenta: pásalos con un cambio de subcuenta en la ficha."];
        try
        {
            var p = await cambioSubcuenta.ProponerAsync(c);
            if (!p.EsCorrecto) return [$"No he pasado los apuntes de la {ServicioRoles.Describir(c.Clase)}: {p.Error!.TextoOperador()}"];
            var contexto = string.Equals(trabajo.IdSociedad, c.IdSociedad, StringComparison.OrdinalIgnoreCase) ? trabajo : await ContextoDeAsync(c.IdSociedad);
            return (await cambioSubcuenta.EjecutarAsync(p.Valor, nombre, actor, contexto)).Textos;
        }
        catch (ExcepcionDatos ex)
        {
            return [$"No he pasado los apuntes de la {ServicioRoles.Describir(c.Clase)}: {ex.Error.TextoOperador()}"];
        }
    }

    private async Task FusionarUnaAsync(ISesionDatos s, int buena, int rep, Actor actor, List<SubcuentaCambiada> cambios, DiagnosticoTercero diagRep)
    {
        var operacion = Guid.NewGuid().ToString();
        var ahora = _reloj.Ahora;
        var b = (await LeerAsync(s, buena))!;
        var r = (await LeerAsync(s, rep))!;
        var rb = await RolesAsync(s, buena);
        var rr = await RolesAsync(s, rep);
        var hecho = new List<string>();

        await CompletarIdentidadAsync(s, b, r, operacion, ahora, actor);
        // La fecha de nacimiento de la buena se respeta; si no tiene, toma la de la repetida (terceros/tercero 2026-12-26).
        if (b.FechaNacimiento is null && r.FechaNacimiento is { } nacimiento)
        {
            await s.EjecutarAsync("UPDATE Terceros SET FechaNacimiento = ? WHERE IdTercero = ?", nacimiento.Date, buena);
            await RepositorioTercerosAccess.HistorialAsync(s, buena, operacion, ahora, actor, "Tercero", buena, "MODIFICACION", "FechaNacimiento", null,
                nacimiento.ToString("dd/MM/yyyy", Inv));
        }
        await PasarDatosFichaAsync(s, b, r);

        // Cliente: si la buena no lo es, el rol pasa entero (código, subcuenta y todo lo suyo); si lo es, pasa lo que cuelga de él.
        if (rr.Cliente is int cr)
        {
            if (rb.Cliente is not int cb)
                await s.EjecutarAsync("UPDATE Clientes SET IdTercero = ? WHERE IdCliente = ?", buena, cr);
            else
            {
                foreach (var tabla in new[] { "Facturas", "FacturasProgramadas", "FacturasProgramadasBak", "Contratos", "VentasPorFacturar", "ReglasVenta", "IVARepercutido", "Apuntes", "ApuntesBorrados" })
                    await s.EjecutarAsync($"UPDATE {tabla} SET IdCliente = ? WHERE IdCliente = ?", cb, cr);
                // Mandatos SEPA (facturacion/remesas-sepa): pasan a la buena; donde la buena ya tiene uno activo en la empresa, el de la repetida queda de baja.
                await s.EjecutarAsync("UPDATE MandatosSEPA SET Estado = 'BAJA' WHERE IdCliente = ? AND Estado = 'ACTIVO' AND IdSociedad IN " +
                    "(SELECT m.IdSociedad FROM MandatosSEPA AS m WHERE m.IdCliente = ? AND m.Estado = 'ACTIVO')", cr, cb);
                await s.EjecutarAsync("UPDATE MandatosSEPA SET IdCliente = ? WHERE IdCliente = ?", cb, cr);
                await s.EjecutarAsync("UPDATE MapasIdentidadERP SET IdDestino = ? WHERE TipoEntidad = 'CLIENTE' AND IdDestino = ?", cb, cr);
                await s.EjecutarAsync("UPDATE MapasIdentidadContaSol SET IdDestino = ? WHERE TipoEntidad = 'CLIENTE' AND IdDestino = ?", cb, cr);
                await PasarCuentasRolAsync(s, "CuentasClientesSociedad", "IdCliente", "IdCuentaClienteSociedad", cb, cr, ClaseCliente, cambios);
                var dc = await s.ConsultarPrimeroAsync("SELECT IBAN, Notas, Activo, IdTerceroTitularIban FROM Clientes WHERE IdCliente = ?",
                    f => (Iban: f.Texto("IBAN"), Notas: f.Texto("Notas"), Activo: f.Logico("Activo"), Titular: f.EnteroNulo("IdTerceroTitularIban")), cr);
                // El IBAN de la repetida pasa si la buena no tiene, con su titular (terceros/roles 2026-12-26).
                if (!string.IsNullOrWhiteSpace(dc.Iban))
                    await s.EjecutarAsync("UPDATE Clientes SET IBAN = ?, IdTerceroTitularIban = ? WHERE IdCliente = ? AND (IBAN IS NULL OR IBAN = '')", dc.Iban.Trim(), dc.Titular, cb);
                if (dc.Activo) await s.EjecutarAsync("UPDATE Clientes SET Activo = True WHERE IdCliente = ?", cb);
                await UnirNotasAsync(s, "Clientes", "Notas", "IdCliente", cb, dc.Notas);
                await s.EjecutarAsync("DELETE FROM Clientes WHERE IdCliente = ?", cr);
            }
        }
        if (rr.Proveedor is int pr)
        {
            if (rb.Proveedor is not int pb)
                await s.EjecutarAsync("UPDATE Proveedores SET IdTercero = ? WHERE IdProveedor = ?", buena, pr);
            else
            {
                foreach (var tabla in new[] { "FacturasCompra", "IVASoportado", "Apuntes", "ApuntesBorrados" })
                    await s.EjecutarAsync($"UPDATE {tabla} SET IdProveedor = ? WHERE IdProveedor = ?", pb, pr);
                await s.EjecutarAsync("UPDATE ReglasVenta SET IdAcreedor = ? WHERE IdAcreedor = ?", pb, pr);
                var descartadas = (await s.ConsultarAsync("SELECT IdSociedad, Periodo FROM FacturasRecurrentesDescartadas WHERE IdProveedor = ?",
                    f => $"{(f.Texto("IdSociedad") ?? "").Trim()}|{f.Fecha("Periodo"):yyyyMMdd}", pb)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var d in await s.ConsultarAsync("SELECT IdFacturaRecurrenteDescartada AS Id, IdSociedad, Periodo FROM FacturasRecurrentesDescartadas WHERE IdProveedor = ?",
                             f => (Id: f.Entero("Id"), Clave: $"{(f.Texto("IdSociedad") ?? "").Trim()}|{f.Fecha("Periodo"):yyyyMMdd}"), pr))
                    await s.EjecutarAsync(descartadas.Add(d.Clave)
                        ? "UPDATE FacturasRecurrentesDescartadas SET IdProveedor = ? WHERE IdFacturaRecurrenteDescartada = ?"
                        : "DELETE FROM FacturasRecurrentesDescartadas WHERE IdProveedor <> ? AND IdFacturaRecurrenteDescartada = ?", pb, d.Id);
                // Textos clave de compras (compras/pantallas 2026-12-22): pasan a la buena; uno que la buena ya tiene en la misma empresa se queda el suyo.
                var textosBuena = (await s.ConsultarAsync("SELECT IdSociedad, Texto FROM TextosClaveCompra WHERE IdProveedor = ?",
                    f => $"{(f.Texto("IdSociedad") ?? "").Trim()}|{TextoClavePlano(f.Texto("Texto"))}", pb)).ToHashSet(StringComparer.Ordinal);
                foreach (var t in await s.ConsultarAsync("SELECT IdTextoClave, IdSociedad, Texto FROM TextosClaveCompra WHERE IdProveedor = ?",
                             f => (Id: f.Entero("IdTextoClave"), Clave: $"{(f.Texto("IdSociedad") ?? "").Trim()}|{TextoClavePlano(f.Texto("Texto"))}"), pr))
                    await s.EjecutarAsync(textosBuena.Add(t.Clave)
                        ? "UPDATE TextosClaveCompra SET IdProveedor = ? WHERE IdTextoClave = ?"
                        : "DELETE FROM TextosClaveCompra WHERE IdProveedor <> ? AND IdTextoClave = ?", pb, t.Id);
                await s.EjecutarAsync("UPDATE MapasIdentidadContaSol SET IdDestino = ? WHERE TipoEntidad = 'PROVEEDOR' AND IdDestino = ?", pb, pr);
                await PasarCuentasRolAsync(s, "CuentasProveedoresSociedad", "IdProveedor", "IdCuentaProveedorSociedad", pb, pr, ClaseProveedor, cambios);
                var dp = await s.ConsultarPrimeroAsync("SELECT NotasProveedor, Activo, PeriodicidadFacturas, EstadoVies, FechaVies, ClaseConfirmada FROM Proveedores WHERE IdProveedor = ?",
                    f => (Notas: f.Texto("NotasProveedor"), Activo: f.Logico("Activo"), Periodicidad: f.Valor("PeriodicidadFacturas"), Vies: f.Texto("EstadoVies"), FechaVies: f.FechaNula("FechaVies"),
                        Confirmada: f.Logico("ClaseConfirmada")), pr);
                if (dp.Activo) await s.EjecutarAsync("UPDATE Proveedores SET Activo = True WHERE IdProveedor = ?", pb);
                // Proveedor o acreedor ya confirmado en la repetida (compras/pantallas 2026-12-06): la buena tampoco lo vuelve a preguntar.
                if (dp.Confirmada) await s.EjecutarAsync("UPDATE Proveedores SET ClaseConfirmada = True WHERE IdProveedor = ?", pb);
                if (dp.Periodicidad is not null and not DBNull)
                    await s.EjecutarAsync("UPDATE Proveedores SET PeriodicidadFacturas = ? WHERE IdProveedor = ? AND PeriodicidadFacturas IS NULL", dp.Periodicidad, pb);
                if (!string.IsNullOrWhiteSpace(dp.Vies))
                    await s.EjecutarAsync("UPDATE Proveedores SET EstadoVies = ?, FechaVies = ? WHERE IdProveedor = ? AND (EstadoVies IS NULL OR EstadoVies = '')", dp.Vies, dp.FechaVies, pb);
                await UnirNotasAsync(s, "Proveedores", "NotasProveedor", "IdProveedor", pb, dp.Notas);
                await s.EjecutarAsync("DELETE FROM Proveedores WHERE IdProveedor = ?", pr);
            }
        }
        if (rr.Contacto is int kr)
        {
            if (rb.Contacto is not int kb)
                await s.EjecutarAsync("UPDATE Contactos SET IdTercero = ? WHERE IdContacto = ?", buena, kr);
            else
            {
                await PasarRelacionesAsync(s, "IdContacto", kb, kr);
                var dk = await s.ConsultarPrimeroAsync("SELECT Cargo, Departamento, NotasContacto, Activo FROM Contactos WHERE IdContacto = ?",
                    f => (Cargo: f.Texto("Cargo"), Departamento: f.Texto("Departamento"), Notas: f.Texto("NotasContacto"), Activo: f.Logico("Activo")), kr);
                if (!string.IsNullOrWhiteSpace(dk.Cargo))
                    await s.EjecutarAsync("UPDATE Contactos SET Cargo = ? WHERE IdContacto = ? AND (Cargo IS NULL OR Cargo = '')", dk.Cargo.Trim(), kb);
                if (!string.IsNullOrWhiteSpace(dk.Departamento))
                    await s.EjecutarAsync("UPDATE Contactos SET Departamento = ? WHERE IdContacto = ? AND (Departamento IS NULL OR Departamento = '')", dk.Departamento.Trim(), kb);
                if (dk.Activo) await s.EjecutarAsync("UPDATE Contactos SET Activo = True WHERE IdContacto = ?", kb);
                await UnirNotasAsync(s, "Contactos", "NotasContacto", "IdContacto", kb, dk.Notas);
                await s.EjecutarAsync("DELETE FROM Contactos WHERE IdContacto = ?", kr);
            }
        }
        // Empleado, socio y operador: solo si la buena no lo es (comprobado en la propuesta); el rol pasa entero.
        if (rr.Empleado is int er) await s.EjecutarAsync("UPDATE Empleados SET IdTercero = ? WHERE IdEmpleado = ?", buena, er);
        if (rr.Socio is int sr) await s.EjecutarAsync("UPDATE Socios SET IdTercero = ? WHERE IdSocio = ?", buena, sr);
        if (rr.Operador is int or) await s.EjecutarAsync("UPDATE OperadoresSeguridad SET IdTercero = ? WHERE IdOperador = ?", buena, or);

        await s.EjecutarAsync("UPDATE CargosSociedad SET IdTercero = ? WHERE IdTercero = ?", buena, rep);
        await PasarContratosAsync(s, buena, rep);
        // Titular del IBAN de otros clientes (terceros/roles 2026-12-26): pasa a la buena; si queda titular de su propia cuenta, el campo se vacía.
        await s.EjecutarAsync("UPDATE Clientes SET IdTerceroTitularIban = ? WHERE IdTerceroTitularIban = ?", buena, rep);
        await s.EjecutarAsync("UPDATE Clientes SET IdTerceroTitularIban = NULL WHERE IdTerceroTitularIban = IdTercero");
        await s.EjecutarAsync("UPDATE Tareas SET IdTercero = ?, Version = Version + 1 WHERE IdTercero = ?", buena, rep);
        // Los certificados conservan el NIF y el nombre con que se generaron; solo cambia la ficha a la que están enlazados.
        await s.EjecutarAsync("UPDATE CertificadosTerceros SET IdTercero = ? WHERE IdTercero = ?", buena, rep);
        await s.EjecutarAsync("UPDATE MensajesWhatsApp SET IdTercero = ? WHERE IdTercero = ?", buena, rep);
        await s.EjecutarAsync("UPDATE MapasOrigenTerceros SET IdTercero = ? WHERE IdTercero = ?", buena, rep);
        await s.EjecutarAsync("UPDATE MapasIdentidadERP SET IdDestino = ? WHERE TipoEntidad = 'PERSONA' AND IdDestino = ?", buena, rep);
        var documentos = (await s.ConsultarAsync("SELECT IdDocumento FROM DocumentosVinculos WHERE TipoEntidad = 'TERCERO' AND IdEntidad = ?", f => f.Entero("IdDocumento"), buena)).ToHashSet();
        foreach (var v in await s.ConsultarAsync("SELECT IdVinculoDocumento, IdDocumento FROM DocumentosVinculos WHERE TipoEntidad = 'TERCERO' AND IdEntidad = ?",
                     f => (Id: f.Entero("IdVinculoDocumento"), Documento: f.Entero("IdDocumento")), rep))
        {
            if (documentos.Add(v.Documento))
                await s.EjecutarAsync("UPDATE DocumentosVinculos SET IdEntidad = ?, Etiqueta = ? WHERE IdVinculoDocumento = ?", buena, Recortar(b.Nombre, 200), v.Id);
            else await s.EjecutarAsync("DELETE FROM DocumentosVinculos WHERE IdVinculoDocumento = ?", v.Id);
        }

        // El historial de la repetida pasa a la buena, con una línea que dice de qué ficha viene y qué ha pasado.
        await s.EjecutarAsync("UPDATE HistorialTerceros SET IdTercero = ? WHERE IdTercero = ?", buena, rep);
        hecho.AddRange(diagRep.Usos.Select(u => u.Texto));
        await RepositorioTercerosAccess.HistorialAsync(s, buena, operacion, ahora, actor, "Tercero", buena, "FUSION", "Fusión",
            $"{rep} {r.Nombre}".Trim(), hecho.Count == 0 ? "Sin facturas ni apuntes" : string.Join(", ", hecho));
        await s.EjecutarAsync("DELETE FROM Terceros WHERE IdTercero = ?", rep);
        await s.EjecutarAsync("UPDATE Terceros SET Version = Version + 1 WHERE IdTercero = ?", buena);
    }

    /// <summary>
    /// Contratos de alquiler (facturacion/contratos): la buena firma donde firmaba la repetida, con el mismo papel. Si la buena ya
    /// firma ese contrato con ese papel, la fila de la repetida sobra; si después representa a la misma ficha que firma, deja de ser
    /// su representante. Los documentos ya generados conservan los datos con que se generaron.
    /// </summary>
    private static async Task PasarContratosAsync(ISesionDatos s, int buena, int rep)
    {
        var suyas = (await s.ConsultarAsync("SELECT IdContratoAlquiler, Papel FROM ContratosAlquilerPersonas WHERE IdTercero = ?",
            f => $"{f.Entero("IdContratoAlquiler")}|{(f.Texto("Papel") ?? "").Trim()}", buena)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var p in await s.ConsultarAsync("SELECT IdContratoAlquilerPersona AS Id, IdContratoAlquiler, Papel FROM ContratosAlquilerPersonas WHERE IdTercero = ?",
                     f => (Id: f.Entero("Id"), Clave: $"{f.Entero("IdContratoAlquiler")}|{(f.Texto("Papel") ?? "").Trim()}"), rep))
            await s.EjecutarAsync(suyas.Add(p.Clave)
                ? "UPDATE ContratosAlquilerPersonas SET IdTercero = ? WHERE IdContratoAlquilerPersona = ?"
                : "DELETE FROM ContratosAlquilerPersonas WHERE IdTercero <> ? AND IdContratoAlquilerPersona = ?", buena, p.Id);
        await s.EjecutarAsync("UPDATE ContratosAlquilerPersonas SET IdTerceroRepresentante = ? WHERE IdTerceroRepresentante = ?", buena, rep);
        await s.EjecutarAsync("UPDATE ContratosAlquilerPersonas SET IdTerceroRepresentante = NULL WHERE IdTerceroRepresentante = IdTercero AND IdTercero = ?", buena);
    }

    private static readonly Func<string, ClaseCuentaRol?> ClaseCliente = t => t.Trim().ToUpperInvariant() switch
    {
        "CLIENTE" => ClaseCuentaRol.Cliente,
        "RETENCION" => ClaseCuentaRol.Retencion,
        _ => null
    };

    private static readonly Func<string, ClaseCuentaRol?> ClaseProveedor = t => t.Trim().ToUpperInvariant() switch
    {
        "PROVEEDOR" => ClaseCuentaRol.Proveedor,
        "ACREEDOR" => ClaseCuentaRol.Acreedor,
        _ => null
    };

    /// <summary>
    /// Cuentas por sociedad del rol de la repetida: si la buena no tiene cuenta de esa clase en esa sociedad, pasa la fila; si tiene la
    /// misma, sobra; si tiene otra, la fila sobra y se anota el cambio para pasar los apuntes después.
    /// </summary>
    private static async Task PasarCuentasRolAsync(ISesionDatos s, string tabla, string columna, string clave, int buena, int rep, Func<string, ClaseCuentaRol?> clase,
        List<SubcuentaCambiada> cambios)
    {
        var filas = await s.ConsultarAsync($"SELECT {clave} AS Id, IdSociedad, Clase, IdIdentidadContable FROM {tabla} WHERE {columna} = ?",
            f => (Id: f.Entero("Id"), Sociedad: (f.Texto("IdSociedad") ?? "").Trim(), Clase: (f.Texto("Clase") ?? "").Trim(), Identidad: f.Entero("IdIdentidadContable")), rep);
        foreach (var f in filas)
        {
            var suya = await s.ConsultarPrimeroAsync($"SELECT IdIdentidadContable FROM {tabla} WHERE {columna} = ? AND IdSociedad = ? AND Clase = ?",
                g => (int?)g.Entero("IdIdentidadContable"), buena, f.Sociedad, f.Clase);
            if (suya is null)
            {
                await s.EjecutarAsync($"UPDATE {tabla} SET {columna} = ? WHERE {clave} = ?", buena, f.Id);
                continue;
            }
            if (tabla == "CuentasClientesSociedad")
                // Forma y día de pago por defecto del cliente (terceros/roles 2026-12-02): la buena conserva los suyos; si no tiene ninguno, toma los de la repetida.
                await s.EjecutarAsync(
                    "UPDATE CuentasClientesSociedad AS b INNER JOIN CuentasClientesSociedad AS r ON b.IdSociedad = r.IdSociedad AND b.Clase = r.Clase " +
                    "SET b.IdFormaPagoDefecto = r.IdFormaPagoDefecto, b.DiaPagoDefecto = r.DiaPagoDefecto " +
                    $"WHERE b.{columna} = ? AND r.{clave} = ? AND b.IdFormaPagoDefecto Is Null AND b.DiaPagoDefecto Is Null", buena, f.Id);
            await s.EjecutarAsync($"DELETE FROM {tabla} WHERE {clave} = ?", f.Id);
            if (suya != f.Identidad && clase(f.Clase) is { } c && CambioSubcuentaTercero.SeTraslada(c))
                cambios.Add(new SubcuentaCambiada(c, buena, f.Sociedad, f.Identidad, suya.Value));
        }
    }

    /// <summary>La buena conserva su identidad; lo que tiene vacío se completa con la repetida (con historial de cada campo).</summary>
    private static async Task CompletarIdentidadAsync(ISesionDatos s, FilaTercero b, FilaTercero r, string operacion, DateTime ahora, Actor actor)
    {
        var cambios = new List<(string Campo, string? Antes, string? Despues)>();
        string? Completar(string campo, string? actual, string? otro)
        {
            if (!string.IsNullOrWhiteSpace(actual) || string.IsNullOrWhiteSpace(otro)) return actual;
            cambios.Add((campo, actual, otro.Trim()));
            return otro.Trim();
        }
        var tipo = b.Tipo;
        string? nombre = b.NombrePersona, ap1 = b.PrimerApellido, ap2 = b.SegundoApellido, razon = b.RazonSocial;
        if (string.IsNullOrWhiteSpace(tipo) && !string.IsNullOrWhiteSpace(r.Tipo))
        {
            // Una ficha antigua sin tipo de persona toma el de la otra, con sus nombres.
            tipo = Completar("TipoPersona", tipo, r.Tipo);
            nombre = Completar("NombrePersona", nombre, r.NombrePersona);
            ap1 = Completar("PrimerApellido", ap1, r.PrimerApellido);
            ap2 = Completar("SegundoApellido", ap2, r.SegundoApellido);
            razon = Completar("RazonSocial", razon, r.RazonSocial);
        }
        else if (string.Equals(tipo, r.Tipo, StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(tipo, "FISICA", StringComparison.OrdinalIgnoreCase))
            {
                ap1 = Completar("PrimerApellido", ap1, r.PrimerApellido);
                ap2 = Completar("SegundoApellido", ap2, r.SegundoApellido);
            }
        }
        var comercial = Completar("NombreComercial", b.NombreComercial, r.NombreComercial);
        string? nif = b.Nif, tipoId = b.TipoIdentificacion;
        if (string.IsNullOrWhiteSpace(nif) && !string.IsNullOrWhiteSpace(r.Nif))
        {
            nif = Completar("NIF", nif, r.Nif);
            tipoId = Completar("TipoIdentificacion", tipoId, r.TipoIdentificacion);
        }
        var telefono = Completar("Telefono", b.Telefono, r.Telefono);
        var email = Completar("Email", b.Email, r.Email);
        string? dir = b.Direccion, cp = b.CodigoPostal, pob = b.Poblacion, prov = b.Provincia, pais = b.Pais;
        if (string.IsNullOrWhiteSpace(dir) && !string.IsNullOrWhiteSpace(r.Direccion))
        {
            dir = Completar("Direccion", dir, r.Direccion);
            cp = Completar("CodigoPostal", cp, r.CodigoPostal);
            pob = Completar("Poblacion", pob, r.Poblacion);
            prov = Completar("Provincia", prov, r.Provincia);
            pais = Completar("Pais", pais, r.Pais);
        }
        else if (!string.IsNullOrWhiteSpace(r.Direccion) && !MismoTexto(b.Direccion, r.Direccion))
        {
            // El domicilio principal de la repetida, si es otro, se guarda como domicilio adicional.
            await s.EjecutarAsync(
                "INSERT INTO DomiciliosTercero (IdTercero, TipoDomicilio, Direccion, CodigoPostal, Poblacion, Provincia, Pais, FechaInicio, FechaFin, EsPrincipal, Activo) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                b.Id, "OTRO", r.Direccion!.Trim(), Vacio(r.CodigoPostal), Vacio(r.Poblacion), Vacio(r.Provincia), Vacio(r.Pais), null, null, false, true);
        }
        // La zona fiscal de la buena se respeta; si no tiene, toma la de la repetida (terceros/tercero/zona-fiscal).
        var zona = b.ZonaFiscal;
        if (string.IsNullOrWhiteSpace(zona) && !string.IsNullOrWhiteSpace(r.ZonaFiscal))
        {
            zona = r.ZonaFiscal.Trim();
            cambios.Add(("ZonaFiscal", null, ZonasFiscales.Texto(ZonasFiscales.Desde(zona))));
        }
        var notas = Unir(b.Notas, r.Notas);
        if (!MismoTexto(notas, b.Notas)) cambios.Add(("Notas", b.Notas, notas));
        var internas = Unir(b.NotasInternas, r.NotasInternas);
        if (!MismoTexto(internas, b.NotasInternas)) cambios.Add(("NotasInternas", b.NotasInternas, internas));
        var nombreVisible = (tipo ?? "").Trim().ToUpperInvariant() switch
        {
            "FISICA" => string.Join(' ', new[] { nombre, ap1, ap2 }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim())),
            "JURIDICA" or "ENTIDAD" => razon?.Trim() ?? b.Nombre,
            _ => b.Nombre
        };
        if (string.IsNullOrWhiteSpace(nombreVisible)) nombreVisible = b.Nombre;
        if (cambios.Count == 0) return;
        await s.EjecutarAsync(
            "UPDATE Terceros SET TipoPersona = ?, Nombre = ?, NombrePersona = ?, PrimerApellido = ?, SegundoApellido = ?, RazonSocial = ?, NombreComercial = ?, NIF = ?, " +
            "TipoIdentificacion = ?, Telefono = ?, Email = ?, Direccion = ?, CodigoPostal = ?, Poblacion = ?, Provincia = ?, Pais = ?, Notas = ?, NotasInternas = ?, ZonaFiscal = ? WHERE IdTercero = ?",
            Vacio(tipo), Recortar(nombreVisible, 200), Vacio(nombre), Vacio(ap1), Vacio(ap2), Vacio(razon), Vacio(comercial), Vacio(nif), Vacio(tipoId), Vacio(telefono),
            Vacio(email), Vacio(dir), Vacio(cp), Vacio(pob), Vacio(prov), Vacio(pais), Vacio(notas), Vacio(internas), Vacio(zona), b.Id);
        foreach (var (campo, antes, despues) in cambios)
            await RepositorioTercerosAccess.HistorialAsync(s, b.Id, operacion, ahora, actor, "Tercero", b.Id, "MODIFICACION", campo, antes, despues);
    }

    /// <summary>Datos de contacto, contactos libres, domicilios, perfiles y relaciones de la repetida: pasan a la buena sin repetir.</summary>
    private static async Task PasarDatosFichaAsync(ISesionDatos s, FilaTercero b, FilaTercero r)
    {
        // Los grupos (personas de contacto sin ficha) pasan enteros; sus datos van con ellos.
        await s.EjecutarAsync("UPDATE ContactosLibresTercero SET IdTercero = ? WHERE IdTercero = ?", b.Id, r.Id);
        var suyos = (await s.ConsultarAsync("SELECT Tipo, Valor FROM DatosContacto WHERE IdTercero = ? AND IdContactoLibre IS NULL",
            f => Clave(f.Texto("Tipo"), f.Texto("Valor")), b.Id)).ToHashSet(StringComparer.Ordinal);
        var datos = await s.ConsultarAsync("SELECT IdDatoContacto, Tipo, Valor, IdContactoLibre FROM DatosContacto WHERE IdTercero = ?",
            f => (Id: f.Entero("IdDatoContacto"), Clave: Clave(f.Texto("Tipo"), f.Texto("Valor")), Grupo: f.EnteroNulo("IdContactoLibre")), r.Id);
        foreach (var d in datos)
        {
            if (d.Grupo is null && !suyos.Add(d.Clave)) await s.EjecutarAsync("DELETE FROM DatosContacto WHERE IdDatoContacto = ?", d.Id);
            else await s.EjecutarAsync("UPDATE DatosContacto SET IdTercero = ? WHERE IdDatoContacto = ?", b.Id, d.Id);
        }

        var domicilios = (await s.ConsultarAsync("SELECT Direccion FROM DomiciliosTercero WHERE IdTercero = ?", f => Normalizar(f.Texto("Direccion")), b.Id))
            .Append(Normalizar(b.Direccion)).ToHashSet(StringComparer.Ordinal);
        foreach (var d in await s.ConsultarAsync("SELECT IdDomicilioTercero, Direccion FROM DomiciliosTercero WHERE IdTercero = ?",
                     f => (Id: f.Entero("IdDomicilioTercero"), Direccion: Normalizar(f.Texto("Direccion"))), r.Id))
        {
            if (!domicilios.Add(d.Direccion)) await s.EjecutarAsync("DELETE FROM DomiciliosTercero WHERE IdDomicilioTercero = ?", d.Id);
            else await s.EjecutarAsync("UPDATE DomiciliosTercero SET IdTercero = ?, EsPrincipal = False WHERE IdDomicilioTercero = ?", b.Id, d.Id);
        }

        var perfiles = (await s.ConsultarAsync("SELECT IdPerfil FROM PerfilesTerceros WHERE IdTercero = ?", f => f.Entero("IdPerfil"), b.Id)).ToHashSet();
        foreach (var p in await s.ConsultarAsync("SELECT IdPerfilTercero, IdPerfil FROM PerfilesTerceros WHERE IdTercero = ?", f => (Id: f.Entero("IdPerfilTercero"), Perfil: f.Entero("IdPerfil")), r.Id))
            await s.EjecutarAsync(perfiles.Add(p.Perfil)
                ? "UPDATE PerfilesTerceros SET IdTercero = ? WHERE IdPerfilTercero = ?"
                : "DELETE FROM PerfilesTerceros WHERE IdTercero <> ? AND IdPerfilTercero = ?", b.Id, p.Id);

        // Relaciones en las que la repetida es la organización (las de la repetida como persona van con su rol Contacto).
        await PasarRelacionesAsync(s, "IdTerceroOrganizacion", b.Id, r.Id);
        // Si la buena tiene el rol Contacto, su relación consigo misma (la de la repetida con la buena) sobra.
        await s.EjecutarAsync("DELETE FROM RelacionesContactos WHERE IdTerceroOrganizacion = ? AND IdContacto IN (SELECT IdContacto FROM Contactos WHERE IdTercero IN (?, ?))", b.Id, b.Id, r.Id);
    }

    /// <summary>Pasa las relaciones de <paramref name="rep"/> a <paramref name="buena"/> por la columna dada, sin repetir una que ya tenga la buena.</summary>
    private static async Task PasarRelacionesAsync(ISesionDatos s, string columna, int buena, int rep)
    {
        var otra = columna == "IdContacto" ? "IdTerceroOrganizacion" : "IdContacto";
        string ClaveRel(IFilaDatos f) => $"{f.Entero(otra)}|{(f.Texto("TipoRelacion") ?? "").Trim().ToUpperInvariant()}|{f.FechaNula("FechaInicio"):yyyyMMdd}";
        var suyas = (await s.ConsultarAsync($"SELECT {otra}, TipoRelacion, FechaInicio FROM RelacionesContactos WHERE {columna} = ?", ClaveRel, buena)).ToHashSet(StringComparer.Ordinal);
        foreach (var x in await s.ConsultarAsync($"SELECT IdRelacionContacto, {otra}, TipoRelacion, FechaInicio FROM RelacionesContactos WHERE {columna} = ?",
                     f => (Id: f.Entero("IdRelacionContacto"), Clave: ClaveRel(f)), rep))
            await s.EjecutarAsync(suyas.Add(x.Clave)
                ? $"UPDATE RelacionesContactos SET {columna} = ? WHERE IdRelacionContacto = ?"
                : $"DELETE FROM RelacionesContactos WHERE {columna} <> ? AND IdRelacionContacto = ?", buena, x.Id);
    }

    private static async Task UnirNotasAsync(ISesionDatos s, string tabla, string campo, string clave, int id, string? otras)
    {
        if (string.IsNullOrWhiteSpace(otras)) return;
        var actuales = await s.EscalarAsync($"SELECT {campo} FROM {tabla} WHERE {clave} = ?", id) as string;
        var unidas = Unir(actuales, otras);
        if (!MismoTexto(unidas, actuales)) await s.EjecutarAsync($"UPDATE {tabla} SET {campo} = ? WHERE {clave} = ?", unidas, id);
    }

    // ---------- lectura ----------

    private static Task<FilaTercero?> LeerAsync(ISesionDatos s, int id) => s.ConsultarPrimeroAsync(
        "SELECT IdTercero, Nombre, TipoPersona, NombrePersona, PrimerApellido, SegundoApellido, RazonSocial, NombreComercial, NIF, TipoIdentificacion, Telefono, Email, " +
        "Direccion, CodigoPostal, Poblacion, Provincia, Pais, Notas, NotasInternas, Activo, ZonaFiscal, FechaNacimiento FROM Terceros WHERE IdTercero = ?",
        f => (FilaTercero?)new FilaTercero(f.Entero("IdTercero"), f.Texto("Nombre") ?? "", f.Texto("TipoPersona"), f.Texto("NombrePersona"), f.Texto("PrimerApellido"),
            f.Texto("SegundoApellido"), f.Texto("RazonSocial"), f.Texto("NombreComercial"), f.Texto("NIF"), f.Texto("TipoIdentificacion"), f.Texto("Telefono"),
            f.Texto("Email"), f.Texto("Direccion"), f.Texto("CodigoPostal"), f.Texto("Poblacion"), f.Texto("Provincia"), f.Texto("Pais"), f.Texto("Notas"),
            f.Texto("NotasInternas"), f.Logico("Activo"), f.Texto("ZonaFiscal"), f.FechaNula("FechaNacimiento")),
        id);

    private static async Task<RolesTercero> RolesAsync(ISesionDatos s, int id) => new(
        await IdAsync(s, "SELECT TOP 1 IdCliente FROM Clientes WHERE IdTercero = ?", id),
        await IdAsync(s, "SELECT TOP 1 IdProveedor FROM Proveedores WHERE IdTercero = ?", id),
        await IdAsync(s, "SELECT TOP 1 IdContacto FROM Contactos WHERE IdTercero = ?", id),
        await IdAsync(s, "SELECT TOP 1 IdEmpleado FROM Empleados WHERE IdTercero = ?", id),
        await IdAsync(s, "SELECT TOP 1 IdSocio FROM Socios WHERE IdTercero = ?", id),
        await IdAsync(s, "SELECT TOP 1 IdOperador FROM OperadoresSeguridad WHERE IdTercero = ?", id));

    /// <summary>Subcuentas de los roles de la ficha, con si la usa otro tercero y cuántos apuntes (o saldos iniciales) tiene en todos sus ejercicios.</summary>
    private static async Task<IReadOnlyList<SubcuentaPropia>> SubcuentasAsync(ISesionDatos s, int id, RolesTercero roles)
    {
        var asignadas = new List<(ClaseCuentaRol Clase, string Sociedad, int Identidad, int IdRol)>();
        if (roles.Cliente is int c)
            asignadas.AddRange(await s.ConsultarAsync("SELECT IdSociedad, Clase, IdIdentidadContable FROM CuentasClientesSociedad WHERE IdCliente = ?",
                f => (ClaseCliente(f.Texto("Clase") ?? "") ?? ClaseCuentaRol.Cliente, (f.Texto("IdSociedad") ?? "").Trim(), f.Entero("IdIdentidadContable"), c), c));
        if (roles.Proveedor is int p)
            asignadas.AddRange(await s.ConsultarAsync("SELECT IdSociedad, Clase, IdIdentidadContable FROM CuentasProveedoresSociedad WHERE IdProveedor = ?",
                f => (ClaseProveedor(f.Texto("Clase") ?? "") ?? ClaseCuentaRol.Acreedor, (f.Texto("IdSociedad") ?? "").Trim(), f.Entero("IdIdentidadContable"), p), p));
        if (roles.Empleado is int e)
            asignadas.AddRange((await s.ConsultarAsync("SELECT IdSociedad, IdIdentidadContable FROM EmpleadosSociedad WHERE IdEmpleado = ? AND IdIdentidadContable IS NOT NULL",
                f => (ClaseCuentaRol.Empleado, (f.Texto("IdSociedad") ?? "").Trim(), f.Entero("IdIdentidadContable"), e), e)));
        if (roles.Socio is int so)
        {
            asignadas.AddRange(await s.ConsultarAsync("SELECT IdSociedad, IdIdentidadDividendos FROM SociosSociedad WHERE IdSocio = ? AND IdIdentidadDividendos IS NOT NULL",
                f => (ClaseCuentaRol.Dividendos, (f.Texto("IdSociedad") ?? "").Trim(), f.Entero("IdIdentidadDividendos"), so), so));
            asignadas.AddRange(await s.ConsultarAsync("SELECT IdSociedad, IdIdentidadRetencion FROM SociosSociedad WHERE IdSocio = ? AND IdIdentidadRetencion IS NOT NULL",
                f => (ClaseCuentaRol.RetencionDividendos, (f.Texto("IdSociedad") ?? "").Trim(), f.Entero("IdIdentidadRetencion"), so), so));
        }
        var r = new List<SubcuentaPropia>();
        foreach (var a in asignadas)
        {
            var compartida = await SubcuentasRoles.OtrosUsosAsync(s, new SubcuentasRoles.SubcuentaQuitada(a.Clase, a.IdRol, a.Identidad)) > 0
                // La misma subcuenta en otro rol de la misma ficha (cliente y acreedor con la misma, p. ej.) no la hace compartida con otro tercero.
                && await UsadaPorOtroTerceroAsync(s, a.Identidad, id);
            var filas = await s.ConsultarAsync("SELECT IdSociedadEjercicio, Codigo, SaldoInicial FROM CuentasContables WHERE IdIdentidadContable = ?",
                f => (Ejercicio: f.Entero("IdSociedadEjercicio"), Codigo: (f.Texto("Codigo") ?? "").Trim(), Saldo: f.DecimalNulo("SaldoInicial") ?? 0m), a.Identidad);
            var apuntes = 0;
            var codigo = filas.Select(f => f.Codigo).FirstOrDefault(x => x.Length > 0) ?? $"identidad {a.Identidad}";
            if (!compartida)
                foreach (var f in filas)
                    apuntes += await N(s, "SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?",
                        f.Ejercicio, f.Codigo) + (f.Saldo != 0m ? 1 : 0);
            if (r.Any(x => x.Identidad == a.Identidad)) continue;
            r.Add(new SubcuentaPropia(a.Clase, a.Sociedad, a.Identidad, compartida, codigo, apuntes));
        }
        return r;
    }

    private static async Task<bool> UsadaPorOtroTerceroAsync(ISesionDatos s, int identidad, int id) =>
        await N(s, "SELECT COUNT(*) FROM CuentasClientesSociedad AS x INNER JOIN Clientes AS c ON x.IdCliente = c.IdCliente WHERE x.IdIdentidadContable = ? AND c.IdTercero <> ?", identidad, id) > 0
        || await N(s, "SELECT COUNT(*) FROM CuentasProveedoresSociedad AS x INNER JOIN Proveedores AS p ON x.IdProveedor = p.IdProveedor WHERE x.IdIdentidadContable = ? AND p.IdTercero <> ?", identidad, id) > 0
        || await N(s, "SELECT COUNT(*) FROM EmpleadosSociedad AS x INNER JOIN Empleados AS e ON x.IdEmpleado = e.IdEmpleado WHERE x.IdIdentidadContable = ? AND e.IdTercero <> ?", identidad, id) > 0
        || await N(s, "SELECT COUNT(*) FROM SociosSociedad AS x INNER JOIN Socios AS o ON x.IdSocio = o.IdSocio WHERE (x.IdIdentidadDividendos = ? OR x.IdIdentidadRetencion = ?) AND o.IdTercero <> ?",
            identidad, identidad, id) > 0;

    /// <summary>Ejercicio abierto más reciente de la sociedad (o el más reciente), para borrar subcuentas y pasar apuntes en ella.</summary>
    private Task<ContextoSociedadEjercicio> ContextoDeAsync(string idSociedad) => bd.EjecutarAsync(async s =>
        await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 IdSociedadEjercicio, Ejercicio FROM SociedadesEjercicios WHERE IdSociedad = ? ORDER BY EjercicioCerrado, Ejercicio DESC",
            f => new ContextoSociedadEjercicio(idSociedad, f.Entero("IdSociedadEjercicio"), int.TryParse((f.Texto("Ejercicio") ?? "").Trim(), NumberStyles.Integer, Inv, out var a) ? a : 0),
            idSociedad) ?? new ContextoSociedadEjercicio(idSociedad, 0, 0));

    private async Task<Error?> NoAutorizadoAsync()
    {
        if (autorizado is null || await autorizado()) return null;
        return new Error("Terceros.SinPermiso", "No tienes permiso para eliminar ni fusionar terceros.", null,
            "La acción «Eliminar y fusionar terceros» está asignada a otros grupos.", "Pídeselo a un administrador en Configuración › Grupos y permisos.");
    }

    // ---------- utilidades ----------

    private static async Task<int> N(ISesionDatos s, string sql, params object?[] p) =>
        await s.EscalarAsync(sql, p) is { } v and not DBNull ? Convert.ToInt32(v, Inv) : 0;

    private static async Task<int?> IdAsync(ISesionDatos s, string sql, params object?[] p) =>
        await s.EscalarAsync(sql, p) is { } v and not DBNull ? Convert.ToInt32(v, Inv) : null;

    private static string Clave(string? tipo, string? valor) => $"{(tipo ?? "").Trim().ToUpperInvariant()}|{Normalizar(valor)}";

    private static string Normalizar(string? texto) =>
        string.Concat((texto ?? "").Trim().ToUpperInvariant().Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '.' or '(' or ')')));

    private static bool MismoTexto(string? a, string? b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.Ordinal);

    /// <summary>Une dos notas sin repetir la segunda si ya está en la primera.</summary>
    private static string? Unir(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(b)) return a;
        if (string.IsNullOrWhiteSpace(a)) return b.Trim();
        return a.Contains(b.Trim(), StringComparison.OrdinalIgnoreCase) ? a : a.TrimEnd() + Environment.NewLine + b.Trim();
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static string Recortar(string texto, int maximo) => texto.Length <= maximo ? texto : texto[..maximo];

    internal static string Plural(int n, string uno, string varios) => n == 1 ? $"1 {uno}" : $"{n.ToString("N0", CultureInfo.GetCultureInfo("es-ES"))} {varios}";

    internal static string Unir(IReadOnlyList<string> partes) => partes.Count switch
    {
        0 => "",
        1 => partes[0],
        _ => string.Join(", ", partes.Take(partes.Count - 1)) + " y " + partes[^1]
    };
}
