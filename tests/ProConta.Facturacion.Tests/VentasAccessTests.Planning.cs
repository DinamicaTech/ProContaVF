using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Planning de reservas contra la copia de pruebas (facturacion/reservas/planilla-de-reservas/planning, entrega 2): el código de acceso, su envío, la hora
/// de llegada, las notas y la tasa cobrada en metálico se guardan y la reimportación de Avaibook no los pisa.
/// </summary>
public sealed partial class VentasAccessTests
{
    [Fact]
    public async Task LoApuntadoEnElPlanningSeGuardaYLaReimportacionNoLoPisa()
    {
        await PrepararAsync();
        var servicio = Servicio();
        await OrigenAsync(servicio, "AIRBNB");
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO AlojamientosAvaibook (IdSociedad, IdExterno, IdActivo, Activo) VALUES ('T01', '377813', ?, True)", idActivo));
        var importador = new ImportadorAvaibook(Bd, servicio, new SinRed(), reloj: _reloj);
        var reserva = Reserva("P1", "Airbnb", new DateTime(2026, 2, 12), 4, 480m);
        Assert.Equal(1, (await importador.AplicarAsync("T01", [reserva], _actor)).Nuevas);
        var id = (await servicio.ListarAsync("T01")).Single(v => v.IdExterno == "P1").IdVentaPorFacturar;

        var codigo = await servicio.GuardarCodigoAccesoAsync(id, " 418 822 ");
        Assert.True(codigo.EsCorrecto, codigo.Error?.ToString());
        Assert.Equal("418822", codigo.Valor.CodigoAcceso);
        Assert.False((await servicio.GuardarCodigoAccesoAsync(id, "41A822")).EsCorrecto);
        var enviado = await servicio.MarcarCodigoEnviadoAsync(id, true);
        Assert.Equal(_reloj.Ahora, enviado.Valor.CodigoAccesoEnviado);
        var hora = await servicio.GuardarHoraLlegadaAsync(id, "18h30");
        Assert.Equal("18:30", hora.Valor.HoraLlegada);
        Assert.False((await servicio.GuardarHoraLlegadaAsync(id, "25:00")).EsCorrecto);
        var version = hora.Valor.Version;
        var notas = await servicio.GuardarNotasAsync(id, "Cuna");
        Assert.Equal("Cuna", notas.Valor.Notas);
        Assert.Equal(version + 1, notas.Valor.Version);

        // Tasa en metálico: no en el futuro ni a cero; se apunta sin transacción de PayPal y se puede quitar.
        Assert.False((await servicio.MarcarTasaEnMetalicoAsync(id, 15.40m, _reloj.Ahora.Date.AddDays(1))).EsCorrecto);
        Assert.False((await servicio.MarcarTasaEnMetalicoAsync(id, 0m, _reloj.Ahora.Date)).EsCorrecto);
        var metalico = await servicio.MarcarTasaEnMetalicoAsync(id, 15.40m, _reloj.Ahora.Date);
        Assert.True(metalico.EsCorrecto, metalico.Error?.ToString());
        Assert.True(metalico.Valor.TasaEnMetalico);
        Assert.Equal(15.40m, metalico.Valor.TasaCobrada);
        Assert.Null(metalico.Valor.TasaTransaccion);

        // Avaibook cambia el importe: la venta se actualiza y lo apuntado en el planning sigue.
        await importador.AplicarAsync("T01", [reserva with { TotalAmount = 520m }], _actor);
        var v = (await Bd.EjecutarAsync(s => RepositorioVentas.CargarAsync(s, id)))!;
        Assert.Equal(520m, v.Importe);
        Assert.Equal(("418822", (DateTime?)_reloj.Ahora, "18:30", "Cuna", true, (decimal?)15.40m),
            (v.CodigoAcceso, v.CodigoAccesoEnviado, v.HoraLlegada, v.Notas?.Trim(), v.TasaEnMetalico, v.TasaCobrada));

        // Cambiar el código quita la marca de enviado; quitar el metálico deja la tasa sin cobrar.
        var otro = await servicio.GuardarCodigoAccesoAsync(id, "730164");
        Assert.Null(otro.Valor.CodigoAccesoEnviado);
        var quitado = await servicio.QuitarTasaEnMetalicoAsync(id);
        Assert.True(quitado.EsCorrecto, quitado.Error?.ToString());
        Assert.False(quitado.Valor.TasaEnMetalico);
        Assert.Null(quitado.Valor.TasaCobrada);
    }
}
