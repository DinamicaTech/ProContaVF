using System.Globalization;
using ProConta.Activos.Mantenimiento;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Activos.Tests;

/// <summary>
/// «Inmuebles para los modelos (180 y 347)» contra una copia de pruebas (esquema 72): lista los inmuebles de la empresa con lo que les falta,
/// pide la referencia catastral con las situaciones 1 a 3 y crea o actualiza su fila de ActivosInmuebles. Datos sintéticos.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Activos")]
public sealed class InmueblesModelosAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoMantenimiento _ctx = new(new ContextoSociedadEjercicio("T01", 9001, 2025), "Sociedad sintética", new Actor("Pruebas"));

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private async Task<int> ActivoAsync(string tipo, string nombre, bool ajeno) => await Bd.EjecutarAsync(async s =>
    {
        var idTipo = Convert.ToInt32(await s.EscalarAsync("SELECT IdTipoActivo FROM TiposActivo WHERE Codigo = ?", tipo), CultureInfo.InvariantCulture);
        await s.EjecutarAsync(
            "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, DeterioroAcumulado, " +
            "ValorContable, EstadoCalculo, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", idTipo, nombre.ToUpperInvariant().Replace(' ', '-'), nombre, new DateTime(2025, 1, 1), (byte)1, !ajeno, 0m, 0m, 0m, 0m, (byte)0, ajeno, 0);
        return await s.UltimoIdAsync();
    });

    [Fact]
    public async Task CompletaLaSituacionYLaDireccionDeCadaInmueble()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2025);
        var piso = await ActivoAsync("VIVIENDA", "Piso sintético", ajeno: true);
        var p = new ProveedorInmueblesModelos(Bd);

        var r = Assert.Single(await p.ListarAsync(_ctx));
        Assert.Equal(piso, Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture));
        Assert.Contains("(ajeno)", r.Texto("Activo"));
        Assert.Equal("Falta situación, dirección, municipio y provincia", r.Texto("Falta"));

        r["SituacionInmueble"] = (byte)1;
        Assert.Contains(p.Validar(r), e => e.Campo == "ReferenciaCatastral");                     // con la situación 1 hace falta la referencia
        r["ReferenciaCatastral"] = "1111102df1711s0001xm";
        r["CodigoPostal"] = "0863";
        Assert.Contains(p.Validar(r), e => e.Campo == "CodigoPostal");
        r["CodigoPostal"] = "08630";
        r["TipoVia"] = "Avenida";                       // el desplegable admite el nombre y guarda el código
        r["NombreVia"] = "Sintética";
        r["TipoNumeracion"] = "NUM";
        r["NumeroCasa"] = "7";
        r["MunicipioTabla"] = "08001";                  // elegido en el desplegable: código del INE (Abrera)
        Assert.Empty(p.Validar(r));
        var g = await p.GuardarAsync(r, _ctx);
        Assert.True(g.EsCorrecto, g.Error?.ToString());
        Assert.Equal("1111102DF1711S0001XM", g.Valor.Texto("ReferenciaCatastral"));
        Assert.Equal("SINTÉTICA", g.Valor.Texto("NombreVia"));
        Assert.Equal(("AVDA", "08001", "ABRERA", "08"), (g.Valor.Texto("TipoVia"), g.Valor.Texto("CodigoMunicipio"), g.Valor.Texto("Municipio"), g.Valor.Texto("CodigoProvincia")));
        Assert.True(string.IsNullOrEmpty(g.Valor.Texto("Falta")));

        g.Valor["SituacionInmueble"] = (byte)4;
        g.Valor["ReferenciaCatastral"] = null;
        Assert.Empty(p.Validar(g.Valor));                                                              // sin referencia es la situación 4
        Assert.True((await p.GuardarAsync(g.Valor, _ctx)).EsCorrecto);
        var fila = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT COUNT(*) AS n, MAX(SituacionInmueble) AS sit FROM ActivosInmuebles WHERE IdActivo = ?",
            f => (N: Convert.ToInt32(f.Valor("n"), CultureInfo.InvariantCulture), Sit: Convert.ToInt32(f.Valor("sit"), CultureInfo.InvariantCulture)), piso));
        Assert.Equal((1, 4), fila);                                                                     // la segunda vez actualiza, no duplica
    }

    [Fact]
    public async Task Propone_el_municipio_del_codigo_postal_y_conserva_lo_que_no_esta_en_la_tabla()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2025);
        var primero = await ActivoAsync("VIVIENDA", "Piso uno", ajeno: false);
        var segundo = await ActivoAsync("VIVIENDA", "Piso dos", ajeno: false);
        var tercero = await ActivoAsync("VIVIENDA", "Piso tres", ajeno: false);
        // Un inmueble guardado antes con un municipio que no está en la tabla.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO ActivosInmuebles (IdActivo, Municipio, CodigoMunicipio, CodigoPostal) VALUES (?, ?, ?, ?)",
            tercero, "PUEBLO ANTIGUO", "99999", "41000"));
        var p = new ProveedorInmueblesModelos(Bd);
        RegistroMantenimiento Fila(IReadOnlyList<RegistroMantenimiento> l, int id) => l.First(x => Convert.ToInt32(x.Clave, CultureInfo.InvariantCulture) == id);

        var uno = Fila(await p.ListarAsync(_ctx), primero);
        uno["CodigoPostal"] = "08860";
        uno["MunicipioTabla"] = "castelldefels";       // escrito a mano: un solo municipio con ese nombre en la provincia 08
        var g1 = await p.GuardarAsync(uno, _ctx);
        Assert.True(g1.EsCorrecto, g1.Error?.ToString());
        Assert.Equal(("08056", "CASTELLDEFELS", "08"), (g1.Valor.Texto("CodigoMunicipio"), g1.Valor.Texto("Municipio"), g1.Valor.Texto("CodigoProvincia")));

        var dos = Fila(await p.ListarAsync(_ctx), segundo);
        dos["CodigoPostal"] = "08860";                  // sin municipio: el de otro inmueble con el mismo código postal
        var g2 = await p.GuardarAsync(dos, _ctx);
        Assert.True(g2.EsCorrecto, g2.Error?.ToString());
        Assert.Equal(("08056", "CASTELLDEFELS"), (g2.Valor.Texto("CodigoMunicipio"), g2.Valor.Texto("Municipio")));

        var tres = Fila(await p.ListarAsync(_ctx), tercero);
        Assert.Equal("99999 · PUEBLO ANTIGUO", tres.Texto("MunicipioTabla"));   // se enseña tal cual
        tres["NombreVia"] = "Sintética";
        var g3 = await p.GuardarAsync(tres, _ctx);
        Assert.True(g3.EsCorrecto, g3.Error?.ToString());
        Assert.Equal(("99999", "PUEBLO ANTIGUO", "41"), (g3.Valor.Texto("CodigoMunicipio"), g3.Valor.Texto("Municipio"), g3.Valor.Texto("CodigoProvincia")));
    }

    private sealed class CatastroFijo(string json) : ProConta.Activos.Gestion.IConsultaCatastro
    {
        public int Consultas { get; private set; }

        public Task<ProConta.Nucleo.Resultados.Resultado<ProConta.Activos.Gestion.InmuebleCatastro>> ConsultarAsync(string referencia, CancellationToken cancelacion = default)
        {
            Consultas++;
            return Task.FromResult(ProConta.Activos.Gestion.ConsultaCatastro.Interpretar(json, referencia));
        }
    }

    [Fact]
    public async Task Rellenar_desde_el_Catastro_propone_y_rellena_solo_lo_vacio()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2025);
        await ActivoAsync("VIVIENDA", "Piso sintético", ajeno: false);
        var catastro = new CatastroFijo(CatastroTests.UnInmueble);
        var p = new ProveedorInmueblesModelos(Bd, catastro);
        Assert.Single(p.Acciones);
        Assert.Empty(new ProveedorInmueblesModelos(Bd).Acciones);                                        // sin servicio, no hay acción

        var r = Assert.Single(await p.ListarAsync(_ctx));
        var sin = await p.ProponerAsync(ProveedorInmueblesModelos.AccionCatastro, r, _ctx);
        Assert.Equal("Inmuebles.SinReferencia", sin.Error!.Codigo);
        Assert.Equal(0, catastro.Consultas);

        r["SituacionInmueble"] = (byte)1;
        r["ReferenciaCatastral"] = CatastroTests.Referencia;
        r["NombreVia"] = "Mayor de Madrid";
        r["Localidad"] = "Centro";
        r = (await p.GuardarAsync(r, _ctx)).Valor;

        var propuesta = await p.ProponerAsync(ProveedorInmueblesModelos.AccionCatastro, r, _ctx);
        Assert.True(propuesta.EsCorrecto, propuesta.Error?.ToString());
        Assert.False(propuesta.Valor.NadaQueHacer);
        Assert.Contains(propuesta.Valor.Detalle!, x => x.StartsWith("Nombre de la vía: tienes «MAYOR DE MADRID»; el Catastro dice «MAYOR» (no lo cambio)", StringComparison.Ordinal));
        Assert.Contains(propuesta.Valor.Detalle!, x => x == "Municipio: (vacío) → 28079 · MADRID");
        Assert.Equal(1, await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ActivosInmuebles WHERE CodigoPostal IS NULL"), CultureInfo.InvariantCulture)));

        var hecho = await p.EjecutarAsync(ProveedorInmueblesModelos.AccionCatastro, r, _ctx);
        Assert.True(hecho.EsCorrecto, hecho.Error?.ToString());
        Assert.Equal(r.Clave, hecho.Valor.ClaveAbrir);
        var g = Assert.Single(await p.ListarAsync(_ctx));
        Assert.Equal(("CALLE", "MAYOR DE MADRID", "NUM", "5", "02", "B", "28013", "28079", "MADRID", "28", "CENTRO"),
            (g.Texto("TipoVia"), g.Texto("NombreVia"), g.Texto("TipoNumeracion"), g.Texto("NumeroCasa"), g.Texto("Planta"), g.Texto("Puerta"), g.Texto("CodigoPostal"),
             g.Texto("CodigoMunicipio"), g.Texto("Municipio"), g.Texto("CodigoProvincia"), g.Texto("Localidad")));

        var otra = await p.ProponerAsync(ProveedorInmueblesModelos.AccionCatastro, g, _ctx);           // ya no queda nada vacío
        Assert.True(otra.Valor.NadaQueHacer);
    }
}
