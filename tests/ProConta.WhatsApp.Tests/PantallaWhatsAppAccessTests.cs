using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;
using ProConta.UI.Base.Controles;
using ProConta.WhatsApp.UI;
using ProConta.WhatsApp.UI.Vistas;

namespace ProConta.WhatsApp.Tests;

/// <summary>
/// Pantalla de WhatsApp (integraciones/whatsapp E3) con una copia sintética: conversaciones agrupadas por móvil, filtros «No leídos» y «Sin asignar»,
/// el chat con la cuenta atrás de las 24 h y asignar a un tercero. Con PROCONTA_CAPTURAS=carpeta deja imágenes de la pantalla para revisarla.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "WhatsApp")]
public sealed class PantallaWhatsAppAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    public void Dispose() => _copia.Dispose();

    private sealed class Almacen : IAlmacenWhatsApp
    {
        public Dictionary<string, string> Ficheros { get; } = [];
        public Task<IReadOnlyList<string>> ListarAsync(string bucket, string prefijo, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(Ficheros.Keys.Where(k => k.StartsWith(prefijo, StringComparison.Ordinal)).ToList());
        public Task<string> LeerAsync(string bucket, string clave, CancellationToken ct = default) => Task.FromResult(Ficheros[clave]);
        public Task<byte[]> DescargarAsync(string bucket, string clave, CancellationToken ct = default) => Task.FromResult(System.Text.Encoding.UTF8.GetBytes(Ficheros[clave]));
        public Task BorrarAsync(string bucket, IReadOnlyList<string> claves, CancellationToken ct = default) => Task.CompletedTask;
        public Task GuardarAsync(string bucket, string clave, string contenido, CancellationToken ct = default) { Ficheros[clave] = contenido; return Task.CompletedTask; }
    }

    private sealed class Dialogos : IDialogosWhatsApp
    {
        public List<string> Errores { get; } = [];
        public int MostrarErrores(string titulo, IReadOnlyList<Error> errores, string? explicacion = null, params OpcionMensaje[] opciones)
        {
            Errores.Add($"{titulo}: {string.Join(" ", errores.Select(e => e.ToString()))}");
            return 0;
        }
        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) => 0;
        public bool Enviar(EnviarWhatsAppVM envio) => false;
        public ReservaWhatsApp? ElegirReserva(string titulo, IReadOnlyList<ReservaWhatsApp> reservas) => reservas.FirstOrDefault();
        public void AbrirFichero(string ruta) { }
    }

    private static string Entrante(string id, string de, DateTime cuando, string texto, string perfil) =>
        "{\"contacts\":[{\"profile\":{\"name\":\"" + perfil + "\"},\"wa_id\":\"" + de + "\"}],\"message\":{\"from\":\"" + de + "\",\"id\":\"" + id +
        "\",\"timestamp\":\"" + new DateTimeOffset(cuando).ToUnixTimeSeconds() + "\",\"type\":\"text\",\"text\":{\"body\":\"" + texto + "\"}}}";

    [Fact]
    public void La_pantalla_agrupa_por_movil_filtra_y_asigna() => EnSta(() =>
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Application.Current!.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/ProConta.UI.Base;component/Themes/ProConta.xaml", UriKind.Absolute) });
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var ahora = DateTime.Now;
        var bd = _copia.Bd();
        var (idAna, idLuis) = Esperar(async () =>
        {
            await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
            var ana = await DatosSinteticos.TerceroPersonaAsync(bd, "Ana", "García");
            var luis = await DatosSinteticos.TerceroPersonaAsync(bd, "Luis", "Pérez");
            await bd.EjecutarAsync(async s =>
            {
                await s.EjecutarAsync("INSERT INTO ConexionesWhatsApp (IdSociedad, Activa, IdNumeroTelefono, IdCuentaWhatsApp, TokenProtegido, RegionAws, BucketAws) VALUES ('T01', True, '1000001', '2000002', ?, 'eu-west-1', 'bucket')",
                    SecretoProtegido.Proteger("EAAprueba"));
                await s.EjecutarAsync("INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos, WhatsApp) VALUES (?, 'TELEFONO', 'Móvil', '600 000 001', True, False, False, True)", ana);
                return 0;
            });
            return (ana, luis);
        });

        var almacen = new Almacen();
        var mes = $"entrantes/1000001/{ahora:yyyy}/{ahora:MM}/";
        almacen.Ficheros[mes + "a1.json"] = Entrante("wamid.a1", "34600000001", ahora.AddHours(-3), "Hola, *¿me mandáis la factura de noviembre?*", "Ana");
        almacen.Ficheros[mes + "a2.json"] = Entrante("wamid.a2", "34600000001", ahora.AddHours(-2), "Gracias 🙂", "Ana");
        almacen.Ficheros[mes + "d1.json"] = Entrante("wamid.d1", "34611111111", ahora.AddMinutes(-20), "Buenas, soy Luis, el del piso 2º", "Luis P.");
        var meta = new MetaFalsa((_, _) => (HttpStatusCode.OK, """{"messages":[{"id":"wamid.R"}]}"""));
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)),
            _ => Task.FromResult<CredencialesAwsWhatsApp?>(new CredencialesAwsWhatsApp("eu-west-1", "clave-de-prueba", "secreto-de-prueba")), (_, _) => almacen);
        var dialogos = new Dialogos();
        var modulo = new ModuloWhatsApp(new ContextoWhatsApp(servicio, "T01", "Pruebas", _ => { }), dialogos) { ElegirTercero = _ => (idLuis, "Luis Pérez") };

        var vm = new PantallaWhatsAppVM(modulo, () => { });
        Esperar(() => vm.CargarAsync(recoger: true));
        Assert.Null(vm.Aviso);
        Assert.Equal(2, vm.Conversaciones.Count);
        Assert.Equal("Luis P.", vm.Conversaciones[0].Nombre);
        Assert.Equal("Sin asignar 1", vm.TextoSinAsignar);
        Assert.Equal("No leídos 2", vm.TextoNoLeidas);

        vm.Filtro = FiltroConversaciones.SinAsignar;
        Assert.Equal("34611111111", Assert.Single(vm.Conversaciones).Movil);
        vm.Filtro = FiltroConversaciones.Todas;
        var ana = vm.Conversaciones.Single(f => f.Movil == "34600000001");
        Assert.Equal("Ana García", ana.Nombre);
        Assert.Equal(2, ana.NoVistos);

        vm.Seleccionada = ana;
        Esperar(async () => { await vm.ChatCargado; await vm.UltimaCarga; });
        Assert.Equal(2, vm.Elementos.OfType<BurbujaVM>().Count());
        Assert.True(vm.Redactor.VentanaAbierta);
        Assert.Contains("21 h", vm.Redactor.TextoVentana);
        Assert.Equal(1, Esperar(() => servicio.NoVistosAsync("T01"))); // queda el de Luis
        Capturar(vm, 1280, 720, "whatsapp-pantalla.png");

        vm.Redactor.Texto = "Ahora mismo te la mando.";
        Esperar(async () => { await vm.Redactor.EnviarAsync(); await vm.UltimaCarga; });
        Assert.Single(meta.Peticiones);
        Assert.True(dialogos.Errores.Count == 0, string.Join("\n", dialogos.Errores));
        Assert.True(vm.Estado == EstadoVista.Contenido, vm.MensajeEstado);
        Assert.True(vm.Conversaciones.Count == 2, string.Join(" | ", vm.Conversaciones.Select(f => f.Movil + " " + f.Nombre)) + " filtro " + vm.Filtro);

        var luis = vm.Conversaciones.Single(f => f.Movil == "34611111111");
        vm.Seleccionada = luis;
        Esperar(async () => { await vm.ChatCargado; await vm.UltimaCarga; await vm.AsignarTerceroAsync(); await vm.UltimaCarga; });
        Assert.True(dialogos.Errores.Count == 0, string.Join("\n", dialogos.Errores));
        var asignada = vm.Conversaciones.Single(f => f.Movil == "34611111111");
        Assert.False(asignada.SinAsignar);
        Assert.Equal(idLuis, asignada.Conversacion.IdTercero);
        Assert.Equal("Sin asignar", vm.TextoSinAsignar);
        Capturar(vm, 1280, 720, "whatsapp-pantalla-asignada.png");
    });

    /// <summary>Pinta la pantalla y la suelta (sin enlaces vivos, para que las lecturas de las pruebas, fuera del hilo de la vista, no choquen con ella).</summary>
    private static void Capturar(PantallaWhatsAppVM vm, int ancho, int alto, string nombre)
    {
        var vista = (FrameworkElement)vm.Vista;
        vista.DataContext = vm;
        var carpeta = Environment.GetEnvironmentVariable("PROCONTA_CAPTURAS");
        var fondo = new System.Windows.Controls.Border { Background = Brushes.White, Child = vista, Width = ancho, Height = alto };
        fondo.Measure(new Size(ancho, alto)); fondo.Arrange(new Rect(0, 0, ancho, alto)); fondo.UpdateLayout();
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            var bmp = new RenderTargetBitmap(ancho, alto, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(fondo);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var f = File.Create(Path.Combine(carpeta, nombre));
            png.Save(f);
        }
        fondo.Child = null;
        vista.DataContext = null;
    }

    /// <summary>Espera una tarea en el hilo de la vista bombeando sus mensajes, como hace el programa (las continuaciones vuelven a este hilo).</summary>
    private static T Esperar<T>(Func<Task<T>> trabajo)
    {
        var marco = new System.Windows.Threading.DispatcherFrame();
        var tarea = trabajo();
        tarea.ContinueWith(_ => marco.Continue = false, TaskScheduler.Default);
        System.Windows.Threading.Dispatcher.PushFrame(marco);
        return tarea.GetAwaiter().GetResult();
    }

    private static void Esperar(Func<Task> trabajo) => Esperar(async () => { await trabajo(); return 0; });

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
