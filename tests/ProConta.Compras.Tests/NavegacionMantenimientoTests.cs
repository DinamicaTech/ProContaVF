using ProConta.Compras.Mantenimiento;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Tests;

/// <summary>
/// Menú de Configuración › Parámetros y tablas (usabilidad 2026-11-29): el reconocimiento de compras sale en «Compras», el
/// certificado ya no es una entrada suelta (va en la ficha de Empresas) y ningún mantenimiento se queda fuera por tener una
/// categoría que no está en la lista.
/// </summary>
public sealed class NavegacionMantenimientoTests
{
    private sealed class ProveedorFalso(string clave, string categoria, params string[] campos) : ProveedorBase
    {
        public List<RegistroMantenimiento> Guardados { get; } = [];
        public override string Clave => clave;
        public override string Titulo => clave;
        public override string Categoria => categoria;
        public override string Finalidad => "";
        public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Compartido;
        public override string NombreRegistro => clave;
        public override IReadOnlyList<CampoMantenimiento> Campos => campos.Select(c => new CampoMantenimiento(c, c)).ToList();
        public override IReadOnlyList<ColumnaLista> Columnas => [];
        public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);
        public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto)
        {
            Guardados.Add(registro);
            return Task.FromResult(Resultado<RegistroMantenimiento>.Correcto(new RegistroMantenimiento(registro.Clave ?? "N01")));
        }
    }

    private static ServicioMantenimiento Servicio(params IProveedorMantenimiento[] extra) =>
        new([new ProveedorFalso("sociedades", "Empresas y ejercicios"), new ProveedorFalso("ejercicios", "Empresas y ejercicios"), .. ProveedoresCompras.Todos(null!), .. extra],
            () => Task.FromResult(true));

    private static List<string> Claves(ServicioMantenimiento s, string categoria) =>
        s.Navegacion().Single(n => n.Categoria == categoria).Proveedores.Select(p => p.Clave).ToList();

    [Fact]
    public void Los_mantenimientos_de_compras_tienen_categoria_conocida() =>
        Assert.All(ProveedoresCompras.Todos(null!), p => Assert.Contains(p.Categoria, ServicioMantenimiento.Categorias));

    [Fact]
    public void El_certificado_no_es_una_entrada_suelta() =>
        Assert.Equal(new[] { "sociedades", "ejercicios" }, Claves(Servicio(), "Empresas y ejercicios"));

    [Fact]
    public void El_reconocimiento_sale_en_compras() =>
        Assert.Equal(new[] { "reconocimientocompra" }, Claves(Servicio(), "Compras"));

    [Fact]
    public void Las_categorias_salen_en_el_orden_de_la_lista()
    {
        var categorias = Servicio().Navegacion().Select(n => n.Categoria).ToList();
        Assert.Equal(categorias.OrderBy(c => ServicioMantenimiento.Categorias.ToList().IndexOf(c)), categorias);
    }

    [Fact]
    public void Una_categoria_desconocida_sale_al_final_en_vez_de_esconderse()
    {
        var navegacion = Servicio(new ProveedorFalso("nuevo", "Otra")).Navegacion();
        Assert.Equal("Otra", navegacion[^1].Categoria);
        Assert.Equal(new[] { "nuevo" }, navegacion[^1].Proveedores.Select(p => p.Clave));
        Assert.Equal(Servicio(new ProveedorFalso("nuevo", "Otra")).Proveedores.Count, navegacion.Sum(n => n.Proveedores.Count));
    }

    /// <summary>Complemento sin BD: anota lo que se le pide.</summary>
    private sealed class ComplementoFalso : IComplementoMantenimiento
    {
        public List<object> Guardadas { get; } = [];
        public IReadOnlyList<CampoMantenimiento> Campos => [new("Extra", "Extra") { Grupo = "ident" }];
        public IReadOnlyList<AccionMantenimiento> Acciones => [new("probar", "Probar", "")];
        public IReadOnlyList<string> Sinonimos => ["extra"];
        public Task CompletarAsync(IReadOnlyList<RegistroMantenimiento> registros, ContextoMantenimiento contexto)
        {
            foreach (var r in registros) r["Extra"] = $"de {r.Clave}";
            return Task.CompletedTask;
        }
        public Task<Resultado> GuardarAsync(object clave, RegistroMantenimiento registro, ContextoMantenimiento contexto)
        {
            Guardadas.Add(clave);
            return Task.FromResult(Resultado.Correcto());
        }
        public Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
            Task.FromResult(Resultado<ResultadoAccion>.Correcto(new ResultadoAccion("hecho")));
    }

    private static readonly ContextoMantenimiento Ctx = new(new ProConta.Nucleo.Contexto.ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new ProConta.Nucleo.Auditoria.Actor("prueba"));

    [Fact]
    public async Task Un_complemento_pone_sus_campos_delante_y_se_guarda_con_la_clave_del_registro()
    {
        var original = new ProveedorFalso("sociedades", "Empresas y ejercicios");
        var complemento = new ComplementoFalso();
        var p = new ProveedorConComplemento(original, complemento);

        Assert.Equal("Extra", p.Campos[0].Clave);
        Assert.Equal("sociedades", p.Clave);
        Assert.Contains("extra", p.Sinonimos);
        Assert.Equal("probar", p.Acciones[0].Clave);

        var nuevo = await p.NuevoAsync(Ctx);
        var g = await p.GuardarAsync(nuevo, Ctx);
        Assert.True(g.EsCorrecto);
        Assert.Equal(new object[] { "N01" }, complemento.Guardadas);
        Assert.Equal("de N01", g.Valor["Extra"]);
        Assert.Single(original.Guardados);

        Assert.Equal("hecho", (await p.EjecutarAsync("probar", g.Valor, Ctx)).Valor.Mensaje);
        Assert.False((await p.EjecutarAsync("otra", g.Valor, Ctx)).EsCorrecto);
    }

    [Fact]
    public void El_certificado_va_entre_el_domicilio_y_el_iban_en_su_propia_fila()
    {
        var p = new ProveedorConComplemento(new ProveedorFalso("sociedades", "Empresas y ejercicios", "IdSociedad", "Telefono", "IbanDomiciliacion"),
            new ComplementoCertificadoEmpresa(null!, "ident", "IbanDomiciliacion", certificados: () => []));
        Assert.Equal(new[] { "IdSociedad", "Telefono", "Huella", "HuellaGuardada", "IbanDomiciliacion" }, p.Campos.Select(c => c.Clave));
        Assert.True(p.Campos[2].NuevaFila);
        Assert.Equal("probaraeat", p.Campos[3].AccionJunto);
        Assert.Contains(p.Acciones, a => a.Clave == "probaraeat");
    }
}
