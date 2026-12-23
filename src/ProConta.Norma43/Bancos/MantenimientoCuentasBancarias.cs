using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Cuaderno43;
using ProConta.Norma43.PayPal;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Bancos;

/// <summary>
/// Cuenta bancaria de la empresa tal como se mantiene en Parámetros y tablas › Cobros y pagos › «Cuentas bancarias» (norma43/bancos
/// 2026-12-05 19:19): sus datos, la 572 del banco y la 555 de pendientes de su configuración vigente (código en el ejercicio de trabajo o,
/// si allí no existe, el último que tuvo, con <c>…EnEjercicio</c> = false) y cuántos extractos tiene importados.
/// </summary>
public sealed record FichaCuentaBancaria(
    int IdCuentaBancaria, string? Nombre, string? Iban, string Entidad, string Oficina, string Cuenta, string Divisa, bool Activa,
    int? IdIdentidad572, string? Codigo572, string? Nombre572, bool Cuenta572EnEjercicio,
    int? IdIdentidad555, string? Codigo555, string? Nombre555, bool Cuenta555EnEjercicio,
    int Extractos)
{
    /// <summary>555 de divisiones (norma43/dividir-linea): la contrapartida de los movimientos divididos a mano con «Dividir línea…».</summary>
    public int? IdIdentidadDivisiones { get; init; }
    public string? CodigoDivisiones { get; init; }
    public string? NombreDivisiones { get; init; }
    public bool CuentaDivisionesEnEjercicio { get; init; }
    /// <summary>Cuenta virtual (norma43/bancos 2026-12-23 19:12): no es una cuenta real del banco; no avisa de extractos que faltan ni enseña huecos.</summary>
    public bool EsVirtual { get; init; }
}

/// <summary>Datos que se guardan de una cuenta bancaria; <see cref="IdCuentaBancaria"/> null da de alta una nueva.</summary>
/// <param name="Cuenta572">Código de la 572 en el ejercicio de trabajo; vacío, la cuenta se queda sin 572.</param>
/// <param name="Cuenta555">Código de la 555 de pendientes en el ejercicio de trabajo; vacío, sin 555.</param>
/// <param name="Conservar572">Identidad que se conserva si <paramref name="Cuenta572"/> no se ha tocado y no existe en el ejercicio.</param>
/// <param name="Conservar555">Lo mismo para la 555.</param>
public sealed record DatosCuentaBancaria(
    int? IdCuentaBancaria, string? Nombre, string? Iban, string? Entidad, string? Oficina, string? Cuenta, string? Divisa, bool Activa,
    string? Cuenta572, string? Cuenta555, int? Conservar572 = null, int? Conservar555 = null)
{
    /// <summary>
    /// Si se guarda la 555 de divisiones (norma43/dividir-linea) con <see cref="Cuenta555Divisiones"/> y <see cref="Conservar555Divisiones"/>; si no,
    /// la que tenga la cuenta no se toca.
    /// </summary>
    public bool GuardarDivisiones { get; init; }
    /// <summary>Código de la 555 de divisiones en el ejercicio de trabajo; vacío, sin 555 de divisiones (se crea sola al dividir una línea).</summary>
    public string? Cuenta555Divisiones { get; init; }
    public int? Conservar555Divisiones { get; init; }
    /// <summary>Si se guarda la marca <see cref="EsVirtual"/>; si no, la que tenga la cuenta no se toca (en un alta, la cuenta es virtual si es ficticia).</summary>
    public bool GuardarVirtual { get; init; }
    public bool EsVirtual { get; init; }
}

/// <summary>
/// Alta, cambio y baja de las cuentas bancarias de la empresa y de su configuración contable vigente (CuentasBancarias y
/// ConfiguracionesContablesCuentaBancaria, dueño norma43). Guardar la 572 o la 555 cambia la fila vigente (FechaHasta vacía): los
/// asientos ya grabados no cambian y el saldo contable de Bancos pasa a leer la nueva 572.
/// </summary>
public sealed class MantenimientoCuentasBancarias(IBaseDatos bd)
{
    /// <summary>Se lanza después de guardar o borrar una cuenta, para que Bancos se refresque si está abierta.</summary>
    public event Action? Cambiado;

    public Task<IReadOnlyList<FichaCuentaBancaria>> ListarAsync(ContextoSociedadEjercicio trabajo) =>
        bd.EjecutarAsync<IReadOnlyList<FichaCuentaBancaria>>(async s =>
        {
            var cuentas = await s.ConsultarAsync(
                "SELECT IdCuentaBancaria, EntidadOriginal, Oficina, Cuenta, Divisa, Nombre, Iban, Activa, EsVirtual FROM CuentasBancarias WHERE IdSociedad = ?",
                f => (Id: f.Entero("IdCuentaBancaria"), Entidad: f.Texto("EntidadOriginal") ?? "", Oficina: f.Texto("Oficina") ?? "", Cuenta: f.Texto("Cuenta") ?? "",
                    Divisa: f.Texto("Divisa") ?? "EUR", Nombre: f.Texto("Nombre"), Iban: f.Texto("Iban"), Activa: f.Logico("Activa"), Virtual: f.Logico("EsVirtual")), trabajo.IdSociedad);
            // Sin parámetros en un ON (fallo de Access): configuraciones, extractos y códigos se cruzan en memoria.
            var config = (await s.ConsultarAsync(
                "SELECT cfg.IdCuentaBancaria, cfg.IdIdentidadContableBanco, cfg.IdIdentidadCuentaPuente, cfg.IdIdentidadSplit FROM ConfiguracionesContablesCuentaBancaria AS cfg " +
                "INNER JOIN CuentasBancarias AS cb ON cfg.IdCuentaBancaria = cb.IdCuentaBancaria WHERE cb.IdSociedad = ? AND cfg.FechaHasta IS NULL",
                f => (Id: f.Entero("IdCuentaBancaria"), Banco: f.EnteroNulo("IdIdentidadContableBanco"), Puente: f.EnteroNulo("IdIdentidadCuentaPuente"),
                    Split: f.EnteroNulo("IdIdentidadSplit")), trabajo.IdSociedad))
                .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First());
            var extractos = (await s.ConsultarAsync(
                "SELECT e.IdCuentaBancaria, COUNT(*) AS N FROM ExtractosBancarios AS e INNER JOIN CuentasBancarias AS cb ON e.IdCuentaBancaria = cb.IdCuentaBancaria " +
                "WHERE cb.IdSociedad = ? GROUP BY e.IdCuentaBancaria",
                f => (Id: f.EnteroNulo("IdCuentaBancaria") ?? 0, N: f.Entero("N")), trabajo.IdSociedad)).ToDictionary(x => x.Id, x => x.N);
            var r = new List<FichaCuentaBancaria>(cuentas.Count);
            foreach (var c in cuentas)
            {
                var cfg = config.GetValueOrDefault(c.Id);
                var banco = await CodigoAsync(s, trabajo, cfg.Banco);
                var puente = await CodigoAsync(s, trabajo, cfg.Puente);
                var division = await CodigoAsync(s, trabajo, cfg.Split);
                r.Add(new FichaCuentaBancaria(c.Id, c.Nombre, c.Iban, c.Entidad, c.Oficina, c.Cuenta, c.Divisa, c.Activa,
                    cfg.Banco, banco.Codigo, banco.Nombre, banco.EnEjercicio, cfg.Puente, puente.Codigo, puente.Nombre, puente.EnEjercicio,
                    extractos.GetValueOrDefault(c.Id))
                {
                    IdIdentidadDivisiones = cfg.Split, CodigoDivisiones = division.Codigo, NombreDivisiones = division.Nombre, CuentaDivisionesEnEjercicio = division.EnEjercicio,
                    EsVirtual = c.Virtual,
                });
            }
            return r.OrderByDescending(x => x.Activa).ThenBy(x => x.Nombre ?? "", StringComparer.CurrentCultureIgnoreCase).ToList();
        });

    public async Task<FichaCuentaBancaria?> FichaAsync(ContextoSociedadEjercicio trabajo, int idCuentaBancaria) =>
        (await ListarAsync(trabajo)).FirstOrDefault(x => x.IdCuentaBancaria == idCuentaBancaria);

    private static async Task<(string? Codigo, string? Nombre, bool EnEjercicio)> CodigoAsync(ISesionDatos s, ContextoSociedadEjercicio trabajo, int? identidad)
    {
        if (identidad is not int id) return (null, null, false);
        var en = await s.ConsultarPrimeroAsync("SELECT Codigo, Nombre FROM CuentasContables WHERE IdSociedadEjercicio = ? AND IdIdentidadContable = ?",
            f => (f.Texto("Codigo"), f.Texto("Nombre")), trabajo.IdSociedadEjercicio, id);
        if (en.Item1 is not null) return (en.Item1, en.Item2, true);
        var ultima = await s.ConsultarPrimeroAsync("SELECT TOP 1 Codigo, Nombre FROM CuentasContables WHERE IdIdentidadContable = ? ORDER BY IdSociedadEjercicio DESC",
            f => (f.Texto("Codigo"), f.Texto("Nombre")), id);
        return (ultima.Item1, ultima.Item2, false);
    }

    /// <summary>
    /// Da de alta o cambia la cuenta y su configuración contable vigente. Con solo el IBAN (español) se sacan la entidad, la oficina y la
    /// cuenta; con solo estas, se calcula el IBAN. Entidad, oficina, cuenta y divisa no cambian si la cuenta ya tiene extractos importados.
    /// </summary>
    public async Task<Resultado<int>> GuardarAsync(DatosCuentaBancaria d, ContextoSociedadEjercicio trabajo)
    {
        var r = await bd.EnTransaccionAsync(async s =>
        {
            var iban = Ibanes.Normalizar(d.Iban);
            var entidad = Limpio(d.Entidad);
            var oficina = Limpio(d.Oficina);
            var cuenta = Limpio(d.Cuenta);
            var divisa = (Limpio(d.Divisa) ?? "EUR").ToUpperInvariant();
            var nombre = string.IsNullOrWhiteSpace(d.Nombre) ? null : d.Nombre.Trim();
            if (iban is not null && !Ibanes.EsValido(iban))
                return Resultado<int>.Fallo(new Error("Bancos.IbanNoValido", $"El IBAN {Ibanes.Agrupar(iban)} no es correcto.", nombre,
                    "Sus dígitos de control no cuadran: suele ser una cifra mal copiada.", "Cópialo otra vez del banco o del extracto, o déjalo vacío y escribe la entidad, la oficina y la cuenta."));
            if (entidad is null && oficina is null && cuenta is null && iban is { Length: 24 } es && es.StartsWith("ES", StringComparison.Ordinal))
            {
                entidad = es[4..8];
                oficina = es[8..12];
                cuenta = es[14..24];
            }
            if (entidad is null || oficina is null || cuenta is null)
                return Resultado<int>.Fallo(new Error("Bancos.SinCcc", "Faltan la entidad, la oficina o el número de cuenta.", nombre,
                    "Son los datos con que el fichero Norma 43 reconoce la cuenta al importarlo.", "Escribe el IBAN español completo (se sacan de él) o rellena los tres campos."));

            FichaActual? actual = null;
            var cambiaCcc = true;
            if (d.IdCuentaBancaria is int idExistente)
            {
                actual = await s.ConsultarPrimeroAsync(
                    "SELECT IdSociedad, EntidadOriginal, Oficina, Cuenta, Divisa FROM CuentasBancarias WHERE IdCuentaBancaria = ?",
                    f => new FichaActual(f.Texto("IdSociedad"), f.Texto("EntidadOriginal") ?? "", f.Texto("Oficina") ?? "", f.Texto("Cuenta") ?? "", f.Texto("Divisa") ?? "EUR"), idExistente);
                if (actual?.IdSociedad is null || !string.Equals(actual.IdSociedad, trabajo.IdSociedad, StringComparison.OrdinalIgnoreCase))
                    return Resultado<int>.Fallo(new Error("Bancos.NoExiste", "La cuenta bancaria ya no existe en esta empresa.", nombre,
                        "Puede que otra persona la haya borrado mientras la editabas.", "Pulsa Actualizar para volver a leer la lista."));
                cambiaCcc = actual.Entidad.Trim() != entidad || actual.Oficina.Trim() != oficina || actual.Cuenta.Trim() != cuenta || actual.Divisa.Trim() != divisa;
                if (cambiaCcc && Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ExtractosBancarios WHERE IdCuentaBancaria = ?", idExistente), CultureInfo.InvariantCulture) > 0)
                    return Resultado<int>.Fallo(new Error("Bancos.CccConExtractos", "No se puede cambiar la entidad, la oficina, la cuenta ni la divisa de una cuenta con extractos importados.", nombre,
                        "Con otros datos, el fichero Norma 43 ya no reconocería la cuenta de sus extractos.",
                        "Deja esos datos como estaban. Si la cuenta está mal, da de alta otra con los datos buenos y desmarca «Activa» en esta."));
            }
            // El formato solo se comprueba en las altas y al cambiarlo: las cuentas que vienen del ERP o las ficticias de las remesas se guardan tal cual.
            if (cambiaCcc)
            {
                if (entidad.Length != 4 || oficina.Length != 4 || !(entidad + oficina).All(char.IsAsciiDigit))
                    return Resultado<int>.Fallo(new Error("Bancos.EntidadOficina", $"La entidad «{entidad}» y la oficina «{oficina}» tienen que ser de cuatro cifras.", nombre,
                        "Así vienen en el fichero Norma 43.", "Copia las cuatro cifras de la entidad y las cuatro de la oficina del IBAN (posiciones 5 a 12)."));
                if (cuenta.Length != 10)
                    return Resultado<int>.Fallo(new Error("Bancos.Cuenta", $"El número de cuenta «{cuenta}» tiene que tener diez caracteres.", nombre,
                        "Así viene en el fichero Norma 43.", "Copia las diez últimas cifras del IBAN."));
            }
            // Las ficticias de remesas, devoluciones y divisiones no son cuentas reales: no se les calcula IBAN.
            if (!Remesas.ServicioRemesasN43.EsCuentaFicticia(cuenta))
                iban ??= LectorCuaderno43.Iban(entidad, oficina, cuenta);
            nombre ??= $"{entidad} {oficina} {cuenta}";
            if (nombre.Length > 100) nombre = nombre[..100];
            var repetida = await s.ConsultarPrimeroAsync(
                "SELECT IdCuentaBancaria, Nombre FROM CuentasBancarias WHERE EntidadOriginal = ? AND Oficina = ? AND Cuenta = ? AND Divisa = ? AND IdCuentaBancaria <> ?",
                f => (Id: (int?)f.Entero("IdCuentaBancaria"), Nombre: f.Texto("Nombre")), entidad, oficina, cuenta, divisa, d.IdCuentaBancaria ?? 0);
            if (cambiaCcc && repetida.Id is not null)
                return Resultado<int>.Fallo(new Error("Bancos.Repetida", $"Ya existe la cuenta {entidad} {oficina} {cuenta} ({repetida.Nombre}).", nombre,
                    "Cada cuenta del banco se da de alta una sola vez: con dos, el Norma 43 no sabría a cuál llevar los movimientos.", "Edita la que ya existe en vez de crear otra."));

            // Configuración vigente: una cuenta contable que no cambia no se vuelve a comprobar (las del ERP se guardan tal como vinieron).
            var actualCfg = d.IdCuentaBancaria is int idActual
                ? await s.ConsultarPrimeroAsync("SELECT IdIdentidadContableBanco, IdIdentidadCuentaPuente, IdIdentidadSplit FROM ConfiguracionesContablesCuentaBancaria WHERE IdCuentaBancaria = ? AND FechaHasta IS NULL",
                    f => (Banco: f.EnteroNulo("IdIdentidadContableBanco"), Puente: f.EnteroNulo("IdIdentidadCuentaPuente"), Split: f.EnteroNulo("IdIdentidadSplit")), idActual)
                : default;
            var bancoActual = actualCfg.Banco;
            var banco = await IdentidadAsync(s, trabajo, d.Cuenta572, d.Conservar572, bancoActual, ["57", "55"], "la cuenta contable del banco", "5720001", nombre);
            if (!banco.EsCorrecto) return Resultado<int>.Fallo(banco.Errores);
            var puente = await IdentidadAsync(s, trabajo, d.Cuenta555, d.Conservar555, actualCfg.Puente, ["55"], "la 555 de pendientes", "5550001", nombre);
            if (!puente.EsCorrecto) return Resultado<int>.Fallo(puente.Errores);
            var split = d.GuardarDivisiones
                ? await IdentidadAsync(s, trabajo, d.Cuenta555Divisiones, d.Conservar555Divisiones, actualCfg.Split, ["55"], "la 555 de divisiones", "5550045", nombre)
                : Resultado<int?>.Correcto(actualCfg.Split);
            if (!split.EsCorrecto) return Resultado<int>.Fallo(split.Errores);
            // Solo al poner una 572 nueva: las cuentas que ya la compartían (por ejemplo, las del ERP) se pueden seguir guardando.
            if (banco.Valor is int idBanco && d.Activa && banco.Valor != bancoActual)
            {
                var otra = await s.ConsultarPrimeroAsync(
                    "SELECT cb.Nombre FROM ConfiguracionesContablesCuentaBancaria AS cfg INNER JOIN CuentasBancarias AS cb ON cfg.IdCuentaBancaria = cb.IdCuentaBancaria " +
                    "WHERE cb.IdSociedad = ? AND cb.Activa = True AND cfg.FechaHasta IS NULL AND cfg.IdIdentidadContableBanco = ? AND cb.IdCuentaBancaria <> ?",
                    f => (Hay: true, Nombre: f.Texto("Nombre")), trabajo.IdSociedad, idBanco, d.IdCuentaBancaria ?? 0);
                if (otra.Hay)
                    return Resultado<int>.Fallo(new Error("Bancos.572Repetida", $"La {d.Cuenta572?.Trim()} ya es la cuenta contable de la cuenta bancaria «{otra.Nombre}».", nombre,
                        "Cada banco necesita su propia 572: si no, el saldo contable de los dos se mezcla y la conciliación no cuadra.",
                        "Elige otra 572 (o da de alta una nueva en el plan de cuentas), o quítasela antes a la otra cuenta."));
            }

            int id;
            if (d.IdCuentaBancaria is int idCuenta)
            {
                id = idCuenta;
                await s.EjecutarAsync("UPDATE CuentasBancarias SET EntidadOriginal = ?, Oficina = ?, Cuenta = ?, Divisa = ?, Nombre = ?, Iban = ?, Activa = ? WHERE IdCuentaBancaria = ?",
                    entidad, oficina, cuenta, divisa, nombre, iban, d.Activa, id);
                if (d.GuardarVirtual)
                    await s.EjecutarAsync("UPDATE CuentasBancarias SET EsVirtual = ? WHERE IdCuentaBancaria = ?", d.EsVirtual, id);
            }
            else
            {
                await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, IdEntidadFinanciera, EntidadOriginal, Oficina, Cuenta, Iban, Divisa, Nombre, Activa, EsVirtual) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    trabajo.IdSociedad, null, entidad, oficina, cuenta, iban, divisa, nombre, d.Activa, d.GuardarVirtual ? d.EsVirtual : Remesas.ServicioRemesasN43.EsVirtualPorDefecto(entidad, cuenta));
                id = await s.UltimoIdAsync();
            }
            var filas = await s.EjecutarAsync(
                "UPDATE ConfiguracionesContablesCuentaBancaria SET IdIdentidadContableBanco = ?, IdIdentidadCuentaPuente = ?, IdIdentidadSplit = ? WHERE IdCuentaBancaria = ? AND FechaHasta IS NULL",
                banco.Valor, puente.Valor, split.Valor, id);
            if (filas == 0 && (banco.Valor is not null || puente.Valor is not null || split.Valor is not null))
                await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, IdIdentidadCuentaPuente, IdIdentidadSplit, IdIdentidadGastosDivisa, FechaDesde) " +
                    "VALUES (?, ?, ?, ?, ?, ?)", id, banco.Valor, puente.Valor, split.Valor, null, new DateTime(2000, 1, 1));
            return Resultado<int>.Correcto(id);
        });
        if (r.EsCorrecto) Cambiado?.Invoke();
        return r;
    }

    private sealed record FichaActual(string? IdSociedad, string Entidad, string Oficina, string Cuenta, string Divisa);

    /// <summary>Identidad de la subcuenta <paramref name="codigo"/> del ejercicio de trabajo, que tiene que empezar por <paramref name="prefijo"/>.</summary>
    private static async Task<Resultado<int?>> IdentidadAsync(ISesionDatos s, ContextoSociedadEjercicio trabajo, string? codigo, int? conservar, int? actual, string[] prefijos,
        string que, string ejemplo, string registro)
    {
        if (conservar is int c) return Resultado<int?>.Correcto(c);
        var texto = (codigo ?? "").Trim();
        if (texto.Length == 0) return Resultado<int?>.Correcto(null);
        var grupos = string.Join(" o ", prefijos);
        var cuenta = await s.ConsultarPrimeroAsync("SELECT IdIdentidadContable, EsImputable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?",
            f => (Id: (int?)f.Entero("IdIdentidadContable"), Imputable: f.Logico("EsImputable")), trabajo.IdSociedadEjercicio, texto);
        if (cuenta.Id is not int identidad)
            return Resultado<int?>.Fallo(new Error("Bancos.CuentaNoExiste", $"No existe la cuenta {texto} en el ejercicio {trabajo.Ejercicio}.", registro,
                $"{char.ToUpperInvariant(que[0])}{que[1..]} tiene que existir en el ejercicio de trabajo.", "Revisa el código o da de alta la subcuenta en el plan de cuentas."));
        if (!cuenta.Imputable)
            return Resultado<int?>.Fallo(new Error("Bancos.CuentaNoImputable", $"La cuenta {texto} no admite apuntes.", registro,
                "Es una cuenta de agrupación.", $"Elige una subcuenta, por ejemplo {ejemplo}."));
        if (identidad != actual && !prefijos.Any(p => texto.StartsWith(p, StringComparison.Ordinal)))
            return Resultado<int?>.Fallo(new Error("Bancos.GrupoCuenta", $"La {texto} no vale como {que}: tiene que empezar por {grupos}.", registro,
                $"Como {que} solo valen subcuentas del grupo {grupos}.", $"Elige una con la lupa del campo, por ejemplo {ejemplo}."));
        return Resultado<int?>.Correcto(identidad);
    }

    /// <summary>
    /// Borra la cuenta y su configuración contable. Solo si no tiene extractos importados, no la usa ninguna forma de pago y no es la cuenta
    /// de la conexión con PayPal; si no, explica por qué y propone desmarcar «Activa».
    /// </summary>
    public async Task<Resultado> BorrarAsync(int idCuentaBancaria, ContextoSociedadEjercicio trabajo)
    {
        var r = await bd.EnTransaccionAsync(async s =>
        {
            var nombre = await s.ConsultarPrimeroAsync("SELECT IdSociedad, Nombre FROM CuentasBancarias WHERE IdCuentaBancaria = ?",
                f => (Sociedad: f.Texto("IdSociedad"), Nombre: f.Texto("Nombre")), idCuentaBancaria);
            if (nombre.Sociedad is null || !string.Equals(nombre.Sociedad, trabajo.IdSociedad, StringComparison.OrdinalIgnoreCase))
                return Resultado.Fallo(new Error("Bancos.NoExiste", "La cuenta bancaria ya no existe en esta empresa.", null,
                    "Puede que ya se haya borrado.", "Pulsa Actualizar para volver a leer la lista."));
            var usos = new List<string>();
            var extractos = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ExtractosBancarios WHERE IdCuentaBancaria = ?", idCuentaBancaria), CultureInfo.InvariantCulture);
            if (extractos > 0) usos.Add(extractos == 1 ? "tiene un extracto Norma 43 importado" : $"tiene {extractos} extractos Norma 43 importados");
            var formas = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM FormasPagoSociedad WHERE IdCuentaBancaria = ?", idCuentaBancaria), CultureInfo.InvariantCulture);
            if (formas > 0) usos.Add(formas == 1 ? "es la cuenta de cobro de una forma de pago" : $"es la cuenta de cobro de {formas} formas de pago");
            var paypal = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {ServicioPayPal.TablaConexiones} WHERE IdCuentaBancaria = ?", idCuentaBancaria), CultureInfo.InvariantCulture);
            if (paypal > 0) usos.Add("es la cuenta de la conexión con PayPal");
            if (usos.Count > 0)
                return Resultado.Fallo(new Error("Bancos.EnUso", $"No se puede borrar la cuenta «{nombre.Nombre}»: {string.Join(", ", usos)}.", nombre.Nombre,
                    "Borrarla dejaría sin cuenta lo que la usa.", "Desmarca «Activa» y guarda: deja de ofrecerse al importar y en las formas de pago, y su historia se conserva."));
            await s.EjecutarAsync("DELETE FROM ConfiguracionesContablesCuentaBancaria WHERE IdCuentaBancaria = ?", idCuentaBancaria);
            await s.EjecutarAsync("DELETE FROM CuentasBancarias WHERE IdCuentaBancaria = ?", idCuentaBancaria);
            return Resultado.Correcto();
        });
        if (r.EsCorrecto) Cambiado?.Invoke();
        return r;
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim().Replace(" ", "", StringComparison.Ordinal);
}
