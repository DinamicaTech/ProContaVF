using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Inicio.CierreMensual;
using ProConta.Inicio.Salud;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Inicio.Tests;

/// <summary>
/// Cierre mensual sobre una copia de la maestra con datos sintéticos (contabilidad/procesos/cierre-mensual 2026-12-26): marcar y quitar la marca,
/// notas de puntos dados por buenos y asientos grabados después de la revisión.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Inicio")]
public sealed class CierreMensualAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _c2026 = new("T01", 9002, 2026);
    private readonly Actor _actor = new("operador.prueba");
    // La revisión se guarda «hace un rato» para que los asientos de la prueba sean posteriores sin esperar.
    private static readonly DateTime Revision = DateTime.Now.AddMinutes(-10);

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private ServicioCierreMensual Servicio() => new(Bd, new FuenteSaludAccess(Bd), () => Revision);

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9002, "T01", 2026);
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("1000000", "Capital sintético"), ("5720001", "Banco sintético"), ("6290001", "Otros servicios") })
            Assert.True((await cuentas.AltaAsync(_c2026, new AltaCuenta(codigo, nombre))).EsCorrecto, codigo);
    }

    private async Task<int> AsientoAsync(DateTime fecha, string texto)
    {
        var a = new Asiento(_c2026, fecha, texto);
        a.Apuntes.AddRange([Apunte.AlDebe("6290001", 50m), Apunte.AlHaber("5720001", 50m)]);
        var r = await new MotorAsientosAccess(Bd).GuardarManualAsync(a, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdAsiento) FROM Asientos WHERE IdSociedadEjercicio = 9002")));
    }

    /// <summary>Un asiento descuadrado con fecha de febrero (dato antiguo que el motor no dejaría grabar): aviso grave de la Salud en ese mes.</summary>
    private Task DescuadradoEnFebreroAsync() => Bd.EjecutarAsync(async s =>
    {
        await s.EjecutarAsync("INSERT INTO Asientos (IdSociedadEjercicio, FechaContable, Descripcion, TipoAsiento, EstadoAsiento, TotalDebe, TotalHaber, OperadorCreacion, FechaHoraCreacion, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            9002, new DateTime(2026, 2, 10), "Descuadrado", (byte)0, (byte)1, 50m, 40m, "operador.prueba", Revision.AddDays(-30), 1);
        var id = await s.UltimoIdAsync();
        await s.EjecutarAsync("INSERT INTO Apuntes (IdAsiento, Orden, CuentaContable, ImporteDebe, ImporteHaber, TipoApunte, GeneradoAutomaticamente) VALUES (?, ?, ?, ?, ?, ?, ?)",
            id, (short)1, "6290001", 50m, null, (byte)0, false);
        await s.EjecutarAsync("INSERT INTO Apuntes (IdAsiento, Orden, CuentaContable, ImporteDebe, ImporteHaber, TipoApunte, GeneradoAutomaticamente) VALUES (?, ?, ?, ?, ?, ?, ?)",
            id, (short)2, "5720001", null, 40m, (byte)0, false);
        return 0;
    });

    [Fact]
    public async Task Un_mes_revisado_en_el_que_se_graba_un_asiento_pasa_a_cambiado_y_al_quitar_la_marca_vuelve_a_pendiente()
    {
        if (Revision.Year != 2026) return; // las fechas de la prueba son de 2026
        await PrepararAsync();
        var servicio = Servicio();
        var enero = (await servicio.ListaAsync("T01", 2026)).Meses[0];
        Assert.True(enero.NoSePuedeMarcar is null, enero.NoSePuedeMarcar + " · " + string.Join(" | ", enero.Puntos.Where(p => p.Pendiente).Select(p => $"{p.Definicion.Clave}: {p.Detalle}")));

        var marcar = await servicio.MarcarRevisadoAsync("T01", 2026, 1, _actor);
        Assert.True(marcar.EsCorrecto, marcar.Error?.ToString());
        var revisado = (await servicio.ListaAsync("T01", 2026)).Meses[0];
        Assert.Equal(EstadoMes.Revisado, revisado.Estado);
        Assert.Equal("operador.prueba", revisado.Revision!.Operador);

        var id = await AsientoAsync(new DateTime(2026, 1, 15), "Gasto de enero grabado tarde");
        var cambiado = (await servicio.ListaAsync("T01", 2026)).Meses[0];
        Assert.Equal(EstadoMes.CambiadoTrasRevisar, cambiado.Estado);
        var cambio = Assert.Single(cambiado.Cambios);
        Assert.Equal(id, cambio.IdAsiento);
        Assert.Equal(CambioAsiento.Grabado, cambio.Cambio);
        Assert.Contains("Gasto de enero grabado tarde", cambio.Texto);
        // Un asiento de otro mes no cambia enero.
        await AsientoAsync(new DateTime(2026, 3, 15), "Gasto de marzo");
        Assert.Single((await servicio.ListaAsync("T01", 2026)).Meses[0].Cambios);

        Assert.True((await servicio.QuitarMarcaAsync("T01", 2026, 1)).EsCorrecto);
        var pendiente = (await servicio.ListaAsync("T01", 2026)).Meses[0];
        Assert.Null(pendiente.Revision);
        Assert.Equal(EstadoMes.ListoParaRevisar, pendiente.Estado);
        Assert.Empty(pendiente.Cambios);
    }

    [Fact]
    public async Task Con_la_revision_de_la_salud_de_Inicio_da_la_misma_lista_sin_repetirla()
    {
        if (Revision.Year != 2026) return;
        await PrepararAsync();
        await DescuadradoEnFebreroAsync();
        await AsientoAsync(new DateTime(2026, 1, 20), "Gasto de enero");
        var servicio = Servicio();
        var salud = await new ServicioSalud(new FuenteSaludAccess(Bd), hoy: () => Revision).RevisarAsync("T01", 2026);
        var sola = await servicio.ListaAsync("T01", 2026);
        var conSalud = await servicio.ListaAsync("T01", 2026, salud);
        Assert.Equal(sola.Meses.Select(m => (m.Estado, m.Faltan)), conSalud.Meses.Select(m => (m.Estado, m.Faltan)));
        Assert.Equal(sola.Meses.SelectMany(m => m.Puntos.Select(p => (p.Estado, p.Detalle))), conSalud.Meses.SelectMany(m => m.Puntos.Select(p => (p.Estado, p.Detalle))));
        Assert.Equal(EstadoPunto.Falta, conSalud.Meses[1].Puntos[(int)PuntoCierre.Salud].Estado);
    }

    [Fact]
    public async Task Un_asiento_borrado_despues_de_revisar_tambien_cambia_el_mes()
    {
        if (Revision.Year != 2026) return;
        await PrepararAsync();
        var id = await AsientoAsync(new DateTime(2026, 1, 20), "Gasto que se borrará");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Asientos SET FechaHoraCreacion = ? WHERE IdAsiento = ?", Revision.AddDays(-1), id));
        var servicio = Servicio();
        Assert.True((await servicio.MarcarRevisadoAsync("T01", 2026, 1, _actor)).EsCorrecto);
        var motor = new MotorAsientosAccess(Bd);
        var version = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT Version FROM Asientos WHERE IdAsiento = ?", id)));
        var borrado = await motor.EliminarManualAsync(id, version, _actor, "Duplicado");
        Assert.True(borrado.EsCorrecto, borrado.Error?.ToString());
        var mes = (await servicio.ListaAsync("T01", 2026)).Meses[0];
        Assert.Equal(EstadoMes.CambiadoTrasRevisar, mes.Estado);
        Assert.Equal(CambioAsiento.Borrado, Assert.Single(mes.Cambios).Cambio);
    }

    [Fact]
    public async Task Un_mes_con_un_punto_en_falta_no_se_marca_hasta_darlo_por_bueno_y_la_nota_vale_solo_en_ese_mes()
    {
        if (Revision.Year != 2026) return;
        await PrepararAsync();
        await DescuadradoEnFebreroAsync();
        var servicio = Servicio();
        var febrero = (await servicio.ListaAsync("T01", 2026)).Meses[1];
        var salud = febrero.Puntos[(int)PuntoCierre.Salud];
        Assert.Equal(EstadoPunto.Falta, salud.Estado);
        Assert.Contains("descuadrado", salud.Detalle);

        var rechazo = await servicio.MarcarRevisadoAsync("T01", 2026, 2, _actor);
        Assert.False(rechazo.EsCorrecto);
        Assert.Contains("Quedan 1 punto", rechazo.Error!.Causa);

        Assert.False((await servicio.DarPorBuenoAsync("T01", 2026, 2, PuntoCierre.Salud, "  ", _actor)).EsCorrecto);
        Assert.True((await servicio.DarPorBuenoAsync("T01", 2026, 2, PuntoCierre.Salud, "Asiento del ERP que corrige la gestoría", _actor)).EsCorrecto);
        var lista = await servicio.ListaAsync("T01", 2026);
        var nota = lista.Meses[1].Puntos[(int)PuntoCierre.Salud];
        Assert.Equal(EstadoPunto.DadoPorBueno, nota.Estado);
        Assert.Equal("operador.prueba", nota.Nota!.Operador);
        Assert.Null(lista.Meses[1].NoSePuedeMarcar);
        Assert.True((await servicio.MarcarRevisadoAsync("T01", 2026, 2, _actor)).EsCorrecto);

        // Quitar el «dado por bueno» lo devuelve a falta.
        Assert.True((await servicio.QuitarDadoPorBuenoAsync("T01", 2026, 2, PuntoCierre.Salud)).EsCorrecto);
        Assert.Equal(EstadoPunto.Falta, (await servicio.ListaAsync("T01", 2026)).Meses[1].Puntos[(int)PuntoCierre.Salud].Estado);
    }
}
