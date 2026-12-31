using ProConta.Compras.Mantenimiento;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Tests;

/// <summary>
/// Menú de Configuración › Parámetros y tablas por áreas (usabilidad 2026-11-29; plataforma/mantenimiento 2026-11-29 14:20): el reconocimiento
/// y los textos clave salen en «Compras», el certificado ya no es una entrada suelta (va en la ficha de Empresas), las tablas hijas no tienen
/// entrada y ningún mantenimiento se queda fuera por tener una categoría que no está en la lista.
/// </summary>
[Trait("Area", "Compras")]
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
    public void Los_mantenimientos_de_compras_tienen_area_conocida()
    {
        var s = Servicio();
        Assert.All(ProveedoresCompras.Todos(null!), p => Assert.Contains(s.AreaDe(p), ServicioMantenimiento.Categorias));
    }

    [Fact]
    public void El_certificado_no_es_una_entrada_suelta() =>
        Assert.Equal(new[] { "sociedades", "ejercicios" }, Claves(Servicio(), "Empresa"));

    [Fact]
    public void El_reconocimiento_sale_en_compras() =>
        Assert.Equal(new[] { "reconocimientocompra", "textosclavecompra" }, Claves(Servicio(), "Compras"));

    [Fact]
    public void Los_cambios_de_deduccion_y_los_centros_van_en_la_ficha_de_la_actividad()
    {
        var s = Servicio();
        Assert.Equal(new[] { "actividades" }, Claves(s, "Contabilidad e IVA"));
        Assert.Equal(new[] { "cambiosdeduccion", "actividadcentros" }, s.HijasDe(s.Proveedor("actividades")!).Select(h => h.Proveedor.Clave));
        Assert.True(s.HijasDe(s.Proveedor("actividades")!)[1].Hija.Vincular);
        Assert.Equal("actividades", s.PadreDe(s.Proveedor("cambiosdeduccion")!)!.Clave);
        Assert.Equal(("Integraciones", "AWS"), (s.AreaDe(s.Proveedor("conexionaws")!), s.TituloDe(s.Proveedor("conexionaws")!)));
    }

    [Fact]
    public void La_busqueda_de_una_tabla_hija_lleva_a_la_ficha_que_la_contiene()
    {
        var r = Servicio().Buscar("cambios de deduccion").First();
        Assert.Equal("actividades", r.Proveedor.Clave);
        Assert.Equal("Contabilidad e IVA › Actividades (IVA)", r.Ruta);
    }

    // Pestañas de la ficha (propietario 2026-12-31): un mantenimiento se ve como pestaña de la ficha de otro y deja de tener entrada.
    [Fact]
    public void Las_pestanas_de_una_ficha_no_tienen_entrada_propia()
    {
        var s = Servicio(new ProveedorFalso("conexionavaibook", "Integraciones"), new ProveedorFalso("alojamientosavaibook", "Integraciones"),
            new ProveedorFalso("mensajeshuespedes", "Integraciones"), new ProveedorFalso("conexionnuki", "Integraciones"), new ProveedorFalso("tercerosnukiwhatsapp", "Integraciones"));
        var entradas = Claves(s, "Integraciones");
        Assert.Contains("conexionavaibook", entradas);
        Assert.Contains("conexionnuki", entradas);
        Assert.DoesNotContain("mensajeshuespedes", entradas);
        Assert.DoesNotContain("tercerosnukiwhatsapp", entradas);
        Assert.Equal("conexionavaibook", s.PadreDe(s.Proveedor("mensajeshuespedes")!)!.Clave);
        Assert.Equal("mensajeshuespedes", Assert.Single(s.PestanasDe(s.Proveedor("conexionavaibook")!)).Pestana.Clave);
    }

    // «WhatsApp · Plantillas» pasa a pestaña «Plantillas» de la ficha de WhatsApp (propietario 2026-12-31 12:45).
    [Fact]
    public void Las_plantillas_de_WhatsApp_son_una_pestana_de_su_ficha()
    {
        var s = Servicio(new ProveedorFalso("conexionwhatsapp", "Integraciones"), new ProveedorFalso("plantillaswhatsapp", "Integraciones"));
        var entradas = Claves(s, "Integraciones");
        Assert.Contains("conexionwhatsapp", entradas);
        Assert.DoesNotContain("plantillaswhatsapp", entradas);
        var p = Assert.Single(s.PestanasDe(s.Proveedor("conexionwhatsapp")!));
        Assert.Equal(("plantillaswhatsapp", "Plantillas", false), (p.Pestana.Clave, p.Pestana.Titulo, p.Pestana.Tabla));
        Assert.Equal("Conexión", OrganizacionParametros.Sitio("conexionwhatsapp")!.TituloPestanaPrincipal);
        Assert.Empty(s.HijasDe(s.Proveedor("conexionwhatsapp")!));
    }

    [Fact]
    public void Una_pestana_que_es_tabla_se_carga_y_se_guarda_con_las_hijas_de_la_ficha()
    {
        var s = Servicio(new ProveedorFalso("conexionavaibook", "Integraciones"), new ProveedorFalso("alojamientosavaibook", "Integraciones"),
            new ProveedorFalso("mensajeshuespedes", "Integraciones"), new ProveedorFalso("conexionnuki", "Integraciones"), new ProveedorFalso("cerradurasnuki", "Integraciones"),
            new ProveedorFalso("tercerosnukiwhatsapp", "Integraciones"));
        // La de Nuki es una tabla: va con las hijas. La de Avaibook tiene vista propia: no.
        Assert.Equal(new[] { "cerradurasnuki", "tercerosnukiwhatsapp" }, s.HijasDe(s.Proveedor("conexionnuki")!).Select(h => h.Proveedor.Clave));
        Assert.Equal(new[] { "alojamientosavaibook" }, s.HijasDe(s.Proveedor("conexionavaibook")!).Select(h => h.Proveedor.Clave));
        Assert.True(Assert.Single(s.PestanasDe(s.Proveedor("conexionnuki")!)).Pestana.Tabla);
    }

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
        var s = Servicio(new ProveedorFalso("nuevo", "Otra"));
        Assert.Equal(s.Proveedores.Count(s.EnNavegacion), navegacion.Sum(n => n.Proveedores.Count));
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
        Assert.Equal(new[] { "IdSociedad", "Telefono", "Huella", "HuellaGuardada", "FirmarCertificados", "Entorno", "IbanDomiciliacion" }, p.Campos.Select(c => c.Clave));
        Assert.True(p.Campos[2].NuevaFila);
        Assert.Equal("probaraeat", p.Campos[3].AccionJunto);
        Assert.Contains(p.Acciones, a => a.Clave == "probaraeat");
    }
}
