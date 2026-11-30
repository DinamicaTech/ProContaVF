using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// Motor de Parámetros y tablas rediseñado (plataforma/mantenimiento 2026-11-29 14:20, maqueta v2): navegación por áreas sin entradas para las
/// tablas hijas, tabla editable que se guarda toda junta (o nada si una fila está mal), tablas hijas dentro de la ficha, tabla de enlaces y
/// uno a uno fundido. Los mantenimientos son falsos, con las claves reales para que les aplique la organización de la pantalla.
/// </summary>
[Trait("Area", "UIBase")]
public class MotorParametrosTests
{
    private static readonly ContextoMantenimiento Ctx = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("prueba"));

    private sealed class Falso(string clave, string titulo, IReadOnlyList<CampoMantenimiento> campos, params RegistroMantenimiento[] filas) : ProveedorBase
    {
        private int _siguiente = 100;
        public List<RegistroMantenimiento> Filas { get; } = [.. filas];
        public List<RegistroMantenimiento> Guardados { get; } = [];
        public List<object?> Borrados { get; } = [];
        public override string Clave => clave;
        public override string Titulo => titulo;
        public override string Categoria => "Pruebas";
        public override string Finalidad => $"{titulo} de prueba.";
        public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Compartido;
        public override string NombreRegistro => titulo.ToLowerInvariant();
        public override IReadOnlyList<CampoMantenimiento> Campos => campos;
        public override IReadOnlyList<ColumnaLista> Columnas => campos.Select(c => new ColumnaLista(c.Clave, c.Etiqueta)).ToList();
        public override string TituloRegistro(RegistroMantenimiento r) => r.Texto(campos[0].Clave) ?? "";
        public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) =>
            Task.FromResult<IReadOnlyList<RegistroMantenimiento>>(Filas.Select(f => f.Copia()).ToList());
        public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto)
        {
            var g = registro.Copia();
            g.Clave ??= _siguiente++;
            Guardados.Add(g);
            Filas.RemoveAll(f => Equals(f.Clave, g.Clave));
            Filas.Add(g.Copia());
            return Task.FromResult(Resultado<RegistroMantenimiento>.Correcto(g));
        }
        public override Task<Resultado> EliminarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto)
        {
            Borrados.Add(registro.Clave);
            Filas.RemoveAll(f => Equals(f.Clave, registro.Clave));
            return Task.FromResult(Resultado.Correcto());
        }
    }

    private static RegistroMantenimiento Fila(object clave, params (string Campo, object? Valor)[] valores) =>
        new(clave, valores.ToDictionary(v => v.Campo, v => v.Valor));

    private static CampoMantenimiento Texto(string clave, bool obligatorio = false) => new(clave, clave) { Obligatorio = obligatorio };

    private static readonly CampoMantenimiento IdActividad = new("IdActividad", "Actividad", TipoCampo.Entero);

    private static (Falso FormasPago, Falso CuentasFormas, Falso Actividades, Falso Cambios, Falso Centros) Proveedores() => (
        new Falso("formaspago", "Formas de pago", [Texto("Nombre", obligatorio: true)], Fila(1, ("Nombre", "Transferencia")), Fila(2, ("Nombre", "Recibo"))),
        new Falso("formaspagosociedad", "Cuentas de las formas de pago", [Texto("Cuenta")], Fila(1, ("Cuenta", "5720001"))),
        new Falso("actividades", "Actividades (IVA)", [Texto("Nombre", obligatorio: true)], Fila(1, ("Nombre", "General")), Fila(2, ("Nombre", "Turístico"))),
        new Falso("cambiosdeduccion", "Cambios de deducción", [Texto("Desde", obligatorio: true), IdActividad with { Obligatorio = true }],
            Fila(10, ("Desde", "2026-01-01"), ("IdActividad", 1)), Fila(11, ("Desde", "2026-12-01"), ("IdActividad", 2))),
        new Falso("actividadcentros", "Actividad de los centros", [Texto("Centro"), IdActividad],
            Fila(20, ("Centro", "Oficina"), ("IdActividad", 1)), Fila(21, ("Centro", "Piso"), ("IdActividad", null))));

    private static async Task<PantallaMantenimientoVM> AbrirAsync(string clave, params IProveedorMantenimiento[] proveedores)
    {
        var pantalla = new PantallaMantenimientoVM(new ServicioMantenimiento(proveedores, () => Task.FromResult(true)), Ctx, (_, _, _, _) => 0, _ => { }, _ => new object());
        await pantalla.IniciarAsync(clave);
        return pantalla;
    }

    private static CampoEdicionVM Celda(FilaEditableVM fila, string clave) => fila.Celdas.Single(c => c.Clave == clave);

    [Fact]
    public async Task La_navegacion_va_por_areas_y_las_tablas_hijas_no_tienen_entrada()
    {
        var (fp, cfp, act, cam, cen) = Proveedores();
        var pantalla = await AbrirAsync("actividadcentros", fp, cfp, act, cam, cen);

        Assert.Equal(new[] { "Contabilidad e IVA", "Cobros y pagos" }, pantalla.Navegacion.Where(e => e.EsCategoria).Select(e => e.Texto));
        Assert.Equal(new[] { "actividades", "formaspago" }, pantalla.Navegacion.Where(e => !e.EsCategoria).Select(e => e.Proveedor!.Clave));
        // Pedir una tabla hija abre la ficha que la contiene.
        Assert.Equal("actividades", pantalla.Proveedor!.Clave);
    }

    [Fact]
    public async Task La_tabla_editable_no_guarda_nada_si_una_fila_esta_mal()
    {
        var (fp, cfp, act, cam, cen) = Proveedores();
        var pantalla = await AbrirAsync("formaspago", fp, cfp, act, cam, cen);
        Assert.True(pantalla.EsTablaEditable);
        var tabla = pantalla.TablaPrincipal!;
        // El uno a uno va en las columnas del final, con los valores de su tabla.
        Assert.Equal("Cuenta", tabla.Columnas[^1].Clave);
        Assert.Equal("5720001", Celda(tabla.Filas[0], "Cuenta").Texto);

        Celda(tabla.Filas[0], "Cuenta").Texto = "5720002";
        await tabla.AnadirAsync();
        Assert.Equal(3, tabla.Filas.Count);
        Assert.Equal(2, tabla.NumeroCambios);

        Assert.False(await pantalla.GuardarAsync());
        Assert.Empty(fp.Guardados);
        Assert.Empty(cfp.Guardados);
        Assert.True(pantalla.HayErrores);

        Celda(tabla.Filas[2], "Nombre").Texto = "Bizum";
        Assert.True(await pantalla.GuardarAsync());
        Assert.Equal(2, fp.Guardados.Count);
        Assert.Contains(cfp.Guardados, g => Equals(g.Clave, 1) && (string?)g["Cuenta"] == "5720002");
        Assert.False(pantalla.TieneCambios);
    }

    [Fact]
    public async Task Borrar_una_fila_de_la_tabla_editable_se_hace_al_guardar()
    {
        var (fp, cfp, act, cam, cen) = Proveedores();
        var pantalla = await AbrirAsync("formaspago", fp, cfp, act, cam, cen);
        var tabla = pantalla.TablaPrincipal!;
        tabla.Quitar(tabla.Filas[1]);
        Assert.Empty(fp.Borrados);
        Assert.Equal("1 cambio sin guardar", pantalla.TextoCambios);
        Assert.True(await pantalla.GuardarAsync());
        Assert.Equal(new object?[] { 2 }, fp.Borrados);
    }

    [Fact]
    public async Task La_tabla_hija_se_guarda_con_la_ficha_y_la_clave_del_padre()
    {
        var (fp, cfp, act, cam, cen) = Proveedores();
        var pantalla = await AbrirAsync("actividades", fp, cfp, act, cam, cen);
        Assert.Equal(new[] { "Cambios de deducción", "Centros de coste de la actividad" }, pantalla.Hijas.Select(h => h.Titulo));
        var cambios = pantalla.Hijas[0];
        // Solo las filas de la actividad abierta, y sin la columna que apunta al padre.
        Assert.Single(cambios.Filas);
        Assert.DoesNotContain(cambios.Columnas, c => c.Clave == "IdActividad");

        await cambios.AnadirAsync();
        Assert.False(await pantalla.GuardarAsync());
        Assert.Empty(cam.Guardados);

        Celda(cambios.Filas[1], "Desde").Texto = "2027-01-01";
        Assert.True(await pantalla.GuardarAsync());
        var g = Assert.Single(cam.Guardados);
        Assert.Equal(1, g["IdActividad"]);
        Assert.Empty(act.Guardados);
    }

    [Fact]
    public async Task En_un_registro_nuevo_las_filas_hijas_se_guardan_despues_con_su_clave()
    {
        var (fp, cfp, act, cam, cen) = Proveedores();
        var pantalla = await AbrirAsync("actividades", fp, cfp, act, cam, cen);
        pantalla.NuevoCommand.Execute(null);
        Assert.Empty(pantalla.Hijas[0].Filas);
        pantalla.Grupos.SelectMany(g => g.Campos).Single(c => c.Clave == "Nombre").Texto = "Locales";
        await pantalla.Hijas[0].AnadirAsync();
        Celda(pantalla.Hijas[0].Filas[0], "Desde").Texto = "2027-01-01";

        Assert.True(await pantalla.GuardarAsync());
        var nueva = Assert.Single(act.Guardados);
        Assert.Equal(nueva.Clave, Assert.Single(cam.Guardados)["IdActividad"]);
    }

    [Fact]
    public async Task En_una_tabla_de_enlaces_se_quita_y_se_elige_sin_borrar()
    {
        var (fp, cfp, act, cam, cen) = Proveedores();
        var pantalla = await AbrirAsync("actividades", fp, cfp, act, cam, cen);
        var centros = pantalla.Hijas[1];
        Assert.True(centros.Vincular);
        Assert.Equal("Oficina", Assert.Single(centros.Filas).Titulo);

        centros.Quitar(centros.Filas[0]);
        pantalla.ElegirRegistro = (_, _) => Task.FromResult<RegistroMantenimiento?>(cen.Filas.Single(f => Equals(f.Clave, 21)).Copia());
        await centros.AnadirAsync();
        Assert.Equal("Piso", Assert.Single(centros.Filas).Titulo);

        Assert.True(await pantalla.GuardarAsync());
        Assert.Empty(cen.Borrados);
        Assert.Null(cen.Guardados.Single(g => Equals(g.Clave, 20))["IdActividad"]);
        Assert.Equal(1, cen.Guardados.Single(g => Equals(g.Clave, 21))["IdActividad"]);
    }

    [Theory]
    [InlineData("Céntimos que se regularizan. Vacío: 1,00 €.", "1,00 €")]
    [InlineData("Carpeta de las facturas. Vacía: la de la empresa.", "la de la empresa")]
    [InlineData("Sin valor por defecto.", null)]
    public void La_marca_del_campo_vacio_sale_de_su_ayuda(string ayuda, string? marca) =>
        Assert.Equal(marca, CampoEdicionVM.MarcaDeAyuda(ayuda));

    [Theory]
    [InlineData("forma de pago", true)]
    [InlineData("serie", true)]
    [InlineData("actividad", true)]
    [InlineData("tipo de activo", false)]
    [InlineData("concepto", false)]
    public void El_boton_nuevo_concuerda_con_el_nombre(string nombre, bool femenino) =>
        Assert.Equal(femenino, PantallaMantenimientoVM.EsFemenino(nombre));
}
