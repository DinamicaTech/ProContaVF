using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros;
using ProConta.Terceros.Roles;

namespace ProConta.Compras.Proveedores;

/// <summary>Lo que se sabe del proveedor al darlo de alta desde una factura de compra.</summary>
/// <param name="ZonaFiscal">Zona fiscal elegida en el diálogo (terceros/tercero/zona-fiscal); null, la que proponen el NIF y el código postal.</param>
public sealed record DatosAltaProveedor(string Nif, string RazonSocial, string? NombreComercial = null, string? Direccion = null,
    string? Telefono = null, string? Email = null, string? CodigoPostal = null, ZonaFiscal? ZonaFiscal = null)
{
    /// <summary>Zona que se propone en el diálogo de alta por el NIF y el código postal (un NIF con prefijo de país se toma como extranjero).</summary>
    public static PropuestaZonaFiscal? Proponer(string? nif, string? codigoPostal) =>
        ZonasFiscales.Proponer(nif, Nucleo.Identificacion.Nif.EsValido(nif) ? null : "VAT", null, codigoPostal);
}

/// <summary>Proveedor dado de alta (o el tercero que ya existía con ese NIF, ahora proveedor) y su cuenta de acreedor.</summary>
public sealed record ProveedorCreado(int IdProveedor, int IdTercero, string Nif, string Nombre, string Cuenta, bool TerceroExistente);

/// <summary>
/// Respuesta de la AEAT (o del VIES, para un NIF comunitario) sobre un NIF. <c>Consultado</c> = false: no se pudo preguntar
/// (sin certificado, sin conexión…), con el motivo. <c>Vies</c>: con un NIF comunitario, si está en el VIES (null, sin saberlo).
/// </summary>
public sealed record ResultadoNifAeat(bool Consultado, bool Identificado, string? RazonSocial, string? Motivo, bool? Vies = null)
{
    public static ResultadoNifAeat SinConsultar(string motivo) => new(false, false, null, motivo);
}

/// <summary>Respuesta del VIES: <c>Valido</c> = dado de alta para operaciones intracomunitarias; el nombre, si el país lo da.</summary>
public sealed record ResultadoVies(bool Consultado, bool Valido, string? Nombre, string? Motivo)
{
    public static ResultadoVies SinConsultar(string motivo) => new(false, false, null, motivo);
}

/// <summary>Consulta de un NIF-IVA comunitario en el VIES de la Comisión Europea.</summary>
public interface IConsultaVies
{
    Task<ResultadoVies> ConsultarAsync(string pais, string numero, CancellationToken cancelacion = default);
}

/// <summary>Consulta de la razón social de un NIF español en la AEAT (servicio VNifV2) con el certificado de la empresa.</summary>
public interface IConsultaNifAeat
{
    Task<ResultadoNifAeat> ConsultarAsync(string idSociedad, string nif, string? nombre, CancellationToken cancelacion = default);
}

/// <summary>
/// Alta de proveedor desde la factura de compra (compras/pantallas 2026-11-06 12:10 y 13:16). La razón social se confirma
/// primero con la AEAT si la empresa tiene certificado; si no hay confirmación, la pantalla pide los datos. El proveedor
/// se crea como acreedor (cuenta 410, la siguiente libre del ejercicio de trabajo); la primera exportación de su factura
/// preguntará si es proveedor (400). Si ya hay un único tercero con ese NIF, se le da el rol en lugar de duplicarlo.
/// </summary>
public sealed class ServicioAltaProveedorCompra(IBaseDatos bd, IRepositorioTerceros terceros, ServicioRoles roles, ICatalogoCuentas cuentas,
    IConsultaNifAeat? aeat, Actor actor, IConsultaVies? vies = null)
{
    private static readonly HashSet<string> PaisesUe = new(StringComparer.Ordinal)
    {
        "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "EL", "FI", "FR", "HR", "HU", "IE", "IT", "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK", "XI"
    };

    /// <summary>
    /// País y número para el VIES de un NIF comunitario no español («DE123456789» → DE, 123456789; Grecia, GR o EL → EL);
    /// null si no lo es.
    /// </summary>
    public static (string Pais, string Numero)? NifComunitario(string? nif)
    {
        var n = Nif.Normalizar(nif ?? "");
        if (n.Length < 4 || !char.IsAsciiLetter(n[0]) || !char.IsAsciiLetter(n[1])) return null;
        var pais = n[..2] == "GR" ? "EL" : n[..2];
        return PaisesUe.Contains(pais) ? (pais, n[2..]) : null;
    }

    /// <summary>
    /// Marca VIES del proveedor (Proveedores.EstadoVies, propietario 2026-11-07 20:25): «VIES», «NO VIES» o null (sin verificar).
    /// </summary>
    public Task GuardarViesAsync(int idProveedor, bool enVies) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Proveedores SET EstadoVies = ?, FechaVies = ? WHERE IdProveedor = ?",
            enVies ? EstadoViesSi : EstadoViesNo, DateTime.Now, idProveedor));

    public const string EstadoViesSi = "VIES", EstadoViesNo = "NO VIES";

    /// <summary>Consulta el VIES y guarda la marca del proveedor; null si no se ha podido consultar.</summary>
    public async Task<bool?> VerificarViesAsync(int idProveedor, string nif, CancellationToken cancelacion = default)
    {
        if (NifComunitario(nif) is not { } ue) return null;
        var r = await ConsultarViesAsync(ue.Pais, ue.Numero, cancelacion);
        if (r.Vies is not { } enVies) return null;
        await GuardarViesAsync(idProveedor, enVies);
        return enVies;
    }

    public const string CuentaAcreedores = "410";
    public const string CuentaProveedores = "400";

    /// <summary>
    /// Alta automática al leer la factura (compras/pantallas 2026-11-07): con el NIF leído se consulta la razón social en
    /// la AEAT y, si esa razón social aparece en el texto del PDF, se da de alta como acreedor (410). Que el nombre esté en
    /// la factura es la salvaguarda contra un NIF mal leído. Devuelve lo que dijo la AEAT y el proveedor, si se creó.
    /// </summary>
    /// <param name="nombreComercial">
    /// Nombre comercial del proveedor nuevo: el de la subcarpeta del PDF (compras/pantallas 2026-12-06), porque las carpetas de
    /// proveedores se llaman por cómo se les conoce. Null o vacío, sin nombre comercial.
    /// </param>
    public async Task<(ResultadoNifAeat Aeat, ProveedorCreado? Creado, string? Error)> AltaAutomaticaAsync(ContextoSociedadEjercicio ctx, string nif, string? textoPdf,
        string? nombreLeido, CancellationToken cancelacion = default, string? nombreComercial = null)
    {
        var aeat = await ConsultarAsync(ctx, nif, nombreLeido, cancelacion);
        if (!aeat.Identificado || string.IsNullOrWhiteSpace(aeat.RazonSocial) || !NombreEnTexto(aeat.RazonSocial, textoPdf)) return (aeat, null, null);
        var r = await AltaAsync(ctx, new DatosAltaProveedor(nif, aeat.RazonSocial.Trim(), Vacio(nombreComercial)));
        if (r.EsCorrecto && aeat.Vies is { } enVies) await GuardarViesAsync(r.Valor.IdProveedor, enVies);
        return r.EsCorrecto ? (aeat, r.Valor, null) : (aeat, null, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
    }

    private static readonly HashSet<string> FormasJuridicas = new(StringComparer.Ordinal)
    {
        "SL", "SLU", "SLL", "SLNE", "SA", "SAU", "SAL", "SC", "SCP", "SCOOP", "COOP", "CB", "SRL", "SOCIEDAD", "LIMITADA", "ANONIMA", "UNIPERSONAL",
        "LABORAL", "COOPERATIVA", "CIVIL", "PROFESIONAL", "COMUNIDAD", "BIENES", "DE", "Y", "EN"
    };

    /// <summary>
    /// ¿La razón social está en el texto? Sin mayúsculas, acentos ni puntuación, y sin la forma jurídica («S.L.», «SL»,
    /// «Sociedad Limitada»…): sus palabras significativas tienen que aparecer seguidas en el texto.
    /// </summary>
    public static bool NombreEnTexto(string razonSocial, string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var nombre = Palabras(razonSocial).Where(p => !FormasJuridicas.Contains(p)).ToList();
        if (nombre.Count == 0 || string.Concat(nombre).Length < 4) return false;
        var buscado = " " + string.Join(" ", nombre) + " ";
        var enTexto = " " + string.Join(" ", Palabras(texto).Where(p => !FormasJuridicas.Contains(p))) + " ";
        return enTexto.Contains(buscado, StringComparison.Ordinal);
    }

    private static IEnumerable<string> Palabras(string texto)
    {
        var d = texto.Normalize(System.Text.NormalizationForm.FormD);
        var limpio = new System.Text.StringBuilder(d.Length);
        foreach (var ch in d)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == System.Globalization.UnicodeCategory.NonSpacingMark || ch == '.') continue;
            limpio.Append(char.IsLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : ' ');
        }
        return limpio.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// NIF comunitario en el VIES (propietario 2026-11-07 20:25): con el nombre, se trata como la razón social de la AEAT;
    /// sin él (Alemania…), solo se sabe si es válido y el alta pide los datos con el nombre leído.
    /// </summary>
    private async Task<ResultadoNifAeat> ConsultarViesAsync(string pais, string numero, CancellationToken cancelacion)
    {
        if (vies is null) return ResultadoNifAeat.SinConsultar("La consulta al VIES no está disponible.");
        ResultadoVies r;
        try { r = await vies.ConsultarAsync(pais, numero, cancelacion); }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancelacion.IsCancellationRequested)
        {
            return ResultadoNifAeat.SinConsultar(MotivoSinConsultar(ex, "el VIES"));
        }
        if (!r.Consultado) return ResultadoNifAeat.SinConsultar(r.Motivo ?? "No he podido consultar el VIES.");
        if (!r.Valido) return new ResultadoNifAeat(true, false, null, $"El NIF-IVA {pais}{numero} no está dado de alta en el VIES.", Vies: false);
        return r.Nombre is { } nombre
            ? new ResultadoNifAeat(true, true, nombre, null, Vies: true)
            : new ResultadoNifAeat(true, false, null, $"NIF-IVA válido en el VIES, pero {pais} no da el nombre: compruébalo con la factura.", Vies: true);
    }

    /// <summary>
    /// Pone el nombre comercial del tercero del proveedor (compras/pantallas 2026-11-07 20:10): el alta automática solo
    /// trae la razón social, y muchas veces el proveedor se conoce por su nombre comercial. Vacío, lo quita.
    /// </summary>
    public async Task<Resultado<bool>> NombreComercialAsync(int idTercero, string? nombreComercial)
    {
        var t = await terceros.ObtenerAsync(idTercero);
        if (t is null) return Resultado<bool>.Fallo(new Error("Proveedores.SinTercero", "No encuentro la ficha del proveedor.", null, null, "Vuelve a abrir la factura."));
        var nombre = string.IsNullOrWhiteSpace(nombreComercial) ? null : nombreComercial.Trim();
        if (nombre is { Length: > 150 }) return Resultado<bool>.Fallo(new Error("Proveedores.NombreComercialLargo", "El nombre comercial no puede pasar de 150 caracteres.", null, null, "Acórtalo."));
        if (t.NombreComercial == nombre) return Resultado<bool>.Correcto(false);
        t.NombreComercial = nombre;
        var r = await terceros.GuardarAsync(t, actor);
        return r.EsCorrecto ? Resultado<bool>.Correcto(true) : Resultado<bool>.Fallo(r.Errores);
    }

    /// <summary>
    /// Cambia la zona fiscal del tercero del proveedor desde la ficha de la factura (terceros/tercero/zona-fiscal): queda en su ficha
    /// y en su historial. Devuelve si ha cambiado.
    /// </summary>
    public async Task<Resultado<bool>> ZonaFiscalAsync(int idTercero, ZonaFiscal zona)
    {
        var t = await terceros.ObtenerAsync(idTercero);
        if (t is null) return Resultado<bool>.Fallo(new Error("Proveedores.SinTercero", "No encuentro la ficha del proveedor.", null, null, "Vuelve a abrir la factura."));
        if (t.ZonaFiscal == zona) return Resultado<bool>.Correcto(false);
        t.ZonaFiscal = zona;
        var r = await terceros.GuardarAsync(t, actor);
        return r.EsCorrecto ? Resultado<bool>.Correcto(true) : Resultado<bool>.Fallo(r.Errores);
    }

    /// <summary>Por qué no se ha podido consultar <paramref name="servicio"/>, con palabras del operador (el texto técnico no se enseña).</summary>
    private static string MotivoSinConsultar(Exception ex, string servicio) => ex switch
    {
        HttpRequestException or TaskCanceledException or OperationCanceledException =>
            $"No he podido consultar {servicio}: no hay conexión a internet o no ha respondido a tiempo. Comprueba el NIF con la factura o vuelve a intentarlo más tarde.",
        System.Security.Cryptography.CryptographicException =>
            $"No he podido consultar {servicio} con el certificado de la empresa. Revisa el certificado en Configuración › Parámetros y tablas › Empresas (campo «Certificado digital») y vuelve a intentarlo.",
        _ => $"No he podido consultar {servicio}. Comprueba el NIF con la factura y vuelve a intentarlo más tarde.",
    };

    /// <summary>NIF de la factura comprobado en la AEAT; sin certificado o sin servicio, sin consultar.</summary>
    public async Task<ResultadoNifAeat> ConsultarAsync(ContextoSociedadEjercicio ctx, string nif, string? nombre, CancellationToken cancelacion = default)
    {
        var n = Nif.Validar(nif);
        if (!n.EsCorrecto && NifComunitario(nif) is { } ue) return await ConsultarViesAsync(ue.Pais, ue.Numero, cancelacion);
        if (!n.EsCorrecto) return ResultadoNifAeat.SinConsultar("La AEAT solo comprueba NIF españoles.");
        if (aeat is null) return ResultadoNifAeat.SinConsultar("La consulta a la AEAT no está disponible.");
        try
        {
            return await aeat.ConsultarAsync(ctx.IdSociedad, n.Valor.Valor, nombre, cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancelacion.IsCancellationRequested)
        {
            return ResultadoNifAeat.SinConsultar(MotivoSinConsultar(ex, "la AEAT"));
        }
    }

    /// <summary>
    /// Da de alta el proveedor. <paramref name="comoProveedor"/>: con su cuenta de proveedor (400) en lugar de la de
    /// acreedor (410), cuando el operador ya lo ha decidido al guardar (compras/pantallas 2026-11-07). <paramref name="confirmada"/>: el
    /// operador lo ha elegido (alta desde la ficha): queda marcado para no volver a preguntarlo al exportar (compras/pantallas 2026-12-06).
    /// </summary>
    public async Task<Resultado<ProveedorCreado>> AltaAsync(ContextoSociedadEjercicio ctx, DatosAltaProveedor datos, bool comoProveedor = false, bool confirmada = false)
    {
        Resultado<ProveedorCreado> Fallo(string codigo, string mensaje, string? accion = null) =>
            Resultado<ProveedorCreado>.Fallo(new Error(codigo, mensaje, $"Proveedor {datos.Nif}", null, accion));
        var nif = Nif.Normalizar(datos.Nif);
        var razon = (datos.RazonSocial ?? "").Trim();
        if (nif.Length == 0) return Fallo("AltaProveedor.SinNif", "Falta el NIF del proveedor.", "Escríbelo en la ficha de la factura.");
        if (razon.Length == 0) return Fallo("AltaProveedor.SinRazonSocial", "Falta la razón social del proveedor.", "Escríbela tal como figura en la factura.");
        var validado = Nif.Validar(nif);
        var extranjero = !validado.EsCorrecto && nif.Length > 2 && char.IsAsciiLetter(nif[0]) && char.IsAsciiLetter(nif[1]) && !nif.StartsWith("ES", StringComparison.Ordinal);
        if (!validado.EsCorrecto && !extranjero) return Resultado<ProveedorCreado>.Fallo(validado.Errores);
        // La zona fiscal es obligatoria en el alta de proveedor (terceros/tercero/zona-fiscal): la elegida o la que dan el NIF y el código postal.
        if ((datos.ZonaFiscal ?? ZonasFiscales.Proponer(nif, extranjero ? "VAT" : null, null, datos.CodigoPostal)?.Zona) is not { } zona)
            return Fallo("AltaProveedor.SinZonaFiscal", "Falta la zona fiscal del proveedor.",
                "Elige si es de la Península y Baleares, de Canarias, Ceuta y Melilla, de la Unión Europea o de fuera de la UE.");

        // Un tercero que ya tiene ese NIF no se duplica: se le da el rol de proveedor.
        var mismos = await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdTercero, NIF FROM Terceros", f => (Id: f.Entero("IdTercero"), Nif: f.Texto("NIF"))));
        var conNif = mismos.Where(t => Nif.Normalizar(t.Nif) == nif).Select(t => t.Id).Distinct().ToList();
        if (conNif.Count > 1)
            return Fallo("AltaProveedor.NifRepetido", $"Hay {conNif.Count} terceros con el NIF {nif}.", "Elige cuál es el proveedor en Terceros y dale allí el rol.");

        int idTercero;
        var existente = conNif.Count == 1;
        string nombre;
        if (existente)
        {
            idTercero = conNif[0];
            var rol = await roles.AsegurarProveedorAsync(idTercero);
            if (!rol.EsCorrecto) return Resultado<ProveedorCreado>.Fallo(rol.Errores);
            var ficha = await terceros.ObtenerAsync(idTercero);
            nombre = ficha?.Nombre ?? razon;
            // La zona elegida en el diálogo (o la propuesta, si la ficha no tenía) pasa a la ficha que ya existía.
            if (ficha is not null && ficha.ZonaFiscal != zona && (datos.ZonaFiscal is not null || ficha.ZonaFiscal is null))
            {
                ficha.ZonaFiscal = zona;
                var g = await terceros.GuardarAsync(ficha, actor);
                if (!g.EsCorrecto) return Resultado<ProveedorCreado>.Fallo(g.Errores);
            }
        }
        else
        {
            var fisica = validado.EsCorrecto && validado.Valor.EsPersonaFisica;
            var t = new Tercero
            {
                TipoPersona = fisica ? TipoPersona.Fisica : TipoPersona.Juridica,
                // De una persona física solo se sabe el nombre completo de la factura: va entero en el nombre.
                NombrePersona = fisica ? razon : null,
                RazonSocial = fisica ? null : razon,
                NombreComercial = Vacio(datos.NombreComercial),
                Nif = nif,
                TipoIdentificacion = extranjero ? "VAT" : null,
                Pais = extranjero ? nif[..2] : null,
                Direccion = Vacio(datos.Direccion),
                CodigoPostal = Vacio(datos.CodigoPostal),
                ZonaFiscal = zona,
                Telefono = Vacio(datos.Telefono),
                Email = Vacio(datos.Email),
            };
            t.Roles.Proveedor = new RolProveedor { Activo = true };
            var guardado = await terceros.GuardarAsync(t, actor);
            if (!guardado.EsCorrecto) return Resultado<ProveedorCreado>.Fallo(guardado.Errores);
            idTercero = guardado.Valor.IdTercero;
            nombre = guardado.Valor.Nombre;
        }

        var idProveedor = (await roles.ObtenerAsync(idTercero)).IdProveedor!.Value;
        var actuales = await roles.CuentasAsync(idTercero, ctx);
        // Si ya tiene cuenta de acreedor o de proveedor en la empresa, se respeta.
        if ((actuales.Acreedor ?? actuales.Proveedor) is { ExisteEnEjercicio: true } ya)
            return Resultado<ProveedorCreado>.Correcto(new ProveedorCreado(idProveedor, idTercero, nif, nombre, ya.Codigo, existente));

        var cuenta = await CuentaAcreedorAsync(ctx, nombre, comoProveedor ? CuentaProveedores : CuentaAcreedores);
        if (!cuenta.EsCorrecto) return Resultado<ProveedorCreado>.Fallo(cuenta.Errores);
        var asignada = await roles.AsignarCuentaAsync(comoProveedor ? ClaseCuentaRol.Proveedor : ClaseCuentaRol.Acreedor, idProveedor, ctx.IdSociedad, cuenta.Valor.IdIdentidadContable);
        if (!asignada.EsCorrecto) return Resultado<ProveedorCreado>.Fallo(asignada.Errores);
        if (confirmada) await ConfirmarClaseAsync(idProveedor);
        return Resultado<ProveedorCreado>.Correcto(new ProveedorCreado(idProveedor, idTercero, nif, nombre, cuenta.Valor.Codigo, existente));
    }

    /// <summary>La siguiente subcuenta libre de la 410 (o la 400) en el ejercicio, con el nombre del proveedor, colgando de ella si existe.</summary>
    private async Task<Resultado<CuentaContable>> CuentaAcreedorAsync(ContextoSociedadEjercicio ctx, string nombre, string raiz)
    {
        var codigo = await cuentas.SiguienteSubcuentaAsync(ctx, raiz);
        if (codigo is null)
            return Resultado<CuentaContable>.Fallo(new Error("AltaProveedor.SinCodigos", $"No quedan códigos libres en la cuenta {raiz}.", nombre, null,
                "Asígnale la cuenta a mano en la ficha del tercero."));
        var padre = await cuentas.ResolverAsync(ctx, raiz);
        var texto = nombre.Length > ReglasCuenta.LongitudMaximaNombre ? nombre[..ReglasCuenta.LongitudMaximaNombre] : nombre;
        return await cuentas.AltaAsync(ctx, new AltaCuenta(codigo, texto, padre.EsCorrecto ? padre.Valor.IdCuentaContable : null));
    }

    /// <summary>Marca que ya se sabe si el proveedor es proveedor (400) o acreedor (410): Compras no lo vuelve a preguntar (Proveedores.ClaseConfirmada).</summary>
    public Task ConfirmarClaseAsync(int idProveedor) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Proveedores SET ClaseConfirmada = True WHERE IdProveedor = ?", idProveedor));

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
