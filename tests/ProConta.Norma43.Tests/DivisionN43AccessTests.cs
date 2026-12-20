using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Plantillas;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Bancos;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;
using ProConta.Norma43.Remesas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Norma43.Tests;

/// <summary>
/// «Dividir línea…» de Líneas N43 (norma43/dividir-linea) contra una copia de pruebas con datos inventados: un cargo de Amazon de 100 € se divide en dos
/// partes con sus notas; la línea del banco va a la 555 de divisiones (creada la primera vez si el banco no la tiene), las partes quedan sin cuenta en la
/// cuenta ficticia de divisiones del banco y, contabilizado todo, la 555 queda a cero. «Deshacer división» lo deja como estaba.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Norma43")]
public sealed class DivisionN43AccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private readonly Dictionary<string, int> _identidades = [];
    private int _banco;

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ServicioRemesasN43 Remesas => new(Bd);
    private ConsultaLineasN43 Consulta => new(Bd);

    private async Task<LineaN43> LineaAsync(int id) => Assert.Single(await Consulta.LineasAsync("T01", null, [id]));

    /// <summary>Sociedad T01 con su banco (sin 555 de divisiones) y un extracto con un cargo de Amazon de 100 € y otro de 30 €.</summary>
    private async Task<int[]> PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var catalogo = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("5720001", "Banco uno ficticio"), ("5550001", "Pendientes banco uno"), ("6290001", "Material oficina"), ("6290002", "Libros") })
        {
            var c = await catalogo.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
        _banco = await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, EntidadOriginal, Oficina, Cuenta, Divisa, Nombre, Activa) VALUES (?, ?, ?, ?, ?, ?, ?)",
                "T01", "0049", "1500", "0012345678", "EUR", "Banco uno ficticio", true);
            var id = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, FechaDesde) VALUES (?, ?, ?)",
                id, _identidades["5720001"], new DateTime(2000, 1, 1));
            return id;
        });
        var movs = new[]
        {
            new Mov(new DateTime(2026, 7, 10), 100m, true, "AMAZON EU SARL COMPRA"),
            new Mov(new DateTime(2026, 7, 11), 30m, true, "AMAZON EU SARL COMPRA"),
        };
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", movs.Min(m => m.Fecha), movs.Max(m => m.Fecha), 2000m, "EMPRESA FICTICIA", movs).Bytes();
        var r = await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, "uno.n43", null, _actor);
        Assert.Equal(VeredictoImportacion.Importable, r.Veredicto);
        return (await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdLineaExtractoBancario FROM LineasExtractoBancario ORDER BY OrdinalMovimiento", f => f.Entero("IdLineaExtractoBancario")))).ToArray();
    }

    private async Task<decimal> SaldoAsync(string cuenta) => await Bd.EjecutarAsync(async s =>
    {
        var v = await s.EscalarAsync("SELECT SUM(IIF(ImporteDebe IS NULL, 0, ImporteDebe)) - SUM(IIF(ImporteHaber IS NULL, 0, ImporteHaber)) FROM Apuntes WHERE CuentaContable = ?", cuenta);
        return v is null or DBNull ? 0m : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
    });

    [Fact]
    public async Task Un_cargo_se_divide_en_partes_con_notas_contra_la_555_de_divisiones_que_queda_a_cero()
    {
        var ids = await PrepararAsync();

        // Que no cuadre no se graba (ni se crea la 555).
        var mal = await Remesas.DividirAsync("T01", ids[0], [new(60m, "Uno"), new(30m, "Dos")], _actor);
        Assert.Equal("Division.NoCuadra", mal.Error?.Codigo);

        var r = await Remesas.DividirAsync("T01", ids[0], [new(60m, "Proveedor uno · libros"), new(40m, "  Proveedor dos  ")], _actor);
        Assert.True(r.Hecho, r.Error?.TextoOperador());
        Assert.Equal(2, r.Recibos.Count);

        // El banco tenía la 555 de divisiones vacía: se crea la siguiente 555 libre y se guarda en su configuración.
        var division = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            "SELECT cc.Codigo FROM ConfiguracionesContablesCuentaBancaria AS cfg INNER JOIN CuentasContables AS cc ON cfg.IdIdentidadSplit = cc.IdIdentidadContable " +
            "WHERE cfg.IdCuentaBancaria = ? AND cc.IdSociedadEjercicio = ?", f => f.Texto("Codigo"), _banco, 9001));
        Assert.Equal("5550002", division?.Trim());

        var origen = await LineaAsync(ids[0]);
        Assert.True(origen.Explotada);
        Assert.Equal((division!.Trim(), ServicioRemesasN43.OrigenDivision), (origen.CuentaDestino, Assert.Single(origen.Destinos).Origen));
        Assert.Null(AccionesLineasN43.Evaluar([origen]).DeshacerDivision);
        Assert.Equal("Division.YaDesglosada", ServicioRemesasN43.BloqueoDivision(origen)?.Codigo);

        var partes = (await Consulta.LineasAsync("T01", null, r.Recibos)).OrderBy(l => l.Id).ToList();
        Assert.All(partes, p => Assert.Equal((ids[0], "D", division.Trim(), "AMAZON EU SARL COMPRA"), (p.IdLineaOrigen!.Value, p.Sentido, p.CuentaOrigen, p.Concepto)));
        Assert.Equal([60m, 40m], partes.Select(p => p.Importe));
        Assert.Equal(["Proveedor uno · libros", "Proveedor dos"], partes.Select(p => p.Notas));
        Assert.All(partes, p => Assert.Empty(p.Destinos));
        Assert.Equal("Division.EsParte", ServicioRemesasN43.BloqueoDivision(partes[0])?.Codigo);
        Assert.Equal(ServicioRemesasN43.FormatoDivision, await Bd.EjecutarAsync(s => s.EscalarAsync(
            "SELECT lo.Formato FROM ExtractosBancarios AS e INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria WHERE e.IdLineaExtractoOrigen = ?", ids[0])));

        // Cada parte a su cuenta y todo contabilizado: el banco baja 100, cada gasto sube lo suyo y la 555 de divisiones queda a cero.
        var lineas = new ServicioLineasN43(Bd);
        Assert.Empty((await lineas.AsignarCuentaAsync("T01", [partes[0].Id], _identidades["6290002"], _actor)).Rechazadas);
        Assert.Empty((await lineas.AsignarCuentaAsync("T01", [partes[1].Id], _identidades["6290001"], _actor)).Rechazadas);
        var conciliacion = new ServicioConciliacionN43(Bd, new MotorAsientosAccess(Bd), new ServicioPlantillasAsiento(Bd));
        var c = await conciliacion.ContabilizarLineasAsync("T01", [ids[0], .. r.Recibos], _actor);
        Assert.Empty(c.Rechazadas);
        Assert.Equal(0m, await SaldoAsync(division.Trim()));
        Assert.Equal(-100m, await SaldoAsync("5720001"));
        Assert.Equal(60m, await SaldoAsync("6290002"));
        Assert.Equal(40m, await SaldoAsync("6290001"));

        // Contabilizado el movimiento del banco (y sus partes) no se deshace: lo primero que se comprueba es el asiento del movimiento.
        Assert.Equal("Division.OrigenContabilizado",(await Remesas.DeshacerAsync("T01", ids[0], _actor)).Error?.Codigo);
    }

    [Fact]
    public async Task Deshacer_la_division_deja_el_movimiento_entero_y_la_segunda_division_usa_la_misma_555_y_la_misma_cuenta_ficticia()
    {
        var ids = await PrepararAsync();
        var r = await Remesas.DividirAsync("T01", ids[0], [new(50m, null), new(25m, "B"), new(25m, "C")], _actor);
        Assert.True(r.Hecho, r.Error?.TextoOperador());

        var u = await Remesas.DeshacerAsync("T01", ids[0], _actor);
        Assert.True(u.Hecho, u.Error?.TextoOperador());
        var deshecha = await LineaAsync(ids[0]);
        Assert.False(deshecha.Explotada);
        Assert.Empty(deshecha.Destinos);
        Assert.Empty(await Consulta.LineasAsync("T01", null, r.Recibos));
        Assert.Null(ServicioRemesasN43.BloqueoDivision(deshecha));

        var otra = await Remesas.DividirAsync("T01", ids[1], [new(10m, "X"), new(20m, "Y")], _actor);
        Assert.True(otra.Hecho, otra.Error?.TextoOperador());
        var cuentas = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT Cuenta FROM CuentasBancarias WHERE IdSociedad = ? ORDER BY IdCuentaBancaria", f => f.Texto("Cuenta")!.Trim(), "T01"));
        Assert.Equal(["0012345678", ServicioRemesasN43.CuentaDivisionesDe("0012345678")], cuentas);
        Assert.Equal(1, await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(
            "SELECT COUNT(*) FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo LIKE '555%' AND Codigo <> '5550001'", 9001), CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task La_555_de_divisiones_se_elige_en_la_ficha_del_banco_y_la_division_la_usa()
    {
        await PrepararAsync();
        var alta = await new CatalogoCuentasAccess(Bd).AltaAsync(_ctx, new AltaCuenta("5550045", "Split banco uno"));
        Assert.True(alta.EsCorrecto, alta.Error?.ToString());
        var servicio = new MantenimientoCuentasBancarias(Bd);
        var g = await servicio.GuardarAsync(new DatosCuentaBancaria(_banco, "Banco uno ficticio", null, "0049", "1500", "0012345678", "EUR", true, "5720001", null)
            { GuardarDivisiones = true, Cuenta555Divisiones = "5550045" }, _ctx);
        Assert.True(g.EsCorrecto, g.Error?.ToString());
        var ficha = await servicio.FichaAsync(_ctx, _banco);
        Assert.Equal(("5550045", true), (ficha!.CodigoDivisiones?.Trim(), ficha.CuentaDivisionesEnEjercicio));

        // Guardar sin tocarla (como las pruebas y pantallas de antes) no la quita.
        g = await servicio.GuardarAsync(new DatosCuentaBancaria(_banco, "Banco uno", null, "0049", "1500", "0012345678", "EUR", true, "5720001", null), _ctx);
        Assert.True(g.EsCorrecto, g.Error?.ToString());
        Assert.Equal("5550045", (await servicio.FichaAsync(_ctx, _banco))!.CodigoDivisiones?.Trim());

        var ids = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdLineaExtractoBancario FROM LineasExtractoBancario ORDER BY OrdinalMovimiento", f => f.Entero("IdLineaExtractoBancario")));
        var r = await Remesas.DividirAsync("T01", ids[0], [new(70m, "A"), new(30m, "B")], _actor);
        Assert.True(r.Hecho, r.Error?.TextoOperador());
        Assert.Equal("5550045", (await LineaAsync(ids[0])).CuentaDestino);
        Assert.All(await Consulta.LineasAsync("T01", null, r.Recibos), p => Assert.Equal("5550045", p.CuentaOrigen));
    }
}
