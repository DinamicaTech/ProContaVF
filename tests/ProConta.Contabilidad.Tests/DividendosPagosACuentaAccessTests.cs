using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Dividendos;
using ProConta.Datos.Persistencia;
using ProConta.Documentos;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Pagos a cuenta, anticipo de la 551 y acta vinculada al reparto, contra Access (contabilidad/procesos/aplicacion-resultado 2026-12-04 10:05).
/// Dos socios al 50 % con un reparto anterior el 31/01 que cubre sus primeros pagos y pagos nuevos de 30.000 y 22.000 € el 30/06. Datos sintéticos.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class DividendosPagosACuentaAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("operador.prueba");
    private readonly Dictionary<string, int> _identidades = [];
    private static readonly DateTime Fecha = new(2026, 12, 15);

    private sealed class RelojFijo(DateTime ahora) : IReloj { public DateTime Ahora => ahora; }

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ServicioDividendos Servicio() => new(Bd, new MotorAsientosAccess(Bd), new CatalogoCuentasAccess(Bd), null, new RelojFijo(new DateTime(2026, 12, 15, 10, 0, 0)));

    private Task<int> ContarAsync(string sql, params object?[] p) => Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(sql, p)));

    private async Task AsientoAsync(DateTime fecha, string texto, params Apunte[] apuntes)
    {
        var a = new Asiento(_ctx, fecha, texto);
        a.Apuntes.AddRange(apuntes);
        var r = await new MotorAsientosAccess(Bd).GuardarManualesAsync([a], _actor, "Datos sintéticos");
        Assert.True(r.EsCorrecto, r.Error?.ToString());
    }

    /// <summary>Socios, cuentas, reservas, un reparto el 31/01 de 10.000 € netos cada uno (pagados el 15/01) y los pagos del 30/06.</summary>
    private async Task<(int Uno, int Dos, int RepartoEnero)> PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("113", "Reservas voluntarias"), ("526", "Dividendo activo a pagar"), ("475", "HP acreedora"), ("572", "Bancos"), ("551", "Cuenta corriente con socios") })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre, EsImputable: false))).EsCorrecto);
        foreach (var (codigo, nombre) in new[] { ("1130000", "Reservas voluntarias"), ("5260001", "Socia Uno"), ("5260002", "Socio Dos"),
                     ("4751011", "Socia Uno"), ("4751012", "Socio Dos"), ("5720001", "Banco sintético"), ("5510001", "Anticipos a socios") })
        {
            var c = await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
        await AsientoAsync(new DateTime(2026, 1, 1), "Reservas sintéticas", Apunte.AlDebe("5720001", 300000m), Apunte.AlHaber("1130000", 300000m));
        await AsientoAsync(new DateTime(2026, 1, 15), "Pago a cuenta enero", Apunte.AlDebe("5260001", 10000m), Apunte.AlDebe("5260002", 10000m), Apunte.AlHaber("5720001", 20000m));
        var ids = await Bd.EjecutarAsync(async s =>
        {
            var lista = new List<int>();
            foreach (var (nombre, c526, c4751) in new[] { ("Socia Uno", "5260001", "4751011"), ("Socio Dos", "5260002", "4751012") })
            {
                await s.EjecutarAsync("INSERT INTO Terceros (Nombre, Activo, Version) VALUES (?, ?, ?)", nombre, true, 0);
                var t = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO Socios (IdTercero, Activo, FechaAlta) VALUES (?, ?, ?)", t, true, new DateTime(2020, 1, 1));
                var socio = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO SociosSociedad (IdSocio, IdSociedad, Participacion, IdIdentidadDividendos, IdIdentidadRetencion, Activo) VALUES (?, ?, ?, ?, ?, ?)",
                    socio, "T01", 50m, _identidades[c526], _identidades[c4751], true);
                lista.Add(socio);
            }
            return lista;
        });
        var enero = await Servicio().ConfirmarAsync(_ctx, new DateTime(2026, 1, 31), [new(ids[0], 10000m), new(ids[1], 10000m)], null, null, _actor);
        Assert.True(enero.EsCorrecto, enero.Error?.TextoOperador());
        await AsientoAsync(new DateTime(2026, 6, 30), "Pago a cuenta junio", Apunte.AlDebe("5260001", 30000m), Apunte.AlDebe("5260002", 22000m), Apunte.AlHaber("5720001", 52000m));
        return (ids[0], ids[1], enero.Valor.IdReparto);
    }

    private Task<List<(string, decimal, decimal, string)>> ApuntesAsync(int idAsiento) => Bd.EjecutarAsync(async s => (await s.ConsultarAsync(
        "SELECT CuentaContable, ImporteDebe, ImporteHaber, Descripcion FROM Apuntes WHERE IdAsiento = ? ORDER BY Orden",
        f => ((f.Texto("CuentaContable") ?? "").Trim(), f.DecimalNulo("ImporteDebe") ?? 0m, f.DecimalNulo("ImporteHaber") ?? 0m, (f.Texto("Descripcion") ?? "").Trim()), idAsiento)).ToList());

    [Fact]
    public async Task Lista_los_pagos_sin_imputar_tras_un_reparto_anterior_y_propone_ajustar_a_la_participacion()
    {
        var (uno, dos, enero) = await PrepararAsync();
        var datos = await Servicio().DatosAsync(_ctx, Fecha);

        Assert.Equal(4, datos.Pagos.Count);
        var imputados = datos.Pagos.Where(p => p.Imputado).ToList();
        Assert.Equal(2, imputados.Count);
        Assert.All(imputados, p => Assert.Equal([CalculoPagosACuenta.TextoReparto(enero, new DateTime(2026, 1, 31))], p.CubiertoPor));
        var sinImputar = datos.Pagos.Where(p => !p.Imputado).OrderBy(p => p.Socio).ToList();
        Assert.Equal([("Socia Uno", 30000m), ("Socio Dos", 22000m)], sinImputar.Select(p => (p.Socio, p.Pendiente)));

        var s1 = datos.Socios.Single(s => s.IdSocio == uno);
        var s2 = datos.Socios.Single(s => s.IdSocio == dos);
        Assert.Equal((30000m, 30000m), (s1.Pagado, s1.NetoPropuesto));
        Assert.Equal((22000m, 30000m), (s2.Pagado, s2.NetoPropuesto));
        Assert.Null(datos.Anticipo);

        var netos = datos.Socios.Select(s => new NetoSocio(s.IdSocio, s.NetoPropuesto)).ToList();
        var r = await Servicio().ConfirmarAsync(_ctx, Fecha, netos, null, null, _actor);
        Assert.True(r.EsCorrecto, r.Error?.TextoOperador());
        Assert.Equal(88148.16m, r.Valor.Propuesta.TotalDebe);
        var guardado = (await Servicio().RepartosAsync(_ctx)).Single(x => x.IdReparto == r.Valor.IdReparto);
        Assert.Equal((52000m, 8000m), (guardado.PagadoACuenta, guardado.Pendiente));
        Assert.Equal(8000m, guardado.Socios.Single(x => x.IdSocio == dos).Pendiente);

        // Tras el reparto no queda nada sin imputar y la 526 de Socio Dos queda con 8.000 al Haber (pendiente de pago).
        var despues = await Servicio().DatosAsync(_ctx, Fecha);
        Assert.All(despues.Pagos, p => Assert.True(p.Imputado));
        var saldo = await Bd.EjecutarAsync(s => ConsultaSocios.SaldosAsync(s, 9001, Fecha, ["5260002"]));
        Assert.Equal(-8000m, saldo["5260002"]);
    }

    [Fact]
    public async Task Imputa_el_anticipo_de_la_551_con_526_al_debe_y_551_al_haber()
    {
        var (uno, dos, _) = await PrepararAsync();
        await AsientoAsync(new DateTime(2026, 1, 1), "Anticipo pasado al cierre", Apunte.AlDebe("5510001", 6000m), Apunte.AlHaber("5720001", 6000m));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaAnticiposDividendos = '5510001' WHERE IdSociedadEjercicio = 9001"));
        var servicio = Servicio();
        var datos = await servicio.DatosAsync(_ctx, Fecha);
        Assert.Equal(new AnticipoDisponible("5510001", "Anticipos a socios", 6000m), datos.Anticipo);

        var anticipo = new AnticipoDividendos("5510001", dos, 6000m);
        Assert.Equal("Dividendos.AnticipoNoValido", (await servicio.ProponerAsync(_ctx, Fecha, [new(uno, 30000m), new(dos, 30000m)], anticipo: anticipo with { Importe = 6000.01m })).Error!.Codigo);
        var r = await servicio.ConfirmarAsync(_ctx, Fecha, [new(uno, 30000m), new(dos, 30000m)], null, null, _actor, anticipo: anticipo);
        Assert.True(r.EsCorrecto, r.Error?.TextoOperador());
        // Un asiento por socio: el anticipo va solo en el del socio elegido (el segundo), y cada uno cuadra.
        Assert.Equal(2, r.Valor.IdAsientos.Count);
        var apuntes = await ApuntesAsync(r.Valor.IdAsientos[1]);
        Assert.Contains(("5260002", 6000m, 0m), apuntes.Select(a => (a.Item1, a.Item2, a.Item3)));
        Assert.Contains(("5510001", 0m, 6000m), apuntes.Select(a => (a.Item1, a.Item2, a.Item3)));
        Assert.DoesNotContain(await ApuntesAsync(r.Valor.IdAsientos[0]), a => a.Item1 == "5510001");
        foreach (var id in r.Valor.IdAsientos)
        {
            var de = await ApuntesAsync(id);
            Assert.Equal(de.Sum(a => a.Item2), de.Sum(a => a.Item3));
        }

        var guardado = (await servicio.RepartosAsync(_ctx)).Single(x => x.IdReparto == r.Valor.IdReparto);
        Assert.Equal(anticipo, guardado.Anticipo);
        Assert.Equal((28000m, 2000m), (guardado.Socios.Single(x => x.IdSocio == dos).PagadoACuenta, guardado.Socios.Single(x => x.IdSocio == dos).Pendiente));
        Assert.Null((await servicio.DatosAsync(_ctx, Fecha)).Anticipo); // la 551 queda a cero
        // Al corregirlo, el anticipo vuelve a estar disponible (el propio reparto no cuenta).
        Assert.Equal(6000m, (await servicio.DatosAsync(_ctx, Fecha, r.Valor.IdReparto)).Anticipo!.Saldo);
    }

    [Fact]
    public async Task Imputa_el_anticipo_por_participacion_con_una_526_al_debe_por_socio_y_la_551_al_haber_por_el_total()
    {
        var (uno, dos, _) = await PrepararAsync();
        await AsientoAsync(new DateTime(2026, 1, 1), "Anticipo pasado al cierre", Apunte.AlDebe("5510001", 49113.81m), Apunte.AlHaber("5720001", 49113.81m));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaAnticiposDividendos = '5510001' WHERE IdSociedadEjercicio = 9001"));
        var servicio = Servicio();
        var anticipo = new AnticipoDividendos("5510001", null, 49113.81m);
        // Pagado de cada socio: 30.000 / 22.000 de la 526 más su parte del anticipo (24.556,91 / 24.556,90).
        var r = await servicio.ConfirmarAsync(_ctx, Fecha, [new(uno, 54556.91m), new(dos, 54556.91m)], null, null, _actor, anticipo: anticipo);
        Assert.True(r.EsCorrecto, r.Error?.TextoOperador());
        // Un asiento por socio (2026-12-04 18:10): cada uno con su parte del anticipo de la 526 a la 551, y cuadrado solo.
        Assert.Equal(2, r.Valor.IdAsientos.Count);
        var deUno = await ApuntesAsync(r.Valor.IdAsientos[0]);
        var deDos = await ApuntesAsync(r.Valor.IdAsientos[1]);
        Assert.Contains(("5260001", 24556.91m, 0m, "Imputación del anticipo de la 5510001 Socia Uno"), deUno);
        Assert.Contains(("5510001", 0m, 24556.91m, "Imputación del anticipo de la 5510001 Socia Uno"), deUno);
        Assert.Contains(("5260002", 24556.90m, 0m, "Imputación del anticipo de la 5510001 Socio Dos"), deDos);
        Assert.Contains(("5510001", 0m, 24556.90m, "Imputación del anticipo de la 5510001 Socio Dos"), deDos);
        Assert.DoesNotContain(deUno, a => a.Item1 == "5260002");
        Assert.DoesNotContain(deDos, a => a.Item1 == "5260001");
        Assert.Equal(deUno.Sum(a => a.Item2), deUno.Sum(a => a.Item3));
        Assert.Equal(deDos.Sum(a => a.Item2), deDos.Sum(a => a.Item3));

        var guardado = (await servicio.RepartosAsync(_ctx)).Single(x => x.IdReparto == r.Valor.IdReparto);
        Assert.Equal(anticipo, guardado.Anticipo);
        var socioAnticipo = await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT IdSocioAnticipo FROM RepartosDividendos WHERE IdRepartoDividendos = ?", r.Valor.IdReparto));
        Assert.True(socioAnticipo is null or DBNull, "IdSocioAnticipo vacío = por participación");
        var su = guardado.Socios.Single(x => x.IdSocio == uno);
        var sd = guardado.Socios.Single(x => x.IdSocio == dos);
        Assert.Equal((24556.91m, 54556.91m, 0m), (su.AnticipoImputado, su.PagadoACuenta, su.Pendiente));
        Assert.Equal((24556.90m, 46556.90m, 8000.01m), (sd.AnticipoImputado, sd.PagadoACuenta, sd.Pendiente));
        Assert.Null((await servicio.DatosAsync(_ctx, Fecha)).Anticipo); // la 551 queda a cero

        // El acta lleva la parte del anticipo en «Percibido a cuenta».
        var acta = await new ServicioActaDividendos(Bd, servicio).DatosAsync(_ctx, r.Valor.IdReparto, "11:00");
        Assert.True(acta.EsCorrecto, acta.Error?.TextoOperador());
        Assert.Equal(101113.81m, acta.Valor.PercibidoACuenta);
    }

    [Fact]
    public async Task La_migracion_rellena_el_anticipo_imputado_de_los_repartos_con_el_anticipo_de_un_socio()
    {
        var (uno, dos, _) = await PrepararAsync();
        await AsientoAsync(new DateTime(2026, 1, 1), "Anticipo pasado al cierre", Apunte.AlDebe("5510001", 6000m), Apunte.AlHaber("5720001", 6000m));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaAnticiposDividendos = '5510001' WHERE IdSociedadEjercicio = 9001"));
        var r = await Servicio().ConfirmarAsync(_ctx, Fecha, [new(uno, 30000m), new(dos, 30000m)], null, null, _actor, anticipo: new AnticipoDividendos("5510001", dos, 6000m));
        Assert.True(r.EsCorrecto, r.Error?.TextoOperador());
        // Como en un reparto grabado con el esquema 98: sin la columna rellena.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE RepartosDividendosSocios SET AnticipoImputado = NULL"));
        var paso = ProConta.Datos.Esquema.Migraciones.MigracionesDividendos.AnticipoPorParticipacion.Pasos[1];
        Assert.False(await Bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        await Bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ProConta.Datos.Esquema.Migraciones.ContextoMigracion.Vacio); return 0; });
        Assert.True(await Bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        var socios = (await Servicio().RepartosAsync(_ctx)).Single(x => x.IdReparto == r.Valor.IdReparto).Socios;
        Assert.Equal(6000m, socios.Single(x => x.IdSocio == dos).AnticipoImputado);
        Assert.Equal(0m, socios.Single(x => x.IdSocio == uno).AnticipoImputado);
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM RepartosDividendosSocios WHERE IdSocio = ? AND AnticipoImputado IS NOT NULL", uno));
    }

    [Fact]
    public async Task El_acta_se_vincula_al_reparto_la_firmada_es_una_version_y_deshacer_conserva_el_documento()
    {
        var (uno, dos, _) = await PrepararAsync();
        var servicio = Servicio();
        var r = await servicio.ConfirmarAsync(_ctx, Fecha, [new(uno, 30000m), new(dos, 30000m)], null, null, _actor);
        Assert.True(r.EsCorrecto, r.Error?.TextoOperador());
        var id = r.Valor.IdReparto;
        var actas = new ServicioActaDividendos(Bd, servicio);
        Assert.Equal(EstadoActa.SinGenerar, (await actas.ActaAsync(_ctx, id)).Estado);

        var datos = await actas.DatosAsync(_ctx, id, "11:00");
        Assert.True(datos.EsCorrecto, datos.Error?.TextoOperador());
        Assert.Equal((52000m, 8000m), (datos.Valor.PercibidoACuenta, datos.Valor.PendientePago));
        await actas.GuardarAsync(_ctx, datos.Valor, "%PDF-1.4 acta generada"u8.ToArray(), "operador.prueba");
        var acta = await actas.ActaAsync(_ctx, id);
        Assert.Equal(EstadoActa.PendienteFirma, acta.Estado);
        var doc = acta.IdDocumento!.Value;
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) FROM DocumentosVinculos WHERE IdDocumento = ? AND TipoEntidad = ? AND IdEntidad = ?", doc, TiposEntidad.RepartoDividendos, id));

        var firmada = Path.Combine(Path.GetTempPath(), $"firmada-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(firmada, "%PDF-1.4 acta escaneada con firmas"u8.ToArray());
        string rutaAdjunta;
        try
        {
            var adj = await actas.AdjuntarFirmadaAsync(_ctx, id, firmada, "operador.prueba");
            Assert.True(adj.EsCorrecto, adj.Error?.TextoOperador());
            rutaAdjunta = adj.Valor;
            Assert.Equal("Acta.MismaVersion", (await actas.AdjuntarFirmadaAsync(_ctx, id, firmada, "operador.prueba")).Error!.Codigo);
        }
        finally { File.Delete(firmada); }
        acta = await actas.ActaAsync(_ctx, id);
        Assert.Equal((EstadoActa.Firmada, doc), (acta.Estado, acta.IdDocumento!.Value));
        var versiones = await new ServicioDocumentos(Bd, "x").VersionesAsync(doc);
        Assert.Equal([(2, "Firmada"), (1, "Acta generada")], versiones.Select(v => (v.NumeroVersion, v.Motivo ?? "")));
        Assert.True(File.Exists(acta.RutaVigente), $"{acta.RutaVigente} · devuelta {rutaAdjunta}");

        var deshecho = await servicio.DeshacerAsync(_ctx, id, "Prueba", _actor);
        Assert.True(deshecho.EsCorrecto, deshecho.Error?.TextoOperador());
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) FROM Documentos WHERE IdDocumento = ?", doc));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM DocumentosVinculos WHERE IdDocumento = ? AND TipoEntidad = ?", doc, TiposEntidad.RepartoDividendos));
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) FROM DocumentosVinculos WHERE IdDocumento = ? AND TipoEntidad = ?", doc, TiposEntidad.Ejercicio));
    }

    [Fact]
    public async Task Sin_acta_adjuntar_la_firmada_crea_el_acta_del_reparto()
    {
        var (uno, dos, enero) = await PrepararAsync();
        var actas = new ServicioActaDividendos(Bd, Servicio());
        var firmada = Path.Combine(Path.GetTempPath(), $"firmada-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(firmada, "%PDF-1.4 solo la firmada"u8.ToArray());
        try { Assert.True((await actas.AdjuntarFirmadaAsync(_ctx, enero, firmada, "operador.prueba")).EsCorrecto); }
        finally { File.Delete(firmada); }
        var acta = await actas.ActaAsync(_ctx, enero);
        Assert.Equal(EstadoActa.Firmada, acta.Estado);
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) FROM DocumentosVinculos WHERE IdDocumento = ? AND TipoEntidad = ?", acta.IdDocumento!.Value, TiposEntidad.Ejercicio));
    }
}
