using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Plantillas;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Norma43.Tests;

/// <summary>
/// «Contabilizar pendientes» (norma43/conciliacion 2026-11-29 09:40) contra una copia de pruebas con datos inventados: las líneas sin cuenta se
/// aparcan en la 555 de pendientes de su banco y se contabilizan; al ponerles cuenta se regenera su asiento (también en un trimestre cerrado),
/// salvo que la cuenta sea fiscal en un trimestre cerrado, que se reclasifica la 555 en el trimestre activo. Los traspasos van siempre a la 5729999.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Norma43")]
public sealed class PendientesN43AccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private readonly Dictionary<string, int> _identidades = [];

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ConsultaLineasN43 Consulta => new(Bd);
    private ServicioLineasN43 Servicio => new(Bd);
    private MotorAsientosAccess Motor => new(Bd);
    private ServicioConciliacionN43 Conciliacion => new(Bd, Motor, new ServicioPlantillasAsiento(Bd));

    private static Mov M(int mes, int dia, decimal importe, bool cargo, string concepto, string comun = "02") =>
        new(new DateTime(2026, mes, dia), importe, cargo, concepto, Comun: comun);

    /// <summary>
    /// Sociedad T01 con el ejercicio 2026, cuentas inventadas y dos cuentas bancarias con su 572 y su 555 de pendientes (5550015 y 5550016);
    /// devuelve los Id de las líneas en orden (primero las del banco uno).
    /// </summary>
    private async Task<int[]> PrepararAsync(Mov[] banco1, Mov[]? banco2 = null, bool pendientesBanco1 = true)
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var catalogo = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[]
                 {
                     ("5720001", "Banco uno ficticio"), ("5720002", "Banco dos ficticio"), ("5550015", "Pendientes aplicación banco uno"),
                     ("5550016", "Pendientes aplicación banco dos"), ("6280001", "Suministros ficticios"), ("6290001", "Otros servicios ficticios"),
                     ("6400001", "Sueldos ficticios"), ("6230001", "Profesionales ficticios"), (ServicioLineasN43.CuentaPuentePredeterminada, "Traspasos entre bancos"),
                 })
        {
            var c = await catalogo.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
        async Task BancoAsync(string entidad, string cuenta, string nombre, string contable, string? pendientes) => await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, EntidadOriginal, Oficina, Cuenta, Divisa, Nombre, Activa) VALUES (?, ?, ?, ?, ?, ?, ?)",
                "T01", entidad, "1500", cuenta, "EUR", nombre, true);
            var id = await s.UltimoIdAsync();
            return await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, IdIdentidadCuentaPuente, FechaDesde) VALUES (?, ?, ?, ?)",
                id, _identidades[contable], pendientes is null ? null : _identidades[pendientes], new DateTime(2000, 1, 1));
        });
        await BancoAsync("0049", "0012345678", "Banco uno ficticio", "5720001", pendientesBanco1 ? "5550015" : null);
        await BancoAsync("2100", "0099999999", "Banco dos ficticio", "5720002", "5550016");
        async Task ImportarAsync(string entidad, string cuenta, Mov[] movs, string fichero)
        {
            var bytes = new FicheroSintetico().Cuenta(entidad, "1500", cuenta, movs.Min(m => m.Fecha), movs.Max(m => m.Fecha), 1000m, "EMPRESA FICTICIA", movs).Bytes();
            var r = await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, fichero, null, _actor);
            Assert.Equal(VeredictoImportacion.Importable, r.Veredicto);
        }
        await ImportarAsync("0049", "0012345678", banco1, "uno.n43");
        if (banco2 is { Length: > 0 }) await ImportarAsync("2100", "0099999999", banco2, "dos.n43");
        return (await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT l.IdLineaExtractoBancario FROM LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario " +
            "ORDER BY e.IdExtractoBancario, l.OrdinalMovimiento", f => f.Entero("IdLineaExtractoBancario")))).ToArray();
    }

    private Task TrimestreActivoAsync(int trimestre) =>
        Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = ? WHERE IdSociedadEjercicio = ?", trimestre, 9001));

    private async Task<LineaN43> LineaAsync(int id) => Assert.Single(await Consulta.LineasAsync("T01", [2026], [id]));

    private Task<decimal> SaldoAsync(string cuenta) => Bd.EjecutarAsync(async s =>
        await s.EscalarAsync("SELECT SUM(IIF(ImporteDebe IS NULL, 0, ImporteDebe)) - SUM(IIF(ImporteHaber IS NULL, 0, ImporteHaber)) FROM Apuntes WHERE CuentaContable = ?", cuenta) is { } v and not DBNull
            ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : 0m);

    /// <summary>Aparca y contabiliza las líneas, como el botón «Contabilizar pendientes».</summary>
    private async Task<ResultadoConciliacionN43> ContabilizarPendientesAsync(params int[] ids)
    {
        var a = await Servicio.AparcarEnPendientesAsync("T01", ids, _actor);
        Assert.Empty(a.Rechazadas);
        var c = await Conciliacion.ContabilizarLineasAsync("T01", ids, _actor);
        Assert.Empty(c.Rechazadas);
        return c;
    }

    [Fact]
    public async Task Las_lineas_sin_cuenta_se_contabilizan_contra_la_555_de_su_banco_y_cuadran_el_banco()
    {
        var ids = await PrepararAsync([M(3, 2, 120.50m, true, "CARGO DESCONOCIDO", comun: "99")], [M(3, 5, 80m, false, "ABONO DESCONOCIDO", comun: "99")]);
        var c = await ContabilizarPendientesAsync(ids);

        var uno = await LineaAsync(ids[0]);
        var dos = await LineaAsync(ids[1]);
        Assert.Equal(("5550015", CuentaPendientesN43.Origen), (uno.CuentaDestino, uno.Destinos[0].Origen));
        Assert.Equal("5550016", dos.CuentaDestino);
        Assert.True(uno.EnPendientes && uno.AparcadaContabilizada);
        Assert.Equal("En la 555", FiltroLineasN43.TextoEstado(uno));
        Assert.True(new FiltroLineasN43(FiltroEstadoN43.Pendientes).Cumple(uno));
        Assert.True(new FiltroLineasN43(FiltroEstadoN43.EnPendientes).Cumple(uno));
        Assert.False(new FiltroLineasN43(FiltroEstadoN43.Contabilizadas).Cumple(uno));
        // El banco lleva el movimiento entero y la 555 la contrapartida.
        Assert.Equal(-120.50m, await SaldoAsync("5720001"));
        Assert.Equal(120.50m, await SaldoAsync("5550015"));
        Assert.Equal(-80m, await SaldoAsync("5550016"));
        foreach (var a in c.Asientos.Values)
        {
            var asiento = (await Motor.ObtenerAsync(a))!;
            Assert.Equal(asiento.TotalDebe, asiento.TotalHaber);
        }
    }

    [Fact]
    public async Task Al_ponerle_cuenta_se_regenera_su_asiento_con_el_mismo_numero_y_fecha_aunque_el_trimestre_este_cerrado()
    {
        var ids = await PrepararAsync([M(3, 2, 120.50m, true, "CARGO DESCONOCIDO", comun: "99")]);
        var c = await ContabilizarPendientesAsync(ids);
        var numero = c.Asientos[ids[0]];
        await TrimestreActivoAsync(4); // el 1T ya está cerrado

        var r = await Servicio.AsignarCuentaAsync("T01", ids, _identidades["6290001"], _actor);
        Assert.Equal(ids, r.Recontabilizar);
        var c2 = await Conciliacion.ContabilizarLineasAsync("T01", r.Recontabilizar, _actor);
        Assert.Empty(c2.Rechazadas);
        Assert.Equal(numero, c2.Asientos[ids[0]]);
        var asiento = (await Motor.ObtenerAsync(numero))!;
        Assert.Equal(new DateTime(2026, 3, 2), asiento.FechaContable);
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "6290001" && a.Debe.Valor == 120.50m);
        Assert.DoesNotContain(asiento.Apuntes, a => a.CodigoCuenta.StartsWith("555", StringComparison.Ordinal));
        Assert.Equal(0m, await SaldoAsync("5550015"));
        Assert.False((await LineaAsync(ids[0])).EnPendientes);
        // La 623 ya no es fiscal (contabilidad/asientos 2026-11-29 09:40): también se regenera en el trimestre cerrado.
        var r3 = await Servicio.AsignarCuentaAsync("T01", ids, _identidades["6230001"], _actor);
        var c3 = await Conciliacion.ContabilizarLineasAsync("T01", r3.Recontabilizar, _actor);
        Assert.Empty(c3.Rechazadas);
        Assert.Equal(numero, c3.Asientos[ids[0]]);
    }

    [Fact]
    public async Task Con_una_cuenta_fiscal_en_un_trimestre_cerrado_se_reclasifica_la_555_en_el_trimestre_activo()
    {
        var ids = await PrepararAsync([M(3, 2, 1500m, true, "CARGO DESCONOCIDO", comun: "99")]);
        var c = await ContabilizarPendientesAsync(ids);
        var numero = c.Asientos[ids[0]];
        await TrimestreActivoAsync(4);

        // A la 640 (fiscal, modelo 111): el asiento del banco no cambia y la reclasificación va al 1 de octubre.
        var r = await Servicio.AsignarCuentaAsync("T01", ids, _identidades["6400001"], _actor);
        var propuesta = Assert.Single(await Conciliacion.ProponerAsync("T01", r.Recontabilizar));
        Assert.True(propuesta.Reclasifica);
        var c2 = await Conciliacion.ContabilizarAsync([propuesta], _actor);
        Assert.Empty(c2.Rechazadas);
        var principal = (await Motor.ObtenerAsync(numero))!;
        Assert.Contains(principal.Apuntes, a => a.CodigoCuenta == "5550015");
        var reclas = (await Motor.ObtenerAsync(c2.Asientos[ids[0]]))!;
        Assert.NotEqual(numero, reclas.IdAsiento);
        Assert.Equal(new DateTime(2026, 10, 1), reclas.FechaContable);
        Assert.Contains(reclas.Apuntes, a => a.CodigoCuenta == "6400001" && a.Debe.Valor == 1500m);
        Assert.Contains(reclas.Apuntes, a => a.CodigoCuenta == "5550015" && a.Haber.Valor == 1500m);
        Assert.Equal(0m, await SaldoAsync("5550015"));
        Assert.Equal(-1500m, await SaldoAsync("5720001"));
        // La línea queda contabilizada (su asiento del banco sigue siendo el de la 555) y ya no está «En la 555».
        var l = await LineaAsync(ids[0]);
        Assert.Equal(numero, l.IdAsiento);
        Assert.False(l.EnPendientes);
        // Repetirlo no duplica la reclasificación, y actualizar textos no la toca.
        Assert.Empty((await Conciliacion.ContabilizarLineasAsync("T01", ids, _actor)).Rechazadas);
        Assert.Equal(1, await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(
            "SELECT COUNT(*) FROM Asientos WHERE CodigoProceso = ?", ServicioConciliacionN43.CodigoProcesoReclasificacion), CultureInfo.InvariantCulture)));
        Assert.Empty((await Conciliacion.ActualizarTextosAsync("T01", ids, _actor)).Rechazadas);

        // Si después la cuenta buena no es fiscal, se regenera el asiento del banco y sobra la reclasificación.
        var r2 = await Servicio.AsignarCuentaAsync("T01", ids, _identidades["6290001"], _actor);
        var c3 = await Conciliacion.ContabilizarLineasAsync("T01", r2.Recontabilizar, _actor);
        Assert.Empty(c3.Rechazadas);
        Assert.Equal(numero, c3.Asientos[ids[0]]);
        Assert.Equal(0, await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(
            "SELECT COUNT(*) FROM Asientos WHERE CodigoProceso = ?", ServicioConciliacionN43.CodigoProcesoReclasificacion), CultureInfo.InvariantCulture)));
        Assert.Equal(0m, await SaldoAsync("6400001"));
        Assert.Equal(1500m, await SaldoAsync("6290001"));
    }

    [Fact]
    public async Task Deshacer_una_linea_reclasificada_borra_tambien_la_reclasificacion()
    {
        var ids = await PrepararAsync([M(3, 2, 900m, true, "CARGO DESCONOCIDO", comun: "99")]);
        await ContabilizarPendientesAsync(ids);
        await TrimestreActivoAsync(4);
        var r = await Servicio.AsignarCuentaAsync("T01", ids, _identidades["6400001"], _actor);
        Assert.Empty((await Conciliacion.ContabilizarLineasAsync("T01", r.Recontabilizar, _actor)).Rechazadas);

        var d = await Conciliacion.DeshacerAsync("T01", ids, _actor, "prueba");
        Assert.Empty(d.Rechazadas);
        Assert.Equal(0, await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Asientos"), CultureInfo.InvariantCulture)));
        Assert.Equal(EstadoLineaN43.ConCuenta, (await LineaAsync(ids[0])).Estado);
    }

    [Fact]
    public async Task Reasignar_por_palabras_clave_da_cuenta_a_las_aparcadas_y_pide_regenerar_su_asiento()
    {
        var ids = await PrepararAsync([M(3, 2, 120.50m, true, "RECIBO LUZ FICTICIA", comun: "03")]);
        var c = await ContabilizarPendientesAsync(ids);
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO PalabrasClaveBancarias (IdSociedad, Entidad, Sentido, PalabraClave, PalabraClave2, IdIdentidadContable, Especial, Activa) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", "0049", "H", "RECIBO LUZ", null, _identidades["6280001"], null, true));

        var r = await new AsignadorCuentasN43(Bd).AsignarAsync(_ctx);
        Assert.Equal(ids, r.Recontabilizar);
        var c2 = await Conciliacion.ContabilizarLineasAsync("T01", r.Recontabilizar, _actor);
        Assert.Equal(c.Asientos[ids[0]], c2.Asientos[ids[0]]);
        Assert.Equal(120.50m, await SaldoAsync("6280001"));
        Assert.Equal(0m, await SaldoAsync("5550015"));
        Assert.Equal("6280001", (await LineaAsync(ids[0])).CuentaDestino);
    }

    [Fact]
    public async Task No_se_aparcan_las_remesas_ni_las_lineas_de_un_banco_sin_555()
    {
        var ids = await PrepararAsync([M(3, 2, 300m, false, "REMESA RECIBOS FICTICIA", comun: "99"), M(3, 3, 50m, true, "CARGO DESCONOCIDO", comun: "99")]);
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO PalabrasClaveBancarias (IdSociedad, Entidad, Sentido, PalabraClave, PalabraClave2, IdIdentidadContable, Especial, Activa) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", "0049", "D", "REMESA RECIBOS", null, null, ReglasPalabrasClave.EspecialRemesa, true));
        var a = await Servicio.AparcarEnPendientesAsync("T01", [ids[0]], _actor);
        Assert.Empty(a.Hechas);
        Assert.Contains("remesa", a.Rechazadas[ids[0]].Mensaje);

        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ConfiguracionesContablesCuentaBancaria SET IdIdentidadCuentaPuente = NULL"));
        var b = await Servicio.AparcarEnPendientesAsync("T01", [ids[1]], _actor);
        Assert.Empty(b.Hechas);
        Assert.Contains("555", b.Rechazadas[ids[1]].Mensaje);
        Assert.NotNull(b.Rechazadas[ids[1]].AccionCorrectora);
        Assert.Equal(0, await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ImputacionesLineaExtractoBancario"), CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task El_traspaso_admite_lineas_aparcadas_en_la_555_y_sustituye_su_asiento_con_el_mismo_numero()
    {
        // norma43/pantallas 2026-12-13 14:19: una línea aparcada en la 555 no cuenta como contabilizada.
        var ids = await PrepararAsync([M(4, 10, 2500m, true, "TRASPASO A CUENTA PROPIA")], [M(4, 10, 2500m, false, "TRASPASO DE CUENTA PROPIA")]);
        var c = await ContabilizarPendientesAsync(ids[0]);
        var numero = c.Asientos[ids[0]];
        var acciones = AccionesLineasN43.Evaluar([await LineaAsync(ids[0]), await LineaAsync(ids[1])]);
        Assert.Null(acciones.Traspaso);

        var r = await Servicio.TraspasoAsync("T01", ids[0], ids[1], _actor);
        Assert.Empty(r.Rechazadas);
        Assert.Equal([ids[0]], r.Recontabilizar);
        var c2 = await Conciliacion.ContabilizarLineasAsync("T01", ids, _actor);
        Assert.Empty(c2.Rechazadas);
        Assert.Equal(numero, c2.Asientos[ids[0]]);
        Assert.Equal(0m, await SaldoAsync("5550015"));
        Assert.Equal(0m, await SaldoAsync(ServicioLineasN43.CuentaPuentePredeterminada));
        foreach (var a in c2.Asientos.Values)
        {
            var asiento = (await Motor.ObtenerAsync(a))!;
            Assert.Equal(asiento.TotalDebe, asiento.TotalHaber);
        }
    }

    [Fact]
    public async Task El_traspaso_sigue_rechazando_una_linea_contabilizada_con_su_cuenta()
    {
        var ids = await PrepararAsync([M(4, 10, 2500m, true, "TRASPASO A CUENTA PROPIA")], [M(4, 10, 2500m, false, "TRASPASO DE CUENTA PROPIA")]);
        Assert.Empty((await Servicio.AsignarCuentaAsync("T01", [ids[0]], _identidades["6290001"], _actor)).Rechazadas);
        Assert.Empty((await Conciliacion.ContabilizarLineasAsync("T01", [ids[0]], _actor)).Rechazadas);
        Assert.NotNull(AccionesLineasN43.Evaluar([await LineaAsync(ids[0]), await LineaAsync(ids[1])]).Traspaso);
        var r = await Servicio.TraspasoAsync("T01", ids[0], ids[1], _actor);
        Assert.NotEmpty(r.Rechazadas);
        Assert.Equal("6290001", (await LineaAsync(ids[0])).CuentaDestino);
    }

    [Fact]
    public async Task El_traspaso_va_a_la_5729999_aunque_los_bancos_tengan_su_555_de_pendientes()
    {
        var ids = await PrepararAsync([M(4, 10, 2500m, true, "TRASPASO A CUENTA PROPIA")], [M(4, 10, 2500m, false, "TRASPASO DE CUENTA PROPIA")]);
        var r = await Servicio.TraspasoAsync("T01", ids[0], ids[1], _actor);
        Assert.Empty(r.Rechazadas);
        foreach (var id in ids) Assert.Equal(ServicioLineasN43.CuentaPuentePredeterminada, (await LineaAsync(id)).CuentaDestino);
        Assert.Empty((await Conciliacion.ContabilizarLineasAsync("T01", ids, _actor)).Rechazadas);
        Assert.Equal(0m, await SaldoAsync(ServicioLineasN43.CuentaPuentePredeterminada));
    }

    [Fact]
    public async Task Desde_el_Mayor_la_555_de_una_linea_pasa_a_otra_cuenta_no_fiscal_en_un_trimestre_cerrado_y_la_linea_la_sigue()
    {
        var ids = await PrepararAsync([M(3, 2, 75m, true, "CARGO DESCONOCIDO", comun: "99")]);
        var c = await ContabilizarPendientesAsync(ids);
        await TrimestreActivoAsync(4);
        var motor = new MotorAsientosAccess(Bd, origenes: [new OrigenAsientoN43()]);
        var apunte = (await motor.ObtenerAsync(c.Asientos[ids[0]]))!.Apuntes.Single(a => a.CodigoCuenta == "5550015").IdApunte;

        // A una cuenta fiscal, no: la reclasificación se hace desde Líneas N43 con «Asignar cuenta…».
        Assert.False((await motor.CambiarCuentaApuntesAsync(_ctx, [apunte], "6400001", _actor, "prueba")).EsCorrecto);
        var r = await motor.CambiarCuentaApuntesAsync(_ctx, [apunte], "6290001", _actor, "prueba");
        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        var l = await LineaAsync(ids[0]);
        Assert.Equal(("6290001", ServicioLineasN43.OrigenManual), (l.CuentaDestino, l.Destinos[0].Origen));
        Assert.False(l.EnPendientes);
        // Ya no está aparcada: reasignar por palabras clave no la toca.
        Assert.Empty((await new AsignadorCuentasN43(Bd).AsignarAsync(_ctx)).Recontabilizar);
    }
}
