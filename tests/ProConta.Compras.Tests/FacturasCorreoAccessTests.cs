using System.Text;
using System.Text.Json.Nodes;
using ProConta.Compras.Facturas;
using ProConta.Compras.FacturasCorreo;
using ProConta.Compras.Integraciones;
using ProConta.Compras.Reconocimiento;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;
using ProConta.Terceros.Roles;
using static ProConta.Compras.Tests.Documentos;

namespace ProConta.Compras.Tests;

/// <summary>
/// Facturas en el correo contra una copia con datos sintéticos y un QuickMail falso (integraciones/eudora-quickmail 2026-12-07): el barrido pagina,
/// une el mismo PDF por MD5, da a cada PDF su estado, se salta los remitentes excluidos, los descartes persisten y se deshacen, y «Traer» registra
/// la factura con origen Email sin contabilizarla.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Compras")]
public sealed class FacturasCorreoAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly string _raiz = BdPruebas.CarpetaTemporal();
    private readonly string _temporal = BdPruebas.CarpetaTemporal();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly ServidorQuickMailFalso _servidor = new();
    private readonly Dictionary<string, byte[]> _adjuntos = new(StringComparer.Ordinal);

    public void Dispose()
    {
        _copia.Dispose();
        foreach (var d in new[] { _raiz, _temporal })
            try { Directory.Delete(d, true); } catch (IOException) { }
    }

    private IBaseDatos Bd => _copia.Bd();

    private static string Factura(string numero) => $"""
        Emisor Ficticio S.L. NIF: {NifProveedor}
        Factura número: {numero}
        Fecha de factura: 10/02/2026
        IVA 21% 100,00 21,00
        Total factura 121,00
        """;

    /// <summary>El texto de cada PDF falso va dentro del propio fichero, así se lee igual desde la copia temporal con el nombre del MD5.</summary>
    private sealed class ExtractorPorContenido(IReadOnlyDictionary<string, string> textos) : IExtractorDocumentoFacturaCompra
    {
        public DocumentoFacturaExtraido Extraer(string rutaPdf) => Maquetado(textos[File.ReadAllText(rutaPdf)[9..]], rutaPdf);
    }

    private static readonly Dictionary<string, string> Textos = new()
    {
        ["nueva"] = Factura("FV260123"),
        ["duplicada"] = Factura("FV260555"),
        ["presupuesto"] = "Presupuesto de reforma. Sin compromiso.",
        ["escaneado"] = "",
        ["registrada"] = Factura("FV260001"),
        ["sinnif"] = """
            Tienda Online Ficticia
            Factura número: T-77
            Fecha: 10/02/2026
            Total factura 50,00
            """,
    };

    private static byte[] Pdf(string clave) => Encoding.ASCII.GetBytes("%PDF-1.4 " + clave);

    private ServicioFacturasCorreo Servicio()
    {
        var facturas = new ServicioFacturasCompra(Bd, new ServicioReconocimientoFacturaCompra(new ExtractorPorContenido(Textos)));
        var cuentas = new CatalogoCuentasAccess(Bd);
        var contabilizador = new ContabilizadorCompras(Bd, new MotorAsientosAccess(Bd), cuentas, new ServicioRoles(Bd, cuentas));
        return new ServicioFacturasCorreo(Bd, facturas, new ProcesadorFacturasCompraCorreo(Bd, facturas, contabilizador),
            (direccion, token) => new ClienteMcpQuickMail(direccion, token, new HttpClient(_servidor)), _temporal);
    }

    private async Task<int> Contar(string sql, params object?[] p) => Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(sql, p)));

    /// <summary>Empresa T01 2026 con carpeta de documentos, un proveedor con NIF, dos facturas registradas, la conexión y el buzón de QuickMail falso.</summary>
    private async Task PreparaAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética", NifSociedad);
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        Directory.CreateDirectory(Path.Combine(_raiz, "2026", "Proveedores"));
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE Sociedades SET RutaDocumentos = ? WHERE IdSociedad = ?", _raiz, "T01");
            await s.EjecutarAsync("INSERT INTO Terceros (Nombre, Activo, NIF) VALUES (?, ?, ?)", "Emisor Ficticio S.L.", true, NifProveedor);
            var idTercero = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO Proveedores (IdTercero, Activo) VALUES (?, ?)", idTercero, true);
            var idProveedor = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO IdentidadesContables (IdSociedad, Naturaleza, FechaAlta) VALUES (?, ?, ?)", "T01", (byte)0, DateTime.Today);
            var identidad = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO CuentasContables (IdIdentidadContable, IdSociedadEjercicio, Codigo, Nombre, EstaActiva, EstaBloqueada, EsImputable, SaldoInicial, SaldoActual, NumeroApuntes) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                identidad, 9001, "4000001", "Emisor Ficticio S.L.", true, false, true, 0m, 0m, 0);
            await s.EjecutarAsync("INSERT INTO CuentasProveedoresSociedad (IdProveedor, IdSociedad, Clase, IdIdentidadContable) VALUES (?, ?, ?, ?)",
                idProveedor, "T01", "PROVEEDOR", identidad);
            // Ya registradas: el mismo PDF (por MD5) y otra con el mismo NIF y número que «duplicada».
            const string Insert = "INSERT INTO FacturasCompra (Sociedad, Ejercicio, IdSociedadEjercicio, CuentaContableProveedor, NumeroFactura, Fecha, ImporteTotal, Carpeta, NIF, MD5, Pagada, Exportada, Duplicada, InversionSujetoPasivo) " +
                                  "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";
            await s.EjecutarAsync(Insert, "T01", "2026", 9001, "4000001", "FV260001", new DateTime(2026, 1, 10), 121m, "Ficticio", NifProveedor, Md5(Pdf("registrada")), false, false, false, false);
            await s.EjecutarAsync(Insert, "T01", "2026", 9001, "4000001", "FV-26/0555", new DateTime(2026, 1, 20), 121m, "Ficticio", NifProveedor, "0123456789abcdef0123456789abcdef", false, false, false, false);
            await s.EjecutarAsync("INSERT INTO ConexionesQuickMail (IdSociedad, Direccion, TokenProtegido, CuentasRevisadas, TamanoMaximoMiB) VALUES (?, ?, ?, ?, ?)",
                "T01", ClienteMcpQuickMail.DireccionPorDefecto, SecretoProtegido.Proteger("token-de-prueba"), "[\"a1\"]", 25);
            await s.EjecutarAsync("INSERT INTO RemitentesCorreoExcluidos (IdSociedad, Remitente, Motivo, FechaHora, Operador) VALUES (?, ?, ?, ?, ?)",
                "T01", "publicidad@ficticio.test", "Publicidad", DateTime.Now, "Pruebas");
            return true;
        });

        // Dos páginas: la primera con un PDF y una imagen; la segunda repite el mismo PDF en otro correo y trae el resto.
        var pagina1 = new JsonArray(ServidorQuickMailFalso.Correo("a1", "1", "Emisor <facturas@ficticio.test>", "Factura FV260123", new DateTime(2026, 2, 11), "FV260123.pdf", "logo.jpg"));
        var pagina2 = new JsonArray(
            ServidorQuickMailFalso.Correo("a1", "2", "Emisor <facturas@ficticio.test>", "Reenvío", new DateTime(2026, 2, 12), "copia.pdf", "dup.pdf", "presupuesto.pdf", "escaneo.pdf", "ya.pdf", "nodescargado.pdf", "tienda.pdf"),
            ServidorQuickMailFalso.Correo("a1", "3", "Ofertas <publicidad@ficticio.test>", "Ofertas", new DateTime(2026, 2, 13), "catalogo.pdf"));
        _adjuntos["1|0"] = Pdf("nueva");
        _adjuntos["2|0"] = Pdf("nueva");
        _adjuntos["2|1"] = Pdf("duplicada");
        _adjuntos["2|2"] = Pdf("presupuesto");
        _adjuntos["2|3"] = Pdf("escaneado");
        _adjuntos["2|4"] = Pdf("registrada");
        _adjuntos["2|6"] = Pdf("sinnif");
        _adjuntos["3|0"] = Pdf("presupuesto");
        _servidor.Herramientas["search_messages"] = a => (int)a["offset"]! == 0
            ? new JsonObject { ["messages"] = pagina1.DeepClone(), ["hasMore"] = true, ["nextOffset"] = 1 }
            : new JsonObject { ["messages"] = pagina2.DeepClone(), ["hasMore"] = false };
        _servidor.Herramientas["get_attachment"] = a => _adjuntos.TryGetValue($"{(string)a["id"]!}|{(int)a["attachmentId"]!}", out var b)
            ? new JsonObject { ["name"] = "x.pdf", ["size"] = b.Length, ["contentBase64"] = Convert.ToBase64String(b), ["contentTruncated"] = false }
            : null;
    }

    private static string Md5(byte[] b) => Convert.ToHexString(System.Security.Cryptography.MD5.HashData(b)).ToLowerInvariant();

    private static PdfCorreo De(ResultadoBarrido r, string clave) => r.Pdf.Single(p => p.Md5 == Md5(Pdf(clave)));

    [Fact]
    public async Task El_barrido_pagina_une_por_md5_y_da_a_cada_pdf_su_estado()
    {
        await PreparaAsync();
        var r = await Servicio().BarrerAsync(_ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var b = r.Valor;

        Assert.Equal(2, _servidor.Llamadas("tools/call", "search_messages"));
        Assert.All(_servidor.Peticiones.Where(p => (string?)p["params"]?["name"] == "search_messages"),
            p => Assert.Equal(("I", "pdf", "2026-01-01", "2026-12-31"), ((string?)p["params"]!["arguments"]!["query"], (string?)p["params"]!["arguments"]!["attachmentExtension"],
                (string?)p["params"]!["arguments"]!["dateFrom"], (string?)p["params"]!["arguments"]!["dateTo"])));
        Assert.Equal((3, 9, 6, 1), (b.Resumen.Correos, b.Resumen.Adjuntos, b.Resumen.PdfDistintos, b.Resumen.Excluidos));

        var nueva = De(b, "nueva");
        Assert.Equal(EstadoPdfCorreo.Nueva, nueva.Estado);
        Assert.Equal(1, nueva.OtrosCorreos);
        Assert.Equal(("Emisor Ficticio S.L.", false, "FV260123", 121m), (nueva.Lectura!.Proveedor, nueva.Lectura.ProveedorNuevo, nueva.Lectura.Numero, nueva.Lectura.Total));
        Assert.Equal(EstadoPdfCorreo.PosibleDuplicada, De(b, "duplicada").Estado);
        Assert.NotNull(De(b, "duplicada").IdRegistro);
        Assert.Equal(EstadoPdfCorreo.NoPareceFactura, De(b, "presupuesto").Estado);
        Assert.Equal(EstadoPdfCorreo.SinTexto, De(b, "escaneado").Estado);
        Assert.Equal(EstadoPdfCorreo.YaRegistrada, De(b, "registrada").Estado);
        var noDisponible = Assert.Single(b.Pdf, p => p.Md5 is null);
        Assert.Equal((EstadoPdfCorreo.NoDisponible, "nodescargado.pdf"), (noDisponible.Estado, noDisponible.Adjunto.Nombre));
        // Con total y número pero sin NIF legible (tiendas): se propone, no se esconde como «No parece factura».
        Assert.Equal(EstadoPdfCorreo.Nueva, De(b, "sinnif").Estado);
        Assert.Equal(5, b.Pdf.Count(p => p.PorRevisar));
    }

    [Fact]
    public async Task Los_descartes_persisten_excluyen_al_remitente_y_se_deshacen()
    {
        await PreparaAsync();
        var servicio = Servicio();
        var b = (await servicio.BarrerAsync(_ctx)).Valor;
        var presupuesto = De(b, "presupuesto");
        await servicio.DescartarAsync("T01", [presupuesto], "No es una factura (presupuesto, albarán, publicidad…)", excluirRemitentes: false, new Actor("Pruebas"));
        Assert.Equal(EstadoPdfCorreo.Descartada, presupuesto.Estado);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM PdfCorreoDescartados WHERE IdSociedad = ? AND Md5 = ?", "T01", presupuesto.Md5));

        // Un barrido nuevo (otro servicio, sin la caché) lo ve descartado con su motivo.
        var otro = Servicio();
        var b2 = (await otro.BarrerAsync(_ctx)).Valor;
        var descartado = De(b2, "presupuesto");
        Assert.Equal(EstadoPdfCorreo.Descartada, descartado.Estado);
        Assert.Contains("presupuesto", descartado.Nota);

        await otro.VolverAMostrarAsync(_ctx, [descartado]);
        Assert.Equal(EstadoPdfCorreo.NoPareceFactura, descartado.Estado);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM PdfCorreoDescartados WHERE IdSociedad = ?", "T01"));

        // «No proponer más PDF de este remitente»: el siguiente barrido no mira sus correos.
        await otro.DescartarAsync("T01", [De(b2, "duplicada")], "Ya está registrada con otro PDF", excluirRemitentes: true, new Actor("Pruebas"));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM RemitentesCorreoExcluidos WHERE IdSociedad = ? AND Remitente = ?", "T01", "facturas@ficticio.test"));
        var b3 = (await Servicio().BarrerAsync(_ctx)).Valor;
        Assert.Equal(9, b3.Resumen.Excluidos);
        Assert.DoesNotContain(b3.Pdf, p => p.Correo.Remitente == "facturas@ficticio.test");
    }

    [Fact]
    public async Task Traer_registra_con_origen_email_sin_contabilizar()
    {
        await PreparaAsync();
        var servicio = Servicio();
        var b = (await servicio.BarrerAsync(_ctx)).Valor;
        var nueva = De(b, "nueva");

        var traidos = await servicio.TraerAsync(_ctx, [nueva]);
        var t = Assert.Single(traidos);
        Assert.True(t.Traido, t.Mensaje);
        Assert.Contains("sin contabilizar", t.Mensaje);
        Assert.Equal(EstadoPdfCorreo.Traida, nueva.Estado);

        var fila = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdRegistro, Exportada, IdAsientoContable, OrigenDocumento, NumeroFactura, ArchivoOriginal FROM FacturasCompra WHERE MD5 = ?",
            r => (Id: r.Entero("IdRegistro"), Exportada: r.Logico("Exportada"), Asiento: r.EnteroNulo("IdAsientoContable"), Origen: r.Texto("OrigenDocumento"),
                Numero: r.Texto("NumeroFactura"), Ruta: r.Texto("ArchivoOriginal")), nueva.Md5));
        var f = Assert.Single(fila);
        Assert.Equal((nueva.IdRegistro, false, (int?)null, OrigenesDocumento.Email, "FV260123"), ((int?)f.Id, f.Exportada, f.Asiento, f.Origen, f.Numero));
        Assert.True(File.Exists(f.Ruta), f.Ruta);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Asientos"));

        // Al volver a barrer sale como «Traída» (en la sesión) y no se puede traer dos veces.
        var b2 = (await servicio.BarrerAsync(_ctx)).Valor;
        Assert.Equal(EstadoPdfCorreo.Traida, De(b2, "nueva").Estado);
        Assert.False(De(b2, "nueva").PorRevisar);
    }
}
