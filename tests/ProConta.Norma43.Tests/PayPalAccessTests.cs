using ProConta.Datos.Esquema.Migraciones;
using ProConta.Mantenimiento;
using ProConta.Norma43.PayPal;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Pruebas.Access;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Integración con PayPal, entrega 1 (norma43/integracion-con-paypal) contra una copia de pruebas con datos inventados: la migración, la
/// conexión con el Secret cifrado y la descarga idempotente a MovimientosPayPal.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Norma43")]
public sealed class PayPalAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoMantenimiento _c = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("Pruebas"));
    private static readonly DateTime Ahora = new(2026, 2, 20, 9, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _copia.Dispose();

    private static IReadOnlyList<MovimientoPayPal> Leer(params string[] transacciones) =>
        LectorTransaccionesPayPal.LeerPagina(PayPalTests.Pagina(1, transacciones)).Movimientos;

    [Fact]
    public async Task La_migracion_crea_las_tablas_y_repetirla_no_cambia_nada()
    {
        var bd = _copia.Bd();
        var esquema = await bd.EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        Assert.True(esquema.ExisteTabla("ConexionesPayPal") && esquema.ExisteTabla("MovimientosPayPal"));
        Assert.True(esquema.ExisteColumna("MovimientosPayPal", "JsonBruto") && esquema.ExisteColumna("MovimientosPayPal", "ImporteEur"));
        foreach (var paso in MigracionesPayPal.MovimientosPayPal.Pasos)
            Assert.True(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        Assert.Contains(MigracionesPayPal.MovimientosPayPal, CatalogoMigraciones.Todas);
    }

    [Fact]
    public async Task La_conexion_guarda_el_Secret_cifrado_y_la_prueba_usa_las_claves_guardadas()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        var cliente = new PayPalTests.ClienteFalso();
        var p = new ProveedorConexionPayPal(bd, new ServicioPayPal(bd, cliente, () => Ahora));
        var r = Assert.Single(await p.ListarAsync(_c));
        Assert.True(r.EsNuevo);
        Assert.Equal(new DateTime(2026, 1, 1), r["DescargarDesde"]);

        // Sin claves, probar dice qué falta y dónde se pone.
        var sin = await p.EjecutarAsync("probar", r, _c);
        Assert.Equal("PayPal.SinConexion", sin.Error!.Codigo);
        Assert.Contains("Integraciones", sin.Error.AccionCorrectora);

        r["ClienteId"] = "CLIENTE-FICTICIO";
        r["Secreto"] = "secreto-ficticio";
        r["FormasPagoEmpresa"] = "Cuenta bancaria; tarjeta de empresa";
        Assert.Empty(p.Validar(r));
        var guardado = (await p.GuardarAsync(r, _c)).Valor!;
        Assert.Equal((null, "Sí", "Cuenta bancaria; tarjeta de empresa"), (guardado["Secreto"], guardado["EstadoSecreto"], guardado["FormasPagoEmpresa"]));
        var enBd = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT SecretoProtegido FROM ConexionesPayPal WHERE IdSociedad = ?", f => f.Texto("SecretoProtegido"), "T01"));
        Assert.DoesNotContain("secreto-ficticio", enBd);

        // Volver a guardar sin escribir el Secret lo conserva.
        await p.GuardarAsync(guardado, _c);
        var ok = await p.EjecutarAsync("probar", guardado, _c);
        Assert.True(ok.EsCorrecto, ok.Error?.ToString());
        Assert.StartsWith("Conexión correcta", ok.Valor.Mensaje);
        Assert.Equal(("CLIENTE-FICTICIO", "secreto-ficticio"), cliente.Credenciales);
        var (desde, hasta, _) = Assert.Single(cliente.Peticiones);
        Assert.Equal(TimeSpan.FromDays(1), hasta - desde);

        cliente.ErrorBusqueda = new Error("PayPal.SinPermisoBusqueda", "PayPal acepta las claves, pero no deja consultar los movimientos.");
        Assert.Equal("PayPal.SinPermisoBusqueda", (await p.EjecutarAsync("probar", guardado, _c)).Error!.Codigo);
        Assert.Equal(0, await bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM MovimientosPayPal"))));
    }

    [Fact]
    public async Task Guardar_dos_veces_no_duplica_actualiza_lo_que_cambia_y_pone_el_importe_en_euros()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        await DatosSinteticos.SociedadAsync(bd, "T02", "Otra sociedad sintética");
        var servicio = new ServicioPayPal(bd, new PayPalTests.ClienteFalso(), () => Ahora);
        var primera = Leer(
            PayPalTests.Transaccion("A1", "2026-02-01T10:00:00+0000", "T0003", "-24.19"),
            PayPalTests.Transaccion("A2", "2026-02-02T10:00:00+0000", "T0300", "24.19", referencia: "A1", banco: "1000000000001"),
            PayPalTests.Transaccion("U1", "2026-02-03T10:00:00+0000", "T0003", "-67.72", "USD", estado: "P"),
            PayPalTests.Transaccion("C1", "2026-02-03T10:00:00+0000", "T0200", "67.72", "USD", referencia: "U1"),
            PayPalTests.Transaccion("C2", "2026-02-03T10:00:00+0000", "T0200", "-58.40", "EUR", referencia: "U1"));
        Assert.Equal(new ResumenGuardadoPayPal(5, 0, 0), await servicio.GuardarAsync("T01", primera));
        Assert.Equal(new ResumenGuardadoPayPal(0, 0, 5), await servicio.GuardarAsync("T01", primera));
        // Otra sociedad puede tener la misma transacción (es su propia cuenta PayPal).
        Assert.Equal(new ResumenGuardadoPayPal(1, 0, 0), await servicio.GuardarAsync("T02", [primera[0]]));

        var movimientos = await servicio.MovimientosAsync("T01");
        Assert.Equal(5, movimientos.Count);
        Assert.Equal(-58.40m, movimientos.Single(m => m.IdTransaccion == "U1").ImporteEur);
        Assert.Null(movimientos.Single(m => m.IdTransaccion == "C1").ImporteEur);
        Assert.Equal(-24.19m, movimientos.Single(m => m.IdTransaccion == "A1").ImporteEur);
        Assert.Equal("1000000000001", movimientos.Single(m => m.IdTransaccion == "A2").ReferenciaBanco);

        // El pago pendiente se completa: se actualiza, sin duplicarse, y conserva el importe en euros.
        var segunda = Leer(PayPalTests.Transaccion("U1", "2026-02-03T10:00:00+0000", "T0003", "-67.72", "USD", estado: "S"),
            PayPalTests.Transaccion("A3", "2026-02-10T10:00:00+0000", "T0006", "-9.99"));
        Assert.Equal(new ResumenGuardadoPayPal(1, 1, 0), await servicio.GuardarAsync("T01", segunda));
        movimientos = await servicio.MovimientosAsync("T01");
        Assert.Equal(6, movimientos.Count);
        Assert.Equal(("S", -58.40m), (movimientos.Single(m => m.IdTransaccion == "U1").Estado, movimientos.Single(m => m.IdTransaccion == "U1").ImporteEur));
        Assert.Equal("A3", movimientos[0].IdTransaccion); // del más reciente al más antiguo
    }

    [Fact]
    public async Task Descargar_sigue_desde_el_ultimo_movimiento_y_lo_apunta_en_la_conexion()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        var cliente = new PayPalTests.ClienteFalso
        {
            Responder = (desde, _) => desde.Month == 1
                ? new([.. Leer(PayPalTests.Transaccion("E1", "2026-01-20T10:00:00+0000", "T0003", "-10.00"))], 1)
                : new([.. Leer(PayPalTests.Transaccion("F1", "2026-02-12T10:00:00+0000", "T0003", "-20.00"))], 1),
        };
        var servicio = new ServicioPayPal(bd, cliente, () => Ahora);
        var p = new ProveedorConexionPayPal(bd, servicio);

        var sinClaves = await servicio.DescargarAsync("T01", new Actor("Pruebas"));
        Assert.Equal("PayPal.SinConexion", sinClaves.Error!.Codigo);

        var r = Assert.Single(await p.ListarAsync(_c));
        r["ClienteId"] = "CLIENTE-FICTICIO";
        r["Secreto"] = "secreto-ficticio";
        await p.GuardarAsync(r, _c);

        var d = await servicio.DescargarAsync("T01", new Actor("Pruebas"));
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.Equal((new DateTime(2026, 1, 1), 2, 2), (d.Valor.Desde, d.Valor.Descargados, d.Valor.Guardado.Nuevos));
        // Desde el 1/1 en hora de Madrid (31/12 a las 23:00 UTC) hasta ahora, en dos tramos.
        Assert.Equal(new DateTime(2025, 12, 31, 23, 0, 0), cliente.Peticiones[0].Desde);
        Assert.Equal(2, cliente.Peticiones.Count);
        var conexion = Assert.Single(await p.ListarAsync(_c));
        Assert.StartsWith("20/02/2026 10:00 · Pruebas · del 01/01/2026 al 20/02/2026: 2 movimientos, 2 nuevos", conexion.Texto("UltimaDescarga"));

        // La siguiente empieza 3 días antes del último movimiento guardado (12/02), para recoger cambios de estado, y no duplica.
        cliente.Peticiones.Clear();
        var otra = await servicio.DescargarAsync("T01", new Actor("Pruebas"));
        Assert.Equal((new DateTime(2026, 2, 9), 0), (otra.Valor.Desde, otra.Valor.Guardado.Nuevos));
        Assert.Equal(new DateTime(2026, 2, 8, 23, 0, 0), Assert.Single(cliente.Peticiones).Desde);
        Assert.Equal(2, (await servicio.MovimientosAsync("T01")).Count);
    }
}
