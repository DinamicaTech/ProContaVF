using System.Globalization;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Remesas;

/// <summary>Una parte de un movimiento dividido a mano: su importe (positivo, en el sentido del movimiento) y sus notas.</summary>
public sealed record ParteDivisionN43(decimal Importe, string? Notas);

/// <summary>
/// «Dividir línea…» de Líneas N43 (norma43/dividir-linea): un movimiento del banco que paga o cobra varias cosas a la vez (por ejemplo, un cargo de
/// Amazon con facturas de varios proveedores) se divide a mano en dos o más partes, cada una con su importe y sus notas, como hacía el «SPLITEAR» del
/// ERP. Se desglosa con el mismo mecanismo que una remesa: lote con formato DIVISION y extracto ficticio en la cuenta bancaria de divisiones de su
/// banco (cuenta «D» y las nueve últimas cifras de la suya), cuya cuenta contable es la 555 de divisiones del banco (ConfiguracionesContablesCuentaBancaria.IdIdentidadSplit; si
/// no la tiene, se crea la siguiente 555 libre). La línea del banco va a esa 555 y cada parte, sin cuenta, se trata después como cualquier línea
/// (asignar cuenta, «Buscar por importe», contabilizar): contabilizado todo, la 555 queda a cero. «Deshacer división» lo deja como estaba.
/// </summary>
public sealed partial class ServicioRemesasN43
{
    /// <summary>Primer carácter del número de cuenta (CCC) de las cuentas bancarias ficticias de divisiones (ver <see cref="CuentaDivisionesDe"/>).</summary>
    public const string PrefijoDivisiones = "D";
    /// <summary>Formato del lote del extracto ficticio de una división.</summary>
    public const string FormatoDivision = "DIVISION";
    /// <summary>Origen de la cuenta (la 555 de divisiones) que la división pone a la línea del banco.</summary>
    public const string OrigenDivision = "DIVISION";
    /// <summary>Partes como máximo en una división.</summary>
    public const int MaximoPartes = 50;

    /// <summary>
    /// Por qué no se puede dividir la línea (null si se puede): una línea del banco, sin desglosar, sin asiento con su cuenta (aparcada en la 555 de
    /// pendientes vale: su asiento provisional se sustituye), sin facturas enlazadas, que no sea de PayPal y de un ejercicio abierto.
    /// </summary>
    public static Error? BloqueoDivision(LineaN43 l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return l.EsRecibo ? new Error("Division.EsParte", "Este movimiento ya es una parte de un desglose (una remesa, una devolución, un pago de dividendos o una división).", l.Rotulo,
                "Solo se divide el movimiento tal como viene del banco.", "Si hay que cambiar las partes, usa «Deshacer división» en el movimiento del banco y vuelve a dividirlo.")
            : l.Explotada ? new Error("Division.YaDesglosada", "Este movimiento ya está desglosado.", l.Rotulo, "Sus partes están en un extracto ficticio aparte.",
                "Si hay que repetirlo, usa antes «Deshacer división» (o «Deshacer explosión» si es una remesa).")
            : l.Destinos.Any(d => d.Origen == OrigenDevolucion) ? new Error("Division.Devolucion", "Este movimiento está conciliado con un recibo devuelto.", l.Rotulo, null,
                "Si hay que dividirlo, usa antes «Deshacer explosión».")
            : !l.PendienteDeAplicar ? new Error("Division.Contabilizada", "El movimiento ya está contabilizado con su cuenta.", l.Rotulo,
                "Al dividirlo, el movimiento del banco va a la 555 de divisiones y su asiento cambia.", "Deshaz antes su asiento («Deshacer el asiento…») y vuelve a intentarlo.")
            : l.Facturas is not null ? new Error("Division.ConFacturas", $"El movimiento está enlazado con la factura {l.Facturas}.", l.Rotulo,
                "Al dividirlo, cada factura tiene que ir con la parte que la paga.", "Quita antes el enlace con «Buscar por importe», divide el movimiento y enlaza cada factura con su parte.")
            : l.EsTraspasoPayPal || l.CompanerasPayPal.Count > 0 ? new Error("Division.PayPal", "El movimiento va emparejado con el extracto de PayPal.", l.Rotulo,
                "Se contabiliza junto con su pareja de PayPal.", "Divide el pago en el extracto de PayPal, no aquí.")
            : l.EjercicioCerrado ? new Error("Division.EjercicioCerrado", $"El ejercicio {l.Ejercicio} está cerrado.", l.Rotulo, "Sus líneas solo se consultan.",
                "Si hay que cambiarlo, reabre el ejercicio en Procesos contables › Fin de ejercicio › Cierre del ejercicio.")
            : null;
    }

    /// <summary>Por qué no valen las partes (null si valen): de dos a <see cref="MaximoPartes"/>, positivas, con dos decimales, notas cortas y que sumen el movimiento.</summary>
    public static Error? ErrorPartes(LineaN43 l, IReadOnlyList<ParteDivisionN43> partes)
    {
        ArgumentNullException.ThrowIfNull(l);
        ArgumentNullException.ThrowIfNull(partes);
        if (partes.Count < 2)
            return new Error("Division.PocasPartes", "Un movimiento se divide en dos partes o más.", l.Rotulo, null, "Añade otra parte con «Añadir parte».");
        if (partes.Count > MaximoPartes)
            return new Error("Division.DemasiadasPartes", $"Hay {partes.Count} partes y caben {MaximoPartes}.", l.Rotulo, null, "Junta algunas partes.");
        var mal = partes.Select((p, i) => (p, i)).FirstOrDefault(x => x.p.Importe <= 0m || decimal.Round(x.p.Importe, 2) != x.p.Importe);
        if (mal.p is not null)
            return new Error("Division.ImporteNoValido", $"El importe de la parte {mal.i + 1} es cero, negativo o tiene más de dos decimales.", l.Rotulo,
                "Cada parte lleva una parte del movimiento, en euros y céntimos.", "Corrige ese importe o quita la parte.");
        var larga = partes.Select((p, i) => (p, i)).FirstOrDefault(x => (x.p.Notas?.Trim().Length ?? 0) > ServicioLineasN43.MaximoNotas);
        if (larga.p is not null)
            return new Error("Division.NotasLargas", $"Las notas de la parte {larga.i + 1} tienen {larga.p.Notas!.Trim().Length} caracteres y caben {ServicioLineasN43.MaximoNotas}.", l.Rotulo,
                "El campo de notas del movimiento es corto, para apuntes breves.", $"Acórtalas hasta {ServicioLineasN43.MaximoNotas} caracteres.");
        if (partes.Sum(p => p.Importe) != l.Importe)
            return new Error("Division.NoCuadra", "Las partes no suman el movimiento del banco. " + ReglasRemesasN43.TextoCuadre(l.Importe, partes.Select(p => p.Importe).ToList()), l.Rotulo,
                "La división solo se graba si las partes suman exactamente el movimiento.", "Cambia los importes hasta que la diferencia sea cero.");
        return null;
    }

    /// <summary>
    /// Divide la línea en las partes indicadas, todo o nada. Si su banco no tiene 555 de divisiones, antes se crea la siguiente 555 libre del ejercicio
    /// de la línea y se le asigna (queda creada aunque la división falle después).
    /// </summary>
    public async Task<ResultadoRemesaN43> DividirAsync(string idSociedad, int idLinea, IReadOnlyList<ParteDivisionN43> partes, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(partes);
        ArgumentNullException.ThrowIfNull(actor);
        if (await LineaAsync(idSociedad, idLinea) is not { } l) return ResultadoRemesaN43.Fallo(NoExiste(idLinea));
        if (BloqueoDivision(l) is { } bloqueo) return ResultadoRemesaN43.Fallo(bloqueo);
        if (ErrorPartes(l, partes) is { } e) return ResultadoRemesaN43.Fallo(e);
        var cuenta = await CuentaDivisionesBancoAsync(idSociedad, l);
        if (cuenta.Error is { } ec) return ResultadoRemesaN43.Fallo(ec);
        return await _bd.EnTransaccionAsync(async s =>
        {
            var ficticia = await CuentaFicticiaDivisionesAsync(s, idSociedad, l, cuenta.Identidad);
            var n = partes.Count;
            var concepto = l.Concepto ?? l.ConceptoComun ?? "";
            var (idExtracto, ids) = await EscribirExtractoAsync(s, idSociedad, l, ficticia.Id, cargo: l.EsCargo, FormatoDivision,
                $"División del {l.FechaOperacion:dd/MM/yyyy} · {l.Importe.ToString("N2", Es)} € · {n} partes (línea {l.Id})", $"(División de la línea {l.Id})", OrigenDivision,
                partes.Select((p, i) => new LineaDesglose(l.Documento, concepto, $"(Parte {i + 1} de {n} de la línea {l.Id})", p.Importe, null,
                    string.IsNullOrWhiteSpace(p.Notas) ? null : p.Notas.Trim())).ToList());
            await DescartarImputacionesAsync(s, l.Id);
            await ImputarAsync(s, l.Id, cuenta.Identidad, l.Sentido, l.Importe, OrigenDivision, l.Concepto);
            return new ResultadoRemesaN43(idExtracto, ids,
                $"{l.Rotulo} dividido en {n} partes en «{ficticia.Nombre}»; el movimiento del banco va a la {cuenta.Codigo}" +
                (cuenta.Creada ? $", que se ha creado como 555 de divisiones de su banco" : "") + ". Ponle a cada parte su cuenta o enlázala con su factura.", null)
                { Recontabilizar = l.AparcadaSustituible ? [l.Id] : [] };
        });
    }

    /// <summary>
    /// La 555 de divisiones del banco de la línea en su ejercicio: la de su configuración vigente (dándola de alta en el ejercicio si aún no está) o, si
    /// no tiene, la siguiente 555 libre, que se crea y se le asigna.
    /// </summary>
    private async Task<(int Identidad, string Codigo, bool Creada, Error? Error)> CuentaDivisionesBancoAsync(string idSociedad, LineaN43 l)
    {
        var datos = await _bd.EjecutarAsync(async s =>
        {
            var idEjercicio = (await s.ConsultarAsync("SELECT IdSociedadEjercicio, Ejercicio FROM SociedadesEjercicios WHERE IdSociedad = ?",
                    f => (Id: f.Entero("IdSociedadEjercicio"), Anio: ConsultaLineasN43.Anio(f.Texto("Ejercicio"))), idSociedad))
                .FirstOrDefault(x => x.Anio == l.Ejercicio).Id;
            var cfg = await s.ConsultarPrimeroAsync(
                "SELECT IdConfiguracionCuentaBancaria, IdIdentidadSplit FROM ConfiguracionesContablesCuentaBancaria WHERE IdCuentaBancaria = ? AND FechaHasta IS NULL",
                f => (Id: (int?)f.Entero("IdConfiguracionCuentaBancaria"), Split: f.EnteroNulo("IdIdentidadSplit")), l.IdCuentaBancaria ?? 0);
            return (IdEjercicio: idEjercicio, Config: cfg.Id, Split: cfg.Split);
        });
        if (datos.IdEjercicio == 0)
            return (0, "", false, new Error("Division.SinEjercicio", $"La empresa no tiene el ejercicio {l.Ejercicio}.", l.Rotulo, "La 555 de divisiones tiene que existir en el ejercicio del movimiento.",
                $"Crea el ejercicio {l.Ejercicio} y vuelve a intentarlo."));
        if (datos.Config is not int idConfig)
            return (0, "", false, new Error("Division.BancoSinCuenta", $"La cuenta bancaria {l.NombreBanco} no tiene cuenta contable.", l.Rotulo,
                "Su 555 de divisiones se guarda en su configuración contable, junto a su 572.", "Ponle su 572 en Parámetros y tablas › Cobros y pagos › Cuentas bancarias y vuelve a intentarlo."));
        var ctx = new ContextoSociedadEjercicio(idSociedad, datos.IdEjercicio, l.Ejercicio);
        var catalogo = new CatalogoCuentasAccess(_bd);
        if (datos.Split is int split)
        {
            if (await catalogo.CuentaDeIdentidadAsync(ctx, split) is { } existente) return (split, existente.Codigo, false, null);
            var traida = await catalogo.AltaEnEjercicioAsync(ctx, split);
            return traida.EsCorrecto
                ? (split, traida.Valor.Codigo, false, null)
                : (0, "", false, new Error("Division.555NoEstaEnEjercicio", $"La 555 de divisiones de {l.NombreBanco} no existe en el ejercicio {l.Ejercicio} y no se ha podido crear.", l.Rotulo,
                    traida.Error?.Mensaje, $"Créala en el plan de cuentas del ejercicio {l.Ejercicio} y vuelve a intentarlo."));
        }
        var codigo = await catalogo.SiguienteSubcuentaAsync(ctx, "555");
        if (codigo is null)
            return (0, "", false, new Error("Division.Sin555Libre", "No queda ninguna subcuenta 555 libre para la 555 de divisiones.", l.Rotulo, null,
                "Elige una 555 en «555 de divisiones» de la ficha de la cuenta bancaria (Parámetros y tablas › Cobros y pagos › Cuentas bancarias) y vuelve a intentarlo."));
        var nombre = $"{l.NombreBanco} divisiones";
        if (nombre.Length > ReglasCuenta.LongitudMaximaNombre) nombre = nombre[..ReglasCuenta.LongitudMaximaNombre];
        var alta = await catalogo.AltaSubcuentaAsync(ctx, codigo, nombre);
        if (!alta.EsCorrecto)
            return (0, "", false, new Error("Division.555NoCreada", $"No se ha podido crear la {codigo} como 555 de divisiones.", l.Rotulo, alta.Error?.Mensaje,
                "Elige una 555 en «555 de divisiones» de la ficha de la cuenta bancaria (Parámetros y tablas › Cobros y pagos › Cuentas bancarias) y vuelve a intentarlo."));
        var identidad = alta.Valor.IdIdentidadContable;
        await _bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ConfiguracionesContablesCuentaBancaria SET IdIdentidadSplit = ? WHERE IdConfiguracionCuentaBancaria = ?", identidad, idConfig));
        return (identidad, codigo, true, null);
    }

    /// <summary>
    /// Número de cuenta (CCC) de la cuenta bancaria ficticia de divisiones de un banco: «D» y las nueve últimas cifras de la suya, para que no choque con
    /// otra cuenta de la misma entidad y oficina ni con un movimiento real (un fichero Norma 43 solo trae cifras).
    /// </summary>
    public static string CuentaDivisionesDe(string cuentaBanco)
    {
        var c = (cuentaBanco ?? "").Trim();
        return PrefijoDivisiones + (c.Length >= 9 ? c[^9..] : c.PadLeft(9, '0'));
    }

    /// <summary>Si la cuenta bancaria es una ficticia (de remesas, de recibos devueltos o de divisiones), que no es una cuenta real del banco.</summary>
    public static bool EsCuentaFicticia(string? cuenta)
    {
        var c = (cuenta ?? "").Trim();
        return c is CuentaRemesas or CuentaDevueltos || c.StartsWith(PrefijoDivisiones, StringComparison.Ordinal);
    }

    /// <summary>
    /// Si una cuenta bancaria nace virtual (norma43/bancos 2026-12-23 19:30): las ficticias de remesas, devueltos y divisiones, pero no la de
    /// PayPal, que también lleva la cuenta 0000000000 y es una cuenta real con su extracto.
    /// </summary>
    public static bool EsVirtualPorDefecto(string? entidad, string? cuenta) =>
        EsCuentaFicticia(cuenta) && !string.Equals((entidad ?? "").Trim(), PayPal.ServicioExtractoPayPal.Entidad, StringComparison.Ordinal);

    /// <summary>
    /// Cuenta bancaria ficticia de divisiones del banco de la línea (misma entidad, oficina y divisa; cuenta <see cref="CuentaDivisionesDe"/>), con la 555
    /// de divisiones como cuenta contable vigente. Si no existe, se crea; si su cuenta contable es otra (se cambió la 555 en la ficha del banco), se pone la
    /// de ahora.
    /// </summary>
    private static async Task<(int Id, string Nombre)> CuentaFicticiaDivisionesAsync(ISesionDatos s, string idSociedad, LineaN43 l, int identidad)
    {
        var banco = await s.ConsultarPrimeroAsync("SELECT EntidadOriginal, Oficina, Cuenta, Divisa, Nombre FROM CuentasBancarias WHERE IdCuentaBancaria = ?",
            f => (Entidad: (f.Texto("EntidadOriginal") ?? "").Trim(), Oficina: (f.Texto("Oficina") ?? "").Trim(), Cuenta: (f.Texto("Cuenta") ?? "").Trim(),
                Divisa: (f.Texto("Divisa") ?? "EUR").Trim(), Nombre: ConsultaLineasN43.Limpio(f.Texto("Nombre"))), l.IdCuentaBancaria ?? 0);
        var entidad = banco.Entidad.Length > 0 ? banco.Entidad : l.Entidad;
        var divisa = banco.Divisa.Length > 0 ? banco.Divisa : "EUR";
        var cuenta = CuentaDivisionesDe(banco.Cuenta);
        var existente = await s.ConsultarPrimeroAsync(
            "SELECT IdCuentaBancaria, Nombre FROM CuentasBancarias WHERE IdSociedad = ? AND EntidadOriginal = ? AND Oficina = ? AND Cuenta = ? AND Divisa = ?",
            f => (Id: f.Entero("IdCuentaBancaria"), Nombre: ConsultaLineasN43.Limpio(f.Texto("Nombre"))), idSociedad, entidad, banco.Oficina, cuenta, divisa);
        if (existente.Id != 0)
        {
            var filas = await s.EjecutarAsync("UPDATE ConfiguracionesContablesCuentaBancaria SET IdIdentidadContableBanco = ? WHERE IdCuentaBancaria = ? AND FechaHasta IS NULL",
                identidad, existente.Id);
            if (filas == 0)
                await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, IdIdentidadCuentaPuente, IdIdentidadSplit, IdIdentidadGastosDivisa, FechaDesde) " +
                    "VALUES (?, ?, ?, ?, ?, ?)", existente.Id, identidad, null, null, null, new DateTime(2000, 1, 1));
            return (existente.Id, existente.Nombre ?? cuenta);
        }
        var nombre = Recortar($"{banco.Nombre ?? l.NombreBanco} DIVISIONES", 100);
        // Nace virtual: no es una cuenta real del banco y no tiene extractos que importar (norma43/bancos 2026-12-23 19:12).
        await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, IdEntidadFinanciera, EntidadOriginal, Oficina, Cuenta, Iban, Divisa, Nombre, Activa, EsVirtual) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            idSociedad, null, entidad, banco.Oficina, cuenta, null, divisa, nombre, true, true);
        var id = await s.UltimoIdAsync();
        await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, IdIdentidadCuentaPuente, IdIdentidadSplit, IdIdentidadGastosDivisa, FechaDesde) " +
            "VALUES (?, ?, ?, ?, ?, ?)", id, identidad, null, null, null, new DateTime(2000, 1, 1));
        return (id, nombre);
    }

    /// <summary>
    /// Deshace una división (lo llama <see cref="DeshacerAsync"/> cuando el desglose es de formato DIVISION): revierte el extracto ficticio, descarta las
    /// cuentas de las partes y quita la 555 de divisiones del movimiento del banco. Se bloquea si el movimiento del banco tiene asiento o si alguna parte
    /// tiene asiento o facturas enlazadas.
    /// </summary>
    private async Task<ResultadoRemesaN43> DeshacerDivisionAsync(ISesionDatos s, LineaN43 l, int idExtracto, IReadOnlyList<int> hijas, Actor actor)
    {
        if (l.IdAsiento is not null)
            return ResultadoRemesaN43.Fallo(new Error("Division.OrigenContabilizado", $"El movimiento del banco ya tiene asiento ({l.IdAsiento}) contra la 555 de divisiones.", l.Rotulo,
                "Si se deshace la división, ese asiento se quedaría sin las partes que saldan la 555.", "Deshaz antes su asiento («Deshacer el asiento…») y vuelve a deshacer la división."));
        var lista = ConsultaLineasN43.Lista(hijas.DefaultIfEmpty(-1));
        var contabilizadas = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM ContabilizacionesLineaExtracto WHERE IdLineaExtractoBancario IN ({lista})"), CultureInfo.InvariantCulture);
        if (contabilizadas > 0)
            return ResultadoRemesaN43.Fallo(new Error("Division.PartesContabilizadas", $"{contabilizadas} parte(s) de la división ya tienen asiento.", l.Rotulo,
                "Deshacer dejaría asientos sin el movimiento que los justifica.", "Deshaz antes los asientos de sus partes («Deshacer el asiento…») y vuelve a deshacer la división."));
        var conFacturas = 0;
        foreach (var sql in new[]
                 {
                     $"SELECT COUNT(*) FROM FacturasCompra WHERE LineaN43 IN ({lista})",
                     $"SELECT COUNT(*) FROM Facturas WHERE LineaN43 IN ({lista}) OR LineaN43Devolucion IN ({lista})",
                     $"SELECT COUNT(*) FROM ReintentosSEPA WHERE LineaN43 IN ({lista}) OR LineaN43Devolucion IN ({lista})",
                     $"SELECT COUNT(*) FROM CobrosParcialesN43 WHERE LineaN43 IN ({lista})",
                 })
            conFacturas += Convert.ToInt32(await s.EscalarAsync(sql), CultureInfo.InvariantCulture);
        if (conFacturas > 0)
            return ResultadoRemesaN43.Fallo(new Error("Division.PartesConFacturas", "Alguna parte de la división está enlazada con una factura.", l.Rotulo,
                "Si se deshace la división, esa factura se quedaría enlazada con una parte que ya no existe.",
                "Quita antes el enlace de esas partes con «Buscar por importe» y vuelve a deshacer la división."));
        await s.EjecutarAsync($"UPDATE ImputacionesLineaExtractoBancario SET Estado = 'DESCARTADA' WHERE Estado <> 'DESCARTADA' AND IdLineaExtractoBancario IN ({lista})");
        var idLote = Convert.ToInt32(await s.EscalarAsync("SELECT IdLoteImportacionBancaria FROM ExtractosBancarios WHERE IdExtractoBancario = ?", idExtracto), CultureInfo.InvariantCulture);
        await s.EjecutarAsync("UPDATE LotesImportacionBancaria SET Estado = ?, FechaHoraReversion = ?, OperadorReversion = ?, MotivoReversion = ? WHERE IdLoteImportacionBancaria = ?",
            ServicioImportacionN43.EstadoRevertido, SinMilisegundos(_reloj.Ahora), Recortar(actor.ToString(), 100), $"Deshecha la división de la línea {l.Id} ({l.Rotulo}).", idLote);
        await s.EjecutarAsync("UPDATE ImputacionesLineaExtractoBancario SET Estado = 'DESCARTADA' WHERE IdLineaExtractoBancario = ? AND Estado <> 'DESCARTADA' AND Origen = ?",
            l.Id, OrigenDivision);
        return new ResultadoRemesaN43(idExtracto, hijas,
            $"Deshecha la división: {l.Rotulo} vuelve a estar entero y sin cuenta (las {hijas.Count} partes y sus notas se quitan). Ponle su cuenta o vuelve a dividirlo.", null);
    }
}
