using System.Globalization;
using ProConta.Activos.Gestion;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Activos.Tests;

/// <summary>
/// Asistente de «¿Es activo?» de la ficha de compra (activos/alta-desde-compra 2026-12-09) contra una copia sintética: alta del activo con su plan
/// y sus subcuentas comunes o propias, mejora de uno existente y deshacer al desmarcar la casilla (solo sin apuntes ni amortizaciones).
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Activos")]
public sealed class AltaDesdeCompraAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("operador.prueba");
    private int _informatica, _centro;

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private CatalogoCuentasAccess Cuentas => new(Bd);
    private ServicioActivos Servicio => new(Bd, Cuentas);
    private async Task<int> ContarAsync(string sql, params object?[] p) => Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(sql, p)), CultureInfo.InvariantCulture);

    /// <summary>Sociedad T01 con 2026, las cuentas 217, 281, 681, 400 y un centro imputable; el tipo INFORMATICA es el de la migración 113.</summary>
    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        foreach (var (codigo, nombre) in new[] { ("217", "Equipos para procesos de información"), ("281", "Amortización acumulada"), ("681", "Amortización"), ("400", "Proveedores") })
            Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre, EsImputable: false))).EsCorrecto);
        Assert.True((await Cuentas.AltaSubcuentaAsync(_ctx, "4000001", "Proveedor sintético")).EsCorrecto);
        await Bd.EjecutarAsync(async s =>
        {
            _informatica = Convert.ToInt32(await s.EscalarAsync("SELECT IdTipoActivo FROM TiposActivo WHERE Codigo = 'INFORMATICA'"), CultureInfo.InvariantCulture);
            await s.EjecutarAsync("INSERT INTO CentrosCoste (IdSociedad, Codigo, Nombre, EsImputable, EstaActivo, Orden, Nivel, RutaJerarquica, RutaOrden) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", "100", "Oficina", true, true, (short)1, (byte)1, "100", "0001");
            _centro = await s.UltimoIdAsync();
            return 0;
        });
    }

    private DatosActivoCompra Portatil(bool propias, int idRegistro = 55) =>
        new(_informatica, TiposActivoPgc.Informatica, "PortatilAna", "Portátil de Ana", new DateTime(2026, 12, 9), 600m, _centro, 0.25m, propias, idRegistro, "FV-77");

    [Fact]
    public async Task Con_subcuentas_comunes_crea_el_activo_y_su_plan_y_la_factura_va_a_la_2170000()
    {
        await PrepararAsync();
        var r = await Servicio.AltaDesdeCompraAsync(_ctx, Portatil(propias: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("2170000", r.Valor.Cuenta);
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) FROM PlanesAmortizacionActivo WHERE IdActivo = ? AND PorcentajeAnual = 0.25 AND BaseAmortizable = 600", r.Valor.IdActivo));
        Assert.Equal(3, await ContarAsync("SELECT COUNT(*) FROM SubcuentasActivo WHERE IdActivo = ?", r.Valor.IdActivo));
        Assert.Equal(3, await ContarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdSociedadEjercicio = 9001 AND Codigo IN ('2170000', '2817000', '6817000')"));

        // Desmarcar: se borra el activo con su plan; las subcuentas comunes se quedan.
        var d = await Servicio.DeshacerDesdeCompraAsync(_ctx, r.Valor.IdActivo, 55);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.True(d.Valor);
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM Activos WHERE IdActivo = ?", r.Valor.IdActivo));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM PlanesAmortizacionActivo WHERE IdActivo = ?", r.Valor.IdActivo));
        Assert.Equal(3, await ContarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdSociedadEjercicio = 9001 AND Codigo IN ('2170000', '2817000', '6817000')"));
    }

    [Fact]
    public async Task Con_subcuentas_propias_las_crea_y_al_deshacer_las_borra()
    {
        await PrepararAsync();
        var r = await Servicio.AltaDesdeCompraAsync(_ctx, Portatil(propias: true));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("2170001", r.Valor.Cuenta);
        Assert.Contains("Portátil de Ana", r.Valor.NombreCuenta);
        var d = await Servicio.DeshacerDesdeCompraAsync(_ctx, r.Valor.IdActivo, 55);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdSociedadEjercicio = 9001 AND Codigo IN ('2170001', '2817001', '6817001')"));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM SubcuentasActivo WHERE IdActivo = ?", r.Valor.IdActivo));
    }

    [Fact]
    public async Task Con_apuntes_en_sus_subcuentas_no_se_deshace_y_dice_que_hacer()
    {
        await PrepararAsync();
        var r = await Servicio.AltaDesdeCompraAsync(_ctx, Portatil(propias: true));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var compra = new Asiento(_ctx, new DateTime(2026, 12, 9), "Compra sintética");
        compra.Apuntes.AddRange([Apunte.AlDebe("2170001", 600m), Apunte.AlHaber("4000001", 600m)]);
        Assert.True((await new MotorAsientosAccess(Bd).GuardarManualesAsync([compra], _actor, "Datos sintéticos")).EsCorrecto);
        var d = await Servicio.DeshacerDesdeCompraAsync(_ctx, r.Valor.IdActivo, 55);
        Assert.False(d.EsCorrecto);
        Assert.Equal("Activos.DeshacerConApuntes", d.Error!.Codigo);
        Assert.NotNull(d.Error.AccionCorrectora);
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) FROM Activos WHERE IdActivo = ?", r.Valor.IdActivo));
    }

    [Fact]
    public async Task Solo_se_deshace_el_activo_que_dio_de_alta_esa_factura_y_una_mejora_usa_su_subcuenta()
    {
        await PrepararAsync();
        var r = await Servicio.AltaDesdeCompraAsync(_ctx, Portatil(propias: true));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        // Otra factura que lo mejora: misma subcuenta; desmarcarla no borra el activo.
        var m = await Servicio.MejoraDesdeCompraAsync(_ctx, r.Valor.IdActivo);
        Assert.True(m.EsCorrecto, m.Error?.ToString());
        Assert.Equal("2170001", m.Valor.Cuenta);
        var d = await Servicio.DeshacerDesdeCompraAsync(_ctx, r.Valor.IdActivo, 99);
        Assert.True(d.EsCorrecto);
        Assert.False(d.Valor);
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) FROM Activos WHERE IdActivo = ?", r.Valor.IdActivo));
        Assert.Contains(await Servicio.ActivosParaMejoraAsync("T01"), a => a.IdActivo == r.Valor.IdActivo);
    }

    [Fact]
    public async Task Un_dato_que_falta_no_crea_nada()
    {
        await PrepararAsync();
        var r = await Servicio.AltaDesdeCompraAsync(_ctx, Portatil(propias: false) with { Codigo = "" });
        Assert.False(r.EsCorrecto);
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM Activos"));
    }
}
