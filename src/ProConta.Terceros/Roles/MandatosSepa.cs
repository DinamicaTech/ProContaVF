using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;

namespace ProConta.Terceros.Roles;

/// <summary>Valores de MandatosSEPA.Tipo, Estado y OrigenFechaFirma.</summary>
public static class ValoresMandatoSepa
{
    public const string Periodico = "RCUR";
    public const string Unico = "OOFF";
    public const string Activo = "ACTIVO";
    public const string Baja = "BAJA";
    public const string Firmado = "FIRMADO";
    public const string Contrato = "CONTRATO";
    public const string Factura = "FACTURA";
    public const string Manual = "MANUAL";

    /// <summary>Texto para el operador del origen de la fecha de firma.</summary>
    public static string TextoOrigen(string? origen) => origen switch
    {
        Firmado => "mandato firmado",
        Contrato => "firma del contrato",
        Factura => "primera factura SEPA",
        Manual => "escrita a mano",
        _ => "",
    };
}

/// <summary>
/// Mandato SEPA Core de un cliente en una empresa (facturacion/remesas-sepa 2026-12-11, terceros/roles/mandato-sepa): la referencia y
/// la fecha de firma que lleva cada recibo de las remesas. <paramref name="Id"/> es 0 en uno nuevo.
/// </summary>
public sealed record MandatoSepaGuardado(int Id, string IdSociedad, int IdCliente, string Referencia, DateTime? FechaFirma, string? OrigenFechaFirma,
    string Iban, string Tipo, string Estado, DateTime? FechaUltimoCargo)
{
    public bool Activo => Estado == ValoresMandatoSepa.Activo;
}

/// <summary>Mandato que se propone crear al cargar los mandatos que ya conoce el banco.</summary>
public sealed record MandatoPropuesto(int IdCliente, string Cliente, string Referencia, string Iban, DateTime? FechaFirma, string? OrigenFechaFirma, DateTime? FechaUltimoCargo);

/// <summary>Reglas de los mandatos, sin BD.</summary>
public static class ReglasMandatosSepa
{
    /// <summary>Meses sin cargos tras los que un mandato caduca (Rulebook SEPA Core).</summary>
    public const int MesesCaducidad = 36;

    /// <summary>Longitud máxima de la referencia del mandato (MndtId).</summary>
    public const int LongitudReferencia = 35;

    private const string Permitidos = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789/-?:().,'+ ";

    /// <summary>
    /// El mandato ha caducado: más de 36 meses desde su último cargo (o, si nunca se usó desde ProContaVF, desde su firma) hasta
    /// la fecha de cargo de la remesa.
    /// </summary>
    public static bool Caducado(MandatoSepaGuardado m, DateTime fechaCargo)
    {
        ArgumentNullException.ThrowIfNull(m);
        var desde = m.FechaUltimoCargo ?? m.FechaFirma;
        return desde is { } d && d.Date.AddMonths(MesesCaducidad) < fechaCargo.Date;
    }

    /// <summary>Error de la referencia (vacía, larga o con caracteres que el esquema SEPA no admite); null si vale.</summary>
    public static Error? ErrorReferencia(string? referencia)
    {
        var r = referencia?.Trim() ?? "";
        if (r.Length == 0)
            return new Error("Mandato.SinReferencia", "Falta la referencia del mandato.", null, "Cada recibo lleva la referencia del mandato con que lo autorizó el cliente.",
                "Escribe la que tiene el banco (normalmente la subcuenta 430 del cliente).");
        if (r.Length > LongitudReferencia)
            return new Error("Mandato.ReferenciaLarga", $"La referencia del mandato tiene {r.Length} caracteres y el máximo es {LongitudReferencia}.", r, null, "Acórtala.");
        if (r.Any(c => !Permitidos.Contains(c, StringComparison.Ordinal)) || r.StartsWith('/') || r.EndsWith('/') || r.Contains("//", StringComparison.Ordinal))
            return new Error("Mandato.ReferenciaCaracteres", "La referencia del mandato tiene caracteres que el banco no admite.", r,
                "Solo se admiten letras sin acentos, números, espacios y / - ? : ( ) . , ' +, y no puede empezar ni acabar en «/» ni llevar «//».", "Quita los caracteres no admitidos.");
        return null;
    }

    /// <summary>Errores que impiden guardar el mandato.</summary>
    public static IReadOnlyList<Error> Validar(MandatoSepaGuardado m, DateTime hoy)
    {
        ArgumentNullException.ThrowIfNull(m);
        var errores = new List<Error>();
        if (ErrorReferencia(m.Referencia) is { } e) errores.Add(e);
        if (!Ibanes.EsValido(m.Iban))
            errores.Add(new Error("Mandato.Iban", "El IBAN del mandato no es válido.", m.Referencia, "Los recibos se cargan en esa cuenta.", "Revisa el IBAN del cliente en su ficha."));
        if (m.FechaFirma is { } f && f.Date > hoy.Date)
            errores.Add(new Error("Mandato.FirmaFutura", $"La fecha de firma del mandato ({f:dd/MM/yyyy}) es posterior a hoy.", m.Referencia, null, "Escribe la fecha en que el cliente lo firmó."));
        if (m.Tipo is not (ValoresMandatoSepa.Periodico or ValoresMandatoSepa.Unico))
            errores.Add(new Error("Mandato.Tipo", "El tipo de mandato tiene que ser periódico o único.", m.Referencia, null, "Elige «Periódico» o «Único» en el tipo de mandato."));
        return errores;
    }

    /// <summary>
    /// Fecha de firma de un mandato que ya tenía el banco (que no la guarda), por este orden (propietario 2026-12-11 12:14): la del
    /// mandato firmado si se tiene, la de firma del contrato del cliente y, a falta de contrato, la de su primera factura SEPA.
    /// </summary>
    public static (DateTime? Fecha, string? Origen) FechaFirmaPropuesta(DateTime? firmado, DateTime? contrato, DateTime? primeraFactura) =>
        firmado is { } a ? (a.Date, ValoresMandatoSepa.Firmado)
        : contrato is { } b ? (b.Date, ValoresMandatoSepa.Contrato)
        : primeraFactura is { } c ? (c.Date, ValoresMandatoSepa.Factura)
        : (null, null);
}

/// <summary>
/// Mandatos SEPA guardados por cliente y empresa (tabla MandatosSEPA). Un cliente tiene como mucho un mandato activo en cada empresa;
/// la referencia es única en la empresa.
/// </summary>
public sealed class RepositorioMandatosSepa(IBaseDatos bd, IReloj? reloj = null)
{
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    private const string Columnas = "IdMandatoSEPA, IdSociedad, IdCliente, Referencia, FechaFirma, OrigenFechaFirma, Iban, Tipo, Estado, FechaUltimoCargo";

    public static MandatoSepaGuardado Leer(IFilaDatos f) => new(f.Entero("IdMandatoSEPA"), f.Texto("IdSociedad") ?? "", f.Entero("IdCliente"),
        f.Texto("Referencia") ?? "", f.FechaNula("FechaFirma"), f.Texto("OrigenFechaFirma"), f.Texto("Iban") ?? "", f.Texto("Tipo") ?? ValoresMandatoSepa.Periodico,
        f.Texto("Estado") ?? ValoresMandatoSepa.Activo, f.FechaNula("FechaUltimoCargo"));

    /// <summary>Mandato activo del cliente en la empresa (el más reciente si hubiera más de uno); null si no tiene.</summary>
    public Task<MandatoSepaGuardado?> ActivoAsync(string idSociedad, int idCliente) => bd.EjecutarAsync(s => ActivoAsync(s, idSociedad, idCliente));

    internal static Task<MandatoSepaGuardado?> ActivoAsync(ISesionDatos s, string idSociedad, int idCliente) =>
        s.ConsultarPrimeroAsync($"SELECT TOP 1 {Columnas} FROM MandatosSEPA WHERE IdSociedad = ? AND IdCliente = ? AND Estado = ? ORDER BY IdMandatoSEPA DESC",
            f => (MandatoSepaGuardado?)Leer(f), idSociedad, idCliente, ValoresMandatoSepa.Activo);

    /// <summary>Mandatos activos de la empresa, por cliente.</summary>
    public Task<IReadOnlyDictionary<int, MandatoSepaGuardado>> ActivosAsync(string idSociedad) => bd.EjecutarAsync(async s =>
    {
        var todos = await s.ConsultarAsync($"SELECT {Columnas} FROM MandatosSEPA WHERE IdSociedad = ? AND Estado = ? ORDER BY IdMandatoSEPA",
            Leer, idSociedad, ValoresMandatoSepa.Activo);
        return (IReadOnlyDictionary<int, MandatoSepaGuardado>)todos.GroupBy(m => m.IdCliente).ToDictionary(g => g.Key, g => g.Last());
    });

    /// <summary>
    /// Guarda el mandato (alta si su Id es 0). Si es activo, da de baja el otro activo del cliente en la empresa. La referencia no
    /// puede repetirse en la empresa.
    /// </summary>
    public async Task<Resultado<MandatoSepaGuardado>> GuardarAsync(MandatoSepaGuardado m, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(m);
        ArgumentNullException.ThrowIfNull(actor);
        var limpio = m with { Referencia = m.Referencia.Trim(), Iban = Ibanes.Normalizar(m.Iban) ?? "" };
        var errores = ReglasMandatosSepa.Validar(limpio, _reloj.Ahora);
        if (errores.Count > 0) return Resultado<MandatoSepaGuardado>.Fallo(errores);
        return await bd.EnTransaccionAsync(async s =>
        {
            var repetido = await s.EscalarAsync("SELECT COUNT(*) FROM MandatosSEPA WHERE IdSociedad = ? AND Referencia = ? AND IdMandatoSEPA <> ?",
                limpio.IdSociedad, limpio.Referencia, limpio.Id);
            if (Convert.ToInt32(repetido, CultureInfo.InvariantCulture) > 0)
                return Resultado<MandatoSepaGuardado>.Fallo(new Error("Mandato.ReferenciaRepetida", $"Ya hay otro mandato con la referencia {limpio.Referencia} en esta empresa.",
                    limpio.Referencia, "El banco identifica cada mandato por su referencia.", "Escribe otra referencia o revisa el mandato del otro cliente."));
            var ahora = _reloj.Ahora;
            int id;
            if (limpio.Id == 0)
            {
                await s.EjecutarAsync("INSERT INTO MandatosSEPA (IdSociedad, IdCliente, Referencia, FechaFirma, OrigenFechaFirma, Iban, Tipo, Estado, FechaUltimoCargo, FechaAlta, OperadorAlta) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", limpio.IdSociedad, limpio.IdCliente, limpio.Referencia, limpio.FechaFirma, limpio.OrigenFechaFirma, limpio.Iban,
                    limpio.Tipo, limpio.Estado, limpio.FechaUltimoCargo, ahora, actor.Nombre);
                id = await s.UltimoIdAsync();
            }
            else
            {
                await s.EjecutarAsync("UPDATE MandatosSEPA SET Referencia = ?, FechaFirma = ?, OrigenFechaFirma = ?, Iban = ?, Tipo = ?, Estado = ?, FechaModificacion = ?, " +
                    "OperadorModificacion = ? WHERE IdMandatoSEPA = ?", limpio.Referencia, limpio.FechaFirma, limpio.OrigenFechaFirma, limpio.Iban, limpio.Tipo, limpio.Estado,
                    ahora, actor.Nombre, limpio.Id);
                id = limpio.Id;
            }
            if (limpio.Activo)
                await s.EjecutarAsync("UPDATE MandatosSEPA SET Estado = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdSociedad = ? AND IdCliente = ? AND Estado = ? AND IdMandatoSEPA <> ?",
                    ValoresMandatoSepa.Baja, ahora, actor.Nombre, limpio.IdSociedad, limpio.IdCliente, ValoresMandatoSepa.Activo, id);
            return Resultado<MandatoSepaGuardado>.Correcto(limpio with { Id = id });
        });
    }

    /// <summary>
    /// Mandatos que se proponen crear para cargar los que ya tiene el banco: los clientes de la empresa con IBAN, sin mandato activo y
    /// con alguna factura SEPA (o forma de pago SEPA por defecto). Referencia = código de su subcuenta 430 en el último ejercicio (como
    /// en la remesa programada del banco); fecha de firma según <see cref="ReglasMandatosSepa.FechaFirmaPropuesta"/>.
    /// </summary>
    public Task<IReadOnlyList<MandatoPropuesto>> ProponerInicialesAsync(string idSociedad) => bd.EjecutarAsync(async s =>
    {
        var conMandato = (await s.ConsultarAsync("SELECT IdCliente FROM MandatosSEPA WHERE IdSociedad = ? AND Estado = ?", f => f.Entero("IdCliente"), idSociedad, ValoresMandatoSepa.Activo)).ToHashSet();
        var clientes = await s.ConsultarAsync(
            "SELECT DISTINCT c.IdCliente, c.IBAN, c.IdTercero, t.Nombre FROM ((Clientes AS c INNER JOIN Terceros AS t ON c.IdTercero = t.IdTercero) " +
            "INNER JOIN CuentasClientesSociedad AS ccs ON ccs.IdCliente = c.IdCliente) WHERE ccs.IdSociedad = ? AND ccs.Clase = 'CLIENTE' AND c.IBAN IS NOT NULL AND c.IBAN <> ''",
            f => (Id: f.Entero("IdCliente"), Iban: f.Texto("IBAN") ?? "", Tercero: f.Entero("IdTercero"), Nombre: (f.Texto("Nombre") ?? "").Trim()), idSociedad);
        var resultado = new List<MandatoPropuesto>();
        foreach (var c in clientes.Where(c => !conMandato.Contains(c.Id)).OrderBy(c => c.Nombre, StringComparer.CurrentCulture))
        {
            var facturas = await s.ConsultarPrimeroAsync(
                "SELECT MIN(f.FechaFactura) AS Primera, COUNT(*) AS N FROM (Facturas AS f INNER JOIN SociedadesEjercicios AS se ON f.IdSociedadEjercicio = se.IdSociedadEjercicio) " +
                "INNER JOIN FormasPago AS fp ON f.FormaDePago = fp.Id WHERE se.IdSociedad = ? AND f.IdCliente = ? AND fp.SEPA = True AND f.NumeroFactura IS NOT NULL",
                f => (Primera: f.FechaNula("Primera"), N: f.Entero("N")), idSociedad, c.Id);
            var porDefecto = await s.EscalarAsync("SELECT COUNT(*) FROM CuentasClientesSociedad AS ccs INNER JOIN FormasPago AS fp ON ccs.IdFormaPagoDefecto = fp.Id " +
                "WHERE ccs.IdCliente = ? AND ccs.IdSociedad = ? AND ccs.Clase = 'CLIENTE' AND fp.SEPA = True", c.Id, idSociedad);
            if (facturas.N == 0 && Convert.ToInt32(porDefecto, CultureInfo.InvariantCulture) == 0) continue;
            resultado.Add(await PropuestaAsync(s, idSociedad, c.Id, c.Tercero, c.Nombre, c.Iban, facturas.Primera));
        }
        return (IReadOnlyList<MandatoPropuesto>)resultado;
    });

    /// <summary>
    /// Mandato que se propone para un cliente sin mandato (botón «Mandato SEPA…» de su ficha): referencia = su subcuenta, IBAN el de la
    /// ficha, fecha de firma la del contrato o la de su primera factura SEPA (estimadas) y último cargo el de su última factura SEPA cobrada.
    /// </summary>
    public Task<MandatoPropuesto> ProponerAsync(string idSociedad, int idCliente, int idTercero, string nombre, string? iban) => bd.EjecutarAsync(async s =>
    {
        var primera = await s.ConsultarPrimeroAsync(
            "SELECT MIN(f.FechaFactura) AS Primera FROM (Facturas AS f INNER JOIN SociedadesEjercicios AS se ON f.IdSociedadEjercicio = se.IdSociedadEjercicio) " +
            "INNER JOIN FormasPago AS fp ON f.FormaDePago = fp.Id WHERE se.IdSociedad = ? AND f.IdCliente = ? AND fp.SEPA = True AND f.NumeroFactura IS NOT NULL",
            f => f.FechaNula("Primera"), idSociedad, idCliente);
        return await PropuestaAsync(s, idSociedad, idCliente, idTercero, nombre, iban ?? "", primera);
    });

    private static async Task<MandatoPropuesto> PropuestaAsync(ISesionDatos s, string idSociedad, int idCliente, int idTercero, string nombre, string iban, DateTime? primeraFactura)
    {
        var codigo = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 cc.Codigo FROM (CuentasClientesSociedad AS ccs INNER JOIN CuentasContables AS cc ON cc.IdIdentidadContable = ccs.IdIdentidadContable) " +
            "INNER JOIN SociedadesEjercicios AS se ON cc.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE ccs.IdCliente = ? AND ccs.IdSociedad = ? AND ccs.Clase = 'CLIENTE' " +
            "ORDER BY se.Ejercicio DESC", f => f.Texto("Codigo"), idCliente, idSociedad);
        var contrato = await FirmaContratoAsync(s, idSociedad, idCliente, idTercero);
        var ultimo = await s.ConsultarPrimeroAsync(
            "SELECT MAX(f.FechaFactura) AS Ultima FROM (Facturas AS f INNER JOIN SociedadesEjercicios AS se ON f.IdSociedadEjercicio = se.IdSociedadEjercicio) " +
            "INNER JOIN FormasPago AS fp ON f.FormaDePago = fp.Id WHERE se.IdSociedad = ? AND f.IdCliente = ? AND fp.SEPA = True AND f.LineaN43 > 0",
            f => f.FechaNula("Ultima"), idSociedad, idCliente);
        var (fecha, origen) = ReglasMandatosSepa.FechaFirmaPropuesta(null, contrato, primeraFactura);
        return new MandatoPropuesto(idCliente, nombre, (codigo ?? idCliente.ToString(CultureInfo.InvariantCulture)).Trim(), Ibanes.Normalizar(iban) ?? iban, fecha, origen, ultimo);
    }

    /// <summary>Crea los mandatos propuestos (todos o ninguno). Devuelve cuántos ha creado.</summary>
    public async Task<Resultado<int>> CrearInicialesAsync(string idSociedad, IReadOnlyList<MandatoPropuesto> propuestos, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(propuestos);
        ArgumentNullException.ThrowIfNull(actor);
        var errores = new List<Error>();
        foreach (var p in propuestos)
            foreach (var e in ReglasMandatosSepa.Validar(Mandato(idSociedad, p), _reloj.Ahora))
                errores.Add(e with { RegistroAfectado = $"{p.Cliente} ({p.Referencia})" });
        foreach (var g in propuestos.GroupBy(p => p.Referencia).Where(g => g.Count() > 1))
            errores.Add(new Error("Mandato.ReferenciaRepetida", $"La referencia {g.Key} se repite en {g.Count()} clientes.", string.Join(", ", g.Select(p => p.Cliente)), null,
                "Corrige la referencia de uno de ellos en su ficha y vuelve a cargar los mandatos."));
        if (errores.Count > 0) return Resultado<int>.Fallo(errores);
        return await bd.EnTransaccionAsync(async s =>
        {
            var ahora = _reloj.Ahora;
            foreach (var p in propuestos)
            {
                if (await ActivoAsync(s, idSociedad, p.IdCliente) is not null) continue;
                var repetido = await s.EscalarAsync("SELECT COUNT(*) FROM MandatosSEPA WHERE IdSociedad = ? AND Referencia = ?", idSociedad, p.Referencia);
                if (Convert.ToInt32(repetido, CultureInfo.InvariantCulture) > 0)
                    return Resultado<int>.Fallo(new Error("Mandato.ReferenciaRepetida", $"Ya hay un mandato con la referencia {p.Referencia} en esta empresa.", p.Cliente, null,
                        "Corrige la referencia de uno de los dos clientes en su ficha y vuelve a cargar los mandatos."));
                var m = Mandato(idSociedad, p);
                await s.EjecutarAsync("INSERT INTO MandatosSEPA (IdSociedad, IdCliente, Referencia, FechaFirma, OrigenFechaFirma, Iban, Tipo, Estado, FechaUltimoCargo, FechaAlta, OperadorAlta) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", m.IdSociedad, m.IdCliente, m.Referencia, m.FechaFirma, m.OrigenFechaFirma, m.Iban, m.Tipo, m.Estado, m.FechaUltimoCargo,
                    ahora, actor.Nombre);
            }
            return Resultado<int>.Correcto(propuestos.Count);
        });
    }

    private static MandatoSepaGuardado Mandato(string idSociedad, MandatoPropuesto p) =>
        new(0, idSociedad, p.IdCliente, p.Referencia, p.FechaFirma, p.OrigenFechaFirma, p.Iban, ValoresMandatoSepa.Periodico, ValoresMandatoSepa.Activo, p.FechaUltimoCargo);

    /// <summary>Primera fecha de firma de un contrato del cliente: los de alquiler de la empresa en que es arrendatario y los antiguos de su ficha.</summary>
    private static async Task<DateTime?> FirmaContratoAsync(ISesionDatos s, string idSociedad, int idCliente, int idTercero)
    {
        var esquema = s.LeerEsquema();
        DateTime? alquiler = null, antiguo = null;
        if (esquema.Tabla("ContratosAlquiler") is not null)
            alquiler = await s.ConsultarPrimeroAsync(
                "SELECT MIN(c.FechaFirma) AS Firma FROM ContratosAlquiler AS c INNER JOIN ContratosAlquilerPersonas AS p ON p.IdContratoAlquiler = c.IdContratoAlquiler " +
                "WHERE c.IdSociedad = ? AND p.Papel = 'ARRENDATARIO' AND p.IdTercero = ?", f => f.FechaNula("Firma"), idSociedad, idTercero);
        if (esquema.Tabla("Contratos")?.Columna("FechaFirma") is not null)
            antiguo = await s.ConsultarPrimeroAsync("SELECT MIN(FechaFirma) AS Firma FROM Contratos WHERE IdCliente = ?", f => f.FechaNula("Firma"), idCliente);
        return (alquiler, antiguo) switch
        {
            ({ } a, { } b) => a < b ? a : b,
            ({ } a, null) => a,
            (null, { } b) => b,
            _ => null,
        };
    }
}
