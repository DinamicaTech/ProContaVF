using ProConta.Contabilidad.Asientos;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Parámetros y tablas › Contabilidad e IVA › Cuentas fiscales del trimestre (contabilidad/asientos 2026-11-29 10:30): la pantalla enseña la misma
/// lista que usa el bloqueo del trimestre cerrado y no deja cambiar nada.
/// </summary>
[Trait("Area", "Contabilidad")]
public class CuentasFiscalesTests
{
    private static readonly IReadOnlyList<CuentaPlan> _plan =
    [
        new("472", "Hacienda Pública, IVA soportado"), new("4720", "IVA soportado general"), new("4720021", "IVA soportado 21 %"),
        new("4728021", "IVA soportado turístico 21 %"), new("4750000", "Hacienda acreedora por IVA"), new("4751000", "Retenciones practicadas"),
        new("640", "Sueldos y salarios"), new("6400000", "Sueldos y salarios"), new("6210000", "Arrendamientos"),
    ];

    [Fact]
    public void LaPantallaEnsenaLaMismaListaQueElBloqueo()
    {
        Assert.Equal(ReglasAsiento.CuentasFiscalesTrimestre, ReglasAsiento.DetalleCuentasFiscalesTrimestre.Select(c => c.Prefijo));
        var filas = ProveedorCuentasFiscales.Filas(_plan, 4, 2026);
        Assert.Equal(ReglasAsiento.CuentasFiscalesTrimestre, filas.Select(f => f.Texto("Prefijo")));
        Assert.Equal(["472", "477", "4700", "4750", "4751", "640"], ReglasAsiento.CuentasFiscalesTrimestre);
        Assert.All(ReglasAsiento.DetalleCuentasFiscalesTrimestre, c => Assert.False(string.IsNullOrWhiteSpace(c.Modelos) || string.IsNullOrWhiteSpace(c.Motivo)));
    }

    [Fact]
    public void CadaFilaListaSusSubcuentasDelEjercicio()
    {
        var filas = ProveedorCuentasFiscales.Filas(_plan, 4, 2026).ToDictionary(f => f.Texto("Prefijo")!);
        Assert.Equal("Hacienda Pública, IVA soportado", filas["472"].Texto("Cuenta"));
        var sub472 = filas["472"].Texto("Subcuentas")!;
        Assert.Contains("4720021", sub472);
        Assert.Contains("4728021", sub472);
        Assert.DoesNotContain("4720 ", sub472);
        Assert.Null(filas["477"].Texto("Cuenta"));
        Assert.Equal("El plan del ejercicio 2026 no tiene subcuentas 477.", filas["477"].Texto("Subcuentas"));
        Assert.Contains("6400000", filas["640"].Texto("Subcuentas"));
        Assert.DoesNotContain(filas.Values, f => f.Texto("Subcuentas")!.Contains("6210000"));
        Assert.Contains("01/10/2026", filas["472"].Texto("Trimestre"));
    }

    [Fact]
    public void ElTextoDelTrimestreDiceQueSeBloquea()
    {
        Assert.Contains("antes del 01/04/2026", ProveedorCuentasFiscales.TextoTrimestre(2, 2026));
        Assert.Contains("ningún trimestre", ProveedorCuentasFiscales.TextoTrimestre(1, 2026));
        Assert.Contains("no tiene trimestre activo", ProveedorCuentasFiscales.TextoTrimestre(null, 2026));
        Assert.Contains("no tiene trimestre activo", ProveedorCuentasFiscales.TextoTrimestre(0, 2026));
    }

    [Fact]
    public async Task EsDeSoloConsulta()
    {
        var p = new ProveedorCuentasFiscales(null!);
        Assert.NotNull(p.MotivoSoloConsulta);
        Assert.False(p.PermiteAlta);
        Assert.False(p.PermiteBaja);
        Assert.Equal("Catálogos", p.Categoria);
        Assert.All(p.Campos, c => Assert.True(c.SoloLectura, c.Clave));
        var fila = ProveedorCuentasFiscales.Filas(_plan, 4, 2026)[0];
        var contexto = new ContextoMantenimiento(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("pruebas"));
        Assert.False((await p.GuardarAsync(fila, contexto)).EsCorrecto);
        Assert.False((await p.EliminarAsync(fila, contexto)).EsCorrecto);
    }
}
