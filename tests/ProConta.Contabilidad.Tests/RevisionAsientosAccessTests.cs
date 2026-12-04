using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Diario;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>Marca de revisión de los asientos (contabilidad/pantalla-de-asientos 2026-12-04 10:57).</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class RevisionAsientosAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2025);
    private readonly Actor _actor = new("operador.prueba");
    private readonly IdentidadLote _lote = new("facturacion/factura-venta", "CONTABILIZAR_FACTURA", "FV-2025-0001");

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private MotorAsientosAccess Motor() => new(Bd);

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2025);
        foreach (var (codigo, nombre) in new[] { ("5720001", "Banco sintético"), ("7000001", "Ventas sintéticas"), ("4300001", "Cliente sintético") })
            Assert.True((await new CatalogoCuentasAccess(Bd).AltaAsync(_ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);
    }

    private Asiento Nuevo(decimal importe, string descripcion = "Venta sintética")
    {
        var a = new Asiento(_ctx, new DateTime(2025, 3, 1), descripcion);
        a.Apuntes.AddRange([Apunte.AlDebe("4300001", importe), Apunte.AlHaber("7000001", importe)]);
        return a;
    }

    /// <summary>El asiento tal como lo lee el Diario (y la pantalla Asientos).</summary>
    private async Task<AsientoDiario> LeerAsync(int idAsiento)
    {
        var fuente = new FuenteDiarioAccess(Bd);
        var datos = await fuente.CargarAsync("T01", await fuente.EjerciciosAsync("T01"));
        return datos.Asientos.Single(a => a.IdAsiento == idAsiento);
    }

    [Fact]
    public async Task Marcar_revisado_no_cambia_el_asiento_y_modificarlo_lo_quita()
    {
        await PrepararAsync();
        var motor = Motor();
        var alta = await motor.GuardarManualAsync(Nuevo(100m), _actor);
        Assert.True(alta.EsCorrecto, alta.Error?.ToString());
        var id = alta.Valor.IdAsiento;
        Assert.Equal(EstadoRevision.SinRevisar, (await LeerAsync(id)).Revision);   // un manual nace sin revisar

        var marcado = await motor.MarcarRevisionAsync([id], MarcaRevision.Revisado, _actor);
        Assert.True(marcado.EsCorrecto, marcado.Error?.ToString());
        Assert.Equal(1, marcado.Valor);
        var leido = await LeerAsync(id);
        Assert.Equal((EstadoRevision.Revisado, "operador.prueba"), (leido.Revision, leido.RevisadoPor));
        Assert.NotNull(leido.RevisadoEl);
        // No es un cambio contable: ni versión ni fecha de modificación.
        Assert.Equal((1, (DateTime?)null, false), (leido.Version, leido.ModificadoEl, leido.ModificadoAMano));

        var asiento = (await motor.ObtenerAsync(id))!;
        asiento.Descripcion = "Venta sintética corregida";
        Assert.True((await motor.GuardarManualAsync(asiento, _actor, "Texto")).EsCorrecto);
        leido = await LeerAsync(id);
        Assert.Equal(EstadoRevision.SinRevisar, leido.Revision);
        Assert.Null(leido.RevisadoPor);
        Assert.True(leido.ModificadoAMano);

        // Cambiar el concepto de un apunte también es modificarlo.
        Assert.True((await motor.MarcarRevisionAsync([id], MarcaRevision.Revisado, _actor)).EsCorrecto);
        var apunte = (await motor.ObtenerAsync(id))!.Apuntes[0].IdApunte;
        Assert.True((await motor.CambiarConceptoApuntesAsync([apunte], "Otro concepto", _actor, "Concepto")).EsCorrecto);
        Assert.Equal(EstadoRevision.SinRevisar, (await LeerAsync(id)).Revision);
    }

    [Fact]
    public async Task Un_automatico_sin_tocar_cuenta_como_revisado_y_deja_de_contar_al_modificarlo_a_mano()
    {
        await PrepararAsync();
        var motor = Motor();
        var lote = await motor.ReemplazarLoteAsync(_ctx, _lote, [Nuevo(121m, "Factura FV-2025-0001")], _actor, "Contabilizar factura");
        Assert.True(lote.EsCorrecto, lote.Error?.ToString());
        var id = lote.Valor.Single();
        Assert.Equal(EstadoRevision.RevisadoDeEntrada, (await LeerAsync(id)).Revision);

        // Regenerarlo desde su proceso no es tocarlo a mano.
        Assert.True((await motor.ReemplazarLoteAsync(_ctx, _lote, [Nuevo(150m, "Factura FV-2025-0001")], _actor, "Regenerar")).EsCorrecto);
        id = (await LeerIdsAsync()).Single();
        Assert.Equal(EstadoRevision.RevisadoDeEntrada, (await LeerAsync(id)).Revision);

        var apunte = (await motor.ObtenerAsync(id))!.Apuntes[0].IdApunte;
        Assert.True((await motor.CambiarConceptoApuntesAsync([apunte], "Concepto a mano", _actor, "Concepto")).EsCorrecto);
        var leido = await LeerAsync(id);
        Assert.True(leido.ModificadoAMano);
        Assert.Equal(EstadoRevision.SinRevisar, leido.Revision);

        // Al regenerarlo vuelve a ser el del proceso: sin modificar a mano y revisado de entrada.
        Assert.True((await motor.ReemplazarLoteAsync(_ctx, _lote, [Nuevo(150m, "Factura FV-2025-0001")], _actor, "Regenerar")).EsCorrecto);
        leido = await LeerAsync((await LeerIdsAsync()).Single());
        Assert.False(leido.ModificadoAMano);
        Assert.Equal(EstadoRevision.RevisadoDeEntrada, leido.Revision);
    }

    private Task<List<int>> LeerIdsAsync() =>
        Bd.EjecutarAsync(async s => (await s.ConsultarAsync("SELECT IdAsiento FROM Asientos", f => f.Entero("IdAsiento"))).ToList());

    [Fact]
    public async Task Para_revisar_guarda_la_nota_y_las_marcas_se_excluyen()
    {
        await PrepararAsync();
        var motor = Motor();
        var a = (await motor.GuardarManualAsync(Nuevo(10m), _actor)).Valor.IdAsiento;
        var b = (await motor.GuardarManualAsync(Nuevo(20m), _actor)).Valor.IdAsiento;

        Assert.Equal(2, (await motor.MarcarRevisionAsync([a, b, a], MarcaRevision.ParaRevisar, _actor, "  Mirar la cuenta  ")).Valor);
        var leido = await LeerAsync(a);
        Assert.Equal((EstadoRevision.ParaRevisar, "Mirar la cuenta", "operador.prueba"), (leido.Revision, leido.NotaParaRevisar, leido.ParaRevisarPor));

        // Revisado quita «para revisar» y su nota.
        Assert.True((await motor.MarcarRevisionAsync([a], MarcaRevision.Revisado, _actor)).EsCorrecto);
        leido = await LeerAsync(a);
        Assert.Equal((EstadoRevision.Revisado, (string?)null, (string?)null), (leido.Revision, leido.ParaRevisarPor, leido.NotaParaRevisar));
        // «Para revisar» quita el revisado; modificar el asiento no quita «para revisar».
        Assert.True((await motor.MarcarRevisionAsync([a], MarcaRevision.ParaRevisar, _actor)).EsCorrecto);
        leido = await LeerAsync(a);
        Assert.Equal((EstadoRevision.ParaRevisar, (string?)null, (string?)null), (leido.Revision, leido.RevisadoPor, leido.NotaParaRevisar));
        var asiento = (await motor.ObtenerAsync(a))!;
        asiento.Descripcion = "Otra";
        Assert.True((await motor.GuardarManualAsync(asiento, _actor, "Texto")).EsCorrecto);
        Assert.Equal(EstadoRevision.ParaRevisar, (await LeerAsync(a)).Revision);

        // Quitar la marca deja las dos vacías.
        Assert.True((await motor.MarcarRevisionAsync([a, b], MarcaRevision.Ninguna, _actor)).EsCorrecto);
        Assert.All([await LeerAsync(a), await LeerAsync(b)], x => Assert.Equal(EstadoRevision.SinRevisar, x.Revision));

        Assert.Equal("Asientos.NotaLarga", (await motor.MarcarRevisionAsync([a], MarcaRevision.ParaRevisar, _actor, new string('x', 256))).Error!.Codigo);
        Assert.Equal("Asientos.NoExiste", (await motor.MarcarRevisionAsync([a, 999999], MarcaRevision.Revisado, _actor)).Error!.Codigo);
        Assert.Null((await LeerAsync(a)).RevisadoPor);   // nada a medias
    }

    [Fact]
    public async Task Se_marca_con_el_trimestre_y_el_ejercicio_cerrados()
    {
        await PrepararAsync();
        var motor = Motor();
        var id = (await motor.GuardarManualAsync(Nuevo(10m), _actor)).Valor.IdAsiento;
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 2 WHERE IdSociedadEjercicio = 9001"));
        Assert.True((await motor.MarcarRevisionAsync([id], MarcaRevision.ParaRevisar, _actor, "Trimestre cerrado")).EsCorrecto);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET EjercicioCerrado = True WHERE IdSociedadEjercicio = 9001"));
        Assert.True((await motor.MarcarRevisionAsync([id], MarcaRevision.Revisado, _actor)).EsCorrecto);
        Assert.Equal(EstadoRevision.Revisado, (await LeerAsync(id)).Revision);
    }
}
