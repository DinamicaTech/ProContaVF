using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Plan de cuentas (contabilidad/cuenta-contable/mantenimiento) sobre una copia de la maestra con tres ejercicios sintéticos: 2025 (anterior),
/// 2026 (el de trabajo) y 2027 (posterior).
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class MantenimientoPlanCuentasAccessTests : IDisposable
{
    private const string Sociedad = "P01";
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _e2025 = new(Sociedad, 9201, 2025);
    private readonly ContextoSociedadEjercicio _e2026 = new(Sociedad, 9202, 2026);
    private readonly ContextoSociedadEjercicio _e2027 = new(Sociedad, 9203, 2027);
    private readonly Actor _actor = new("operador.prueba");

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private sealed class RelojFijo(DateTime ahora) : IReloj { public DateTime Ahora => ahora; }

    private CatalogoCuentasAccess Cuentas => new(Bd);

    private MantenimientoPlanCuentasAccess Servicio(DateTime? hoy = null) =>
        new(Bd, Cuentas, new MotorAsientosAccess(Bd), reloj: new RelojFijo(hoy ?? new DateTime(2026, 12, 2)));

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, Sociedad, "Sociedad sintética del plan de cuentas");
        await DatosSinteticos.EjercicioAsync(Bd, 9201, Sociedad, 2025);
        await DatosSinteticos.EjercicioAsync(Bd, 9202, Sociedad, 2026);
        await DatosSinteticos.EjercicioAsync(Bd, 9203, Sociedad, 2027);
        foreach (var (codigo, nombre) in new[] { ("100", "Capital"), ("430", "Clientes"), ("572", "Bancos"), ("628", "Suministros"), ("629", "Otros servicios"), ("700", "Ventas") })
            await CuentaAsync(codigo, nombre, imputable: false, _e2025, _e2026, _e2027);
        foreach (var (codigo, nombre) in new[] { ("1000000", "Capital social"), ("5720001", "Banco sintético"), ("7000001", "Ventas sintéticas") })
            await CuentaAsync(codigo, nombre, imputable: true, _e2025, _e2026, _e2027);
    }

    /// <summary>La misma cuenta (una identidad) en los ejercicios dados, colgando de su cuenta de agrupación.</summary>
    private async Task<int> CuentaAsync(string codigo, string nombre, bool imputable, params ContextoSociedadEjercicio[] ejercicios)
    {
        int? identidad = null;
        foreach (var e in ejercicios)
        {
            var padre = await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT TOP 1 IdCuentaContable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?",
                e.IdSociedadEjercicio, codigo[..3]));
            var r = identidad is null
                ? await Cuentas.AltaAsync(e, new AltaCuenta(codigo, nombre, padre is int p && codigo.Length > 3 ? p : null, EsImputable: imputable))
                : await Cuentas.AltaEnEjercicioAsync(e, identidad.Value);
            Assert.True(r.EsCorrecto, r.Error?.ToString());
            identidad = r.Valor.IdIdentidadContable;
        }
        return identidad!.Value;
    }

    private async Task AsientoAsync(ContextoSociedadEjercicio ctx, DateTime fecha, string texto, params Apunte[] apuntes)
    {
        var a = new Asiento(ctx, fecha, texto);
        a.Apuntes.AddRange(apuntes);
        var r = await new MotorAsientosAccess(Bd).GuardarManualAsync(a, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
    }

    private Task<T> Escalar<T>(string sql, params object?[] p) => Bd.EjecutarAsync(async s => (T)Convert.ChangeType((await s.EscalarAsync(sql, p))!, typeof(T)));

    private Task<IReadOnlyList<(int Ejercicio, string Codigo, string Nombre, string? Descripcion)>> CuentasDeAsync(int identidad) =>
        Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdSociedadEjercicio, Codigo, Nombre, Descripcion FROM CuentasContables WHERE IdIdentidadContable = ? ORDER BY IdSociedadEjercicio",
            f => (f.Entero("IdSociedadEjercicio"), (f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim(), f.Texto("Descripcion")), identidad));

    private async Task CuadraAsync(int idEjercicio)
    {
        var (debe, haber) = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            "SELECT SUM(IIF(ap.ImporteDebe IS NULL, 0, ap.ImporteDebe)) AS D, SUM(IIF(ap.ImporteHaber IS NULL, 0, ap.ImporteHaber)) AS H FROM Apuntes AS ap " +
            "INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ?", f => (f.DecimalNulo("D") ?? 0m, f.DecimalNulo("H") ?? 0m), idEjercicio));
        Assert.Equal(debe, haber);
        // Saldos reconstruidos: cada cuenta tiene el saldo y el número de apuntes que dicen sus apuntes.
        var cuentas = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT Codigo, SaldoInicial, SaldoActual, NumeroApuntes FROM CuentasContables WHERE IdSociedadEjercicio = ? AND EsImputable = True",
            f => (Codigo: (f.Texto("Codigo") ?? "").Trim(), Inicial: f.DecimalNulo("SaldoInicial") ?? 0m, Actual: f.DecimalNulo("SaldoActual") ?? 0m, N: f.EnteroNulo("NumeroApuntes") ?? 0), idEjercicio));
        foreach (var c in cuentas)
        {
            var (saldo, n) = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
                "SELECT SUM(IIF(ap.ImporteDebe IS NULL, 0, ap.ImporteDebe)) - SUM(IIF(ap.ImporteHaber IS NULL, 0, ap.ImporteHaber)) AS S, COUNT(*) AS N FROM Apuntes AS ap " +
                "INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?", f => (f.DecimalNulo("S") ?? 0m, f.Entero("N")), idEjercicio, c.Codigo));
            Assert.True(c.Actual == c.Inicial + saldo && c.N == n, $"{c.Codigo} en {idEjercicio}: saldo {c.Actual} y {c.N} apuntes; según sus apuntes {c.Inicial + saldo} y {n}.");
        }
    }

    [Fact]
    public async Task ModificarCambiaElTrabajoYLosPosterioresYNoLosAnteriores()
    {
        await PrepararAsync();
        var id = await CuentaAsync("6280001", "Electricidad", true, _e2025, _e2026, _e2027);
        var r = await Servicio().ModificarAsync(_e2026, id, new DatosCuentaPlan("Luz del local", "Contrato de la nave", null));
        Assert.True(r.EsCorrecto, r.Error?.ToString());

        var filas = await CuentasDeAsync(id);
        Assert.Equal(("Electricidad", (string?)null), (filas[0].Nombre, filas[0].Descripcion));
        Assert.All(filas.Skip(1), f => Assert.Equal(("Luz del local", "Contrato de la nave"), (f.Nombre, f.Descripcion)));
    }

    [Fact]
    public async Task AltaPideCuentaPadreYUnaAgrupacionNuevaRecogeLasQueColgabanDeOtra()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var sinPadre = await servicio.AltaAsync(_e2026, "6310001", new DatosCuentaPlan("Tributos", null, null));
        Assert.Equal("Cuentas.SinCuentaPadre", sinPadre.Errores[0].Codigo);

        var sub = await servicio.AltaAsync(_e2026, "6280002", new DatosCuentaPlan("Agua", null, null));
        Assert.True(sub.EsCorrecto, sub.Error?.ToString());
        var agrupacion = await servicio.AltaAsync(_e2026, "6280", new DatosCuentaPlan("Suministros del local", null, null));
        Assert.True(agrupacion.EsCorrecto, agrupacion.Error?.ToString());
        var padre = await Escalar<int>("SELECT IdCuentaPadre FROM CuentasContables WHERE IdSociedadEjercicio = 9202 AND Codigo = '6280002'");
        Assert.Equal(agrupacion.Valor.IdCuentaContable, padre);

        var repetida = await servicio.AltaAsync(_e2026, "6280002", new DatosCuentaPlan("Otra", null, null));
        Assert.Equal("Cuentas.Repetida", repetida.Errores[0].Codigo);
    }

    [Fact]
    public async Task BajaSoloSinSaldoYReactivarQuitaInactivaYBloqueada()
    {
        await PrepararAsync();
        var conSaldo = await CuentaAsync("6290001", "Limpieza", true, _e2026, _e2027);
        var sinSaldo = await CuentaAsync("6290002", "Mensajería", true, _e2025, _e2026, _e2027);
        await AsientoAsync(_e2026, new(2026, 3, 1), "Limpieza de marzo", Apunte.AlDebe("6290001", 50m), Apunte.AlHaber("5720001", 50m));
        var servicio = Servicio();

        var evaluacion = servicio.EvaluarBaja(await servicio.LeerAsync(_e2026), [conSaldo, sinSaldo]);
        Assert.False(evaluacion.Single(e => e.Codigo == "6290001").SePuede);
        Assert.Contains("50,00", evaluacion.Single(e => e.Codigo == "6290001").Texto);

        var baja = await servicio.DarDeBajaAsync(_e2026, [conSaldo, sinSaldo]);
        Assert.True(baja.EsCorrecto, baja.Error?.ToString());
        var activas = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdSociedadEjercicio, Codigo, EstaActiva FROM CuentasContables WHERE Codigo IN ('6290001', '6290002')",
            f => (E: f.Entero("IdSociedadEjercicio"), C: (f.Texto("Codigo") ?? "").Trim(), A: f.Logico("EstaActiva"))));
        Assert.True(activas.Single(a => a is { E: 9201, C: "6290002" }).A);
        Assert.False(activas.Single(a => a is { E: 9202, C: "6290002" }).A);
        Assert.False(activas.Single(a => a is { E: 9203, C: "6290002" }).A);
        Assert.All(activas.Where(a => a.C == "6290001"), a => Assert.True(a.A));

        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CuentasContables SET EstaBloqueada = True WHERE Codigo = '6290002' AND IdSociedadEjercicio = 9203"));
        Assert.True((await servicio.LeerAsync(_e2027)).PorCodigo("6290002")!.DeBaja);
        var reactivar = await servicio.ReactivarAsync(_e2026, [sinSaldo]);
        Assert.True(reactivar.EsCorrecto, reactivar.Error?.ToString());
        Assert.Equal(0, await Escalar<int>("SELECT COUNT(*) FROM CuentasContables WHERE Codigo = '6290002' AND (EstaActiva = False OR EstaBloqueada = True)"));
    }

    [Fact]
    public async Task EliminarAplicaLosCincoAniosYSoloDesdeElEjercicioDeTrabajo()
    {
        await PrepararAsync();
        // Apuntes en 2025: dentro de los últimos 5 años a 2/12/2026, no se elimina; a 2/12/2031 ya sí, y solo en 2026 y 2027.
        var antigua = await CuentaAsync("6290003", "Asesoría", true, _e2025, _e2026, _e2027);
        await AsientoAsync(_e2025, new(2025, 6, 1), "Asesoría de junio", Apunte.AlDebe("6290003", 100m), Apunte.AlHaber("5720001", 100m));
        var nueva = await CuentaAsync("6290004", "Publicidad", true, _e2026, _e2027);
        var conHijas = await Escalar<int>("SELECT IdIdentidadContable FROM CuentasContables WHERE IdSociedadEjercicio = 9202 AND Codigo = '629'");

        var hoy = Servicio();
        var plan = await hoy.LeerAsync(_e2026);
        var ev = hoy.EvaluarEliminacion(plan, [antigua, nueva, conHijas]);
        var e1 = ev.Single(e => e.Codigo == "6290003");
        Assert.False(e1.SePuede);
        Assert.Contains("01/06/2025", e1.Texto);
        Assert.True(e1.SugerirBaja);
        Assert.False(ev.Single(e => e.Codigo == "629").SePuede); // cuelga la 6290003, que no se borra

        var resultado = await hoy.EliminarAsync(_e2026, [antigua, nueva]);
        Assert.True(resultado.Single(e => e.Codigo == "6290004").SePuede);
        Assert.Contains("queda libre", resultado.Single(e => e.Codigo == "6290004").Texto);
        Assert.Equal(0, await Escalar<int>("SELECT COUNT(*) FROM CuentasContables WHERE IdIdentidadContable = ?", nueva));
        Assert.Equal(0, await Escalar<int>("SELECT COUNT(*) FROM IdentidadesContables WHERE IdIdentidadContable = ?", nueva));
        Assert.Equal(0, await Escalar<int>("SELECT COUNT(*) FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = '6290004'", Sociedad));
        Assert.Equal(3, (await CuentasDeAsync(antigua)).Count);

        var dentroDeCinco = Servicio(new DateTime(2031, 12, 2));
        var r = await dentroDeCinco.EliminarAsync(_e2026, [antigua]);
        Assert.True(r.Single().SePuede, r.Single().TextoCompleto);
        Assert.Equal([9201], (await CuentasDeAsync(antigua)).Select(c => c.Ejercicio));
        Assert.Equal(1, await Escalar<int>("SELECT COUNT(*) FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = '6290003'", Sociedad));
    }

    [Fact]
    public async Task EliminarNoBorraLoQueUsaUnParametro()
    {
        await PrepararAsync();
        var id = await CuentaAsync("6290005", "Gastos varios", true, _e2026, _e2027);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaRedondeoGastos = '6290005' WHERE IdSociedadEjercicio = 9202"));
        var r = await Servicio().EliminarAsync(_e2026, [id]);
        Assert.False(r.Single().SePuede);
        Assert.Contains("redondeo (gastos)", r.Single().Texto);
        Assert.Equal(2, (await CuentasDeAsync(id)).Count);
    }

    /// <summary>Serie, cliente y una factura de venta con una línea a la cuenta dada en el ejercicio 2026.</summary>
    private async Task FacturaAsync(string cuenta)
    {
        await Bd.EjecutarAsync(async s =>
        {
            foreach (var (estado, nombre) in new[] { ((byte)1, "Validada") })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM EstadosFactura WHERE IdEstado = ?", estado)) == 0)
                    await s.EjecutarAsync("INSERT INTO EstadosFactura (IdEstado, Nombre, EsModificable, EsTerminal) VALUES (?, ?, ?, ?)", estado, nombre, false, false);
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = 'F1'")) == 0)
                await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES ('F1', 'Factura', False)");
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9202, "Facturas 2026", 1, 99999, "P2026", false, true);
            var serie = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO Terceros (TipoPersona, Nombre, RazonSocial, NIF) VALUES (?, ?, ?, ?)", "J", "Cliente Sintético", "Cliente Sintético SL", "B87654323");
            var tercero = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO Clientes (IdCliente, IdTercero, Activo) VALUES (?, ?, ?)", 9300, tercero, true);
            await s.EjecutarAsync("INSERT INTO Facturas (IdSociedadEjercicio, IdSerie, NumeroFactura, Descripcion, EstadoFactura, TipoFactura, FechaCreacion, FechaFactura, ImporteTotal, IdCliente) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", 9202, serie, "P2026-1", "Venta sintética", (byte)1, "F1", new DateTime(2026, 2, 1), new DateTime(2026, 2, 1), 300m, 9300);
            var factura = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO LineasFactura (IdFactura, NumeroLinea, Descripcion, BaseImponible, EsSuplido, CuentaContable) VALUES (?, ?, ?, ?, ?, ?)",
                factura, 1, "Servicio sintético", 300m, false, cuenta);
            return 0;
        });
    }

    [Fact]
    public async Task CambiarCodigoConApuntesPasaApuntesFacturasYParametrosDesdeElTrabajo()
    {
        await PrepararAsync();
        var id = await CuentaAsync("7000002", "Servicios", true, _e2025, _e2026, _e2027);
        await AsientoAsync(_e2025, new(2025, 5, 1), "Venta 2025", Apunte.AlDebe("5720001", 200m), Apunte.AlHaber("7000002", 200m));
        await AsientoAsync(_e2026, new(2026, 2, 1), "Venta 2026", Apunte.AlDebe("5720001", 300m), Apunte.AlHaber("7000002", 300m));
        await AsientoAsync(_e2027, new(2027, 1, 10), "Venta 2027", Apunte.AlDebe("5720001", 50m), Apunte.AlHaber("7000002", 50m));
        await FacturaAsync("7000002");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaRedondeoIngresos = '7000002' WHERE IdSociedad = ?", Sociedad));
        var servicio = Servicio();

        var propuesta = await servicio.ProponerCambioCodigoAsync(_e2026, id, "7000009");
        Assert.True(propuesta.EsCorrecto, propuesta.Error?.ToString());
        Assert.Equal(TipoCambioCodigo.ConApuntes, propuesta.Valor.Tipo);
        Assert.Equal((2, 1), (propuesta.Valor.Apuntes, propuesta.Valor.LineasFactura));
        Assert.Equal([2026, 2027], propuesta.Valor.Ejercicios);

        var r = await servicio.CambiarCodigoAsync(_e2026, propuesta.Valor, false, _actor);
        Assert.True(r.Completo, string.Join(" ", r.Textos));

        Assert.Equal(["7000002", "7000009", "7000009"], (await CuentasDeAsync(id)).Select(c => c.Codigo));
        Assert.Equal(1, await Escalar<int>("SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = 9201 AND ap.CuentaContable = '7000002'"));
        Assert.Equal(0, await Escalar<int>("SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio IN (9202, 9203) AND ap.CuentaContable = '7000002'"));
        Assert.Equal(2, await Escalar<int>("SELECT COUNT(*) FROM Apuntes WHERE CuentaContable = '7000009'"));
        Assert.Equal("7000009", await Escalar<string>("SELECT CuentaContable FROM LineasFactura WHERE Descripcion = 'Servicio sintético'"));
        Assert.Equal("7000002", await Escalar<string>("SELECT CuentaRedondeoIngresos FROM SociedadesEjercicios WHERE IdSociedadEjercicio = 9201"));
        Assert.Equal("7000009", await Escalar<string>("SELECT CuentaRedondeoIngresos FROM SociedadesEjercicios WHERE IdSociedadEjercicio = 9202"));
        Assert.Equal("7000009", await Escalar<string>("SELECT CuentaRedondeoIngresos FROM SociedadesEjercicios WHERE IdSociedadEjercicio = 9203"));
        // Las dos reservas quedan para la misma cuenta: la antigua la sigue usando 2025.
        Assert.Equal(2, await Escalar<int>("SELECT COUNT(*) FROM CodigosContablesReservados WHERE IdSociedad = ? AND IdIdentidadContable = ?", Sociedad, id));
        // El cambio queda en el registro de cambios con su motivo.
        Assert.True(await Escalar<int>("SELECT COUNT(*) FROM RegistroCambiosApuntes WHERE ValorNuevo = '7000009'") >= 2);
        foreach (var e in new[] { 9201, 9202, 9203 }) await CuadraAsync(e);
        Assert.Equal(-300m, await Escalar<decimal>("SELECT SaldoActual FROM CuentasContables WHERE IdSociedadEjercicio = 9202 AND Codigo = '7000009'"));
    }

    [Fact]
    public async Task CambiarCodigoSinApuntesCambiaTodosLosEjerciciosYLiberaElAntiguo()
    {
        await PrepararAsync();
        var id = await CuentaAsync("6280003", "Gas", true, _e2025, _e2026, _e2027);
        var servicio = Servicio();
        var propuesta = await servicio.ProponerCambioCodigoAsync(_e2026, id, "6280004");
        Assert.Equal(TipoCambioCodigo.SinApuntes, propuesta.Valor.Tipo);
        var r = await servicio.CambiarCodigoAsync(_e2026, propuesta.Valor, false, _actor);
        Assert.True(r.Completo, string.Join(" ", r.Textos));
        Assert.All(await CuentasDeAsync(id), c => Assert.Equal("6280004", c.Codigo));
        Assert.Equal(0, await Escalar<int>("SELECT COUNT(*) FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = '6280003'", Sociedad));
    }

    [Fact]
    public async Task EnUnTrimestreCerradoSoloPasaAOtraSubcuentaDeLaMismaCuentaYNuncaEnUnaFiscal()
    {
        await PrepararAsync();
        var gasto = await CuentaAsync("6290006", "Seguros", true, _e2026, _e2027);
        await CuentaAsync("472", "IVA soportado", false, _e2026, _e2027);
        var iva = await CuentaAsync("4720021", "IVA soportado 21", true, _e2026, _e2027);
        await AsientoAsync(_e2026, new(2026, 2, 10), "Seguro de febrero", Apunte.AlDebe("6290006", 100m), Apunte.AlDebe("4720021", 21m), Apunte.AlHaber("5720001", 121m));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 3 WHERE IdSociedadEjercicio = 9202"));
        var servicio = Servicio();

        var otraCuenta = await servicio.ProponerCambioCodigoAsync(_e2026, gasto, "6280005");
        Assert.True(otraCuenta.EsCorrecto, otraCuenta.Error?.ToString());
        Assert.NotNull(otraCuenta.Valor.Bloqueo);
        Assert.Contains("misma cuenta de 3 cifras", otraCuenta.Valor.Bloqueo);
        var noHace = await servicio.CambiarCodigoAsync(_e2026, otraCuenta.Valor, false, _actor);
        Assert.False(noHace.Completo);
        Assert.Equal(1, await Escalar<int>("SELECT COUNT(*) FROM Apuntes WHERE CuentaContable = '6290006'"));

        var fiscal = await servicio.ProponerCambioCodigoAsync(_e2026, iva, "4720022");
        Assert.Contains("cuenta fiscal", fiscal.Valor.Bloqueo);

        var misma = await servicio.ProponerCambioCodigoAsync(_e2026, gasto, "6290007");
        Assert.Null(misma.Valor.Bloqueo);
        var r = await servicio.CambiarCodigoAsync(_e2026, misma.Valor, false, _actor);
        Assert.True(r.Completo, string.Join(" ", r.Textos));
        Assert.Equal(1, await Escalar<int>("SELECT COUNT(*) FROM Apuntes WHERE CuentaContable = '6290007'"));
        await CuadraAsync(9202);
    }

    [Fact]
    public async Task FusionarSumaSaldosConservaLosDatosElegidosYPasaLoQueLaUsaba()
    {
        await PrepararAsync();
        var vieja = await CuentaAsync("6280006", "Teléfono", true, _e2025, _e2026, _e2027);
        var queda = await CuentaAsync("6280007", "Telefonía e internet", true, _e2026, _e2027);
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = 'Línea fija de la oficina' WHERE IdIdentidadContable = ?", vieja);
            await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = 'Fibra y móviles' WHERE IdIdentidadContable = ?", queda);
            await s.EjecutarAsync("UPDATE CuentasContables SET SaldoInicial = 10, SaldoActual = 10 WHERE IdIdentidadContable = ? AND IdSociedadEjercicio = 9203", vieja);
            // Cada texto clave es de un proveedor (compras/pantallas 2026-12-22).
            await s.EjecutarAsync("INSERT INTO Terceros (Nombre, Activo) VALUES (?, ?)", "Proveedor sintético", true);
            await s.EjecutarAsync("INSERT INTO Proveedores (IdTercero, Activo) VALUES (?, ?)", await s.UltimoIdAsync(), true);
            await s.EjecutarAsync("INSERT INTO TextosClaveCompra (IdSociedad, IdProveedor, Texto, IdIdentidadContable) VALUES (?, ?, ?, ?)", Sociedad, await s.UltimoIdAsync(), "TELEFONICA", vieja);
            return 0;
        });
        await AsientoAsync(_e2025, new(2025, 4, 1), "Teléfono 2025", Apunte.AlDebe("6280006", 30m), Apunte.AlHaber("5720001", 30m));
        await AsientoAsync(_e2026, new(2026, 4, 1), "Teléfono abril", Apunte.AlDebe("6280006", 40m), Apunte.AlHaber("5720001", 40m));
        await AsientoAsync(_e2026, new(2026, 4, 2), "Fibra abril", Apunte.AlDebe("6280007", 60m), Apunte.AlHaber("5720001", 60m));
        var servicio = Servicio();

        var propuesta = await servicio.ProponerCambioCodigoAsync(_e2026, vieja, "6280007");
        Assert.True(propuesta.EsCorrecto, propuesta.Error?.ToString());
        Assert.Equal(TipoCambioCodigo.Fusion, propuesta.Valor.Tipo);
        Assert.Equal(queda, propuesta.Valor.Destino!.IdIdentidadContable);

        var r = await servicio.CambiarCodigoAsync(_e2026, propuesta.Valor, datosDeLaQueSeVa: true, _actor);
        Assert.True(r.Completo, string.Join(" ", r.Textos));

        Assert.Equal([9201], (await CuentasDeAsync(vieja)).Select(c => c.Ejercicio));
        Assert.Equal(100m, await Escalar<decimal>("SELECT SaldoActual FROM CuentasContables WHERE IdSociedadEjercicio = 9202 AND Codigo = '6280007'"));
        Assert.Equal(10m, await Escalar<decimal>("SELECT SaldoActual FROM CuentasContables WHERE IdSociedadEjercicio = 9203 AND Codigo = '6280007'"));
        Assert.All(await CuentasDeAsync(queda), c => Assert.Equal(("Teléfono", "Línea fija de la oficina"), (c.Nombre, c.Descripcion)));
        Assert.Equal(queda, await Escalar<int>("SELECT IdIdentidadContable FROM TextosClaveCompra WHERE Texto = 'TELEFONICA'"));
        Assert.Equal(1, await Escalar<int>("SELECT COUNT(*) FROM Apuntes WHERE CuentaContable = '6280006'")); // el de 2025
        foreach (var e in new[] { 9201, 9202, 9203 }) await CuadraAsync(e);
    }

    [Fact]
    public async Task FusionarConLosDatosDeLaQueSeQuedaHeredaElCentroDeCosteSiNoTiene()
    {
        await PrepararAsync();
        var vieja = await CuentaAsync("6280008", "Correos", true, _e2026);
        var queda = await CuentaAsync("6280009", "Mensajería y correos", true, _e2026);
        var centro = await CentroAsync("910");
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = 'Envíos' WHERE IdIdentidadContable = ?", queda);
            await s.EjecutarAsync("UPDATE CuentasContables SET IdCentroCostePredeterminado = ? WHERE IdIdentidadContable = ?", centro, vieja);
            return 0;
        });
        await AsientoAsync(_e2026, new(2026, 5, 1), "Sellos", Apunte.AlDebe("6280008", 5m), Apunte.AlHaber("5720001", 5m));
        var servicio = Servicio();
        var propuesta = await servicio.ProponerCambioCodigoAsync(_e2026, vieja, "6280009");
        var r = await servicio.CambiarCodigoAsync(_e2026, propuesta.Valor, false, _actor);
        Assert.True(r.Completo, string.Join(" ", r.Textos));
        Assert.Equal(("Mensajería y correos", "Envíos"), (await CuentasDeAsync(queda)).Select(c => (c.Nombre, c.Descripcion)).Single());
        Assert.Equal(centro, await Escalar<int>("SELECT IdCentroCostePredeterminado FROM CuentasContables WHERE IdIdentidadContable = ?", queda));
        Assert.Empty(await CuentasDeAsync(vieja));
        Assert.Equal(0, await Escalar<int>("SELECT COUNT(*) FROM IdentidadesContables WHERE IdIdentidadContable = ?", vieja));
        Assert.Equal(5m, await Escalar<decimal>("SELECT SaldoActual FROM CuentasContables WHERE IdSociedadEjercicio = 9202 AND Codigo = '6280009'"));
    }
    private Task<int> CentroAsync(string codigo) => Bd.EjecutarAsync(async s =>
    {
        await s.EjecutarAsync("INSERT INTO CentrosCoste (IdSociedad, Codigo, Nombre, EsImputable, EstaActivo, Orden, Nivel, RutaJerarquica, RutaOrden) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
            Sociedad, codigo, $"Centro {codigo}", true, true, (short)1, (byte)1, codigo, codigo);
        return await s.UltimoIdAsync();
    });

    /// <summary>Plantilla de asiento con una línea (fórmula de cuenta y condición) y un dato de tipo cuenta; sin sociedad es del sistema.</summary>
    private Task<int> PlantillaAsync(string? sociedad, string nombre, string formulaCuenta, string? condicion, string? valorPropuesto) => Bd.EjecutarAsync(async s =>
    {
        await s.EjecutarAsync("INSERT INTO PlantillasAsiento (Nombre, Tipo, Clase, IdSociedad, Origen, ReglaFecha, AgruparPorCuenta, Activa, Orden) VALUES (?, 'USUARIO', 'GUIA', ?, 'NINGUNO', 'TRIMESTRE_ACTIVO', False, True, 99)",
            nombre, (object?)sociedad ?? DBNull.Value);
        var id = await s.UltimoIdAsync();
        await s.EjecutarAsync("INSERT INTO PlantillasAsientoLineas (IdPlantillaAsiento, NumeroAsiento, Orden, PorCadaApunte, FormulaCuenta, Lado, FormulaImporte, Condicion) VALUES (?, 1, 1, False, ?, 'DEBE', 'Importe', ?)",
            id, formulaCuenta, (object?)condicion ?? DBNull.Value);
        await s.EjecutarAsync("INSERT INTO PlantillasAsientoDatos (IdPlantillaAsiento, Orden, Nombre, Etiqueta, Tipo, ValorPropuesto, Obligatorio) VALUES (?, 1, 'Cuenta', 'Cuenta', 'CUENTA', ?, False)",
            id, (object?)valorPropuesto ?? DBNull.Value);
        return id;
    });

    private Task<string> FormulaAsync(int plantilla) => Escalar<string>("SELECT FormulaCuenta FROM PlantillasAsientoLineas WHERE IdPlantillaAsiento = ?", plantilla);

    [Fact]
    public async Task CambiarCodigoCambiaElGastoDeLasComprasLosBienesDeInversionYLasFormulasDePlantillas()
    {
        await PrepararAsync();
        var id = await CuentaAsync("6290009", "Mantenimiento web", true, _e2025, _e2026, _e2027);
        await AsientoAsync(_e2026, new(2026, 3, 1), "Web marzo", Apunte.AlDebe("6290009", 80m), Apunte.AlHaber("5720001", 80m));
        await Bd.EjecutarAsync(async s =>
        {
            foreach (var (ej, idEj) in new[] { ("2025", 9201), ("2026", 9202) })
                await s.EjecutarAsync(
                    "INSERT INTO FacturasCompra (Sociedad, Ejercicio, IdSociedadEjercicio, CuentaContableProveedor, NumeroFactura, Fecha, ImporteBI, ImporteIVA, ImporteTotal, ConceptoGasto, " +
                    "Concepto, Pagada, Exportada, Duplicada, InversionSujetoPasivo) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    Sociedad, ej, idEj, "4000001", $"W-{ej}", new DateTime(int.Parse(ej, System.Globalization.CultureInfo.InvariantCulture), 3, 1), 80m, 0m, 80m, "6290009",
                    $"Web {ej}", false, false, false, false);
            await s.EjecutarAsync("INSERT INTO BienesInversion (IdSociedad, FechaCompra, CuentaContable, Descripcion, EsInmueble, AnoInicioUso, BaseImponible, CuotaSoportada, PorcentajeInicial, EsBienInversion, " +
                "Operador, FechaHoraAlta) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", Sociedad, new DateTime(2026, 3, 1), "6290009", "Servidor sintético", false, (short)2026, 80m, 0m, 100m, true,
                "operador.prueba", new DateTime(2026, 3, 1));
            return 0;
        });
        var propia = await PlantillaAsync(Sociedad, "Web propia", "\"6290009\"", "Cuenta = \"6290009\"", "6290009");
        var patron = await PlantillaAsync(Sociedad, "Web patrón", "\"629000?\"", null, null);
        var otroCodigo = await PlantillaAsync(Sociedad, "Web larga", "\"62900091\"", null, "16290009");
        var sistema = await PlantillaAsync(null, "Web del sistema", "\"6290009\"", null, null);
        var servicio = Servicio();

        var plan = await servicio.LeerAsync(_e2026);
        Assert.Contains("Bien de inversión: Servidor sintético", plan.PorCodigo("6290009")!.Usos);
        Assert.Contains("Plantilla de asiento: Web propia", plan.PorCodigo("6290009")!.Usos);
        Assert.DoesNotContain("Plantilla de asiento: Web patrón", plan.PorCodigo("6290009")!.Usos);

        var propuesta = await servicio.ProponerCambioCodigoAsync(_e2026, id, "6290010");
        Assert.Equal(TipoCambioCodigo.ConApuntes, propuesta.Valor.Tipo);
        var r = await servicio.CambiarCodigoAsync(_e2026, propuesta.Valor, false, _actor);
        Assert.True(r.Completo, string.Join(" ", r.Textos));

        Assert.Equal("6290009", await Escalar<string>("SELECT ConceptoGasto FROM FacturasCompra WHERE NumeroFactura = 'W-2025'"));
        Assert.Equal("6290010", await Escalar<string>("SELECT ConceptoGasto FROM FacturasCompra WHERE NumeroFactura = 'W-2026'"));
        Assert.Equal("6290010", await Escalar<string>("SELECT CuentaContable FROM BienesInversion WHERE Descripcion = 'Servidor sintético'"));
        Assert.Equal("\"6290010\"", await FormulaAsync(propia));
        Assert.Equal("Cuenta = \"6290010\"", await Escalar<string>("SELECT Condicion FROM PlantillasAsientoLineas WHERE IdPlantillaAsiento = ?", propia));
        Assert.Equal("6290010", await Escalar<string>("SELECT ValorPropuesto FROM PlantillasAsientoDatos WHERE IdPlantillaAsiento = ?", propia));
        Assert.Equal("\"629000?\"", await FormulaAsync(patron));
        Assert.Equal("\"62900091\"", await FormulaAsync(otroCodigo));
        Assert.Equal("16290009", await Escalar<string>("SELECT ValorPropuesto FROM PlantillasAsientoDatos WHERE IdPlantillaAsiento = ?", otroCodigo));
        Assert.Equal("\"6290009\"", await FormulaAsync(sistema));
        Assert.Contains(r.Textos, x => x.Contains("fórmulas de plantillas de asiento", StringComparison.Ordinal) || x.Contains("fórmula de plantilla", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("\"6290009\"", "\"6290010\"")]
    [InlineData("Si(Importe > 0; \"6290009\"; Cuenta)", "Si(Importe > 0; \"6290010\"; Cuenta)")]
    [InlineData("6290009", "6290010")]
    [InlineData("\"629000?\"", "\"629000?\"")]
    [InlineData("\"62900091\"", "\"62900091\"")]
    [InlineData("\"16290009\"", "\"16290009\"")]
    [InlineData("\"6290009?\"", "\"6290009?\"")]
    public void SustituyeSoloElCodigoEnteroEnUnaFormula(string formula, string esperada) =>
        Assert.Equal(esperada, MantenimientoPlanCuentasAccess.SustituirCodigoEnFormula(formula, "6290009", "6290010"));
}
