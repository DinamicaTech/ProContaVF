using ProConta.Datos.Esquema.Migraciones;
using ProConta.Datos.Persistencia;
using ProConta.Pruebas.Access;

namespace ProConta.Datos.Tests;

/// <summary>
/// Corrección de los NIF sin letra y de la marca del 347 de las ventas con retención (esquema 123; terceros/tercero y modelo-347, propietario
/// 2026-12-15 20:12 y 20:16). Todos los NIF son sintéticos (calculados), no de personas ni empresas reales.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Datos")]
public sealed class NifConLetraMigracionAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private sealed record Ids(int Otro, int OtroExtranjero, int Dni, int Nie, int Extranjero, int Pasaporte, int Entidad, int LetraMal, int Cliente, int FacturaSinLetra, int FacturaOtroNif,
        int LibroSinLetra, int LibroOtroNif, int LibroConRetencion, int LibroSinRetencion, int Libro2025, int LibroCompra, int LibroVat);

    private async Task<Ids> DatosAsync(IBaseDatos bd)
    {
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(bd, 9001, "T01", 2026);
        await DatosSinteticos.EjercicioAsync(bd, 9000, "T01", 2025);
        return await bd.EjecutarAsync(async s =>
        {
            async Task<int> Tercero(string nombre, string? nif, string? tipo = null, string? pais = null)
            {
                await s.EjecutarAsync("INSERT INTO Terceros (TipoPersona, Nombre, NIF, TipoIdentificacion, Pais, Activo, Version) VALUES ('FISICA', ?, ?, ?, ?, True, 0)", nombre, nif, tipo, pais);
                return await s.UltimoIdAsync();
            }
            // «OTRO» es como quedaron al migrar los NIF españoles que no validaban.
            var otro = await Tercero("Inquilino migrado", "Y1234567", "OTRO", null);
            var otroExtranjero = await Tercero("Otro extranjero", "23456789", "OTRO", "FR");
            var dni = await Tercero("Inquilina DNI", "12345678");
            var nie = await Tercero("Inquilino NIE", "x1234567", "NIE", "ES");
            var extranjero = await Tercero("Cliente danés", "87654321", "VAT", "DK");
            var pasaporte = await Tercero("Huésped", "12345670", "PASAPORTE", null);
            var entidad = await Tercero("Empresa", "B12345674", "CIF", "724");
            var letraMal = await Tercero("Letra equivocada", "12345678A");
            var cliente = await Tercero("Empresa cliente", "B87654323", "CIF", "ES");

            async Task<int> Cliente(int idCliente, int tercero)
            {
                await s.EjecutarAsync("INSERT INTO Clientes (IdCliente, IdTercero, Activo, FechaAlta) VALUES (?, ?, True, ?)", idCliente, tercero, new DateTime(2026, 1, 1));
                return idCliente;
            }
            await Cliente(9501, dni);
            await Cliente(9502, cliente);
            await s.EjecutarAsync("INSERT INTO Proveedores (IdTercero, Activo) VALUES (?, ?)", nie, true);
            var proveedor = await s.UltimoIdAsync();

            foreach (var (estado, nombre) in new[] { ((byte)1, "Validada") })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM EstadosFactura WHERE IdEstado = ?", estado)) == 0)
                    await s.EjecutarAsync("INSERT INTO EstadosFactura (IdEstado, Nombre, EsModificable, EsTerminal) VALUES (?, ?, ?, ?)", estado, nombre, false, false);
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = 'F1'")) == 0)
                await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES ('F1', 'Factura', False)");
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Facturas 2026", 1, 99999, "F2026", false, true);
            var serie = await s.UltimoIdAsync();
            async Task<int> Factura(string numero, int cliente, string nif, decimal retencion)
            {
                await s.EjecutarAsync("INSERT INTO Facturas (IdSociedadEjercicio, IdSerie, NumeroFactura, IdCliente, CIF, Nombre, Descripcion, EstadoFactura, TipoFactura, FechaCreacion, FechaFactura, " +
                    "BaseImponible, IVA, ImporteBruto, Retencion, ImporteTotal, SinVeriFactu, Version) VALUES (?, ?, ?, ?, ?, ?, ?, 1, 'F1', ?, ?, ?, ?, ?, ?, ?, True, 0)",
                    9001, serie, numero, cliente, nif, "Cliente", "Alquiler " + numero, new DateTime(2026, 3, 1), new DateTime(2026, 3, 1), 1000m, 0m, 1000m, retencion, 1000m - retencion);
                return await s.UltimoIdAsync();
            }
            var fSinLetra = await Factura("F2026-1", 9501, "12345678", 0m);
            // El NIF de la factura no es el de su ficha (otro DNI sin letra): la factura y el libro toman el de la ficha.
            var fOtroNif = await Factura("F2026-2", 9502, "11111111", 0m);
            var fRetencion = await Factura("F2026-3", 9502, "B87654323", 190m);
            // Como las migradas del ERP: un NIF válido pero de otro cliente (propietario 2026-12-16 17:07).
            var fSinRetencion = await Factura("F2026-4", 9502, "B12345674", 0m);

            var tipo = Convert.ToInt32(await s.EscalarAsync("SELECT MIN(IdTipoOperacion) FROM TiposOperacion"));
            async Task<int> Periodo(int ejercicio, int anio)
            {
                await s.EjecutarAsync("INSERT INTO PeriodosIVA (IdSociedadEjercicio, Numero, FechaInicio, FechaFin, Estado) VALUES (?, ?, ?, ?, ?)",
                    ejercicio, (byte)1, new DateTime(anio, 1, 1), new DateTime(anio, 3, 31), "ABIERTO");
                return await s.UltimoIdAsync();
            }
            var p2026 = await Periodo(9001, 2026);
            var p2025 = await Periodo(9000, 2025);
            async Task<int> Libro(int ejercicio, int periodo, string numero, string nif, int? factura, bool incluido)
            {
                await s.EjecutarAsync("INSERT INTO IVARepercutido (IdSociedadEjercicio, FechaExpedicion, FechaOperacion, FechaHoraRegistroContable, IdPeriodoIVA, NumeroFactura, NombreCliente, " +
                    "IdentificacionFiscalCliente, PaisCliente, IdTipoOperacion, ImporteTotalFactura, BaseImponibleTotal, CuotaRepercutidaTotal, RecargoEquivalenciaTotal, IncluidoModelo347, Estado, " +
                    "FechaHoraCreacion, IdFactura) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    ejercicio, new DateTime(2026, 3, 1), new DateTime(2026, 3, 1), new DateTime(2026, 3, 1), periodo, numero, "Cliente", nif, "ES", tipo, 1000m, 1000m, 0m, 0m, incluido,
                    "REGISTRADO", new DateTime(2026, 3, 1), factura);
                return await s.UltimoIdAsync();
            }
            var lSinLetra = await Libro(9001, p2026, "F2026-1", "12345678", fSinLetra, true);
            var lOtroNif = await Libro(9001, p2026, "F2026-2", "11111111", fOtroNif, true);
            var lRetencion = await Libro(9001, p2026, "F2026-3", "B87654323", fRetencion, false);
            var lSinRetencion = await Libro(9001, p2026, "F2026-4", "B12345674", fSinRetencion, false);
            var l2025 = await Libro(9000, p2025, "F2025-9", "12345678", null, true);
            await s.EjecutarAsync("INSERT INTO IVASoportado (IdSociedadEjercicio, IdProveedor, IdPeriodoIVA, IdTipoOperacion, FechaExpedicion, FechaOperacion, FechaHoraRegistroContable, NumeroFactura, " +
                "NombreProveedor, IdentificacionFiscalProveedor, PaisProveedor, TipoBienServicio, InversionSujetoPasivo, ImporteTotalFactura, BaseImponibleTotal, CuotaSoportadaTotal, " +
                "CuotaDevengadaAutorrepercutidaTotal, CuotaDeducibleTotal, IncluidoModelo347, Estado, FechaHoraCreacion, BienInversion) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                9001, proveedor, p2026, tipo, new DateTime(2026, 3, 1), new DateTime(2026, 3, 1), new DateTime(2026, 3, 1), "C-1", "Proveedor", "X1234567", "ES", "SERVICIOS", false,
                121m, 100m, 21m, 0m, 21m, true, "REGISTRADO", new DateTime(2026, 3, 1), false);
            var lCompra = await s.UltimoIdAsync();
            // Un número de IVA de otro país no se cambia por el de la ficha: decide si la compra es intracomunitaria.
            await s.EjecutarAsync("INSERT INTO IVASoportado (IdSociedadEjercicio, IdProveedor, IdPeriodoIVA, IdTipoOperacion, FechaExpedicion, FechaOperacion, FechaHoraRegistroContable, NumeroFactura, " +
                "NombreProveedor, IdentificacionFiscalProveedor, PaisProveedor, TipoBienServicio, InversionSujetoPasivo, ImporteTotalFactura, BaseImponibleTotal, CuotaSoportadaTotal, " +
                "CuotaDevengadaAutorrepercutidaTotal, CuotaDeducibleTotal, IncluidoModelo347, Estado, FechaHoraCreacion, BienInversion) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                9001, proveedor, p2026, tipo, new DateTime(2026, 3, 1), new DateTime(2026, 3, 1), new DateTime(2026, 3, 1), "C-2", "Proveedor", "DE123456789", "DE", "BIENES", false,
                100m, 100m, 0m, 21m, 21m, false, "REGISTRADO", new DateTime(2026, 3, 1), false);
            var lVat = await s.UltimoIdAsync();
            return new Ids(otro, otroExtranjero, dni, nie, extranjero, pasaporte, entidad, letraMal, cliente, fSinLetra, fOtroNif, lSinLetra, lOtroNif, lRetencion, lSinRetencion, l2025, lCompra, lVat);
        });
    }

    [Fact]
    public async Task CompletaLaLetraDeLosEspanolesTomaElNifDeLaFichaYMarcaLasVentasConRetencionSinTocarLoExtranjero()
    {
        var bd = _copia.Bd();
        var ids = await DatosAsync(bd);

        var paso = MigracionesTerceros.NifConLetra.Pasos.Single();
        var previsto = await bd.EjecutarAsync(CorreccionNifLetra.CalcularAsync);
        Assert.False(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        await bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ContextoMigracion.Vacio); return true; });

        var tipos = (await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdTercero, TipoIdentificacion FROM Terceros", f => (Id: f.Entero("IdTercero"), Tipo: f.Texto("TipoIdentificacion")))))
            .ToDictionary(x => x.Id, x => x.Tipo);
        var terceros = (await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdTercero, NIF FROM Terceros", f => (Id: f.Entero("IdTercero"), Nif: f.Texto("NIF")))))
            .ToDictionary(x => x.Id, x => x.Nif);
        Assert.Equal(("Y1234567X", "NIE"), (terceros[ids.Otro], tipos[ids.Otro]));
        Assert.Equal(("23456789", "OTRO"), (terceros[ids.OtroExtranjero], tipos[ids.OtroExtranjero]));
        Assert.Equal("12345678Z", terceros[ids.Dni]);
        Assert.Equal("X1234567L", terceros[ids.Nie]);
        Assert.Equal("87654321", terceros[ids.Extranjero]);     // país y tipo extranjeros
        Assert.Equal("12345670", terceros[ids.Pasaporte]);      // pasaporte
        Assert.Equal("B12345674", terceros[ids.Entidad]);
        Assert.Equal("12345678A", terceros[ids.LetraMal]);      // letra equivocada: no se cambia

        var libro = (await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdIVARepercutido, IdentificacionFiscalCliente, IncluidoModelo347 FROM IVARepercutido",
            f => (Id: f.Entero("IdIVARepercutido"), Nif: f.Texto("IdentificacionFiscalCliente"), Incluido: f.Logico("IncluidoModelo347"))))).ToDictionary(x => x.Id);
        Assert.Equal("12345678Z", libro[ids.LibroSinLetra].Nif);
        Assert.Equal("B87654323", libro[ids.LibroOtroNif].Nif);   // el de la ficha de su cliente
        Assert.True(libro[ids.LibroConRetencion].Incluido);       // venta con retención: entra en el 347
        Assert.False(libro[ids.LibroSinRetencion].Incluido);      // marcada a mano sin retención: se respeta
        Assert.Equal("B87654323", libro[ids.LibroSinRetencion].Nif); // tenía el NIF válido de otro cliente: el de la ficha
        Assert.Equal("12345678", libro[ids.Libro2025].Nif);       // otro ejercicio: no se toca
        Assert.Equal("X1234567L", await bd.EjecutarAsync(s => s.EscalarAsync("SELECT IdentificacionFiscalProveedor FROM IVASoportado WHERE IdIVASoportado = ?", ids.LibroCompra)));

        Assert.Equal("DE123456789", await bd.EjecutarAsync(s => s.EscalarAsync("SELECT IdentificacionFiscalProveedor FROM IVASoportado WHERE IdIVASoportado = ?", ids.LibroVat)));
        Assert.Contains(previsto.Dudosos, d => d.Tabla == "IVASoportado" && d.Id == ids.LibroVat);
        var facturas = (await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdFactura, CIF FROM Facturas", f => (Id: f.Entero("IdFactura"), Nif: f.Texto("CIF")))))
            .ToDictionary(x => x.Id, x => x.Nif);
        Assert.Equal("12345678Z", facturas[ids.FacturaSinLetra]);
        Assert.Equal("B87654323", facturas[ids.FacturaOtroNif]); // el de la ficha de su cliente
        Assert.Equal("B87654323", await bd.EjecutarAsync(s => s.EscalarAsync("SELECT CIF FROM Facturas WHERE NumeroFactura = 'F2026-4'")));

        // Con la letra, el NIF ya es español: la zona fiscal queda deducida y su migración (ya aplicada) no se ve a medias.
        Assert.NotNull(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT ZonaFiscal FROM Terceros WHERE IdTercero = ?", ids.Dni)));
        foreach (var p in MigracionesTerceros.ZonaFiscalTercero.Pasos)
            Assert.True(await bd.EjecutarAsync(s => p.YaAplicadoAsync(s, s.LeerEsquema())), p.Descripcion);

        // Idempotente: hecha, no queda nada por cambiar y aplicarla otra vez no cambia nada.
        Assert.True(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        Assert.Empty((await bd.EjecutarAsync(CorreccionNifLetra.CalcularAsync)).Cambios);
        await bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ContextoMigracion.Vacio); return true; });
        Assert.Equal("12345678Z", await bd.EjecutarAsync(s => s.EscalarAsync("SELECT NIF FROM Terceros WHERE IdTercero = ?", ids.Dni)));
    }
}
