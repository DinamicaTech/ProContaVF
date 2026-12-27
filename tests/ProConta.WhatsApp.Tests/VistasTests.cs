using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;
using ProConta.WhatsApp.UI;
using ProConta.WhatsApp.UI.Vistas;

namespace ProConta.WhatsApp.Tests;

/// <summary>
/// La ventana «Enviar WhatsApp…» y la pestaña WhatsApp se construyen con los recursos del programa, y la ventana se rellena sola: móvil, plantilla del
/// idioma del prefijo, huecos con su ejemplo y vista previa. Con PROCONTA_CAPTURAS=carpeta deja una imagen de cada una para revisarla.
/// </summary>
[Trait("Area", "WhatsApp")]
public sealed class VistasTests
{
    private sealed class BdNula : Datos.Persistencia.IBaseDatos
    {
        public string Ruta => "nula";
        public Task<T> EjecutarAsync<T>(Func<Datos.Persistencia.ISesionDatos, Task<T>> trabajo, CancellationToken cancelacion = default) => throw new InvalidOperationException("Sin BD en esta prueba.");
        public Task<T> EnTransaccionAsync<T>(Func<Datos.Persistencia.ISesionDatos, Task<T>> trabajo, CancellationToken cancelacion = default) => throw new InvalidOperationException("Sin BD en esta prueba.");
    }

    private sealed class DialogosFalsos : IDialogosWhatsApp
    {
        public int MostrarErrores(string titulo, IReadOnlyList<Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) => 0;
        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) => 0;
        public bool Enviar(EnviarWhatsAppVM envio) => false;
        public ReservaWhatsApp? ElegirReserva(string titulo, IReadOnlyList<ReservaWhatsApp> reservas) => null;
        public void AbrirFichero(string ruta) { }
    }

    [Fact]
    public void La_ventana_de_envio_se_rellena_y_se_pinta() => EnSta(() =>
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Application.Current!.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/ProConta.UI.Base;component/Themes/ProConta.xaml", UriKind.Absolute) });
        var servicio = new ServicioWhatsApp(new BdNula(), new ClienteWhatsApp(new HttpClient()));
        var modulo = new ModuloWhatsApp(new ContextoWhatsApp(servicio, "T01", "Pruebas", _ => { }), new DialogosFalsos());
        var vm = new EnviarWhatsAppVM(modulo, 1, "Ana Prueba", [new MovilWhatsApp("34600000001", "600 000 001", "Móvil")], Plantillas.Todas(), null);

        Assert.Equal("34600000001", vm.MovilElegido!.Movil);
        Assert.Equal("es", vm.PlantillaElegida!.Idioma);
        Assert.True(vm.PlantillaElegida.Aprobada);
        Assert.NotEmpty(vm.Huecos);
        Assert.False(vm.PuedeEnviar);
        foreach (var h in vm.Huecos) h.Valor = h.Hueco.Ejemplo ?? "x";
        Assert.True(vm.PuedeEnviar);
        Assert.DoesNotContain("{{", vm.VistaPrevia);

        var vista = new VistaEnviarWhatsApp { DataContext = vm };
        Capturar(vista, 900, 560, "whatsapp-enviar.png");

        var panel = new VistaPanelWhatsApp { DataContext = new PanelWhatsAppVM(modulo, 1, "Ana Prueba") };
        Capturar(panel, 1000, 500, "whatsapp-panel-vacio.png");
    });

    [Fact]
    public void La_ventana_con_documento_solo_deja_plantillas_con_documento_y_rellena_los_huecos() => EnSta(() =>
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Application.Current!.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/ProConta.UI.Base;component/Themes/ProConta.xaml", UriKind.Absolute) });
        var servicio = new ServicioWhatsApp(new BdNula(), new ClienteWhatsApp(new HttpClient()));
        var modulo = new ModuloWhatsApp(new ContextoWhatsApp(servicio, "T01", "Pruebas", _ => { }), new DialogosFalsos());
        var documento = new DocumentoWhatsApp(new byte[2048], "Factura F1-7.pdf", "la factura F1-7", "Factura", 7, null)
        {
            Sugerencias = new Dictionary<string, string> { ["numero"] = "F1-7" },
        };
        var vm = new EnviarWhatsAppVM(modulo, 1, "Ana Prueba", [new MovilWhatsApp("34600000001", "600 000 001", "Móvil")], Plantillas.Todas(), null, documento);

        Assert.True(vm.HayDocumento);
        Assert.Equal("factura", vm.PlantillaElegida!.Nombre);
        Assert.Contains("Factura F1-7.pdf", vm.VistaPrevia);
        foreach (var h in vm.Huecos) if (string.IsNullOrWhiteSpace(h.Valor)) h.Valor = "F1-7";
        Assert.True(vm.PuedeEnviar);
        Capturar(new VistaEnviarWhatsApp { DataContext = vm }, 900, 600, "whatsapp-enviar-documento.png");
    });

    private static void Capturar(FrameworkElement vista, int ancho, int alto, string nombre)
    {
        vista.Measure(new Size(ancho, alto));
        vista.Arrange(new Rect(0, 0, ancho, alto));
        vista.UpdateLayout();
        var carpeta = Environment.GetEnvironmentVariable("PROCONTA_CAPTURAS");
        if (string.IsNullOrWhiteSpace(carpeta)) return;
        var fondo = new System.Windows.Controls.Border { Background = Brushes.White, Child = vista, Width = ancho, Height = alto };
        fondo.Measure(new Size(ancho, alto)); fondo.Arrange(new Rect(0, 0, ancho, alto)); fondo.UpdateLayout();
        var bmp = new RenderTargetBitmap(ancho, alto, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(fondo);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(Path.Combine(carpeta, nombre));
        png.Save(f);
    }

    private static void EnSta(Action accion)
    {
        Exception? error = null;
        var hilo = new Thread(() => { try { accion(); } catch (Exception ex) { error = ex; } });
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        hilo.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }
}
