using System.Globalization;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>Reglas del árbol de centros de coste sin BD (contabilidad/centros-coste/mantenimiento 2026-11-30 10:16).</summary>
[Trait("Area", "Contabilidad")]
public class ArbolCentrosCosteTests
{
    private static CentroCosteFicha C(int id, int? padre, string codigo, string nombre = "Centro", bool activo = true) =>
        new(id, "T01", padre, codigo, nombre, true, activo, 0, "", null, UsoCentroCoste.Ninguno);

    // Árbol sintético: 4 Inversiones › 43 Banco Norte › 431 Depósito; 4 › 44 Banco Sur; 5 Bancos (raíz); 1 Estructura › LaCaixa.
    private static readonly IReadOnlyList<CentroCosteFicha> Arbol =
    [
        C(1, null, "4", "Inversiones"), C(2, 1, "43", "Banco Norte"), C(3, 2, "431", "Depósito"), C(4, 1, "44", "Banco Sur"),
        C(5, null, "5", "Bancos"), C(6, null, "1", "Estructura"), C(7, 6, "LaCaixa", "La Caixa"), C(8, 6, "10", "Diez"), C(9, 6, "2", "Dos"),
    ];

    [Fact]
    public void LosHermanosSeOrdenanPorCodigoEnOrdenNatural()
    {
        var pos = ArbolCentrosCoste.Calcular(Arbol.Select(c => new NodoCentro(c.IdCentroCoste, c.IdCentroCostePadre, c.Codigo)));
        // Bajo «1»: 2, 10 y LaCaixa (las cifras por su valor y antes que las letras).
        Assert.Equal(["0001/0001", "0001/0002", "0001/0003"], new[] { 9, 8, 7 }.Select(id => pos[id].RutaOrden));
        Assert.Equal((short)2, pos[8].Orden);
        Assert.Equal("4/43/431", pos[3].RutaJerarquica);
        Assert.Equal(3, pos[3].Nivel);
        Assert.Equal(1, pos[3].IdRaiz);
        Assert.True(ArbolCentrosCoste.CompararCodigos("9", "10") < 0);
        Assert.True(ArbolCentrosCoste.CompararCodigos("10", "LaCaixa") < 0);
    }

    [Fact]
    public void ElCodigoPropuestoEsElSiguienteLibreConElPrefijoDelPadre()
    {
        Assert.Equal("51", ArbolCentrosCoste.SiguienteLibre(Arbol.Select(c => c.Codigo), "5"));
        Assert.Equal("3", ArbolCentrosCoste.SiguienteLibre(Arbol.Select(c => c.Codigo), null));
        Assert.Equal("41", ArbolCentrosCoste.SiguienteLibre(Arbol.Select(c => c.Codigo), "4"));
    }

    [Fact]
    public void MoverConRecodificacionCambiaElPrefijoDeTodaLaRama()
    {
        var plan = ArbolCentrosCoste.PlanificarMovimiento(Arbol, [2], 5, recodificar: true);
        Assert.True(plan.EsCorrecto, plan.Error?.ToString());
        Assert.Equal([2], plan.Valor.Movidos);
        Assert.Equal(["43 → 51 (5/51)", "431 → 511 (5/51/511)"], plan.Valor.Centros.Select(c => $"{c.CodigoAntes} → {c.CodigoDespues} ({c.RutaDespues})"));
        Assert.Equal("4/43/431", plan.Valor.Centros[1].RutaAntes);
    }

    [Fact]
    public void MoverSinRecodificarConservaLosCodigosYUnCodigoAjenoAlPrefijoNoCambia()
    {
        var sin = ArbolCentrosCoste.PlanificarMovimiento(Arbol, [2], 5, recodificar: false).Valor;
        Assert.All(sin.Centros, c => Assert.False(c.CambiaCodigo));
        Assert.Equal("5/43/431", sin.Centros[1].RutaDespues);
        // LaCaixa no empieza por el código de su padre: si se mueve «1» con su rama, LaCaixa conserva el suyo.
        var rama = ArbolCentrosCoste.PlanificarMovimiento(Arbol, [6], 5, recodificar: true).Valor;
        Assert.Equal("LaCaixa", rama.CodigosNuevos[7]);
        Assert.Equal("510", rama.CodigosNuevos[8]);
    }

    [Fact]
    public void NoSeMueveDentroDeSuRamaNiBajoUnCentroDeBaja()
    {
        Assert.Equal("CentrosCoste.PadreEnLaRama", ArbolCentrosCoste.PlanificarMovimiento(Arbol, [1], 3, true).Error!.Codigo);
        Assert.Equal("CentrosCoste.PadreEnLaRama", ArbolCentrosCoste.PlanificarMovimiento(Arbol, [2], 2, true).Error!.Codigo);
        var conBaja = Arbol.Select(c => c.IdCentroCoste == 5 ? c with { EstaActivo = false } : c).ToList();
        var e = ArbolCentrosCoste.PlanificarMovimiento(conBaja, [2], 5, true).Error!;
        Assert.Equal("CentrosCoste.PadreDeBaja", e.Codigo);
        Assert.Contains("Reactiva", e.AccionCorrectora);
    }

    [Fact]
    public void UnHijoElegidoJuntoConSuPadreSeMueveConElYSinChoques()
    {
        var plan = ArbolCentrosCoste.PlanificarMovimiento(Arbol, [3, 2], null, true).Valor;
        Assert.Equal([2], plan.Movidos);
        Assert.Equal("3", plan.CodigosNuevos[2]);
        Assert.Equal("31", plan.CodigosNuevos[3]);
    }

    [Fact]
    public void SiElPrimerCodigoLibreEstaOcupadoSeTomaElSiguiente()
    {
        var arbol = Arbol.Append(C(10, 4, "4411", "Sub")).Append(C(13, 5, "51", "Cincuenta y uno")).ToList();
        var plan = ArbolCentrosCoste.PlanificarMovimiento(arbol, [4], 5, true);
        Assert.True(plan.EsCorrecto, plan.Error?.ToString());
        Assert.Equal("52", plan.Valor.CodigosNuevos[4]);
        Assert.Equal("5211", plan.Valor.CodigosNuevos[10]);
    }

    [Fact]
    public void ElChoqueDeUnDescendienteRecodificadoSeExplica()
    {
        var arbol = Arbol.Append(C(10, 2, "4311", "Sub")).Append(C(11, 5, "5111", "Ya existe")).ToList();
        var r = ArbolCentrosCoste.PlanificarMovimiento(arbol, [2], 5, true);
        Assert.False(r.EsCorrecto);
        Assert.Equal("CentrosCoste.RecodificacionRepetida", r.Error!.Codigo);
        Assert.Contains("5111", r.Error.Mensaje);
        Assert.Contains("Ya existe", r.Error.Mensaje);
        Assert.Contains("Desmarca", r.Error.AccionCorrectora);
    }

    [Fact]
    public void ElUsoDiceSiSePuedeEliminarYQueSustituyeLaBaja()
    {
        Assert.False(UsoCentroCoste.Ninguno.Usado);
        var u = new UsoCentroCoste(Apuntes: 1200, Subcuentas: 2, Conceptos: 1, Proveedores: 1, TextosClave: 3);
        Assert.True(u.Usado);
        Assert.Equal(7, u.PorDefecto);
        Assert.Equal("1.200 apuntes, 1 concepto, 2 subcuentas, 1 proveedor, 3 textos clave de compras", MantenimientoCentrosCosteAccess.DescribirUso(u));
        Assert.True(new UsoCentroCoste(ApuntesBorrados: 1).Usado);
    }
}

/// <summary>Operaciones del mantenimiento contra una copia de la BD con datos inventados.</summary>
[Trait("Area", "Contabilidad")]
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class MantenimientoCentrosCosteAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _c2026 = new("T01", 9002, 2026);

    public void Dispose() => _copia.Dispose();

    private MantenimientoCentrosCosteAccess Servicio(bool permiso = true) => new(_copia.Bd(), () => Task.FromResult(permiso));

    private async Task<Dictionary<string, int>> PrepararAsync()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        await DatosSinteticos.SociedadAsync(bd, "T02", "Otra sociedad sintética", "Q1234567D");
        await DatosSinteticos.EjercicioAsync(bd, 9002, "T01", 2026);
        var m = Servicio();
        var ids = new Dictionary<string, int>();
        async Task Alta(string codigo, string nombre, string? padre, bool imputable = true)
        {
            var r = await m.CrearAsync("T01", new AltaCentro(codigo, nombre, padre is null ? null : ids[padre], imputable));
            Assert.True(r.EsCorrecto, r.Error?.ToString());
            ids[codigo] = r.Valor.IdCentroCoste;
        }
        await Alta("4", "Inversiones", null, false);
        await Alta("43", "Banco Norte", "4");
        await Alta("431", "Depósito", "43");
        await Alta("44", "Banco Sur", "4");
        await Alta("1", "Estructura", null, false);
        await Alta("10", "Diez", "1");
        await Alta("2", "Dos", "1");
        return ids;
    }

    private async Task<Dictionary<string, CentroCosteFicha>> LeerAsync() =>
        (await Servicio().ListarFichasAsync("T01")).ToDictionary(c => c.Nombre);

    private Task<IReadOnlyList<string>> RutasEnOrdenAsync() => _copia.Bd().EjecutarAsync(s =>
        s.ConsultarAsync("SELECT RutaJerarquica FROM CentrosCoste WHERE IdSociedad = 'T01' ORDER BY RutaOrden", f => f.Texto("RutaJerarquica") ?? ""));

    private async Task<int> ActivoAsync(int centro, bool enUso = true) => await _copia.Bd().EjecutarAsync(async s =>
    {
        var tipo = Convert.ToInt32(await s.EscalarAsync("SELECT IdTipoActivo FROM TiposActivo WHERE Codigo = 'VIVIENDA'"), CultureInfo.InvariantCulture);
        await s.EjecutarAsync(
            "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, FechaBaja, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, DeterioroAcumulado, " +
            "ValorContable, EstadoCalculo, IdCentroCoste, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", tipo, "PISO-" + centro, "Piso sintético", new DateTime(2020, 1, 1), enUso ? null : new DateTime(2025, 1, 1), (byte)1, false, 0m, 0m, 0m, 0m, (byte)0, centro, false, 0);
        return await s.UltimoIdAsync();
    });

    [Fact]
    public async Task ElAltaOrdenaLosHermanosPorCodigoYNoRepiteCodigoEnLaSociedad()
    {
        var ids = await PrepararAsync();
        Assert.Equal(["1", "1/2", "1/10", "4", "4/43", "4/43/431", "4/44"], await RutasEnOrdenAsync());
        // «43» ya existe bajo 4: tampoco vale bajo 1 (el código es único en la sociedad).
        var repetido = await Servicio().CrearAsync("T01", new AltaCentro("43", "Otro", ids["1"]));
        Assert.Equal("CentrosCoste.Repetido", repetido.Error!.Codigo);
        Assert.Contains("Banco Norte", repetido.Error.Mensaje);
        Assert.Contains("11", repetido.Error.AccionCorrectora);
        // En otra sociedad sí.
        Assert.True((await Servicio().CrearAsync("T02", new AltaCentro("43", "Otro", null))).EsCorrecto);
        Assert.Equal("CentrosCoste.SinPermiso", (await Servicio(permiso: false).CrearAsync("T01", new AltaCentro("9", "Nueve", null))).Error!.Codigo);
    }

    [Fact]
    public async Task CrearElRaiz5BancosYMoverBajoElUnBancoConRecodificacion()
    {
        var ids = await PrepararAsync();
        var bancos = await Servicio().CrearAsync("T01", new AltaCentro("5", "BANCOS", null, EsImputable: false));
        Assert.True(bancos.EsCorrecto, bancos.Error?.ToString());
        var activo = await ActivoAsync(ids["43"]);

        var r = await Servicio().MoverAsync("T01", [ids["43"]], bancos.Valor.IdCentroCoste, recodificar: true);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var c = await LeerAsync();
        Assert.Equal(("51", "5/51", 2, bancos.Valor.IdCentroCoste), (c["Banco Norte"].Codigo, c["Banco Norte"].RutaJerarquica, c["Banco Norte"].Nivel, c["Banco Norte"].IdCentroCostePadre!.Value));
        Assert.Equal(("511", "5/51/511", 3), (c["Depósito"].Codigo, c["Depósito"].RutaJerarquica, c["Depósito"].Nivel));
        Assert.Equal(["1", "1/2", "1/10", "4", "4/44", "5", "5/51", "5/51/511"], await RutasEnOrdenAsync());
        // El activo sigue apuntando al mismo centro (por su Id) y la raíz de la rama es ahora 5.
        var (centroActivo, raiz) = await _copia.Bd().EjecutarAsync(async s => (
            Convert.ToInt32(await s.EscalarAsync("SELECT IdCentroCoste FROM Activos WHERE IdActivo = ?", activo), CultureInfo.InvariantCulture),
            Convert.ToInt32(await s.EscalarAsync("SELECT IdCentroCosteRaiz FROM CentrosCoste WHERE IdCentroCoste = ?", ids["431"]), CultureInfo.InvariantCulture)));
        Assert.Equal(ids["43"], centroActivo);
        Assert.Equal(bancos.Valor.IdCentroCoste, raiz);
        Assert.Equal(1, c["Banco Norte"].Uso.Activos);
    }

    [Fact]
    public async Task ModificarCambiaCodigoNombreActividadEImputableYRehaceLasRutasDeLosHijos()
    {
        var ids = await PrepararAsync();
        var actividad = await _copia.Bd().EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO Actividades (IdSociedad, Codigo, Nombre, Deducible, SerieCuentaIva, Activa) VALUES (?, ?, ?, ?, ?, ?)", "T01", "BAN", "Bancos", (byte)2, null, true);
            return await s.UltimoIdAsync();
        });
        var r = await Servicio().ModificarAsync("T01", ids["43"], new CambiosCentro("47", "Banco Norte bis", actividad, false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var c = await LeerAsync();
        Assert.Equal(("47", "4/47", actividad, false), (c["Banco Norte bis"].Codigo, c["Banco Norte bis"].RutaJerarquica, c["Banco Norte bis"].IdActividad!.Value, c["Banco Norte bis"].EsImputable));
        Assert.Equal("4/47/431", c["Depósito"].RutaJerarquica);
        Assert.Equal(["1", "1/2", "1/10", "4", "4/44", "4/47", "4/47/431"], await RutasEnOrdenAsync());

        Assert.Equal("CentrosCoste.Repetido", (await Servicio().ModificarAsync("T01", ids["43"], new CambiosCentro("44", "x", null, true))).Error!.Codigo);
        Assert.Equal("CentrosCoste.DatosNoValidos", (await Servicio().ModificarAsync("T01", ids["43"], new CambiosCentro("4/7", "x", null, true))).Error!.Codigo);
        Assert.Equal("CentrosCoste.ActividadNoValida", (await Servicio().ModificarAsync("T01", ids["43"], new CambiosCentro("47", "x", 999999, true))).Error!.Codigo);
    }

    [Fact]
    public async Task LaDescripcionSeGuardaAlCrearYAlModificarYVaciaSeQuita()
    {
        // activos/activos-financieros/fecha-compra-y-nombre-del-fondo: el nombre del fondo tal como sale en el bróker.
        var ids = await PrepararAsync();
        var nuevo = await Servicio().CrearAsync("T01", new AltaCentro("45", "ETF MSCI World", ids["4"], Descripcion: "  ISHARES CORE MSCI WORLD UCITS ETF  "));
        Assert.True(nuevo.EsCorrecto, nuevo.Error?.ToString());
        Assert.Equal("ISHARES CORE MSCI WORLD UCITS ETF", (await LeerAsync())["ETF MSCI World"].Descripcion);

        var r = await Servicio().ModificarAsync("T01", nuevo.Valor.IdCentroCoste, new CambiosCentro("45", "ETF MSCI World", null, true, "VANGUARD FTSE ALL-WORLD"));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("VANGUARD FTSE ALL-WORLD", (await LeerAsync())["ETF MSCI World"].Descripcion);

        Assert.True((await Servicio().ModificarAsync("T01", nuevo.Valor.IdCentroCoste, new CambiosCentro("45", "ETF MSCI World", null, true, "  "))).EsCorrecto);
        Assert.Null((await LeerAsync())["ETF MSCI World"].Descripcion);
    }

    [Fact]
    public async Task LaBajaVaConLosHijosNoSeDejaConUnActivoEnUsoYSustituyeElCentroPorDefecto()
    {
        var ids = await PrepararAsync();
        var activo = await ActivoAsync(ids["431"]);
        var bloqueada = await Servicio().DarDeBajaAsync("T01", [ids["43"]], null);
        Assert.Equal("CentrosCoste.ConActivos", bloqueada.Error!.Codigo);
        Assert.Contains("PISO-", bloqueada.Error.Mensaje);
        Assert.True((await LeerAsync())["Banco Norte"].EstaActivo); // no ha cambiado nada

        // Con el activo de baja ya se puede; la subcuenta y el texto clave de compras que proponían 431 pasan a proponer 44.
        await _copia.Bd().EjecutarAsync(async s =>
        {
            // Cada texto clave es de un proveedor (compras/pantallas 2026-12-22).
            await s.EjecutarAsync("INSERT INTO Terceros (Nombre, Activo) VALUES (?, ?)", "Proveedor sintético", true);
            await s.EjecutarAsync("INSERT INTO Proveedores (IdTercero, Activo) VALUES (?, ?)", await s.UltimoIdAsync(), true);
            return await s.EjecutarAsync("INSERT INTO TextosClaveCompra (IdSociedad, IdProveedor, Texto, IdCentroCoste) VALUES ('T01', ?, 'DEPOSITO SINTETICO', ?)", await s.UltimoIdAsync(), ids["431"]);
        });
        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("UPDATE Activos SET FechaBaja = ? WHERE IdActivo = ?", new DateTime(2025, 12, 31), activo));
        var cuentas = new CatalogoCuentasAccess(_copia.Bd());
        var sub = await cuentas.AltaAsync(_c2026, new AltaCuenta("5720001", "Banco sintético"));
        Assert.True(sub.EsCorrecto, sub.Error?.ToString());
        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("UPDATE CuentasContables SET IdCentroCostePredeterminado = ? WHERE IdCuentaContable = ?", ids["431"], sub.Valor.IdCuentaContable));

        Assert.Equal("CentrosCoste.SustitutoNoValido", (await Servicio().DarDeBajaAsync("T01", [ids["43"]], ids["431"])).Error!.Codigo);
        var baja = await Servicio().DarDeBajaAsync("T01", [ids["43"]], ids["44"]);
        Assert.True(baja.EsCorrecto, baja.Error?.ToString());
        Assert.Equal(new BajaCentros(2, 2), baja.Valor);
        var c = await LeerAsync();
        Assert.False(c["Banco Norte"].EstaActivo);
        Assert.False(c["Depósito"].EstaActivo);
        Assert.Equal(1, c["Banco Sur"].Uso.Subcuentas);
        Assert.Equal(1, c["Banco Sur"].Uso.TextosClave);
        Assert.Equal(0, c["Depósito"].Uso.TextosClave);
        Assert.Equal("CentrosCoste.NoImputable", (await Servicio().ComprobarImputableAsync("T01", ids["431"])).Error!.Codigo);

        // Reactivar el hijo reactiva también su padre.
        var reactivados = await Servicio().ReactivarAsync("T01", [ids["431"]]);
        Assert.Equal(2, reactivados.Valor);
        c = await LeerAsync();
        Assert.True(c["Banco Norte"].EstaActivo && c["Depósito"].EstaActivo);
    }

    [Fact]
    public async Task SoloSeEliminaUnCentroSinHijosQueNuncaSeHaUsado()
    {
        var ids = await PrepararAsync();
        Assert.Equal("CentrosCoste.ConHijos", (await Servicio().EliminarAsync("T01", ids["43"])).Error!.Codigo);
        await ActivoAsync(ids["431"], enUso: false);
        var usado = await Servicio().EliminarAsync("T01", ids["431"]);
        Assert.Equal("CentrosCoste.Usado", usado.Error!.Codigo);
        Assert.Contains("1 activo", usado.Error.Mensaje);

        var r = await Servicio().EliminarAsync("T01", ids["2"]);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(["1", "1/10", "4", "4/43", "4/43/431", "4/44"], await RutasEnOrdenAsync());
        Assert.Equal("CentrosCoste.NoExiste", (await Servicio().EliminarAsync("T01", ids["2"])).Error!.Codigo);
    }
}
