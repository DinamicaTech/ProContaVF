using ProConta.Datos.Esquema.Migraciones;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

/// <summary>
/// Versión 140 (integraciones/nuki/gestion-cerraduras 2026-12-26): el estado de cada cerradura Nuki en CerradurasNuki. Sobre una copia de pruebas sin las
/// columnas, la migración las añade (las obligatorias, a No en las filas que ya había) y una segunda actualización no repite nada.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class EstadoCerradurasNukiTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private static readonly string[] Columnas =
        ["EstadoCerradura", "EstadoPuerta", "EnLinea", "SinConexionDesde", "Bateria", "BateriaCritica", "TecladoBateriaCritica", "Firmware", "Ajustes", "UltimaActividad", "FechaEstado"];

    [Fact]
    public async Task AnadeLasColumnasDelEstadoYRepetirlaNoCambiaNada()
    {
        var migracion = MigracionesVentas.EstadoCerradurasNuki;
        Assert.Same(migracion, CatalogoMigraciones.Todas.Single(m => m.Id == migracion.Id));
        Assert.Equal(Columnas.Length, migracion.Pasos.Count);
        Assert.All(Columnas, c => Assert.Contains(migracion.Descripciones, d => d.Tabla == "CerradurasNuki" && d.Columna == c));

        // La copia de pruebas ya la tiene: se reconoce hecha.
        foreach (var paso in migracion.Pasos)
            Assert.True(await _copia.Bd().EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())), paso.ToString());

        // Una BD de antes: sin las columnas y con una cerradura ya leída.
        await _copia.Bd().EjecutarAsync(async s =>
        {
            foreach (var c in Columnas) await s.EjecutarAsync($"ALTER TABLE CerradurasNuki DROP COLUMN {c}");
            await s.EjecutarAsync("INSERT INTO CerradurasNuki (IdSociedad, IdSmartlock, NombreNuki, Teclado, FechaLectura) VALUES ('T01', '111', 'Piso uno', True, ?)",
                new DateTime(2026, 12, 20, 10, 0, 0));
            return true;
        });
        foreach (var paso in migracion.Pasos)
            Assert.False(await _copia.Bd().EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())), paso.ToString());

        for (var vez = 0; vez < 2; vez++)
            foreach (var paso in migracion.Pasos)
                await _copia.Bd().EnTransaccionAsync(async s =>
                {
                    if (!await paso.YaAplicadoAsync(s, s.LeerEsquema())) await paso.AplicarAsync(s, ContextoMigracion.Vacio);
                    return true;
                });

        var fila = await _copia.Bd().EjecutarAsync(async s =>
        {
            var e = s.LeerEsquema();
            Assert.All(Columnas, c => Assert.True(e.ExisteColumna("CerradurasNuki", c), c));
            return (await s.ConsultarAsync("SELECT EnLinea, BateriaCritica, TecladoBateriaCritica, Bateria, FechaEstado FROM CerradurasNuki WHERE IdSmartlock = '111'",
                f => (f.Logico("EnLinea"), f.Logico("BateriaCritica"), f.Logico("TecladoBateriaCritica"), f.EnteroNulo("Bateria"), f.FechaNula("FechaEstado")))).Single();
        });
        Assert.Equal((false, false, false, (int?)null, (DateTime?)null), fila);
        foreach (var paso in migracion.Pasos)
            Assert.True(await _copia.Bd().EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())), paso.ToString());
    }
}
