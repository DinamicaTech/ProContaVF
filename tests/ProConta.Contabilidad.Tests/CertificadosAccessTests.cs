using System.Text;
using ProConta.Contabilidad.Certificados;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Dividendos;
using ProConta.Contabilidad.Modelos;
using ProConta.Contabilidad.Presentacion;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Certificados para terceros (contabilidad/modelos-tributarios/certificados) sin Access: cada documento lleva los importes del registro de su
/// tercero en el 190, el 180, el 193 y el 347, sin cálculo propio. Datos sintéticos.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class CertificadosTests
{
    private static readonly Declarante303 Declarante = new("B12345674", "SOCIEDAD SINTETICA", null);
    private static PerceptorInformativa P(string nif, string nombre) => new(nif, nombre, "08");

    [Fact]
    public void CadaCertificadoTieneLosImportesDelRegistroDeSuTerceroEnElModelo()
    {
        var sinFicha = new Dictionary<string, ServicioCertificados.TerceroCertificado>();
        var d190 = new Declaracion190(2026, Declarante,
        [
            new Percepcion190(P("00000000T", "UNO EMPLEADO"), 'A', "01", 24000m, 3100m, 600m, 114m),
            new Percepcion190(P("00000000T", "UNO EMPLEADO"), 'E', "01", 6000m, 2100m, 0m, 0m),
            new Percepcion190(P("00000001R", "DOS PROFESIONAL"), 'G', "01", 3200m, 480m, 0m, 0m),
            new Percepcion190(P("00000002W", "TRES OTRO"), 'L', "05", 900m, 0m, 0m, 0m),
        ], [], []);
        var c190 = ServicioCertificados.De190(d190, sinFicha).ToList();
        var trabajo = Assert.Single(c190, c => c.Tipo == TipoCertificado.Trabajo);
        Assert.Equal(("00000000T", 24000m + 600m + 6000m, 3100m + 114m + 2100m), (trabajo.Nif, trabajo.Importe, trabajo.Retencion!.Value));
        Assert.Equal(d190.Percepciones.Where(p => p.Perceptor.Nif == "00000000T").Sum(p => p.Total), trabajo.Retencion);
        var prof = Assert.Single(c190, c => c.Tipo == TipoCertificado.Profesionales);
        Assert.Equal(("00000001R", 3200m, 480m), (prof.Nif, prof.Importe, prof.Retencion!.Value));
        Assert.DoesNotContain(c190, c => c.Nif == "00000002W");

        var d180 = new Declaracion180(2026, Declarante, [new Arrendador180(P("00000003A", "CUATRO ARRENDADOR"), 12000m, 2280m)], [], []);
        var arr = Assert.Single(ServicioCertificados.De180(d180, sinFicha));
        Assert.Equal((TipoCertificado.Alquileres, 12000m, 2280m), (arr.Tipo, arr.Importe, arr.Retencion!.Value));

        var d193 = new Declaracion193(2026, Declarante,
        [
            new Perceptor193(P("00000004G", "CINCO SOCIO"), 10000m, 19m, 1900m, "Reparto", new DateTime(2026, 6, 30)),
            new Perceptor193(P("00000004G", "CINCO SOCIO"), 5000m, 19m, 950m, "Reparto", new DateTime(2026, 12, 15)),
        ], [], []);
        var div = Assert.Single(ServicioCertificados.De193(d193, sinFicha));
        Assert.Equal((d193.TotalBase, d193.TotalRetenciones), (div.Importe, div.Retencion!.Value));
        Assert.Equal(2, div.Lineas.Count);

        var d347 = new Declaracion347(2026, Declarante,
        [
            new Declarado347("B66000061", "PROVEEDOR", "08", 'A', [0m, 14520m, 8228m, 0m], false),
            new Declarado347("B66000061", "PROVEEDOR", "08", 'B', [4000m, 0m, 0m, 0m], false),
            new Declarado347("B66000062", "INQUILINO", "08", 'B', [1000m, 1000m, 1000m, 1000m], false),
            new Declarado347("B66000062", "INQUILINO", "08", 'B', [500m, 500m, 500m, 500m], false, ArrendamientoLocal: true),
        ], [], []);
        var c347 = ServicioCertificados.De347(d347, sinFicha).ToList();
        Assert.Equal(3, c347.Count);
        Assert.Equal(22748m, Assert.Single(c347, c => c.Nif == "B66000061" && c.Clave == "A").Importe);
        Assert.Equal(4000m, Assert.Single(c347, c => c.Nif == "B66000061" && c.Clave == "B").Importe);
        var inq = Assert.Single(c347, c => c.Nif == "B66000062");
        Assert.Equal(d347.Declarados.Where(x => x.Nif == "B66000062").Sum(x => x.Total), inq.Importe);
        Assert.Equal([1500m, 1500m, 1500m, 1500m], inq.Lineas.Select(l => l.Importe));
        Assert.Null(inq.Retencion);
    }

    [Fact]
    public void ElBorradorLlevaLaMarcaYLaRelacionDeInquilinosNoCertifica()
    {
        var emisor = new EmisorCertificado("Sociedad Sintética, S.L.", "B12345674", "Calle Falsa 1", "08001 Barcelona", "Ana Administradora", "00000000T");
        var t = new DestinatarioCertificado("Inquilino Sintético, S.L.", "B87654323", null, null);
        var relacion = new Certificado(TipoCertificado.Inquilinos, "B87654323", "", "Inquilino Sintético, S.L.", null, "", 1000m, 190m, [],
            [new FacturaInquilino(1, "F-1", new DateTime(2026, 1, 1), "Alquiler enero", 1000m, 210m, 190m)]);
        var html = DocumentoCertificado.Html(relacion, 2026, emisor, t, new DateTime(2026, 12, 13), borrador: true);
        Assert.Contains("BORRADOR", html);
        Assert.DoesNotContain("certifica", html);
        Assert.Contains("no acredita el pago", html);
        var div = new Certificado(TipoCertificado.Dividendos, "00000000T", "", "Socia", null, "", 1000m, 190m, [new LineaCertificado("Dividendos", 1000m, 190m)], []);
        var definitivo = DocumentoCertificado.Html(div, 2026, emisor, t, new DateTime(2027, 3, 1), borrador: false);
        Assert.DoesNotContain("BORRADOR", definitivo);
        Assert.Contains("certifica", definitivo);
        Assert.Contains("Ana Administradora", definitivo);
    }
}

/// <summary>
/// Certificados contra Access: la relación de los inquilinos suma sus facturas de alquiler de las actividades marcadas; el de dividendos sale del 193
/// en borrador hasta que el 193 está presentado; un cambio en los importes lo deja desactualizado; el PDF queda en Documentos vinculado al tercero y al
/// ejercicio; y el correo de cada tercero lleva solo sus documentos y se anota al aceptarlo el servidor. Datos sintéticos.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class CertificadosAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("operador.prueba");
    private readonly Dictionary<string, int> _identidades = [];

    private sealed class RelojFijo(DateTime ahora) : IReloj { public DateTime Ahora => ahora; }

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private ServicioCertificados Servicio(DateTime hoy) => new(Bd, new ServicioTgvi(Bd, new ClienteTgviHttp(), null, new RelojFijo(hoy)), new RelojFijo(hoy));

    private static byte[] Pdf(string html) => Encoding.UTF8.GetBytes("%PDF-1.4 sintetico\n" + html);

    private async Task SociedadAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE Sociedades SET CIF = 'B12345674', PoblacionFiscal = 'Barcelona' WHERE IdSociedad = 'T01'");
            await s.EjecutarAsync("INSERT INTO Terceros (TipoPersona, Nombre, NIF, Activo, Version) VALUES ('FISICA', 'Ana Administradora', '00000005M', True, 0)");
            var t = await s.UltimoIdAsync();
            return await s.EjecutarAsync("INSERT INTO CargosSociedad (IdSociedad, IdTercero, Cargo, Activo) VALUES ('T01', ?, 'ADMINISTRADOR', True)", t);
        });
    }

    /// <summary>
    /// Locales (marcada) y Viviendas (sin marcar), un centro de cada una y uno hijo de Locales sin actividad propia; dos inquilinos con email y uno sin él.
    /// Facturas: F1 de Locales entera; F2 mitad Locales (en el centro hijo) y mitad Viviendas; F3 solo Viviendas; F4 de Locales en borrador.
    /// </summary>
    private async Task<(int Inquilino1, int Inquilino2, int SinEmail, int F1)> InquilinosAsync()
    {
        await SociedadAsync();
        return await Bd.EjecutarAsync(async s =>
        {
            foreach (var (estado, nombre) in new[] { ((byte)1, "Validada"), ((byte)3, "Borrador") })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM EstadosFactura WHERE IdEstado = ?", estado)) == 0)
                    await s.EjecutarAsync("INSERT INTO EstadosFactura (IdEstado, Nombre, EsModificable, EsTerminal) VALUES (?, ?, ?, ?)", estado, nombre, false, false);
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = 'F1'")) == 0)
                await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES ('F1', 'Factura', False)");
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Facturas 2026", 1, 99999, "F2026", false, true);
            var serie = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO Actividades (IdSociedad, Codigo, Nombre, Deducible, Activa, RelacionInquilinos) VALUES ('T01', 'LOCALES', 'Alquiler de locales', 2, True, True)");
            var locales = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO Actividades (IdSociedad, Codigo, Nombre, Deducible, Activa, RelacionInquilinos) VALUES ('T01', 'VIV', 'Alquiler de viviendas', 0, True, False)");
            var viviendas = await s.UltimoIdAsync();
            async Task<int> Centro(string codigo, int? actividad, int? padre)
            {
                await s.EjecutarAsync("INSERT INTO CentrosCoste (IdSociedad, Codigo, Nombre, EsImputable, EstaActivo, Orden, Nivel, RutaJerarquica, RutaOrden, IdActividad, IdCentroCostePadre) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", "T01", codigo, "Centro " + codigo, true, true, (short)1, (byte)1, codigo, codigo, actividad, padre);
                return await s.UltimoIdAsync();
            }
            var cLocales = await Centro("100", locales, null);
            var cLocal2 = await Centro("101", null, cLocales);
            var cViv = await Centro("200", viviendas, null);
            async Task<int> Inquilino(string nombre, string nif, int idCliente, string? email)
            {
                await s.EjecutarAsync("INSERT INTO Terceros (TipoPersona, Nombre, RazonSocial, NIF, Activo, Version) VALUES ('JURIDICA', ?, ?, ?, True, 0)", nombre, nombre + ", S.L.", nif);
                var t = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO Clientes (IdCliente, IdTercero, Activo, FechaAlta) VALUES (?, ?, True, ?)", idCliente, t, new DateTime(2026, 1, 1));
                if (email is not null)
                    await s.EjecutarAsync("INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos) VALUES (?, 'EMAIL', 'Principal', ?, True, False, False)", t, email);
                return t;
            }
            var i1 = await Inquilino("Inquilino Uno", "B87654323", 9401, "uno@ejemplo.test");
            var i2 = await Inquilino("Inquilino Dos", "A58818501", 9402, "dos@ejemplo.test");
            var i3 = await Inquilino("Inquilino Tres", "B66000061", 9403, null);
            await Inquilino("Inquilino Cuatro", "B61000004", 9404, "cuatro@ejemplo.test");
            async Task<int> Factura(string numero, int cliente, byte estado, decimal b, decimal iva, decimal ret, params (decimal Base, decimal Iva, int Centro)[] lineas)
            {
                await s.EjecutarAsync("INSERT INTO Facturas (IdSociedadEjercicio, IdSerie, NumeroFactura, IdCliente, Nombre, Descripcion, EstadoFactura, TipoFactura, FechaCreacion, FechaFactura, " +
                    "BaseImponible, IVA, Retencion, ImporteTotal) VALUES (?, ?, ?, ?, ?, ?, ?, 'F1', ?, ?, ?, ?, ?, ?)",
                    9001, serie, numero, cliente, "Inquilino", "Alquiler " + numero, estado, new DateTime(2026, 3, 1), new DateTime(2026, 3, 1), b, iva, ret, b + iva - ret);
                var f = await s.UltimoIdAsync();
                var n = 1;
                foreach (var l in lineas)
                    await s.EjecutarAsync("INSERT INTO LineasFactura (IdFactura, NumeroLinea, Descripcion, BaseImponible, CuotaIVA, ImporteTotal, EsSuplido, IdCentroCoste) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                        f, n++, "Renta", l.Base, l.Iva, l.Base + l.Iva, false, l.Centro);
                return f;
            }
            var f1 = await Factura("F2026-1", 9401, 1, 1000m, 210m, 190m, (1000m, 210m, cLocales));
            await Factura("F2026-2", 9401, 1, 1000m, 105m, 95m, (500m, 105m, cLocal2), (500m, 0m, cViv));
            await Factura("F2026-3", 9402, 1, 800m, 0m, 0m, (800m, 0m, cViv));
            await Factura("F2026-4", 9401, 3, 700m, 147m, 133m, (700m, 147m, cLocales));
            await Factura("F2026-5", 9402, 1, 400m, 84m, 76m, (400m, 84m, cLocales));
            await Factura("F2026-6", 9403, 1, 300m, 63m, 57m, (300m, 63m, cLocales));
            // Sin retención (p. ej. la repercusión de unas obras): no entran, y un inquilino que solo tiene de estas no sale.
            await Factura("F2026-7", 9401, 1, 600m, 126m, 0m, (600m, 126m, cLocales));
            await Factura("F2026-8", 9404, 1, 500m, 105m, 0m, (500m, 105m, cLocales));
            return (i1, i2, i3, f1);
        });
    }

    [Fact]
    public async Task LaRelacionDelInquilinoSumaSusFacturasConRetencionDeLasActividadesMarcadas()
    {
        var (i1, _, _, _) = await InquilinosAsync();
        var lista = await Servicio(new DateTime(2026, 12, 13)).ListarAsync(_ctx);
        var relaciones = lista.Filas.Where(f => f.Tipo == TipoCertificado.Inquilinos).ToList();
        Assert.Equal(3, relaciones.Count);
        var uno = Assert.Single(relaciones, f => f.Calculado.IdTercero == i1).Calculado;
        // F1 entera y la mitad de Locales de F2 (centro hijo sin actividad propia): base 500, su IVA 105 y la mitad de la retención; ni F3 (Viviendas), ni F4 (borrador),
        // ni F7 (sin retención); el inquilino Cuatro, que solo tiene F8 sin retención, no sale.
        Assert.Equal(["F2026-1", "F2026-2"], uno.Facturas.Select(f => f.Numero));
        Assert.Equal((1500m, 190m + 47.50m), (uno.Importe, uno.Retencion!.Value));
        Assert.Equal(105m, uno.Facturas[1].Iva);
        Assert.Equal(uno.Facturas.Sum(f => f.Base), uno.Importe);
        Assert.Equal(uno.Facturas.Sum(f => f.Retencion), uno.Retencion);
        Assert.False(lista.Tipos[TipoCertificado.Inquilinos].SaleDefinitivo);
        Assert.True((await Servicio(new DateTime(2027, 1, 10)).ListarAsync(_ctx)).Tipos[TipoCertificado.Inquilinos].SaleDefinitivo);
    }

    [Fact]
    public async Task GenerarGuardaElPdfVinculadoAlTerceroYAlEjercicioYUnCambioLoDejaDesactualizado()
    {
        var (i1, _, _, f1) = await InquilinosAsync();
        var s = Servicio(new DateTime(2026, 12, 13));
        var lista = await s.ListarAsync(_ctx);
        var fila = Assert.Single(lista.Filas, f => f.Tipo == TipoCertificado.Inquilinos && f.Calculado.IdTercero == i1);
        Assert.Equal(EstadoCertificado.SinGenerar, fila.Estado);
        var g = await s.GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        Assert.False(g.Valor.Definitivo);
        Assert.True(File.Exists(g.Valor.RutaCompleta));
        Assert.Contains(Path.Combine("2026", "Certificados"), g.Valor.RutaCompleta);

        var documentos = new ProConta.Documentos.ServicioDocumentos(Bd, "");
        Assert.Contains(await documentos.DeAsync("T01", new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Tercero, i1, null, "")), d => d.IdDocumento == g.Valor.IdDocumento);
        Assert.Contains(await documentos.DeAsync("T01", new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Ejercicio, 9001, null, "")), d => d.IdDocumento == g.Valor.IdDocumento);
        Assert.Equal(ServicioCertificados.TipoDocumento, (await documentos.DeAsync("T01", new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Tercero, i1, null, ""))).Single().Tipo);

        lista = await s.ListarAsync(_ctx);
        Assert.Equal(EstadoCertificado.Borrador, Assert.Single(lista.Filas, f => f.Tipo == TipoCertificado.Inquilinos && f.Calculado.IdTercero == i1).Estado);

        await Bd.EjecutarAsync(x => x.EjecutarAsync("UPDATE Facturas SET Retencion = 200 WHERE IdFactura = ?", f1));
        lista = await s.ListarAsync(_ctx);
        fila = Assert.Single(lista.Filas, f => f.Tipo == TipoCertificado.Inquilinos && f.Calculado.IdTercero == i1);
        Assert.Equal(EstadoCertificado.Desactualizado, fila.Estado);
        Assert.Contains(fila, lista.Pendientes);

        var otra = await s.GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        Assert.Equal(g.Valor.IdDocumento, otra.Valor.IdDocumento);
        Assert.Equal(2, (await documentos.VersionesAsync(g.Valor.IdDocumento)).Count);
        Assert.Equal(EstadoCertificado.Borrador, Assert.Single((await s.ListarAsync(_ctx)).Filas, f => f.Tipo == TipoCertificado.Inquilinos && f.Calculado.IdTercero == i1).Estado);
    }

    [Fact]
    public async Task ElCorreoDeCadaTerceroLlevaSoloSusDocumentosYSeAnotaAlAceptarlo()
    {
        var (i1, i2, sinEmail, _) = await InquilinosAsync();
        var s = Servicio(new DateTime(2026, 12, 13));
        var lista = await s.ListarAsync(_ctx);
        var filas = lista.Filas.Where(f => f.Tipo == TipoCertificado.Inquilinos).ToList();
        var destinos = await s.DestinosAsync(filas.Select(f => f.Calculado.IdTercero!.Value));
        Assert.False(destinos[sinEmail].TieneEmail);
        Assert.Equal(["uno@ejemplo.test"], destinos[i1].Para);

        var (asunto, texto) = ServicioCertificados.Plantilla(false, 2026, "Sociedad sintética");
        var correos = new List<CorreoCertificados>();
        foreach (var g in filas.GroupBy(f => f.Calculado.IdTercero!.Value))
        {
            var r = await s.PrepararCorreoAsync(_ctx, lista, [.. g], destinos[g.Key], asunto, texto, Pdf, _actor);
            if (g.Key == sinEmail) { Assert.False(r.EsCorrecto); continue; }
            Assert.True(r.EsCorrecto, r.Error?.TextoOperador());
            correos.Add(r.Valor);
        }
        Assert.Equal(2, correos.Count);
        var uno = Assert.Single(correos, c => c.IdTercero == i1);
        var dos = Assert.Single(correos, c => c.IdTercero == i2);
        Assert.Single(uno.Adjuntos);
        Assert.Contains("Inquilino Uno", uno.Adjuntos[0].Nombre);
        Assert.DoesNotContain(dos.Adjuntos, a => a.Nombre.Contains("Inquilino Uno"));
        Assert.True(uno.ConBorradores);
        Assert.Contains(ServicioCertificados.FraseBorrador, uno.Texto);
        Assert.DoesNotContain(uno.Origenes, o => dos.Origenes.Any(x => x.IdCertificadoTercero == o.IdCertificadoTercero));

        // El servidor acepta el de Uno y el de Dos sigue en la cola: solo se anota el de Uno, con su dirección.
        await Bd.EjecutarAsync(async x =>
        {
            async Task Mensaje(CorreoCertificados c, string estado, string messageId)
            {
                await x.EjecutarAsync("INSERT INTO MensajesCorreo (IdSociedadEjercicio, TipoCorreo, TipoOrigen, IdOrigen, MessageId, Remitente, Asunto, Estado, NumeroIntentos, FechaCreacion, Operador, Version) " +
                    "VALUES (9001, 'OTRO', ?, ?, ?, 'sociedad@ejemplo.test', ?, ?, 1, ?, 'operador.prueba', 0)",
                    ServicioCertificados.OrigenCorreo, c.Origenes[0].IdCertificadoTercero, messageId, c.Asunto, estado, new DateTime(2026, 12, 13, 12, 0, 0));
                var m = await x.UltimoIdAsync();
                foreach (var o in c.Origenes)
                    await x.EjecutarAsync("INSERT INTO OrigenesMensajeCorreo (IdMensajeCorreo, TipoOrigen, IdOrigen) VALUES (?, ?, ?)", m, ServicioCertificados.OrigenCorreo, o.IdCertificadoTercero);
                foreach (var p in c.Para)
                    await x.EjecutarAsync("INSERT INTO DestinatariosMensajeCorreo (IdMensajeCorreo, Tipo, Direccion, Resultado) VALUES (?, 'TO', ?, 'Aceptado')", m, p);
            }
            await Mensaje(uno, "Aceptado", "<uno@ejemplo.test>");
            await Mensaje(dos, "Pendiente", "<dos@ejemplo.test>");
            return 0;
        });
        Assert.Equal(1, await s.RegistrarEnviosAsync(correos.SelectMany(c => c.Origenes.Select(o => o.IdCertificadoTercero))));
        var despues = (await s.ListarAsync(_ctx)).Filas.Where(f => f.Tipo == TipoCertificado.Inquilinos).ToList();
        var fUno = Assert.Single(despues, f => f.Calculado.IdTercero == i1);
        Assert.NotNull(fUno.FechaEnvio);
        Assert.Equal("uno@ejemplo.test", fUno.EnviadoA);
        Assert.Null(Assert.Single(despues, f => f.Calculado.IdTercero == i2).FechaEnvio);
    }

    /// <summary>
    /// Dos socios al 50 % con su 526 y su 4751, reservas voluntarias, 50.000 € pagados a cuenta a cada uno y el reparto del 15/12 confirmado (lo mismo
    /// que el 193 de Modelo123AccessTests).
    /// </summary>
    private async Task RepartoAsync()
    {
        await SociedadAsync();
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("113", "Reservas voluntarias"), ("526", "Dividendo activo a pagar"), ("475", "HP acreedora"), ("572", "Bancos") })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre, EsImputable: false))).EsCorrecto);
        foreach (var (codigo, nombre) in new[] { ("1130000", "Reservas voluntarias"), ("5260001", "Socia Uno"), ("5260002", "Socio Dos"),
                     ("4751011", "Socia Uno"), ("4751012", "Socio Dos"), ("5720001", "Banco sintético") })
        {
            var c = await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
        var reservas = new Asiento(_ctx, new DateTime(2026, 1, 1), "Reservas sintéticas");
        reservas.Apuntes.AddRange([Apunte.AlDebe("5720001", 200000m), Apunte.AlHaber("1130000", 200000m)]);
        var pago1 = new Asiento(_ctx, new DateTime(2026, 6, 30), "Pago a cuenta Socia Uno");
        pago1.Apuntes.AddRange([Apunte.AlDebe("5260001", 50000m), Apunte.AlHaber("5720001", 50000m)]);
        var pago2 = new Asiento(_ctx, new DateTime(2026, 6, 30), "Pago a cuenta Socio Dos");
        pago2.Apuntes.AddRange([Apunte.AlDebe("5260002", 50000m), Apunte.AlHaber("5720001", 50000m)]);
        Assert.True((await new MotorAsientosAccess(Bd).GuardarManualesAsync([reservas, pago1, pago2], _actor, "Datos sintéticos")).EsCorrecto);
        await Bd.EjecutarAsync(async s =>
        {
            foreach (var (nombre, nif, c526, c4751) in new[] { ("Socia Uno", "00000000T", "5260001", "4751011"), ("Socio Dos", "00000001R", "5260002", "4751012") })
            {
                await s.EjecutarAsync("INSERT INTO Terceros (Nombre, NIF, CodigoPostal, Activo, Version) VALUES (?, ?, ?, ?, ?)", nombre, nif, "08001", true, 0);
                var t = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO Socios (IdTercero, Activo, FechaAlta) VALUES (?, ?, ?)", t, true, new DateTime(2020, 1, 1));
                var socio = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO SociosSociedad (IdSocio, IdSociedad, Participacion, IdIdentidadDividendos, IdIdentidadRetencion, Activo) VALUES (?, ?, ?, ?, ?, ?)",
                    socio, "T01", 50m, _identidades[c526], _identidades[c4751], true);
            }
            return 0;
        });
        var dividendos = new ServicioDividendos(Bd, new MotorAsientosAccess(Bd), new CatalogoCuentasAccess(Bd), null, new RelojFijo(new DateTime(2026, 12, 15, 10, 0, 0)));
        var datos = await dividendos.DatosAsync(_ctx, new DateTime(2026, 12, 15));
        var reparto = await dividendos.ConfirmarAsync(_ctx, new DateTime(2026, 12, 15), [.. datos.Socios.Select(s => new NetoSocio(s.IdSocio, s.NetoPropuesto))], null, null, _actor);
        Assert.True(reparto.EsCorrecto, reparto.Error?.TextoOperador());
    }

    [Fact]
    public async Task ElDeDividendosSaleDelCientoNoventaYTresEnBorradorHastaQueSePresenta()
    {
        await RepartoAsync();
        var hoy = new DateTime(2027, 1, 10);
        var s = Servicio(hoy);
        var lista = await s.ListarAsync(_ctx);
        var d193 = await new Servicio193(Bd, new ServicioTgvi(Bd, new ClienteTgviHttp(), null, new RelojFijo(hoy)), new RelojFijo(hoy)).CalcularAsync(_ctx);
        var div = lista.Filas.Where(f => f.Tipo == TipoCertificado.Dividendos).ToList();
        Assert.Equal(2, div.Count);
        foreach (var p in d193.Perceptores)
        {
            var f = Assert.Single(div, x => x.Calculado.Nif == Modelo347.Nif(p.Socio.Nif));
            Assert.Equal((p.Base, p.Retencion), (f.Calculado.Importe, f.Calculado.Retencion!.Value));
            Assert.NotNull(f.Calculado.IdTercero);
        }
        Assert.False(lista.Tipos[TipoCertificado.Dividendos].SaleDefinitivo);
        Assert.Contains("BORRADOR", lista.Tipos[TipoCertificado.Dividendos].Aviso);
        var g = await s.GenerarAsync(_ctx, lista, div[0], Pdf, _actor);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        Assert.False(g.Valor.Definitivo);
        Assert.Contains("BORRADOR", await File.ReadAllTextAsync(g.Valor.RutaCompleta));

        // Presentado el 193 con el total de hoy: lo que se genere sale definitivo, y el borrador queda entre los pendientes.
        await Bd.EjecutarAsync(async x =>
        {
            var pruebas = x.LeerEsquema().ExisteColumna("Configuracion", "EntornoPruebas") && await x.EscalarAsync("SELECT TOP 1 EntornoPruebas FROM Configuracion") is bool b && b;
            return await x.EjecutarAsync(
                "INSERT INTO PresentacionesAeat (IdSociedad, Modelo, Ejercicio, Periodo, Entorno, FechaHora, Csv, Justificante, Importe, Resultado, Fichero, Origen) " +
                "VALUES ('T01', '193', 2026, '0A', ?, ?, 'CSVSINTETICO0193', '1930000000001', ?, ?, 'fichero', 'PROGRAMA')",
                pruebas ? "PRUEBAS" : "PRODUCCION", new DateTime(2027, 1, 9), d193.TotalRetenciones, d193.TotalRetenciones);
        });
        lista = await s.ListarAsync(_ctx);
        Assert.True(lista.Tipos[TipoCertificado.Dividendos].SaleDefinitivo);
        var borrador = Assert.Single(lista.Filas, f => f.Tipo == TipoCertificado.Dividendos && f.Estado == EstadoCertificado.Borrador);
        Assert.Contains(borrador, lista.Pendientes);
        var def = await s.GenerarAsync(_ctx, lista, borrador, Pdf, _actor);
        Assert.True(def.Valor.Definitivo);
        Assert.DoesNotContain("BORRADOR", await File.ReadAllTextAsync(def.Valor.RutaCompleta));
        Assert.Equal(EstadoCertificado.Definitivo, Assert.Single((await s.ListarAsync(_ctx)).Filas, f => f.IdCertificadoTercero == def.Valor.IdCertificadoTercero).Estado);
    }
}
