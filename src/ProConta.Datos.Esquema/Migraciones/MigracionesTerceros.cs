using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Migraciones pedidas por los nodos de terceros (docs/datos/esquema.md, Requirements).</summary>
public static class MigracionesTerceros
{
    /// <summary>
    /// Zona fiscal del tercero (terceros/tercero/zona-fiscal 2026-12-08): Península y Baleares, Canarias/Ceuta/Melilla, UE o fuera de la UE.
    /// Decide qué tipos de factura de compra se le ofrecen. La migración la rellena en los terceros que aún no la tienen con la misma
    /// propuesta que la ficha (<see cref="ZonasFiscales.Proponer"/>: NIF, marca VIES del proveedor, código postal y país); los que no se
    /// pueden deducir se quedan sin ella y salen en el aviso de Inicio «Proveedores sin zona fiscal». No cambia ningún otro dato.
    /// </summary>
    public static Migracion ZonaFiscalTercero { get; } = new(
        "20261209_0940_ZONA_FISCAL", 261209094,
        "Zona fiscal del tercero (Terceros.ZonaFiscal), deducida para los existentes por su NIF, su VIES y su código postal.",
        "terceros/tercero/zona-fiscal",
        new AnadirColumna("Terceros", "ZonaFiscal", "TEXT(10)"),
        new PasoDatos("Deducir la zona fiscal de los terceros existentes por su NIF, su VIES y su código postal",
            "UPDATE Terceros SET ZonaFiscal = <propuesta por NIF, VIES, código postal y país> WHERE ZonaFiscal IS NULL",
            async (s, e) => e.ExisteColumna("Terceros", "ZonaFiscal") && (await ZonasDeduciblesAsync(s)).Count == 0,
            async (s, _) => await DeducirZonasAsync(s)))
    {
        Descripciones =
        [
            new("Terceros", "ZonaFiscal", "Zona fiscal del tercero: PENINSULA (Península y Baleares), CANARIAS (Canarias, Ceuta y Melilla), UE (otro país de la Unión Europea) o FUERA_UE. Decide los tipos de factura de compra que se le ofrecen; obligatoria al dar de alta un proveedor y propuesta por su NIF y su código postal."),
        ],
    };

    /// <summary>Pone la zona fiscal a los terceros sin ella a los que se les puede deducir.</summary>
    private static async Task DeducirZonasAsync(ISesionDatos s)
    {
        // Por zonas y en tandas de 200: hay miles de huéspedes.
        foreach (var grupo in (await ZonasDeduciblesAsync(s)).GroupBy(x => x.Zona))
            foreach (var tanda in grupo.Select(x => x.Id).Chunk(200))
                await s.EjecutarAsync($"UPDATE Terceros SET ZonaFiscal = ? WHERE ZonaFiscal IS NULL AND IdTercero IN ({string.Join(", ", tanda)})",
                    ZonasFiscales.Codigo(grupo.Key));
    }

    /// <summary>Terceros sin zona fiscal a los que se les puede deducir, con la zona propuesta.</summary>
    private static async Task<IReadOnlyList<(int Id, ZonaFiscal Zona)>> ZonasDeduciblesAsync(ISesionDatos s)
    {
        var enVies = (await s.ConsultarAsync("SELECT IdTercero, EstadoVies FROM Proveedores WHERE EstadoVies IS NOT NULL",
                f => (Id: f.Entero("IdTercero"), Vies: f.Texto("EstadoVies"))))
            .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => (bool?)g.Any(x => x.Vies == "VIES"));
        var filas = await s.ConsultarAsync("SELECT IdTercero, NIF, TipoIdentificacion, Pais, CodigoPostal FROM Terceros WHERE ZonaFiscal IS NULL",
            f => (Id: f.Entero("IdTercero"), Nif: f.Texto("NIF"), Tipo: f.Texto("TipoIdentificacion"), Pais: f.Texto("Pais"), Cp: f.Texto("CodigoPostal")));
        var r = new List<(int, ZonaFiscal)>();
        foreach (var t in filas)
            if (ZonasFiscales.Proponer(t.Nif, t.Tipo, t.Pais, t.Cp, enVies.GetValueOrDefault(t.Id)) is { } p) r.Add((t.Id, p.Zona));
        return r;
    }

    /// <summary>
    /// Forma y día de pago por defecto del cliente en cada empresa (terceros/roles 2026-12-02 08:47): columnas de la fila CLIENTE de
    /// CuentasClientesSociedad, que se fijan a mano en la ficha (Roles › Cliente). Facturación las propone antes que las de la última factura
    /// del cliente y las del ejercicio. Solo estructura: los clientes existentes empiezan sin ellas.
    /// </summary>
    public static Migracion FormaPagoCliente { get; } = new(
        "20261202_0900_FORMA_PAGO_CLIENTE", 261202090,
        "Forma y día de pago por defecto del cliente en cada empresa (CuentasClientesSociedad).",
        "terceros/roles",
        new AnadirColumna("CuentasClientesSociedad", "IdFormaPagoDefecto", "BYTE"),
        new PasoPersonalizado("Relacionar CuentasClientesSociedad.IdFormaPagoDefecto con FormasPago",
            "ALTER TABLE CuentasClientesSociedad ADD CONSTRAINT FK_CCS_FormaPagoDefecto FOREIGN KEY (IdFormaPagoDefecto) REFERENCES FormasPago (Id)",
            (_, e) => Task.FromResult(MigracionesOrganizacion.TieneRelacion(e, "CuentasClientesSociedad", "FK_CCS_FormaPagoDefecto")),
            (s, _) => s.EjecutarAsync("ALTER TABLE CuentasClientesSociedad ADD CONSTRAINT FK_CCS_FormaPagoDefecto FOREIGN KEY (IdFormaPagoDefecto) REFERENCES FormasPago (Id)")),
        new AnadirColumna("CuentasClientesSociedad", "DiaPagoDefecto", "BYTE"))
    {
        Descripciones =
        [
            new("CuentasClientesSociedad", "IdFormaPagoDefecto", "Forma de pago por defecto del cliente en la empresa (solo en la fila CLIENTE): la fija el operador en la ficha y se propone en sus facturas nuevas antes que la de su última factura y la del ejercicio."),
            new("CuentasClientesSociedad", "DiaPagoDefecto", "Día de pago por defecto del cliente en la empresa (1 a 31, solo en la fila CLIENTE): se propone en sus facturas nuevas antes que el de su última factura."),
        ],
    };

    /// <summary>Versión de fila de la ficha del tercero, para la concurrencia optimista (las filas existentes empiezan en 0).</summary>
    public static Migracion VersionTercero { get; } = new(
        "20261031_1905_TERCEROS_VERSION", 261031003,
        "Terceros.Version (versión de fila para concurrencia optimista).",
        "terceros/tercero",
        new AnadirColumnaObligatoria("Terceros", "Version", "LONG", "0"));

    public const string AntiguaClientes = "CuentasClientesEjercicio";
    public const string AntiguaProveedores = "CuentasProveedoresEjercicio";

    /// <summary>
    /// Cuentas de los roles por sociedad con la identidad contable (terceros/roles 2026-11-01 09:52): tablas
    /// CuentasClientesSociedad y CuentasProveedoresSociedad (clase PROVEEDOR o ACREEDOR). Cada fila de las tablas por
    /// ejercicio pasa a la identidad de su cuenta y a la sociedad de su ejercicio (las de proveedor como PROVEEDOR); si
    /// para un rol y sociedad hay varias identidades, gana la predeterminada del ejercicio más reciente. Después se
    /// retiran las tablas por ejercicio. Antes de cambiar nada se comprueba que todas las filas se pueden trasladar.
    /// </summary>
    public static Migracion CuentasRolesSociedad { get; } = new(
        "20261101_1000_CUENTAS_ROLES_SOCIEDAD", 261101002,
        "Cuentas de cliente, proveedor y acreedor por sociedad con la identidad contable; se retiran las tablas por ejercicio.",
        "terceros/roles",
        new CrearTabla("CuentasClientesSociedad",
            "CREATE TABLE CuentasClientesSociedad (IdCuentaClienteSociedad COUNTER CONSTRAINT PK_CuentasClientesSociedad PRIMARY KEY, " +
            "IdCliente LONG NOT NULL CONSTRAINT FK_CCS_Cliente REFERENCES Clientes (IdCliente), " +
            "IdSociedad TEXT(3) NOT NULL CONSTRAINT FK_CCS_Sociedad REFERENCES Sociedades (IdSociedad), " +
            "IdIdentidadContable LONG NOT NULL CONSTRAINT FK_CCS_Identidad REFERENCES IdentidadesContables (IdIdentidadContable))"),
        new CrearIndice("CuentasClientesSociedad", "UX_CCS_ClienteSociedad",
            "CREATE UNIQUE INDEX UX_CCS_ClienteSociedad ON CuentasClientesSociedad (IdCliente, IdSociedad)"),
        new CrearTabla("CuentasProveedoresSociedad",
            "CREATE TABLE CuentasProveedoresSociedad (IdCuentaProveedorSociedad COUNTER CONSTRAINT PK_CuentasProveedoresSociedad PRIMARY KEY, " +
            "IdProveedor LONG NOT NULL CONSTRAINT FK_CPS_Proveedor REFERENCES Proveedores (IdProveedor), " +
            "IdSociedad TEXT(3) NOT NULL CONSTRAINT FK_CPS_Sociedad REFERENCES Sociedades (IdSociedad), " +
            "Clase TEXT(10) NOT NULL, " +
            "IdIdentidadContable LONG NOT NULL CONSTRAINT FK_CPS_Identidad REFERENCES IdentidadesContables (IdIdentidadContable))"),
        new CrearIndice("CuentasProveedoresSociedad", "UX_CPS_ProveedorSociedadClase",
            "CREATE UNIQUE INDEX UX_CPS_ProveedorSociedadClase ON CuentasProveedoresSociedad (IdProveedor, IdSociedad, Clase)"),
        new PasoPersonalizado(
            "Trasladar las cuentas de los clientes por ejercicio a CuentasClientesSociedad",
            $"INSERT INTO CuentasClientesSociedad (IdCliente, IdSociedad, IdIdentidadContable) <- {AntiguaClientes}: identidad de la cuenta y sociedad del ejercicio; gana la predeterminada del ejercicio más reciente",
            (_, e) => Task.FromResult(!e.ExisteTabla(AntiguaClientes)),
            (s, _) => TrasladarAsync(s, AntiguaClientes, "IdCliente", "CuentasClientesSociedad", null)),
        new PasoPersonalizado(
            "Trasladar las cuentas de los proveedores por ejercicio a CuentasProveedoresSociedad",
            $"INSERT INTO CuentasProveedoresSociedad (IdProveedor, IdSociedad, Clase, IdIdentidadContable) <- {AntiguaProveedores}: Clase PROVEEDOR; gana la predeterminada del ejercicio más reciente",
            (_, e) => Task.FromResult(!e.ExisteTabla(AntiguaProveedores)),
            (s, _) => TrasladarAsync(s, AntiguaProveedores, "IdProveedor", "CuentasProveedoresSociedad", "PROVEEDOR")),
        new PasoPersonalizado(
            "Retirar CuentasClientesEjercicio y CuentasProveedoresEjercicio",
            $"DROP TABLE {AntiguaClientes}; DROP TABLE {AntiguaProveedores}",
            (_, e) => Task.FromResult(!e.ExisteTabla(AntiguaClientes) && !e.ExisteTabla(AntiguaProveedores)),
            async (s, _) =>
            {
                var e = s.LeerEsquema();
                if (e.ExisteTabla(AntiguaClientes)) await s.EjecutarAsync($"DROP TABLE {AntiguaClientes}");
                if (e.ExisteTabla(AntiguaProveedores)) await s.EjecutarAsync($"DROP TABLE {AntiguaProveedores}");
            }))
    {
        Precondicion = ComprobarTrasladoAsync
    };

    /// <summary>
    /// Email y teléfono de la ficha antigua a la lista de datos de contacto (terceros/contactos): para cada tercero, cada
    /// email de Terceros.Email que no esté ya entre sus emails (sin distinguir mayúsculas ni espacios) se añade como EMAIL
    /// «Principal», activo y sin marcas; igual Terceros.Telefono como TELEFONO, comparando solo las cifras. No toca las
    /// columnas antiguas. Deja una fila de historial por tercero. Un email sin «@» o un teléfono con menos de 6 cifras no
    /// se trasladan (se quedan en la ficha antigua, que la pantalla sigue mostrando).
    /// </summary>
    /// <summary>
    /// Corrección de los NIF sin letra de control y de la marca del 347 de las ventas con retención (esquema 123; terceros/tercero y
    /// contabilidad/modelos-tributarios/modelo-347, propietario 2026-12-15 20:12 y 20:16). Solo cambia datos; el detalle, en
    /// <see cref="CorreccionNifLetra"/>.
    /// </summary>
    public static Migracion NifConLetra { get; } = new(
        "20261216_0745_NIF_CON_LETRA", 261216075,
        "NIF con letra de control: los DNI y NIE españoles sin letra de las fichas de terceros, de los libros de IVA de 2026 y de las facturas de venta de 2026 " +
        "reciben su letra (o el NIF de la ficha si el del libro no vale) y las ventas de 2026 con retención pasan a incluirse en el 347.",
        "terceros/tercero",
        new PasoDatos("Completar la letra de los NIF y marcar para el 347 las ventas con retención",
            "CorreccionNifLetra v1: Terceros.NIF (tipo NIF/NIE/DNI/CIF, vacío u OTRO, que pasa a NIF o NIE; país vacío o España); IVARepercutido.IdentificacionFiscalCliente e " +
            "IVASoportado.IdentificacionFiscalProveedor de 2026 (NIF de la ficha si es válido, o letra); Facturas.CIF de 2026 si con la letra es el de la ficha; " +
            "IVARepercutido.IncluidoModelo347 = True en las ventas de 2026 con retención; Facturas.CIF e IVARepercutido de 2026 con el NIF de otro cliente, el de la ficha; " +
            "zona fiscal de los terceros que con la letra ya se pueden deducir",
            async (s, _) => await CorreccionNifLetra.HechaAsync(s),
            async (s, _) =>
            {
                await CorreccionNifLetra.AplicarAsync(s);
                // Con la letra, el NIF ya es español y la migración de la zona fiscal (20261209_0940_ZONA_FISCAL) lo deduciría: si no, el
                // diagnóstico la vería a medias y el programa no abriría la BD.
                if (s.LeerEsquema().ExisteColumna("Terceros", "ZonaFiscal")) await DeducirZonasAsync(s);
            }));

    /// <summary>
    /// Titular del IBAN y fecha de nacimiento (terceros/roles y terceros/tercero 2026-12-26): el titular de la cuenta del cliente puede ser
    /// otro tercero (vacío, el propio cliente); el nombre del deudor queda guardado en cada recibo SEPA; los particulares tienen fecha de
    /// nacimiento. Solo añade columnas vacías.
    /// </summary>
    public static Migracion TitularIbanFechaNacimiento { get; } = new(
        "20261226_1230_TITULAR_IBAN_FECHA_NACIMIENTO", 261226123,
        "Terceros: titular de la cuenta del cliente (otro tercero), nombre del deudor en cada recibo SEPA y fecha de nacimiento de los particulares.",
        "terceros/roles",
        new AnadirColumna("Clientes", "IdTerceroTitularIban", "LONG CONSTRAINT FK_Clientes_TitularIban REFERENCES Terceros (IdTercero)"),
        new AnadirColumna("RecibosSEPA", "NombreDeudor", "TEXT(70)"),
        new AnadirColumna("Terceros", "FechaNacimiento", "DATETIME"))
    {
        Descripciones =
        [
            new("Clientes", "IdTerceroTitularIban", "Titular de la cuenta (IBAN) del cliente cuando no es el propio cliente (Terceros): los mandatos SEPA y los recibos van a su nombre. Vacío, el titular es el cliente."),
            new("RecibosSEPA", "NombreDeudor", "Nombre del deudor con que se giró el recibo: el titular de la cuenta del cliente, o el cliente de la factura si es el titular. Vacío en los recibos anteriores al 26/12/2026."),
            new("Terceros", "FechaNacimiento", "Fecha de nacimiento del tercero si es un particular (persona física). Vacía si no se conoce."),
        ],
    };

    public static Migracion ContactoFichaAntigua { get; } = new(
        "20261101_1300_CONTACTO_FICHA_ANTIGUA", 261101003,
        "Email y teléfono de la ficha antigua (Terceros.Email y Telefono) a DatosContacto, sin duplicar.",
        "terceros/contactos",
        new PasoDatos(
            "Añadir a DatosContacto el email y el teléfono de la ficha antigua que falten",
            "INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos) <- Terceros.Email (por cada email, sin mayúsculas ni espacios) y Terceros.Telefono (por cifras), 'Principal', activo, sin marcas; una fila de HistorialTerceros por tercero",
            // Hecha si ya hay algún dato en DatosContacto o si no queda nada que trasladar: después, una ficha guardada con email o teléfono
            // en la ficha antigua (como el alta de huéspedes antes del 2026-11-30) no debe hacer parecer la migración a medias.
            async (s, _) => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM DatosContacto")) > 0 || (await PlanContactoFichaAntiguaAsync(s)).Count == 0,
            TrasladarContactoFichaAntiguaAsync));

    /// <summary>Dato de la ficha antigua que falta en la lista de un tercero.</summary>
    public sealed record DatoAntiguo(int IdTercero, string Tipo, string Valor);

    /// <summary>Lo que trasladaría la migración ahora mismo (vacío si ya está hecha).</summary>
    public static async Task<IReadOnlyList<DatoAntiguo>> PlanContactoFichaAntiguaAsync(ISesionDatos s)
    {
        var terceros = await s.ConsultarAsync("SELECT IdTercero, Email, Telefono FROM Terceros WHERE Email IS NOT NULL OR Telefono IS NOT NULL",
            f => (Id: f.Entero("IdTercero"), Email: f.Texto("Email"), Telefono: f.Texto("Telefono")));
        var existentes = (await s.ConsultarAsync("SELECT IdTercero, Tipo, Valor FROM DatosContacto",
                f => (Id: f.Entero("IdTercero"), Tipo: (f.Texto("Tipo") ?? "").Trim().ToUpperInvariant(), Valor: f.Texto("Valor") ?? "")))
            .ToLookup(d => d.Id);
        var plan = new List<DatoAntiguo>();
        foreach (var t in terceros)
        {
            var emails = existentes[t.Id].Where(d => d.Tipo == "EMAIL").Select(d => ClaveEmail(d.Valor)).ToHashSet();
            foreach (var email in (t.Email ?? "").Split([';', ',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var v = email.Trim();
                var arroba = v.IndexOf('@');
                if (arroba <= 0 || arroba == v.Length - 1 || v.Length > 254 || !emails.Add(ClaveEmail(v))) continue;
                plan.Add(new DatoAntiguo(t.Id, "EMAIL", v));
            }
            var cifras = Cifras(t.Telefono);
            if (cifras.Length >= 6 && t.Telefono!.Trim().Length <= 254 &&
                !existentes[t.Id].Any(d => d.Tipo == "TELEFONO" && Cifras(d.Valor) == cifras))
                plan.Add(new DatoAntiguo(t.Id, "TELEFONO", t.Telefono.Trim()));
        }
        return plan;
    }

    private static async Task TrasladarContactoFichaAntiguaAsync(ISesionDatos s, ContextoMigracion _)
    {
        var ahora = DateTime.Now;
        foreach (var grupo in (await PlanContactoFichaAntiguaAsync(s)).GroupBy(d => d.IdTercero))
        {
            foreach (var d in grupo)
                await s.EjecutarAsync(
                    "INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos) VALUES (?, ?, ?, ?, ?, ?, ?)",
                    d.IdTercero, d.Tipo, "Principal", d.Valor, true, false, false);
            await s.EjecutarAsync(
                "INSERT INTO HistorialTerceros (IdTercero, IdOperacion, FechaHora, Operador, Entidad, IdRegistro, Operacion, Campo, ValorAntiguo, ValorNuevo) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                grupo.Key, Guid.NewGuid().ToString(), ahora, "proceso:migracion 20261101_1300", "DatosContacto", grupo.Key, "ALTA", "DatosContacto", null,
                "De la ficha antigua: " + string.Join("; ", grupo.Select(d => $"{(d.Tipo == "EMAIL" ? "Email" : "Teléfono")} {d.Valor}")));
        }
    }

    private static string ClaveEmail(string valor) => new(valor.Where(c => !char.IsWhiteSpace(c)).Select(char.ToLowerInvariant).ToArray());

    private static string Cifras(string? valor) => new((valor ?? "").Where(char.IsAsciiDigit).ToArray());

    /// <summary>Fila de una tabla de cuentas por ejercicio con lo necesario para trasladarla.</summary>
    public sealed record FilaCuentaEjercicio(int Id, int IdRol, int IdCuentaContable, int? IdIdentidadContable, string? IdSociedad, string? Ejercicio, bool EsPredeterminada);

    /// <summary>Filas de una tabla por ejercicio con su identidad y su sociedad (nulas si no se pueden resolver).</summary>
    public static async Task<IReadOnlyList<FilaCuentaEjercicio>> LeerFilasAntiguasAsync(ISesionDatos s, string tabla, string claveRol)
    {
        if (!s.LeerEsquema().ExisteTabla(tabla)) return [];
        var id = tabla == AntiguaClientes ? "IdCuentaClienteEjercicio" : "IdCuentaProveedorEjercicio";
        return await s.ConsultarAsync(
            $"SELECT t.{id} AS Id, t.{claveRol} AS IdRol, t.IdCuentaContable, cc.IdIdentidadContable, se.IdSociedad, se.Ejercicio, t.EsPredeterminada " +
            $"FROM ({tabla} AS t LEFT JOIN CuentasContables AS cc ON t.IdCuentaContable = cc.IdCuentaContable) " +
            "LEFT JOIN SociedadesEjercicios AS se ON t.IdSociedadEjercicio = se.IdSociedadEjercicio",
            f => new FilaCuentaEjercicio(f.Entero("Id"), f.Entero("IdRol"), f.Entero("IdCuentaContable"), f.EnteroNulo("IdIdentidadContable"),
                f.Texto("IdSociedad"), f.Texto("Ejercicio"), f.Logico("EsPredeterminada")));
    }

    /// <summary>Para cada rol y sociedad, la identidad que gana: la predeterminada del ejercicio más reciente.</summary>
    public static IEnumerable<(int IdRol, string IdSociedad, int IdIdentidad)> Ganadoras(IEnumerable<FilaCuentaEjercicio> filas) =>
        filas.Where(f => f.IdIdentidadContable is not null && !string.IsNullOrWhiteSpace(f.IdSociedad))
            .GroupBy(f => (f.IdRol, IdSociedad: f.IdSociedad!.Trim()))
            .Select(g => g.OrderByDescending(f => f.Ejercicio?.Trim(), StringComparer.Ordinal).ThenByDescending(f => f.EsPredeterminada).ThenByDescending(f => f.Id).First())
            .Select(f => (f.IdRol, f.IdSociedad!.Trim(), f.IdIdentidadContable!.Value));

    private static async Task TrasladarAsync(ISesionDatos s, string antigua, string claveRol, string nueva, string? clase)
    {
        foreach (var (idRol, sociedad, identidad) in Ganadoras(await LeerFilasAntiguasAsync(s, antigua, claveRol)))
        {
            var filtroClase = clase is null ? "" : " AND Clase = ?";
            object?[] clave = clase is null ? [idRol, sociedad] : [idRol, sociedad, clase];
            if (Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {nueva} WHERE {claveRol} = ? AND IdSociedad = ?{filtroClase}", clave)) > 0) continue;
            if (clase is null)
                await s.EjecutarAsync($"INSERT INTO {nueva} ({claveRol}, IdSociedad, IdIdentidadContable) VALUES (?, ?, ?)", idRol, sociedad, identidad);
            else
                await s.EjecutarAsync($"INSERT INTO {nueva} ({claveRol}, IdSociedad, Clase, IdIdentidadContable) VALUES (?, ?, ?, ?)", idRol, sociedad, clase, identidad);
        }
    }

    /// <summary>Comprobación previa: si alguna fila no se puede trasladar (cuenta o ejercicio inexistente), no se cambia nada.</summary>
    private static async Task<Error?> ComprobarTrasladoAsync(ISesionDatos s, ContextoMigracion _)
    {
        var malas = new List<string>();
        foreach (var (tabla, rol) in new[] { (AntiguaClientes, "IdCliente"), (AntiguaProveedores, "IdProveedor") })
            foreach (var f in await LeerFilasAntiguasAsync(s, tabla, rol))
            {
                if (f.IdIdentidadContable is null) malas.Add($"{tabla} fila {f.Id}: la cuenta {f.IdCuentaContable} no existe");
                else if (string.IsNullOrWhiteSpace(f.IdSociedad)) malas.Add($"{tabla} fila {f.Id}: su ejercicio no tiene sociedad");
            }
        if (malas.Count == 0) return null;
        return new Error("Esquema.CuentasRolesSinTrasladar",
            $"No puedo pasar las cuentas de los roles a la sociedad: hay {malas.Count} filas que no se pueden trasladar. No he cambiado nada.",
            string.Join("; ", malas.Take(20)) + (malas.Count > 20 ? $"; y {malas.Count - 20} más" : ""),
            "Esas filas apuntan a una cuenta contable o a un ejercicio que ya no existen.",
            "Corrige o borra esas filas en la BD (o pide ayuda al responsable) y vuelve a ejecutar el ActualizadorEsquema.");
    }
}
