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
public sealed partial class RemesasSepaAccessTests : IDisposable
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
    /// <summary>El servicio unos días después del cargo, cuando llegan las devoluciones.</summary>
    private ServicioRemesasSepa Despues => new(Bd, new Reloj(new DateTime(2026, 12, 10, 10, 0, 0)));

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
    public async Task Con_titular_de_la_cuenta_el_recibo_y_el_fichero_van_a_su_nombre()
    {
        // terceros/roles 2026-12-26: el titular de la cuenta puede no ser el cliente; el recibo guarda su nombre y el fichero lo lleva como deudor.
        await PrepararAsync();
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO Terceros (TipoPersona, Nombre, NombrePersona, Activo, Version) VALUES (?, ?, ?, ?, ?)", "FISICA", "Titular Inventada", "Titular", true, 0);
            var titular = await s.UltimoIdAsync();
            await s.EjecutarAsync("UPDATE Clientes SET IdTerceroTitularIban = ? WHERE IBAN = ?", titular, IbanDos);
            return 0;
        });
        var repo = new RepositorioMandatosSepa(Bd);
        Assert.True((await repo.CrearInicialesAsync("T01", await repo.ProponerInicialesAsync("T01"), _actor)).EsCorrecto);
        var cargo = new DateTime(2026, 12, 4);
        var ruta = Path.Combine(_carpeta, "titular.xml");
        var r = await Servicio.GenerarAsync("T01", new PeticionRemesaSepa(null, _cuentaCobro, cargo, [_facturas["0001"], _facturas["0003"]]), ruta, _actor);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores.Select(e => e.TextoOperador())));
        Assert.Equal("Titular Inventada", await ValorAsync<string>("SELECT NombreDeudor FROM RecibosSEPA WHERE IdFactura = ?", _facturas["0003"]));

        XNamespace ns = FicheroPain008.EspacioNombres;
        var recibos = XDocument.Load(ruta).Descendants(ns + "DrctDbtTxInf").ToList();
        string Deudor(string factura) => recibos.Single(x => x.Descendants(ns + "Ustrd").Single().Value == factura).Element(ns + "Dbtr")!.Element(ns + "Nm")!.Value;
        Assert.Equal("Titular Inventada", Deudor("Factura S0003"));
        Assert.NotEqual("Titular Inventada", Deudor("Factura S0001"));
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

    /// <summary>Mandatos de los dos clientes, remesa de las tres facturas domiciliadas (500 €, cargo el 4/12) generada y enviada.</summary>
    private async Task<RemesaGuardada> RemesaEnviadaAsync()
    {
        await PrepararAsync();
        var repo = new RepositorioMandatosSepa(Bd);
        Assert.True((await repo.CrearInicialesAsync("T01", await repo.ProponerInicialesAsync("T01"), _actor)).EsCorrecto);
        var cargo = new DateTime(2026, 12, 4);
        var ids = (await Servicio.CandidatasAsync("T01", cargo, null)).Select(c => c.Factura.IdFactura).ToList();
        var r = await Servicio.GenerarAsync("T01", new PeticionRemesaSepa(null, _cuentaCobro, cargo, ids), Path.Combine(_carpeta, "remesa.xml"), _actor);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores.Select(e => e.TextoOperador())));
        Assert.True((await Servicio.MarcarEnviadaAsync("T01", r.Valor.Id, _actor)).EsCorrecto);
        return r.Valor;
    }

    private Task<string> IdentificadorAsync(string factura) =>
        ValorAsync<string>("SELECT IdentificadorRecibo FROM RecibosSEPA WHERE IdFactura = ?", _facturas[factura]);

    private async Task<int> ImportarN43Async(params Mov[] movs)
    {
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", movs[0].Fecha, movs[^1].Fecha, 1000m, "EMPRESA FICTICIA", movs).Bytes();
        Assert.Equal(VeredictoImportacion.Importable, (await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, $"n43-{movs[0].Fecha:yyyyMMdd}.n43", null, _actor)).Veredicto);
        return await ValorAsync<int>("SELECT MAX(IdLineaExtractoBancario) FROM LineasExtractoBancario");
    }

    [Fact]
    public async Task Devolucion_del_fichero_con_la_remesa_enviada_se_reintenta_y_casa_despues_con_el_n43()
    {
        var remesa = await RemesaEnviadaAsync();
        var id2 = await IdentificadorAsync("0002");

        // Fichero del banco antes del N43: una devolución nuestra (S0002, AM04) y una que no es de ProContaVF.
        var a = await Servicio.AnalizarDevolucionesAsync("T01", RemesasSepaDevolucionesTests.Pain002("10", (id2, 300m, "AM04"), ("OTRO-BANCO-77", 45m, "AC04")));
        Assert.True(a.Fichero.Leido, a.Fichero.Error);
        Assert.Equal("S0002", a.AMarcar.Single().Factura);
        Assert.Contains("No casa", a.Devoluciones.Single(d => d.IdRecibo is null).Resultado, StringComparison.Ordinal);
        var m = await Despues.MarcarDevueltosAsync("T01", a.AMarcar.Select(d => new DevolucionRecibo(d.IdRecibo!.Value, d.Leida.Fecha!.Value, d.Leida.Motivo!)).ToList(), OrigenesDevolucionSepa.Fichero);
        Assert.True(m.EsCorrecto);
        Assert.Equal("Devolucion.YaDevuelto", (await Servicio.MarcarDevueltosAsync("T01", [new DevolucionRecibo(a.AMarcar[0].IdRecibo!.Value, new DateTime(2026, 12, 1), "AM04")],
            OrigenesDevolucionSepa.Manual)).Errores.Single().Codigo);

        // Sin esperar al N43, la factura vuelve a salir en «Nueva remesa» como intento 2, marcada (AM04 se suele cobrar al reintentar).
        var cargo = new DateTime(2026, 12, 14);
        var c = (await Servicio.CandidatasAsync("T01", cargo, null)).Single();
        Assert.Equal(("S0002", 2, true), (c.Factura.Numero, c.Factura.Intento, c.Marcada));
        var dev = (await Servicio.DevueltosAsync("T01")).Single();
        Assert.True(dev.FaltaN43);
        Assert.Equal(OrigenesDevolucionSepa.Fichero, dev.Origen);
        // «Cobrar por otra vía» la saca de las remesas; quitar la decisión la devuelve.
        Assert.True((await Servicio.DecidirAsync("T01", [dev.IdRecibo], DecisionesDevolucionSepa.OtraVia)).EsCorrecto);
        Assert.Empty(await Servicio.CandidatasAsync("T01", cargo, null));
        Assert.True((await Servicio.DecidirAsync("T01", [dev.IdRecibo], null)).EsCorrecto);
        Assert.Single(await Servicio.CandidatasAsync("T01", cargo, null));

        // Llega el N43: el banco abonó la remesa por el total (500) y después cargó la devolución (300).
        var n43 = new ServicioRemesasN43(Bd);
        var abono = await ImportarN43Async(new Mov(new DateTime(2026, 12, 4), 500m, false, "REMESA RECIBOS SEPA"));
        var p = await n43.ProponerRemesaAsync("T01", abono);
        Assert.Equal(["S0001", "S0002", "S0003"], p!.Candidatas.Where(x => x.Marcada).Select(x => x.Factura.Numero).Order());
        Assert.True((await n43.ExplotarRemesaAsync("T01", abono, p.Candidatas.Where(x => x.Marcada).Select(x => new ReciboRemesa(x.Factura.Id, x.Factura.Importe)).ToList(), _actor)).Hecho);
        Assert.Equal(EstadosRemesaSepa.Cargada, await ValorAsync<string>("SELECT Estado FROM RemesasSEPA WHERE IdRemesaSEPA = ?", remesa.Id));
        Assert.Equal(EstadosRemesaSepa.ReciboDevuelto, await ValorAsync<string>("SELECT Estado FROM RecibosSEPA WHERE IdFactura = ? AND LineaN43 > 0", _facturas["0002"]));

        // La línea de la devolución propone exactamente el recibo marcado, y al conciliarla queda con su línea.
        var cargoDev = await ImportarN43Async(new Mov(new DateTime(2026, 12, 9), 300m, true, "DEVOLUCION RECIBO"));
        var pd = await n43.ProponerDevolucionAsync("T01", cargoDev);
        Assert.Null(pd!.Bloqueo);
        var marcado = pd.Candidatas.Single(x => x.Marcada);
        Assert.Equal("S0002", marcado.Recibo.Factura.Numero);
        Assert.True((await n43.ConciliarDevolucionAsync("T01", cargoDev, [marcado.Recibo.IdLineaRecibo], _actor)).Hecho);
        Assert.Equal(cargoDev, await ValorAsync<int>("SELECT LineaN43Devolucion FROM RecibosSEPA WHERE IdFactura = ?", _facturas["0002"]));
        Assert.Equal("Devolucion.ConciliadaN43", (await Servicio.DeshacerDevolucionesAsync("T01", [dev.IdRecibo])).Errores.Single().Codigo);

        // Deshacer la conciliación quita la línea, pero el recibo sigue devuelto (lo dijo el fichero).
        Assert.True((await n43.DeshacerAsync("T01", cargoDev, _actor)).Hecho);
        Assert.Equal(0, await ValorAsync<int>("SELECT COUNT(*) FROM RecibosSEPA WHERE LineaN43Devolucion IS NOT NULL"));
        Assert.Equal(EstadosRemesaSepa.ReciboDevuelto, await ValorAsync<string>("SELECT Estado FROM RecibosSEPA WHERE IdFactura = ?", _facturas["0002"]));
    }

    [Fact]
    public async Task Si_el_banco_abona_la_remesa_sin_los_devueltos_casa_igual_y_la_cuenta_cancelada_pide_iban_nuevo()
    {
        var remesa = await RemesaEnviadaAsync();
        var r3 = await ValorAsync<int>("SELECT IdReciboSEPA FROM RecibosSEPA WHERE IdFactura = ?", _facturas["0003"]);
        Assert.True((await Servicio.MarcarDevueltosAsync("T01", [new DevolucionRecibo(r3, new DateTime(2026, 12, 1), "AC04")], OrigenesDevolucionSepa.Manual)).EsCorrecto);

        // Cuenta cancelada con el mismo IBAN: sale, pero no se puede girar hasta tener la cuenta nueva.
        var cargo = new DateTime(2026, 12, 14);
        var c = (await Servicio.CandidatasAsync("T01", cargo, null)).Single();
        Assert.False(c.Girable);
        Assert.Contains("cuenta nueva", c.Bloqueo, StringComparison.Ordinal);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Clientes SET IBAN = ? WHERE IBAN = ?", "ES3300491500051234567893", IbanDos));
        Assert.True((await Servicio.CandidatasAsync("T01", cargo, null)).Single().Girable);

        // El banco abona 421,50 (500 menos el devuelto): casa con la remesa sin ese recibo.
        var n43 = new ServicioRemesasN43(Bd);
        var abono = await ImportarN43Async(new Mov(new DateTime(2026, 12, 4), 421.50m, false, "REMESA RECIBOS SEPA"));
        var p = await n43.ProponerRemesaAsync("T01", abono);
        Assert.Contains("sin los marcados como devueltos", p!.RemesaSepa, StringComparison.Ordinal);
        Assert.Equal(["S0001", "S0002"], p.Candidatas.Where(x => x.Marcada).Select(x => x.Factura.Numero).Order());
        Assert.True((await n43.ExplotarRemesaAsync("T01", abono, p.Candidatas.Where(x => x.Marcada).Select(x => new ReciboRemesa(x.Factura.Id, x.Factura.Importe)).ToList(), _actor)).Hecho);
        Assert.Equal(EstadosRemesaSepa.Cargada, await ValorAsync<string>("SELECT Estado FROM RemesasSEPA WHERE IdRemesaSEPA = ?", remesa.Id));
        var dev = (await Servicio.DevueltosAsync("T01")).Single();
        Assert.False(dev.FaltaN43);
        Assert.Equal("Devolucion.NoCobrado", (await Servicio.DeshacerDevolucionesAsync("T01", [r3])).Errores.Single().Codigo);

        // Se vuelve a girar en otra remesa: ya no se puede decidir ni deshacer la devolución anterior.
        var g = await Servicio.GenerarAsync("T01", new PeticionRemesaSepa(null, _cuentaCobro, cargo, [_facturas["0003"]]), Path.Combine(_carpeta, "otra.xml"), _actor);
        Assert.True(g.EsCorrecto, string.Join(" | ", g.Errores.Select(e => e.TextoOperador())));
        Assert.Equal(2, await ValorAsync<int>("SELECT Intento FROM RecibosSEPA WHERE IdRemesaSEPA = ?", g.Valor.Id));
        Assert.Equal(g.Valor.Numero, (await Servicio.DevueltosAsync("T01")).Single().ReintentadoEn);
        Assert.Equal("Devolucion.Reintentada", (await Servicio.DecidirAsync("T01", [r3], DecisionesDevolucionSepa.OtraVia)).Errores.Single().Codigo);
    }

    [Fact]
    public async Task Marcar_a_mano_y_deshacer_con_la_remesa_enviada()
    {
        await RemesaEnviadaAsync();
        var r1 = await ValorAsync<int>("SELECT IdReciboSEPA FROM RecibosSEPA WHERE IdFactura = ?", _facturas["0001"]);
        Assert.Equal(3, (await Servicio.RecibosParaDevolverAsync("T01")).Count);
        Assert.Equal("Devolucion.Fecha", (await Servicio.MarcarDevueltosAsync("T01", [new DevolucionRecibo(r1, new DateTime(2026, 12, 2), "AM04")], OrigenesDevolucionSepa.Manual)).Errores.Single().Codigo);
        Assert.True((await Servicio.MarcarDevueltosAsync("T01", [new DevolucionRecibo(r1, new DateTime(2026, 12, 1), "MD06")], OrigenesDevolucionSepa.Manual)).EsCorrecto);
        Assert.Equal(2, (await Servicio.RecibosParaDevolverAsync("T01")).Count);
        // MD06 (reembolso pedido por el cliente) sale sin marcar para la próxima remesa.
        Assert.False((await Servicio.CandidatasAsync("T01", new DateTime(2026, 12, 14), null)).Single().Marcada);
        Assert.True((await Servicio.DeshacerDevolucionesAsync("T01", [r1])).EsCorrecto);
        Assert.Equal(EstadosRemesaSepa.ReciboPendiente, await ValorAsync<string>("SELECT Estado FROM RecibosSEPA WHERE IdReciboSEPA = ?", r1));
        Assert.Empty(await Servicio.DevueltosAsync("T01"));
    }

    [Fact]
    public async Task El_aviso_del_devuelto_va_por_el_canal_del_cliente_con_el_iban_de_la_remesa_y_queda_anotado()
    {
        await RemesaEnviadaAsync();
        var r1 = await ValorAsync<int>("SELECT IdReciboSEPA FROM RecibosSEPA WHERE IdFactura = ?", _facturas["0001"]);
        var r3 = await ValorAsync<int>("SELECT IdReciboSEPA FROM RecibosSEPA WHERE IdFactura = ?", _facturas["0003"]);
        Assert.True((await Servicio.MarcarDevueltosAsync("T01", [new DevolucionRecibo(r1, new DateTime(2026, 12, 1), "AM04")], OrigenesDevolucionSepa.Manual)).EsCorrecto);
        var tercero = await ValorAsync<int>("SELECT IdTercero FROM Clientes WHERE IdCliente = (SELECT IdCliente FROM Facturas WHERE IdFactura = ?)", _facturas["0001"]);
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE Terceros SET AvisosPor = ? WHERE IdTercero = ?", "WhatsApp", tercero);
            await s.EjecutarAsync("INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos) VALUES (?, 'EMAIL', ?, ?, True, True, False)",
                tercero, "Principal", "cliente.uno@ejemplo.test");
            return 0;
        });

        var (avisos, errores) = await Servicio.AvisosDevolucionAsync("T01", [r1, r3]);
        Assert.Equal("Remesas.NoDevuelto", Assert.Single(errores).Codigo);
        var a = Assert.Single(avisos);
        Assert.True(a.Canal.PorWhatsApp);
        Assert.Equal(tercero, a.Canal.IdTercero);
        Assert.Equal(["Cliente Uno S.L.", "S0001", "121,50 €", "ES60 0049 1500 0512 3456 7892", "Sociedad sintética"], a.Valores);

        // Por correo, el mismo texto, a los emails para facturas, con el recibo como origen.
        var correo = await Servicio.PrepararCorreoDevolucionAsync(9001, a);
        Assert.True(correo.EsCorrecto);
        Assert.Equal("Recibo devuelto de la factura S0001", correo.Valor.Asunto);
        Assert.Equal(ServicioRemesasSepa.OrigenAvisoDevolucion, correo.Valor.TipoOrigen);
        Assert.Equal(r1, correo.Valor.IdOrigen);
        Assert.Equal("cliente.uno@ejemplo.test", Assert.Single(correo.Valor.Destinatarios).Direccion);
        Assert.Contains("hacer una transferencia a ES60 0049 1500 0512 3456 7892", correo.Valor.CuerpoTexto);

        // El WhatsApp enviado queda en la columna «Avisado»; uno fallido no cuenta.
        Assert.Null((await Servicio.DevueltosAsync("T01")).Single().Aviso);
        await Bd.EjecutarAsync(async s =>
        {
            foreach (var (estado, fecha) in new[] { ("Fallido", new DateTime(2026, 12, 11)), ("Leido", new DateTime(2026, 12, 10, 9, 30, 0)) })
                await s.EjecutarAsync("INSERT INTO MensajesWhatsApp (IdSociedad, IdTercero, Movil, Sentido, Tipo, Texto, Estado, FechaMensaje, TipoOrigen, IdOrigen) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    "T01", tercero, "34600000001", "Enviado", "Plantilla", "Aviso", estado, fecha, ServicioRemesasSepa.OrigenAvisoDevolucion, r1);
            return 0;
        });
        Assert.Equal("WhatsApp 10/12/2026", (await Servicio.DevueltosAsync("T01")).Single().Aviso);
    }
    [Fact]
    public async Task La_pestana_cobros_del_cliente_muestra_sus_recibos_conciliados_y_sus_movimientos_sin_la_remesa()
    {
        // facturacion/cobros-cliente 2026-12-13: dos listas, recibos conciliados o no con su línea N43, y la remesa fuera de los movimientos.
        await RemesaEnviadaAsync();
        var clienteUno = await ValorAsync<int>("SELECT IdCliente FROM Facturas WHERE IdFactura = ?", _facturas["0001"]);
        var consulta = new CobrosCliente.ConsultaCobrosCliente(Bd);

        var antes = await consulta.LeerAsync("T01", clienteUno);
        Assert.Empty(antes.Movimientos);
        Assert.Equal(["S0001", "S0002"], antes.Recibos.Select(r => r.Factura).Order());
        Assert.All(antes.Recibos, r => Assert.Equal((CobrosCliente.EstadoReciboCliente.Pendiente, false, "REM-2026-001"), (r.Estado, r.Conciliado, r.Remesa)));
        Assert.All(antes.Recibos, r => Assert.True(CobrosCliente.ReglasCobrosCliente.SePuedeMarcarDevuelto(r)));

        // El banco abona la remesa y la explotamos; llega además una transferencia del cliente que se lleva a su 430.
        var n43 = new ServicioRemesasN43(Bd);
        var abono = await ImportarN43Async(new Mov(new DateTime(2026, 12, 4), 500m, false, "REMESA RECIBOS SEPA"));
        var p = await n43.ProponerRemesaAsync("T01", abono);
        Assert.True((await n43.ExplotarRemesaAsync("T01", abono, p!.Candidatas.Where(x => x.Marcada).Select(x => new ReciboRemesa(x.Factura.Id, x.Factura.Importe)).ToList(), _actor)).Hecho);
        var transferencia = await ImportarN43Async(new Mov(new DateTime(2026, 12, 7), 50m, false, "TRANSFERENCIA CLIENTE UNO"));
        var cuenta430 = await ValorAsync<int>("SELECT IdIdentidadContable FROM CuentasClientesSociedad WHERE IdCliente = ?", clienteUno);
        Assert.Empty((await new Norma43.Lineas.ServicioLineasN43(Bd).AsignarCuentaAsync("T01", [transferencia], cuenta430, _actor)).Rechazadas);

        var despues = await consulta.LeerAsync("T01", clienteUno);
        var mov = Assert.Single(despues.Movimientos);
        Assert.Equal((transferencia, CobrosCliente.TipoMovimientoCobro.ACuenta, 50m), (mov.IdLinea, mov.Tipo, mov.Importe));
        Assert.All(despues.Recibos, r => Assert.Equal((CobrosCliente.EstadoReciboCliente.Cobrado, true), (r.Estado, r.Conciliado)));

        // Marcar devuelto el de S0002 lo deja devuelto, sin devolución conciliada, y ya no se puede volver a marcar.
        var s2 = despues.Recibos.Single(r => r.Factura == "S0002");
        Assert.True((await Despues.MarcarDevueltosAsync("T01", [new DevolucionRecibo(s2.IdRecibo!.Value, new DateTime(2026, 12, 9), "AM04")], OrigenesDevolucionSepa.Manual)).EsCorrecto);
        var devuelto = (await consulta.LeerAsync("T01", clienteUno)).Recibos.Single(r => r.Factura == "S0002");
        Assert.Equal((CobrosCliente.EstadoReciboCliente.Devuelto, false, new DateTime(2026, 12, 9)), (devuelto.Estado, devuelto.DevolucionConciliada, devuelto.FechaDevolucion));
        Assert.False(CobrosCliente.ReglasCobrosCliente.SePuedeMarcarDevuelto(devuelto));
    }
}
