using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;

namespace ProConta.Norma43.PayPal;

/// <summary>
/// Parámetros › Integraciones › «PayPal · Conexión» (norma43/integracion-con-paypal, entrega 1; regla «Integraciones»): el Client ID y el
/// Secret (cifrado, como en AWS) de una app REST «Live» de PayPal con el permiso «Transaction search», la fecha desde la que se descarga y
/// las formas de pago de empresa, que de momento solo se guardan, y la subcuenta de socios con que se compensa la parte pagada con saldo (entrega 2).
/// </summary>
public sealed class ProveedorConexionPayPal(IBaseDatos bd, ServicioPayPal? servicio) : ProveedorBase, IConEstadoConexion
{
    private const string Tabla = ServicioPayPal.TablaConexiones;

    public override string Clave => "conexionpaypal";
    public override string Titulo => "PayPal · Conexión";
    public override string Categoria => "Integraciones";
    public override string Finalidad => "Claves de la app de PayPal con que se descargan los movimientos de la cuenta PayPal («Descargar PayPal…» en Bancos).";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "conexión";
    public override IReadOnlyList<string> Sinonimos => ["paypal", "api", "client id", "secret", "credenciales", "movimientos", "transacciones"];
    public override IReadOnlyList<AccionMantenimiento> Acciones =>
        [new("probar", "Probar la conexión", "Pide a PayPal un token con las claves guardadas y busca los movimientos de las últimas 24 horas, sin guardar nada. Guarda antes los cambios.",
            Modifica: false)];

    /// <summary>Cómo conseguir las claves en developer.paypal.com.</summary>
    public static IReadOnlyList<ApartadoExplicacion> ComoObtenerClaves { get; } =
    [
        new("Qué necesitas", "La cuenta PayPal de la empresa y, en developer.paypal.com (entrando con esa cuenta), una app REST en modo «Live» solo para el programa, " +
            "con el permiso «Transaction search» y nada más. El programa solo lee movimientos: no puede pagar ni mover dinero."),
        new("1. Crear la app", "En developer.paypal.com › Apps & Credentials, cambia arriba a «Live» y pulsa «Create App». Ponle un nombre (por ejemplo ProConta) y tipo «Merchant»."),
        new("2. Darle el permiso", "Dentro de la app, en «Features», marca solo «Transaction search» y guarda. PayPal puede tardar unas horas en aplicarlo: " +
            "hasta entonces «Probar la conexión» dirá que no deja consultar los movimientos."),
        new("3. Copiar las claves", "En la misma página están el «Client ID» y el «Secret» (pulsa «Show»). Cópialos aquí y guarda. El Secret se guarda cifrado y no se vuelve a mostrar."),
        new("4. Comprobarlo", "Pulsa «Probar la conexión». Después, en Bancos, «Descargar PayPal…» trae los movimientos desde la fecha de «Descargar desde»."),
    ];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("ClienteId", "Client ID", TipoCampo.Codigo) { Longitud = 128, Ancho = "l", Sinonimos = ["client id", "cliente", "credenciales"], Explicacion = ComoObtenerClaves,
            Ayuda = "El «Client ID» de la app «Live» de developer.paypal.com › Apps & Credentials. Haz clic en la etiqueta para ver cómo conseguirlo." },
        new("Secreto", "Secret", TipoCampo.Secreto) { Longitud = 128, Ancho = "l", Sinonimos = ["secret", "secreto", "clave"], Explicacion = ComoObtenerClaves,
            Ayuda = "El «Secret» de la misma app. Se guarda cifrado y no se vuelve a mostrar. Déjalo vacío para conservar el guardado." },
        new("EstadoSecreto", "Secret guardado") { SoloLectura = true, Ancho = "m", Ayuda = "Dice si hay un Secret de PayPal guardado, sin mostrarlo. Se cambia en «Secret»." },
        new("DescargarDesde", "Descargar desde", TipoCampo.Fecha) { Obligatorio = true, Ancho = "s", NuevaFila = true, Sinonimos = ["fecha", "desde"],
            Ayuda = "Primer día que se descarga la primera vez (los ejercicios anteriores no se tocan). Después, cada descarga sigue desde el último movimiento guardado." },
        new("FormasPagoEmpresa", "Formas de pago de empresa") { Longitud = 255, Ancho = "f", NuevaFila = true, Pendiente = true, Sinonimos = ["tarjeta", "cuenta bancaria", "empresa", "filtro"],
            Ayuda = "Qué formas de pago de la cuenta PayPal son de la empresa (por ejemplo, la cuenta bancaria y la tarjeta de empresa). De momento solo se guarda: " +
                "se usará para filtrar los movimientos de empresa cuando se vean los datos reales." },
        new("CuentaSocios", "Cuenta de socios", TipoCampo.Cuenta) { Longitud = 20, Ancho = "s", NuevaFila = true, GruposCuenta = ["551"],
            CuentaHabitual = ServicioExtractoPayPal.CuentaSociosPorDefecto, Sinonimos = ["socios", "551", "saldo", "compensación"],
            Ayuda = "Subcuenta contra la que se compensa la parte de los pagos de empresa pagada con saldo de PayPal (el saldo es de los socios), " +
                "para que la 572 de PayPal quede a cero. Vacía: la 5510001." },
        new("UltimaDescarga", "Última descarga") { SoloLectura = true, Ancho = "f", NuevaFila = true, Ayuda = "Cuándo y quién descargó por última vez, y su resumen." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("ClienteId", "Client ID")];

    public override string TituloRegistro(RegistroMantenimiento r) => "Conexión con PayPal";

    public string AccionProbar => "probar";

    /// <summary>Estado de la conexión según lo guardado (plataforma/mantenimiento/estado-conexion-integraciones).</summary>
    public EstadoConexion EstadoGuardado(RegistroMantenimiento r)
    {
        var descarga = $"Última descarga: {(r.Texto("UltimaDescarga") ?? "Nunca").TrimEnd('.', ' ')}.";
        if (r.Texto("ClienteId") is not { } cliente)
            return new(NivelConexion.Neutro, "Sin claves", "Copia el Client ID y el Secret de tu app «Live» de PayPal (haz clic en la etiqueta «Client ID» para ver cómo) y guarda.");
        if (r.Texto("EstadoSecreto") != "Sí")
            return new(NivelConexion.Fallida, "El Secret no se puede usar",
                "No hay Secret guardado o no se puede leer en este equipo: escríbelo de nuevo en «Secret» y guarda.");
        var visible = cliente.Length > 8 ? $"{cliente[..4]}…{cliente[^4..]}" : cliente;
        return new(NivelConexion.SinProbar, "Claves guardadas", $"Client ID {visible}. {descarga} Sin probar desde que se abrió el programa: pulsa «Probar la conexión».");
    }

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) =>
        [await LeerAsync(c.Trabajo.IdSociedad) ?? await NuevoAsync(c)];

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?>
        {
            ["ClienteId"] = null, ["Secreto"] = null, ["EstadoSecreto"] = "No", ["DescargarDesde"] = ServicioPayPal.DesdePorDefecto,
            ["FormasPagoEmpresa"] = null, ["CuentaSocios"] = ServicioExtractoPayPal.CuentaSociosPorDefecto, ["UltimaDescarga"] = "Nunca",
        }));

    private Task<RegistroMantenimiento?> LeerAsync(string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            $"SELECT IdSociedad, ClienteId, SecretoProtegido, DescargarDesde, FormasPagoEmpresa, CuentaSocios, UltimaDescarga, OperadorUltimaDescarga, ResumenUltimaDescarga FROM {Tabla} WHERE IdSociedad = ?", f =>
            {
                var secreto = f.Texto("SecretoProtegido");
                return new RegistroMantenimiento((f.Texto("IdSociedad") ?? "").Trim(), new Dictionary<string, object?>
                {
                    ["ClienteId"] = f.Texto("ClienteId"), ["Secreto"] = null,
                    ["EstadoSecreto"] = string.IsNullOrWhiteSpace(secreto) ? "No" : SecretoProtegido.Desproteger(secreto) is null ? "No se puede leer: escríbelo de nuevo" : "Sí",
                    ["DescargarDesde"] = f.FechaNula("DescargarDesde") ?? ServicioPayPal.DesdePorDefecto,
                    ["FormasPagoEmpresa"] = f.Texto("FormasPagoEmpresa"),
                    ["CuentaSocios"] = f.Texto("CuentaSocios")?.Trim() is { Length: > 0 } cs ? cs : ServicioExtractoPayPal.CuentaSociosPorDefecto,
                    ["UltimaDescarga"] = f.FechaNula("UltimaDescarga") is DateTime u
                        ? $"{u.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)} · {f.Texto("OperadorUltimaDescarga")} · {f.Texto("ResumenUltimaDescarga")}" : "Nunca",
                });
            }, idSociedad));

    public override IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento r)
    {
        var errores = ValidacionGenerica.Validar(Campos, r).ToList();
        var cliente = r.Texto("ClienteId");
        var secreto = r.Texto("Secreto");
        if (r.Texto("CuentaSocios") is { } socios && !socios.Trim().All(char.IsAsciiDigit))
            errores.Add(new("CuentaSocios", $"«Cuenta de socios» es un código de subcuenta, solo con cifras: por ejemplo {ServicioExtractoPayPal.CuentaSociosPorDefecto}."));
        if (cliente is not null && secreto is null && r.Texto("EstadoSecreto") != "Sí")
            errores.Add(new("Secreto", "Falta el Secret de PayPal: está junto al Client ID en developer.paypal.com › Apps & Credentials (haz clic en la etiqueta para ver cómo)."));
        if (cliente is null && secreto is not null) errores.Add(new("ClienteId", "Falta el Client ID que va con el Secret: cópialo de la misma app de PayPal."));
        if (cliente is not null && cliente.Any(char.IsWhiteSpace)) errores.Add(new("ClienteId", "El Client ID no lleva espacios: cópialo de nuevo de developer.paypal.com."));
        if (r["DescargarDesde"] is DateTime d && d.Date > DateTime.Today)
            errores.Add(new("DescargarDesde", $"«Descargar desde» no puede ser posterior a hoy: pon, por ejemplo, {ServicioPayPal.DesdePorDefecto:dd/MM/yyyy}."));
        return errores;
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var sociedad = c.Trabajo.IdSociedad;
        var cliente = r.Texto("ClienteId")?.Trim();
        var secreto = (r["Secreto"] as string)?.Trim();
        await bd.EnTransaccionAsync(async s =>
        {
            var existe = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {Tabla} WHERE IdSociedad = ?", sociedad), CultureInfo.InvariantCulture) > 0;
            if (!existe) await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad) VALUES (?)", sociedad);
            await s.EjecutarAsync($"UPDATE {Tabla} SET ClienteId = ?, DescargarDesde = ?, FormasPagoEmpresa = ?, CuentaSocios = ? WHERE IdSociedad = ?",
                cliente, (r["DescargarDesde"] as DateTime?)?.Date ?? ServicioPayPal.DesdePorDefecto, r.Texto("FormasPagoEmpresa"), r.Texto("CuentaSocios")?.Trim(), sociedad);
            // Sin Client ID no se guarda ningún Secret; con uno nuevo, sustituye al anterior; vacío, se conserva.
            if (cliente is null) await s.EjecutarAsync($"UPDATE {Tabla} SET SecretoProtegido = Null WHERE IdSociedad = ?", sociedad);
            else if (!string.IsNullOrEmpty(secreto)) await s.EjecutarAsync($"UPDATE {Tabla} SET SecretoProtegido = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(secreto), sociedad);
            return true;
        });
        return Resultado<RegistroMantenimiento>.Correcto((await LeerAsync(sociedad))!);
    }

    public override async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c)
    {
        if (accion != "probar" || servicio is null) return await base.EjecutarAsync(accion, registro, c);
        var r = await servicio.ProbarAsync(c.Trabajo.IdSociedad);
        return r.EsCorrecto ? Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(r.Valor)) : Resultado<ResultadoAccion>.Fallo(r.Errores);
    }
}
