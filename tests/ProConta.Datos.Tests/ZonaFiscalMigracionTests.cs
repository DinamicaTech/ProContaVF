using ProConta.Datos.Esquema.Migraciones;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

/// <summary>Migración de la zona fiscal del tercero (terceros/tercero/zona-fiscal 2026-12-08): la deduce en los existentes y respeta la que ya tienen.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class ZonaFiscalMigracionAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    [Fact]
    public async Task DeduceLaZonaDeLosTercerosSinEllaYDejaSinZonaLosQueNoSePuedenDeducir()
    {
        var bd = _copia.Bd();
        var ids = await bd.EjecutarAsync(async s =>
        {
            async Task<int> Tercero(string nombre, string? nif, string? pais, string? cp, string? zona = null)
            {
                await s.EjecutarAsync("INSERT INTO Terceros (Nombre, NIF, Pais, CodigoPostal, Activo, Version, ZonaFiscal) VALUES (?, ?, ?, ?, True, 0, ?)", nombre, nif, pais, cp, zona);
                return await s.UltimoIdAsync();
            }
            // NIF sintéticos, no de personas ni empresas reales.
            return (Peninsula: await Tercero("Península inventada", "B12345674", null, "08001"),
                Canarias: await Tercero("Canarias inventada", "B12345674", "724", "38001"),
                Ue: await Tercero("UE inventada", "IE1234567X", null, null),
                FueraUe: await Tercero("Fuera inventada", "GB123456789", null, null),
                SinDatos: await Tercero("Sin datos inventada", "B1234567X", null, null),
                YaTenia: await Tercero("Ya elegida inventada", "B12345674", null, "08001", "UE"));
        });

        var paso = MigracionesTerceros.ZonaFiscalTercero.Pasos[1];
        Assert.False(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        await bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ContextoMigracion.Vacio); return true; });

        var zonas = (await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdTercero, ZonaFiscal FROM Terceros", f => (Id: f.Entero("IdTercero"), Zona: f.Texto("ZonaFiscal")))))
            .ToDictionary(x => x.Id, x => x.Zona);
        Assert.Equal("PENINSULA", zonas[ids.Peninsula]);
        Assert.Equal("CANARIAS", zonas[ids.Canarias]);
        Assert.Equal("UE", zonas[ids.Ue]);
        Assert.Equal("FUERA_UE", zonas[ids.FueraUe]);
        Assert.Null(zonas[ids.SinDatos]);
        Assert.Equal("UE", zonas[ids.YaTenia]);
        // Lo que queda sin zona no se puede deducir: el paso queda hecho.
        Assert.True(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
    }
}
