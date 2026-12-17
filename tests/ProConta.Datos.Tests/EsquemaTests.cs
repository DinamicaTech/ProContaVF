using ProConta.Datos.Esquema;
using ProConta.Datos.Esquema.Diccionario;
using ProConta.Datos.Esquema.Migraciones;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

[Trait("Area", "Datos")]
public class MigracionTests
{
    [Fact]
    public void IdentificadorConFechaYHoraObligatorio()
    {
        Assert.Throws<ArgumentException>(() => new Migracion("20261031_PRUEBA", 261231901, "x", "datos/esquema", new AnadirColumna("T", "C", "LONG")));
        var m = new Migracion("20261031_1910_PRUEBA", 261231901, "x", "datos/esquema", new AnadirColumna("T", "C", "LONG"));
        Assert.Equal(64, m.Hash.Length);
    }

    [Fact]
    public void ElHashDependeDeLaDefinicionNoDeLaDescripcion()
    {
        var a = new Migracion("20261031_1910_PRUEBA", 261231901, "uno", "n", new AnadirColumna("T", "C", "LONG"));
        var b = new Migracion("20261031_1910_PRUEBA", 261231901, "otro texto", "n", new AnadirColumna("T", "C", "LONG"));
        var c = new Migracion("20261031_1910_PRUEBA", 261231901, "uno", "n", new AnadirColumna("T", "C", "TEXT(5)"));
        Assert.Equal(a.Hash, b.Hash);
        Assert.NotEqual(a.Hash, c.Hash);
    }

    [Fact]
    public void ElCatalogoExigeOrdenCrecientePosteriorALasHeredadas()
    {
        var actor = new Actor("prueba");
        var vieja = new Migracion("20261031_1910_A", 261001001, "a", "n", new AnadirColumna("T", "C", "LONG"));
        Assert.Throws<InvalidOperationException>(() => new ActualizadorEsquema(actor, [vieja]));
        var m1 = new Migracion("20261031_1910_A", 261231902, "a", "n", new AnadirColumna("T", "C", "LONG"));
        var m2 = new Migracion("20261031_1911_B", 261231901, "b", "n", new AnadirColumna("T", "D", "LONG"));
        Assert.Throws<InvalidOperationException>(() => new ActualizadorEsquema(actor, [m1, m2]));
    }

    [Fact]
    public void LosPasosRetiradosSonDeMigracionesAnterioresDelCatalogo()
    {
        var todas = CatalogoMigraciones.Todas.ToList();
        foreach (var (m, i) in todas.Select((m, i) => (m, i)))
            foreach (var (id, paso) in m.Retira)
            {
                var anterior = todas.Take(i).SingleOrDefault(x => x.Id == id);
                Assert.True(anterior is not null, $"{m.Id} retira un paso de {id}, que no es una migración anterior del catálogo.");
                Assert.Contains(anterior!.Pasos, p => p.Descripcion == paso);
            }
    }

    [Fact]
    public void DescripcionesMalCodificadasSeCorrigenAlPublicar()
    {
        Assert.Equal("Configuración general de la aplicación.", Esquema.Diccionario.GeneradorDiccionario.Recodificar("ConfiguraciÃ³n general de la aplicaciÃ³n."));
        Assert.Equal("Único valor permitido: 1.", Esquema.Diccionario.GeneradorDiccionario.Recodificar("Ãšnico valor permitido: 1."));
        Assert.Equal("Texto sin acentos.", Esquema.Diccionario.GeneradorDiccionario.Recodificar("Texto sin acentos."));
        Assert.Equal("Año 2026", Esquema.Diccionario.GeneradorDiccionario.Recodificar("Año 2026"));
    }

    [Fact]
    public void CatalogoRealValidoYConNodoSolicitante()
    {
        _ = new ActualizadorEsquema(new Actor("prueba"));
        Assert.Equal(LineaBase.Version + CatalogoMigraciones.Todas.Count, CatalogoMigraciones.VersionPrograma);
        Assert.All(CatalogoMigraciones.Todas, m => Assert.False(string.IsNullOrWhiteSpace(m.NodoSolicitante)));
    }
}

[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class EsquemaAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");

    public void Dispose() => _copia.Dispose();

    private static Migracion[] Catalogo(params Migracion[] extra) => [.. CatalogoMigraciones.Todas, .. extra];

    private static Migracion Primera => new("20261031_2320_PRUEBA_TABLA", 261231901, "Tabla de prueba", "datos/esquema",
        new CrearTabla("PruebaEsquema", "CREATE TABLE PruebaEsquema (Id COUNTER CONSTRAINT PK_PruebaEsquema PRIMARY KEY, Nombre TEXT(50) NOT NULL)"),
        new CrearIndice("PruebaEsquema", "UX_PruebaEsquema_Nombre", "CREATE UNIQUE INDEX UX_PruebaEsquema_Nombre ON PruebaEsquema (Nombre)"));

    private static Migracion Segunda => new("20261031_2321_PRUEBA_COLUMNA", 261231902, "Columna de prueba", "datos/esquema",
        new AnadirColumna("PruebaEsquema", "Activa", "YESNO"));

    private static Migracion Rota => new("20261031_2322_PRUEBA_ROTA", 261231903, "Falla a mitad", "datos/esquema",
        new AnadirColumna("PruebaEsquema", "Antes", "LONG"),
        new PasoPersonalizado("Paso que falla", "SQL INVÁLIDO", (_, _) => Task.FromResult(false),
            (s, _) => s.EjecutarAsync("ALTER TABLE TablaQueNoExiste ADD COLUMN X LONG")));

    private static Migracion SustituyeIndice => new("20261031_2323_PRUEBA_SUSTITUYE", 261231904, "Sustituye un índice", "datos/esquema",
        new PasoPersonalizado("Quitar el índice UX_PruebaEsquema_Nombre", "DROP INDEX UX_PruebaEsquema_Nombre ON PruebaEsquema",
            (_, e) => Task.FromResult(!e.ExisteIndice("PruebaEsquema", "UX_PruebaEsquema_Nombre")),
            (s, _) => s.EjecutarAsync("DROP INDEX UX_PruebaEsquema_Nombre ON PruebaEsquema")),
        new CrearIndice("PruebaEsquema", "IX_PruebaEsquema_Nombre", "CREATE INDEX IX_PruebaEsquema_Nombre ON PruebaEsquema (Nombre)"))
    {
        Retira = [("20261031_2320_PRUEBA_TABLA", "Crear el índice UX_PruebaEsquema_Nombre de PruebaEsquema")],
    };

    [Fact]
    public async Task UnPasoDeshechoPorUnaMigracionPosteriorNoSeTomaPorMigracionAMedias()
    {
        var catalogo = Catalogo(Primera, SustituyeIndice);
        var r = await new ActualizadorEsquema(_actor, catalogo).ActualizarAsync(_copia.Ruta, BdPruebas.CarpetaTemporal());
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        var d = await DiagnosticadorEsquema.DiagnosticarAsync(_copia.Bd(ModoApertura.SoloLectura), catalogo);
        Assert.Equal(EstadoEsquema.Actualizada, d.Estado);
        Assert.Empty(d.Parciales);
    }

    /// <summary>Rellena una fila de datos; su comprobación mira si está (datos/esquema 2026-12-17).</summary>
    private static Migracion ConDatos => new("20261031_2324_PRUEBA_DATOS", 261231905, "Rellena datos", "datos/esquema",
        new PasoDatos("Dar de alta la fila «Uno»", "INSERT INTO PruebaEsquema (Nombre) VALUES ('Uno')",
            async (s, _) => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM PruebaEsquema WHERE Nombre = 'Uno'"), System.Globalization.CultureInfo.InvariantCulture) > 0,
            (s, _) => s.EjecutarAsync("INSERT INTO PruebaEsquema (Nombre) VALUES ('Uno')")));

    [Fact]
    public async Task UnDatoCambiadoDespuesDeAplicarLaMigracionNoBloqueaLaBd()
    {
        // Ronald, 2026-12-17: una subcuenta con la descripción vacía hacía creer que la migración del nombre comercial quedó a medias y no dejaba entrar.
        var catalogo = Catalogo(Primera, ConDatos);
        var r = await new ActualizadorEsquema(_actor, catalogo).ActualizarAsync(_copia.Ruta, BdPruebas.CarpetaTemporal());
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("DELETE FROM PruebaEsquema WHERE Nombre = 'Uno'"));

        var d = await DiagnosticadorEsquema.DiagnosticarAsync(_copia.Bd(ModoApertura.SoloLectura), catalogo);
        Assert.Equal(EstadoEsquema.Actualizada, d.Estado);
        Assert.Empty(d.Parciales);
    }

    [Fact]
    public async Task UnaEstructuraDeshechaDespuesDeAplicarLaMigracionSeSigueDetectando()
    {
        var catalogo = Catalogo(Primera, ConDatos);
        var r = await new ActualizadorEsquema(_actor, catalogo).ActualizarAsync(_copia.Ruta, BdPruebas.CarpetaTemporal());
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("DROP INDEX UX_PruebaEsquema_Nombre ON PruebaEsquema"));

        var d = await DiagnosticadorEsquema.DiagnosticarAsync(_copia.Bd(ModoApertura.SoloLectura), catalogo);
        Assert.Equal(EstadoEsquema.MigracionParcial, d.Estado);
        Assert.Contains(d.Parciales, p => p.Contains(Primera.Id) && p.Contains("UX_PruebaEsquema_Nombre"));
    }

    [Fact]
    public void LaMigracionDelNombreComercialEsDeDatos()
    {
        // La migración que bloqueó la entrada en producción (2026-12-17) solo rellena datos: el arranque ya no la vuelve a comprobar.
        var nombre = Assert.Single(CatalogoMigraciones.Todas, m => m.Id == MigracionesContabilidad.NombreComercialEnSubcuentas.Id);
        Assert.All(nombre.Pasos, p => Assert.True(p.EsDeDatos));
    }

    [Fact]
    public async Task LaMaestraEsLaVersion1YLaPlantillaEstaActualizada()
    {
        using var version1 = BdPruebas.NuevaVersion1();
        var d1 = await DiagnosticadorEsquema.DiagnosticarAsync(version1.Bd(ModoApertura.SoloLectura));
        Assert.Equal(EstadoEsquema.ConPendientes, d1.Estado);
        Assert.Equal(1, d1.VersionBd);
        Assert.Empty(d1.HeredadasAusentes);
        Assert.Equal(CatalogoMigraciones.Todas.Count, d1.Pendientes.Count);

        var d = await DiagnosticadorEsquema.DiagnosticarAsync(_copia.Bd(ModoApertura.SoloLectura));
        Assert.Equal(EstadoEsquema.Actualizada, d.Estado);
        Assert.Equal(CatalogoMigraciones.VersionPrograma, d.VersionBd);
    }

    [Fact]
    public async Task ActualizaConCopiaYLaSegundaEjecucionNoCambiaNada()
    {
        var copias = BdPruebas.CarpetaTemporal();
        var huellaPrevia = ActualizadorEsquema.Sha256(_copia.Ruta);
        var catalogo = Catalogo(Primera, Segunda);
        var actualizador = new ActualizadorEsquema(_actor, catalogo);

        var antes = await DiagnosticadorEsquema.DiagnosticarAsync(_copia.Bd(), catalogo);
        Assert.Equal(EstadoEsquema.ConPendientes, antes.Estado);
        Assert.Equal(2, antes.Pendientes.Count);

        var r = await actualizador.ActualizarAsync(_copia.Ruta, copias);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(CatalogoMigraciones.VersionPrograma, r.Valor.VersionInicial);
        Assert.Equal(CatalogoMigraciones.VersionPrograma + 2, r.Valor.VersionFinal);
        Assert.True(File.Exists(r.Valor.CopiaSeguridad));
        Assert.Equal(huellaPrevia, ActualizadorEsquema.Sha256(r.Valor.CopiaSeguridad!));

        var segunda = await actualizador.ActualizarAsync(_copia.Ruta, copias);
        Assert.True(segunda.EsCorrecto);
        Assert.Empty(segunda.Valor.Aplicadas);
        Assert.Null(segunda.Valor.CopiaSeguridad);
        Assert.Single(Directory.GetFiles(copias));

        var registradas = await _copia.Bd().EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdMigracion, HashMigracion FROM VersionesEsquema WHERE IdMigracion = ?", f => f.Texto("HashMigracion"), Primera.Id));
        Assert.Equal(Primera.Hash, Assert.Single(registradas));
    }

    [Fact]
    public async Task PasosYaHechosNoSeRepiten()
    {
        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("CREATE TABLE PruebaEsquema (Id COUNTER CONSTRAINT PK_PruebaEsquema PRIMARY KEY, Nombre TEXT(50) NOT NULL)"));
        var r = await new ActualizadorEsquema(_actor, Catalogo(Primera)).ActualizarAsync(_copia.Ruta, BdPruebas.CarpetaTemporal());
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var esquema = await _copia.Bd().EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        Assert.True(esquema.ExisteIndice("PruebaEsquema", "UX_PruebaEsquema_Nombre"));
    }

    [Fact]
    public async Task MigracionParcialSeDetectaYNoSeReejecuta()
    {
        var catalogo = Catalogo(Primera, Rota);
        var actualizador = new ActualizadorEsquema(_actor, catalogo);
        var r = await actualizador.ActualizarAsync(_copia.Ruta, BdPruebas.CarpetaTemporal());
        Assert.False(r.EsCorrecto);
        Assert.Equal("Esquema.MigracionFallida", r.Error!.Codigo);
        Assert.Contains("Restaura la copia", r.Error.AccionCorrectora);

        var d = await DiagnosticadorEsquema.DiagnosticarAsync(_copia.Bd(), catalogo);
        Assert.Equal(EstadoEsquema.MigracionParcial, d.Estado);
        Assert.Contains(d.Parciales, p => p.Contains(Rota.Id) && p.Contains("ERROR"));

        var otra = await actualizador.ActualizarAsync(_copia.Ruta, BdPruebas.CarpetaTemporal());
        Assert.Equal("Esquema.Parcial", otra.Error!.Codigo);
    }

    [Fact]
    public async Task BdMasNuevaQueElProgramaSeDetecta()
    {
        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO VersionesEsquema (IdMigracion, OrdenMigracion, Descripcion, FechaHoraAplicacion) VALUES (?, ?, ?, ?)",
            "20991231_2359_FUTURA", 991231001, "De una versión futura", DateTime.Now));
        var d = await DiagnosticadorEsquema.DiagnosticarAsync(_copia.Bd());
        Assert.Equal(EstadoEsquema.MasNuevaQueElPrograma, d.Estado);
        Assert.Equal("Esquema.MasNueva", d.ComoError()!.Codigo);
    }

    [Fact]
    public async Task BdSinControlDeVersionesNoEsProConta()
    {
        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("DROP TABLE VersionesEsquema"));
        var d = await DiagnosticadorEsquema.DiagnosticarAsync(_copia.Bd());
        Assert.Equal(EstadoEsquema.NoEsProConta, d.Estado);
    }

    [Fact]
    public async Task NoActualizaSiOtraSesionTieneLaBdAbierta()
    {
        var copias = BdPruebas.CarpetaTemporal();
        var resultado = await _copia.Bd().EjecutarAsync(_ =>
            new ActualizadorEsquema(_actor, Catalogo(Primera)).ActualizarAsync(_copia.Ruta, copias));
        Assert.False(resultado.EsCorrecto);
        Assert.Contains("cierren ProContaVF", resultado.Error!.AccionCorrectora);
        Assert.Empty(Directory.GetFiles(copias));
    }

    [Fact]
    public async Task FormasPagoSinOrigenNoCambiaNada()
    {
        using var version1 = BdPruebas.NuevaVersion1();
        var huella = ActualizadorEsquema.Sha256(version1.Ruta);
        var copias = BdPruebas.CarpetaTemporal();
        var r = await new ActualizadorEsquema(_actor).ActualizarAsync(version1.Ruta, copias);
        Assert.Equal("Esquema.OrigenFormasPago", r.Error!.Codigo);
        Assert.Contains("--origen-formas-pago", r.Error.AccionCorrectora);
        Assert.Empty(Directory.GetFiles(copias));
        Assert.Equal(huella, ActualizadorEsquema.Sha256(version1.Ruta));
    }

    [Fact]
    public async Task LosOperadoresPasanASusTercerosYPierdenNombreYCorreo()
    {
        // La copia ya está en la versión del programa: se devuelve OperadoresSeguridad a como estaba antes del esquema 82
        // (sin IdTercero, con Nombre y Email) y se aplican los pasos de la migración, como haría el actualizador.
        var bd = _copia.Bd();
        await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("ALTER TABLE OperadoresSeguridad DROP CONSTRAINT FK_OperadoresSeguridad_Tercero");
            await s.EjecutarAsync("DROP INDEX UX_OperadoresSeguridad_IdTercero ON OperadoresSeguridad");
            await s.EjecutarAsync("ALTER TABLE OperadoresSeguridad DROP COLUMN IdTercero");
            await s.EjecutarAsync("ALTER TABLE OperadoresSeguridad ADD COLUMN Nombre TEXT(100)");
            await s.EjecutarAsync("ALTER TABLE OperadoresSeguridad ADD COLUMN Email TEXT(254)");
            async Task Tercero(string tipo, string nombre, string? pila) =>
                await s.EjecutarAsync("INSERT INTO Terceros (TipoPersona, Nombre, NombrePersona, Activo, Version) VALUES (?, ?, ?, ?, ?)", tipo, nombre, (object?)pila ?? DBNull.Value, true, 1);
            await Tercero("FISICA", "Ana Sintética", "Ana");      // única con ese nombre de pila: se vincula
            await Tercero("FISICA", "Pepa Uno", "Pepa");          // dos «Pepa»: no se elige ninguna
            await Tercero("FISICA", "Pepa Dos", "Pepa");
            await Tercero("JURIDICA", "Luis", null);              // no es persona física
            foreach (var (nombre, email) in new[] { ("ana", (string?)null), ("Luis", "luis@sintetico.example"), ("Pepa", null) })
                await s.EjecutarAsync("INSERT INTO OperadoresSeguridad (Nombre, Email, Activo, PasswordTemporal) VALUES (?, ?, ?, ?)", nombre, (object?)email ?? DBNull.Value, true, false);
            return true;
        });
        await bd.EjecutarAsync(async s =>
        {
            foreach (var paso in MigracionesSeguridad.OperadoresTerceros.Pasos)
                if (!await paso.YaAplicadoAsync(s, s.LeerEsquema())) await paso.AplicarAsync(s, ContextoMigracion.Vacio);
            foreach (var paso in MigracionesSeguridad.OperadoresTerceros.Pasos)
                Assert.True(await paso.YaAplicadoAsync(s, s.LeerEsquema()), paso.Descripcion);
            return true;
        });

        var esquema = await bd.EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        var tabla = esquema.Tabla("OperadoresSeguridad")!;
        Assert.Null(tabla.Columna("Nombre"));
        Assert.Null(tabla.Columna("Email"));
        Assert.False(tabla.Columna("IdTercero")!.AdmiteNulos);
        Assert.Contains(tabla.Relaciones, x => x.Nombre == "FK_OperadoresSeguridad_Tercero");
        var filas = await bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT o.IdOperador, t.Nombre, t.TipoPersona, t.NombrePersona, t.Email FROM OperadoresSeguridad AS o INNER JOIN Terceros AS t ON o.IdTercero = t.IdTercero ORDER BY o.IdOperador",
            f => (Nombre: f.Texto("Nombre"), Tipo: f.Texto("TipoPersona"), Pila: f.Texto("NombrePersona"), Email: f.Texto("Email"))));
        Assert.Equal(("Ana Sintética", "FISICA", "Ana", (string?)null), filas[0]);
        Assert.Equal(("Luis", "FISICA", "Luis", "luis@sintetico.example"), filas[1]); // tercero nuevo con su correo
        Assert.Equal(("Pepa", "FISICA", "Pepa", (string?)null), filas[2]);            // tercero nuevo: había dos «Pepa»
        Assert.Equal(6, Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT COUNT(*) FROM Terceros"))));
    }

    [Fact]
    public async Task FormasPagoPasaATablaPropiaConservandoCodigosYEjercicioCerradoSeAnade()
    {
        using var version1 = BdPruebas.NuevaVersion1();
        var carpeta = BdPruebas.CarpetaTemporal();
        var origen = BdPruebas.CrearOrigenFormasPago(carpeta);
        var parametros = new Dictionary<string, string> { [MigracionesOrganizacion.ParametroOrigenFormasPago] = origen };
        var r = await new ActualizadorEsquema(_actor, parametros: parametros).ActualizarAsync(version1.Ruta, Path.Combine(carpeta, "copias"));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(CatalogoMigraciones.VersionPrograma, r.Valor.VersionFinal);

        var bd = version1.Bd();
        var esquema = await bd.EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        var tabla = esquema.Tabla("FormasPago")!;
        Assert.False(tabla.EsVinculada);
        Assert.Equal(["Id", "Descripcion", "SEPA"], tabla.Columnas.Select(c => c.Nombre));
        Assert.Equal("BYTE", tabla.Columna("Id")!.Tipo);
        Assert.False(esquema.ExisteTabla("FormasPagoMigracion"));
        Assert.True(esquema.ExisteColumna("SociedadesEjercicios", "EjercicioCerrado"));

        var filas = await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT Id, Descripcion, SEPA FROM FormasPago ORDER BY Id",
            f => (Id: f.Entero("Id"), Descripcion: f.Texto("Descripcion"), Sepa: f.Logico("SEPA"))));
        Assert.Equal(BdPruebas.FormasPagoSinteticas.Select(x => (int)x.Codigo).Append(1).Order(), filas.Select(f => f.Id));
        Assert.Contains(esquema.Tabla("Facturas")!.Relaciones, x => x.Nombre == "FK_FormasPago_Facturas" && x.TablaReferenciada == "FormasPago");
        Assert.Contains(esquema.Tabla("Contratos")!.Relaciones, x => x.Nombre == "FK_FormasPago_Contratos");
        Assert.Equal([110], filas.Where(f => f.Sepa).Select(f => f.Id));

        var segunda = await new ActualizadorEsquema(_actor, parametros: parametros).ActualizarAsync(version1.Ruta, Path.Combine(carpeta, "copias"));
        Assert.True(segunda.EsCorrecto);
        Assert.Empty(segunda.Valor.Aplicadas);
    }

    [Fact]
    public async Task EjercicioCerradoEsNoPorDefecto()
    {
        await _copia.Bd().EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO Sociedades (IdSociedad, Nombre, CIF) VALUES (?, ?, ?)", "T01", "Sociedad sintética", "B12345674");
            await s.EjecutarAsync("INSERT INTO SociedadesEjercicios (IdSociedadEjercicio, IdSociedad, Ejercicio, Nombre, Activa) VALUES (?, ?, ?, ?, ?)",
                9001, "T01", "2026", "Sociedad sintética", true);
            return true;
        });
        var cerrado = await _copia.Bd().EjecutarAsync(s => s.EscalarAsync("SELECT EjercicioCerrado FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?", 9001));
        Assert.False(Convert.ToBoolean(cerrado));
    }

    [Fact]
    public async Task DiccionarioUnMdPorAreaConDueno()
    {
        var carpeta = BdPruebas.CarpetaTemporal();
        var escritos = await GeneradorDiccionario.GenerarAsync(_copia.Bd(ModoApertura.SoloLectura), carpeta);
        Assert.Contains(escritos, e => e.EndsWith("organizacion.md"));
        var organizacion = await File.ReadAllTextAsync(Path.Combine(carpeta, "organizacion.md"));
        Assert.StartsWith(GeneradorDiccionario.Cabecera, organizacion);
        Assert.Contains("## SociedadesEjercicios", organizacion);
        Assert.Contains("`organizacion/sociedades-ejercicios`", organizacion);
        Assert.Contains("| SEPA | YESNO |", organizacion);
        Assert.False(File.Exists(Path.Combine(carpeta, "sin-dueno.md")), "Hay tablas de la maestra sin dueño funcional en DuenosTablas.");
    }

    [Fact]
    public async Task LaCopiaConservaElModeloDeBalancesYLaSemillaLoRecargaIgualSiEstaVacio()
    {
        // La copia de la maestra conserva el modelo (es un catálogo): la migración lo encuentra hecho.
        var leer = () => _copia.Bd().EjecutarAsync(async s => (
            Modelos: Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ModelosBalance")),
            Nodos: Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM NodosBalance")),
            Reglas: Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ReglasCuentasBalance")),
            Firma: string.Join("|", await s.ConsultarAsync(
                "SELECT r.PrefijoCuenta, r.Multiplicador, r.Prioridad, n.Codigo, n.Nombre FROM ReglasCuentasBalance AS r INNER JOIN NodosBalance AS n ON r.IdNodoBalance = n.IdNodoBalance ORDER BY n.Codigo, r.PrefijoCuenta",
                f => $"{f.Texto("PrefijoCuenta")}:{f.Valor("Multiplicador")}:{f.Valor("Prioridad")}:{f.Texto("Codigo")}:{f.Texto("Nombre")}"))));
        var maestra = await leer();
        var completas = MigracionesContabilidad.ReglasBalancesContaSol.Length + MigracionesContabilidad.ReglasBalancesPgcPymes.Length;
        Assert.Equal((SemillaBalances.Modelos, SemillaBalances.Nodos, SemillaBalances.Reglas + completas), (maestra.Modelos, maestra.Nodos, maestra.Reglas));
        Assert.True(await _copia.Bd().EjecutarAsync(s => SemillaBalances.HayModeloAsync(s)));

        // Una BD hecha con la copia-estructura anterior las dejó vacías: la semilla deja exactamente lo de la maestra.
        await _copia.Bd().EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("DELETE FROM RelacionesCalculoBalance");
            await s.EjecutarAsync("DELETE FROM ReglasCuentasBalance");
            // NodosBalance se referencia a sí misma (IdNodoPadre): primero las hojas.
            for (var nivel = 3; nivel >= 0; nivel--)
                await s.EjecutarAsync("DELETE FROM NodosBalance WHERE Nivel = ?", (byte)nivel);
            await s.EjecutarAsync("DELETE FROM ModelosBalance");
            return true;
        });
        Assert.False(await _copia.Bd().EjecutarAsync(s => SemillaBalances.HayModeloAsync(s)));
        var paso = MigracionesContabilidad.EsquemaBalances.Pasos.Single();
        var reglas = MigracionesContabilidad.ReglasBalancesCompletas.Pasos.Single();
        var pgc = MigracionesContabilidad.ReglasBalancesPgcPymesCompleto.Pasos.Single();
        await _copia.Bd().EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ContextoMigracion.Vacio); return true; });
        Assert.Equal((SemillaBalances.Modelos, SemillaBalances.Nodos, SemillaBalances.Reglas), ((await leer()).Modelos, (await leer()).Nodos, (await leer()).Reglas));
        Assert.True(await _copia.Bd().EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        Assert.False(await _copia.Bd().EjecutarAsync(s => reglas.YaAplicadoAsync(s, s.LeerEsquema())));

        // Las reglas de las cuentas de ContaSol se añaden una vez: repetir el paso no duplica nada.
        for (var i = 0; i < 2; i++)
            await _copia.Bd().EnTransaccionAsync(async s => { await reglas.AplicarAsync(s, ContextoMigracion.Vacio); return true; });
        Assert.True(await _copia.Bd().EjecutarAsync(s => reglas.YaAplicadoAsync(s, s.LeerEsquema())));
        // Y las del resto del PGC Pymes (contabilidad/balances 2026-12-13), también una sola vez.
        Assert.False(await _copia.Bd().EjecutarAsync(s => pgc.YaAplicadoAsync(s, s.LeerEsquema())));
        for (var i = 0; i < 2; i++)
            await _copia.Bd().EnTransaccionAsync(async s => { await pgc.AplicarAsync(s, ContextoMigracion.Vacio); return true; });
        Assert.Equal(maestra, await leer());
        Assert.True(await _copia.Bd().EjecutarAsync(s => pgc.YaAplicadoAsync(s, s.LeerEsquema())));
    }

    [Fact]
    public async Task ElImpuestoTuristicoDejaColumnasTarifasYParametrosYRepetirlaNoCambiaNada()
    {
        // Versión 121 (facturacion/reservas/impuesto-turistico 2026-12-14).
        var leer = () => _copia.Bd().EjecutarAsync(async s =>
        {
            var e = s.LeerEsquema();
            return (
                Columnas: new[] { "Personas", "PersonasAvaibook", "OrigenPersonas", "Menores", "OrigenMenores", "EstanciaExenta", "MotivoExencion", "IdAvaibook" }
                    .All(c => e.Tabla("VentasPorFacturar")!.Columnas.Any(x => x.Nombre == c)),
                Web: e.Tabla("ConexionesAvaibook")!.Columnas.Any(x => x.Nombre == "WebReservas"),
                Semestres: e.ExisteTabla("ImpuestoTuristicoSemestres"),
                Tarifas: string.Join("|", await s.ConsultarAsync("SELECT Municipio, TipoEstablecimiento, Desde, TarifaGeneral, RecargoMunicipal FROM ImpuestoTuristicoTarifas ORDER BY Desde",
                    f => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{f.Texto("Municipio")}:{f.Texto("TipoEstablecimiento")}:{f.Fecha("Desde"):yyyy-MM-dd}:{f.Decimal("TarifaGeneral"):0.##}:{f.Decimal("RecargoMunicipal"):0.##}"))),
                // La fila de Configuracion, si la hay, queda con 7 noches y 17 años.
                Otros: Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Configuracion WHERE ImpuestoTuristicoTopeNoches <> 7 OR ImpuestoTuristicoEdadExenta <> 17 " +
                    "OR ImpuestoTuristicoTopeNoches IS NULL OR ImpuestoTuristicoEdadExenta IS NULL")),
                Exentas: Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM VentasPorFacturar WHERE EstanciaExenta = True")));
        });
        var antes = await leer();
        Assert.True(antes.Columnas);
        Assert.True(antes.Web);
        Assert.True(antes.Semestres);
        Assert.Equal("Castelldefels:ET4:2026-04-01:1.75:0|Castelldefels:ET4:2026-10-01:1.75:1.75|Castelldefels:ET4:2027-04-01:2.5:2.4",
            antes.Tarifas);
        Assert.Equal((0, 0), (antes.Otros, antes.Exentas));

        // Todos sus pasos se reconocen hechos: una segunda actualización no los repite (ni duplica las tarifas).
        foreach (var paso in MigracionesVentas.ImpuestoTuristico.Pasos)
            Assert.True(await _copia.Bd().EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())), paso.ToString());
    }
}
