using ProConta.Nucleo.Resultados;
using ProConta.Compras.Facturas;
using ProConta.Compras.Proveedores;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.Terceros;
using ProConta.Terceros.Roles;
using static ProConta.Compras.Tests.Documentos;

namespace ProConta.Compras.Tests;

/// <summary>
/// Exportar, re-exportar y deshacer la exportación de facturas de compra contra una copia con datos sintéticos
/// (compras/pantallas 2026-11-06 12:10): asiento y libro de IVA en la misma operación, reglas del trimestre activo y
/// pregunta 400/410 en la primera exportación de un acreedor.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Compras")]
public sealed class ContabilizacionComprasAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private RelojFijo _reloj = new(new DateTime(2026, 8, 20, 10, 0, 0));

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private sealed class RelojFijo(DateTime ahora) : IReloj
    {
        public DateTime Ahora => ahora;
    }

    private ContabilizadorCompras Servicio()
    {
        var cuentas = new CatalogoCuentasAccess(Bd);
        return new ContabilizadorCompras(Bd, new MotorAsientosAccess(Bd, reloj: _reloj), cuentas, new ServicioRoles(Bd, cuentas), _reloj);
    }

    private async Task EmpresaAsync(int trimestreActivo = 3)
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética", NifSociedad);
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        // Los tipos salen del catálogo TiposDeIVA y las cuentas de IVA soportado se calculan (4720 + porcentaje).
        await DatosSinteticos.TiposIvaAsync(Bd, 21m, 10m);
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "UPDATE SociedadesEjercicios SET TrimestreActivo = ?, CuentaRedondeoGastos = ?, CuentaRedondeoIngresos = ? WHERE IdSociedadEjercicio = ?",
            trimestreActivo, "6690000", "7690000", 9001));
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre, imputable) in new[]
        {
            ("400", "Proveedores", false), ("410", "Acreedores", false), ("6290000", "Otros servicios", true), ("4720021", "IVA soportado 21 %", true),
            ("4720010", "IVA soportado 10 %", true), ("6690000", "Redondeo negativo", true), ("7690000", "Redondeo positivo", true)
        })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre, EsImputable: imputable))).EsCorrecto);
    }

    /// <summary>Acreedor sintético con su 410 (como lo da de alta la ficha) y una factura suya registrada.</summary>
    private async Task<(FacturaCompra Factura, ProveedorCreado Proveedor)> FacturaAsync(decimal total = 176m, string md5Letra = "a")
    {
        var cuentas = new CatalogoCuentasAccess(Bd);
        var alta = new ServicioAltaProveedorCompra(Bd, new RepositorioTercerosAccess(Bd), new ServicioRoles(Bd, cuentas), cuentas, null, _actor);
        var prov = await alta.AltaAsync(_ctx, new DatosAltaProveedor(NifProveedor, "Emisor Ficticio S.L."));
        Assert.True(prov.EsCorrecto, prov.Error?.ToString());
        var f = new FacturaCompra
        {
            Ejercicio = _ctx, RutaPdf = @$"X:\Soc\2026\Proveedores\Ficticio\{md5Letra}.pdf", Md5 = new string(md5Letra[0], 32), Carpeta = "Ficticio",
            IdProveedor = prov.Valor.IdProveedor, CuentaContableProveedor = prov.Valor.Cuenta, NifProveedor = NifProveedor, NumeroFactura = "FV" + md5Letra,
            Fecha = new DateTime(2026, 7, 10), Concepto = "Emisor Ficticio S.L. Fact: FV" + md5Letra, BaseImponible = 150m, CuotaIva = 26m, ImporteTotal = total,
            CuentaGasto = "6290000", Producto = ProductoCompra.Servicios
        };
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, 100m, 21m));
        f.Desgloses.Add(new DesgloseFacturaCompra(2, 10m, 50m, 5m));
        var id = await Bd.EnTransaccionAsync(s => RepositorioFacturasCompra.InsertarAsync(s, f, _reloj.Ahora));
        Assert.True(id.EsCorrecto, id.Error?.ToString());
        return ((await Bd.EjecutarAsync(s => RepositorioFacturasCompra.CargarAsync(s, id.Valor)))!, prov.Valor);
    }

    private Task<FacturaCompra> RecargarAsync(int id) => Bd.EjecutarAsync(async s => (await RepositorioFacturasCompra.CargarAsync(s, id))!);

    private async Task<int> Contar(string sql, params object?[] p) => Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(sql, p)));

    [Fact]
    public async Task La_primera_de_un_acreedor_pregunta_400_o_410_y_exporta_asiento_y_libro_de_iva()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        var servicio = Servicio();

        var c = await servicio.ComprobarAsync(f);
        Assert.True(c.Lista, string.Join(" ", c.Errores.Select(e => e.Mensaje)));
        Assert.Equal(PreguntaExportacion.ProveedorOAcreedor, c.Pregunta);
        Assert.Equal("Exportar.Pregunta400", (await servicio.ExportarAsync(f, _actor, new OpcionesExportacion(Masiva: true))).Error!.Codigo);

        var r = await servicio.ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var g = await RecargarAsync(f.IdRegistro);
        Assert.True(g.Contabilizada);
        Assert.Equal(r.Valor.IdAsiento, g.IdAsientoContable);
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        // La fecha de la factura (10/07), que es del trimestre activo; no la de hoy.
        Assert.Equal(new DateTime(2026, 7, 10), asiento.FechaContable);
        Assert.Equal(176m, asiento.TotalDebe.Valor);
        Assert.Equal("compras/factura-compra", asiento.Lote!.MotorPropietario);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM IVASoportado WHERE IdAsiento = ?", r.Valor.IdAsiento));
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM DesglosesIVASoportado"));
        Assert.Equal(3, await Contar("SELECT p.Numero FROM IVASoportado AS i INNER JOIN PeriodosIVA AS p ON i.IdPeriodoIVA = p.IdPeriodoIVA WHERE i.IdAsiento = ?", r.Valor.IdAsiento));
        Assert.Equal(26m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT CuotaSoportadaTotal FROM IVASoportado"))));
        Assert.False(Convert.ToBoolean(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT BienInversion FROM IVASoportado"))));
        Assert.Equal(PreguntaExportacion.Ninguna, (await servicio.ComprobarAsync(g)).Pregunta);
    }

    [Fact]
    public async Task Cambiar_la_cuenta_de_gasto_en_el_asiento_la_cambia_en_la_factura_y_no_deja_saltar_al_grupo_2()
    {
        await EmpresaAsync();
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("6290003", "Otros servicios del activo"), ("2160000", "Mobiliario") })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);
        var (f, _) = await FacturaAsync();
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var motor = new MotorAsientosAccess(Bd, reloj: _reloj, origenes: [new OrigenAsientoCompras()]);
        var asiento = (await motor.ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        var gasto = asiento.Apuntes.Where(a => a.CodigoCuenta == "6290000").Select(a => a.IdApunte).ToList();
        Assert.True(gasto.Count > 1, "La factura lleva dos tipos de IVA: el gasto va en varios apuntes de la misma cuenta.");

        // (a) Gasto genérico a la subcuenta del activo: la factura la sigue y el asiento no queda modificado a mano.
        var cambio = await motor.CambiarCuentaApuntesAsync(_ctx, gasto, "6290003", _actor, "Es del activo");
        Assert.True(cambio.EsCorrecto, cambio.Error?.ToString());
        Assert.Equal("6290003", (await RecargarAsync(f.IdRegistro)).CuentaGasto);
        Assert.False((await motor.ObtenerAsync(asiento.IdAsiento))!.CorregidoAMano);

        // (b) Al grupo 2: lo impide la factura (bien de inversión) y no cambia nada.
        var inmovilizado = await motor.CambiarCuentaApuntesAsync(_ctx, gasto, "2160000", _actor, "Es mobiliario");
        Assert.Equal("Compras.CambioBienInversion", inmovilizado.Error!.Codigo);
        Assert.Equal("6290003", (await RecargarAsync(f.IdRegistro)).CuentaGasto);
        Assert.All((await motor.ObtenerAsync(asiento.IdAsiento))!.Apuntes.Where(a => gasto.Contains(a.IdApunte)), a => Assert.Equal("6290003", a.CodigoCuenta));

        // (c) La cuenta del acreedor no está en la factura como gasto: el asiento sí queda modificado a mano.
        Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta("4100999", "Otro acreedor sintético"))).EsCorrecto);
        var acreedor = asiento.Apuntes.Where(a => a.CodigoCuenta.StartsWith("410", StringComparison.Ordinal)).Select(a => a.IdApunte).ToList();
        Assert.NotEmpty(acreedor);
        Assert.True((await motor.CambiarCuentaApuntesAsync(_ctx, acreedor, "4100999", _actor, "Otro acreedor")).EsCorrecto);
        Assert.True((await motor.ObtenerAsync(asiento.IdAsiento))!.CorregidoAMano);
        Assert.Equal("6290003", (await RecargarAsync(f.IdRegistro)).CuentaGasto);
    }

    [Fact]
    public async Task Con_una_cuenta_de_inmovilizado_el_libro_de_iva_marca_bien_de_inversion()
    {
        await EmpresaAsync();
        Assert.True((await new CatalogoCuentasAccess(Bd).AltaAsync(_ctx, new AltaCuenta("2180001", "Elementos de transporte", EsImputable: true))).EsCorrecto);
        var (f, _) = await FacturaAsync();
        f.CuentaGasto = "2180001";
        var servicio = Servicio();
        var r = await servicio.ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.True(Convert.ToBoolean(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT BienInversion FROM IVASoportado WHERE IdAsiento = ?", r.Valor.IdAsiento))));

    }

    /// <summary>Centro «3» con la actividad dada (serie y deducible) y su hijo imputable «3/318», sin actividad propia.</summary>
    private async Task<(int Padre, int Hijo)> CentrosConActividadAsync(string? serie, byte deducible)
    {
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO Actividades (IdSociedad, Codigo, Nombre, Deducible, SerieCuentaIva, Activa) VALUES (?, ?, ?, ?, ?, ?)",
            "T01", "TUR", "Alquileres turísticos", deducible, serie, true));
        var idActividad = await Contar("SELECT MAX(IdActividad) FROM Actividades");
        var centros = new ProConta.Contabilidad.CentrosCoste.CatalogoCentrosCosteAccess(Bd);
        var padre = (await centros.AltaAsync("T01", "3", "Alquileres", esImputable: false)).Valor.IdCentroCoste;
        var hijo = (await centros.AltaAsync("T01", "318", "Piso 318", padre)).Valor.IdCentroCoste;
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CentrosCoste SET IdActividad = ? WHERE IdCentroCoste = ?", idActividad, padre));
        return (padre, hijo);
    }

    [Fact]
    public async Task El_iva_va_a_la_serie_472_de_la_actividad_heredada_del_centro_y_crea_sus_subcuentas()
    {
        await EmpresaAsync();
        var (_, hijo) = await CentrosConActividadAsync("4728", 2);
        var (f, _) = await FacturaAsync();
        f.IdCentroCoste = hijo;
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4728021" && a.Debe.Valor == 21m);
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4728010" && a.Debe.Valor == 5m);
        Assert.DoesNotContain(asiento.Apuntes, a => a.CodigoCuenta.StartsWith("4720", StringComparison.Ordinal));
        Assert.Equal(26m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT CuotaDeducibleTotal FROM IVASoportado WHERE IdAsiento = ?", r.Valor.IdAsiento))));
    }

    [Fact]
    public async Task El_apunte_del_proveedor_lleva_el_centro_de_la_factura_y_la_migracion_lo_pone_en_las_ya_contabilizadas()
    {
        // compras/factura-compra/contabilizacion 2026-12-12: el Mayor del proveedor muestra el centro de su apunte.
        await EmpresaAsync();
        var (_, hijo) = await CentrosConActividadAsync("4728", 2);
        var (f, prov) = await FacturaAsync();
        f.IdCentroCoste = hijo;
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var idAsiento = r.Valor.IdAsiento!.Value;
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(idAsiento))!;
        Assert.Equal(hijo, Assert.Single(asiento.Apuntes, a => a.CodigoCuenta == prov.Cuenta).IdCentroCoste);
        Assert.All(asiento.Apuntes.Where(a => a.CodigoCuenta.StartsWith("472", StringComparison.Ordinal)), a => Assert.Null(a.IdCentroCoste));

        // Como las contabilizadas antes del cambio: el proveedor sin centro. La migración le pone el del gasto y no toca el IVA.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Apuntes SET IdCentroCoste = NULL WHERE IdAsiento = ? AND IdProveedor IS NOT NULL", idAsiento));
        var paso = ProConta.Datos.Esquema.Migraciones.MigracionesCompras.CentroApunteProveedor.Pasos[0];
        Assert.False(await Bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        await Bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ProConta.Datos.Esquema.Migraciones.ContextoMigracion.Vacio); return true; });
        Assert.True(await Bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(idAsiento))!;
        Assert.Equal(hijo, Assert.Single(asiento.Apuntes, a => a.CodigoCuenta == prov.Cuenta).IdCentroCoste);
        Assert.All(asiento.Apuntes.Where(a => a.CodigoCuenta.StartsWith("472", StringComparison.Ordinal)), a => Assert.Null(a.IdCentroCoste));
    }

    [Fact]
    public async Task La_inversion_del_sujeto_pasivo_autorrepercute_en_la_472_y_la_477_de_la_actividad()
    {
        await EmpresaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TipoIVAGeneral = 21, CuentaIVAInversionSujetoPasivoSoportado = ?, " +
            "CuentaIVAInversionSujetoPasivoRepercutido = ? WHERE IdSociedadEjercicio = 9001", "4721021", "4771021"));
        var (_, hijo) = await CentrosConActividadAsync("4728", 2);
        var (f, _) = await FacturaAsync(total: 150m);
        f.IdCentroCoste = hijo;
        f.TipoFactura = TipoFacturaCompra.NacionalIsp;
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 0m, 150m, 0m));
        f.CuotaIva = 0m;
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4728321" && a.Debe.Valor == 31.5m);
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4778321" && a.Haber.Valor == 31.5m);
    }

    [Fact]
    public async Task Una_intracomunitaria_marcada_sin_IVA_usa_las_cuentas_intracomunitarias_y_entra_en_el_libro_con_su_cuota()
    {
        // revision-incidencias 2026-12-04 (asiento 12914): la marca de ISP no cambia las cuentas de una intracomunitaria, y la cuota
        // autorrepercutida va al libro también como soportada para que el 303 y el cuadre de Inicio la recojan.
        await EmpresaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TipoIVAGeneral = 21, CuentaIVAInversionSujetoPasivoSoportado = ?, " +
            "CuentaIVAInversionSujetoPasivoRepercutido = ?, CuentaIVAIntracomunitarioSoportadoBienes = ?, CuentaIVAIntracomunitarioRepercutidoBienes = ? " +
            "WHERE IdSociedadEjercicio = 9001", "4720321", "4770321", "4720121", "4770121"));
        var (f, _) = await FacturaAsync(total: 150m);
        f.TipoFactura = TipoFacturaCompra.IntraBienes;
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 0m, 150m, 0m));
        f.CuotaIva = 0m;
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4720121" && a.Debe.Valor == 31.5m);
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4770121" && a.Haber.Valor == 31.5m);
        Assert.DoesNotContain(asiento.Apuntes, a => a.CodigoCuenta.StartsWith("47203", StringComparison.Ordinal) || a.CodigoCuenta.StartsWith("47703", StringComparison.Ordinal));
        var libro = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            "SELECT CuotaSoportadaTotal, CuotaDevengadaAutorrepercutidaTotal, CuotaDeducibleTotal, InversionSujetoPasivo FROM IVASoportado WHERE IdAsiento = ?",
            x => (x.Decimal("CuotaSoportadaTotal"), x.Decimal("CuotaDevengadaAutorrepercutidaTotal"), x.Decimal("CuotaDeducibleTotal"), x.Logico("InversionSujetoPasivo")),
            r.Valor.IdAsiento));
        Assert.Equal((31.5m, 31.5m, 31.5m, false), libro);
    }

    [Fact]
    public async Task Una_intracomunitaria_con_lineas_a_distinto_porcentaje_autoliquida_cada_una_en_su_cuenta()
    {
        // compras/pantallas 2026-12-06: «% a autoliquidar» por línea; la cuenta lleva el porcentaje en sus dos últimas cifras.
        await EmpresaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TipoIVAGeneral = 21, CuentaIVAIntracomunitarioSoportadoBienes = ?, " +
            "CuentaIVAIntracomunitarioRepercutidoBienes = ? WHERE IdSociedadEjercicio = 9001", "4720121", "4770121"));
        var (f, _) = await FacturaAsync(total: 150m);
        f.TipoFactura = TipoFacturaCompra.IntraBienes;
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, 100m, 0m));
        f.Desgloses.Add(new DesgloseFacturaCompra(2, 4m, 50m, 0m));
        f.CuotaIva = 0m;
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4720121" && a.Debe.Valor == 21m);
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4770121" && a.Haber.Valor == 21m);
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4720104" && a.Debe.Valor == 2m);
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4770104" && a.Haber.Valor == 2m);
        Assert.Equal(23m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT CuotaDevengadaAutorrepercutidaTotal FROM IVASoportado WHERE IdAsiento = ?", r.Valor.IdAsiento))));
    }

    [Fact]
    public async Task Con_una_actividad_sin_iva_deducible_el_iva_va_a_su_472_y_el_libro_no_lo_deduce()
    {
        await EmpresaAsync();
        var (_, hijo) = await CentrosConActividadAsync("4726", 0);
        var (f, _) = await FacturaAsync();
        f.IdCentroCoste = hijo;
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4726021" && a.Debe.Valor == 21m);
        Assert.Equal(150m, asiento.Apuntes.Where(a => a.CodigoCuenta == "6290000").Sum(a => a.Debe.Valor));
        Assert.Equal(0m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT CuotaDeducibleTotal FROM IVASoportado WHERE IdAsiento = ?", r.Valor.IdAsiento))));
        Assert.Equal(26m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT CuotaSoportadaTotal FROM IVASoportado WHERE IdAsiento = ?", r.Valor.IdAsiento))));
    }

    /// <summary>
    /// Cambio de deducción desde una fecha (contabilidad/procesos/cambio-deduccion-actividad): la actividad no deducible pasa a
    /// deducir al 100 % desde <paramref name="desde"/>; manda la fecha de la factura (10/07/2026).
    /// </summary>
    [Theory]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public async Task Con_un_cambio_de_deduccion_manda_la_fecha_de_la_factura(int desde, bool deduce)
    {
        await EmpresaAsync();
        var (_, hijo) = await CentrosConActividadAsync("4726", 0);
        var idActividad = await Contar("SELECT MAX(IdActividad) FROM Actividades");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO ActividadesDeduccion (IdActividad, FechaDesde, Deducible) VALUES (?, ?, ?)",
            idActividad, new DateTime(2026, 7, desde), (byte)2));
        var (f, _) = await FacturaAsync();
        f.IdCentroCoste = hijo;
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        // El asiento es el mismo (IVA en su 472); el cambio de deducción solo decide si el libro lo deduce.
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4726021" && a.Debe.Valor == 21m);
        Assert.Equal(150m, asiento.Apuntes.Where(a => a.CodigoCuenta == "6290000").Sum(a => a.Debe.Valor));
        Assert.Equal(deduce ? 26m : 0m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT CuotaDeducibleTotal FROM IVASoportado WHERE IdAsiento = ?", r.Valor.IdAsiento))));
    }

    [Fact]
    public async Task La_propuesta_es_el_asiento_que_se_exportaria_sin_grabar_nada()
    {
        await EmpresaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaRedondeoGastos = ? WHERE IdSociedadEjercicio = 9001", "6590000"));
        var (f, _) = await FacturaAsync(total: 176.02m);
        var servicio = Servicio();
        var asientosAntes = await Contar("SELECT COUNT(*) FROM Asientos");

        var (propuesta, mensaje) = await servicio.ProponerAsync(f);
        Assert.NotNull(propuesta);
        Assert.Equal(new DateTime(2026, 7, 10), propuesta!.Fecha);
        Assert.Equal(propuesta.Apuntes.Sum(a => a.Debe), propuesta.Apuntes.Sum(a => a.Haber));
        Assert.Contains(propuesta.Apuntes, a => a.Cuenta == "6590000" && a.NombreCuenta!.Contains("se creará"));
        Assert.Contains("proveedor (400) o acreedor (410)", mensaje);
        Assert.Contains("6590000", mensaje);
        Assert.Equal(asientosAntes, await Contar("SELECT COUNT(*) FROM Asientos"));
        Assert.False((await new CatalogoCuentasAccess(Bd).ResolverAsync(_ctx, "6590000")).EsCorrecto);
        Assert.False((await RecargarAsync(f.IdRegistro)).Contabilizada);

        var r = await servicio.ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        var exportado = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        Assert.Equal(propuesta.Apuntes.Select(a => (a.Cuenta, a.Debe, a.Haber)), exportado.Apuntes.Select(a => (a.CodigoCuenta, a.Debe.Valor, a.Haber.Valor)));
    }

    [Fact]
    public async Task Sin_lo_necesario_para_exportar_la_propuesta_dice_que_falta()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        f.CuentaGasto = null;
        var (propuesta, mensaje) = await Servicio().ProponerAsync(f);
        Assert.Null(propuesta);
        Assert.Contains("cuenta de gasto", mensaje);
    }

    [Fact]
    public async Task Pasar_a_proveedor_crea_la_400_y_exporta_con_ella()
    {
        await EmpresaAsync();
        var (f, prov) = await FacturaAsync();
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: true));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("4000001", r.Valor.CuentaProveedor);
        var cuentas = new CatalogoCuentasAccess(Bd);
        var roles = await new ServicioRoles(Bd, cuentas).CuentasAsync(prov.IdTercero, _ctx);
        Assert.Equal("4000001", roles.Proveedor!.Codigo);
        Assert.Null(roles.Acreedor);
        Assert.Equal("4000001", (await RecargarAsync(f.IdRegistro)).CuentaContableProveedor);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Apuntes WHERE CuentaContable = '4000001' AND IdAsiento = ?", r.Valor.IdAsiento));
        // Sin apuntes, la 410 ha cambiado de código: no queda una subcuenta 410 sin usar ni su código reservado.
        Assert.False((await cuentas.ResolverAsync(_ctx, prov.Cuenta)).EsCorrecto);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM CodigosContablesReservados WHERE Codigo = ?", prov.Cuenta));
        Assert.Equal((await cuentas.ResolverAsync(_ctx, "4000001")).Valor.IdIdentidadContable, roles.Proveedor.IdIdentidadContable);
    }

    [Fact]
    public async Task Una_cuenta_de_los_parametros_que_no_existe_se_crea_al_exportar()
    {
        await EmpresaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaRedondeoGastos = ? WHERE IdSociedadEjercicio = 9001", "6590000"));
        var (f, _) = await FacturaAsync(total: 176.02m);
        var servicio = Servicio();
        Assert.True((await servicio.ComprobarAsync(f, new OpcionesExportacion(EsProveedor: false))).Lista);
        var r = await servicio.ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Contains("6590000", r.Valor.Aviso);
        var creada = await new CatalogoCuentasAccess(Bd).ResolverAsync(_ctx, "6590000");
        Assert.True(creada.EsCorrecto);
        Assert.Equal("Diferencias de redondeo (gastos)", creada.Valor.Nombre);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Apuntes WHERE CuentaContable = '6590000' AND IdAsiento = ?", r.Valor.IdAsiento));
    }

    [Fact]
    public async Task En_el_trimestre_activo_reexportar_regenera_y_deshacer_borra_asiento_y_libro()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        var servicio = Servicio();
        var primera = await servicio.ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(primera.EsCorrecto);

        var g = await RecargarAsync(f.IdRegistro);
        g.Concepto = "Concepto cambiado";
        var r = await servicio.ExportarAsync(g, _actor, guardarCambios: true);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Null(r.Valor.IdContraAsiento);
        // Se modifica el mismo asiento: conserva su número.
        Assert.Equal(primera.Valor.IdAsiento, r.Valor.IdAsiento);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = 'compras/factura-compra'"));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM IVASoportado"));
        var h = await RecargarAsync(f.IdRegistro);
        Assert.Equal(("Concepto cambiado", r.Valor.IdAsiento), (h.Concepto, h.IdAsientoContable));

        var d = await servicio.DeshacerAsync(h, _actor);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = 'compras/factura-compra'"));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM IVASoportado"));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM DesglosesIVASoportado"));
        var i = await RecargarAsync(f.IdRegistro);
        Assert.False(i.Contabilizada);
        Assert.Null(i.IdAsientoContable);
    }

    [Fact]
    public async Task De_un_trimestre_cerrado_se_hace_contra_asiento_y_reexportar_otra_vez_modifica_esos_dos()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        var original = (await RecargarAsync(f.IdRegistro)).IdAsientoContable!.Value;

        // Se cierra el tercer trimestre: el asiento original ya no se toca.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9001"));
        _reloj = new RelojFijo(new DateTime(2026, 10, 15, 9, 0, 0));
        var servicio = Servicio();
        var g = await RecargarAsync(f.IdRegistro);
        Assert.True(await servicio.TrimestreCerradoAsync(g));
        g.Concepto = "Corregida en el cuarto";
        var r = await servicio.ExportarAsync(g, _actor, guardarCambios: true);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.NotNull(r.Valor.IdContraAsiento);
        Assert.NotNull(await new MotorAsientosAccess(Bd).ObtenerAsync(original));
        Assert.Equal(3, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = 'compras/factura-compra'"));
        Assert.Equal(-176m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT ImporteTotalFactura FROM IVASoportado WHERE IdAsiento = ?", r.Valor.IdContraAsiento))));
        // El contra-asiento y el nuevo van al día 1 del trimestre activo (la factura es del 10/07) y su IVA, al cuarto.
        Assert.Equal(new DateTime(2026, 10, 1), (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdContraAsiento!.Value))!.FechaContable);
        Assert.Equal(new DateTime(2026, 10, 1), (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!.FechaContable);
        Assert.Equal(4, await Contar("SELECT p.Numero FROM IVASoportado AS i INNER JOIN PeriodosIVA AS p ON i.IdPeriodoIVA = p.IdPeriodoIVA WHERE i.IdAsiento = ?", r.Valor.IdContraAsiento));

        // Re-exportar de nuevo en el cuarto trimestre regenera el contra-asiento y el asiento nuevo, sin añadir más.
        var h = await RecargarAsync(f.IdRegistro);
        h.Concepto = "Otra vez";
        var otra = await servicio.ExportarAsync(h, _actor, guardarCambios: true);
        Assert.True(otra.EsCorrecto, otra.Error?.ToString());
        Assert.Equal((r.Valor.IdContraAsiento, r.Valor.IdAsiento), (otra.Valor.IdContraAsiento, otra.Valor.IdAsiento));
        Assert.Equal(3, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = 'compras/factura-compra'"));
        Assert.Equal(3, await Contar("SELECT COUNT(*) FROM IVASoportado"));

        // Deshacer en el cuarto: quita el asiento nuevo y deja el contra-asiento del original.
        var d = await servicio.DeshacerAsync(await RecargarAsync(f.IdRegistro), _actor);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = 'compras/factura-compra'"));
        Assert.Equal(0m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT SUM(ImporteTotalFactura) FROM IVASoportado"))));
        Assert.False((await RecargarAsync(f.IdRegistro)).Contabilizada);
    }

    [Fact]
    public async Task Corregida_en_su_trimestre_se_rehace_el_asiento_en_el_trimestre_cerrado()
    {
        // revision-incidencias 2026-12-04: cuando el 303 presentado ya la declaraba así, el cambio se queda en su trimestre.
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        var original = (await RecargarAsync(f.IdRegistro)).IdAsientoContable!.Value;
        var fechaOriginal = (await new MotorAsientosAccess(Bd).ObtenerAsync(original))!.FechaContable;
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9001"));
        _reloj = new RelojFijo(new DateTime(2026, 10, 15, 9, 0, 0));
        var servicio = Servicio();
        var g = await RecargarAsync(f.IdRegistro);
        // Sin IVA: una sola base al 0 %.
        g.Desgloses.Clear();
        g.Desgloses.Add(new DesgloseFacturaCompra(1, 0m, 176m, 0m));
        g.BaseImponible = 176m;
        g.CuotaIva = 0m;
        var r = await servicio.ExportarAsync(g, _actor, new OpcionesExportacion(EnSuTrimestre: true), guardarCambios: true);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Contains("3T", r.Valor.Aviso);
        // Se rehace el mismo asiento, con su número y su fecha, sin contra-asiento (propietario 2026-12-04 15:07).
        Assert.Null(r.Valor.IdContraAsiento);
        Assert.Equal(original, r.Valor.IdAsiento);
        var rehecho = (await new MotorAsientosAccess(Bd).ObtenerAsync(original))!;
        Assert.Equal(fechaOriginal, rehecho.FechaContable);
        Assert.DoesNotContain(rehecho.Apuntes, a => a.CodigoCuenta.StartsWith("472", StringComparison.Ordinal));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = 'compras/factura-compra'"));
        // Libro: un registro, en el tercer trimestre y sin cuota.
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM IVASoportado AS i INNER JOIN PeriodosIVA AS p ON i.IdPeriodoIVA = p.IdPeriodoIVA WHERE p.Numero = 3"));
        Assert.Equal(0m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT SUM(CuotaSoportadaTotal) FROM IVASoportado"))));
    }

    [Fact]
    public async Task El_libro_de_iva_va_al_trimestre_de_la_fecha_del_asiento()
    {
        await EmpresaAsync(trimestreActivo: 3);
        _reloj = new RelojFijo(new DateTime(2026, 10, 5, 9, 0, 0));
        var servicio = Servicio();
        async Task<(DateTime Fecha, int Trimestre)> Exportar(DateTime fecha, string letra)
        {
            var (f, _) = await FacturaAsync(md5Letra: letra);
            f.Fecha = fecha;
            var r = await servicio.ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
            Assert.True(r.EsCorrecto, r.Error?.ToString());
            var a = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
            return (a.FechaContable, await Contar("SELECT p.Numero FROM IVASoportado AS i INNER JOIN PeriodosIVA AS p ON i.IdPeriodoIVA = p.IdPeriodoIVA WHERE i.IdAsiento = ?", a.IdAsiento));
        }
        Assert.Equal((new DateTime(2026, 9, 20), 3), await Exportar(new DateTime(2026, 9, 20), "c"));
        Assert.Equal((new DateTime(2026, 10, 3), 4), await Exportar(new DateTime(2026, 10, 3), "d"));
        Assert.Equal((new DateTime(2026, 7, 1), 3), await Exportar(new DateTime(2026, 6, 10), "e"));
    }

    /// <summary>Marca la factura como contabilizada en el ERP, con su asiento (sin libro de IVA), como los datos migrados.</summary>
    /// <summary>
    /// Como las del ERP real: la factura sin IdSociedadEjercicio (solo Sociedad y Ejercicio) ni IdProveedor y, con libro, su registro de
    /// IVA soportado sin IdAsiento.
    /// </summary>
    private async Task<int> ContabilizarEnErpAsync(FacturaCompra f, bool conLibro = false, bool comoContaSol = false)
    {
        var id = await Bd.EnTransaccionAsync(async s =>
        {
            const string asiento = "INSERT INTO Asientos (IdSociedadEjercicio, FechaContable, Descripcion, TipoAsiento, EstadoAsiento, OperadorCreacion, FechaHoraCreacion, TotalDebe, TotalHaber, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";
            const string apunte = "INSERT INTO Apuntes (IdAsiento, Orden, CuentaContable, ImporteDebe, ImporteHaber, TipoApunte, GeneradoAutomaticamente, NumeroDocumento, Documento) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)";
            await s.EjecutarAsync(asiento, 9001, new DateTime(2026, 5, 12), "Emisor Ficticio S.L.", (byte)1, (byte)1, "erp", DateTime.Now, 176m, 176m, 1);
            var a = await s.UltimoIdAsync();
            await s.EjecutarAsync(apunte, a, (short)1, f.CuentaContableProveedor, null, 176m, (byte)0, false, f.NumeroFactura, comoContaSol ? null : f.RutaPdf);
            await s.EjecutarAsync(apunte, a, (short)2, "6290000", 150m, null, (byte)0, false, f.NumeroFactura, null);
            await s.EjecutarAsync(apunte, a, (short)3, "4720021", 26m, null, (byte)0, false, f.NumeroFactura, null);
            await s.EjecutarAsync("UPDATE FacturasCompra SET Exportada = ?, Fecha = ?, IdSociedadEjercicio = Null, IdProveedor = Null WHERE IdRegistro = ?", true, new DateTime(2026, 5, 12), f.IdRegistro);
            if (conLibro)
            {
                var periodo = await ContabilizadorCompras.PeriodoAsync(s, 9001, 2026, 2);
                var tipo = await ContabilizadorCompras.TipoOperacionAsync(s, f);
                await s.EjecutarAsync(
                    "INSERT INTO IVASoportado (IdSociedadEjercicio, IdProveedor, IdAsiento, FechaExpedicion, FechaOperacion, FechaHoraRegistroContable, IdPeriodoIVA, NumeroFactura, " +
                    "NombreProveedor, IdentificacionFiscalProveedor, PaisProveedor, IdTipoOperacion, TipoBienServicio, InversionSujetoPasivo, ImporteTotalFactura, BaseImponibleTotal, " +
                    "CuotaSoportadaTotal, CuotaDevengadaAutorrepercutidaTotal, CuotaDeducibleTotal, IncluidoModelo347, Estado, Descripcion, OperadorCreacion, FechaHoraCreacion) " +
                    "VALUES (?, ?, Null, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    9001, f.IdProveedor, new DateTime(2026, 5, 12), new DateTime(2026, 5, 12), DateTime.Now, periodo, f.NumeroFactura, "Emisor Ficticio S.L.", f.NifProveedor,
                    "ES", tipo, "SERVICIOS", false, 176m, 150m, 26m, 0m, 26m, true, "REGISTRADO", "erp", "erp", DateTime.Now);
                var libro = await s.UltimoIdAsync();
                await s.EjecutarAsync(
                    "INSERT INTO DesglosesIVASoportado (IdIVASoportado, Orden, ClaveRegimen, CalificacionOperacion, CausaExencion, BaseImponible, TipoIVA, CuotaSoportada, " +
                    "CuotaDevengadaAutorrepercutida, PorcentajeDeducible, CuotaDeducible, IdCuentaIVASoportado, IdCuentaIVARepercutido) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    libro, 1, "01", "S1", null, 150m, 21m, 26m, 0m, 100m, 26m, null, null);
            }
            return Resultado<int>.Correcto(a);
        });
        return id.Valor;
    }

    [Fact]
    public async Task Una_del_erp_se_deshace_y_se_reexporta_con_contra_asiento_de_su_asiento_que_no_se_toca()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        var erp = await ContabilizarEnErpAsync(f, conLibro: true);
        var servicio = Servicio();
        var g = await RecargarAsync(f.IdRegistro);
        Assert.Equal((9001, f.IdProveedor), (g.Ejercicio.IdSociedadEjercicio, g.IdProveedor));
        Assert.True(g.ExportadaEnErp);
        Assert.True(await servicio.TrimestreCerradoAsync(g));
        Assert.Equal((erp, true), ((await servicio.EstadoAsync(g.IdRegistro)).IdAsiento, (await servicio.EstadoAsync(g.IdRegistro)).DelErp));

        var d = await servicio.DeshacerAsync(g, _actor);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        var contra = (await new MotorAsientosAccess(Bd).ObtenerAsync(d.Valor.IdContraAsiento!.Value))!;
        Assert.Equal(new DateTime(2026, 7, 1), contra.FechaContable);
        Assert.Equal(176m, contra.Apuntes.Single(a => a.CodigoCuenta == f.CuentaContableProveedor).Debe.Valor);
        Assert.NotNull(await new MotorAsientosAccess(Bd).ObtenerAsync(erp));
        // El registro del ERP (sin IdAsiento) se queda y el contra-asiento lleva su registro negado.
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM IVASoportado WHERE IdAsiento Is Null"));
        Assert.Equal(-176, await Contar($"SELECT ImporteTotalFactura FROM IVASoportado WHERE IdAsiento = {d.Valor.IdContraAsiento}"));
        var h = await RecargarAsync(f.IdRegistro);
        Assert.False(h.Contabilizada);

        // Se vuelve a exportar: el contra-asiento del ERP se queda y se añade el asiento nuevo.
        h.Fecha = new DateTime(2026, 7, 15);
        var r = await servicio.ExportarAsync(h, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(d.Valor.IdContraAsiento, r.Valor.IdContraAsiento);
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = 'compras/factura-compra'"));
        Assert.Equal(3, await Contar("SELECT COUNT(*) FROM IVASoportado"));
        Assert.True((await RecargarAsync(f.IdRegistro)).ExportadaAqui);
    }

    [Fact]
    public async Task Una_del_erp_se_reexporta_sin_deshacer_y_las_notas_se_guardan_sin_tocar_el_asiento()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        var erp = await ContabilizarEnErpAsync(f);
        var g = await RecargarAsync(f.IdRegistro);

        // Notas: se guarda sin re-exportar. Importes: no.
        g.Notas = "Revisada";
        Assert.True((await Bd.EnTransaccionAsync(s => RepositorioFacturasCompra.ActualizarAsync(s, g))).EsCorrecto);
        var h = await RecargarAsync(f.IdRegistro);
        Assert.Equal("Revisada", h.Notas);
        h.IdCentroCoste = 3;
        Assert.Equal("Compras.Contabilizada", (await Bd.EnTransaccionAsync(s => RepositorioFacturasCompra.ActualizarAsync(s, h))).Error!.Codigo);

        var i = await RecargarAsync(f.IdRegistro);
        i.CuentaGasto = "6290000";
        i.Concepto = "Corregida";
        var r = await Servicio().ExportarAsync(i, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.NotNull(r.Valor.IdContraAsiento);
        Assert.Contains("es del ERP", r.Valor.Aviso);
        Assert.NotNull(await new MotorAsientosAccess(Bd).ObtenerAsync(erp));
        Assert.Equal(new DateTime(2026, 7, 1), (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!.FechaContable);
        Assert.Equal(("Corregida", r.Valor.IdAsiento), ((await RecargarAsync(f.IdRegistro)).Concepto, (await RecargarAsync(f.IdRegistro)).IdAsientoContable));
    }

    [Fact]
    public async Task Una_del_erp_sin_enlace_encuentra_su_asiento_de_contasol_por_el_libro_de_iva_y_no_el_del_pago()
    {
        // contabilidad/mayor 2026-12-12 (CONRAD 9789882199): al reimportar ContaSol el asiento se regrabó y la factura perdió
        // IdAsientoContable; los apuntes de ContaSol no llevan Documento, así que se busca el asiento con registro de IVA.
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        var pago = await Bd.EnTransaccionAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO Asientos (IdSociedadEjercicio, FechaContable, Descripcion, TipoAsiento, EstadoAsiento, OperadorCreacion, FechaHoraCreacion, TotalDebe, TotalHaber, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                9001, new DateTime(2026, 5, 2), "Pago", (byte)1, (byte)1, "erp", DateTime.Now, 176m, 176m, 1);
            var a = await s.UltimoIdAsync();
            const string apunte = "INSERT INTO Apuntes (IdAsiento, Orden, CuentaContable, ImporteDebe, ImporteHaber, TipoApunte, GeneradoAutomaticamente, NumeroDocumento, Documento) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)";
            await s.EjecutarAsync(apunte, a, (short)1, f.CuentaContableProveedor, 176m, null, (byte)0, false, f.NumeroFactura, null);
            await s.EjecutarAsync(apunte, a, (short)2, "5720000", null, 176m, (byte)0, false, f.NumeroFactura, null);
            return Resultado<int>.Correcto(a);
        });
        var erp = await ContabilizarEnErpAsync(f, conLibro: true, comoContaSol: true);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE IVASoportado SET IdAsiento = ? WHERE IdAsiento Is Null", erp));
        Assert.True(erp > pago.Valor);

        var estado = await Servicio().EstadoAsync(f.IdRegistro);
        Assert.Equal((erp, true), (estado.IdAsiento, estado.DelErp));
        var g = await RecargarAsync(f.IdRegistro);
        Assert.Null(g.IdAsientoContable);
        Assert.Equal(erp, (await Bd.EjecutarAsync(s => RepositorioFacturasCompra.AsientoErpAsync(s, 9001, f.NumeroFactura, f.CuentaContableProveedor)))!.IdAsiento);
    }

    [Fact]
    public async Task Una_del_erp_enlazada_con_su_asiento_de_contasol_se_reexporta_con_contra_asiento()
    {
        // revision-incidencias 2026-12-04 (Amazon, asiento 11375): la factura del ERP con IdAsientoContable de un asiento importado.
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        var erp = await ContabilizarEnErpAsync(f, conLibro: true);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET IdAsientoContable = ? WHERE IdRegistro = ?", erp, f.IdRegistro));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE IVASoportado SET IdAsiento = ? WHERE IdAsiento Is Null", erp));
        var servicio = Servicio();
        var g = await RecargarAsync(f.IdRegistro);
        Assert.Equal((erp, true), ((await servicio.EstadoAsync(g.IdRegistro)).IdAsiento, (await servicio.EstadoAsync(g.IdRegistro)).DelErp));
        Assert.True(await servicio.TrimestreCerradoAsync(g));

        // Re-exportar sin más: contra-asiento en el trimestre activo y asiento nuevo; el del ERP no se toca.
        var c = await servicio.ComprobarAsync(g, new OpcionesExportacion(EsProveedor: false));
        Assert.True(c.TrimestreCerrado);

        // Corregida en su trimestre (el 2T, el del asiento del ERP): pasa al lote de la factura y se rehace con su número y su fecha.
        g.Concepto = "Corregida";
        g.Desgloses.Clear();
        g.Desgloses.Add(new DesgloseFacturaCompra(1, 0m, 176m, 0m));
        g.BaseImponible = 176m;
        g.CuotaIva = 0m;
        var r = await servicio.ExportarAsync(g, _actor, new OpcionesExportacion(EsProveedor: false, EnSuTrimestre: true), guardarCambios: true);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal((erp, (int?)null), (r.Valor.IdAsiento!.Value, r.Valor.IdContraAsiento));
        var rehecho = (await new MotorAsientosAccess(Bd).ObtenerAsync(erp))!;
        Assert.Equal(new DateTime(2026, 5, 12), rehecho.FechaContable);
        Assert.Equal(176m, rehecho.Apuntes.Where(a => a.CodigoCuenta == "6290000").Sum(a => a.Debe.Valor));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM IVASoportado"));
        Assert.Equal(0m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT SUM(CuotaSoportadaTotal) FROM IVASoportado"))));
        // Queda como exportada desde Compras, con el mismo asiento, y en un trimestre cerrado.
        var h = await RecargarAsync(f.IdRegistro);
        Assert.Equal((erp, false), ((await servicio.EstadoAsync(h.IdRegistro)).IdAsiento, (await servicio.EstadoAsync(h.IdRegistro)).DelErp));
        Assert.True(await servicio.TrimestreCerradoAsync(h));
    }

    [Fact]
    public async Task Sin_cuenta_de_gasto_o_con_un_tipo_de_iva_sin_cuenta_calculable_no_exporta_nada()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        f.CuentaGasto = null;
        // La cuenta de IVA se calcula (4720 + porcentaje con tres cifras): un tipo con decimales no la tiene.
        f.Desgloses.Add(new DesgloseFacturaCompra(3, 5.5m, 10m, 0.55m));
        f.BaseImponible = 160m;
        f.CuotaIva = 26.55m;
        f.ImporteTotal = 186.55m;
        var c = await Servicio().ComprobarAsync(f);
        Assert.False(c.Lista);
        Assert.Contains(c.Errores, e => e.Mensaje.Contains("cuenta de gasto"));
        Assert.Contains(c.Errores, e => e.Codigo == "Exportar.TipoSinCuenta" && e.Mensaje.Contains("5,5 %"));
        Assert.False((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Asientos"));
    }

    [Fact]
    public async Task Un_tipo_de_iva_que_no_esta_en_el_catalogo_no_se_exporta_ni_crea_su_subcuenta()
    {
        // Telefónica (revision-incidencias 2026-12-09): un desglose al 17 % creaba la 4720017 al exportar.
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 17m, 93.73m, 15.62m));
        (f.BaseImponible, f.CuotaIva, f.ImporteTotal) = (93.73m, 15.62m, 109.35m);
        var c = await Servicio().ComprobarAsync(f);
        Assert.False(c.Lista);
        var error = Assert.Single(c.Errores, e => e.Codigo == "Exportar.TipoNoExiste");
        Assert.Contains("17 %", error.Mensaje);
        Assert.False((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Asientos"));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE Codigo = '4720017'"));

        // Con la parte fuera de base imponible en un tramo al 0 % y el resto al 21 %, sí.
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, 74.38m, 15.62m));
        f.Desgloses.Add(new DesgloseFacturaCompra(2, 0m, 19.35m, 0m));
        Assert.True((await Servicio().ComprobarAsync(f)).Lista);
    }

    [Fact]
    public async Task Hasta_tres_centimos_de_descuadre_se_ajustan_y_mas_pide_motivo()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync(total: 176.02m);
        var servicio = Servicio();
        var r = await servicio.ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Apuntes WHERE CuentaContable = '6690000' AND IdAsiento = ?", r.Valor.IdAsiento));

        var (g, _) = await FacturaAsync(total: 180m, md5Letra: "b");
        Assert.Equal(PreguntaExportacion.MotivoAjuste, (await servicio.ComprobarAsync(g)).Pregunta);
        var conMotivo = await servicio.ExportarAsync(g, _actor, new OpcionesExportacion(MotivoAjuste: "Portes sin desglosar"));
        Assert.True(conMotivo.EsCorrecto, conMotivo.Error?.ToString());
    }

    [Fact]
    public async Task La_propuesta_dice_a_la_vez_todo_lo_que_impide_exportar_y_el_descuadre_con_sus_cifras()
    {
        // compras/pantallas 2026-12-12: sin cuenta de gasto, sin número y con un total que no cuadra, salen las tres cosas.
        await EmpresaAsync();
        var (f, _) = await FacturaAsync(total: 180m);
        f.CuentaGasto = null;
        f.NumeroFactura = "";
        var (asiento, mensaje) = await Servicio().ProponerAsync(f);
        Assert.Null(asiento);
        Assert.NotNull(mensaje);
        var lineas = mensaje!.Split('\n');
        Assert.StartsWith("Aún no se puede exportar", lineas[0], StringComparison.Ordinal);
        Assert.Contains(lineas, l => l.Contains("Falta número", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("Falta la cuenta de gasto", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("base 150,00 + IVA 26,00 = 176,00 €, y el total es 180,00 € (faltan 4,00 €)", StringComparison.Ordinal)
            && l.Contains("motivo del ajuste", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Un_cambio_sin_efecto_fiscal_actualiza_el_asiento_en_su_sitio_aunque_el_trimestre_este_cerrado()
    {
        // compras/pantallas 2026-12-12 (propietario 11:36): el abreviado cambia la descripción de los apuntes, sin contra-asiento.
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        var original = (await RecargarAsync(f.IdRegistro)).IdAsientoContable!.Value;
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9001"));
        _reloj = new RelojFijo(new DateTime(2026, 10, 15, 9, 0, 0));
        var antes = await RecargarAsync(f.IdRegistro);
        var g = antes.Copiar();
        g.ConceptoAbreviado = "Abreviado nuevo";
        Assert.Equal(EfectoCambioCompra.AsientoSinEfectoFiscal, FacturaCompra.Efecto(antes, g));
        var asientos = await Contar("SELECT COUNT(*) FROM Asientos");
        var r = await Servicio().ExportarAsync(g, _actor, new OpcionesExportacion(EnSuTrimestre: true), guardarCambios: true);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Null(r.Valor.IdContraAsiento);
        Assert.Equal(asientos, await Contar("SELECT COUNT(*) FROM Asientos"));
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        Assert.Equal(new DateTime(2026, 7, 10), asiento.FechaContable);
        Assert.Equal(176m, asiento.TotalDebe.Valor);
        Assert.Equal("Abreviado nuevo", (await RecargarAsync(f.IdRegistro)).ConceptoAbreviado);
        Assert.Equal(original, (await RecargarAsync(f.IdRegistro)).IdAsientoContable);
    }

    [Fact]
    public async Task Las_notas_y_la_factura_que_rectifica_de_una_contabilizada_se_guardan_sin_reexportar()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        var (o, _) = await FacturaAsync(md5Letra: "b");
        // Las dos tienen la misma fecha y total: se responde que no es duplicada, como haría el operador.
        var e = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false, NoEsDuplicada: true));
        Assert.True(e.EsCorrecto, e.Error?.ToString());
        var g = (await RecargarAsync(f.IdRegistro)).Copiar();
        g.Notas = "Abono de la b";
        g.IdRegistroFacturaRectificada = o.IdRegistro;
        var r = await Bd.EnTransaccionAsync(s => RepositorioFacturasCompra.ActualizarAsync(s, g));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(o.IdRegistro, (await RecargarAsync(f.IdRegistro)).IdRegistroFacturaRectificada);
    }

    // ---------- posibles duplicadas (compras/factura-compra 2026-12-12) ----------

    [Fact]
    public async Task El_mismo_numero_del_mismo_proveedor_en_el_ejercicio_pide_confirmacion()
    {
        // Propietario 2026-12-12 11:28: un abono con el número de la factura que anula es correcto; se avisa, no se prohíbe.
        await EmpresaAsync();
        var (f, _) = await FacturaAsync(md5Letra: "a");
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        var (g, _) = await FacturaAsync(md5Letra: "b");
        g.NumeroFactura = "FV-A";   // el de la primera, escrito de otra forma
        g.Fecha = new DateTime(2026, 8, 1);
        var c = await Servicio().ComprobarAsync(g, new OpcionesExportacion(EsProveedor: false));
        Assert.True(c.Lista, string.Join(" ", c.Errores.Select(e => e.Mensaje)));
        Assert.Equal(PreguntaExportacion.PosibleDuplicada, c.Pregunta);
        Assert.Contains("FVa", c.Explicacion, StringComparison.Ordinal);
        Assert.Contains("duplicaría el gasto", c.Explicacion, StringComparison.Ordinal);
        var r = await Servicio().ExportarAsync(g, _actor, new OpcionesExportacion(EsProveedor: false, NoEsDuplicada: true));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
    }

    [Fact]
    public async Task La_misma_fecha_y_total_con_otro_numero_pide_confirmacion()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync(md5Letra: "a");
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var (g, _) = await FacturaAsync(total: 176.02m, md5Letra: "b");   // misma fecha, dos céntimos más
        var c = await Servicio().ComprobarAsync(g, new OpcionesExportacion(EsProveedor: false));
        Assert.True(c.Lista, string.Join(" ", c.Errores.Select(e => e.Mensaje)));
        Assert.Equal(PreguntaExportacion.PosibleDuplicada, c.Pregunta);
        Assert.Contains("FVa", c.Explicacion, StringComparison.Ordinal);
        Assert.Equal("Exportar.PosibleDuplicada", (await Servicio().ExportarAsync(g, _actor, new OpcionesExportacion(EsProveedor: false, Masiva: true))).Error!.Codigo);
        var confirmada = await Servicio().ExportarAsync(g, _actor, new OpcionesExportacion(EsProveedor: false, NoEsDuplicada: true));
        Assert.True(confirmada.EsCorrecto, confirmada.Error?.ToString());
    }

    [Fact]
    public async Task El_mismo_numero_en_otro_ejercicio_pide_confirmacion()
    {
        await EmpresaAsync();
        await DatosSinteticos.EjercicioAsync(Bd, 9000, "T01", 2025);
        var (f, _) = await FacturaAsync(md5Letra: "a");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET IdSociedadEjercicio = 9000, Fecha = ? WHERE IdRegistro = ?", new DateTime(2025, 7, 10), f.IdRegistro));
        var (g, _) = await FacturaAsync(md5Letra: "b");   // total que cuadra con su desglose: sin pregunta de ajuste
        g.NumeroFactura = "FVa";
        var c = await Servicio().ComprobarAsync(g, new OpcionesExportacion(EsProveedor: false));
        Assert.True(c.Lista, string.Join(" ", c.Errores.Select(e => e.Mensaje)));
        Assert.Equal(PreguntaExportacion.PosibleDuplicada, c.Pregunta);
        Assert.Contains("ejercicio 2025", c.Explicacion, StringComparison.Ordinal);
        Assert.Equal(PreguntaExportacion.Ninguna, (await Servicio().ComprobarAsync(g, new OpcionesExportacion(EsProveedor: false, NoEsDuplicada: true))).Pregunta);
    }

    // ---------- eliminar una factura registrada por error (compras/pantallas 2026-11-25) ----------

    private sealed class ExtractorVacio : ProConta.Compras.Reconocimiento.IExtractorDocumentoFacturaCompra
    {
        public ProConta.Compras.Reconocimiento.DocumentoFacturaExtraido Extraer(string rutaPdf) => Texto("", rutaPdf);
    }

    private ServicioFacturasCompra Facturas() => new(Bd, new ProConta.Compras.Reconocimiento.ServicioReconocimientoFacturaCompra(new ExtractorVacio()), _reloj);

    private async Task<ComprobacionEliminacion> ComprobarAsync(int id) => (await Facturas().ComprobarEliminarAsync([id])).Single();

    [Fact]
    public async Task Una_sin_exportar_se_elimina_con_su_desglose_y_sus_vinculos_de_documentos()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO Documentos (IdSociedad, Titulo, Estado, Origen, FechaAlta, OperadorAlta) VALUES ('T01', 'Albarán', 'ARCHIVADO', 'MANUAL', ?, 'Pruebas')", _reloj.Ahora));
        var idDoc = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdDocumento) FROM Documentos")));
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO DocumentosVinculos (IdDocumento, TipoEntidad, IdEntidad, Etiqueta, FechaAlta, Operador) VALUES (?, 'FACTURA_COMPRA', ?, 'Factura', ?, 'Pruebas')",
            idDoc, f.IdRegistro, _reloj.Ahora));

        Assert.Equal(ClaseEliminacion.Directa, (await ComprobarAsync(f.IdRegistro)).Clase);
        var r = await Facturas().EliminarAsync(f.IdRegistro);

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.False(r.Valor.PdfEnPapelera);   // el PDF de la prueba no existe
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE IdRegistro = ?", f.IdRegistro));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM DesglosesFacturaCompra WHERE IdRegistro = ?", f.IdRegistro));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM DocumentosVinculos WHERE IdDocumento = ?", idDoc));
        // El documento vinculado se queda: solo se quita su vínculo.
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Documentos WHERE IdDocumento = ?", idDoc));
    }

    [Fact]
    public async Task Exportada_en_el_trimestre_activo_hay_que_deshacer_antes_y_despues_se_elimina_sin_asiento_ni_libro()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        var conta = Servicio();
        Assert.True((await conta.ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);

        Assert.Equal(ClaseEliminacion.DeshacerAntes, (await ComprobarAsync(f.IdRegistro)).Clase);
        // Sin deshacer, el servicio no la elimina.
        var sinDeshacer = await Facturas().EliminarAsync(f.IdRegistro);
        Assert.False(sinDeshacer.EsCorrecto);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE IdRegistro = ?", f.IdRegistro));

        Assert.True((await conta.DeshacerAsync(await RecargarAsync(f.IdRegistro), _actor)).EsCorrecto);
        var r = await Facturas().EliminarAsync(f.IdRegistro);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM FacturasCompra"));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = 'compras/factura-compra'"));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM IVASoportado"));
    }

    [Fact]
    public async Task Con_el_asiento_en_un_trimestre_cerrado_o_con_contra_asiento_no_se_elimina()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9001"));
        _reloj = new RelojFijo(new DateTime(2026, 10, 15, 9, 0, 0));

        var cerrada = await ComprobarAsync(f.IdRegistro);
        Assert.Equal(ClaseEliminacion.Imposible, cerrada.Clase);
        Assert.Contains("trimestre cerrado", cerrada.Motivo);
        Assert.Contains("Deshacer exportación", cerrada.QueHacer);

        // Deshecha con contra-asiento, la contabilidad ya la recoge: sigue sin poder eliminarse.
        Assert.True((await Servicio().DeshacerAsync(await RecargarAsync(f.IdRegistro), _actor)).EsCorrecto);
        Assert.Equal(ClaseEliminacion.Imposible, (await ComprobarAsync(f.IdRegistro)).Clase);
        Assert.False((await Facturas().EliminarAsync(f.IdRegistro)).EsCorrecto);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE IdRegistro = ?", f.IdRegistro));
    }

    [Fact]
    public async Task La_original_de_una_rectificativa_no_se_elimina_aunque_ademas_este_conciliada_con_el_banco()
    {
        await EmpresaAsync();
        var (original, _) = await FacturaAsync();
        var (rectificativa, _) = await FacturaAsync(md5Letra: "b");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET IdRegistroFacturaRectificada = ? WHERE IdRegistro = ?", original.IdRegistro, rectificativa.IdRegistro));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = 77 WHERE IdRegistro = ?", original.IdRegistro));

        // Con otro motivo para quedarse, se dice ese y no se ofrece desenlazar el banco (compras/pantallas 2026-12-20 19:34).
        var c = await ComprobarAsync(original.IdRegistro);
        Assert.Equal(ClaseEliminacion.Imposible, c.Clase);
        Assert.Contains("FVb", c.Motivo);
        Assert.False(c.Desenlazar);
        Assert.False((await Facturas().EliminarAsync(original.IdRegistro, desenlazar: true)).EsCorrecto);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE IdRegistro = ?", original.IdRegistro));
    }

    [Fact]
    public async Task Una_conciliada_con_el_banco_se_elimina_solo_aceptando_desenlazar_el_movimiento()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = 77 WHERE IdRegistro = ?", f.IdRegistro));

        var c = await ComprobarAsync(f.IdRegistro);
        Assert.Equal(ClaseEliminacion.Directa, c.Clase);
        Assert.True(c.Desenlazar);
        Assert.Equal(77, c.LineaN43);
        Assert.Contains("movimiento 77 del banco", c.Movimiento);

        // Sin aceptar el desenlace, no se elimina.
        var sin = await Facturas().EliminarAsync(f.IdRegistro);
        Assert.False(sin.EsCorrecto);
        Assert.Contains("conciliada", sin.Errores[0].Mensaje);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE IdRegistro = ?", f.IdRegistro));

        var r = await Facturas().EliminarAsync(f.IdRegistro, desenlazar: true);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE LineaN43 = 77"));
    }

    // ---------- tipos de factura (compras/factura-compra/tipo-de-operacion 2026-12-09) ----------

    private Task<List<(string Numero, decimal Total, decimal Base, decimal Cuota, bool Isp, bool En347, string? Tipo)>> LibroAsync(int idAsiento) =>
        Bd.EjecutarAsync(async s => (await s.ConsultarAsync(
            "SELECT i.NumeroFactura, i.ImporteTotalFactura, i.BaseImponibleTotal, i.CuotaSoportadaTotal, i.InversionSujetoPasivo, i.IncluidoModelo347, t.Codigo " +
            "FROM IVASoportado AS i LEFT JOIN TiposOperacion AS t ON t.IdTipoOperacion = i.IdTipoOperacion WHERE i.IdAsiento = ? ORDER BY i.IdIVASoportado",
            x => ((x.Texto("NumeroFactura") ?? "").Trim(), x.Decimal("ImporteTotalFactura"), x.Decimal("BaseImponibleTotal"), x.Decimal("CuotaSoportadaTotal"),
                x.Logico("InversionSujetoPasivo"), x.Logico("IncluidoModelo347"), x.Texto("Codigo")?.Trim()), idAsiento)).ToList());

    [Fact]
    public async Task El_despacho_de_aduanas_graba_dos_registros_honorarios_interiores_y_el_dua_como_importacion()
    {
        await EmpresaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TipoIVAGeneral = 21, CuentaIVAImportacion = ? WHERE IdSociedadEjercicio = 9001", "4724021"));
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("4724021", "IVA soportado en importaciones 21 %"), ("6020000", "Compras de otros aprovisionamientos") })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre, EsImputable: true))).EsCorrecto);
        var (f, _) = await FacturaAsync(total: 464.96m);
        f.TipoFactura = TipoFacturaCompra.DespachoAduanas;
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, 80m, 16.80m));
        (f.BaseImponible, f.CuotaIva) = (80m, 16.80m);
        (f.NumeroDua, f.BaseImportacion, f.CuotaImportacion, f.Aranceles, f.CuentaAranceles) = ("26ES00281110123456", 1296m, 272.16m, 96m, "6020000");
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4724021" && a.Debe.Valor == 272.16m);
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "6020000" && a.Debe.Valor == 96m);
        Assert.Contains(asiento.Apuntes, a => a.CodigoCuenta == "4720021" && a.Debe.Valor == 16.80m);
        var libro = await LibroAsync(r.Valor.IdAsiento.Value);
        Assert.Equal(2, libro.Count);
        // Honorarios: interior, total sin lo pagado en la aduana (96,80), al 347. DUA: con su número, base = valor en aduana + aranceles, sin 347.
        Assert.Equal(("FVa", 96.80m, 80m, 16.80m, true, "SOPORTADO_0"), (libro[0].Numero, libro[0].Total, libro[0].Base, libro[0].Cuota, libro[0].En347, libro[0].Tipo));
        Assert.Equal(("26ES00281110123456", 1296m, 272.16m, false, "SOPORTADO_2"), (libro[1].Numero, libro[1].Base, libro[1].Cuota, libro[1].En347, libro[1].Tipo));
    }

    [Fact]
    public async Task Los_servicios_de_fuera_de_la_ue_van_al_libro_como_interior_con_isp_y_al_347()
    {
        await EmpresaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TipoIVAGeneral = 21, CuentaIVAInversionSujetoPasivoSoportado = ?, " +
            "CuentaIVAInversionSujetoPasivoRepercutido = ? WHERE IdSociedadEjercicio = 9001", "4720321", "4770321"));
        var (f, _) = await FacturaAsync(total: 47.62m);
        f.TipoFactura = TipoFacturaCompra.ServiciosFueraUe;
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, 47.62m, 0m));
        (f.BaseImponible, f.CuotaIva) = (47.62m, 0m);
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var l = Assert.Single(await LibroAsync(r.Valor.IdAsiento!.Value));
        Assert.Equal((47.62m, true, true, "SOPORTADO_0"), (l.Base, l.Isp, l.En347, l.Tipo));
    }

    [Fact]
    public async Task Una_factura_de_cero_euros_se_exporta_con_asiento_de_importe_cero_sin_libro_y_se_deshace()
    {
        // La factura final de Obramat que descuenta el pago a cuenta (propietario 2026-12-16): para verla en el Mayor.
        await EmpresaAsync();
        var (f, _) = await FacturaAsync(total: 0m);
        f.BaseImponible = 0m;
        f.CuotaIva = 0m;
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, 0m, 0m));
        var servicio = Servicio();
        var r = await servicio.ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Contains("0 €", r.Valor.Aviso);
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento!.Value))!;
        Assert.Equal(2, asiento.Apuntes.Count);
        Assert.All(asiento.Apuntes, a => Assert.True(a.Debe.EsCero && a.Haber.EsCero));
        Assert.Equal(["4100001", "6290000"], asiento.Apuntes.Select(a => a.CodigoCuenta.Trim()).Order().ToList());
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM IVASoportado"));
        var g = await RecargarAsync(f.IdRegistro);
        Assert.True(g.Contabilizada);
        Assert.Equal(r.Valor.IdAsiento, g.IdAsientoContable);

        var d = await servicio.DeshacerAsync(g, _actor);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = 'compras/factura-compra'"));
        Assert.False((await RecargarAsync(f.IdRegistro)).Contabilizada);
    }

    [Fact]
    public async Task El_ticket_sin_nuestro_nif_no_entra_en_el_libro_de_iva()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        f.TipoFactura = TipoFacturaCompra.Ticket;
        f.LlevaNuestroNif = false;
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Empty(await LibroAsync(r.Valor.IdAsiento!.Value));
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(r.Valor.IdAsiento.Value))!;
        Assert.Equal(176m, asiento.Apuntes.Where(a => a.CodigoCuenta == "6290000").Sum(a => a.Debe.Valor));
    }

    [Fact]
    public async Task Marcada_como_activo_sin_terminar_el_asistente_no_se_exporta_y_dice_que_hacer()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        f.EsActivo = true;
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.False(r.EsCorrecto);
        var e = Assert.Single(r.Errores, x => x.Codigo == "Exportar.ActivoSinAsistente");
        Assert.NotNull(e.Causa);
        Assert.Contains("asistente", e.AccionCorrectora, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task El_349_toma_bien_o_servicio_del_tipo_de_factura_antes_que_de_la_cuenta()
    {
        // Las dos intracomunitarias usan la misma pareja x121 (la de bienes): solo el tipo dice que la 5 es de servicios (clave I) y la 4 de bienes (A).
        await EmpresaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TipoIVAGeneral = 21, CuentaIVAIntracomunitarioSoportadoBienes = ?, " +
            "CuentaIVAIntracomunitarioRepercutidoBienes = ?, CuentaIVAIntracomunitarioSoportadoServicios = ?, CuentaIVAIntracomunitarioRepercutidoServicios = ? " +
            "WHERE IdSociedadEjercicio = 9001", "4720121", "4770121", "4720121", "4770121"));
        async Task ExportarAsync(TipoFacturaCompra tipo, string letra, decimal importe)
        {
            var (f, _) = await FacturaAsync(total: importe, md5Letra: letra);
            f.TipoFactura = tipo;
            f.Desgloses.Clear();
            f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, importe, 0m));
            (f.BaseImponible, f.CuotaIva) = (importe, 0m);
            var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
            Assert.True(r.EsCorrecto, r.Error?.ToString());
        }
        await ExportarAsync(TipoFacturaCompra.IntraServicios, "c", 340m);
        await ExportarAsync(TipoFacturaCompra.IntraBienes, "d", 860m);
        // Un proveedor irlandés sintético (el alta de pruebas es española).
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE IVASoportado SET IdentificacionFiscalProveedor = 'IE1234567T', PaisProveedor = 'IE'"));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Terceros SET NIF = 'IE1234567T'"));
        var d = await new ProConta.Contabilidad.Modelos.Servicio349(Bd, new ProConta.Contabilidad.Presentacion.ServicioTgvi(Bd, new ProConta.Contabilidad.Presentacion.ClienteTgviHttp()), _reloj)
            .CalcularAsync(_ctx, 3);
        Assert.Equal([('A', 860m), ('I', 340m)], d.Operadores.Select(o => (o.Clave, o.Base)));
    }

    /// <summary>
    /// compras/factura-compra 2026-12-16: «Es una factura duplicada, anular asiento» de una factura de un trimestre cerrado hace el contra-asiento
    /// en el trimestre activo, también del IVA, y la deja marcada como duplicada: ya no se puede exportar.
    /// </summary>
    [Fact]
    public async Task Anular_como_duplicada_de_un_trimestre_cerrado_hace_contra_asiento_y_la_marca_duplicada()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        var original = (await RecargarAsync(f.IdRegistro)).IdAsientoContable!.Value;
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9001"));
        _reloj = new RelojFijo(new DateTime(2026, 10, 15, 9, 0, 0));
        var servicio = Servicio();

        var d = await servicio.DeshacerAsync(await RecargarAsync(f.IdRegistro), _actor, comoDuplicada: true);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.NotNull(await new MotorAsientosAccess(Bd).ObtenerAsync(original));
        var contra = (await new MotorAsientosAccess(Bd).ObtenerAsync(d.Valor.IdContraAsiento!.Value))!;
        Assert.Equal(new DateTime(2026, 10, 1), contra.FechaContable);
        Assert.Equal(contra.Apuntes.Sum(a => a.Debe.Valor), contra.Apuntes.Sum(a => a.Haber.Valor));
        Assert.Equal(0m, Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT SUM(ImporteTotalFactura) FROM IVASoportado"))));
        var g = await RecargarAsync(f.IdRegistro);
        Assert.Equal((false, true), (g.Contabilizada, g.Duplicada));
        Assert.False((await servicio.ExportarAsync(g, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
    }

    /// <summary>
    /// compras/factura-compra 2026-12-23: al anular como duplicada una factura conciliada con el banco, el movimiento pasa a la factura buena si es una
    /// sola, cuadra en importe y no está conciliada; la anulada no se puede eliminar y el aviso dice que ya está anulada y no hay que hacer nada.
    /// </summary>
    [Fact]
    public async Task Anular_como_duplicada_pasa_el_movimiento_del_banco_a_la_buena()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        var exportada = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(exportada.EsCorrecto, exportada.Error?.ToString());
        // La buena se da de alta después: con la misma fecha y total, exportar la primera preguntaría si es una duplicada.
        var (buena, _) = await FacturaAsync(md5Letra: "b");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = 77 WHERE IdRegistro = ?", f.IdRegistro));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9001"));
        _reloj = new RelojFijo(new DateTime(2026, 10, 15, 9, 0, 0));

        var d = await Servicio().DeshacerAsync(await RecargarAsync(f.IdRegistro), _actor, comoDuplicada: true, [buena.IdRegistro]);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.Contains("a la factura FVb", d.Valor.Aviso);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE LineaN43 = 77 AND IdRegistro = ?", f.IdRegistro));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE LineaN43 = 77 AND IdRegistro = ?", buena.IdRegistro));

        var c = await ComprobarAsync(f.IdRegistro);
        Assert.Equal(ClaseEliminacion.Imposible, c.Clase);
        Assert.Contains("ya está eliminada", c.Motivo);
        Assert.Contains("No hace falta hacer nada más", c.QueHacer);
        Assert.DoesNotContain("Buscar por importe", c.QueHacer);
    }

    /// <summary>
    /// compras/factura-compra 2026-12-23: sin una factura buena que cuadre con el importe del movimiento, la duplicada se desenlaza del banco; si
    /// una duplicada anulada sigue conciliada (anulada antes de este cambio), el aviso de eliminar dice cómo pasar el movimiento a la buena.
    /// </summary>
    [Fact]
    public async Task Anular_como_duplicada_sin_buena_que_cuadre_desenlaza_el_movimiento()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        var (otra, _) = await FacturaAsync(total: 180m, md5Letra: "b");
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = 77 WHERE IdRegistro = ?", f.IdRegistro));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9001"));
        _reloj = new RelojFijo(new DateTime(2026, 10, 15, 9, 0, 0));

        var d = await Servicio().DeshacerAsync(await RecargarAsync(f.IdRegistro), _actor, comoDuplicada: true, [otra.IdRegistro]);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.Contains("Buscar por importe", d.Valor.Aviso);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE LineaN43 = 77"));

        // Como las anuladas antes de este cambio: sigue conciliada.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = 77 WHERE IdRegistro = ?", f.IdRegistro));
        var c = await ComprobarAsync(f.IdRegistro);
        Assert.Equal(ClaseEliminacion.Imposible, c.Clase);
        Assert.Contains("ya está eliminada", c.Motivo);
        Assert.Contains("movimiento 77 del banco", c.QueHacer);
        Assert.Contains("Buscar por importe", c.QueHacer);
    }

    /// <summary>compras/factura-compra 2026-12-23: marcar como duplicada una sin contabilizar también pasa su movimiento del banco a la buena.</summary>
    [Fact]
    public async Task Marcar_duplicada_sin_contabilizar_pasa_el_movimiento_del_banco_a_la_buena()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        var (buena, _) = await FacturaAsync(md5Letra: "b");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = 77 WHERE IdRegistro = ?", f.IdRegistro));

        var r = await Facturas().MarcarDuplicadaAsync(f.IdRegistro, [buena.IdRegistro]);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Contains("a la factura FVb", r.Valor);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE LineaN43 = 77 AND IdRegistro = ?", buena.IdRegistro));
        Assert.True((await RecargarAsync(f.IdRegistro)).Duplicada);
    }

    /// <summary>compras/factura-compra 2026-12-23: una eliminada que no llegó a la contabilidad se puede eliminar de verdad.</summary>
    [Fact]
    public async Task Eliminada_sin_asiento_se_borra_de_verdad()
    {
        await EmpresaAsync();
        var (f, _) = await FacturaAsync();
        Assert.True((await Facturas().MarcarDuplicadaAsync(f.IdRegistro)).EsCorrecto);

        var c = await ComprobarAsync(f.IdRegistro);
        Assert.Equal((ClaseEliminacion.Directa, false), (c.Clase, c.Marcable));
        Assert.True((await Facturas().EliminarAsync(f.IdRegistro)).EsCorrecto);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE IdRegistro = ?", f.IdRegistro));
    }

    /// <summary>
    /// compras/factura-compra 2026-12-23: la que ya está anulada con un contra-asiento de un trimestre cerrado, sin volver a contabilizar, no se borra
    /// pero se puede marcar como eliminada, que la desenlaza del banco; después el aviso de eliminar dice que ya está eliminada.
    /// </summary>
    [Fact]
    public async Task Anulada_con_contra_asiento_se_marca_como_eliminada_y_se_desenlaza()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9001"));
        _reloj = new RelojFijo(new DateTime(2026, 10, 15, 9, 0, 0));
        var d = await Servicio().DeshacerAsync(await RecargarAsync(f.IdRegistro), _actor);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = 77 WHERE IdRegistro = ?", f.IdRegistro));

        var c = await ComprobarAsync(f.IdRegistro);
        Assert.Equal((ClaseEliminacion.Imposible, true), (c.Clase, c.Marcable));
        Assert.Contains("marcarla como eliminada", c.QueHacer);

        var m = await Facturas().MarcarDuplicadaAsync(f.IdRegistro);
        Assert.True(m.EsCorrecto, m.Error?.ToString());
        Assert.Contains("He quitado el movimiento 77", m.Valor);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM FacturasCompra WHERE LineaN43 = 77"));
        Assert.True((await RecargarAsync(f.IdRegistro)).Duplicada);

        var despues = await ComprobarAsync(f.IdRegistro);
        Assert.Equal((ClaseEliminacion.Imposible, false), (despues.Clase, despues.Marcable));
        Assert.Contains("ya está eliminada", despues.Motivo);
    }

    /// <summary>
    /// informes/informe-gestoria/recibidas-anuladas: la anulada como duplicada en el 4T sale en el listado de recibidas con su base en el 3T
    /// (asiento original) y en negativo en el 4T (anulación), como en el libro de soportado.
    /// </summary>
    [Fact]
    public async Task La_anulada_en_otro_trimestre_sale_en_su_trimestre_y_en_negativo_en_el_de_la_anulacion()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9001"));
        _reloj = new RelojFijo(new DateTime(2026, 10, 15, 9, 0, 0));
        Assert.True((await Servicio().DeshacerAsync(await RecargarAsync(f.IdRegistro), _actor, comoDuplicada: true)).EsCorrecto);

        var filas = await new ListadoRecibidas(Bd).LeerAsync(_ctx, new DateTime(2026, 12, 31));
        var libro = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT a.FechaContable, i.BaseImponibleTotal FROM IVASoportado AS i INNER JOIN Asientos AS a ON a.IdAsiento = i.IdAsiento",
            r => (Trimestre: (r.FechaNula("FechaContable")!.Value.Month - 1) / 3 + 1, Base: r.DecimalNulo("BaseImponibleTotal") ?? 0m)));
        Assert.Equal(2, filas.Count);
        foreach (var q in new[] { 3, 4 })
            Assert.Equal(libro.Where(l => l.Trimestre == q).Sum(l => l.Base), filas.Where(x => x.Trimestre == q).Sum(x => x.BaseLibro));
        Assert.Contains(filas, x => x.Trimestre == 3 && x.BaseLibro > 0m && x.Numero.EndsWith("(anulada como duplicada)", StringComparison.Ordinal));
        Assert.Contains(filas, x => x.Trimestre == 4 && x.BaseLibro < 0m && x.Numero.EndsWith("(anulación)", StringComparison.Ordinal));
    }

    /// <summary>
    /// compras/factura-compra/reexportar-trimestre-liquidado: re-exportar en su trimestre una factura de un trimestre con la liquidación confirmada
    /// avisa solo si cambia alguna cuenta de IVA.
    /// </summary>
    [Fact]
    public async Task Reexportar_en_un_trimestre_liquidado_avisa_si_cambia_la_cuenta_de_IVA()
    {
        await EmpresaAsync(trimestreActivo: 3);
        var (f, _) = await FacturaAsync();
        Assert.True((await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false))).EsCorrecto);
        var g = await RecargarAsync(f.IdRegistro);
        Assert.Null(await Servicio().CambioIvaEnLiquidadoAsync(g));   // sin liquidación
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO LiquidacionesIva (IdSociedadEjercicio, Trimestre, Prorrata, ResultadoCalculado, ImporteLiquidado, Compensado, Ajuste, IdAsiento, Operador, FechaHoraConfirmacion) " +
            "VALUES (9001, 3, 1, 0, 0, 0, 0, ?, 'Pruebas', ?)", g.IdAsientoContable!.Value, new DateTime(2026, 10, 2)));
        Assert.Null(await Servicio().CambioIvaEnLiquidadoAsync(g));   // mismas cuentas
        var iva = Convert.ToString(await Bd.EjecutarAsync(s => s.EscalarAsync(
            "SELECT TOP 1 CuentaContable FROM Apuntes WHERE IdAsiento = ? AND LEFT(CuentaContable, 3) = '472'", g.IdAsientoContable!.Value)))!.Trim();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Apuntes SET CuentaContable = '4729999' WHERE IdAsiento = ? AND CuentaContable = ?", g.IdAsientoContable!.Value, iva));
        var aviso = await Servicio().CambioIvaEnLiquidadoAsync(g);
        Assert.NotNull(aviso);
        Assert.Contains("4729999", aviso, StringComparison.Ordinal);
        Assert.Contains(iva, aviso, StringComparison.Ordinal);
        Assert.Contains("3T", aviso, StringComparison.Ordinal);
    }

    [Fact]
    public void ExplicarCambioIva_no_dice_nada_si_las_cuentas_de_IVA_no_cambian()
    {
        Assert.Null(ContabilizadorCompras.ExplicarCambioIva([("4720021", 21m), ("6000000", 100m)], [("4720021", 21m), ("6220003", 100m)], 1));
        Assert.NotNull(ContabilizadorCompras.ExplicarCambioIva([("4720021", 21m)], [("4726021", 21m)], 1));
    }
}
