using System.Globalization;
using ProConta.Activos.Baja;
using ProConta.Contabilidad.Amortizacion;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Iva;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Activos.Gestion;

/// <summary>
/// Baja o venta de un activo físico (activos 2026-12-02, fase 5): lee lo que necesita <see cref="CalculoBajaActivo"/>, graba sus dos asientos
/// (amortización hasta la fecha y baja) como un lote propio del motor <see cref="MotorBaja"/>, clave el Id del activo, y en la misma transacción
/// pone la fecha de baja al activo y la de transmisión a sus bienes de inversión que salen sin venta. Deshacer borra el lote y quita las dos fechas.
/// Un activo ajeno o una cuenta corriente solo reciben la fecha de baja.
/// </summary>
public sealed partial class ServicioActivos
{
    public const string MotorBaja = "activos/baja";
    public const string ProcesoBaja = "BAJA";

    public static IdentidadLote LoteBaja(int idActivo) => new(MotorBaja, ProcesoBaja, idActivo.ToString(CultureInfo.InvariantCulture));

    /// <summary>Lo que hace falta para el diálogo de baja de un activo en el ejercicio de trabajo; un error si no se le puede dar de baja.</summary>
    public async Task<Resultado<DatosBajaActivo>> DatosBajaAsync(ContextoSociedadEjercicio ctx, int idActivo)
    {
        if (!await PuedeAsync()) return Resultado<DatosBajaActivo>.Fallo(SinPermiso($"Activo {idActivo}"));
        return await _bd.EjecutarAsync(s => LeerBajaAsync(s, ctx, idActivo));
    }

    private static async Task<Resultado<DatosBajaActivo>> LeerBajaAsync(ISesionDatos s, ContextoSociedadEjercicio ctx, int idActivo)
    {
        await CategoriasAsync(s);
        var esquema = s.LeerEsquema();
        var filas = await s.ConsultarAsync(SelectActivos + "WHERE a.IdActivo = ? AND a.IdSociedad = ?", LeerActivo, idActivo, ctx.IdSociedad);
        if (filas.Count == 0)
            return Resultado<DatosBajaActivo>.Fallo(new Error("Activos.NoExiste", "El activo ya no existe.", $"Activo {idActivo}", null, "Pulsa Actualizar (F5) en el listado."));
        var a = filas[0];
        var registro = $"Activo {a.Codigo}";
        if (TiposActivoPgc.EsInversion(a.CodigoTipo))
            return Resultado<DatosBajaActivo>.Fallo(new Error("Activos.BajaFinanciero", "Un activo financiero se vende con «Vender…».", registro,
                "Su venta descuenta participaciones a coste medio; pasa a inactivo cuando no le quedan.", "Usa «Vender…» en el menú contextual del listado."));
        if (a.Baja is DateTime yaBaja)
            return Resultado<DatosBajaActivo>.Fallo(new Error("Activos.YaDeBaja", $"El activo {a.Codigo} ya está de baja desde el {yaBaja:dd/MM/yyyy}.", registro, null,
                "Si la fecha o el asiento no son correctos, usa «Deshacer la baja…» y vuelve a darlo de baja."));

        var ejercicio = await s.ConsultarPrimeroAsync("SELECT EjercicioCerrado FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?", f => f.Logico("EjercicioCerrado"), ctx.IdSociedadEjercicio);
        string? Columna(string c) => esquema.ExisteColumna("SociedadesEjercicios", c) ? c : null;
        var columnas = new[] { Columna("CuentaPerdidasInmovilizado"), Columna("CuentaBeneficiosInmovilizado") };
        (string? Perdidas, string? Beneficios) cuentas71 = columnas.All(c => c is not null)
            ? await s.ConsultarPrimeroAsync("SELECT CuentaPerdidasInmovilizado, CuentaBeneficiosInmovilizado FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?",
                f => (Vacio(f.Texto("CuentaPerdidasInmovilizado")), Vacio(f.Texto("CuentaBeneficiosInmovilizado"))), ctx.IdSociedadEjercicio)
            : (null, null);

        var bienes = esquema.ExisteTabla("BienesInversion")
            ? await s.ConsultarAsync(
                "SELECT IdBienInversion, FechaCompra, Proveedor, NumeroFactura, CuentaContable, IdCentroCoste, Descripcion, IdActivo, EsInmueble, AnoInicioUso, " +
                "BaseImponible, CuotaSoportada, PorcentajeInicial, EsBienInversion, MotivoExclusion, FechaTransmision FROM BienesInversion WHERE IdActivo = ? AND IdSociedad = ?",
                f => new BienInversion(f.Entero("IdBienInversion"), f.Fecha("FechaCompra"), (f.Texto("Proveedor") ?? "").Trim(), f.Texto("NumeroFactura")?.Trim(),
                    f.Texto("CuentaContable")?.Trim(), f.EnteroNulo("IdCentroCoste"), (f.Texto("Descripcion") ?? "").Trim(), f.EnteroNulo("IdActivo"), f.Logico("EsInmueble"),
                    f.Entero("AnoInicioUso"), f.DecimalNulo("BaseImponible") ?? 0m, f.DecimalNulo("CuotaSoportada") ?? 0m, f.DecimalNulo("PorcentajeInicial") ?? 0m,
                    f.Logico("EsBienInversion"), f.Texto("MotivoExclusion")?.Trim(), f.FechaNula("FechaTransmision")),
                idActivo, ctx.IdSociedad)
            : [];

        if (a.Ajeno || TiposActivoPgc.EsCuentaCorriente(a.CodigoTipo))
            return Resultado<DatosBajaActivo>.Correcto(new DatosBajaActivo(a.Id, a.Codigo, a.Nombre, a.Centro, ctx.Ejercicio, ejercicio, SoloFecha: true,
                null, null, null, null, [], [], [], [], [], bienes, cuentas71.Perdidas, cuentas71.Beneficios));

        var enlaces = await EnlacesAsync(s, ctx.IdSociedad);
        var (_, codigoDe) = await CuentasEjercicioAsync(s, ctx.IdSociedadEjercicio);
        var propias = enlaces.Where(e => e.IdActivo == idActivo).ToList();
        List<string> Codigos(string rol) => propias.Where(e => e.Rol == rol).Select(e => codigoDe.GetValueOrDefault(e.IdIdentidad)).OfType<string>()
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var cuentasActivo = Codigos(RolesSubcuentaActivo.Activo);
        var cuentasTerreno = Codigos(RolesSubcuentaActivo.Terreno);
        var acumulada = Codigos(RolesSubcuentaActivo.AmortizacionAcumulada).FirstOrDefault();
        var gasto = Codigos(RolesSubcuentaActivo.GastoAmortizacion).FirstOrDefault();

        // Una subcuenta de balance que comparte con otro activo en uso: su saldo no es solo de este.
        var otros = (await s.ConsultarAsync("SELECT IdActivo, Codigo FROM Activos WHERE IdSociedad = ? AND EsAjeno = False AND FechaBaja IS NULL AND IdActivo <> ?",
            f => (Id: f.Entero("IdActivo"), Codigo: (f.Texto("Codigo") ?? "").Trim()), ctx.IdSociedad, idActivo)).ToDictionary(o => o.Id, o => o.Codigo);
        var compartidas = new List<string>();
        foreach (var e in propias.Where(e => e.Rol is RolesSubcuentaActivo.Activo or RolesSubcuentaActivo.Terreno or RolesSubcuentaActivo.AmortizacionAcumulada))
        {
            var de = enlaces.Where(o => o.IdIdentidad == e.IdIdentidad && o.IdActivo != idActivo && otros.ContainsKey(o.IdActivo)).Select(o => otros[o.IdActivo]).Distinct().ToList();
            if (de.Count > 0 && codigoDe.GetValueOrDefault(e.IdIdentidad) is string codigo)
                compartidas.Add($"La subcuenta {codigo} también es de {string.Join(", ", de)}: la baja no puede saber qué parte de su saldo es de {a.Codigo}. " +
                                "Haz la baja con un asiento manual o asigna a cada activo su propia subcuenta en su ficha (apartado Subcuentas).");
        }

        // Plan activo, como el proceso de amortización.
        PlanAmortizacion? plan = null;
        string? problema = null;
        if (a.Amortizable)
        {
            var p = (await PlanesAsync(s, ctx.IdSociedad)).Where(x => x.IdActivo == idActivo && x.Activo).OrderByDescending(x => x.Inicio).FirstOrDefault();
            problema = p is null ? "no tiene plan de amortización activo"
                : p.Pct is not decimal pct || pct <= 0m ? "su plan no tiene % anual"
                : p.Base <= 0m ? "su plan no tiene base amortizable"
                : gasto is null ? $"no tiene subcuenta de gasto por amortización (68) en {ctx.Ejercicio}"
                : acumulada is null ? $"no tiene subcuenta de amortización acumulada (28) en {ctx.Ejercicio}"
                : null;
            if (problema is null) plan = new PlanAmortizacion(p!.Inicio, p.Base, p.Residual, p.Pct!.Value);
        }

        var cuentas = cuentasActivo.Concat(cuentasTerreno).Append(acumulada).Append(gasto).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var movimientos = new List<MovimientoBaja>();
        foreach (var c in cuentas)
            movimientos.AddRange(await s.ConsultarAsync(
                "SELECT a.FechaContable, p.ImporteDebe, p.ImporteHaber FROM Apuntes AS p INNER JOIN Asientos AS a ON p.IdAsiento = a.IdAsiento " +
                $"WHERE a.IdSociedadEjercicio = ? AND a.EstadoAsiento = 1 AND a.TipoAsiento <> {TipoRegularizacion} AND a.TipoAsiento <> {TipoCierre} AND p.CuentaContable = ?",
                f => new MovimientoBaja(c, f.Fecha("FechaContable"), f.DecimalNulo("ImporteDebe") ?? 0m, f.DecimalNulo("ImporteHaber") ?? 0m), ctx.IdSociedadEjercicio, c));

        // Facturas de venta (no borradores) con alguna línea del activo: base y cuota de esas líneas y la cuenta de la primera.
        var lineas = await s.ConsultarAsync(
            "SELECT l.IdFactura, l.BaseImponible, l.CuotaIVA, l.CuentaContable, f.NumeroFactura, f.FechaFactura, f.RazonSocial, f.Nombre FROM LineasFactura AS l " +
            "INNER JOIN (Facturas AS f INNER JOIN SociedadesEjercicios AS se ON f.IdSociedadEjercicio = se.IdSociedadEjercicio) ON l.IdFactura = f.IdFactura " +
            "WHERE l.IdActivo = ? AND se.IdSociedad = ? AND f.EstadoFactura <> 3 ORDER BY l.IdFactura, l.IdLineaFactura",
            f => (Id: f.Entero("IdFactura"), Base: f.DecimalNulo("BaseImponible") ?? 0m, Cuota: f.DecimalNulo("CuotaIVA") ?? 0m, Cuenta: Vacio(f.Texto("CuentaContable")),
                Numero: (f.Texto("NumeroFactura") ?? "").Trim(), Fecha: f.FechaNula("FechaFactura"),
                Cliente: Vacio(f.Texto("RazonSocial")) ?? Vacio(f.Texto("Nombre")) ?? ""),
            idActivo, ctx.IdSociedad);
        var facturas = lineas.GroupBy(l => l.Id)
            .Select(g => new FacturaVentaActivo(g.Key, g.First().Numero, g.First().Fecha, g.First().Cliente, g.Sum(x => x.Base), g.Sum(x => x.Cuota),
                g.Select(x => x.Cuenta).FirstOrDefault(c => c is not null)))
            .OrderByDescending(f => f.Fecha ?? DateTime.MinValue).ToList();

        return Resultado<DatosBajaActivo>.Correcto(new DatosBajaActivo(a.Id, a.Codigo, a.Nombre, a.Centro, ctx.Ejercicio, ejercicio, SoloFecha: false,
            plan, problema, gasto, acumulada, cuentasActivo, cuentasTerreno, compartidas, movimientos, facturas, bienes, cuentas71.Perdidas, cuentas71.Beneficios));
    }

    /// <summary>
    /// Graba la baja tal como la vio el operador (<paramref name="vista"/>; si con los datos de ahora sale otra cosa, no graba): el lote con el asiento
    /// de amortización y el de baja, la fecha de baja del activo y la fecha de transmisión de sus bienes de inversión en periodo si salen sin venta.
    /// Devuelve los asientos grabados (ninguno si no había nada que contabilizar).
    /// </summary>
    public async Task<Resultado<IReadOnlyList<int>>> DarDeBajaAsync(ContextoSociedadEjercicio ctx, int idActivo, EntradaBaja entrada, PropuestaBaja vista, Actor actor)
    {
        var datos = await DatosBajaAsync(ctx, idActivo);
        if (!datos.EsCorrecto) return Resultado<IReadOnlyList<int>>.Fallo(datos.Errores);
        var d = datos.Valor;
        var registro = $"Baja del activo {d.Codigo}";
        var p = CalculoBajaActivo.Proponer(d, entrada);
        if (!p.Valida)
            return Resultado<IReadOnlyList<int>>.Fallo(p.Errores.Select(e => new Error("Activos.BajaNoValida", e, registro, null, "Corrige ese dato en la ventana de la baja y vuelve a pulsar «Grabar la baja».")).ToList());
        if (!vista.Igual(p))
            return Resultado<IReadOnlyList<int>>.Fallo(new Error("Activos.BajaCambiada", "La propuesta ha cambiado desde que la abriste.", registro,
                "Alguien ha contabilizado en las subcuentas del activo o ha cambiado su plan mientras la revisabas.", "Cierra la baja, ábrela otra vez y revísala."));

        var fecha = entrada.Fecha.Date;
        var asientos = new List<Asiento>();
        foreach (var lineas in new[] { p.Amortizacion, p.Baja }.Where(l => l.Count > 0))
        {
            var asiento = new Asiento(ctx, fecha, lineas[0].Concepto);
            foreach (var l in lineas)
            {
                var ap = l.Debe != 0m ? Apunte.AlDebe(l.Cuenta, l.Debe, l.Concepto) : Apunte.AlHaber(l.Cuenta, l.Haber, l.Concepto);
                ap.IdCentroCoste = l.IdCentroCoste;
                ap.GeneradoAutomaticamente = true;
                ap.MotivoGeneracion = "Baja o venta de activos";
                asiento.Apuntes.Add(ap);
            }
            asientos.Add(asiento);
        }
        var sinVenta = entrada.Iva == TipoTransmisionBienInversion.SinVenta ? p.BienesEnPeriodo.Select(b => b.Id).ToList() : [];

        async Task<Resultado> Marcar(ISesionDatos s)
        {
            var n = await s.EjecutarAsync("UPDATE Activos SET FechaBaja = ?, Version = Version + 1 WHERE IdActivo = ? AND FechaBaja IS NULL", fecha, idActivo);
            if (n != 1)
                return Resultado.Fallo(new Error("Activos.YaDeBaja", "Alguien ha dado de baja el activo mientras lo revisabas.", registro, null, "Pulsa Actualizar (F5) en el listado."));
            foreach (var id in sinVenta)
                await s.EjecutarAsync("UPDATE BienesInversion SET FechaTransmision = ? WHERE IdBienInversion = ? AND FechaTransmision IS NULL", fecha, id);
            return Resultado.Correcto();
        }

        var texto = $"{registro} el {fecha:dd/MM/yyyy}" + (p.Precio > 0m ? $", venta por {CalculoBajaActivo.Euros(p.Precio)}" : ", sin venta");
        var r = await _motor.ReemplazarLotesAsync([new LoteAsientos(ctx, LoteBaja(idActivo), asientos)], actor, texto, alFinal: Marcar);
        return r.EsCorrecto ? Resultado<IReadOnlyList<int>>.Correcto(r.Valor[0]) : Resultado<IReadOnlyList<int>>.Fallo(r.Errores);
    }

    /// <summary>Los asientos de la baja de un activo (los dos del lote), en el ejercicio de su fecha de baja.</summary>
    public Task<IReadOnlyList<int>> AsientosBajaAsync(string idSociedad, int idActivo) => _bd.EjecutarAsync<IReadOnlyList<int>>(async s =>
        await s.ConsultarAsync(
            "SELECT a.IdAsiento FROM Asientos AS a INNER JOIN SociedadesEjercicios AS se ON a.IdSociedadEjercicio = se.IdSociedadEjercicio " +
            "WHERE se.IdSociedad = ? AND a.MotorPropietario = ? AND a.CodigoProceso = ? AND a.ClaveEjecucion = ? ORDER BY a.IdAsiento",
            f => f.Entero("IdAsiento"), idSociedad, MotorBaja, ProcesoBaja, idActivo.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// «Deshacer la baja…»: borra los asientos de la baja (con motivo, quedan en los borrados), quita la fecha de baja del activo y la de transmisión
    /// que la baja puso a sus bienes de inversión. Sin asientos (una baja anterior a este proceso), solo quita las fechas.
    /// </summary>
    public async Task<Resultado<int>> DeshacerBajaAsync(string idSociedad, int idActivo, string motivo, Actor actor)
    {
        if (!await PuedeAsync()) return Resultado<int>.Fallo(SinPermiso($"Activo {idActivo}"));
        var fila = await _bd.EjecutarAsync(async s => await s.ConsultarAsync("SELECT Codigo, FechaBaja FROM Activos WHERE IdActivo = ? AND IdSociedad = ?",
            f => (Codigo: (f.Texto("Codigo") ?? "").Trim(), Baja: f.FechaNula("FechaBaja")), idActivo, idSociedad));
        if (fila.Count == 0 || fila[0].Baja is not DateTime baja)
            return Resultado<int>.Fallo(new Error("Activos.NoDeBaja", "El activo no está de baja.", $"Activo {idActivo}", null, "Pulsa Actualizar (F5) en el listado."));
        var registro = $"Baja del activo {fila[0].Codigo}";
        if (string.IsNullOrWhiteSpace(motivo))
            return Resultado<int>.Fallo(new Error("Activos.SinMotivo", "Hay que escribir el motivo.", registro, "Deshacer la baja borra sus asientos y queda registrado con su motivo.", "Escribe el motivo."));
        var ejercicio = await _bd.EjecutarAsync(async s => await s.ConsultarAsync("SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ? AND Ejercicio = ?",
            f => f.Entero("IdSociedadEjercicio"), idSociedad, baja.Year));
        var tieneBienes = await _bd.EjecutarAsync(s => Task.FromResult(s.LeerEsquema().ExisteTabla("BienesInversion")));
        // Con la venta de algún bien de inversión ya registrada (contabilidad/procesos/regularizacion-bienes-inversion/venta-bien-inversion), la baja
        // no se deshace: primero hay que deshacer esa venta, que lleva su propio asiento de regularización del IVA.
        var vendidos = tieneBienes && await _bd.EjecutarAsync(s => Task.FromResult(s.LeerEsquema().ExisteColumna("BienesInversion", "TipoTransmision")))
            ? await _bd.EjecutarAsync(async s => await s.ConsultarAsync(
                "SELECT Descripcion FROM BienesInversion WHERE IdActivo = ? AND TipoTransmision IN ('SUJETA', 'EXENTA')", f => (f.Texto("Descripcion") ?? "").Trim(), idActivo))
            : [];
        if (vendidos.Count > 0)
            return Resultado<int>.Fallo(new Error("Activos.BienesVendidos", $"La venta de {string.Join(", ", vendidos)} ya tiene registrada su regularización del IVA.", registro,
                "La baja con venta de un activo lanza la regularización única del IVA de sus bienes de inversión, que tiene su propio asiento.",
                "Abre Contabilidad › Fin de ejercicio › Bienes de inversión, elige el bien (filtro «Todos») y pulsa «Deshacer la venta…» en su menú contextual; después vuelve a deshacer la baja."));

        async Task<Resultado> Quitar(ISesionDatos s, IReadOnlyList<int> _)
        {
            await s.EjecutarAsync("UPDATE Activos SET FechaBaja = NULL, Version = Version + 1 WHERE IdActivo = ?", idActivo);
            if (tieneBienes)
                await s.EjecutarAsync("UPDATE BienesInversion SET FechaTransmision = NULL WHERE IdActivo = ? AND FechaTransmision = ?", idActivo, baja.Date);
            return Resultado.Correcto();
        }

        if (ejercicio.Count == 0)
        {
            await _bd.EnTransaccionAsync(async s => await Quitar(s, []));
            return Resultado<int>.Correcto(0);
        }
        var ctx = new ContextoSociedadEjercicio(idSociedad, ejercicio[0], baja.Year);
        return await _motor.EliminarLoteAsync(ctx, LoteBaja(idActivo), actor, $"Deshacer la {registro.ToLowerInvariant()}: {motivo.Trim()}", new TrabajoLote(Despues: Quitar));
    }
}
