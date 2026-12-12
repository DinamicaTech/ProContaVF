using System.IO;
using System.Text;
using System.Windows.Threading;
using ProConta.UI.Base.Espera;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// Aviso de espera, fase 2 (usabilidad/splash-screen): los procesos largos lo sacan ellos mismos a los 0,5 s aunque la ventana
/// responda, con el contador, el paso y la barra de progreso; los de dentro siguen en el mismo aviso; un diálogo encima lo
/// esconde; y se anotan en el registro si pasan de 2 s.
/// </summary>
[Trait("Area", "UIBase")]
public sealed class ProcesoEsperaTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ProContaVF-procesos-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_carpeta, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private sealed class AvisoDePrueba : IAvisoEspera
    {
        private readonly List<string> _llamadas = [];
        public void Mostrar(TextoEspera texto, DateTime inicio, IntPtr propietaria) { lock (_llamadas) _llamadas.Add("Mostrar " + Texto(texto)); }
        public void Actualizar(TextoEspera texto) { lock (_llamadas) _llamadas.Add("Actualizar " + Texto(texto)); }
        public void Ocultar() { lock (_llamadas) _llamadas.Add("Ocultar"); }
        public string[] Copia() { lock (_llamadas) return [.. _llamadas]; }
        private static string Texto(TextoEspera t) => $"{t.Titulo} | {t.Detalle}" + (t.Paso is { } p ? $" | {p}" : "") + (t.Progreso is { } x ? " | " + x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "");
    }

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

    private VigilanteEsperas Vigilante(Dispatcher ui, IAvisoEspera aviso, RegistroEsperas? registro) =>
        new(ui, aviso, registro, umbral: TimeSpan.FromMilliseconds(600), intervalo: TimeSpan.FromMilliseconds(20), retrasoProceso: TimeSpan.FromMilliseconds(150));

    [Fact]
    public void Un_proceso_largo_saca_el_aviso_aunque_la_ventana_responda_con_contador_paso_y_progreso_y_se_anota()
    {
        var ui = HiloInterfaz();
        var aviso = new AvisoDePrueba();
        var registro = new RegistroEsperas(_carpeta);
        var v = Vigilante(ui, aviso, registro);
        v.PonerPantalla("Facturas");
        v.Arrancar();
        try
        {
            using (var p = v.Empezar("Validando facturas", 4, "Factura", "Validar facturas"))
            {
                p.Elemento(1, "F-2026-0141");
                p.Paso("Esperando respuesta de la AEAT");
                Thread.Sleep(350);
                p.Elemento(3, "F-2026-0143");
                p.Paso("Esperando respuesta de la AEAT");
                Thread.Sleep(400);
            }
            Esperar(() => aviso.Copia().Contains("Ocultar") && File.Exists(registro.Ruta(DateTime.Now)));
        }
        finally { v.Detener(); ui.InvokeShutdown(); }

        var llamadas = aviso.Copia();
        Assert.Equal("Mostrar Validando facturas | Factura 1 de 4 · F-2026-0141 | Esperando respuesta de la AEAT | 0.125", llamadas[0]);
        Assert.Contains("Actualizar Validando facturas | Factura 3 de 4 · F-2026-0143 | Esperando respuesta de la AEAT | 0.625", llamadas);
        Assert.Equal("Ocultar", llamadas[^1]);
        var campos = File.ReadAllLines(registro.Ruta(DateTime.Now), Encoding.UTF8)[1].Split(';');
        Assert.Equal(["Facturas", "Validar facturas (4)"], campos[1..3]);
    }

    [Fact]
    public void Un_proceso_rapido_no_saca_aviso_ni_se_anota()
    {
        var ui = HiloInterfaz();
        var aviso = new AvisoDePrueba();
        var v = Vigilante(ui, aviso, new RegistroEsperas(_carpeta));
        v.Arrancar();
        try
        {
            using (var p = v.Empezar("Validando la factura")) { p.Paso("Esperando respuesta de la AEAT"); Thread.Sleep(60); }
            Thread.Sleep(250);
        }
        finally { v.Detener(); ui.InvokeShutdown(); }
        Assert.Empty(aviso.Copia());
        Assert.False(Directory.Exists(_carpeta));
    }

    [Fact]
    public void El_correo_que_sigue_va_en_el_mismo_aviso_y_un_dialogo_encima_lo_esconde_sin_contar_en_el_registro()
    {
        var ui = HiloInterfaz();
        var aviso = new AvisoDePrueba();
        var registro = new RegistroEsperas(_carpeta);
        var v = Vigilante(ui, aviso, registro);
        v.Arrancar();
        try
        {
            using (var fuera = v.Empezar("Generando facturas programadas", 2, "Programada", "Generar facturas programadas"))
            {
                fuera.Elemento(2, "Alquiler local");
                fuera.Paso("Creando la factura");
                Thread.Sleep(300);
                using (var dentro = v.Empezar("Enviando facturas por correo", 1, "Correo", "Enviar facturas por correo"))
                {
                    dentro.Elemento(1, "F-2026-0150");
                    dentro.Paso("Enviando al servidor de correo");
                    Thread.Sleep(250);
                    // El resumen del lote de correo: diálogo encima durante 900 ms.
                    v.EntrarModal();
                    Thread.Sleep(300);
                    var conDialogo = aviso.Copia();
                    Assert.Equal("Ocultar", conDialogo[^1]);
                    Thread.Sleep(600);
                    v.SalirModal();
                }
                Thread.Sleep(250);
            }
            Esperar(() => aviso.Copia().Count(l => l == "Ocultar") >= 2);
        }
        finally { v.Detener(); ui.InvokeShutdown(); }

        var llamadas = aviso.Copia();
        Assert.Equal("Mostrar Generando facturas programadas | Programada 2 de 2 · Alquiler local | Creando la factura | 0.75", llamadas[0]);
        Assert.Contains("Actualizar Enviando facturas por correo | Correo 1 de 1 · F-2026-0150 | Enviando al servidor de correo | 0.5", llamadas);
        // Hasta el diálogo, un solo aviso: el correo no vuelve a mostrarlo.
        var hastaDialogo = llamadas.TakeWhile(l => l != "Ocultar").ToList();
        Assert.Single(hastaDialogo, l => l.StartsWith("Mostrar"));
        // El correo (unos 0,25 s sin contar el diálogo) no llega a 0,6 s y no se anota; la generación (unos 0,8 s sin el diálogo), sí.
        var lineas = File.ReadAllLines(registro.Ruta(DateTime.Now), Encoding.UTF8);
        Assert.Equal(2, lineas.Length);
        var campos = lineas[1].Split(';');
        Assert.Equal("Generar facturas programadas (2)", campos[2]);
        Assert.InRange(double.Parse(campos[3], new System.Globalization.CultureInfo("es-ES")), 0.6, 1.6);
    }

    [Fact]
    public void Si_la_ventana_se_congela_dentro_de_un_proceso_sigue_su_aviso_y_no_se_anota_aparte()
    {
        var ui = HiloInterfaz();
        var aviso = new AvisoDePrueba();
        var registro = new RegistroEsperas(_carpeta);
        var v = Vigilante(ui, aviso, registro);
        v.PonerPantalla("Líneas N43");
        v.Arrancar();
        try
        {
            Thread.Sleep(100);
            ui.Invoke(() =>
            {
                using var p = v.Empezar("Contabilizando líneas N43", 2, "Línea", "Contabilizar líneas N43");
                p.Elemento(1, "Transferencia");
                Thread.Sleep(500);
                p.Elemento(2, "Recibo");
                Thread.Sleep(500);
            });
            Esperar(() => aviso.Copia().Contains("Ocultar") && File.Exists(registro.Ruta(DateTime.Now)));
            Thread.Sleep(200);
        }
        finally { v.Detener(); ui.InvokeShutdown(); }

        var llamadas = aviso.Copia();
        Assert.DoesNotContain(llamadas, l => l.Contains("Trabajando"));
        Assert.Contains("Actualizar Contabilizando líneas N43 | Línea 2 de 2 · Recibo | 0.75", llamadas);
        var lineas = File.ReadAllLines(registro.Ruta(DateTime.Now), Encoding.UTF8);
        Assert.Equal(2, lineas.Length);
        Assert.Equal("Contabilizar líneas N43 (2)", lineas[1].Split(';')[2]);
    }

    [Fact]
    public void Sin_contador_el_aviso_dice_el_paso_y_la_barra_va_y_viene()
    {
        var p = new VigilanteEsperas(Dispatcher.CurrentDispatcher, new AvisoDePrueba(), null).Empezar("Validando la factura");
        Assert.Equal(new TextoEspera("Validando la factura", "Un momento, por favor"), p.Texto());
        p.Paso("Esperando respuesta de la AEAT");
        Assert.Equal(new TextoEspera("Validando la factura", "Esperando respuesta de la AEAT"), p.Texto());
    }

    [Fact]
    public void Sin_vigilante_el_proceso_no_hace_nada()
    {
        using var p = VigilanteEsperas.Proceso("Validando facturas", 3, "Factura");
        p.Elemento(1, "F-1");
        p.Paso("Esperando");
        Assert.Equal("Factura 1 de 3 · F-1", p.Texto().Detalle);
    }
}
