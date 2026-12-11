using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Plantillas;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.FacturasPendientes;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Facturas pendientes desde el banco (compras/facturas-pendientes-desde-banco) contra una copia de pruebas con datos inventados: qué cargos entran,
/// cómo se clasifican, reglas aprendidas, marcas de línea y «Enlazar con la factura encontrada». Nada de esto genera asientos.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Norma43")]
public sealed class FacturasPendientesBancoAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private readonly Dictionary<string, int> _identidades = [];

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ServicioFacturasPendientesBanco Servicio => new(Bd);

    private Task<int> ContarAsync(string sql, params object?[] p) => Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(sql, p), CultureInfo.InvariantCulture));

    /// <summary>
    /// Sociedad T01 con un banco, un acreedor inventado (NIF A00000002, 4100001) con una factura antigua y otra de 50 € sin enlazar, y un extracto con
    /// un recibo SEPA suyo, una transferencia de 50 € a él, un pago a la AEAT, una compra con tarjeta en una tienda desconocida y un abono.
    /// Devuelve los Id de las líneas en ese orden.
    /// </summary>
    private async Task<int[]> PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var catalogo = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[] { ("5720001", "Banco uno ficticio"), ("4100001", "Suministros ficticios"), ("6280001", "Suministros") })
        {
            var c = await catalogo.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, EntidadOriginal, Oficina, Cuenta, Divisa, Nombre, Activa) VALUES (?, ?, ?, ?, ?, ?, ?)",
                "T01", "0049", "1500", "0012345678", "EUR", "Banco uno ficticio", true);
            var id = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, FechaDesde) VALUES (?, ?, ?)",
                id, _identidades["5720001"], new DateTime(2000, 1, 1));

            await s.EjecutarAsync("INSERT INTO Terceros (Nombre, NIF, Email, Activo, Version) VALUES (?, ?, ?, ?, ?)", "SUMINISTROS FICTICIOS SAU", "A00000002", "facturas@ficticio.es", true, 0);
            var tercero = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO Proveedores (IdTercero, Activo) VALUES (?, ?)", tercero, true);
            var proveedor = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO CuentasProveedoresSociedad (IdProveedor, IdSociedad, Clase, IdIdentidadContable) VALUES (?, ?, ?, ?)",
                proveedor, "T01", "ACREEDOR", _identidades["4100001"]);
            foreach (var (numero, fecha, importe) in new[] { ("F-ANTIGUA", new DateTime(2026, 1, 15), 80m), ("F-50", new DateTime(2026, 3, 8), 50m) })
                await s.EjecutarAsync(
                    "INSERT INTO FacturasCompra (Sociedad, Ejercicio, IdSociedadEjercicio, IdProveedor, CuentaContableProveedor, NumeroFactura, Fecha, ImporteTotal, Carpeta, NIF, MD5, Pagada, Exportada, Duplicada, InversionSujetoPasivo) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    "T01", "2026", 9001, proveedor, "4100001", numero, fecha, importe, "Ficticio", "A00000002", numero, false, false, false, false);
            return 0;
        });
        var movs = new[]
        {
            new Mov(new DateTime(2026, 3, 10), 87.12m, true, "COR SUMINISTROS FICTICIOS SAU ES12000A00000002 FACTURA FE26000012345", Comun: "03"),
            new Mov(new DateTime(2026, 3, 11), 50m, true, "TRANSFERENCIA A FAVOR DE SUMINISTROS FICTICIOS SAU", Comun: "04"),
            new Mov(new DateTime(2026, 3, 12), 300m, true, "B00000001/303/0025/4T/ Pagos A.E.A.T IMPOSTOS AEAT", Comun: "17"),
            new Mov(new DateTime(2026, 3, 13), 40m, true, "COMPRA TIENDA INVENTADA, BARCELONA, TARJ. :*123456", Comun: "12"),
            new Mov(new DateTime(2026, 3, 14), 120m, false, "TRANSFERENCIA DE CLIENTE FICTICIO", Comun: "04"),
        };
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", movs.Min(m => m.Fecha), movs.Max(m => m.Fecha), 1000m, "EMPRESA FICTICIA", movs).Bytes();
        var r = await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, "uno.n43", null, _actor);
        Assert.Equal(VeredictoImportacion.Importable, r.Veredicto);
        return (await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdLineaExtractoBancario FROM LineasExtractoBancario ORDER BY OrdinalMovimiento", f => f.Entero("IdLineaExtractoBancario")))).ToArray();
    }

    private async Task<Dictionary<int, FacturaPendienteBanco>> ListarAsync() => (await Servicio.ListarAsync("T01", 2026)).ToDictionary(f => f.Linea.Id);

    [Fact]
    public async Task Entran_solo_los_cargos_y_se_clasifican_por_sus_pistas_sin_escribir_nada()
    {
        var ids = await PrepararAsync();
        var lista = await ListarAsync();

        Assert.Equal(4, lista.Count);
        Assert.DoesNotContain(ids[4], lista.Keys);

        var recibo = lista[ids[0]];
        Assert.Equal(SituacionFacturaBanco.FaltaFactura, recibo.Situacion);
        Assert.Equal("SUMINISTROS FICTICIOS SAU", recibo.Tercero?.Tercero.Nombre);
        Assert.True(recibo.Tercero?.PorNif);
        Assert.Equal("facturas@ficticio.es", recibo.Tercero?.Tercero.Email);
        Assert.Equal("F-50", recibo.Ultima?.Numero);
        Assert.False(recibo.En555);

        var transferencia = lista[ids[1]];
        Assert.Equal(SituacionFacturaBanco.FacturaEncontrada, transferencia.Situacion);
        Assert.Equal("F-50", transferencia.Encontrada?.Numero);

        Assert.Equal(SituacionFacturaBanco.NoNecesita, lista[ids[2]].Situacion);
        Assert.Equal(SituacionFacturaBanco.Probable, lista[ids[3]].Situacion);
        Assert.Null(lista[ids[3]].Tercero);

        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM Asientos"));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM EmisoresSinFacturaN43"));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM MarcasFacturaLineaN43"));
    }

    [Fact]
    public async Task La_regla_del_emisor_la_quita_volver_a_esperar_la_marca_y_quitar_la_regla_la_devuelve()
    {
        var ids = await PrepararAsync();
        var recibo = (await ListarAsync())[ids[0]];
        Assert.Equal((TipoPatronEmisor.Nif, "A00000002"), recibo.PatronRegla);

        var g = await Servicio.GuardarReglaAsync("T01", TipoPatronEmisor.Nif, "A00000002", "Otro", _actor);
        Assert.True(g.EsCorrecto, g.Error?.ToString());
        // Repetirla no duplica: cambia el motivo.
        Assert.Equal(g.Valor, (await Servicio.GuardarReglaAsync("T01", TipoPatronEmisor.Nif, "a00000002", "Préstamo", _actor)).Valor);
        var regla = Assert.Single(await Servicio.ReglasAsync("T01"));
        Assert.Equal(("Préstamo", "Pruebas"), (regla.Motivo, regla.Operador));

        recibo = (await ListarAsync())[ids[0]];
        Assert.Equal(SituacionFacturaBanco.NoNecesita, recibo.Situacion);
        Assert.NotNull(recibo.Regla);

        // «Volver a esperar factura» con regla: marca la línea como que sí espera, y la marca manda.
        Assert.Equal(1, await Servicio.VolverAEsperarAsync([recibo], _actor));
        recibo = (await ListarAsync())[ids[0]];
        Assert.Equal(SituacionFacturaBanco.FaltaFactura, recibo.Situacion);
        Assert.True(recibo.Marca?.NecesitaFactura);

        Assert.Equal(1, await Servicio.QuitarReglaAsync("T01", regla.Id));
        Assert.Equal(1, await Servicio.QuitarMarcaAsync([ids[0]]));
        Assert.Equal(SituacionFacturaBanco.FaltaFactura, (await ListarAsync())[ids[0]].Situacion);
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM Asientos"));
    }

    [Fact]
    public async Task La_marca_de_no_necesita_vale_solo_para_esa_linea_y_se_deshace()
    {
        var ids = await PrepararAsync();
        Assert.Equal(1, await Servicio.MarcarAsync([ids[3]], false, "Comisión bancaria", _actor));
        var lista = await ListarAsync();
        Assert.Equal(SituacionFacturaBanco.NoNecesita, lista[ids[3]].Situacion);
        Assert.Equal("Comisión bancaria", lista[ids[3]].Marca?.Motivo);
        Assert.Equal(SituacionFacturaBanco.FaltaFactura, lista[ids[0]].Situacion);

        // Marcar otra vez sustituye la marca, no la duplica.
        await Servicio.MarcarAsync([ids[3]], false, "Otro", _actor);
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) FROM MarcasFacturaLineaN43"));

        Assert.Equal(1, await Servicio.VolverAEsperarAsync([(await ListarAsync())[ids[3]]], _actor));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM MarcasFacturaLineaN43"));
        Assert.Equal(SituacionFacturaBanco.Probable, (await ListarAsync())[ids[3]].Situacion);
    }

    [Fact]
    public async Task Una_regla_de_texto_demasiado_corta_se_rechaza_con_que_hacer()
    {
        await PrepararAsync();
        var r = await Servicio.GuardarReglaAsync("T01", TipoPatronEmisor.Texto, " a ", "Otro", _actor);
        Assert.False(r.EsCorrecto);
        Assert.Equal("FacturasBanco.PatronCorto", r.Error!.Codigo);
        Assert.NotNull(r.Error.AccionCorrectora);
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM EmisoresSinFacturaN43"));
    }

    [Fact]
    public async Task Enlazar_la_factura_encontrada_la_saca_de_la_lista_sin_generar_asientos()
    {
        var ids = await PrepararAsync();
        var transferencia = (await ListarAsync())[ids[1]];
        var r = await Servicio.EnlazarAsync("T01", ids[1], transferencia.Encontrada!.IdRegistro, _actor);
        Assert.Empty(r.Rechazadas);
        Assert.Equal(1, r.Enlazadas);
        Assert.Equal(ids[1], await ContarAsync("SELECT LineaN43 FROM FacturasCompra WHERE NumeroFactura = ?", "F-50"));
        Assert.DoesNotContain(ids[1], (await ListarAsync()).Keys);
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM Asientos"));
    }

    /// <summary>Asigna la línea a la subcuenta del acreedor y la contabiliza (asiento 572 → 4100001), como hacen las reglas de asignación automática.</summary>
    private async Task PagarAlAcreedorAsync(int idLinea)
    {
        Assert.Empty((await new ServicioLineasN43(Bd).AsignarCuentaAsync("T01", [idLinea], _identidades["4100001"], _actor)).Rechazadas);
        var conciliacion = new ServicioConciliacionN43(Bd, new MotorAsientosAccess(Bd), new ServicioPlantillasAsiento(Bd));
        Assert.Empty((await conciliacion.ContabilizarLineasAsync("T01", [idLinea], _actor)).Rechazadas);
    }

    [Fact]
    public async Task Un_pago_contabilizado_al_proveedor_sin_casar_entra_y_sale_cuando_su_factura_esta_en_la_subcuenta()
    {
        var ids = await PrepararAsync();
        await PagarAlAcreedorAsync(ids[0]);
        var asientos = await ContarAsync("SELECT COUNT(*) FROM Asientos");

        // Sin ninguna factura en la 4100001, el recibo pagado al acreedor sigue esperando factura.
        var recibo = (await ListarAsync())[ids[0]];
        Assert.Equal(SituacionContableBanco.EnProveedor, recibo.SituacionContable);
        Assert.Equal("4100001", recibo.Pago?.Subcuenta);
        Assert.Equal(SituacionFacturaBanco.FaltaFactura, recibo.Situacion);
        Assert.Equal("SUMINISTROS FICTICIOS SAU", recibo.Tercero?.Tercero.Nombre);
        Assert.Contains(recibo.Clasificacion.Pistas, p => p.Puntos == ClasificadorFacturasBanco.PuntosPagoSinFacturas);
        Assert.Equal(asientos, await ContarAsync("SELECT COUNT(*) FROM Asientos"));

        // Con la factura contabilizada en la subcuenta, la numeración la casaría con el pago (el texto trae su número): sale de la lista sin grabar nada.
        var a = new Asiento(_ctx, new DateTime(2026, 3, 9), "Fact: FE26000012345");
        var haber = Apunte.AlHaber("4100001", 87.12m, "Fact: FE26000012345");
        haber.NumeroDocumento = "FE26000012345";
        a.Apuntes.AddRange([Apunte.AlDebe("6280001", 87.12m, "Suministros"), haber]);
        var g = await new MotorAsientosAccess(Bd).GuardarManualAsync(a, _actor);
        Assert.True(g.EsCorrecto, string.Join(" | ", g.Errores));
        Assert.DoesNotContain(ids[0], (await ListarAsync()).Keys);
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM Apuntes WHERE CuentaContable = ? AND NumeroDocumento = ? AND ImporteDebe > 0", "4100001", "FE26000012345"));
    }
}
