using System.Globalization;
using System.Xml.Linq;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.RemesasSepa;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Remesas;
using ProConta.Norma43.Tests;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Remesas SEPA de punta a punta (facturacion/remesas-sepa) contra una copia de pruebas con datos inventados: mandatos cargados, remesa
/// generada con su fichero, y la explosión de su línea N43 que casa con sus recibos exactos y la deja cargada.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class RemesasSepaAccessTests : IDisposable
{
    private const string IbanUno = "ES9121000418450200051332";
    private const string IbanDos = "ES7921000813610123456789";
    private const string IbanCobro = "ES6000491500051234567892";

    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private readonly Dictionary<string, int> _facturas = [];
    private readonly string _carpeta = BdPruebas.CarpetaTemporal();
    private int _cuentaCobro;

    public void Dispose()
    {
        _copia.Dispose();
        try { Directory.Delete(_carpeta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private IBaseDatos Bd => _copia.Bd();

    private sealed class Reloj(DateTime ahora) : IReloj
    {
        public DateTime Ahora => ahora;
    }

    private ServicioRemesasSepa Servicio => new(Bd, new Reloj(new DateTime(2026, 12, 1, 10, 0, 0)));

    private Task<T> ValorAsync<T>(string sql, params object?[] p) => Bd.EjecutarAsync(async s => (T)Convert.ChangeType((await s.EscalarAsync(sql, p))!, typeof(T), CultureInfo.InvariantCulture));

    /// <summary>
    /// Empresa T01 con su banco (y la cuenta ficticia de remesas), dos clientes con IBAN y su 430, y cuatro facturas de diciembre:
    /// S0001 (121,50, día 5) y S0002 (300, día 5) de Cliente Uno y S0003 (78,50, día 5) de Cliente Dos, domiciliadas; S0004 (700) por transferencia.
    /// </summary>
    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var catalogo = new CatalogoCuentasAccess(Bd);
        var identidades = new Dictionary<string, int>();
        foreach (var (codigo, nombre) in new[] { ("5720001", "Banco uno ficticio"), ("5550025", "Remesas ficticias"), ("4300001", "Cliente uno"), ("4300002", "Cliente dos") })
        {
            var c = await catalogo.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            identidades[codigo] = c.Valor.IdIdentidadContable;
        }
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE Sociedades SET DireccionFiscal = ?, CodigoPostalFiscal = ?, PoblacionFiscal = ? WHERE IdSociedad = ?", "Calle Inventada 1", "28001", "Madrid", "T01");
            foreach (var (cuenta, nombre, contable, iban) in new[] { ("0012345678", "Banco uno ficticio", "5720001", IbanCobro), (ServicioRemesasN43.CuentaRemesas, "Banco uno REMESAS", "5550025", (string?)null) })
            {
                await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, EntidadOriginal, Oficina, Cuenta, Iban, Divisa, Nombre, Activa) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                    "T01", "0049", "1500", cuenta, iban, "EUR", nombre, true);
                var id = await s.UltimoIdAsync();
                if (iban is not null) _cuentaCobro = id;
                await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, FechaDesde) VALUES (?, ?, ?)",
                    id, identidades[contable], new DateTime(2000, 1, 1));
            }
            foreach (var (id, nombre, sepa) in new[] { ((byte)110, "Recibo domiciliado", true), ((byte)129, "Transferencia", false) })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM FormasPago WHERE Id = ?", id), CultureInfo.InvariantCulture) == 0)
                    await s.EjecutarAsync("INSERT INTO FormasPago (Id, Descripcion, SEPA) VALUES (?, ?, ?)", id, nombre, sepa);
            var clientes = new Dictionary<string, int>();
            foreach (var (nombre, cuenta, iban) in new[] { ("Cliente Uno S.L.", "4300001", IbanUno), ("Cliente Dos S.L.", "4300002", IbanDos) })
            {
                await s.EjecutarAsync("INSERT INTO Terceros (Nombre, Activo, Version) VALUES (?, ?, ?)", nombre, true, 0);
                var t = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO Clientes (IdCliente, IdTercero, Activo, IBAN) VALUES (?, ?, ?, ?)", t, t, true, iban);
                await s.EjecutarAsync("INSERT INTO CuentasClientesSociedad (IdCliente, IdSociedad, IdIdentidadContable, Clase) VALUES (?, ?, ?, ?)", t, "T01", identidades[cuenta], "CLIENTE");
                clientes[cuenta] = t;
            }
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Facturas 2026", 1, 99999, "S", false, true);
            var serie = Convert.ToInt32(await s.EscalarAsync("SELECT MAX(IdSerie) FROM SeriesFacturacion WHERE IdSociedadEjercicio = 9001"), CultureInfo.InvariantCulture);
            foreach (var (numero, importe, forma, cliente) in new[] { ("0001", 121.50m, 110, "4300001"), ("0002", 300m, 110, "4300001"), ("0003", 78.50m, 110, "4300002"), ("0004", 700m, 129, "4300002") })
            {
                await s.EjecutarAsync(
                    "INSERT INTO Facturas (IdSociedadEjercicio, IdSerie, NumeroFactura, IdCliente, Nombre, Descripcion, EstadoFactura, TipoFactura, FechaCreacion, FechaFactura, BaseImponible, ImporteTotal, FormaDePago, DiaDePago) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    9001, serie, numero, clientes[cliente], "Cliente ficticio", $"Alquiler ficticio {numero}", (byte)1, "F1", new DateTime(2026, 12, 1), new DateTime(2026, 12, 1),
                    importe, importe, (byte)forma, (byte)5);
                _facturas[numero] = await s.UltimoIdAsync();
            }
            await s.EjecutarAsync("INSERT INTO PalabrasClaveBancarias (IdSociedad, Entidad, Sentido, PalabraClave, IdIdentidadContable, Especial, Activa) VALUES (?, ?, ?, ?, ?, ?, ?)",
                "T01", "0049", "D", "REMESA RECIBOS", identidades["5550025"], ReglasPalabrasClave.EspecialRemesa, true);
            return 0;
        });
    }

    [Fact]
    public async Task Cargar_mandatos_propone_la_subcuenta_como_referencia_y_la_primera_factura_como_firma()
    {
        await PrepararAsync();
        var repo = new RepositorioMandatosSepa(Bd);
        var propuestos = await repo.ProponerInicialesAsync("T01");
        Assert.Equal(["4300001", "4300002"], propuestos.Select(p => p.Referencia).Order());
        Assert.All(propuestos, p => Assert.Equal((new DateTime(2026, 12, 1), ValoresMandatoSepa.Factura), (p.FechaFirma!.Value, p.OrigenFechaFirma)));
        var r = await repo.CrearInicialesAsync("T01", propuestos, _actor);
        Assert.True(r.EsCorrecto);
        Assert.Empty(await repo.ProponerInicialesAsync("T01"));

        // Otro mandato con la misma referencia no se guarda; uno nuevo del mismo cliente da de baja al anterior.
        var uno = (await repo.ActivosAsync("T01")).Values.Single(m => m.Referencia == "4300001");
        Assert.Equal("Mandato.ReferenciaRepetida", (await repo.GuardarAsync(uno with { Id = 0, IdCliente = 999 }, _actor)).Errores.Single().Codigo);
        var nuevo = await repo.GuardarAsync(uno with { Id = 0, Referencia = "4300001-B", FechaFirma = new DateTime(2026, 12, 1), OrigenFechaFirma = ValoresMandatoSepa.Firmado }, _actor);
        Assert.True(nuevo.EsCorrecto);
        Assert.Equal("4300001-B", (await repo.ActivoAsync("T01", uno.IdCliente))!.Referencia);
        Assert.Equal(ValoresMandatoSepa.Baja, await ValorAsync<string>("SELECT Estado FROM MandatosSEPA WHERE IdMandatoSEPA = ?", uno.Id));
    }

    [Fact]
    public async Task La_remesa_generada_lleva_sus_recibos_y_la_explosion_n43_casa_con_ellos()
    {
        await PrepararAsync();
        var repo = new RepositorioMandatosSepa(Bd);
        Assert.True((await repo.CrearInicialesAsync("T01", await repo.ProponerInicialesAsync("T01"), _actor)).EsCorrecto);
        // El IBAN del Cliente Dos cambia después de su mandato: su recibo va con la marca de modificación.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Clientes SET IBAN = ? WHERE IBAN = ?", "ES3300491500051234567893", IbanDos));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET SufijoAcreedorSepa = ? WHERE IdSociedad = ?", "001", "T01"));

        var datos = await Servicio.PrepararAsync("T01");
        Assert.Equal(_cuentaCobro, datos.Cuentas.Single().Id);
        Assert.Null(datos.FaltaAcreedor);
        Assert.Equal(MandatoSepa.IdentificadorAcreedor("B12345674", "001"), datos.IdentificadorAcreedor);

        var cargo = new DateTime(2026, 12, 4);
        var candidatas = await Servicio.CandidatasAsync("T01", cargo, new DateTime(2026, 12, 31));
        Assert.Equal(["S0001", "S0002", "S0003"], candidatas.Select(c => c.Factura.Numero).Order());
        Assert.All(candidatas, c => Assert.True(c.Marcada && c.Girable, c.Bloqueo));

        var ruta = Path.Combine(_carpeta, "remesa.xml");
        var r = await Servicio.GenerarAsync("T01", new PeticionRemesaSepa(null, _cuentaCobro, cargo, candidatas.Select(c => c.Factura.IdFactura).ToList()), ruta, _actor);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores.Select(e => e.TextoOperador())));
        Assert.Equal(("REM-2026-001", 3, 500m), (r.Valor.Numero, r.Valor.Recibos, r.Valor.Importe));

        // El fichero: tres recibos que suman el total, cada uno con su mandato, su IBAN y su factura.
        XNamespace ns = FicheroPain008.EspacioNombres;
        Assert.Empty(RemesasSepaReglasTests.ErroresEsquema(File.ReadAllBytes(ruta)));
        var doc = XDocument.Load(ruta);
        var recibos = doc.Descendants(ns + "DrctDbtTxInf").ToList();
        Assert.Equal("500.00", doc.Descendants(ns + "GrpHdr").Single().Element(ns + "CtrlSum")!.Value);
        Assert.Equal(500m, recibos.Sum(x => decimal.Parse(x.Element(ns + "InstdAmt")!.Value, CultureInfo.InvariantCulture)));
        Assert.Equal(["Factura S0001", "Factura S0002", "Factura S0003"], recibos.Select(x => x.Descendants(ns + "Ustrd").Single().Value).Order());
        Assert.All(recibos, x => Assert.Matches("^430000[12]$", x.Descendants(ns + "MndtId").Single().Value));
        var dos = recibos.Single(x => x.Descendants(ns + "Ustrd").Single().Value == "Factura S0003");
        Assert.Equal("ES3300491500051234567893", dos.Element(ns + "DbtrAcct")!.Descendants(ns + "IBAN").Single().Value);
        Assert.Equal(IbanDos, dos.Descendants(ns + "OrgnlDbtrAcct").Descendants(ns + "IBAN").Single().Value);

        // Las facturas de una remesa generada no se ofrecen en otra; el mandato ya tiene el IBAN nuevo y su último cargo.
        Assert.Empty(await Servicio.CandidatasAsync("T01", cargo, new DateTime(2026, 12, 31)));
        Assert.Equal(0, await ValorAsync<int>("SELECT COUNT(*) FROM MandatosSEPA WHERE Iban = ?", IbanDos));
        Assert.True((await Servicio.MarcarEnviadaAsync("T01", r.Valor.Id, _actor)).EsCorrecto);

        // Llega el abono del banco por el total: la propuesta casa con la remesa y marca exactamente sus facturas.
        var movs = new[] { new Mov(new DateTime(2026, 12, 4), 500m, false, "REMESA RECIBOS SEPA") };
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", movs[0].Fecha, movs[0].Fecha, 1000m, "EMPRESA FICTICIA", movs).Bytes();
        Assert.Equal(VeredictoImportacion.Importable, (await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, "uno.n43", null, _actor)).Veredicto);
        var linea = await ValorAsync<int>("SELECT MAX(IdLineaExtractoBancario) FROM LineasExtractoBancario");
        var n43 = new ServicioRemesasN43(Bd);
        var p = await n43.ProponerRemesaAsync("T01", linea);
        Assert.NotNull(p);
        Assert.Contains("REM-2026-001", p.RemesaSepa, StringComparison.Ordinal);
        Assert.Equal(["S0001", "S0002", "S0003"], p.Candidatas.Where(c => c.Marcada).Select(c => c.Factura.Numero).Order());

        var e = await n43.ExplotarRemesaAsync("T01", linea, p.Candidatas.Where(c => c.Marcada).Select(c => new ReciboRemesa(c.Factura.Id, c.Factura.Importe)).ToList(), _actor);
        Assert.True(e.Hecho, e.Error?.TextoOperador());
        Assert.Equal((EstadosRemesaSepa.Cargada, linea), await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT Estado, LineaN43 FROM RemesasSEPA WHERE IdRemesaSEPA = ?",
            f => (f.Texto("Estado"), f.Entero("LineaN43")), r.Valor.Id)));
        Assert.Equal(3, await ValorAsync<int>("SELECT COUNT(*) FROM RecibosSEPA WHERE Estado = 'COBRADO' AND LineaN43 > 0"));

        // Deshacer la explosión devuelve la remesa a enviada y sus recibos a pendientes.
        Assert.True((await n43.DeshacerAsync("T01", linea, _actor)).Hecho);
        Assert.Equal(EstadosRemesaSepa.Enviada, await ValorAsync<string>("SELECT Estado FROM RemesasSEPA WHERE IdRemesaSEPA = ?", r.Valor.Id));
        Assert.Equal(3, await ValorAsync<int>("SELECT COUNT(*) FROM RecibosSEPA WHERE Estado = 'PENDIENTE' AND LineaN43 IS NULL"));
    }

    [Fact]
    public async Task Marcar_como_cobrada_la_quita_de_la_remesa_y_de_la_conciliacion_n43_y_se_deshace()
    {
        await PrepararAsync();
        var cargo = new DateTime(2026, 12, 4);
        var todas = await Servicio.CandidatasAsync("T01", cargo, null);
        var vieja = todas.First().Factura;

        var r = await Servicio.MarcarCobradasAsync("T01", [vieja.IdFactura], _actor);
        Assert.True(r.EsCorrecto);
        Assert.Equal(1, r.Valor);
        Assert.DoesNotContain(await Servicio.CandidatasAsync("T01", cargo, null), c => c.Factura.IdFactura == vieja.IdFactura);
        Assert.DoesNotContain(vieja.IdFactura, await Bd.EjecutarAsync(s => CobrosFacturasN43.PendientesAsync(s, [vieja.IdFactura])));
        // Volver a marcarla no la duplica.
        Assert.Equal(0, (await Servicio.MarcarCobradasAsync("T01", [vieja.IdFactura], _actor)).Valor);

        // Con «Ver las marcadas como cobradas» sale, sin poder girarse; al quitar la marca vuelve a estar pendiente.
        var vista = (await Servicio.CandidatasAsync("T01", cargo, null, verCobradas: true)).Single(c => c.Factura.IdFactura == vieja.IdFactura);
        Assert.False(vista.Girable);
        Assert.StartsWith("Marcada como cobrada el ", vista.Bloqueo, StringComparison.Ordinal);
        Assert.Equal(1, await Servicio.QuitarMarcaCobradaAsync([vieja.IdFactura]));
        Assert.Contains(await Servicio.CandidatasAsync("T01", cargo, null), c => c.Factura.IdFactura == vieja.IdFactura);

        // Una factura de una remesa generada sin cargar no se marca.
        var repo = new RepositorioMandatosSepa(Bd);
        Assert.True((await repo.CrearInicialesAsync("T01", await repo.ProponerInicialesAsync("T01"), _actor)).EsCorrecto);
        var g = await Servicio.GenerarAsync("T01", new PeticionRemesaSepa(null, _cuentaCobro, cargo, [vieja.IdFactura]), Path.Combine(_carpeta, "m.xml"), _actor);
        Assert.True(g.EsCorrecto, string.Join(" | ", g.Errores.Select(e => e.TextoOperador())));
        Assert.Equal("Remesa.FacturaEnOtra", (await Servicio.MarcarCobradasAsync("T01", [vieja.IdFactura], _actor)).Errores.Single().Codigo);
    }

    [Fact]
    public async Task Sin_mandato_no_se_genera_y_volver_a_borrador_libera_las_facturas()
    {
        await PrepararAsync();
        var cargo = new DateTime(2026, 12, 4);
        var candidatas = await Servicio.CandidatasAsync("T01", cargo, null);
        Assert.All(candidatas, c => Assert.False(c.Girable));
        var ids = candidatas.Select(c => c.Factura.IdFactura).ToList();
        var sin = await Servicio.GenerarAsync("T01", new PeticionRemesaSepa(null, _cuentaCobro, cargo, ids), Path.Combine(_carpeta, "x.xml"), _actor);
        Assert.Equal("Remesa.NoGirable", sin.Errores.Single().Codigo);
        Assert.False(File.Exists(Path.Combine(_carpeta, "x.xml")));

        var repo = new RepositorioMandatosSepa(Bd);
        Assert.True((await repo.CrearInicialesAsync("T01", await repo.ProponerInicialesAsync("T01"), _actor)).EsCorrecto);
        var borrador = await Servicio.GuardarBorradorAsync("T01", new PeticionRemesaSepa(null, _cuentaCobro, cargo, ids.Take(1).ToList()), _actor);
        Assert.True(borrador.EsCorrecto);
        var r = await Servicio.GenerarAsync("T01", new PeticionRemesaSepa(borrador.Valor.Id, _cuentaCobro, cargo, ids), Path.Combine(_carpeta, "y.xml"), _actor);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores.Select(e => e.TextoOperador())));
        Assert.Equal(borrador.Valor.Numero, r.Valor.Numero);
        Assert.Empty(await Servicio.CandidatasAsync("T01", cargo, null));
        Assert.True((await Servicio.VolverABorradorAsync("T01", r.Valor.Id, _actor)).EsCorrecto);
        Assert.Equal(3, (await Servicio.CandidatasAsync("T01", cargo, null)).Count);
    }
}
