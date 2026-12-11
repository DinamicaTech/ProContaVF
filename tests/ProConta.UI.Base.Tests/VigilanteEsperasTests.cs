using System.IO;
using System.Text;
using System.Windows.Input;
using System.Windows.Threading;
using ProConta.UI.Base.Espera;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// Aviso de espera (usabilidad/splash-screen, fase 1): el vigilante ve cuándo la ventana deja de responder más del umbral,
/// saca el aviso con la pantalla y lo que se hacía, lo quita al volver y anota la espera en el CSV del mes.
/// </summary>
[Trait("Area", "UIBase")]
public sealed class VigilanteEsperasTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ProContaVF-esperas-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_carpeta, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    /// <summary>Aviso de prueba: guarda lo que se le pide.</summary>
    private sealed class AvisoDePrueba : IAvisoEspera
    {
        public readonly List<string> Llamadas = [];
        public void Mostrar(TextoEspera texto, DateTime inicio, IntPtr propietaria) { lock (Llamadas) Llamadas.Add($"Mostrar {texto.Titulo} | {texto.Detalle}"); }
        public void Actualizar(TextoEspera texto) { lock (Llamadas) Llamadas.Add($"Actualizar {texto.Titulo} | {texto.Detalle}"); }
        public void Ocultar() { lock (Llamadas) Llamadas.Add("Ocultar"); }
        public string[] Copia() { lock (Llamadas) return [.. Llamadas]; }
    }

    /// <summary>Un hilo de interfaz de prueba, con su Dispatcher en marcha.</summary>
    private static Dispatcher HiloInterfaz()
    {
        Dispatcher? d = null;
        using var listo = new ManualResetEventSlim();
        var hilo = new Thread(() => { d = Dispatcher.CurrentDispatcher; listo.Set(); Dispatcher.Run(); }) { IsBackground = true };
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        listo.Wait();
        return d!;
    }

    private static void Esperar(Func<bool> condicion)
    {
        var fin = DateTime.UtcNow.AddSeconds(5);
        while (!condicion() && DateTime.UtcNow < fin) Thread.Sleep(20);
    }

    [Fact]
    public void Una_espera_larga_saca_el_aviso_lo_quita_al_volver_y_la_anota()
    {
        var ui = HiloInterfaz();
        var aviso = new AvisoDePrueba();
        var registro = new RegistroEsperas(_carpeta);
        var v = new VigilanteEsperas(ui, aviso, registro, umbral: TimeSpan.FromMilliseconds(300), intervalo: TimeSpan.FromMilliseconds(20));
        v.Arrancar();
        try
        {
            Thread.Sleep(150);
            // Se abre Modelos tributarios desde el menú y la pantalla bloquea la ventana 900 ms.
            ui.Invoke(() => { v.PonerAccion("Modelos tributarios"); v.PonerPantalla("Modelos tributarios"); Thread.Sleep(900); });
            Esperar(() => aviso.Copia().Contains("Ocultar") && File.Exists(registro.Ruta(DateTime.Now)));
        }
        finally { v.Detener(); ui.InvokeShutdown(); }

        var llamadas = aviso.Copia();
        Assert.Equal("Mostrar Trabajando en Modelos tributarios… | Abriendo la pantalla", llamadas[0]);
        Assert.Equal("Ocultar", llamadas[^1]);
        var lineas = File.ReadAllLines(registro.Ruta(DateTime.Now), Encoding.UTF8);
        Assert.Equal("Fecha y hora;Pantalla;Qué hacía;Segundos", lineas[0]);
        var campos = lineas[1].Split(';');
        Assert.Equal(["Modelos tributarios", "Abrir la pantalla"], campos[1..3]);
        var segundos = double.Parse(campos[3], new System.Globalization.CultureInfo("es-ES"));
        Assert.InRange(segundos, 0.5, 2.0);
    }

    [Fact]
    public void Lo_rapido_no_saca_aviso_ni_se_anota()
    {
        var ui = HiloInterfaz();
        var aviso = new AvisoDePrueba();
        var registro = new RegistroEsperas(_carpeta);
        var v = new VigilanteEsperas(ui, aviso, registro, umbral: TimeSpan.FromMilliseconds(600), intervalo: TimeSpan.FromMilliseconds(20));
        v.Arrancar();
        try
        {
            for (var i = 0; i < 3; i++) ui.Invoke(() => Thread.Sleep(150));
            Thread.Sleep(300);
        }
        finally { v.Detener(); ui.InvokeShutdown(); }
        Assert.Empty(aviso.Copia());
        Assert.False(Directory.Exists(_carpeta));
    }

    [Fact]
    public void El_texto_de_la_barra_de_estado_puesto_durante_la_espera_es_lo_que_dice_el_aviso()
    {
        var ui = HiloInterfaz();
        var aviso = new AvisoDePrueba();
        var v = new VigilanteEsperas(ui, aviso, registro: null, umbral: TimeSpan.FromMilliseconds(250), intervalo: TimeSpan.FromMilliseconds(20));
        v.Arrancar();
        try
        {
            Thread.Sleep(150);
            ui.Invoke(() =>
            {
                v.PonerPantalla("Líneas N43");
                v.PonerAccion("Contabilizar");
                Thread.Sleep(500);
                v.PonerEstado("Contabilizando la línea 14 de 40…");
                Thread.Sleep(500);
            });
            Esperar(() => aviso.Copia().Contains("Ocultar"));
        }
        finally { v.Detener(); ui.InvokeShutdown(); }
        var llamadas = aviso.Copia();
        Assert.Equal("Mostrar Trabajando en Líneas N43… | Opción «Contabilizar»", llamadas[0]);
        Assert.Contains("Actualizar Trabajando en Líneas N43… | Contabilizando la línea 14 de 40…", llamadas);
    }

    [Fact]
    public void Sin_pantalla_ni_opcion_el_aviso_es_generico()
    {
        var v = new VigilanteEsperas(Dispatcher.CurrentDispatcher, new AvisoDePrueba(), null);
        Assert.Equal(new TextoEspera("Trabajando…", "Un momento, por favor"), v.Texto(long.MaxValue));
    }

    [Fact]
    public void La_linea_del_csv_usa_coma_decimal_y_protege_el_punto_y_coma()
    {
        var e = new EsperaDetectada(new DateTime(2026, 12, 11, 9, 12, 40), "Modelos tributarios", "Opción «Calcular; todo»", TimeSpan.FromSeconds(5.43));
        Assert.Equal("11/12/2026 09:12:40;Modelos tributarios;\"Opción «Calcular; todo»\";5,4", RegistroEsperas.Linea(e));
        Assert.EndsWith(Path.Combine("Registro de esperas", "esperas-2026-12.csv"), new RegistroEsperas(Path.Combine(_carpeta, "Registro de esperas")).Ruta(e.Inicio));
    }

    [Fact]
    public void Con_el_csv_abierto_en_excel_la_espera_espera_y_se_escribe_despues()
    {
        var registro = new RegistroEsperas(_carpeta);
        var cuando = new DateTime(2026, 12, 11, 10, 0, 0);
        registro.Anotar(new EsperaDetectada(cuando, "Diario", null, TimeSpan.FromSeconds(3)));
        using (new FileStream(registro.Ruta(cuando), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            registro.Anotar(new EsperaDetectada(cuando.AddMinutes(1), "Mayor", null, TimeSpan.FromSeconds(4)));
            Assert.Equal(1, registro.Pendientes);
        }
        registro.Anotar(new EsperaDetectada(cuando.AddMinutes(2), "Facturas", null, TimeSpan.FromSeconds(2.5)));
        Assert.Equal(0, registro.Pendientes);
        var lineas = File.ReadAllLines(registro.Ruta(cuando));
        Assert.Equal(["Diario", "Mayor", "Facturas"], lineas.Skip(1).Select(l => l.Split(';')[1]));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(registro.Ruta(cuando))[..3]);
    }

    [Theory]
    [InlineData(Key.F5, ModifierKeys.None, "Tecla F5")]
    [InlineData(Key.G, ModifierKeys.Control, "Tecla Ctrl+G")]
    [InlineData(Key.Enter, ModifierKeys.None, "Tecla Intro")]
    [InlineData(Key.D1, ModifierKeys.Control | ModifierKeys.Shift, "Tecla Ctrl+Mayús+1")]
    [InlineData(Key.A, ModifierKeys.None, null)]
    [InlineData(Key.Down, ModifierKeys.Shift, null)]
    [InlineData(Key.LeftCtrl, ModifierKeys.Control, null)]
    public void Solo_las_teclas_de_orden_cuentan_como_opcion(Key tecla, ModifierKeys mod, string? esperado) =>
        Assert.Equal(esperado, VigilanteEsperas.NombreTecla(tecla, mod));
}
