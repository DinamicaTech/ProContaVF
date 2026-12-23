using System.IO;
using System.Text;
using ProConta.Contabilidad.Cuentas;
using ProConta.Correo;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.UI.VistaModelos;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.UI.Base.Controles;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Carpeta de bancos (norma43/bancos 2026-12-13): revisar la carpeta, huecos entre extractos, importar los pendientes desde Bancos y copia de
/// los recibidos por correo o importados desde otra carpeta, contra una copia de pruebas con datos inventados.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Norma43")]
public sealed class CarpetaBancosAccessTests : IDisposable
{
    private sealed class Dialogos : IDialogosBancos
    {
        public List<string> Avisos { get; } = [];
        public List<PendienteImportarVM> Ofrecidos { get; } = [];
        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones)
        {
            Avisos.Add($"{titulo}: {mensaje} {string.Join(" | ", detalles ?? [])}");
            return 0;
        }
        public string? ElegirFichero() => null;
        public string? PedirTexto(string titulo, string explicacion, string etiqueta, string textoBoton) => "Motivo";
        public bool DarDeAlta(IReadOnlyList<AltaCuentaVM> altas) { foreach (var a in altas) a.Nombre = "Cuenta nueva ficticia"; return true; }
        public void AbrirArchivo(string ruta) { }
        public void VerMovimientosPayPal(MovimientosPayPalVM vm) { }
        public bool ElegirPendientes(IReadOnlyList<PendienteImportarVM> pendientes) { Ofrecidos.AddRange(pendientes); return true; }
    }

    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private readonly Dialogos _dialogos = new();
    private readonly List<string> _barra = [];
    private readonly string _carpeta = Path.Combine(BdPruebas.CarpetaTemporal(), "Bancos");
    private IBaseDatos Bd => _copia.Bd();
    private ServicioImportacionN43 Servicio => new(Bd);
    private CarpetaBancosN43 Carpeta => new(Bd, Servicio);

    public void Dispose() => _copia.Dispose();

    private static Mov M(int mes, int dia, decimal importe, bool cargo, string concepto) => new(new DateTime(2026, mes, dia), importe, cargo, concepto);

    /// <summary>Extracto de un mes de la cuenta ficticia, con un cargo y un abono; el saldo final es el inicial más 1.000 menos 100.</summary>
    private static byte[] Mes(int mes, decimal saldoInicial, string fin = "\r\n", string entidad = "0049") =>
        new FicheroSintetico { FinDeLinea = fin }.Cuenta(entidad, "1500", "0012345678", new(2026, mes, 1), new DateTime(2026, mes, 1).AddMonths(1).AddDays(-1), saldoInicial,
            "EMPRESA FICTICIA", M(mes, 5, 100m, true, $"RECIBO FICTICIO {mes}"), M(mes, 20, 1000m, false, $"TRANSFERENCIA FICTICIA {mes}")).Bytes();

    private async Task EmpresaAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        Assert.True((await new CatalogoCuentasAccess(Bd).AltaAsync(_ctx, new AltaCuenta("5720001", "Banco ficticio"))).EsCorrecto);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, EntidadOriginal, Oficina, Cuenta, Divisa, Nombre, Activa) VALUES (?, ?, ?, ?, ?, ?, ?)",
            "T01", "0049", "1500", "0012345678", "EUR", "Banco ficticio", true));
        Directory.CreateDirectory(_carpeta);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CarpetaBancos = ? WHERE IdSociedadEjercicio = ?", _carpeta, 9001));
    }

    /// <summary>
    /// Septiembre y noviembre importados, octubre solo en la carpeta (el caso que lo pidió), más una copia de septiembre con otro nombre, la
    /// misma descarga de septiembre con otros finales de línea, un fichero que no es Norma 43, un PDF y uno de una cuenta nueva en una subcarpeta.
    /// </summary>
    private async Task EscenarioAsync()
    {
        await EmpresaAsync();
        var sep = Mes(9, 1000m);
        var nov = Mes(11, 2800m);
        await File.WriteAllBytesAsync(Path.Combine(_carpeta, "banco-09.n43"), sep);
        await File.WriteAllBytesAsync(Path.Combine(_carpeta, "banco-11.n43"), nov);
        Assert.True((await Servicio.ImportarAsync(_ctx, sep, "banco-09.n43", Path.Combine(_carpeta, "banco-09.n43"), _actor)).Hecho);
        Assert.True((await Servicio.ImportarAsync(_ctx, nov, "banco-11.n43", Path.Combine(_carpeta, "banco-11.n43"), _actor)).Hecho);
        await File.WriteAllBytesAsync(Path.Combine(_carpeta, "banco-10.n43"), Mes(10, 1900m));
        await File.WriteAllBytesAsync(Path.Combine(_carpeta, "banco-09 (1).n43"), sep);
        await File.WriteAllBytesAsync(Path.Combine(_carpeta, "banco-09-otra-descarga.txt"), Mes(9, 1000m, "\n"));
        await File.WriteAllTextAsync(Path.Combine(_carpeta, "notas.txt"), "Pedir al banco el extracto de octubre", Encoding.UTF8);
        await File.WriteAllTextAsync(Path.Combine(_carpeta, "extracto.pdf"), "%PDF-1.4 ficticio", Encoding.ASCII);
        Directory.CreateDirectory(Path.Combine(_carpeta, "Nuevas"));
        await File.WriteAllBytesAsync(Path.Combine(_carpeta, "Nuevas", "otra-cuenta.n43"), Mes(11, 0m, entidad: "2100"));
    }

    [Fact]
    public async Task Revisar_la_carpeta_dice_la_situacion_de_cada_fichero_y_el_hueco_de_octubre()
    {
        await EscenarioAsync();
        var b = await Carpeta.BarrerAsync(_ctx);
        Assert.Null(b.Problema);
        var situacion = b.Ficheros.ToDictionary(f => f.RutaRelativa.Replace('\\', '/'), f => f.Situacion);
        Assert.Equal(new Dictionary<string, SituacionFicheroN43>
        {
            ["banco-09.n43"] = SituacionFicheroN43.Importado,
            ["banco-09 (1).n43"] = SituacionFicheroN43.Importado,
            ["banco-09-otra-descarga.txt"] = SituacionFicheroN43.Repetido,
            ["banco-10.n43"] = SituacionFicheroN43.Pendiente,
            ["banco-11.n43"] = SituacionFicheroN43.Importado,
            ["notas.txt"] = SituacionFicheroN43.NoEsN43,
            ["Nuevas/otra-cuenta.n43"] = SituacionFicheroN43.CuentaNueva,
        }, situacion);
        // Septiembre acaba con 1.900 y noviembre empieza con 2.800: falta octubre, que está en la carpeta.
        var h = Assert.Single(b.Huecos);
        Assert.Equal((new DateTime(2026, 10, 1), new DateTime(2026, 10, 31), 900m, true), (h.Desde, h.Hasta, h.Diferencia, h.EntreImportados));
        Assert.Equal(["banco-10.n43"], h.Cubren);
        var id = b.Ficheros.First(f => f.Situacion == SituacionFicheroN43.Pendiente).Extractos.Single().IdCuentaBancaria!.Value;
        Assert.Equal(new DateTime(2026, 9, 30), CarpetaBancosN43.ImportadoHasta(b.Tramos, b.Huecos, id));
        var meses = CarpetaBancosN43.Cobertura(b.Tramos, id, 2026, new DateTime(2026, 12, 13));
        Assert.Equal((CoberturaMesN43.Importado, CoberturaMesN43.Pendiente, CoberturaMesN43.Importado), (meses[8], meses[9], meses[10]));
    }

    [Fact]
    public async Task Una_cuenta_virtual_no_da_huecos()
    {
        await EscenarioAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CuentasBancarias SET EsVirtual = True WHERE IdSociedad = ? AND Cuenta = ?", "T01", "0012345678"));
        var b = await Carpeta.BarrerAsync(_ctx);
        // Octubre sigue pendiente en la carpeta, pero la cuenta virtual (norma43/bancos 2026-12-23 19:12) no avisa del hueco.
        Assert.Contains(b.Ficheros, f => f.Situacion == SituacionFicheroN43.Pendiente);
        Assert.Empty(b.Huecos);
    }

    [Fact]
    public async Task Importar_los_pendientes_desde_Bancos_cierra_el_hueco_y_da_de_alta_la_cuenta_nueva()
    {
        await EscenarioAsync();
        var vm = new BancosVM(Servicio, new ConsultaBancos(Bd), _dialogos, new ContextoBancos(_ctx, "Sociedad sintética", _actor, _barra.Add), carpeta: Carpeta);
        await vm.CargarAsync();
        Assert.Equal((2, 1), (vm.PendientesTotal, vm.HuecosTotal));
        Assert.Equal("Importar pendientes (2)", vm.TextoImportarPendientes);
        Assert.Contains("1 hueco entre extractos", vm.TextoAviso);
        var cuenta = vm.Cuentas.Single();
        Assert.Equal(("30/09/2026", "1", true), (cuenta.ImportadoHasta, cuenta.Pendientes, cuenta.HayHuecos));
        // La lista de la cuenta lleva los dos lotes, el pendiente de octubre y el hueco.
        for (var i = 0; i < 50 && vm.Filas.Count < 4; i++) await Task.Delay(20);
        Assert.Equal([TipoFilaExtracto.Lote, TipoFilaExtracto.Hueco, TipoFilaExtracto.Pendiente, TipoFilaExtracto.Lote], vm.Filas.Select(f => f.Tipo).ToList());

        await vm.ImportarPendientesAsync();
        Assert.Equal(["banco-10.n43", Path.Combine("Nuevas", "otra-cuenta.n43")], _dialogos.Ofrecidos.Select(p => p.Nombre).ToList());
        Assert.Empty(_dialogos.Avisos);
        Assert.Contains(_barra, t => t.StartsWith("2 ficheros importados con 4 movimientos · 1 hueco cerrado"));
        Assert.Equal((0, 0, true), (vm.PendientesTotal, vm.HuecosTotal, vm.TodoAlDia));
        Assert.Equal(2, vm.Cuentas.Count);
        Assert.Equal("30/11/2026", vm.Cuentas.Single(c => c.Ccc.StartsWith("0049")).ImportadoHasta);
    }

    [Fact]
    public async Task Un_N43_recibido_por_correo_se_copia_en_la_carpeta_una_sola_vez()
    {
        await EmpresaAsync();
        var adjunto = Path.Combine(BdPruebas.CarpetaTemporal(), "extracto octubre.n43");
        await File.WriteAllBytesAsync(adjunto, Mes(10, 1900m));
        var procesador = new ProcesadorExtractosCorreo(Servicio, Carpeta);
        var r = await procesador.ProcesarAsync(_ctx, adjunto, "extracto octubre.n43", Actor.Proceso("correo-entrante"));
        Assert.Equal(EstadoAdjuntoRecibido.Procesado, r.Estado);
        Assert.Contains("Copia en la carpeta de bancos", r.Explicacion);
        r = await procesador.ProcesarAsync(_ctx, adjunto, "extracto octubre.n43", Actor.Proceso("correo-entrante"));
        Assert.Equal(EstadoAdjuntoRecibido.Procesado, r.Estado);
        Assert.Equal(["extracto octubre.n43"], Directory.GetFiles(_carpeta).Select(Path.GetFileName).ToList());
        var b = await Carpeta.BarrerAsync(_ctx);
        Assert.Equal(SituacionFicheroN43.Importado, b.Ficheros.Single().Situacion);
    }

    [Fact]
    public async Task Importar_un_fichero_de_otra_carpeta_guarda_la_copia_sin_pisar_otro_con_el_mismo_nombre()
    {
        await EmpresaAsync();
        await File.WriteAllBytesAsync(Path.Combine(_carpeta, "extracto.n43"), Mes(9, 1000m));
        var fuera = Path.Combine(BdPruebas.CarpetaTemporal(), "extracto.n43");
        await File.WriteAllBytesAsync(fuera, Mes(10, 1900m));
        var vm = new BancosVM(Servicio, new ConsultaBancos(Bd), _dialogos, new ContextoBancos(_ctx, "Sociedad sintética", _actor, _barra.Add), carpeta: Carpeta);
        await vm.ImportarAsync(fuera);
        Assert.Contains(_barra, t => t.StartsWith("Importado el lote") && t.Contains("extracto (2).n43"));
        Assert.True(File.Exists(Path.Combine(_carpeta, "extracto (2).n43")));
        // El de septiembre sigue pendiente en la carpeta.
        Assert.Equal(1, vm.PendientesTotal);
    }

    [Fact]
    public async Task Sin_carpeta_de_documentos_ni_ruta_completa_explica_que_hacer()
    {
        await EmpresaAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CarpetaBancos = NULL WHERE IdSociedadEjercicio = ?", 9001));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET RutaDocumentos = NULL WHERE IdSociedad = ?", "T01"));
        var b = await Carpeta.BarrerAsync(_ctx);
        Assert.Contains("Parámetros y tablas › Ejercicios", b.Problema);
        Assert.Empty(b.Ficheros);
        // No hay carpeta: el correo importa igual y no copia nada.
        var adjunto = Path.Combine(BdPruebas.CarpetaTemporal(), "extracto.n43");
        await File.WriteAllBytesAsync(adjunto, Mes(10, 1900m));
        var r = await new ProcesadorExtractosCorreo(Servicio, Carpeta).ProcesarAsync(_ctx, adjunto, "extracto.n43", Actor.Proceso("correo-entrante"));
        Assert.Equal(EstadoAdjuntoRecibido.Procesado, r.Estado);
        Assert.DoesNotContain("Copia", r.Explicacion);
    }
}
