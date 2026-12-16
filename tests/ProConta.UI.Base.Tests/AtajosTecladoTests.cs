using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// Catálogo de atajos de teclado (plataforma/atajos-de-teclado 2026-11-29 10:30): el catálogo inicial, la regla de choques de la maqueta v2
/// y el texto de las teclas en español.
/// </summary>
[Trait("Area", "UIBase")]
public class AtajosTecladoTests
{
    /// <summary>El catálogo inicial: lo que publica la plataforma y cada módulo al arrancar.</summary>
    internal static IReadOnlyList<Operativa> CatalogoInicial { get; } =
    [
        .. OperativasPlataforma.Todas,
        .. Mantenimiento.UI.Atajos.OperativasMantenimiento.Todas,
        .. Contabilidad.UI.Atajos.OperativasContabilidad.Todas,
        .. Norma43.UI.Atajos.OperativasNorma43.Todas,
        .. Compras.UI.Atajos.OperativasCompras.Todas,
        .. Terceros.UI.Atajos.OperativasTerceros.Todas,
        .. Facturacion.UI.Atajos.OperativasFacturacion.Todas,
        .. Correo.UI.Atajos.OperativasCorreo.Todas,
        .. Activos.UI.Atajos.OperativasSinTecla.Todas,
        .. Compras.UI.Atajos.OperativasSinTecla.Todas,
        .. Contabilidad.UI.Atajos.OperativasSinTecla.Todas,
        .. Correo.UI.Atajos.OperativasSinTecla.Todas,
        .. Documentos.UI.Atajos.OperativasSinTecla.Todas,
        .. Facturacion.UI.Atajos.OperativasSinTecla.Todas,
        .. Inicio.UI.Atajos.OperativasSinTecla.Todas,
        .. Nominas.UI.Atajos.OperativasSinTecla.Todas,
        .. Norma43.UI.Atajos.OperativasSinTecla.Todas,
        .. Tareas.UI.Atajos.OperativasSinTecla.Todas,
        .. Terceros.UI.Atajos.OperativasSinTecla.Todas,
    ];

    private static Dictionary<string, string> PorDefecto() => CatalogoInicial.ToDictionary(o => o.Id, o => o.TeclaPorDefecto);

    [Fact]
    public void Los_ids_del_catalogo_inicial_no_se_repiten()
    {
        var repetidos = CatalogoInicial.GroupBy(o => o.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.Empty(repetidos);
        Assert.All(CatalogoInicial, o => Assert.True(o.Id.Length <= 100, $"{o.Id} no cabe en AtajosTeclado.IdOperativa (100)"));
    }

    [Fact]
    public void Las_operativas_de_menus_y_botones_se_publican_sin_tecla_y_con_texto()
    {
        var sinTecla = CatalogoInicial.Where(o => o.Ambito == AmbitoAtajo.Pantalla && o.TeclaPorDefecto.Length == 0).ToList();
        Assert.True(sinTecla.Count > 250, $"Solo hay {sinTecla.Count} operativas sin tecla");
        Assert.All(sinTecla, o =>
        {
            Assert.False(string.IsNullOrWhiteSpace(o.Texto), o.Id);
            Assert.False(string.IsNullOrWhiteSpace(o.Descripcion), o.Id);
            Assert.False(string.IsNullOrWhiteSpace(o.Pantalla), o.Id);
        });
    }

    [Fact]
    public void Todo_id_que_usan_las_pantallas_esta_en_el_catalogo()
    {
        // Sube desde la carpeta de las pruebas hasta la raíz del repositorio (la que tiene src).
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var ids = CatalogoInicial.Select(o => o.Id).ToHashSet();
        var patron = new System.Text.RegularExpressions.Regex(@"pc:Atajo Id=""([^""]+)""|pc:Tecla ([A-Za-z0-9]+\.[A-Za-z0-9]+)");
        var faltan = new List<string>();
        foreach (var f in Directory.EnumerateFiles(Path.Combine(dir!.FullName, "src"), "*.xaml", SearchOption.AllDirectories))
        {
            if (f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)) continue;
            foreach (System.Text.RegularExpressions.Match m in patron.Matches(File.ReadAllText(f)))
            {
                var id = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                if (!ids.Contains(id)) faltan.Add($"{Path.GetFileName(f)}: {id}");
            }
        }
        Assert.True(faltan.Count == 0, "No están en el catálogo: " + string.Join(", ", faltan.Distinct()));
    }

    [Fact]
    public void El_catalogo_inicial_no_tiene_choques()
    {
        var choques = ReglaAtajos.Choques(CatalogoInicial, PorDefecto());
        Assert.True(choques.Count == 0, "Chocan: " + string.Join(", ", choques.Select(c => $"{c.Id} ({c.TeclaPorDefecto})")));
    }

    [Fact]
    public void Ninguna_tecla_por_defecto_esta_reservada_ni_es_de_edicion()
    {
        foreach (var o in CatalogoInicial.Where(o => !o.EsFija && o.TeclaPorDefecto.Length > 0))
        {
            Assert.False(ReglaAtajos.Reservadas.ContainsKey(o.TeclaPorDefecto), $"{o.Id}: {o.TeclaPorDefecto} está reservada");
            Assert.DoesNotContain(o.TeclaPorDefecto, ReglaAtajos.Edicion);
            Assert.Null(ReglaAtajos.MotivoNoValida(o.TeclaPorDefecto));
        }
    }

    [Fact]
    public void Ctrl_E_en_buscar_por_importe_choca_con_contabilizar_lo_seleccionado()
    {
        var asignacion = PorDefecto();
        asignacion["LineasN43.BuscarPorImporte"] = "Ctrl+E";
        var v = ReglaAtajos.Validar(CatalogoInicial, "LineasN43.BuscarPorImporte", "Ctrl+E", asignacion);
        Assert.Equal(NivelValidacion.Choque, v.Nivel);
        Assert.Equal("Pantalla.Contabilizar", Assert.Single(v.Conflictos).Id);
        Assert.Contains("Contabilizar lo seleccionado", v.Mensaje);
        Assert.Contains(CatalogoInicial.First(o => o.Id == "LineasN43.BuscarPorImporte"), ReglaAtajos.Choques(CatalogoInicial, asignacion));
        // Las propuestas son teclas libres de verdad.
        var propuestas = ReglaAtajos.Propuestas(CatalogoInicial, "LineasN43.BuscarPorImporte", "Ctrl+E", asignacion);
        Assert.Equal(2, propuestas.Count);
        Assert.All(propuestas, p => Assert.True(ReglaAtajos.Validar(CatalogoInicial, "LineasN43.BuscarPorImporte", p, asignacion).EsCorrecta, p));
    }

    [Fact]
    public void F4_se_repite_en_el_Diario_y_en_el_Mayor_sin_chocar()
    {
        var v = ReglaAtajos.Validar(CatalogoInicial, "Diario.Puntear", "F4", PorDefecto());
        Assert.Equal(NivelValidacion.Correcta, v.Nivel);
        Assert.Contains("Mayor", v.Mensaje);
        // F4 también es la tecla de los campos con lupa: las de campo solo chocan entre sí.
        Assert.Equal(NivelValidacion.Correcta, ReglaAtajos.Validar(CatalogoInicial, "Mayor.Puntear", "F4", PorDefecto()).Nivel);
    }

    [Theory]
    [InlineData("Ctrl+C")]
    [InlineData("Ctrl+Alt+Supr")]
    [InlineData("Alt+F4")]
    [InlineData("F10")]
    [InlineData("B")]
    [InlineData("Mayús+B")]
    [InlineData("Espacio")]
    [InlineData("Win+E")]
    public void Las_teclas_reservadas_de_edicion_o_sin_Ctrl_ni_Alt_se_rechazan(string tecla)
    {
        var v = ReglaAtajos.Validar(CatalogoInicial, "Diario.Modificar", tecla, PorDefecto());
        Assert.Equal(NivelValidacion.NoValida, v.Nivel);
        Assert.False(string.IsNullOrWhiteSpace(v.Mensaje));
    }

    [Fact]
    public void Una_global_choca_con_cualquier_pantalla_y_dos_de_la_misma_pantalla_chocan()
    {
        var a = PorDefecto();
        a["Mayor.Puntear"] = "Ctrl+G";
        Assert.Equal("Contenedor.Guardar", Assert.Single(ReglaAtajos.Validar(CatalogoInicial, "Mayor.Puntear", "Ctrl+G", a).Conflictos).Id);
        a = PorDefecto();
        a["Mayor.QuitarCuenta"] = "Ctrl+N";
        Assert.Equal("Mayor.AsignarDocumento", Assert.Single(ReglaAtajos.Validar(CatalogoInicial, "Mayor.QuitarCuenta", "Ctrl+N", a).Conflictos).Id);
        Assert.True(ReglaAtajos.Chocan("tabla", "p:Mayor"));
        Assert.False(ReglaAtajos.Chocan("campo", "p:Mayor"));
        Assert.True(ReglaAtajos.Chocan("campo", "campo"));
        Assert.False(ReglaAtajos.Chocan("fija", "global"));
    }

    [Fact]
    public void El_texto_de_cada_tecla_va_y_vuelve_sin_cambios()
    {
        foreach (var o in CatalogoInicial.Where(o => !o.EsFija && o.TeclaPorDefecto.Length > 0))
        {
            Assert.Equal(o.TeclaPorDefecto, TeclasAtajo.Normalizar(o.TeclaPorDefecto));
            var gesto = TeclasAtajo.Gesto(o.TeclaPorDefecto);
            Assert.NotNull(gesto);
            Assert.Equal(o.TeclaPorDefecto, TeclasAtajo.Texto(gesto));
        }
    }

    [Theory]
    [InlineData("ctrl+mayus+f4", "Ctrl+Mayús+F4")]
    [InlineData("Mayús+Ctrl+F4", "Ctrl+Mayús+F4")]
    [InlineData("Alt+Up", "Alt+↑")]
    [InlineData("alt+↓", "Alt+↓")]
    [InlineData("Enter", "Intro")]
    [InlineData("del", "Supr")]
    [InlineData("Alt+RePág", "Alt+RePág")]
    [InlineData("Shift+Control+b", "Ctrl+Mayús+B")]
    [InlineData("Ctrl+Intro", "Ctrl+Intro")]
    public void Se_entiende_la_tecla_escrita_de_varias_formas(string escrita, string canonica) =>
        Assert.Equal(canonica, TeclasAtajo.Normalizar(escrita));

    [Theory]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Patata")]
    [InlineData("A+B")]
    public void Lo_que_no_es_una_tecla_no_se_entiende(string escrita) => Assert.Null(TeclasAtajo.Normalizar(escrita));

    [Fact]
    public void El_gesto_de_WPF_se_convierte_en_texto_espanol()
    {
        Assert.Equal("Ctrl+Mayús+F4", TeclasAtajo.Texto(new KeyGesture(Key.F4, ModifierKeys.Control | ModifierKeys.Shift)));
        Assert.Equal("Alt+↑", TeclasAtajo.Texto(Key.Up, ModifierKeys.Alt));
        Assert.Equal("RePág", TeclasAtajo.Texto(Key.Prior, ModifierKeys.None));
        Assert.Null(TeclasAtajo.Texto(Key.LeftCtrl, ModifierKeys.Control));
    }

    [Fact]
    public void Las_teclas_personalizadas_cambian_la_tecla_y_solo_se_guardan_las_distintas()
    {
        var c = new CatalogoAtajos();
        c.Registrar(CatalogoInicial);
        var avisos = 0;
        c.Cambiado += (_, _) => avisos++;
        var observable = c.Observable("LineasN43.Similares");
        c.Aplicar(new Dictionary<string, string> { ["LineasN43.Similares"] = "Ctrl+M", ["Pantalla.Actualizar"] = "F5", ["Mayor.Puntear"] = "" });
        Assert.Equal(1, avisos);
        Assert.Equal("Ctrl+M", c.Tecla("LineasN43.Similares"));
        Assert.Equal("Ctrl+M", observable.Tecla);
        Assert.Equal("", c.Tecla("Mayor.Puntear"));
        Assert.Equal("F4", c.Tecla("Diario.Puntear"));
        Assert.False(c.Personalizadas.ContainsKey("Pantalla.Actualizar")); // igual que la de por defecto: no se guarda
        var asignacion = c.Asignacion().ToDictionary(p => p.Key, p => p.Value);
        asignacion["Pantalla.Actualizar"] = "F5";
        var dif = c.Diferencias(asignacion);
        Assert.Equal(2, dif.Count);
        Assert.Equal("", dif["Mayor.Puntear"]);
        Assert.Equal(EstadoAtajo.Cambiada, ReglaAtajos.Estado(c.Operativas, c.Buscar("Mayor.Puntear")!, asignacion));
        Assert.Equal(EstadoAtajo.SinTecla, ReglaAtajos.Estado(c.Operativas, c.Buscar("Diario.Modificar")!, asignacion));
        Assert.Equal(EstadoAtajo.Fija, ReglaAtajos.Estado(c.Operativas, c.Buscar("Windows.CerrarVentana")!, asignacion));
    }

    [Fact]
    public void La_escucha_busca_del_foco_hacia_arriba_y_respeta_las_teclas_de_edicion() => EnSta(() =>
    {
        var c = new CatalogoAtajos();
        c.Registrar(CatalogoInicial);
        var ejecutado = new List<string>();
        ICommand Cmd(string n, bool puede = true) => new ComandoDelegado(() => ejecutado.Add(n), () => puede);

        var tabla = new DataGrid();
        tabla.InputBindings.Add(new Atajo("Mayor.QuitarCuenta", Cmd("quitar")));
        var busqueda = new TextBox();
        var pantalla = new StackPanel();
        pantalla.Children.Add(tabla);
        pantalla.Children.Add(busqueda);
        pantalla.InputBindings.Add(new Atajo("Pantalla.Actualizar", Cmd("actualizar-pantalla")));
        pantalla.InputBindings.Add(new Atajo("Mayor.Puntear", Cmd("puntear", puede: false)));
        var ventana = new Window { Content = pantalla };
        ventana.InputBindings.Add(new Atajo("Contenedor.Guardar", Cmd("guardar")));
        ventana.InputBindings.Add(new Atajo("Pantalla.Actualizar", Cmd("actualizar-ventana")));

        Assert.Same(tabla.InputBindings[0], EscuchaAtajos.Buscar(ventana, tabla, null, c, "Supr"));
        Assert.Null(EscuchaAtajos.Buscar(ventana, busqueda, null, c, "Supr")); // fuera de la tabla, Supr no quita
        Assert.Equal("Pantalla.Actualizar", EscuchaAtajos.Buscar(ventana, tabla, null, c, "F5")!.Id);
        Assert.Same(pantalla.InputBindings[0], EscuchaAtajos.Buscar(ventana, tabla, null, c, "F5")); // la pantalla antes que la ventana
        Assert.Equal("Contenedor.Guardar", EscuchaAtajos.Buscar(ventana, busqueda, null, c, "Ctrl+G")!.Id);
        // Sin foco en la pantalla (menú lateral), la pestaña activa sigue respondiendo antes que la ventana.
        Assert.Same(pantalla.InputBindings[0], EscuchaAtajos.Buscar(ventana, null, pantalla, c, "F5"));

        // En un campo de texto, Supr, Intro, Ctrl+C… son del campo.
        Assert.True(EscuchaAtajos.EsDelControl(busqueda, new Combinacion(Key.Delete, ModifierKeys.None)));
        Assert.True(EscuchaAtajos.EsDelControl(busqueda, new Combinacion(Key.C, ModifierKeys.Control)));
        Assert.False(EscuchaAtajos.EsDelControl(busqueda, new Combinacion(Key.F5, ModifierKeys.None)));
        Assert.False(EscuchaAtajos.EsDelControl(busqueda, new Combinacion(Key.G, ModifierKeys.Control)));
        Assert.False(EscuchaAtajos.EsDelControl(tabla, new Combinacion(Key.Delete, ModifierKeys.None)));

        // Una tecla cambiada se busca por la nueva y la antigua deja de responder.
        c.Aplicar(new Dictionary<string, string> { ["Pantalla.Actualizar"] = "Ctrl+F5" });
        Assert.Null(EscuchaAtajos.Buscar(ventana, tabla, null, c, "F5"));
        Assert.Same(pantalla.InputBindings[0], EscuchaAtajos.Buscar(ventana, tabla, null, c, "Ctrl+F5"));
        ventana.Close();
    });

    [Fact]
    public void Si_no_se_puede_ejecutar_la_barra_de_estado_dice_por_que()
    {
        Assert.Equal("selecciona al menos una fila", EscuchaAtajos.Motivo(CatalogoInicial.First(o => o.Id == "Mayor.Puntear")));
        Assert.Equal("no hay cambios sin guardar", EscuchaAtajos.Motivo(CatalogoInicial.First(o => o.Id == "Contenedor.Guardar")));
    }

    private static void EnSta(Action accion)
    {
        Exception? error = null;
        var hilo = new Thread(() => { try { accion(); } catch (Exception ex) { error = ex; } });
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        hilo.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }
}
