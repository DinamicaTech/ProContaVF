using ProConta.Facturacion.Ventas;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// «Nuki · Avisos por WhatsApp» (integraciones/whatsapp E6) contra una copia con datos sintéticos: el tercero se elige en «Buscar tercero», nace
/// como «Aviso de llegada» y activo, se guarda en NukiTercerosWhatsApp de la sociedad y no admite el mismo tercero dos veces con la misma función.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class TercerosWhatsAppNukiAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoMantenimiento _c = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("Pruebas"));

    public void Dispose() => _copia.Dispose();

    [Fact]
    public async Task Guarda_a_quien_avisar_y_no_lo_repite()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        var marta = await DatosSinteticos.TerceroPersonaAsync(bd, "Marta", "Operadora");
        var p = new ProveedorTercerosWhatsAppNuki(bd);

        Assert.True(p.Campos.Single(c => c.Clave == "IdTercero").EligeTercero);
        var nuevo = await p.NuevoAsync(_c);
        Assert.Equal((FuncionesTercerosNuki.AvisoLlegada, true), (nuevo.Texto("Funcion"), nuevo["Activo"]));
        Assert.Contains(p.Campos.Single(c => c.Clave == "IdTercero").Opciones, o => Equals(o.Valor, marta));
        nuevo["IdTercero"] = marta;
        var r = await p.GuardarAsync(nuevo, _c);
        Assert.True(r.EsCorrecto, r.EsCorrecto ? "" : r.Errores[0].Mensaje);

        var fila = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT IdSociedad, IdTercero, Funcion, Activo FROM NukiTercerosWhatsApp",
            f => (f.Texto("IdSociedad"), f.Entero("IdTercero"), f.Texto("Funcion"), f.Logico("Activo"))));
        Assert.Equal(("T01", marta, FuncionesTercerosNuki.AvisoLlegada, true), fila);
        Assert.Contains("Marta", p.TituloRegistro(Assert.Single(await p.ListarAsync(_c))));

        var otra = await p.NuevoAsync(_c);
        otra["IdTercero"] = marta;
        var repetido = await p.GuardarAsync(otra, _c);
        Assert.False(repetido.EsCorrecto);
        Assert.Equal("Nuki.DestinatarioRepetido", repetido.Errores[0].Codigo);
    }
}
