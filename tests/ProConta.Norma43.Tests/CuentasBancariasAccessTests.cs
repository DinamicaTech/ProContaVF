using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Bancos;
using ProConta.Norma43.Cuaderno43;
using ProConta.Norma43.Importacion;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Parámetros y tablas › Cobros y pagos › «Cuentas bancarias» (norma43/bancos 2026-12-05 19:19) contra una copia de pruebas con datos inventados:
/// alta solo con el IBAN, asignar y cambiar la 572 y la 555 (Bancos lee la nueva), aviso de 572 repetida, IBAN mal escrito, grupo equivocado
/// y las protecciones de una cuenta con extractos (no se cambia la entidad, oficina y cuenta, ni se borra).
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Norma43")]
public sealed class CuentasBancariasAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Dictionary<string, int> _identidades = [];

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private MantenimientoCuentasBancarias Servicio => new(Bd);

    private static readonly string IbanUno = LectorCuaderno43.Iban("0049", "1500", "0012345678")!;
    private static readonly string IbanDos = LectorCuaderno43.Iban("2100", "1500", "0099999999")!;

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var catalogo = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[]
                 {
                     ("5720001", "Banco uno ficticio"), ("5720002", "Banco dos ficticio"), ("5550001", "Pendientes banco uno"), ("5550002", "Pendientes banco dos"),
                     ("6280001", "Suministros ficticios"),
                 })
        {
            var c = await catalogo.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
    }

    private static DatosCuentaBancaria Nueva(string nombre, string iban, string? c572 = null, string? c555 = null) =>
        new(null, nombre, iban, null, null, null, null, true, c572, c555);

    private async Task<int> AltaAsync(string nombre, string iban, string? c572 = null, string? c555 = null)
    {
        var r = await Servicio.GuardarAsync(Nueva(nombre, iban, c572, c555), _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return r.Valor;
    }

    [Fact]
    public async Task Alta_solo_con_el_IBAN_saca_entidad_oficina_y_cuenta_y_guarda_la_572_y_la_555()
    {
        await PrepararAsync();
        var id = await AltaAsync("Banco uno", IbanUno.Insert(4, " "), "5720001", "5550001");

        var ficha = await Servicio.FichaAsync(_ctx, id);
        Assert.NotNull(ficha);
        Assert.Equal(("0049", "1500", "0012345678", "EUR"), (ficha!.Entidad, ficha.Oficina, ficha.Cuenta, ficha.Divisa));
        Assert.Equal(IbanUno, ficha.Iban);
        Assert.Equal(("5720001", "5550001"), (ficha.Codigo572, ficha.Codigo555));
        Assert.True(ficha.Cuenta572EnEjercicio);
        var bancos = await new ConsultaBancos(Bd).CuentasAsync(_ctx);
        Assert.Equal("5720001", Assert.Single(bancos).CodigoContable);
    }

    [Fact]
    public async Task Cambiar_la_572_de_un_banco_la_cambia_en_la_configuracion_vigente_y_Bancos_lee_la_nueva()
    {
        await PrepararAsync();
        var id = await AltaAsync("Banco uno", IbanUno);
        Assert.Null((await new ConsultaBancos(Bd).CuentasAsync(_ctx)).Single().CodigoContable);
        var avisos = 0;
        var servicio = Servicio;
        servicio.Cambiado += () => avisos++;

        var r = await servicio.GuardarAsync(new DatosCuentaBancaria(id, "Banco uno", IbanUno, "0049", "1500", "0012345678", "EUR", true, "5720002", "5550002"), _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        r = await servicio.GuardarAsync(new DatosCuentaBancaria(id, "Banco uno", IbanUno, "0049", "1500", "0012345678", "EUR", true, "5720001", null), _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());

        Assert.Equal(2, avisos);
        Assert.Equal("5720001", (await new ConsultaBancos(Bd).CuentasAsync(_ctx)).Single().CodigoContable);
        var filas = await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdIdentidadContableBanco, IdIdentidadCuentaPuente FROM ConfiguracionesContablesCuentaBancaria WHERE IdCuentaBancaria = ?",
            f => (Banco: f.EnteroNulo("IdIdentidadContableBanco"), Puente: f.EnteroNulo("IdIdentidadCuentaPuente")), id));
        var fila = Assert.Single(filas);
        Assert.Equal(_identidades["5720001"], fila.Banco);
        Assert.Null(fila.Puente);
    }

    [Fact]
    public async Task No_deja_poner_la_572_de_otra_cuenta_activa()
    {
        await PrepararAsync();
        await AltaAsync("Banco uno", IbanUno, "5720001");

        var r = await Servicio.GuardarAsync(Nueva("Banco dos", IbanDos, "5720001"), _ctx);

        Assert.False(r.EsCorrecto);
        Assert.Equal("Bancos.572Repetida", r.Error!.Codigo);
        Assert.Contains("Banco uno", r.Error.Mensaje);
        Assert.Single(await Servicio.ListarAsync(_ctx));
    }

    [Fact]
    public async Task Dos_cuentas_que_ya_compartian_la_572_se_siguen_pudiendo_guardar()
    {
        await PrepararAsync();
        var uno = await AltaAsync("Banco uno", IbanUno, "5720001");
        var dos = await AltaAsync("Banco dos", IbanDos);
        // Como viene del ERP: las dos con la misma 572 y, de 555, también una 572.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, IdIdentidadCuentaPuente, FechaDesde) VALUES (?, ?, ?, ?)",
            dos, _identidades["5720001"], _identidades["5720001"], new DateTime(2000, 1, 1)));

        var r = await Servicio.GuardarAsync(new DatosCuentaBancaria(dos, "Banco dos renombrado", IbanDos, "2100", "1500", "0099999999", "EUR", true, "5720001", "5720001"), _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("Banco dos renombrado", (await Servicio.FichaAsync(_ctx, dos))!.Nombre);

        r = await Servicio.GuardarAsync(new DatosCuentaBancaria(dos, "Banco dos renombrado", IbanDos, "2100", "1500", "0099999999", "EUR", true, "5720001", "5550002"), _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("5550002", (await Servicio.FichaAsync(_ctx, dos))!.Codigo555);
        var otra572 = await Servicio.GuardarAsync(new DatosCuentaBancaria(dos, "Banco dos renombrado", IbanDos, "2100", "1500", "0099999999", "EUR", true, "5720001", "5720002"), _ctx);
        Assert.Equal("Bancos.GrupoCuenta", otra572.Error!.Codigo);
        Assert.Equal("5720001", (await Servicio.FichaAsync(_ctx, uno))!.Codigo572);
    }

    [Fact]
    public async Task Las_cuentas_ficticias_de_remesas_se_guardan_sin_IBAN()
    {
        await PrepararAsync();
        var r = await Servicio.GuardarAsync(new DatosCuentaBancaria(null, "Banco uno REMESAS", null, "0049", "1500",
            ProConta.Norma43.Remesas.ServicioRemesasN43.CuentaRemesas, "EUR", true, "5550001", null), _ctx);

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var ficha = (await Servicio.FichaAsync(_ctx, r.Valor))!;
        Assert.Null(ficha.Iban);
        // Una ficticia nace virtual si la ficha no dice otra cosa (norma43/bancos 2026-12-23 19:12).
        Assert.True(ficha.EsVirtual);
    }

    [Fact]
    public void PayPal_no_nace_virtual_aunque_lleve_la_cuenta_de_las_remesas()
    {
        Assert.True(ProConta.Norma43.Remesas.ServicioRemesasN43.EsVirtualPorDefecto("0049", "0000000000"));
        Assert.True(ProConta.Norma43.Remesas.ServicioRemesasN43.EsVirtualPorDefecto("0049", "0000000001"));
        Assert.True(ProConta.Norma43.Remesas.ServicioRemesasN43.EsVirtualPorDefecto("0049", "D012345678"));
        Assert.False(ProConta.Norma43.Remesas.ServicioRemesasN43.EsVirtualPorDefecto(ProConta.Norma43.PayPal.ServicioExtractoPayPal.Entidad, ProConta.Norma43.PayPal.ServicioExtractoPayPal.Cuenta));
        Assert.False(ProConta.Norma43.Remesas.ServicioRemesasN43.EsVirtualPorDefecto("0049", "0012345678"));
    }

    [Fact]
    public async Task La_marca_virtual_se_guarda_desde_la_ficha_y_no_cambia_si_se_guarda_sin_ella()
    {
        await PrepararAsync();
        var alta = await Servicio.GuardarAsync(new DatosCuentaBancaria(null, "Banco SEPA", IbanUno, null, null, null, "EUR", true, "5720001", null), _ctx);
        Assert.True(alta.EsCorrecto, alta.Error?.ToString());
        Assert.False((await Servicio.FichaAsync(_ctx, alta.Valor))!.EsVirtual);

        var marcar = await Servicio.GuardarAsync(new DatosCuentaBancaria(alta.Valor, "Banco SEPA", IbanUno, null, null, null, "EUR", true, "5720001", null)
            { GuardarVirtual = true, EsVirtual = true }, _ctx);
        Assert.True(marcar.EsCorrecto, marcar.Error?.ToString());
        Assert.True((await Servicio.FichaAsync(_ctx, alta.Valor))!.EsVirtual);

        // Guardar desde otro sitio, sin la marca, la deja como estaba.
        Assert.True((await Servicio.GuardarAsync(new DatosCuentaBancaria(alta.Valor, "Banco SEPA 2", IbanUno, null, null, null, "EUR", true, "5720001", null), _ctx)).EsCorrecto);
        Assert.True((await Servicio.FichaAsync(_ctx, alta.Valor))!.EsVirtual);
    }

    [Fact]
    public async Task Rechaza_un_IBAN_mal_escrito_y_una_cuenta_que_no_es_de_banco()
    {
        await PrepararAsync();
        var malo = IbanUno[..^1] + (IbanUno[^1] == '9' ? '0' : (char)(IbanUno[^1] + 1));

        var iban = await Servicio.GuardarAsync(Nueva("Banco uno", malo), _ctx);
        var grupo = await Servicio.GuardarAsync(Nueva("Banco uno", IbanUno, "6280001"), _ctx);

        Assert.Equal("Bancos.IbanNoValido", iban.Error!.Codigo);
        Assert.Equal("Bancos.GrupoCuenta", grupo.Error!.Codigo);
        Assert.Empty(await Servicio.ListarAsync(_ctx));
    }

    [Fact]
    public async Task Una_cuenta_con_extractos_no_cambia_su_CCC_ni_se_borra_y_una_sin_extractos_se_borra_con_su_configuracion()
    {
        await PrepararAsync();
        var conExtracto = await AltaAsync("Banco uno", IbanUno, "5720001", "5550001");
        var sinExtracto = await AltaAsync("Banco dos", IbanDos, "5720002");
        var movs = new[] { new Mov(new DateTime(2026, 3, 2), 10m, true, "RECIBO FICTICIO") };
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", movs[0].Fecha, movs[0].Fecha, 1000m, "EMPRESA FICTICIA", movs).Bytes();
        var importado = await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, "uno.n43", null, new Actor("Pruebas"));
        Assert.Equal(VeredictoImportacion.Importable, importado.Veredicto);

        var ficha = (await Servicio.FichaAsync(_ctx, conExtracto))!;
        Assert.Equal(1, ficha.Extractos);
        var cambio = await Servicio.GuardarAsync(new DatosCuentaBancaria(conExtracto, "Banco uno", null, "0049", "1500", "0012345679", "EUR", true, "5720001", "5550001"), _ctx);
        Assert.Equal("Bancos.CccConExtractos", cambio.Error!.Codigo);
        var renombrar = await Servicio.GuardarAsync(new DatosCuentaBancaria(conExtracto, "Santander", IbanUno, "0049", "1500", "0012345678", "EUR", true, "5720001", "5550001"), _ctx);
        Assert.True(renombrar.EsCorrecto, renombrar.Error?.ToString());

        var borrarConExtracto = await Servicio.BorrarAsync(conExtracto, _ctx);
        Assert.Equal("Bancos.EnUso", borrarConExtracto.Error!.Codigo);
        Assert.Contains("Activa", borrarConExtracto.Error.AccionCorrectora);

        var borrar = await Servicio.BorrarAsync(sinExtracto, _ctx);
        Assert.True(borrar.EsCorrecto, borrar.Error?.ToString());
        Assert.Equal("Santander", Assert.Single(await Servicio.ListarAsync(_ctx)).Nombre);
        var configuraciones = await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(
            "SELECT COUNT(*) FROM ConfiguracionesContablesCuentaBancaria WHERE IdCuentaBancaria = ?", sinExtracto)));
        Assert.Equal(0, configuraciones);
    }
}
