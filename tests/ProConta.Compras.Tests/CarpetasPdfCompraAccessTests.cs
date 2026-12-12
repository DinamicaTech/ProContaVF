using System.Text;
using ProConta.Compras.Facturas;
using ProConta.Compras.Reconocimiento;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using static ProConta.Compras.Tests.Documentos;

namespace ProConta.Compras.Tests;

/// <summary>
/// «Cambiar carpeta…» y «Cambiar nombre de carpeta…» de Facturas recibidas (compras/pantallas 2026-12-12) contra una copia de pruebas con datos
/// sintéticos: el PDF se mueve o la carpeta se renombra, y las rutas cambian en todas las facturas afectadas, en el gestor documental y en las
/// plantillas; si ya existe la carpeta, se pide fusionar y, al fusionar, no se pisa ningún PDF.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Compras")]
public sealed class CarpetasPdfCompraAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly string _raiz = BdPruebas.CarpetaTemporal();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly RelojFijo _reloj = new(new DateTime(2026, 3, 10, 10, 0, 0));

    public void Dispose()
    {
        _copia.Dispose();
        try { Directory.Delete(_raiz, true); } catch (IOException) { }
    }

    private IBaseDatos Bd => _copia.Bd();
    private string Compras => Path.Combine(_raiz, "2026", "Proveedores");

    private sealed class RelojFijo(DateTime ahora) : IReloj
    {
        public DateTime Ahora => ahora;
    }

    private sealed class ExtractorFijo(string texto) : IExtractorDocumentoFacturaCompra
    {
        public DocumentoFacturaExtraido Extraer(string rutaPdf) => Texto(texto, rutaPdf);
    }

    private ServicioFacturasCompra Servicio(string numero = "FV1") =>
        new(Bd, new ServicioReconocimientoFacturaCompra(new ExtractorFijo($"Emisor Ficticio S.L. NIF: {NifProveedor}\nNúmero de factura: {numero}\nFecha de factura: 10/02/2026\nTotal factura 121,00")), _reloj);

    private async Task<int> Contar(string sql, params object?[] p) => Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(sql, p)));

    private async Task EmpresaAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética", NifSociedad);
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET RutaDocumentos = ? WHERE IdSociedad = ?", _raiz, "T01"));
    }

    private string Pdf(string carpeta, string nombre, string contenido)
    {
        var dir = Path.Combine(Compras, carpeta);
        Directory.CreateDirectory(dir);
        var ruta = Path.Combine(dir, nombre);
        File.WriteAllBytes(ruta, Encoding.ASCII.GetBytes("%PDF-1.4 " + contenido));
        return ruta;
    }

    private async Task<int> RegistrarAsync(string carpeta, string nombre, string contenido, string numero)
    {
        var r = await Servicio(numero).ImportarAsync(_ctx, Pdf(carpeta, nombre, contenido));
        Assert.True(r.Registrada, r.Error?.ToString());
        return r.Factura!.IdRegistro;
    }

    private async Task<string> RutaGrabadaAsync(int id) =>
        (string)(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT ArchivoOriginal FROM FacturasCompra WHERE IdRegistro = ?", id)))!;

    private async Task<string?> CarpetaGrabadaAsync(int id) =>
        await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT Carpeta FROM FacturasCompra WHERE IdRegistro = ?", id)) as string;

    [Fact]
    public void La_carpeta_relativa_se_limpia_y_no_admite_rutas_completas_ni_vacias()
    {
        Assert.Equal(@"AMAZON\Devoluciones", ServicioFacturasCompra.CarpetaRelativa(@" \AMAZON\\Devoluciones.\ ").Valor);
        Assert.Equal(@"A\B", ServicioFacturasCompra.CarpetaRelativa(@"A\..\B").Valor);
        Assert.Equal("Compras.CarpetaCompleta", ServicioFacturasCompra.CarpetaRelativa(@"C:\Otra").Error!.Codigo);
        Assert.Equal("Compras.CarpetaVacia", ServicioFacturasCompra.CarpetaRelativa(@" \ ").Error!.Codigo);
        Assert.Equal("Compras.NombreConBarra", ServicioFacturasCompra.NombreCarpetaNuevo(@"A\B").Error!.Codigo);
        Assert.Equal("Amazon ES", ServicioFacturasCompra.NombreCarpetaNuevo(" Amazon ES. ").Valor);
    }

    [Fact]
    public async Task Cambiar_carpeta_mueve_el_pdf_crea_la_carpeta_y_graba_la_ruta_sin_pisar_otro_pdf()
    {
        await EmpresaAsync();
        var id = await RegistrarAsync("Ficticio", "f.pdf", "uno", "FV1");
        var ocupado = Pdf(@"Nueva\Sub", "f.pdf", "otro pdf que ya estaba");

        var r = await Servicio().CambiarCarpetaAsync([id], @"Nueva\Sub");

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var destino = Path.Combine(Compras, "Nueva", "Sub", "f (2).pdf");
        Assert.True(File.Exists(destino));
        Assert.True(File.Exists(ocupado));
        Assert.False(File.Exists(Path.Combine(Compras, "Ficticio", "f.pdf")));
        Assert.Equal(destino, await RutaGrabadaAsync(id));
        Assert.Equal("Nueva", await CarpetaGrabadaAsync(id));
        Assert.Equal(destino, (await Servicio().CargarAsync(id))!.RutaPdf);
        // El gestor documental apunta al sitio nuevo.
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM DocumentosVersiones WHERE Ruta = ?", Path.Combine("2026", "Proveedores", "Nueva", "Sub", "f (2).pdf")));

        // Si ya está allí, no hace nada y lo dice.
        var otra = await Servicio().CambiarCarpetaAsync([id], @"Nueva\Sub");
        Assert.Empty(otra.Valor.Movidos);
        Assert.Single(otra.Valor.Avisos);
    }

    [Fact]
    public async Task Cambiar_carpeta_con_varias_mueve_cada_pdf()
    {
        await EmpresaAsync();
        var a = await RegistrarAsync("Ficticio", "a.pdf", "a", "FV1");
        var b = await RegistrarAsync("Otro", "b.pdf", "b", "FV2");

        var r = await Servicio().CambiarCarpetaAsync([a, b], "Juntas");

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(2, r.Valor.Movidos.Count);
        Assert.Equal(Path.Combine(Compras, "Juntas", "a.pdf"), await RutaGrabadaAsync(a));
        Assert.Equal(Path.Combine(Compras, "Juntas", "b.pdf"), await RutaGrabadaAsync(b));
    }

    [Fact]
    public async Task Renombrar_la_carpeta_cambia_la_ruta_de_todas_sus_facturas_y_las_plantillas()
    {
        await EmpresaAsync();
        var a = await RegistrarAsync("Ficticio", "a.pdf", "a", "FV1");
        var b = await RegistrarAsync(@"Ficticio\2026", "b.pdf", "b", "FV2");
        var fuera = await RegistrarAsync("Otro", "c.pdf", "c", "FV3");
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO PlantillasReconocimientoCompra (IdSociedad, Carpeta, Campo, Pagina, Ancla, Posicion, Palabras, X, Y, DesplazamientoX, Aciertos, FechaAlta, FechaUso) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", "T01", "Ficticio", "fecha", (short)1, "Fecha", "derecha", (short)1, 0d, 0d, 0d, 1, _reloj.Ahora, _reloj.Ahora));

        var r = await Servicio().RenombrarCarpetaAsync(a, "Ficticio SL");

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(2, r.Valor.FacturasActualizadas);
        Assert.False(Directory.Exists(Path.Combine(Compras, "Ficticio")));
        Assert.Equal(Path.Combine(Compras, "Ficticio SL", "a.pdf"), await RutaGrabadaAsync(a));
        Assert.Equal(Path.Combine(Compras, "Ficticio SL", "2026", "b.pdf"), await RutaGrabadaAsync(b));
        Assert.Equal("Ficticio SL", await CarpetaGrabadaAsync(b));
        Assert.Equal(Path.Combine(Compras, "Otro", "c.pdf"), await RutaGrabadaAsync(fuera));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM PlantillasReconocimientoCompra WHERE Carpeta = ?", "Ficticio SL"));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM DocumentosVersiones WHERE Ruta = ?", Path.Combine("2026", "Proveedores", "Ficticio SL", "2026", "b.pdf")));
    }

    [Fact]
    public async Task Una_ruta_antigua_del_erp_se_localiza_y_tambien_cambia()
    {
        await EmpresaAsync();
        var a = await RegistrarAsync("Ficticio", "a.pdf", "a", "FV1");
        var erp = Pdf("Ficticio", "erp.pdf", "del erp");
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO FacturasCompra (Sociedad, Ejercicio, NumeroFactura, Fecha, ImporteTotal, Carpeta, Archivo, MD5, Pagada, Exportada, Duplicada, InversionSujetoPasivo) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", "T01", "2026", "E1", new DateTime(2026, 1, 5), 10m, "Ficticio",
            @"D:\SynologyBox\2026\Proveedores\Ficticio\erp.pdf", "md5-erp", false, false, false, false));
        var idErp = await Contar("SELECT MAX(IdRegistro) FROM FacturasCompra");

        var r = await Servicio().RenombrarCarpetaAsync(a, "Nuevo");

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(Path.Combine(Compras, "Nuevo", "erp.pdf"), await RutaGrabadaAsync(idErp));
        Assert.True(File.Exists(Path.Combine(Compras, "Nuevo", Path.GetFileName(erp))));
    }

    [Fact]
    public async Task Si_la_carpeta_existe_pide_fusionar_y_al_fusionar_no_pisa_nada()
    {
        await EmpresaAsync();
        var a = await RegistrarAsync("Ficticio", "f.pdf", "a", "FV1");
        var b = await RegistrarAsync("Destino", "f.pdf", "b", "FV2");

        var sin = await Servicio().RenombrarCarpetaAsync(a, "Destino");
        Assert.Equal(ServicioFacturasCompra.CodigoCarpetaYaExiste, sin.Error!.Codigo);
        Assert.True(File.Exists(Path.Combine(Compras, "Ficticio", "f.pdf")));

        var r = await Servicio().RenombrarCarpetaAsync(a, "Destino", fusionar: true);

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.False(Directory.Exists(Path.Combine(Compras, "Ficticio")));
        Assert.Equal(Path.Combine(Compras, "Destino", "f (2).pdf"), await RutaGrabadaAsync(a));
        Assert.Equal(Path.Combine(Compras, "Destino", "f.pdf"), await RutaGrabadaAsync(b));
    }

    [Fact]
    public async Task No_renombra_la_carpeta_de_compras_ni_una_con_un_pdf_abierto()
    {
        await EmpresaAsync();
        var raiz = await Servicio().ImportarAsync(_ctx, Pdf("", "suelta.pdf", "raiz"));
        Assert.True(raiz.Registrada, raiz.Error?.ToString());
        Assert.Equal("Compras.RenombrarRaiz", (await Servicio().RenombrarCarpetaAsync(raiz.Factura!.IdRegistro, "Otra")).Error!.Codigo);

        var a = await RegistrarAsync("Ficticio", "a.pdf", "a", "FV1");
        using (new FileStream(Path.Combine(Compras, "Ficticio", "a.pdf"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = await Servicio().RenombrarCarpetaAsync(a, "Otra");
            Assert.Equal("Compras.CarpetaEnUso", r.Error!.Codigo);
            Assert.Contains("a.pdf", r.Error.AccionCorrectora);
        }
        Assert.True(Directory.Exists(Path.Combine(Compras, "Ficticio")));
    }
}
