using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Balances;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Mayor;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Mayor de todas las subcuentas contra Access (informes/informe-gestoria/mayor-en-excel): el saldo final de cada subcuenta es el del Mayor y el de
/// sumas y saldos con las mismas fechas, el Debe y el Haber cuadran y el cierre no entra.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class MayorCompletoAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _e2025 = new("S01", 9201, 2025);
    private readonly Actor _actor = new("operador.prueba");

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private static readonly string[] Subcuentas = ["1000000", "5720001", "4300001", "7000001", "4770021"];

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "S01", "Sociedad sintética del mayor");
        await DatosSinteticos.EjercicioAsync(Bd, 9201, "S01", 2025);
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("1000000", "Capital"), ("5720001", "Banco sintético"), ("4300001", "Cliente sintético"), ("7000001", "Ventas"), ("4770021", "IVA repercutido 21") })
            Assert.True((await cuentas.AltaAsync(_e2025, new AltaCuenta(codigo, nombre))).EsCorrecto);
        var motor = new MotorAsientosAccess(Bd);
        async Task Asiento(DateTime fecha, string texto, TipoAsiento tipo, params Apunte[] apuntes)
        {
            var a = new Asiento(_e2025, fecha, texto) { Tipo = tipo };
            a.Apuntes.AddRange(apuntes);
            var r = await motor.GuardarManualAsync(a, _actor);
            Assert.True(r.EsCorrecto, r.Error?.ToString());
        }
        await Asiento(new(2025, 1, 1), "Apertura", TipoAsiento.Apertura, Apunte.AlDebe("5720001", 1000m), Apunte.AlHaber("1000000", 1000m));
        await Asiento(new(2025, 2, 15), "Factura 1", TipoAsiento.Ordinario, Apunte.AlDebe("4300001", 1210m), Apunte.AlHaber("7000001", 1000m), Apunte.AlHaber("4770021", 210m));
        await Asiento(new(2025, 3, 31), "Cobro 1", TipoAsiento.Ordinario, Apunte.AlDebe("5720001", 1210m), Apunte.AlHaber("4300001", 1210m));
        await Asiento(new(2025, 6, 10), "Factura 2", TipoAsiento.Ordinario, Apunte.AlDebe("4300001", 605m), Apunte.AlHaber("7000001", 500m), Apunte.AlHaber("4770021", 105m));
        await Asiento(new(2025, 12, 31), "Cierre", TipoAsiento.Cierre,
            Apunte.AlHaber("5720001", 2210m), Apunte.AlHaber("4300001", 605m), Apunte.AlDebe("1000000", 1000m), Apunte.AlDebe("7000001", 1500m), Apunte.AlDebe("4770021", 315m));
    }

    [Fact]
    public async Task El_saldo_de_cada_subcuenta_es_el_del_Mayor_y_el_de_sumas_y_saldos()
    {
        await PrepararAsync();
        var generador = new GeneradorMayorCompleto(Bd);
        var mayor = await new FuenteMayorAccess(Bd).ApuntesAsync(
            new SolicitudMayor(Subcuentas, Subcuentas.ToHashSet(StringComparer.Ordinal), [new EjercicioMayor(9201, 2025, false)]));
        foreach (var hasta in new[] { new DateTime(2025, 3, 31), new DateTime(2025, 6, 30), new DateTime(2025, 12, 31) })
        {
            var r = await generador.GenerarAsync(_e2025, "S", new ParametrosMayorCompleto(new(2025, 1, 1), hasta));
            var sys = await new GeneradorSumasYSaldos(Bd).GenerarAsync(_e2025, "S", new ParametrosSumasYSaldos(new(2025, 1, 1), hasta, [NivelSumasYSaldos.Subcuenta]));
            Assert.Equal(r.TotalSaldoAnterior + r.TotalDebe, r.TotalHaber);
            Assert.Equal(r.TotalSaldoDeudor, r.TotalSaldoAcreedor);
            Assert.Equal(sys.TotalDebe, r.TotalDebe + r.Subcuentas.Sum(s => Math.Max(s.SaldoAnterior, 0m)));
            foreach (var cuenta in Subcuentas)
            {
                var delMayor = mayor.Apuntes.Where(a => a.Cuenta == cuenta && a.Fecha <= hasta).Sum(a => a.Debe - a.Haber);
                var s = r.Subcuentas.SingleOrDefault(x => x.Codigo == cuenta);
                Assert.Equal(delMayor, s?.SaldoFinal ?? 0m);
                var fila = sys.Filas.SingleOrDefault(f => f.Cuenta == cuenta);
                Assert.Equal(fila is null ? 0m : fila.SaldoDeudor - fila.SaldoAcreedor, s?.SaldoFinal ?? 0m);
            }
        }
        var anio = await generador.GenerarAsync(_e2025, "S", new ParametrosMayorCompleto(new(2025, 1, 1), new(2025, 12, 31)));
        Assert.Equal("Banco sintético", anio.Subcuentas.Single(s => s.Codigo == "5720001").Nombre);
        Assert.Equal(1000m, anio.Subcuentas.Single(s => s.Codigo == "5720001").SaldoAnterior);
        Assert.Equal("7000001", anio.Subcuentas.Single(s => s.Codigo == "4300001").Movimientos[0].Contrapartida);
    }
}
