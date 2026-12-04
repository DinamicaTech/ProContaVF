using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.ListaAsientos;
using ProConta.Contabilidad.Plantillas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>«Anular…» de la pantalla Asientos y del Diario (contabilidad/pantalla-de-asientos 2026-12-04 10:57): plantilla «Anular asiento».</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class AnulacionAsientoAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2025);
    private readonly Actor _actor = new("operador.prueba");

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private MotorAsientosAccess Motor() => new(Bd);
    private AnulacionAsiento Anulacion() => new(new ServicioPlantillasAsiento(Bd), Motor());

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2025);
        foreach (var (codigo, nombre) in new[] { ("6220001", "Reparaciones sintéticas"), ("4720001", "IVA soportado sintético"), ("5720001", "Banco sintético") })
            Assert.True((await new CatalogoCuentasAccess(Bd).AltaAsync(_ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);
    }

    [Fact]
    public async Task Anular_graba_el_inverso_cuadrado_y_con_la_fecha_y_el_motivo_pedidos()
    {
        await PrepararAsync();
        var a = new Asiento(_ctx, new DateTime(2025, 2, 10), "Reparación sintética");
        a.Apuntes.AddRange([Apunte.AlDebe("6220001", 100m, "Reparación"), Apunte.AlDebe("4720001", 21m, "IVA"), Apunte.AlHaber("5720001", 121m, "Pago")]);
        var origen = await Motor().GuardarManualAsync(a, _actor);
        Assert.True(origen.EsCorrecto, string.Join(" | ", origen.Errores));

        var r = await Anulacion().AnularAsync(origen.Valor.IdAsiento, new DateTime(2025, 3, 31), "Duplicado por error", _actor);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores));
        Assert.NotEqual(origen.Valor.IdAsiento, r.Valor);

        var anulado = (await Motor().ObtenerAsync(r.Valor))!;
        Assert.Equal(new DateTime(2025, 3, 31), anulado.FechaContable);
        Assert.Equal(anulado.Apuntes.Sum(x => x.Debe.Valor), anulado.Apuntes.Sum(x => x.Haber.Valor));          // Debe = Haber
        // Es el inverso: cada cuenta con el Debe y el Haber cambiados, y la suma de los dos asientos deja cada cuenta a cero.
        var saldos = origen.Valor.Apuntes.Concat(anulado.Apuntes).GroupBy(x => x.CodigoCuenta).ToDictionary(g => g.Key, g => g.Sum(x => x.Debe.Valor - x.Haber.Valor));
        Assert.Equal(3, saldos.Count);
        Assert.All(saldos.Values, s => Assert.Equal(0m, s));
        Assert.Equal(121m, anulado.Apuntes.Single(x => x.CodigoCuenta == "5720001").Debe.Valor);

        // Queda relacionado con el anulado, con el motivo.
        var motivos = await Bd.EjecutarAsync(async s => (await s.ConsultarAsync(
            "SELECT Motivo FROM RelacionesAsientos WHERE IdAsientoOrigen = ? AND IdAsientoDestino = ?", f => f.Texto("Motivo") ?? "", origen.Valor.IdAsiento, r.Valor)).ToList());
        Assert.Contains(motivos, m => m.Contains("Duplicado por error"));
    }

    [Fact]
    public async Task Un_asiento_automatico_no_se_anula()
    {
        await PrepararAsync();
        var a = new Asiento(_ctx, new DateTime(2025, 2, 10), "Factura sintética");
        a.Apuntes.AddRange([Apunte.AlDebe("6220001", 100m), Apunte.AlHaber("5720001", 100m)]);
        var lote = await Motor().ReemplazarLoteAsync(_ctx, new IdentidadLote("compras/factura-compra", "CONTABILIZAR_FACTURA", "1"), [a], _actor, "Contabilizar");
        Assert.True(lote.EsCorrecto, string.Join(" | ", lote.Errores));

        var r = await Anulacion().AnularAsync(lote.Valor.Single(), new DateTime(2025, 3, 31), "Prueba", _actor);
        Assert.False(r.EsCorrecto);
        Assert.Equal(1, await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Asientos"))));
    }
}
