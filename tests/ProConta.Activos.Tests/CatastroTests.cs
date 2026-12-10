using System.Net;
using System.Net.Http;
using ProConta.Activos.Gestion;

namespace ProConta.Activos.Tests;

/// <summary>
/// «Rellenar desde el Catastro» (activos/ficha-de-activo 2026-12-10 19:42): lectura de las respuestas del servicio libre «Consulta_DNPRC» en JSON, con la
/// forma que devuelve de verdad el Catastro pero con datos inventados, y sin llamar a la red.
/// </summary>
[Trait("Area", "Activos")]
public sealed class CatastroTests
{
    internal const string Referencia = "0000001AA0000A0001AA";

    /// <summary>Un inmueble: piso en «CL MAYOR 5 Es:1 Pl:02 Pt:B» de Madrid, 120 m² construidos.</summary>
    internal const string UnInmueble = """
        {"consulta_dnprcResult":{"control":{"cudnp":1,"cucons":2},"bico":{"bi":{"idbi":{"cn":"UR","rc":{"pc1":"0000001","pc2":"AA0000A","car":"0001","cc1":"A","cc2":"A"}},
        "dt":{"loine":{"cp":"28","cm":"79"},"cmc":"900","np":"MADRID","nm":"MADRID","locs":{"lous":{"lourb":{"dir":{"cv":"1","tv":"CL","nv":"MAYOR","pnp":"5","snp":"0"},
        "loint":{"es":"1","pt":"02","pu":"B"},"dp":"28013","dm":"1"}}}},"ldt":"CL MAYOR 5 Es:1 Pl:02 Pt:B 28013 MADRID (MADRID)",
        "debi":{"luso":"Residencial","sfc":"120","cpt":"5,000000","ant":"1960"}},"finca":{"ldt":"CL MAYOR 5 MADRID (MADRID)"}}}}
        """;

    private const string EdificioEntero = """
        {"consulta_dnprcResult":{"control":{"cudnp":1},"bico":{"bi":{"idbi":{"rc":{"pc1":"0000002","pc2":"AA0000A","car":"0001","cc1":"B","cc2":"B"}},
        "dt":{"loine":{"cp":"8","cm":"56"},"nm":"CASTELLDEFELS","locs":{"lous":{"lourb":{"dir":{"tv":"AV","nv":"301","pnp":"73","snp":"0"},
        "loint":{"es":"T","pt":"OD","pu":"OS"},"dp":"08860"}}}},"ldt":"AV 301 73 08860 CASTELLDEFELS (BARCELONA)","debi":{"luso":"Residencial","sfc":"657"}}}}}
        """;

    private const string Parcela = """
        {"consulta_dnprcResult":{"control":{"cudnp":2},"lrcdnp":{"rcdnp":[
        {"rc":{"pc1":"0000003","pc2":"AA0000A","car":"0001","cc1":"C","cc2":"C"},"dt":{"loine":{"cp":"28","cm":"79"},"locs":{"lous":{"lourb":{"dir":{"tv":"PZ","nv":"MAYOR","pnp":"1"},"loint":{"es":"1","pt":"BJ","pu":"01"}}}}}},
        {"rc":{"pc1":"0000003","pc2":"AA0000A","car":"0002","cc1":"D","cc2":"D"},"dt":{"loine":{"cp":"28","cm":"79"},"locs":{"lous":{"lourb":{"dir":{"tv":"PZ","nv":"MAYOR","pnp":"1"},"loint":{"es":"1","pt":"01","pu":"01"}}}}}}]}}}
        """;

    private static string ErrorCatastro(string cod, string des) =>
        "{\"consulta_dnprcResult\":{\"control\":{\"cuerr\":1},\"lerr\":[{\"cod\":\"" + cod + "\",\"des\":\"" + des + "\"}]}}";

    [Fact]
    public void Lee_la_direccion_de_un_inmueble_con_los_codigos_del_INE()
    {
        var r = ConsultaCatastro.Interpretar(UnInmueble, Referencia);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var i = r.Valor;
        Assert.Equal(Referencia, i.Referencia);
        Assert.Equal(new DomicilioInmueble("CALLE", "MAYOR", "NUM", "5", Escalera: "1", Planta: "02", Puerta: "B", Municipio: "MADRID", CodigoMunicipio: "28079",
            CodigoProvincia: "28", CodigoPostal: "28013"), i.Direccion);
        Assert.Equal(120m, i.SuperficieConstruida);
        Assert.Equal("CL MAYOR 5 Es:1 Pl:02 Pt:B 28013 MADRID (MADRID)", i.Descripcion);
    }

    [Fact]
    public void El_edificio_entero_no_tiene_escalera_planta_ni_puerta_y_rellena_los_ceros_de_los_codigos()
    {
        var i = ConsultaCatastro.Interpretar(EdificioEntero, "0000002AA0000A0001BB").Valor;
        Assert.Equal(("AVDA", null, null, null), (i.Direccion.TipoVia, i.Direccion.Escalera, i.Direccion.Planta, i.Direccion.Puerta));
        Assert.Equal(("08", "08056", "CASTELLDEFELS", "08860"), (i.Direccion.CodigoProvincia, i.Direccion.CodigoMunicipio, i.Direccion.Municipio, i.Direccion.CodigoPostal));
    }

    [Theory]
    [InlineData("CL", "CALLE")]
    [InlineData("AV", "AVDA")]
    [InlineData("PZ", "PLAZA")]
    [InlineData("PS", "PASEO")]
    [InlineData("PL", "POLIG")]        // en el Catastro PL es polígono, no plaza
    [InlineData("TR", "TRVA")]
    [InlineData("ZZ", "ZZ")]           // sin equivalente: tal cual, para elegirlo en el desplegable
    public void Pasa_el_tipo_de_via_del_Catastro_al_codigo_del_INE(string catastro, string ine) => Assert.Equal(ine, ConsultaCatastro.TipoVia(catastro));

    [Fact]
    public void Una_referencia_de_parcela_con_varios_inmuebles_pide_la_del_inmueble_y_los_lista()
    {
        var r = ConsultaCatastro.Interpretar(Parcela, "0000003AA0000A");
        Assert.False(r.EsCorrecto);
        Assert.Equal("Catastro.Varios", r.Error!.Codigo);
        Assert.Contains("0000003AA0000A0001CC · PZ MAYOR 1 Es:1 Pl:BJ Pt:01", r.Error.AccionCorrectora);
        Assert.Contains("0000003AA0000A0002DD", r.Error.AccionCorrectora);
    }

    [Theory]
    [InlineData("9", "LA REFERENCIA CATASTRAL NO EXISTE", "Catastro.NoEncontrada")]
    [InlineData("5", "NO EXISTE NINGÚN INMUEBLE CON LOS PARÁMETROS INDICADOS", "Catastro.NoEncontrada")]
    [InlineData("4", "LA REFERENCIA CATASTRAL NO ESTÁ CORRECTAMENTE FORMADA", "Catastro.Error")]
    public void Los_errores_del_Catastro_se_explican(string cod, string des, string codigo)
    {
        var r = ConsultaCatastro.Interpretar(ErrorCatastro(cod, des), Referencia);
        Assert.Equal(codigo, r.Error!.Codigo);
        Assert.Contains(Referencia, r.Error.Mensaje);
    }

    [Fact]
    public void Una_respuesta_que_no_se_entiende_no_rompe()
    {
        Assert.Equal("Catastro.Respuesta", ConsultaCatastro.Interpretar("<html>mantenimiento</html>", Referencia).Error!.Codigo);
        Assert.Equal("Catastro.SinDatos", ConsultaCatastro.Interpretar("{\"consulta_dnprcResult\":{\"control\":{}}}", Referencia).Error!.Codigo);
    }

    private sealed class Respuesta(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<Uri> Pedidas { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedidas.Add(request.RequestUri!);
            return Task.FromResult(responder(request));
        }
    }

    [Fact]
    public async Task Solo_envia_la_referencia_y_lee_la_respuesta()
    {
        var h = new Respuesta(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(UnInmueble) });
        var r = await new ConsultaCatastro(new HttpClient(h)).ConsultarAsync(" 0000001aa0000a0001aa ");
        Assert.True(r.EsCorrecto);
        Assert.Equal(ConsultaCatastro.Direccion + Referencia, Assert.Single(h.Pedidas).ToString());
    }

    [Fact]
    public async Task Sin_conexion_o_sin_respuesta_lo_dice_y_no_rompe()
    {
        var sinRed = new Respuesta(_ => throw new HttpRequestException("No se puede establecer conexión"));
        Assert.Equal("Catastro.SinConexion", (await new ConsultaCatastro(new HttpClient(sinRed)).ConsultarAsync(Referencia)).Error!.Codigo);
        var lento = new Respuesta(_ => throw new TaskCanceledException("Timeout"));
        Assert.Equal("Catastro.TiempoAgotado", (await new ConsultaCatastro(new HttpClient(lento)).ConsultarAsync(Referencia)).Error!.Codigo);
        var caido = new Respuesta(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("") });
        Assert.Equal("Catastro.Http", (await new ConsultaCatastro(new HttpClient(caido)).ConsultarAsync(Referencia)).Error!.Codigo);
    }

    [Fact]
    public async Task Una_referencia_mal_escrita_no_se_envia()
    {
        var h = new Respuesta(_ => throw new InvalidOperationException("No debía llamar"));
        Assert.Equal("Catastro.ReferenciaMal", (await new ConsultaCatastro(new HttpClient(h)).ConsultarAsync("1234")).Error!.Codigo);
        Assert.Empty(h.Pedidas);
    }

    [Fact]
    public void Marca_solo_lo_vacio_y_aplica_solo_lo_aceptado()
    {
        var catastro = ConsultaCatastro.Interpretar(UnInmueble, Referencia).Valor;
        var actual = new DomicilioInmueble("CALLE", "MAYOR DE MADRID", NumeroCasa: "5", Localidad: "CENTRO");
        var cambios = ComparacionCatastro.Comparar(actual, catastro, "", conSuperficie: true);

        Assert.DoesNotContain(cambios, c => c.Campo is "TipoVia" or "NumeroCasa");               // lo mismo no se enseña
        var nombre = Assert.Single(cambios, c => c.Campo == "NombreVia");
        Assert.False(nombre.Marcado);                                                              // ya tiene algo: se enseña sin marcar
        Assert.Equal(("MAYOR DE MADRID", "MAYOR"), (nombre.Actual, nombre.Catastro));
        Assert.True(Assert.Single(cambios, c => c.Campo == ComparacionCatastro.Municipio).Marcado);
        Assert.Equal("28079 · MADRID", cambios.Single(c => c.Campo == ComparacionCatastro.Municipio).Catastro);
        Assert.Equal("120,00", cambios.Single(c => c.Campo == ComparacionCatastro.Superficie).Catastro);
        Assert.Equal("28 · MADRID", cambios.Single(c => c.Campo == "CodigoProvincia").Catastro);

        var d = ComparacionCatastro.Aplicar(actual, catastro, cambios.Where(c => c.Marcado).Select(c => c.Campo));
        Assert.Equal(("MAYOR DE MADRID", "NUM", "02", "28079", "MADRID", "28013", "CENTRO"),
            (d.NombreVia, d.TipoNumeracion, d.Planta, d.CodigoMunicipio, d.Municipio, d.CodigoPostal, d.Localidad));  // la localidad sigue a mano
        Assert.Empty(ComparacionCatastro.Comparar(catastro.Direccion, catastro));
    }
}
