using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Plantillas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>Mantenimiento de plantillas de asiento contra una copia de la BD de pruebas (contabilidad/plantillas-asiento/mantenimiento).</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class MantenimientoPlantillasAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2025);
    private bool _puedeEditar = true;

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ServicioMantenimientoPlantillas Servicio() => new(Bd, () => Task.FromResult(_puedeEditar));

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2025);
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("6220001", "Reparaciones sintéticas"), ("5720001", "Banco sintético") })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);
    }

    private async Task<ResumenPlantilla> DeSerieAsync(string clave) => (await Servicio().ListarAsync("T01")).Single(r => r.Plantilla.ClaveSerie == clave);

    private Task<int> ContarAsync(string sql, params object?[] p) =>
        Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(sql, p), CultureInfo.InvariantCulture));

    [Fact]
    public async Task LasOchoDeSerieTienenSuClaveYSeListanConSusUsos()
    {
        await PrepararAsync();
        var lista = await Servicio().ListarAsync("T01");
        Assert.Equal(CatalogoSerie.Plantillas.Select(p => p.ClaveSerie).Order(), lista.Where(r => r.Plantilla.EsDeSerie).Select(r => r.Plantilla.ClaveSerie).Order());
        Assert.All(lista, r => Assert.False(r.Cambiada, r.Plantilla.Nombre));
        Assert.All(lista, r => Assert.Equal(0, r.Usos));
        Assert.Contains(lista, r => r.Plantilla.Tipo == TipoPlantilla.Sistema);
    }

    [Fact]
    public async Task GuardarUnaGuiaNuevaYCambiarlaYConErroresNoGrabaNada()
    {
        await PrepararAsync();
        var serie = (await DeSerieAsync("pago-tesoreria")).Plantilla;
        var guia = ServicioMantenimientoPlantillas.Duplicar(serie, "Pago en efectivo", ClasePlantilla.Guia, OrigenPlantilla.Ninguno, 90);
        guia = guia with
        {
            // Una guía no tiene campos de origen: la cuenta, el valor propuesto y el concepto pasan a ser fijos.
            Datos = [guia.Datos[0] with { ValorPropuesto = null }],
            Lineas = [guia.Lineas[0] with { Cuenta = "\"6220001\"", Concepto = "\"Pago en efectivo\"" }, guia.Lineas[1] with { Concepto = "\"Pago en efectivo\"" }],
            Ejemplo = EjemploConDato(guia, "ImportePago", "50"),
        };
        var r = await Servicio().GuardarAsync(guia);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores));
        var guardada = r.Valor!;
        Assert.True(guardada.IdPlantilla > 0);
        Assert.Null(guardada.ClaveSerie);
        Assert.Equal((ClasePlantilla.Guia, OrigenPlantilla.Ninguno, 2), (guardada.Clase, guardada.Origen, guardada.Lineas.Count));

        var antes = await ContarAsync("SELECT COUNT(*) FROM PlantillasAsiento");
        var mala = await Servicio().GuardarAsync(guardada with { Nombre = "", Lineas = [guardada.Lineas[0] with { Importe = "ImportPago" }, guardada.Lineas[1]] });
        Assert.False(mala.EsCorrecto);
        Assert.True(mala.Errores.Count >= 2);
        Assert.Contains(mala.Errores, e => e.Mensaje.Contains("ImportePago"));
        Assert.Equal(antes, await ContarAsync("SELECT COUNT(*) FROM PlantillasAsiento"));
        Assert.Equal("Pago en efectivo", (await Servicio().ObtenerAsync(guardada.IdPlantilla))!.Nombre);

        // El mismo nombre que otra no se admite.
        var repetida = await Servicio().GuardarAsync(guardada with { IdPlantilla = 0, Nombre = "Anular asiento" });
        Assert.Contains(repetida.Errores, e => e.Codigo == "Plantillas.NombreRepetido");
    }

    private static string EjemploConDato(PlantillaAsiento p, string dato, string valor)
    {
        var e = EjemploEditable.Leer(p.Ejemplo);
        e.Datos[dato] = valor;
        return e.Json(p.Origen, p.Datos.Select(d => d.Nombre));
    }

    [Fact]
    public async Task SoloSeEliminaLaQueNingunAsientoUsaYLaUsadaSeDesactiva()
    {
        await PrepararAsync();
        var anular = (await DeSerieAsync("anular-asiento")).Plantilla;
        var pasar = (await DeSerieAsync("pasar-saldo-otra-cuenta")).Plantilla;
        var a = new Asiento(_ctx, new DateTime(2025, 2, 10), "Hecho con plantilla");
        a.Apuntes.AddRange([Apunte.AlDebe("6220001", 10m, "x"), Apunte.AlHaber("5720001", 10m, "x")]);
        a.IdPlantilla = anular.IdPlantilla;
        Assert.True((await new MotorAsientosAccess(Bd).GuardarManualAsync(a, new Actor("operador.prueba"))).EsCorrecto);
        Assert.Equal(1, (await DeSerieAsync("anular-asiento")).Usos);

        var r = await Servicio().EliminarAsync([anular.IdPlantilla, pasar.IdPlantilla]);
        Assert.False(r.EsCorrecto);
        Assert.Contains("Desactívala", Assert.Single(r.Errores).TextoOperador());
        Assert.NotNull(await Servicio().ObtenerAsync(pasar.IdPlantilla)); // todo o nada

        Assert.True((await Servicio().ActivarAsync([anular.IdPlantilla], false)).EsCorrecto);
        Assert.False((await Servicio().ObtenerAsync(anular.IdPlantilla))!.Activa);

        Assert.True((await Servicio().EliminarAsync([pasar.IdPlantilla])).EsCorrecto);
        Assert.Null(await Servicio().ObtenerAsync(pasar.IdPlantilla));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM PlantillasAsientoLineas WHERE IdPlantillaAsiento = ?", pasar.IdPlantilla));
    }

    [Fact]
    public async Task VolverALaVersionDeSerieDeshaceLosCambiosYConservaSiEstaActiva()
    {
        await PrepararAsync();
        var p = (await DeSerieAsync("pago-tesoreria")).Plantilla;
        var (renombrada, _) = ServicioMantenimientoPlantillas.RenombrarDato(p, "ImportePago", "Pagado");
        var r = await Servicio().GuardarAsync(renombrada with { Descripcion = "Mi versión", Activa = false });
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores));
        Assert.Equal("pago-tesoreria", r.Valor!.ClaveSerie);
        Assert.True((await DeSerieAsync("pago-tesoreria")).Cambiada);

        var vuelta = await Servicio().VolverASerieAsync(p.IdPlantilla);
        Assert.True(vuelta.EsCorrecto, string.Join(" | ", vuelta.Errores));
        Assert.Equal(("ImportePago", false), (vuelta.Valor!.Datos[0].Nombre, vuelta.Valor.Activa));
        Assert.False((await DeSerieAsync("pago-tesoreria")).Cambiada);
        Assert.Equal(CatalogoSerie.DeClave("pago-tesoreria")!.Descripcion, vuelta.Valor.Descripcion);

        // Una propia no tiene versión de serie.
        var propia = await Servicio().GuardarAsync(ServicioMantenimientoPlantillas.Duplicar(p, "Copia propia", ClasePlantilla.Correccion, OrigenPlantilla.Apunte, 99));
        Assert.True(propia.EsCorrecto, string.Join(" | ", propia.Errores));
        Assert.Equal("Plantillas.NoEsDeSerie", Assert.Single((await Servicio().VolverASerieAsync(propia.Valor!.IdPlantilla)).Errores).Codigo);
    }

    [Fact]
    public async Task LaDeSistemaYSinPermisoNoSeCambian()
    {
        await PrepararAsync();
        var nomina = (await Servicio().ListarAsync("T01")).First(r => r.Plantilla.Tipo == TipoPlantilla.Sistema).Plantilla;
        Assert.Equal("Plantillas.Sistema", Assert.Single((await Servicio().GuardarAsync(nomina with { Descripcion = "x" })).Errores).Codigo);
        Assert.False((await Servicio().EliminarAsync([nomina.IdPlantilla])).EsCorrecto);

        _puedeEditar = false;
        var p = (await DeSerieAsync("anular-asiento")).Plantilla;
        Assert.Equal("Plantillas.SinPermiso", Assert.Single((await Servicio().GuardarAsync(p with { Descripcion = "x" })).Errores).Codigo);
        Assert.Equal("Plantillas.SinPermiso", Assert.Single((await Servicio().ActivarAsync([p.IdPlantilla], false)).Errores).Codigo);
    }
}
