using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Contratos;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Organizacion.Sociedades;
using ProConta.Pruebas.Access;
using ProConta.Terceros;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Contratos de alquiler contra una copia de pruebas con datos sintéticos (facturacion/contratos/ficha-contratos y generacion): biblioteca
/// sembrada por la migración, guardar y volver a leer, factura programada sin duplicar y el texto generado que queda copiado en el contrato.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class ContratosAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly RelojFijo _reloj = new(new DateTime(2026, 12, 10, 10, 0, 0));
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ProContaContratos-" + Guid.NewGuid().ToString("N"));
    private int _idInquilino;
    private int _idAvalista;

    public void Dispose()
    {
        _copia.Dispose();
        try { if (Directory.Exists(_carpeta)) Directory.Delete(_carpeta, true); } catch (IOException) { }
    }

    private IBaseDatos Bd => _copia.Bd();
    private CatalogoCuentasAccess Cuentas => new(Bd);
    private ServicioRoles Roles => new(Bd, Cuentas);

    private ServicioContratos Servicio()
    {
        var sociedades = new ServicioSociedadesAccess(Bd);
        var contabilizador = new ContabilizadorVentas(Bd, new MotorAsientosAccess(Bd, reloj: _reloj), Cuentas, Roles, sociedades, _reloj);
        var facturas = new ServicioFacturas(Bd, sociedades, new RepositorioTercerosAccess(Bd, _reloj), Roles, Cuentas, contabilizador, reloj: _reloj);
        return new ServicioContratos(Bd, new ServicioProgramadas(Bd, sociedades, facturas, reloj: _reloj), reloj: _reloj);
    }

    private async Task<int> Contar(string sql, params object?[] p) => Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(sql, p)));

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        Directory.CreateDirectory(_carpeta);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET DireccionFiscal = ?, CodigoPostalFiscal = ?, PoblacionFiscal = ?, RutaDocumentos = ? WHERE IdSociedad = ?",
            "Calle Sintética 1", "08001", "Barcelona", _carpeta, "T01"));
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
            9001, "Facturas 2026", 1, 99999, "F2026", false, true));
        if (!(await Cuentas.ResolverAsync(_ctx, "4300001")).EsCorrecto)
            Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta("4300001", "Cliente sintético"))).EsCorrecto);

        var repo = new RepositorioTercerosAccess(Bd, _reloj);
        var t = await repo.GuardarAsync(new Tercero { TipoPersona = TipoPersona.Fisica, NombrePersona = "Pedro", PrimerApellido = "Inquilino", Nif = "11111111H", Direccion = "Calle Uno 1", CodigoPostal = "08001", Poblacion = "Barcelona", Pais = "724" }, _actor);
        Assert.True(t.EsCorrecto, t.Error?.ToString());
        _idInquilino = t.Valor.IdTercero;
        var idCliente = (await Roles.AsegurarClienteAsync(_idInquilino)).Valor;
        var cuenta = (await Cuentas.ResolverAsync(_ctx, "4300001")).Valor;
        Assert.True((await Roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, idCliente, "T01", cuenta.IdIdentidadContable)).EsCorrecto);

        var a = await repo.GuardarAsync(new Tercero { TipoPersona = TipoPersona.Fisica, NombrePersona = "Ana", PrimerApellido = "Avalista", Nif = "33333333P", Direccion = "Calle Tres 3", CodigoPostal = "08001", Poblacion = "Barcelona", Pais = "724" }, _actor);
        Assert.True(a.EsCorrecto, a.Error?.ToString());
        _idAvalista = a.Valor.IdTercero;
    }

    private async Task<ContratoAlquiler> NuevoAsync(ServicioContratos servicio, string tipo = "vivienda")
    {
        var biblioteca = await servicio.BibliotecaAsync();
        var c = await servicio.NuevoAsync("T01", biblioteca.Tipo(tipo)!);
        c.Renta = 780m;
        c.FechaInicio = new DateTime(2027, 1, 1);
        c.Personas = [new PersonaContrato(PapelesContrato.Arrendatario, _idInquilino), new PersonaContrato(PapelesContrato.Avalista, _idAvalista)];
        return c;
    }

    [Fact]
    public async Task La_migracion_siembra_la_biblioteca_de_vivienda_y_local()
    {
        var b = await Servicio().BibliotecaAsync();
        Assert.NotNull(b.Tipo("vivienda"));
        Assert.NotNull(b.Tipo("local"));
        Assert.True(b.Bloques.Count >= 10);
        Assert.Contains(b.Clausulas, c => c.EsPorAvalista);
        Assert.Contains(b.Clausulas, c => c.EsOpcional);
        Assert.Contains(b.Clausulas, c => c.Condicion == "FormaPago=Recibo");
        Assert.False(b.Tipo("vivienda")!.ConIva);
        Assert.True(b.Tipo("local")!.ConIva);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM TiposDocumento WHERE Codigo = 'CONTRATO'"));
    }

    [Fact]
    public async Task Guardar_y_leer_conserva_personas_marcas_y_propias()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var c = await NuevoAsync(servicio);
        c.CrearProgramada = false;
        var b = await servicio.BibliotecaAsync();
        var opcional = b.Clausulas.First(x => x.EsOpcional && x.ParaTipo("vivienda"));
        c.Marcadas[opcional.Id] = !opcional.MarcadaPorDefecto;
        c.Propias = [new ClausulaPropia(b.Bloques[0].Id, "Trastero", "El trastero se incluye en el arrendamiento.")];
        c.ConceptosArrendatario = ["IBI", "Suministros"];

        var r = await servicio.GuardarAsync(c, _actor, _ctx);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
        var leido = await servicio.CargarAsync(r.Valor.Contrato.Id);
        Assert.NotNull(leido);
        Assert.Equal(780m, leido!.Renta);
        Assert.Equal(new DateTime(2034, 1, 1), leido.FechaVencimiento);
        Assert.Equal(2, leido.Personas.Count);
        Assert.Equal(!opcional.MarcadaPorDefecto, leido.Marcadas[opcional.Id]);
        Assert.Equal("El trastero se incluye en el arrendamiento.", Assert.Single(leido.Propias).Texto);
        Assert.Equal(["IBI", "Suministros"], leido.ConceptosArrendatario);
        Assert.Null(leido.IdFacturaProgramada);
        Assert.Single(await servicio.ListarAsync("T01"));

        // Un segundo guardado con la versión vieja choca con el primero.
        leido.Renta = 800m;
        Assert.True((await servicio.GuardarAsync(leido, _actor, _ctx)).EsCorrecto);
        var viejo = r.Valor.Contrato;
        viejo.Renta = 900m;
        Assert.False((await servicio.GuardarAsync(viejo, _actor, _ctx)).EsCorrecto);
    }

    [Fact]
    public async Task La_factura_programada_se_crea_una_sola_vez()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var c = await NuevoAsync(servicio);
        var r = await servicio.GuardarAsync(c, _actor, _ctx);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
        var id = r.Valor.Contrato.Id;
        var idProgramada = r.Valor.Contrato.IdFacturaProgramada;
        Assert.NotNull(idProgramada);
        Assert.NotNull(r.Valor.AvisoProgramada);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasProgramadas"));

        // Guardar otra vez, con la casilla marcada, no crea otra.
        var leido = (await servicio.CargarAsync(id))!;
        leido.Renta = 790m;
        Assert.True((await servicio.GuardarAsync(leido, _actor, _ctx)).EsCorrecto);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasProgramadas"));

        // Ni aunque se llame directamente a crearla con el contrato ya enlazado.
        await servicio.CrearProgramadaAsync((await servicio.CargarAsync(id))!, _actor, _ctx);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasProgramadas"));
        Assert.Equal(idProgramada, (await servicio.CargarAsync(id))!.IdFacturaProgramada);

        var p = Assert.Single(await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT l.PrecioUnitario, f.FechaInicio FROM LineasFacturasProgramadas AS l INNER JOIN FacturasProgramadas AS f ON f.IdFacturaProgramada = l.IdFacturaProgramada",
            f => (f.Decimal("PrecioUnitario"), f.Fecha("FechaInicio")))));
        Assert.Equal(780m, p.Item1);
        Assert.Equal(new DateTime(2027, 1, 1), p.Item2);
    }

    [Fact]
    public async Task Generar_en_word_guarda_el_documento_y_copia_el_texto()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var c = await NuevoAsync(servicio);
        c.CrearProgramada = false;
        var r = await servicio.GuardarAsync(c, _actor, _ctx);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
        var id = r.Valor.Contrato.Id;

        var g = await servicio.GenerarAsync(id, FormatoContrato.Word, _actor, _ctx);
        Assert.True(g.EsCorrecto, string.Join(" | ", g.Errores.Select(e => e.Mensaje)));
        var ruta = Assert.Single(g.Valor.Rutas);
        Assert.True(File.Exists(ruta));
        Assert.EndsWith(".docx", ruta);
        Assert.True(g.Valor.Borrador);                                   // sin activo ni datos de la sociedad: faltan datos

        var generado = (await servicio.CargarAsync(id))!;
        Assert.NotNull(generado.DocumentoGenerado);
        Assert.True(generado.GeneradoComoBorrador);
        Assert.Equal(EstadosContrato.Borrador, generado.Estado);
        var copia = DocumentoContrato.DesdeJson(generado.DocumentoGenerado)!;
        Assert.Contains("SETECIENTOS OCHENTA EUROS", copia.TextoPlano);
        Assert.Single(await servicio.FicherosGeneradosAsync(generado, _actor.Nombre));
        Assert.True(await Contar("SELECT COUNT(*) FROM DocumentosVinculos WHERE TipoEntidad = ? AND IdEntidad = ?", "CONTRATO", id) > 0);

        // Cambiar el contrato después no cambia la copia generada.
        generado.Renta = 950m;
        Assert.True((await servicio.GuardarAsync(generado, _actor, _ctx)).EsCorrecto);
        var despues = (await servicio.CargarAsync(id))!;
        Assert.Equal(copia.TextoPlano, DocumentoContrato.DesdeJson(despues.DocumentoGenerado)!.TextoPlano);
    }
}
