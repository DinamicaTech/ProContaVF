using System.Globalization;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.Terceros.Roles;

namespace ProConta.Terceros.Tests;

/// <summary>
/// Forma y día de pago por defecto del rol Cliente (terceros/roles 2026-12-02 08:47): se guardan por empresa en la fila CLIENTE de
/// CuentasClientesSociedad, con historial, y solo cambian desde la ficha.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Terceros")]
public sealed class FormaPagoClienteAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private RepositorioTercerosAccess Repo => new(Bd);
    private CatalogoCuentasAccess Cuentas => new(Bd);
    private ServicioRoles Roles => new(Bd, Cuentas);

    private async Task<(byte Una, byte Otra)> PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        return await Bd.EjecutarAsync(async s => (Convert.ToByte(await s.EscalarAsync("SELECT MIN(Id) FROM FormasPago"), CultureInfo.InvariantCulture),
            Convert.ToByte(await s.EscalarAsync("SELECT MAX(Id) FROM FormasPago"), CultureInfo.InvariantCulture)));
    }

    private async Task<Tercero> ClienteAsync(string cuenta)
    {
        var alta = await Cuentas.AltaAsync(_ctx, new AltaCuenta(cuenta, "Cliente inventado"));
        Assert.True(alta.EsCorrecto, alta.Error?.ToString());
        var t = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Cliente inventado SL", CuentasRoles = new CuentasRolesFicha("T01") };
        t.Roles.Cliente = new RolCliente();
        t.CuentasRoles.Cliente = alta.Valor.IdIdentidadContable;
        return await GuardarAsync(t);
    }

    private async Task<Tercero> GuardarAsync(Tercero t)
    {
        var r = await Repo.GuardarAsync(t.Clonar(), _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return r.Valor;
    }

    [Fact]
    public async Task SeGuardaPorEmpresaConHistorialYSeLeeAlAbrirLaFicha()
    {
        var (una, otra) = await PrepararAsync();
        var t = await ClienteAsync("4300001");
        Assert.Null(t.CuentasRoles!.FormaPagoCliente);

        t.CuentasRoles.FormaPagoCliente = una;
        t.CuentasRoles.DiaPagoCliente = 15;
        var guardado = await GuardarAsync(t);
        Assert.Equal((byte?)una, guardado.CuentasRoles!.FormaPagoCliente);
        Assert.Equal((byte?)15, guardado.CuentasRoles.DiaPagoCliente);
        var leido = await Roles.IdentidadesAsync(t.IdTercero, "T01");
        Assert.Equal(((byte?)una, (byte?)15), (leido.FormaPagoCliente, leido.DiaPagoCliente));
        // En la fila CLIENTE, no en la de retención.
        Assert.Equal(1, Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(
            "SELECT COUNT(*) FROM CuentasClientesSociedad WHERE IdCliente = ? AND Clase = 'CLIENTE' AND IdFormaPagoDefecto = ? AND DiaPagoDefecto = 15", t.Roles.Cliente!.IdCliente, una)), CultureInfo.InvariantCulture));

        guardado.CuentasRoles.FormaPagoCliente = otra;
        guardado.CuentasRoles.DiaPagoCliente = null;
        await GuardarAsync(guardado);
        var historial = await Repo.HistorialAsync(t.IdTercero);
        Assert.Equal(2, historial.Count(h => h.Campo == "FormaPagoDefecto T01"));
        Assert.Equal(2, historial.Count(h => h.Campo == "DiaPagoDefecto T01"));
        Assert.Contains(historial, h => h.Campo == "DiaPagoDefecto T01" && h.ValorAntiguo == "15" && h.ValorNuevo is null);
    }

    [Fact]
    public async Task SinCuentaDeClienteNoSeGuardaYDiceComoArreglarlo()
    {
        var (una, _) = await PrepararAsync();
        var t = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Cliente sin cuenta SL", CuentasRoles = new CuentasRolesFicha("T01") };
        t.Roles.Cliente = new RolCliente();
        t.CuentasRoles.FormaPagoCliente = una;
        var r = await Repo.GuardarAsync(t, _actor);
        Assert.False(r.EsCorrecto);
        Assert.Equal("Roles.PagoSinCuenta", r.Error!.Codigo);
        Assert.Contains("Auto", r.Error.AccionCorrectora);
    }

    [Fact]
    public async Task UnDiaFueraDeRangoSeRechaza()
    {
        await PrepararAsync();
        var t = await ClienteAsync("4300002");
        t.CuentasRoles!.DiaPagoCliente = 32;
        var r = await Repo.GuardarAsync(t, _actor);
        Assert.Equal("Roles.DiaPagoNoValido", r.Error!.Codigo);
    }
}
