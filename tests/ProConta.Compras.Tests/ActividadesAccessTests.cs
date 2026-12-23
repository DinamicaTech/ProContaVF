using ProConta.Compras.Mantenimiento;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Compras.Tests;

/// <summary>
/// Ficha de Catálogos › Actividades (IVA) contra una copia con datos sintéticos (contabilidad/procesos 2026-12-15): cada campo editable
/// que se guarda vuelve igual al releer la lista, y guardar otra vez sin tocarlos no los vacía. Antes, la lista solo leía código,
/// nombre, deducción, serie y «Activa»: las casillas de la bonificación del IS y de la relación a inquilinos volvían desmarcadas y los
/// datos del 390 se borraban al guardar.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Compras")]
public sealed class ActividadesAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoMantenimiento _ctx = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("Pruebas"));

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private readonly Dictionary<string, object?> Valores = new()
    {
        ["Codigo"] = "VIVIENDAS", ["Nombre"] = "Alquiler de viviendas", ["Deducible"] = (byte)0, ["SerieCuentaIva"] = "4726", ["Activa"] = true,
        ["BonificacionIS"] = true, ["RelacionInquilinos"] = true, ["Clave390"] = "A01", ["EpigrafeIae"] = "8611", ["Cnae"] = "6820", ["Orden390"] = 2,
    };

    private void Comprobar(RegistroMantenimiento r)
    {
        foreach (var (clave, esperado) in Valores)
            Assert.True(Equals(Convert.ToString(esperado), Convert.ToString(r[clave])), $"{clave}: esperaba {esperado} y la ficha enseña {r[clave] ?? "(vacío)"}");
    }

    [Fact]
    public async Task Todos_los_campos_editables_se_guardan_y_vuelven_al_releer()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var proveedor = new ProveedorActividades(Bd);

        // La prueba cubre todos los campos editables: uno nuevo en la ficha tiene que entrar aquí.
        var editables = proveedor.Campos.Where(c => !c.SoloLectura).Select(c => c.Clave).Order().ToList();
        Assert.Equal(Valores.Keys.Order().ToList(), editables);

        var nuevo = await proveedor.NuevoAsync(_ctx);
        foreach (var (clave, valor) in Valores) nuevo[clave] = valor;
        var alta = await proveedor.GuardarAsync(nuevo, _ctx);
        Assert.True(alta.EsCorrecto, alta.Error?.ToString());
        Comprobar(alta.Valor);

        // Guardar otra vez la ficha tal como se lee (cambiando solo el nombre) no vacía el resto.
        var leida = (await proveedor.ListarAsync(_ctx)).Single();
        Comprobar(leida);
        leida["Nombre"] = "Alquiler Viviendas";
        var cambio = await proveedor.GuardarAsync(leida, _ctx);
        Assert.True(cambio.EsCorrecto, cambio.Error?.ToString());
        Valores["Nombre"] = "Alquiler Viviendas";
        Comprobar((await proveedor.ListarAsync(_ctx)).Single());

        // Y desmarcar una casilla también se guarda.
        var otra = (await proveedor.ListarAsync(_ctx)).Single();
        otra["BonificacionIS"] = false;
        Assert.True((await proveedor.GuardarAsync(otra, _ctx)).EsCorrecto);
        Assert.False((await proveedor.ListarAsync(_ctx)).Single().Logico("BonificacionIS"));
    }

    [Fact]
    public async Task Un_epigrafe_con_punto_se_senala_en_su_campo_con_el_valor_corregido()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var proveedor = new ProveedorActividades(Bd);

        var nuevo = await proveedor.NuevoAsync(_ctx);
        foreach (var (clave, valor) in Valores) nuevo[clave] = valor;
        nuevo["EpigrafeIae"] = "861.1";
        var error = Assert.Single(proveedor.Validar(nuevo), e => e.Campo == "EpigrafeIae");
        Assert.Contains("escribe 8611", error.Mensaje);

        // La pantalla no guarda mientras haya errores de campo (ServicioMantenimiento). Con tres cifras, como el 845, guarda sin aviso.
        nuevo["EpigrafeIae"] = "845";
        Assert.DoesNotContain(proveedor.Validar(nuevo), e => e.Campo == "EpigrafeIae");
        Assert.True((await proveedor.GuardarAsync(nuevo, _ctx)).EsCorrecto);
        Assert.Equal("845", (await proveedor.ListarAsync(_ctx)).Single().Texto("EpigrafeIae"));
    }
}
