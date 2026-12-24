using ProConta.Contabilidad.Asientos;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Contratos;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Organizacion.Sociedades;
using ProConta.Terceros;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Baja de contrato (facturacion/contratos/baja-de-contrato) contra una copia de pruebas con datos sintéticos: plantillas de baja sembradas,
/// acuerdo de baja, confirmación (fecha final de la programada, última cuota, fianza y tarea) y deshacer.
/// </summary>
public sealed partial class ContratosAccessTests
{
    private ServicioProgramadas Programadas()
    {
        var sociedades = new ServicioSociedadesAccess(Bd);
        var contabilizador = new ContabilizadorVentas(Bd, new MotorAsientosAccess(Bd, reloj: _reloj), Cuentas, Roles, sociedades, _reloj);
        var facturas = new ServicioFacturas(Bd, sociedades, new RepositorioTercerosAccess(Bd, _reloj), Roles, Cuentas, contabilizador, reloj: _reloj);
        return new ServicioProgramadas(Bd, sociedades, facturas, reloj: _reloj);
    }

    private static string Errores<T>(ProConta.Nucleo.Resultados.Resultado<T> r) => string.Join(" | ", r.Errores.Select(e => e.TextoOperador()));

    /// <summary>
    /// Un contrato con su programada (y su primera factura en borrador), las facturas generadas hasta <paramref name="generarHasta"/> y su acuerdo de
    /// baja guardado y generado, listo para confirmar.
    /// </summary>
    private async Task<(ServicioContratos Servicio, ContratoAlquiler Origen, ContratoAlquiler Acuerdo)> AcuerdoAsync(DateTime inicio, DateTime efecto, string ultimoMes = UltimoMesBaja.Completo,
        DateTime? generarHasta = null, Action<DatosBaja>? cambiar = null, bool generar = true)
    {
        await PrepararAsync();
        var servicio = Servicio();
        var c = await NuevoAsync(servicio);
        c.FechaInicio = inicio;
        var alta = await servicio.GuardarAsync(c, _actor, _ctx);
        Assert.True(alta.EsCorrecto, Errores(alta));
        var origen = alta.Valor.Contrato;
        Assert.NotNull(origen.IdFacturaProgramada);
        if (generarHasta is { } hasta)
        {
            var lote = await Programadas().GenerarAsync(_ctx, hasta, [origen.IdFacturaProgramada!.Value], _actor);
            Assert.True(lote.EsCorrecto && lote.Valor.SinIncidencias, lote.EsCorrecto ? string.Join(" | ", lote.Valor.Incidencias) : Errores(lote));
        }

        var preparado = await servicio.PrepararBajaAsync(origen.Id);
        Assert.True(preparado.EsCorrecto, Errores(preparado));
        var baja = preparado.Valor;
        baja.Baja!.FechaEfecto = efecto;
        baja.Baja.UltimoMes = ultimoMes;
        baja.Baja.IbanDevolucion = "ES00 0000 0000 0000 0000 0000";
        cambiar?.Invoke(baja.Baja);
        var guardado = await servicio.GuardarAsync(baja, _actor, _ctx);
        Assert.True(guardado.EsCorrecto, Errores(guardado));
        if (generar)
        {
            var g = await servicio.GenerarAsync(guardado.Valor.Contrato.Id, FormatoContrato.Word, _actor, _ctx);
            Assert.True(g.EsCorrecto, Errores(g));
        }
        return (servicio, (await servicio.CargarAsync(origen.Id))!, (await servicio.CargarAsync(guardado.Valor.Contrato.Id))!);
    }

    [Fact]
    public async Task La_migracion_siembra_una_plantilla_de_baja_por_tipo_y_no_se_ofrece_para_contratos_nuevos()
    {
        var b = await Servicio().BibliotecaAsync();
        Assert.Equal(["baja-vivienda", "baja-local"], b.TiposBaja.Select(t => t.Codigo));
        Assert.Equal(b.Tipo("baja-vivienda")!.Id, b.Tipo("vivienda")!.IdTipoBaja);
        Assert.Equal(b.Tipo("baja-local")!.Id, b.Tipo("local")!.IdTipoBaja);
        Assert.DoesNotContain(b.TiposAlta, t => t.EsBaja);
        foreach (var t in b.TiposBaja)
        {
            var secciones = b.Secciones(t.Id);
            Assert.Equal("Exponen", secciones.Single(s => s.Especial == SeccionesEspeciales.Manifiestan).Titulo);
            var clausulas = secciones.SelectMany(s => b.De(s.Id)).ToList();
            Assert.Contains(clausulas, c => c.Condicion == "Fianza=Devolucion");
            Assert.Contains(clausulas, c => c.Condicion == "Fianza=Traspaso");
            // Todos los campos de las plantillas de serie existen, y ninguna trae datos personales de los ejemplos.
            Assert.All(clausulas, c => Assert.Empty(CamposContrato.Desconocidos(c.Texto)));
        }
    }

    [Fact]
    public async Task El_acuerdo_de_baja_nace_del_contrato_y_su_documento_sale_completo_con_la_fianza()
    {
        var (servicio, origen, acuerdo) = await AcuerdoAsync(new DateTime(2026, 10, 1), new DateTime(2027, 1, 15), cambiar: b => { b.ImporteRetenido = 200m; b.MotivoRetencion = "la reparación de una persiana"; });
        var biblioteca = await servicio.BibliotecaAsync();
        Assert.Equal(biblioteca.Tipo("baja-vivienda")!.Id, acuerdo.IdTipoContrato);
        Assert.Equal(origen.Id, acuerdo.Baja!.IdContratoOrigen);
        Assert.Equal(1560m, acuerdo.Baja.ImporteFianza);                                   // fianza y garantía de la vivienda: 780 × (1 + 1)
        Assert.Equal(1360m, acuerdo.Baja.ADevolver);
        Assert.Equal([PapelesContrato.Arrendatario], acuerdo.Personas.Select(p => p.Papel)); // los avalistas no firman la baja
        Assert.Null(acuerdo.IdFacturaProgramada);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasProgramadas"));
        Assert.False(origen.EstaDeBaja);                                                     // sigue vigente hasta que se confirma

        var texto = DocumentoContrato.DesdeJson(acuerdo.DocumentoGenerado)!.TextoPlano;
        Assert.Contains("15 de enero de 2027", texto);
        Assert.Contains("1 de octubre de 2026", texto);
        Assert.Contains("la renuncia de la parte arrendataria", texto);
        Assert.Contains("MIL TRESCIENTOS SESENTA EUROS", texto);
        Assert.Contains("la reparación de una persiana", texto);
        Assert.Contains("Resumen de la baja", texto);
        Assert.DoesNotContain("Resumen del contrato", texto);
        Assert.DoesNotContain("{", texto);

        // «Dar de baja…» otra vez abre el mismo acuerdo; y el contrato no se elimina mientras lo tenga.
        Assert.Equal(acuerdo.Id, (await servicio.PrepararBajaAsync(origen.Id)).Valor.Id);
        var eliminar = await servicio.EliminarAsync(origen.Id, origen.Version);
        Assert.Equal("Bajas.EliminarConAcuerdo", eliminar.Error!.Codigo);
        var filas = await servicio.ListarAsync("T01");
        Assert.Equal(acuerdo.Id, filas.Single(f => f.Id == origen.Id).IdAcuerdoBaja);
        Assert.True(filas.Single(f => f.Id == acuerdo.Id).EsBaja);
    }

    [Fact]
    public async Task Baja_a_mitad_de_mes_deja_como_ultima_factura_la_del_dia_1_de_ese_mes()
    {
        var (servicio, origen, acuerdo) = await AcuerdoAsync(new DateTime(2026, 10, 1), new DateTime(2027, 1, 15));
        var r = await servicio.ConfirmarBajaAsync(acuerdo.Id, _actor, _ctx);
        Assert.True(r.EsCorrecto, Errores(r));

        var p = (await Programadas().ObtenerAsync(origen.IdFacturaProgramada!.Value))!;
        Assert.Equal(new DateTime(2027, 1, 15), p.FechaFin);
        var emisiones = Enumerable.Range(0, 12).Where(p.ExisteVencimiento).Select(i => p.Emision(i)!.Value).ToList();
        Assert.Equal(new DateTime(2027, 1, 1), emisiones[^1]);                              // la del día 1 del mes de la baja es la última
        Assert.Equal(4, emisiones.Count);                                                   // octubre, noviembre, diciembre y enero
        Assert.Contains("la del 01/01/2027, que será la última", r.Valor.Mensaje);

        var dado = (await servicio.CargarAsync(origen.Id))!;
        Assert.True(dado.EstaDeBaja);
        Assert.Equal(new DateTime(2027, 1, 15), dado.FechaBaja);
        Assert.True(r.Valor.Acuerdo.Baja!.Confirmada);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Facturas"));                     // no genera ni toca facturas

        // Fianza: queda su destino y una tarea para devolverla a los 30 días.
        Assert.Equal(DestinosFianza.Devolucion, r.Valor.Acuerdo.Baja.DestinoFianza);
        var tarea = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT Titulo, Vencimiento, IdContratoAlquiler FROM Tareas WHERE IdTarea = ?",
            f => (Titulo: f.Texto("Titulo"), Vence: f.FechaNula("Vencimiento"), Contrato: f.EnteroNulo("IdContratoAlquiler")), r.Valor.Acuerdo.Baja.IdTareaFianza));
        Assert.Equal(($"Devolver la fianza de {origen.Rotulo}", new DateTime(2027, 2, 14), origen.Id), (tarea.Titulo, tarea.Vence!.Value, tarea.Contrato!.Value));

        // Confirmada, ya no se cambia ni se elimina, ni se confirma dos veces.
        Assert.Equal("Bajas.YaConfirmada", (await servicio.GuardarAsync(r.Valor.Acuerdo, _actor, _ctx)).Error!.Codigo);
        Assert.Equal("Bajas.EliminarConfirmada", (await servicio.EliminarAsync(acuerdo.Id, r.Valor.Acuerdo.Version)).Error!.Codigo);
        Assert.Equal("Bajas.YaConfirmada", (await servicio.ConfirmarBajaAsync(acuerdo.Id, _actor, _ctx)).Error!.Codigo);
    }

    [Fact]
    public async Task Baja_el_dia_1_no_genera_la_factura_de_ese_mes()
    {
        var (servicio, origen, acuerdo) = await AcuerdoAsync(new DateTime(2026, 10, 1), new DateTime(2027, 1, 1), ultimoMes: UltimoMesBaja.Prorrata);
        var r = await servicio.ConfirmarBajaAsync(acuerdo.Id, _actor, _ctx);
        Assert.True(r.EsCorrecto, Errores(r));

        var p = (await Programadas().ObtenerAsync(origen.IdFacturaProgramada!.Value))!;
        Assert.Equal(new DateTime(2026, 12, 31), p.FechaFin);
        var emisiones = Enumerable.Range(0, 12).Where(p.ExisteVencimiento).Select(i => p.Emision(i)!.Value).ToList();
        Assert.Equal(new DateTime(2026, 12, 1), emisiones[^1]);                             // la de enero ya no existe
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Facturas"));                     // en día 1 no hay nada que prorratear

        // Generar todo lo pendiente después no pasa de diciembre.
        var lote = await Programadas().GenerarAsync(_ctx, new DateTime(2027, 6, 30), [p.IdFacturaProgramada], _actor);
        Assert.True(lote.EsCorrecto, Errores(lote));
        Assert.Equal(new DateTime(2026, 12, 1), lote.Valor.Facturas.Max(f => f.Vencimiento));
        Assert.True((await Programadas().ObtenerAsync(p.IdFacturaProgramada))!.Finalizada);
    }

    [Fact]
    public async Task Prorrata_genera_en_borrador_la_ultima_cuota_por_los_dias_hasta_la_baja()
    {
        // Octubre y noviembre ya generados: el mes de la baja (diciembre) está sin facturar.
        var (servicio, origen, acuerdo) = await AcuerdoAsync(new DateTime(2026, 10, 1), new DateTime(2026, 12, 16), UltimoMesBaja.Prorrata, generarHasta: new DateTime(2026, 11, 30));
        var r = await servicio.ConfirmarBajaAsync(acuerdo.Id, _actor, _ctx);
        Assert.True(r.EsCorrecto, Errores(r));

        var ultima = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            "SELECT TOP 1 f.EstadoFactura, f.FechaInicioValidez, f.FechaFinValidez, l.PrecioUnitario, l.Descripcion FROM Facturas AS f INNER JOIN LineasFactura AS l ON f.IdFactura = l.IdFactura " +
            "WHERE f.FechaProgramadaOrigen = ? ORDER BY f.IdFactura DESC",
            f => (Estado: f.Entero("EstadoFactura"), Desde: f.FechaNula("FechaInicioValidez"), Hasta: f.FechaNula("FechaFinValidez"), Precio: f.DecimalNulo("PrecioUnitario"), Texto: f.Texto("Descripcion")),
            new DateTime(2026, 12, 1)));
        Assert.Equal((int)EstadoFactura.Borrador, ultima.Estado);
        Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 12, 15)), (ultima.Desde!.Value, ultima.Hasta!.Value));
        Assert.Equal(377.42m, ultima.Precio);                                               // 780 × 15 / 31 = 377,419…
        Assert.Contains("Última cuota: 15 de 31 días", ultima.Texto);
        Assert.Equal(3, await Contar("SELECT COUNT(*) FROM Facturas"));

        var p = (await Programadas().ObtenerAsync(origen.IdFacturaProgramada!.Value))!;
        Assert.True(p.Finalizada);
        Assert.Equal(780m, p.Plantilla.Lineas[0].PrecioUnitario);                           // la plantilla no cambia
        Assert.Contains("última factura", r.Valor.Mensaje);
    }

    [Fact]
    public async Task Con_el_mes_de_la_baja_ya_facturado_no_se_genera_ni_se_modifica_ninguna_factura()
    {
        // Octubre, noviembre y diciembre ya generados; la baja es el 16 de octubre.
        var (servicio, origen, acuerdo) = await AcuerdoAsync(new DateTime(2026, 10, 1), new DateTime(2026, 10, 16), UltimoMesBaja.Prorrata, generarHasta: new DateTime(2026, 12, 1));
        var antes = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT f.IdFactura, f.FechaFinValidez, f.Version FROM Facturas AS f ORDER BY f.IdFactura",
            f => (f.Entero("IdFactura"), f.FechaNula("FechaFinValidez"), f.Entero("Version"))));
        Assert.Equal(3, antes.Count);

        var r = await servicio.ConfirmarBajaAsync(acuerdo.Id, _actor, _ctx);
        Assert.True(r.EsCorrecto, Errores(r));
        var despues = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT f.IdFactura, f.FechaFinValidez, f.Version FROM Facturas AS f ORDER BY f.IdFactura",
            f => (f.Entero("IdFactura"), f.FechaNula("FechaFinValidez"), f.Entero("Version"))));
        Assert.Equal(antes, despues);
        Assert.Contains("ya estaba facturado", r.Valor.Mensaje);
        Assert.Contains("2 facturas generadas de después de la baja", r.Valor.Mensaje);      // noviembre y diciembre: solo se enseñan
        Assert.True((await Programadas().ObtenerAsync(origen.IdFacturaProgramada!.Value))!.Finalizada);
    }

    [Fact]
    public async Task Sin_acuerdo_generado_no_se_confirma_y_deshacer_devuelve_el_contrato_y_la_programada()
    {
        var (servicio, origen, acuerdo) = await AcuerdoAsync(new DateTime(2026, 10, 1), new DateTime(2027, 1, 15), generar: false,
            cambiar: b => b.DestinoFianza = DestinosFianza.Retencion);
        Assert.Equal("Bajas.SinDocumento", (await servicio.ConfirmarBajaAsync(acuerdo.Id, _actor, _ctx)).Error!.Codigo);
        Assert.Null((await Programadas().ObtenerAsync(origen.IdFacturaProgramada!.Value))!.FechaFin);

        Assert.True((await servicio.GenerarAsync(acuerdo.Id, FormatoContrato.Word, _actor, _ctx)).EsCorrecto);
        var r = await servicio.ConfirmarBajaAsync(acuerdo.Id, _actor, _ctx);
        Assert.True(r.EsCorrecto, Errores(r));
        Assert.Null(r.Valor.Acuerdo.Baja!.IdTareaFianza);                                   // el arrendador se la queda: no hay nada que devolver
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Tareas"));
        Assert.Contains("el arrendador se queda", r.Valor.Mensaje);

        var d = await servicio.DeshacerBajaAsync(acuerdo.Id, _actor);
        Assert.True(d.EsCorrecto, Errores(d));
        Assert.False(d.Valor.Acuerdo.Baja!.Confirmada);
        var vuelto = (await servicio.CargarAsync(origen.Id))!;
        Assert.Equal(origen.Estado, vuelto.Estado);
        Assert.Null(vuelto.FechaBaja);
        Assert.Null((await Programadas().ObtenerAsync(origen.IdFacturaProgramada!.Value))!.FechaFin);
        Assert.Equal("Bajas.NoConfirmada", (await servicio.DeshacerBajaAsync(acuerdo.Id, _actor)).Error!.Codigo);

        // Sin confirmar, el acuerdo se elimina y el contrato vuelve a no tener baja.
        Assert.True((await servicio.EliminarAsync(acuerdo.Id, d.Valor.Acuerdo.Version)).EsCorrecto);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM ContratosAlquilerBajas"));
        Assert.Null(await servicio.AcuerdoDeBajaAsync(origen.Id));
    }

    [Fact]
    public async Task La_baja_de_un_local_usa_su_plantilla_y_el_traspaso_de_la_fianza_al_contrato_nuevo()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var c = await NuevoAsync(servicio, "local");
        c.CrearProgramada = false;
        c.FechaInicio = new DateTime(2025, 3, 1);
        c.FechaFirma = new DateTime(2025, 2, 20);
        var alta = await servicio.GuardarAsync(c, _actor, _ctx);
        Assert.True(alta.EsCorrecto, Errores(alta));

        var baja = (await servicio.PrepararBajaAsync(alta.Valor.Contrato.Id)).Valor;
        var biblioteca = await servicio.BibliotecaAsync();
        Assert.Equal(biblioteca.Tipo("baja-local")!.Id, baja.IdTipoContrato);
        Assert.Equal(1560m, baja.Baja!.ImporteFianza);                                      // local: 2 mensualidades de fianza
        Assert.Equal(new DateTime(2027, 1, 1), baja.Baja.FechaEfecto);                      // se propone el día 1 del mes siguiente
        baja.Baja.DestinoFianza = DestinosFianza.Traspaso;
        baja.Baja.ConContinuidad = true;
        baja.Baja.ConDesperfectos = true;
        baja.Baja.Desperfectos = "Una baldosa rota en la entrada.";
        var (doc, _) = await servicio.ComponerAsync(baja, biblioteca, _ctx.IdSociedadEjercicio);
        var texto = doc.TextoPlano;
        Assert.Contains("LOCAL DE NEGOCIO", texto.ToUpperInvariant());
        Assert.Contains("20 de febrero de 2025", texto);                                    // firma del contrato que termina
        Assert.Contains("nuevos arrendatarios", texto);
        Assert.Contains("Una baldosa rota en la entrada.", texto);
        Assert.Contains("como fianza del nuevo contrato", texto);
        Assert.DoesNotContain("devolverá a la parte arrendataria", texto);

        // Confirmar sin factura programada: el contrato queda de baja y no hay tarea (la fianza no se devuelve).
        var guardado = await servicio.GuardarAsync(baja, _actor, _ctx);
        Assert.True(guardado.EsCorrecto, Errores(guardado));
        Assert.True((await servicio.GenerarAsync(guardado.Valor.Contrato.Id, FormatoContrato.Word, _actor, _ctx)).EsCorrecto);
        var r = await servicio.ConfirmarBajaAsync(guardado.Valor.Contrato.Id, _actor, _ctx);
        Assert.True(r.EsCorrecto, Errores(r));
        Assert.Contains("No tiene factura programada", r.Valor.Mensaje);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Tareas"));
        Assert.True((await servicio.CargarAsync(alta.Valor.Contrato.Id))!.EstaDeBaja);
    }
}
