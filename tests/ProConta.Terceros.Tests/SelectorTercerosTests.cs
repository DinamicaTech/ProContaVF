using ProConta.Terceros.Busqueda;

namespace ProConta.Terceros.Tests;

/// <summary>Lo que enseña la ventana común «Buscar tercero» (terceros/pantallas 2026-12-15 22:33), con datos inventados.</summary>
[Trait("Area", "Terceros")]
public sealed class SelectorTercerosTests
{
    private sealed class Buscador(IndiceTerceros indice) : IBuscadorTerceros
    {
        public Task<ResultadoBusquedaTerceros> BuscarAsync(FiltroTerceros filtro, CancellationToken cancelacion = default) => Task.FromResult(indice.Buscar(filtro));
        public void Invalidar() { }
    }

    private static EntradaIndiceTercero Entrada(int id, string nombre, string nif, string? comercial = null, bool activo = true, TipoPersona tipo = TipoPersona.Juridica, params RolResultado[] roles)
    {
        var e = new EntradaIndiceTercero { IdTercero = id, Nombre = nombre, NombreComercial = comercial, Nif = nif, Activo = activo, Tipo = tipo };
        e.Anadir("Nombre", nombre);
        e.Anadir("Nombre comercial", comercial);
        e.Anadir("NIF", nif);
        e.Roles.AddRange(roles);
        return e;
    }

    private static readonly Buscador Datos = new(new IndiceTerceros([
        Entrada(10, "Eléctrica Inventada S.A.", "A11111111", "Luz Fácil", roles: new RolResultado(RolBusqueda.Proveedor, 1, true)),
        Entrada(20, "Gestoría Prueba S.L.", "B22222222", roles: [new RolResultado(RolBusqueda.Proveedor, 2, true), new RolResultado(RolBusqueda.Cliente, 7, false)]),
        Entrada(30, "Gestoría Prueba Norte S.L.", "B22222222", roles: new RolResultado(RolBusqueda.Proveedor, 3, true)),
        Entrada(40, "Antigua de Baja S.L.", "B33333333", activo: false, roles: new RolResultado(RolBusqueda.Cliente, 8, true)),
        Entrada(50, "Zoe Persona Inventada", "00000000T", tipo: TipoPersona.Fisica, roles: new RolResultado(RolBusqueda.Cliente, 9, true)),
    ]));

    private static async Task<int[]> Ids(PeticionTercero p, string? texto) => (await SeleccionTerceros.BuscarAsync(Datos, p, texto)).Filas.Select(f => f.IdTercero).ToArray();

    [Theory]
    [InlineData("electrica", new[] { 10 })]         // sin acento ni mayúsculas
    [InlineData("luz facil", new[] { 10 })]         // nombre comercial, varias palabras
    [InlineData("gestoria norte", new[] { 30 })]    // todas las palabras
    [InlineData("b-22222222", new[] { 30, 20 })]    // NIF con guion: los dos que lo tienen
    [InlineData("ESA11111111", new[] { 10 })]       // NIF con el prefijo ES (compras/pantallas 2026-12-12)
    [InlineData("fontanería", new int[0])]
    public async Task Encuentra_por_nombre_nombre_comercial_o_nif(string texto, int[] esperados) =>
        Assert.Equal(esperados.Order(), (await Ids(PeticionTercero.DeRol("Buscar proveedor", RolBusqueda.Proveedor), texto)).Order());

    [Fact]
    public async Task Con_un_rol_salen_tambien_los_de_baja_marcados_y_al_final()
    {
        var p = PeticionTercero.DeRol("Buscar cliente", RolBusqueda.Cliente);
        var r = await SeleccionTerceros.BuscarAsync(Datos, p, "");
        Assert.Equal([50, 40, 20], r.Filas.Select(f => f.IdTercero));
        Assert.Equal([false, true, true], r.Filas.Select(p.EsBaja));
        Assert.Equal(7, r.Filas[2].IdDelRol(RolBusqueda.Cliente));
        Assert.Null(r.Filas[0].IdDelRol(RolBusqueda.Proveedor));
    }

    [Fact]
    public async Task Sin_rol_no_salen_los_de_baja() => Assert.DoesNotContain(40, await Ids(new PeticionTercero("Tercero"), ""));

    [Fact]
    public async Task La_condicion_de_la_pantalla_manda_y_los_habituales_salen_primero()
    {
        var p = new PeticionTercero("Quién firma") { Admite = t => t.IdTercero != 10, Primero = new HashSet<int> { 50 } };
        var ids = await Ids(p, "");
        Assert.Equal([50, 30, 20], ids);
    }

    [Fact]
    public async Task El_recuento_dice_cuantos_hay_y_que_hacer_si_no_esta()
    {
        var p = new PeticionTercero("Buscar") { Nombre = ("proveedor", "proveedores"), SiNoEsta = "Dalo de alta." };
        Assert.Equal("4 proveedores", (await SeleccionTerceros.BuscarAsync(Datos, p, "")).Estado);
        Assert.Equal("1 proveedor", (await SeleccionTerceros.BuscarAsync(Datos, p, "luz")).Estado);
        Assert.Equal("Ningún proveedor coincide con «xyz». Prueba con otra parte del nombre o con el NIF. Dalo de alta.", (await SeleccionTerceros.BuscarAsync(Datos, p, "xyz")).Estado);
    }
}
