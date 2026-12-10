using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Mayor.Numeracion;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Numeración automática de facturas sobre la BD (contabilidad/mayor 2026-12-10): lectura de las 40, 41 y 43, grabado con la marca de
/// origen, respeto de lo puesto o borrado a mano y repaso automático al guardar un asiento.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class NumeracionFacturasAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly IBaseDatos _bd;
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2025);
    private readonly Actor _actor = new("operador.prueba");

    public NumeracionFacturasAccessTests() => _bd = _copia.Bd();

    public void Dispose() => _copia.Dispose();

    private MotorAsientosAccess Motor() => new(_bd);
    private ServicioNumeracionFacturas Servicio() => new(new FuenteNumeracionAccess(_bd), Motor());

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(_bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(_bd, 9001, "T01", 2025);
        foreach (var (codigo, nombre) in new[] { ("6290001", "Servicios sintéticos"), ("4000001", "Proveedor sintético"), ("5720001", "Banco sintético") })
            Assert.True((await new CatalogoCuentasAccess(_bd).AltaAsync(_ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);
    }

    private async Task<int> FacturaAsync(string fecha, decimal importe, string numero)
    {
        var a = new Asiento(_ctx, DateTime.Parse(fecha), $"Fact: {numero}");
        var haber = Apunte.AlHaber("4000001", importe, $"Fact: {numero}");
        haber.NumeroDocumento = numero;
        a.Apuntes.AddRange([Apunte.AlDebe("6290001", importe, "Servicio"), haber]);
        var r = await Motor().GuardarManualAsync(a, _actor);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores));
        return r.Valor.IdAsiento;
    }

    private async Task<int> PagoAsync(string fecha, decimal importe)
    {
        var a = new Asiento(_ctx, DateTime.Parse(fecha), "Pago desde BANCO SINTÉTICO");
        a.Apuntes.AddRange([Apunte.AlDebe("4000001", importe, "Pago desde BANCO SINTÉTICO"), Apunte.AlHaber("5720001", importe, "Pago desde BANCO SINTÉTICO")]);
        var r = await Motor().GuardarManualAsync(a, _actor);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores));
        return r.Valor.Apuntes.Single(x => x.CodigoCuenta == "4000001").IdApunte;
    }

    private Task<(string? Numero, int? Origen)> LeerAsync(int idApunte) => _bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
        "SELECT NumeroDocumento, OrigenNumeroDocumento FROM Apuntes WHERE IdApunte = ?", f => (f.Texto("NumeroDocumento"), f.EnteroNulo("OrigenNumeroDocumento")), idApunte));

    [Fact]
    public async Task Propone_y_graba_con_la_marca_automatica_y_repetirlo_no_cambia_nada()
    {
        await PrepararAsync();
        await FacturaAsync("2025-03-01", 121m, "A-100");
        await FacturaAsync("2025-03-02", 60.50m, "A-101");
        var pago1 = await PagoAsync("2025-03-05", 121m);
        var pago2 = await PagoAsync("2025-03-06", 60.50m);

        var p = await Servicio().ProponerAsync("T01", 2025);
        Assert.Equal(2, p.Numeros.Count);
        var r = await Servicio().GrabarAsync(p, _actor);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores));
        Assert.Equal(2, r.Valor);
        Assert.Equal(("A-100", (int?)OrigenesNumeroDocumento.Automatico), await LeerAsync(pago1));
        Assert.Equal(("A-101", (int?)OrigenesNumeroDocumento.Automatico), await LeerAsync(pago2));

        Assert.Empty((await Servicio().ProponerAsync("T01", 2025)).Numeros);
    }

    [Fact]
    public async Task Lo_que_el_operador_borro_a_mano_no_se_vuelve_a_rellenar()
    {
        await PrepararAsync();
        await FacturaAsync("2025-03-01", 121m, "A-100");
        var pago = await PagoAsync("2025-03-05", 121m);
        var vacio = await Motor().AsignarNumeroDocumentoAsync([pago], "", _actor, "No es de esa factura");
        Assert.True(vacio.EsCorrecto, string.Join(" | ", vacio.Errores));
        Assert.Equal((int?)OrigenesNumeroDocumento.Manual, (await LeerAsync(pago)).Origen);

        Assert.Empty((await Servicio().ProponerAsync("T01", 2025)).Numeros);
        // Aunque llegue una propuesta antigua, el motor no lo toca.
        var r = await Motor().AsignarNumerosAutomaticosAsync([(pago, "A-100")], _actor, ServicioNumeracionFacturas.Motivo);
        Assert.Equal(0, r.Valor);
        Assert.True(string.IsNullOrEmpty((await LeerAsync(pago)).Numero));
    }

    [Fact]
    public async Task Al_guardar_un_pago_en_una_40_se_numera_solo()
    {
        await PrepararAsync();
        await FacturaAsync("2025-03-01", 121m, "A-100");
        var fallos = new List<Exception>();
        using var repaso = new RepasoAutomaticoNumeracion(fallos.Add, soloEn: _bd);

        var pago = await PagoAsync("2025-03-05", 121m);
        await Task.Delay(50);
        await repaso.EsperarAsync();
        for (var i = 0; i < 100 && (await LeerAsync(pago)).Numero is null; i++) { await Task.Delay(100); await repaso.EsperarAsync(); }

        Assert.Empty(fallos);
        Assert.Equal(("A-100", (int?)OrigenesNumeroDocumento.Automatico), await LeerAsync(pago));
    }
}
