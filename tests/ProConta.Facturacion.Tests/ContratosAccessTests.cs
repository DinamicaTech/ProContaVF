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
    private int _idActivo;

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

        // Un piso con su subcuenta de ingreso por alquiler: la línea de la programada toma esa cuenta y la programada nace activa.
        if (!(await Cuentas.ResolverAsync(_ctx, "752")).EsCorrecto)
            Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta("752", "Arrendamientos", EsImputable: false))).EsCorrecto);
        Assert.True((await Cuentas.AltaSubcuentaAsync(_ctx, "7520001", "Alquiler piso sintético")).EsCorrecto);
        var ingreso = (await Cuentas.ResolverAsync(_ctx, "7520001")).Valor.IdIdentidadContable;
        _idActivo = await Bd.EjecutarAsync(async s =>
        {
            var vivienda = Convert.ToInt32(await s.EscalarAsync("SELECT IdTipoActivo FROM TiposActivo WHERE Codigo = 'VIVIENDA'"));
            await s.EjecutarAsync(
                "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, DeterioroAcumulado, " +
                "ValorContable, EstadoCalculo, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", vivienda, "PisoS", "Piso sintético", new DateTime(2020, 1, 1), (byte)1, true, 0m, 0m, 0m, 0m, (byte)0, false, 0);
            var idActivo = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO TiposSubcuentaActivo (Nombre, Descripcion, Rol, EstaActivo) VALUES (?, ?, ?, ?)", "Alquiler [TOKEN]", "Alquiler", ReglasActivoLinea.RolIngresoAlquiler, true);
            var tipoSub = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO PlantillasSubcuentasActivo (IdTipoActivo, IdTipoSubcuentaActivo, Prefijo, Orden, EstaActiva) VALUES (?, ?, ?, ?, ?)", vivienda, tipoSub, "7520", (short)9, true);
            var plantilla = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO SubcuentasActivo (IdActivo, IdPlantillaSubcuentaActivo, IdIdentidadContable, FechaHoraCreacion) VALUES (?, ?, ?, ?)",
                idActivo, plantilla, ingreso, new DateTime(2026, 1, 1));
            return idActivo;
        });
    }

    private async Task<ContratoAlquiler> NuevoAsync(ServicioContratos servicio, string tipo = "vivienda")
    {
        var biblioteca = await servicio.BibliotecaAsync();
        var c = await servicio.NuevoAsync("T01", biblioteca.Tipo(tipo)!);
        c.Renta = 780m;
        c.FechaInicio = new DateTime(2027, 1, 1);
        c.IdActivo = _idActivo;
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
        Assert.Contains(b.Clausulas, c => c.RepiteCada == CamposContrato.Avalista);
        Assert.Contains(b.Clausulas, c => c.RepiteCada == CamposContrato.Firmante);
        // Cada tipo tiene su propia copia, que empieza por Título, Reunidos y Manifiestan.
        foreach (var t in b.Tipos) Assert.Equal([SeccionesEspeciales.Titulo, SeccionesEspeciales.Reunidos, SeccionesEspeciales.Manifiestan], b.Secciones(t.Id).Take(3).Select(x => x.Especial));
        Assert.Empty(b.Secciones(b.Tipo("vivienda")!.Id).Select(x => x.Id).Intersect(b.Secciones(b.Tipo("local")!.Id).Select(x => x.Id)));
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
        var secciones = b.Secciones(b.Tipo("vivienda")!.Id);
        var opcional = b.Clausulas.First(x => x.EsOpcional && secciones.Any(s => s.Id == x.IdBloque));
        c.Marcadas[opcional.Id] = !opcional.MarcadaPorDefecto;
        c.Propias = [new ClausulaPropia(secciones.First(x => !x.EsEspecial).Id, "Trastero", "El trastero se incluye en el arrendamiento.")];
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

        // Empieza el día 1: sin prorrata; su primera factura (enero entero) sale en borrador una sola vez y la programada sigue con febrero.
        var fact = Assert.Single(await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT EstadoFactura, FechaInicioValidez, FechaFinValidez FROM Facturas",
            f => (Estado: f.Entero("EstadoFactura"), Desde: f.FechaNula("FechaInicioValidez"), Hasta: f.FechaNula("FechaFinValidez")))));
        Assert.Equal((int)EstadoFactura.Borrador, fact.Estado);
        Assert.Equal(new DateTime(2027, 1, 1), fact.Desde);
        Assert.Equal(new DateTime(2027, 1, 31), fact.Hasta);
        Assert.Equal(1, await Contar("SELECT FacturasGeneradas FROM FacturasProgramadas"));
    }

    [Fact]
    public async Task Inicio_a_mitad_de_mes_primera_cuota_prorrateada_en_borrador_y_luego_renta_normal()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var c = await NuevoAsync(servicio);
        c.FechaInicio = new DateTime(2027, 1, 13);
        var r = await servicio.GuardarAsync(c, _actor, _ctx);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
        Assert.Contains("478,06", r.Valor.AvisoProgramada);
        Assert.True(r.Valor.AvisoProgramada!.Contains("en borrador su primera factura"), r.Valor.AvisoProgramada);

        // Primera factura en borrador: 780 × 19 / 31 = 478,06, del 13 al 31 de enero.
        var fact = Assert.Single(await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT f.EstadoFactura, f.FechaInicioValidez, f.FechaFinValidez, f.Descripcion, l.PrecioUnitario FROM Facturas AS f INNER JOIN LineasFactura AS l ON l.IdFactura = f.IdFactura",
            f => (Estado: f.Entero("EstadoFactura"), Desde: f.FechaNula("FechaInicioValidez"), Hasta: f.FechaNula("FechaFinValidez"), Texto: f.Texto("Descripcion"), Precio: f.Decimal("PrecioUnitario")))));
        Assert.Equal((int)EstadoFactura.Borrador, fact.Estado);
        Assert.Equal(478.06m, fact.Precio);
        Assert.Equal(new DateTime(2027, 1, 13), fact.Desde);
        Assert.Equal(new DateTime(2027, 1, 31), fact.Hasta);
        Assert.Contains("del 13/01/2027 al 31/01/2027", fact.Texto);

        // La programada queda con la renta normal y su próxima emisión el 1 de febrero, para febrero.
        var prog = (await new ServicioProgramadas(Bd, new ServicioSociedadesAccess(Bd), null!, reloj: _reloj).ObtenerAsync(r.Valor.Contrato.IdFacturaProgramada!.Value))!;
        Assert.Equal(780m, Assert.Single(prog.Plantilla.Lineas).PrecioUnitario);
        Assert.Equal(new DateTime(2027, 2, 1), prog.ProximaCalculada);
        Assert.Equal((new DateTime(2027, 2, 1), new DateTime(2027, 2, 28)), prog.Periodo(prog.FacturasGeneradas) is ({ } d, { } h) ? (d, h) : default);

        // Guardar de nuevo no crea otra programada ni otra factura.
        var leido = (await servicio.CargarAsync(r.Valor.Contrato.Id))!;
        Assert.True((await servicio.GuardarAsync(leido, _actor, _ctx)).EsCorrecto);
        await servicio.CrearProgramadaAsync(leido, _actor, _ctx);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasProgramadas"));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Facturas"));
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
