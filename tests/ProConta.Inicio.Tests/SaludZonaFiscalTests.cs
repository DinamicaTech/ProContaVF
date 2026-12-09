using ProConta.Inicio.Salud;

namespace ProConta.Inicio.Tests;

/// <summary>Aviso de proveedores sin zona fiscal (terceros/tercero/zona-fiscal 2026-12-08), sin BD. Datos inventados.</summary>
[Trait("Area", "Inicio")]
public sealed class SaludZonaFiscalTests
{
    [Fact]
    public void Sin_proveedores_sin_zona_sale_como_correcta()
    {
        var h = RevisionProveedoresSinZona.Evaluar([], 2026);
        Assert.Empty(h.Elementos);
        Assert.Single(h.Correctas);
        Assert.Contains("proveedores-sin-zona", ServicioSalud.Todas.Select(r => r.Clave));
    }

    [Fact]
    public void Los_proveedores_sin_zona_salen_una_vez_con_su_nombre_y_abren_terceros()
    {
        var e = Assert.Single(RevisionProveedoresSinZona.Evaluar(
            [new(1, "Zeta inventada", null), new(2, "Alfa inventada", "ZZ123"), new(2, "Alfa inventada", "ZZ123")], 2026).Elementos);
        Assert.Equal("proveedores-sin-zona", e.Clave);
        Assert.Equal(2, e.Cantidad);
        Assert.Equal("2 proveedores sin zona fiscal", e.Titulo);
        Assert.StartsWith("Alfa inventada (ZZ123), Zeta inventada (sin NIF)", e.Explicacion);
        Assert.Equal(PantallaSalud.Terceros, e.Destino.Pantalla);
        Assert.Contains("2026", e.Condicion);
    }

    [Fact]
    public async Task El_aviso_sale_en_la_revision_completa_de_Inicio()
    {
        // Pasa por ServicioSalud entero (y su fuente compartida), no solo por Evaluar.
        var fuente = new FuenteSaludFija { SinZona = [new(7, "Proveedor inventado", null)] };
        var informe = await new ServicioSalud(fuente, hoy: () => new DateTime(2026, 6, 1)).RevisarAsync("T01", 2026);
        var e = Assert.Single(informe.Elementos, x => x.Clave == "proveedores-sin-zona");
        Assert.Equal("1 proveedor sin zona fiscal", e.Titulo);
    }
}
