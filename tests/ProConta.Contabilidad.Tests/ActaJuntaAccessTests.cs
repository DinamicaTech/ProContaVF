using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Dividendos;
using ProConta.Contabilidad.Legalizacion;
using ProConta.Datos.Persistencia;
using ProConta.Documentos;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Acta de la junta ordinaria contra Access (contabilidad/procesos/aplicacion-resultado/acta-junta-ordinaria): sin la aplicación grabada no se genera
/// (Q3 a); con ella, toma las cuentas anuales del gestor documental (hojas y huella), los socios con su NIF y su cargo y la distribución grabada; se
/// guarda como Acta con la fecha de la junta y entra en el libro de actas del año; generarla otra vez es una versión nueva y la firmada, la última.
/// Datos sintéticos.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class ActaJuntaAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("operador.prueba");
    private static readonly DateTime Junta = new(2026, 6, 30);

    private sealed class RelojFijo(DateTime ahora) : IReloj { public DateTime Ahora => ahora; }

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private ServicioAplicacionResultado Aplicacion()
    {
        var cuentas = new CatalogoCuentasAccess(Bd);
        var dividendos = new ServicioDividendos(Bd, new MotorAsientosAccess(Bd), cuentas, null, new RelojFijo(new DateTime(2026, 7, 1, 10, 0, 0)));
        return new ServicioAplicacionResultado(Bd, new MotorAsientosAccess(Bd), cuentas, dividendos, null, new RelojFijo(new DateTime(2026, 7, 1, 10, 0, 0)));
    }

    private ServicioActaJunta Actas(ServicioAplicacionResultado aplicacion) => new(Bd, aplicacion, _ => 26);

    /// <summary>Resultado de 2025 de 30.000 € en la 1290000, capital de 3.000 € y dos socios al 50 % con NIF y cargo en la junta.</summary>
    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("129", "Resultado del ejercicio"), ("112", "Reserva legal"), ("113", "Reservas voluntarias"), ("121", "Resultados negativos"),
                     ("100", "Capital social"), ("572", "Bancos") })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre, EsImputable: false))).EsCorrecto);
        foreach (var (codigo, nombre) in new[] { ("1290000", "Resultado del ejercicio"), ("1120000", "Reserva legal"), ("1130000", "Reservas voluntarias"),
                     ("1210000", "Resultados negativos"), ("1000000", "Capital social"), ("5720001", "Banco sintético") })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaResultadoEjercicio = '1290000', CuentaReservaLegal = '1120000', " +
                "CuentaReservasDividendos = '1130000', CuentaResultadosNegativos = '1210000' WHERE IdSociedadEjercicio = 9001");
            await s.EjecutarAsync("UPDATE Sociedades SET PoblacionFiscal = 'Villasintética', ProvinciaFiscal = 'Provincia' WHERE IdSociedad = 'T01'");
            foreach (var (nombre, nif, cargo) in new[] { ("Socia Uno", "00000000T", "SECRETARIO"), ("Socio Dos", "X0000000T", "PRESIDENTE") })
            {
                await s.EjecutarAsync("INSERT INTO Terceros (Nombre, NIF, Activo, Version) VALUES (?, ?, ?, ?)", nombre, nif, true, 0);
                var t = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO Socios (IdTercero, Activo, FechaAlta) VALUES (?, ?, ?)", t, true, new DateTime(2020, 1, 1));
                var socio = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO SociosSociedad (IdSocio, IdSociedad, Participacion, CargoJunta, Activo) VALUES (?, ?, ?, ?, ?)", socio, "T01", 50m, cargo, true);
            }
            return 0;
        });
        var resultado = new Asiento(_ctx, new DateTime(2026, 1, 1), "Apertura sintética");
        resultado.Apuntes.AddRange([Apunte.AlDebe("5720001", 33000m), Apunte.AlHaber("1290000", 30000m), Apunte.AlHaber("1000000", 3000m)]);
        Assert.True((await new MotorAsientosAccess(Bd).GuardarManualesAsync([resultado], _actor, "Datos sintéticos")).EsCorrecto);
    }

    /// <summary>El PDF de las cuentas anuales de 2025 como lo guarda «Generar PDF…» de Cuentas anuales.</summary>
    private async Task<byte[]> GuardarCuentasAsync()
    {
        var contenido = "%PDF-1.4 cuentas anuales sintéticas"u8.ToArray();
        var g = await new ServicioDocumentos(Bd, "operador.prueba").GuardarAsync(new SolicitudDocumento("T01", "INFORME_CONTABLE", "Cuentas anuales 2025",
            Path.Combine("2025", "Cuentas anuales"), "CuentasAnuales2025.pdf", new DateTime(2026, 3, 31), 2025, "INFORME_CONTABLE",
            [new Vinculo(TiposEntidad.Ejercicio, 9001, null, "Ejercicio 2026")]), contenido);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        return contenido;
    }

    [Fact]
    public async Task Sin_la_aplicacion_grabada_no_se_genera()
    {
        await PrepararAsync();
        var actas = Actas(Aplicacion());
        var r = await actas.DatosAsync(_ctx, new PeticionActaJunta(Junta, "11:00", new DateTime(2026, 3, 31), null));
        Assert.False(r.EsCorrecto);
        Assert.Equal("ActaJunta.SinAplicacion", r.Error!.Codigo);
        Assert.Contains("Confirmar la aplicación", r.Error.TextoOperador());
    }

    [Fact]
    public async Task Genera_el_acta_con_las_cuentas_y_la_aplicacion_y_entra_en_el_libro_de_actas()
    {
        await PrepararAsync();
        var aplicacion = Aplicacion();
        var conf = await aplicacion.ConfirmarAsync(_ctx, Junta, new ImportesAplicacion(), null, _actor);
        Assert.True(conf.EsCorrecto, conf.Error?.TextoOperador());
        var contenido = await GuardarCuentasAsync();
        var actas = Actas(aplicacion);

        var cuentas = await actas.CuentasAsync(_ctx);
        Assert.NotNull(cuentas);
        Assert.Equal((26, ActaJuntaOrdinaria.HuellaBase64(contenido), new DateTime(2026, 3, 31)), (cuentas!.Hojas!.Value, cuentas.Huella, cuentas.Fecha!.Value));

        var datos = await actas.DatosAsync(_ctx, new PeticionActaJunta(Junta, "11:00", cuentas.Fecha.Value, cuentas));
        Assert.True(datos.EsCorrecto, datos.Error?.TextoOperador());
        var d = datos.Valor;
        Assert.Empty(d.Avisos.Where(a => !a.Contains("administrador", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(("Socio Dos", "Socia Uno"), (d.Presidente, d.Secretario));
        Assert.Equal(["00000000T", "X0000000T"], d.Socios.Select(s => s.Nif));
        // Beneficio de 30.000 € con 3.000 € de capital: 600 € a reserva legal (20 % del capital) y 29.400 € a voluntarias; suma el resultado.
        var (base_, distribucion) = ActaJuntaOrdinaria.Reparto(d.Aplicacion);
        Assert.Equal([("A reserva legal", 600m), ("A reservas voluntarias", 29400m)], distribucion.Select(l => (l.Concepto, l.Importe)));
        Assert.Equal(base_.Sum(l => l.Importe), distribucion.Sum(l => l.Importe));
        var html = ActaJuntaOrdinaria.Html(d);
        Assert.Contains("extendidas en 26 hojas", html);
        Assert.Contains(cuentas.Huella, html);

        var g = await actas.GuardarAsync(_ctx, d, "%PDF-1.4 acta generada"u8.ToArray(), "operador.prueba");
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        // La carpeta de documentos de la copia de pruebas puede tener ya un fichero con ese nombre de otra ejecución: el gestor le añade « (n)».
        Assert.Contains(Path.Combine("2026", "Actas", "ActaJuntaOrdinariaSociedad20260630"), g.Valor);
        var acta = await actas.ActaAsync(_ctx);
        Assert.Equal((EstadoActa.PendienteFirma, Junta), (acta.Estado, acta.Fecha!.Value));
        var doc = acta.IdDocumento!.Value;

        // Generarla otra vez es una versión nueva del mismo documento.
        Assert.True((await actas.GuardarAsync(_ctx, d, "%PDF-1.4 acta generada otra vez"u8.ToArray(), "operador.prueba")).EsCorrecto);
        Assert.Equal(doc, (await actas.ActaAsync(_ctx)).IdDocumento);

        // En el libro de actas de 2026 (el de la junta, no el de las cuentas), primero sin firma y, tras adjuntar la firmada, firmada.
        var documentos = new ServicioDocumentos(Bd, "x");
        var enLibro = Assert.Single((await LibroActasReglas.LeerAsync(documentos, "T01", 2026)).Actas, a => a.IdDocumento == doc);
        Assert.False(enLibro.Firmada);
        Assert.DoesNotContain((await LibroActasReglas.LeerAsync(documentos, "T01", 2025)).Actas, a => a.IdDocumento == doc);

        var firmada = Path.Combine(Path.GetTempPath(), $"junta-firmada-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(firmada, "%PDF-1.4 acta con firmas"u8.ToArray());
        try
        {
            var adj = await actas.AdjuntarFirmadaAsync(_ctx, firmada, "operador.prueba");
            Assert.True(adj.EsCorrecto, adj.Error?.TextoOperador());
            Assert.Equal("ActaJunta.MismaVersion", (await actas.AdjuntarFirmadaAsync(_ctx, firmada, "operador.prueba")).Error!.Codigo);
        }
        finally { File.Delete(firmada); }
        acta = await actas.ActaAsync(_ctx);
        Assert.Equal((EstadoActa.Firmada, doc, Junta), (acta.Estado, acta.IdDocumento!.Value, acta.Fecha!.Value));
        Assert.Equal([3, 2, 1], (await documentos.VersionesAsync(doc)).Select(v => v.NumeroVersion));
        Assert.True(Assert.Single((await LibroActasReglas.LeerAsync(documentos, "T01", 2026)).Actas, a => a.IdDocumento == doc).Firmada);
    }

    [Fact]
    public async Task Sin_acta_generada_no_se_adjunta_la_firmada_y_explica_que_hacer()
    {
        await PrepararAsync();
        var r = await Actas(Aplicacion()).AdjuntarFirmadaAsync(_ctx, "C:\\no-existe.pdf", "operador.prueba");
        Assert.Equal("ActaJunta.SinActa", r.Error!.Codigo);
        Assert.Contains("Añadir acta…", r.Error.TextoOperador());
    }
}
