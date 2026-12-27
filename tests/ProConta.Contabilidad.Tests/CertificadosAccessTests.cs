using System.Text;
using ProConta.Contabilidad.Certificados;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Dividendos;
using ProConta.Contabilidad.Iva;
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
            new Declarado347("B66000068", "PROVEEDOR", "08", 'A', [0m, 14520m, 8228m, 0m], false),
            new Declarado347("B66000068", "PROVEEDOR", "08", 'B', [4000m, 0m, 0m, 0m], false),
            new Declarado347("B66000062", "INQUILINO", "08", 'B', [1000m, 1000m, 1000m, 1000m], false),
            new Declarado347("B66000062", "INQUILINO", "08", 'B', [500m, 500m, 500m, 500m], false, ArrendamientoLocal: true),
        ], [], []);
        var c347 = ServicioCertificados.De347(d347, sinFicha).ToList();
        Assert.Equal(3, c347.Count);
        Assert.Equal(22748m, Assert.Single(c347, c => c.Nif == "B66000068" && c.Clave == "A").Importe);
        Assert.Equal(4000m, Assert.Single(c347, c => c.Nif == "B66000068" && c.Clave == "B").Importe);
        var inq = Assert.Single(c347, c => c.Nif == "B66000062");
        Assert.Equal(d347.Declarados.Where(x => x.Nif == "B66000062").Sum(x => x.Total), inq.Importe);
        Assert.Equal([1500m, 1500m, 1500m, 1500m], inq.Lineas.Select(l => l.Importe));
        Assert.Null(inq.Retencion);
    }

    /// <summary>
    /// Una línea por nómina, factura, reparto o asiento del 347 (propietario 2026-12-14 09:43 y 09:47): por tipo, la suma de las líneas de cada
    /// trimestre es la del modelo en ese trimestre, la de todas es el total del documento (el del modelo anual), y el documento lleva un subtotal
    /// por trimestre con movimiento (en los dividendos, solo si hay repartos en más de un trimestre).
    /// </summary>
    [Fact]
    public void ElDetalleTieneUnaLineaPorDocumentoYSusSubtotalesTrimestralesSumanElTotalDelModelo()
    {
        var sinFicha = new Dictionary<string, ServicioCertificados.TerceroCertificado>();
        var emisor = new EmisorCertificado("Sociedad Sintética, S.L.", "B12345674", null, "08001 Barcelona", "Ana Administradora", "00000000T");
        var quien = new Dictionary<string, PerceptorInformativa> { ["E1"] = P("00000000T", "UNO EMPLEADO"), ["P2"] = P("00000001R", "DOS PROFESIONAL"), ["P3"] = P("00000003A", "TRES ARRENDADOR") };
        PercepcionRetencion R(ClaseRetencionModelo clase, string perceptor, DateTime fecha, decimal importe, decimal ret, string documento, decimal especie = 0m, decimal ingreso = 0m) =>
            new(clase, perceptor, fecha, importe, ret, especie, ingreso, documento);
        var percepciones = new List<PercepcionRetencion>
        {
            R(ClaseRetencionModelo.Trabajo, "E1", new(2026, 1, 31), 1000m, 150m, "Nómina mensual del 31/01/2026"),
            R(ClaseRetencionModelo.Trabajo, "E1", new(2026, 2, 28), 1000m, 150m, "Nómina mensual del 28/02/2026", 50m, 10m),
            R(ClaseRetencionModelo.Trabajo, "E1", new(2026, 6, 30), 1200m, 180m, "Nómina extra del 30/06/2026"),
            // Una factura de marzo contabilizada en abril cuenta en el 2T del 111: su fecha es la de la factura, su trimestre el del asiento.
            R(ClaseRetencionModelo.Profesionales, "P2", new(2026, 4, 2), 800m, 120m, "Factura F-1 del 31/03/2026"),
            R(ClaseRetencionModelo.Profesionales, "P2", new(2026, 9, 15), 400m, 60m, "Factura F-2 del 15/09/2026"),
            R(ClaseRetencionModelo.Arrendamientos, "P3", new(2026, 1, 5), 1000m, 190m, "Factura A-1 del 05/01/2026"),
            R(ClaseRetencionModelo.Arrendamientos, "P3", new(2026, 2, 5), 1000m, 190m, "Factura A-2 del 05/02/2026"),
            R(ClaseRetencionModelo.Arrendamientos, "P3", new(2026, 11, 5), 1000m, 190m, "Factura A-3 del 05/11/2026"),
        };
        var d190 = Modelo190.Calcular(percepciones, 2026, Declarante, k => quien[k], new Dictionary<string, string>());
        var d180 = Modelo180.Calcular(percepciones, 2026, Declarante, k => quien[k]);
        var d193 = new Declaracion193(2026, Declarante,
        [
            new Perceptor193(P("00000004G", "CUATRO SOCIO"), 10000m, 19m, 1900m, "Junta del 30/06/2026", new DateTime(2026, 6, 30)),
            new Perceptor193(P("00000004G", "CUATRO SOCIO"), 5000m, 19m, 950m, "Junta del 15/12/2026", new DateTime(2026, 12, 15)),
            new Perceptor193(P("00000005M", "CINCO SOCIO"), 2000m, 19m, 380m, "Junta del 30/06/2026", new DateTime(2026, 6, 30)),
        ], [], []);
        static LineaIva Venta(int trim, int asiento, string? factura, decimal b, decimal tipo) =>
            new(new DateTime(2026, trim * 3 - 1, 10), trim, asiento, SentidoIva.Repercutido, OperacionIva.Nacional, false, tipo, null, null, null, DeduccionIva.Deducible100,
                "CLIENTE", "B66000068", factura, b, b * tipo / 100m, 0m, null, null);
        // Una factura con dos tipos de IVA es una sola línea; un asiento del libro sin número de factura sale como «Asiento nº …».
        var d347 = Modelo347.Calcular([Venta(1, 11, "V-1", 1000m, 21m), Venta(1, 11, "V-1", 500m, 10m), Venta(1, 12, "V-2", 1000m, 21m), Venta(3, 13, null, 2000m, 21m)],
            2026, Declarante, _ => false, _ => "08001");

        var todos = ServicioCertificados.De190(d190, sinFicha).Concat(ServicioCertificados.De180(d180, sinFicha))
            .Concat(ServicioCertificados.De193(d193, sinFicha)).Concat(ServicioCertificados.De347(d347, sinFicha)).ToList();
        Assert.Equal(6, todos.Count);
        foreach (var c in todos)
        {
            var esTrabajo = c.Tipo == TipoCertificado.Trabajo;
            decimal Importe(IEnumerable<DetalleCertificado> l) => l.Sum(x => x.Importe + (esTrabajo ? x.Especie : 0m));
            decimal Retencion(IEnumerable<DetalleCertificado> l) => l.Sum(x => (x.Retencion ?? 0m) + (esTrabajo ? x.IngresoCuenta : 0m));
            Assert.Equal((c.Importe, c.Retencion ?? 0m), (Importe(c.DetalleDocumentos), Retencion(c.DetalleDocumentos)));
            var html = DocumentoCertificado.Html(c, 2026, emisor, new DestinatarioCertificado(c.Nombre, c.Nif, null, null), new DateTime(2027, 1, 20), borrador: false);
            var trimestres = c.DetalleDocumentos.GroupBy(x => x.Trimestre).ToList();
            var conSubtotales = c.Tipo != TipoCertificado.Dividendos || trimestres.Count > 1;
            foreach (var t in trimestres)
            {
                // Lo que da el modelo en ese trimestre, desde sus datos de origen.
                var delModelo = c.Tipo switch
                {
                    TipoCertificado.Operaciones347 => d347.Declarados.Single(x => x.Nif == c.Nif).Trimestres[t.Key - 1],
                    TipoCertificado.Dividendos => d193.Perceptores.Where(p => p.Socio.Nif == c.Nif && (p.Fecha!.Value.Month + 2) / 3 == t.Key).Sum(p => p.Base),
                    _ => percepciones.Where(p => quien[p.Perceptor].Nif == c.Nif && (p.Fecha.Month + 2) / 3 == t.Key).Sum(p => p.Dinerario + p.Especie),
                };
                Assert.Equal(delModelo, Importe(t));
                var etiqueta = t.Key switch { 1 => "1.er", 2 => "2.º", 3 => "3.er", _ => "4.º" };
                var subtotal = $"Total {etiqueta} trimestre ({t.Count()} ";
                if (conSubtotales)
                {
                    var i = html.IndexOf(subtotal, StringComparison.Ordinal);
                    Assert.True(i >= 0, $"{c.Tipo}: falta «{subtotal}»");
                    Assert.Contains(DocumentoCertificado.Euros(t.Sum(x => x.Importe)), html[i..html.IndexOf("</tr>", i, StringComparison.Ordinal)]);
                }
                else Assert.DoesNotContain(subtotal, html);
            }
            Assert.Contains($"Total del año ({c.DetalleDocumentos.Count} ", html);
            foreach (var x in c.DetalleDocumentos) Assert.Contains(System.Net.WebUtility.HtmlEncode(x.Documento), html);
        }
        var trabajo = todos.Single(c => c.Tipo == TipoCertificado.Trabajo);
        Assert.Equal(["Nómina mensual", "Nómina mensual", "Nómina extra"], trabajo.DetalleDocumentos.Select(x => x.Documento));
        var prof = todos.Single(c => c.Tipo == TipoCertificado.Profesionales).DetalleDocumentos[0];
        Assert.Equal(("F-1", new DateTime(2026, 3, 31), 2, 15m), (prof.Documento, prof.Fecha!.Value, prof.Trimestre, prof.Porcentaje!.Value));
        var v = todos.Single(c => c.Tipo == TipoCertificado.Operaciones347).DetalleDocumentos;
        Assert.Equal(["V-1", "V-2", "Asiento nº 13"], v.Select(x => x.Documento));
        Assert.Equal((1500m, 260m, 1760m), (v[0].Base!.Value, v[0].Iva!.Value, v[0].Importe));
        Assert.Equal(d347.Declarados.Single().Total, v.Sum(x => x.Importe));

        // La relación de inquilinos también lleva el subtotal de cada trimestre.
        var relacion = new Certificado(TipoCertificado.Inquilinos, "B87654323", "", "Inquilino", null, "", 2000m, 380m, [],
            [new FacturaInquilino(1, "F-1", new DateTime(2026, 1, 1), "Alquiler enero", 1000m, 210m, 190m), new FacturaInquilino(2, "F-2", new DateTime(2026, 4, 1), "Alquiler abril", 1000m, 210m, 190m)]);
        var hr = DocumentoCertificado.Html(relacion, 2026, emisor, new DestinatarioCertificado("Inquilino", "B87654323", null, null), new DateTime(2027, 1, 20), borrador: false);
        Assert.Contains("Total 1.er trimestre (1 factura)", hr);
        Assert.Contains("Total 2.º trimestre (1 factura)", hr);
        Assert.Contains("Total del año (2 facturas)", hr);
    }

    /// <summary>
    /// Un tercero del 347 con el NIF sin la letra de control (propietario 2026-12-15 20:16): sale en la lista con el aviso, como los que no tienen
    /// email, en lugar de desaparecer; los demás, como siempre.
    /// </summary>
    [Fact]
    public void ElTerceroDel347ConElNifSinLetraSaleConElAvisoDeNifIncompleto()
    {
        var sinFicha = new Dictionary<string, ServicioCertificados.TerceroCertificado>();
        static LineaIva Venta(int trim, string nif, string nombre, decimal b) =>
            new(new DateTime(2026, trim * 3 - 1, 10), trim, trim, SentidoIva.Repercutido, OperacionIva.Nacional, false, 0m, null, null, null, DeduccionIva.Deducible100,
                nombre, nif, $"V-{trim}", b, 0m, 0m, null, null);
        var d347 = Modelo347.Calcular([Venta(1, "12345678", "INQUILINA", 2000m), Venta(2, "12345678", "INQUILINA", 2000m), Venta(1, "B66000068", "EMPRESA", 4000m)],
            2026, Declarante, _ => false, _ => "08001");
        var c347 = ServicioCertificados.De347(d347, sinFicha).ToList();
        Assert.Equal(2, c347.Count);
        var inquilina = Assert.Single(c347, c => c.NifIncompleto);
        Assert.Equal(("12345678", 4000m, 2), (inquilina.Nif, inquilina.Importe, inquilina.DetalleDocumentos.Count));
        Assert.Contains("12345678Z", inquilina.Detalle);
        Assert.False(Assert.Single(c347, c => c.Nif == "B66000068").NifIncompleto);
    }

    /// <summary>
    /// Los terceros del 347 con algo que corregir (propietario 2026-12-16 18:20): sin NIF o con un NIF español incorrecto salen con su aviso y la nota de
    /// que no irán en el modelo; sin código postal, con su aviso y sin nota; el extranjero por su ficha no sale ni se marca.
    /// </summary>
    [Fact]
    public void ElTerceroDel347SinNifConNifIncorrectoOSinCodigoPostalSaleConSuAviso()
    {
        var sinFicha = new Dictionary<string, ServicioCertificados.TerceroCertificado>();
        static LineaIva Venta(int trim, string? nif, string nombre, decimal b) =>
            new(new DateTime(2026, trim * 3 - 1, 10), trim, trim, SentidoIva.Repercutido, OperacionIva.Nacional, false, 0m, null, null, null, DeduccionIva.Deducible100,
                nombre, nif, $"V-{trim}", b, 0m, 0m, null, null);
        var d347 = Modelo347.Calcular(
            [Venta(1, null, "SIN NIF", 4000m), Venta(1, "12345678A", "LETRA MAL", 4000m), Venta(1, "B66000062", "CONTROL MAL", 4000m),
             Venta(1, "B66000068", "SIN CP", 4000m), Venta(1, "00000001R", "BIEN", 4000m), Venta(1, "FR12345678901", "FRANCESA", 4000m),
             Venta(1, "Y1234567A", "EXTRANJERO POR FICHA", 4000m), Venta(1, "12345678B", "POCO", 1000m), Venta(4, null, "HUESPED SIMPLIFICADA", 4000m)],
            2026, Declarante, _ => false, nif => nif == "B66000068" ? null : "08001", nifExtranjero: n => n == "Y1234567A", simplificada: l => l.Trimestre == 4);
        Assert.Equal(3, d347.Errores.Count(e => e.Contains("NIF")));
        var c = ServicioCertificados.De347(d347, sinFicha).ToDictionary(x => x.Nombre);
        Assert.Equal(["BIEN", "CONTROL MAL", "EXTRANJERO POR FICHA", "LETRA MAL", "SIN CP", "SIN NIF"], c.Keys.Order(StringComparer.Ordinal));
        Assert.False(c["EXTRANJERO POR FICHA"].ConErrores);  // su ficha lo da por extranjero: no se marca, como hasta ahora
        Assert.Equal((ProblemaNif.Sin, 4000m), (c["SIN NIF"].ProblemaNif, c["SIN NIF"].Importe));
        Assert.Equal(ProblemaNif.Incorrecto, c["LETRA MAL"].ProblemaNif);
        Assert.Equal(ProblemaNif.Incorrecto, c["CONTROL MAL"].ProblemaNif);
        Assert.True(c["SIN CP"].SinCodigoPostal);
        Assert.Equal(("Falta el código postal", (string?)null), (c["SIN CP"].Avisos.Single().Corto, c["SIN CP"].Nota347));
        Assert.Contains("no irán en el modelo 347", c["SIN NIF"].Nota347);
        Assert.Equal("NIF incorrecto", c["LETRA MAL"].Avisos.Single().Corto);
        Assert.False(c["BIEN"].ConErrores);
    }

    [Fact]
    public void EnLosOtrosTiposElNifQueFaltaOEsIncorrectoSeMarcaYElExtranjeroNo()
    {
        Assert.Equal(ProblemaNif.Sin, Certificado.ProblemaDe(""));
        Assert.Equal(ProblemaNif.Incompleto, Certificado.ProblemaDe("12345678"));
        Assert.Equal(ProblemaNif.Incorrecto, Certificado.ProblemaDe("12345678A"));
        Assert.Equal(ProblemaNif.Incorrecto, Certificado.ProblemaDe("X1234567A"));
        Assert.Equal(ProblemaNif.Ninguno, Certificado.ProblemaDe("12345678Z"));
        Assert.Equal(ProblemaNif.Ninguno, Certificado.ProblemaDe("L675017"));      // pasaporte
        Assert.Equal(ProblemaNif.Ninguno, Certificado.ProblemaDe("DE118642259"));  // IVA alemán
        var trabajo = new Certificado(TipoCertificado.Trabajo, "12345678A", "", "Perceptor", null, "", 1000m, 150m, [], []) { ProblemaNif = ProblemaNif.Incorrecto };
        Assert.True(trabajo.ConErrores);
        Assert.Null(trabajo.Nota347);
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

    [Fact]
    public async Task ConElNifIncompletoSeGeneraConLaNotaDeQueNoIraEnEl347()
    {
        await SociedadAsync();
        var cal = new Certificado(TipoCertificado.Operaciones347, "12345678", "B", "Inquilina sintética", null, "Ventas · clave B", 4000m, null,
            [new LineaCertificado("1.º trimestre", 4000m, null)], []) { ProblemaNif = ProblemaNif.Incompleto };
        var fila = new FilaCertificado(cal, EstadoCertificado.SinGenerar, null, null, null, false, null, null, false);
        var lista = new ListaCertificados(2026, [fila], new Dictionary<TipoCertificado, EstadoTipoCertificado>
        {
            [TipoCertificado.Operaciones347] = new(TipoCertificado.Operaciones347, false, "Modelo 347 sin presentar", ""),
        });
        // Sale entre los pendientes y se genera como los demás, para contrastar los importes (propietario 2026-12-15 20:16, «c) Ok»).
        Assert.Single(lista.Pendientes);
        Assert.Contains("12345678Z", cal.Nota347);
        var g = await Servicio(new DateTime(2026, 12, 15)).GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        var html = Encoding.UTF8.GetString(File.ReadAllBytes(g.Valor.RutaCompleta));
        Assert.Contains(System.Net.WebUtility.HtmlEncode(cal.Nota347!), html);
    }

    private sealed class FuenteFalsa(IBaseDatos bd, IReadOnlyList<ArrendatarioEmpadronamiento> arrendatarios) : IFuenteEmpadronamiento
    {
        public int Generados { get; private set; }

        public Task<IReadOnlyList<ArrendatarioEmpadronamiento>> ArrendatariosAsync(ContextoSociedadEjercicio ctx, CancellationToken c = default) => Task.FromResult(arrendatarios);

        public Task<string> HtmlAsync(int idContrato, ContextoSociedadEjercicio ctx) => Task.FromResult($"<html>certificado del contrato {idContrato}</html>");

        public async Task<Nucleo.Resultados.Resultado<(int IdDocumento, string Ruta)>> GenerarAsync(int idContrato, ContextoSociedadEjercicio ctx, Actor actor)
        {
            Generados++;
            var g = await new ProConta.Documentos.ServicioDocumentos(bd, actor.Nombre).GuardarAsync(new ProConta.Documentos.SolicitudDocumento(ctx.IdSociedad, "CERTIFICADO",
                "Certificado de empadronamiento", "Contratos", $"Certificado empadronamiento {idContrato:0000}.pdf", new DateTime(2026, 12, 27), 2026, "CONTRATO", [],
                VersionSiMismoNombre: true), Encoding.UTF8.GetBytes("%PDF-1.4 sintetico"));
            return Nucleo.Resultados.Resultado<(int, string)>.Correcto((g.Valor.IdDocumento, g.Valor.RutaCompleta));
        }
    }

    /// <summary>
    /// Certificado de empadronamiento (tipo 7, propietario 2026-12-27 14:09): una fila por arrendatario de cada contrato vigente, siempre definitivo,
    /// fuera de «Generar los pendientes»; generarlo desde una fila lo deja generado para todos los arrendatarios del contrato con el mismo documento.
    /// </summary>
    [Fact]
    public async Task ElCertificadoDeEmpadronamientoSaleDefinitivoPorArrendatarioYNoEsPendiente()
    {
        await SociedadAsync();
        var ana = await DatosSinteticos.TerceroPersonaAsync(Bd, "Ana", "Inquilina");
        var luis = await DatosSinteticos.TerceroPersonaAsync(Bd, "Luis", "Inquilino");
        var fuente = new FuenteFalsa(Bd,
        [
            new(4, "C-0004", "Piso sintético", ana, "Ana Inquilina", "00000000T", 800m),
            new(4, "C-0004", "Piso sintético", luis, "Luis Inquilino", "00000001R", 800m),
        ]);
        var s = new ServicioCertificados(Bd, new ServicioTgvi(Bd, new ClienteTgviHttp(), null, new RelojFijo(new DateTime(2026, 12, 27))), new RelojFijo(new DateTime(2026, 12, 27)))
        {
            Empadronamiento = fuente,
        };
        var lista = await s.ListarAsync(_ctx);
        var filas = lista.Filas.Where(f => f.Tipo == TipoCertificado.Empadronamiento).ToList();
        Assert.Equal(2, filas.Count);
        Assert.All(filas, f => Assert.Equal("4", f.Calculado.Clave));
        Assert.Equal("C-0004 · Piso sintético", filas[0].Calculado.Detalle);
        Assert.True(lista.Tipos[TipoCertificado.Empadronamiento].SaleDefinitivo);
        Assert.DoesNotContain(lista.Pendientes, f => f.Tipo == TipoCertificado.Empadronamiento);
        Assert.Contains("contrato 4", await s.HtmlAsync(_ctx, filas[0].Calculado, true));

        var g = await s.GenerarAsync(_ctx, lista, filas[0], Pdf, _actor);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        Assert.True(g.Valor.Definitivo);
        Assert.Equal(1, fuente.Generados);
        var despues = (await s.ListarAsync(_ctx)).Filas.Where(f => f.Tipo == TipoCertificado.Empadronamiento).ToList();
        Assert.All(despues, f => Assert.Equal(EstadoCertificado.Definitivo, f.Estado));
        Assert.Single(despues.Select(f => f.IdDocumento).Distinct());
    }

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
            var i3 = await Inquilino("Inquilino Tres", "B66000068", 9403, null);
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
