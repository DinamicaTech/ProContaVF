using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Plantillas;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Pantalla «Palabras clave bancarias» de Parámetros y tablas (norma43/asignacion-cuentas/mantenimiento) contra una copia de pruebas con datos
/// inventados: el resumen de cada palabra (asignadas, encajes, variabilidad, último uso, solapes), activar y desactivar, y corregir sin línea.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Norma43")]
public sealed class MantenimientoPalabrasN43AccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private readonly Dictionary<string, int> _identidades = [];

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ServicioLineasN43 Servicio => new(Bd);

    private static Mov M(int dia, decimal importe, bool cargo, string concepto) => new(new DateTime(2026, 3, dia), importe, cargo, concepto, Comun: "02");

    /// <summary>
    /// Sociedad T01 (2026) con un banco y cuatro movimientos: tres recibos de luz y un cobro. La palabra «HOGAR 02» (6280001) asigna la
    /// segunda y queda contabilizada. Devuelve los Id de las líneas y el de la palabra.
    /// </summary>
    private async Task<(int[] Ids, int Hogar02)> PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var catalogo = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("5720001", "Banco uno ficticio"), ("6280001", "Suministros ficticios"), ("6290001", "Otros servicios ficticios") })
        {
            var c = await catalogo.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, EntidadOriginal, Oficina, Cuenta, Divisa, Nombre, Activa) VALUES (?, ?, ?, ?, ?, ?, ?)",
                "T01", "0049", "1500", "0012345678", "EUR", "Banco uno ficticio", true);
            var id = await s.UltimoIdAsync();
            return await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, FechaDesde) VALUES (?, ?, ?)",
                id, _identidades["5720001"], new DateTime(2000, 1, 1));
        });
        Mov[] movs = [M(2, 80.10m, true, "RECIBO LUZ FICTICIA HOGAR 01"), M(3, 82.40m, true, "RECIBO LUZ FICTICIA HOGAR 02"),
            M(4, 79.95m, true, "RECIBO LUZ FICTICIA HOGAR 03"), M(5, 500m, false, "TRANSFERENCIA DE CLIENTE FICTICIO")];
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", movs.Min(m => m.Fecha), movs.Max(m => m.Fecha), 1000m, "EMPRESA FICTICIA", movs).Bytes();
        Assert.Equal(VeredictoImportacion.Importable, (await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, "uno.n43", null, _actor)).Veredicto);
        var ids = (await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdLineaExtractoBancario FROM LineasExtractoBancario ORDER BY OrdinalMovimiento", f => f.Entero("IdLineaExtractoBancario")))).ToArray();

        var hogar02 = await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(null, "0049", "H", "HOGAR 02", null, _identidades["6280001"], null));
        Assert.True(hogar02.EsCorrecto);
        Assert.Equal(1, (await new AsignadorCuentasN43(Bd).AsignarAsync(_ctx)).Asignadas);
        var conciliacion = new ServicioConciliacionN43(Bd, new MotorAsientosAccess(Bd), new ServicioPlantillasAsiento(Bd));
        Assert.Equal(1, (await conciliacion.ContabilizarLineasAsync("T01", [ids[1]], _actor)).Hechas);
        return (ids, hogar02.Valor);
    }

    [Fact]
    public async Task El_resumen_da_las_lineas_asignadas_los_encajes_y_el_ultimo_uso()
    {
        var (ids, hogar02) = await PrepararAsync();
        var luz = await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(null, "0049", "H", "RECIBO LUZ", null, _identidades["6290001"], null));
        Assert.True(luz.EsCorrecto);

        var resumen = await Servicio.ResumenPalabrasAsync("T01");

        var h = Assert.Single(resumen, p => p.Id == hogar02);
        Assert.True(h.Activa);
        Assert.Equal(("6280001", "Suministros ficticios"), (h.Cuenta, h.NombreCuenta));
        Assert.Equal([ids[1]], h.Asignadas);
        Assert.Equal([ids[1]], h.Encaje.ConEsta);
        Assert.Equal(new DateTime(2026, 3, 3), h.UltimoUso);
        Assert.Equal(0, h.Variabilidad.Porcentaje);
        Assert.Empty(h.SeSolapaCon);
        // La nueva aún no ha asignado nada: encaja con las dos sin cuenta y con la que tiene la de «HOGAR 02».
        var l = Assert.Single(resumen, p => p.Id == luz.Valor);
        Assert.Empty(l.Asignadas);
        Assert.Null(l.UltimoUso);
        Assert.Null(l.Variabilidad.Porcentaje);
        Assert.Equal([ids[0], ids[2]], l.Encaje.SinCuenta.Order());
        Assert.Equal([ids[1]], l.Encaje.ConOtra);
    }

    [Fact]
    public async Task Dos_palabras_igual_de_concretas_con_cuentas_distintas_se_solapan()
    {
        var (_, hogar02) = await PrepararAsync();
        var luz = await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(null, "0049", "H", "RECIBO LUZ", null, _identidades["6290001"], null));
        // Mismas letras (9) que «RECIBO LUZ», mismo banco y otra cuenta: el motor no sabe cuál elegir.
        var fictic = await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(null, "0049", "H", "LUZ FICTIC", null, _identidades["6280001"], null));
        Assert.True(luz.EsCorrecto && fictic.EsCorrecto);

        var resumen = await Servicio.ResumenPalabrasAsync("T01");

        var l = Assert.Single(resumen, p => p.Id == luz.Valor);
        Assert.Equal(["«LUZ FICTIC»"], l.SeSolapaCon);
        Assert.Equal(3, l.LineasAmbiguas);
        Assert.Equal(["«RECIBO LUZ»"], Assert.Single(resumen, p => p.Id == fictic.Valor).SeSolapaCon);
        // «HOGAR 02» es menos concreta: no entra en el empate.
        Assert.Empty(Assert.Single(resumen, p => p.Id == hogar02).SeSolapaCon);

        // Desactivada, una deja de solaparse con la otra.
        Assert.True((await Servicio.ActivarPalabrasAsync("T01", [fictic.Valor], activa: false)).EsCorrecto);
        Assert.Empty(Assert.Single(await Servicio.ResumenPalabrasAsync("T01"), p => p.Id == luz.Valor).SeSolapaCon);
    }

    [Fact]
    public async Task Desactivar_conserva_las_lineas_y_activar_la_devuelve()
    {
        var (ids, hogar02) = await PrepararAsync();

        var r = await Servicio.ActivarPalabrasAsync("T01", [hogar02], activa: false);
        Assert.True(r.EsCorrecto);
        Assert.Contains("desactivada", r.Valor, StringComparison.Ordinal);
        var h = Assert.Single(await Servicio.ResumenPalabrasAsync("T01"), p => p.Id == hogar02);
        Assert.False(h.Activa);
        Assert.Equal([ids[1]], h.Asignadas);

        Assert.True((await Servicio.ActivarPalabrasAsync("T01", [hogar02], activa: true)).EsCorrecto);
        Assert.True(Assert.Single(await Servicio.ResumenPalabrasAsync("T01"), p => p.Id == hogar02).Activa);
        // Otra sociedad o una palabra borrada: no toca nada y lo explica.
        Assert.False((await Servicio.ActivarPalabrasAsync("OTRA", [hogar02], activa: false)).EsCorrecto);
        Assert.False((await Servicio.ActivarPalabrasAsync("T01", [999999], activa: false)).EsCorrecto);
    }

    [Fact]
    public async Task Corregir_sin_linea_valida_el_texto_y_la_cuenta_y_no_cambia_ninguna_linea()
    {
        var (ids, hogar02) = await PrepararAsync();

        Assert.False((await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(hogar02, "0049", "H", "  ", null, _identidades["6280001"], null))).EsCorrecto);
        Assert.False((await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(hogar02, "0049", "H", "HOGAR", null, null, null))).EsCorrecto);
        var r = await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(hogar02, "0049", "H", "HOGAR", null, _identidades["6290001"], null));
        Assert.True(r.EsCorrecto);
        Assert.Equal(hogar02, r.Valor);

        var h = Assert.Single(await Servicio.ResumenPalabrasAsync("T01"), p => p.Id == hogar02);
        Assert.Equal(("HOGAR", "6290001"), (h.PalabraClave, h.Cuenta));
        // La línea que asignó conserva su cuenta de antes hasta «Aplicar a todas», pero sigue siendo suya (no cuenta como «otra cuenta»).
        Assert.Equal([ids[1]], h.Asignadas);
        Assert.Equal([ids[1]], h.Encaje.ConEsta);
        Assert.Equal([ids[0], ids[2]], h.Encaje.SinCuenta.Order());
    }

    [Fact]
    public async Task Revisada_deja_de_ser_incidencia_hasta_que_se_corrige()
    {
        var (_, hogar02) = await PrepararAsync();
        var luz = await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(null, "0049", "H", "RECIBO LUZ", null, _identidades["6290001"], null));

        var r = await Servicio.MarcarRevisadasAsync("T01", [hogar02, luz.Valor], revisada: true, _actor);
        Assert.True(r.EsCorrecto);
        Assert.Contains("2 palabras clave marcadas como revisadas", r.Valor, StringComparison.Ordinal);
        var h = Assert.Single(await Servicio.ResumenPalabrasAsync("T01"), p => p.Id == hogar02);
        Assert.True(h.Revisada);
        Assert.Equal("Pruebas", h.RevisadaPor);
        Assert.Equal(DateTime.Today, h.RevisadaEl!.Value.Date);

        // Guardarla sin cambiar nada conserva la marca; cambiar la cuenta (o el texto, el banco o los movimientos) la quita.
        Assert.True((await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(hogar02, "0049", "H", "HOGAR 02", null, _identidades["6280001"], null))).EsCorrecto);
        Assert.True(Assert.Single(await Servicio.ResumenPalabrasAsync("T01"), p => p.Id == hogar02).Revisada);
        Assert.True((await Servicio.GuardarPalabraAsync("T01", new EdicionPalabraClaveN43(hogar02, "0049", "H", "HOGAR 02", null, _identidades["6290001"], null))).EsCorrecto);
        var resumen = await Servicio.ResumenPalabrasAsync("T01");
        Assert.False(Assert.Single(resumen, p => p.Id == hogar02).Revisada);
        Assert.Null(Assert.Single(resumen, p => p.Id == hogar02).RevisadaPor);
        Assert.True(Assert.Single(resumen, p => p.Id == luz.Valor).Revisada);

        Assert.True((await Servicio.MarcarRevisadasAsync("T01", [luz.Valor], revisada: false, _actor)).EsCorrecto);
        Assert.False(Assert.Single(await Servicio.ResumenPalabrasAsync("T01"), p => p.Id == luz.Valor).Revisada);
        Assert.False((await Servicio.MarcarRevisadasAsync("T01", [999999], revisada: true, _actor)).EsCorrecto);
    }

    [Fact]
    public void La_variabilidad_compara_cada_concepto_con_el_mas_habitual()
    {
        Assert.Null(VariabilidadN43.Calcular([]).Porcentaje);
        // Solo cambian las cifras: mismo grupo, 0 %.
        var iguales = VariabilidadN43.Calcular(["RECIBO LUZ FICTICIA HOGAR 01", "RECIBO LUZ FICTICIA HOGAR 02"]);
        Assert.Equal(0, iguales.Porcentaje);
        Assert.Equal(2, Assert.Single(iguales.Grupos).Lineas);

        var mezcla = VariabilidadN43.Calcular(["RECIBO LUZ FICTICIA HOGAR 01", "RECIBO LUZ FICTICIA HOGAR 02",
            "TRANSFERENCIA DE CLIENTE FICTICIO", "TRANSFERENCIA DE CLIENTE FICTICIO"]);
        Assert.Equal(50, mezcla.Porcentaje);
        Assert.True(mezcla.Porcentaje >= VariabilidadN43.Umbral);
        Assert.Equal(2, mezcla.Grupos.Count);
        Assert.False(mezcla.Grupos[0].SeSale);
        Assert.StartsWith("RECIBO LUZ", mezcla.Grupos[0].Concepto, StringComparison.Ordinal);
        Assert.True(mezcla.Grupos[1].SeSale);
    }
}
