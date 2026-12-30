using System.Reflection;
using ProConta.Automatizaciones;
using ProConta.Correo;
using ProConta.Datos.Esquema;
using ProConta.Datos.Persistencia;
using ProConta.Datos.Persistencia.Access;
using ProConta.Plataforma.Configuracion;

// Agente sin pantalla de las automatizaciones (docs/plataforma/automatizaciones.md).
//   ProContaAgente --bd <ruta del accdb>
// Lo lanza la tarea de Windows cada 15 minutos y al iniciar sesión. Abre la BD en modo compartido (funciona con ProContaVF abierto),
// trabaja con el operador «Agente», hace lo que toca y se cierra. No arranca si el esquema de la BD no es el del programa ni mientras
// exista el aviso de actualización. Códigos de salida: 0 bien, 2 sin BD, 3 esquema distinto, 4 aviso de actualización, 5 otro trabaja.

var version = typeof(MotorAutomatizaciones).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "ProContaVF-local";
string? Valor(string nombre)
{
    var i = Array.FindIndex(args, a => a.Equals(nombre, StringComparison.OrdinalIgnoreCase));
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
var ruta = Valor("--bd");
string? entornoRegistro = null;
// Registro de errores (plataforma/registro-errores): el mismo fichero que ProContaVF y el conector.
var registro = new RegistroErrores(() => new ContextoError("Agente de automatizaciones", version, entornoRegistro, ruta, MotorAutomatizaciones.OperadorAgente));
registro.EscucharErroresDatos();
AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    if (e.ExceptionObject is Exception ex) registro.Registrar(ex, e.IsTerminating ? "Agente (se cierra)" : "Agente, hilo en segundo plano");
};
TaskScheduler.UnobservedTaskException += (_, e) =>
{
    registro.Registrar(e.Exception, "Agente, tarea en segundo plano cuyo resultado nadie esperaba");
    e.SetObserved();
};

if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
{
    // Nadie ve la salida del agente: el motivo queda en el registro de errores, y Inicio avisará de que el agente no despierta.
    registro.Registrar(new FileNotFoundException(string.IsNullOrWhiteSpace(ruta)
        ? "La tarea de Windows lanza el agente sin la BD (falta --bd). Rehaz la tarea con «Crear la tarea de Windows» en Configuración › Automatizaciones."
        : $"El agente no encuentra la BD «{ruta}». Si se ha movido, rehaz la tarea con «Crear la tarea de Windows» en Configuración › Automatizaciones."), "Agente, al arrancar");
    return 2;
}

// Aviso de actualización (plataforma/entrega/cierre-para-actualizar): mientras exista, ni se abre la BD. La carpeta del programa es la
// de ProContaVF.exe, una por encima de la del agente.
var carpetaPrograma = Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)) ?? AppContext.BaseDirectory;
var carpetasAviso = AvisoActualizacion.Carpetas(ruta, carpetaPrograma);
if (AvisoActualizacion.Buscar(carpetasAviso) is not null) return 4;

IBaseDatos bd = new BaseDatosAccess(ruta, ModoApertura.Compartido);
var diagnostico = await DiagnosticadorEsquema.DiagnosticarAsync(bd);
if (diagnostico.Estado != EstadoEsquema.Actualizada)
    BaseDatosAccess.TerminarProceso(3); // La BD se actualiza al abrirla con ProContaVF; hasta entonces Inicio dirá que el agente no despierta.

var codigo = 0;
try
{
    entornoRegistro = (await InfoEntorno.LeerAsync(bd)).Nombre;
    // Acciones reales (cada una desde su nodo): el envío del enlace de la tasa (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped).
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    // GitHub, con el mismo plazo que el programa: subir la página puede tardar más de un minuto.
    using var httpGitHub = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
    // WhatsApp con la gente de la casa (integraciones/avaibook): avisos del cierre y comando «bloquea», con las claves de AWS para recoger lo recibido.
    var casa = new ProConta.WhatsApp.WhatsAppCasa(new ProConta.WhatsApp.ServicioWhatsApp(bd, new ProConta.WhatsApp.ClienteWhatsApp(http),
        ProConta.WhatsApp.WhatsAppCasa.CredencialesAws(bd)));
    var acciones = new List<IAccionAutomatizada>(CatalogoAutomatizaciones.Todas) { ProConta.Facturacion.Ventas.AccionEnlaceTasa.Crear(bd, http,
        new ProConta.WhatsApp.EnvioWhatsAppReservas(new ProConta.WhatsApp.ServicioWhatsApp(bd, new ProConta.WhatsApp.ClienteWhatsApp(http)))),
        // Cierre de las reservas del día (integraciones/avaibook).
        ProConta.Facturacion.Ventas.AccionCierreReservas.Crear(bd, http, new ProConta.Facturacion.Ventas.AvisoCierreWhatsApp(bd, casa)),
        new ProConta.Facturacion.Ventas.AccionComandosWhatsApp(ProConta.Facturacion.Ventas.ComandosWhatsAppReservas.Crear(bd, http, casa), casa),
        // Publicación automática del mayor interactivo (informes/mayor-interactivo/publicacion-automatica).
        ProConta.Informes.MayorWeb.AccionPublicarMayorWeb.Crear(bd, httpGitHub) };
    var motor = new MotorAutomatizaciones(bd, acciones, avisos: new EmisorAvisosCorreo(bd, new TransporteSmtpMailKit()), registro: registro,
        propietario: $"Agente/{Environment.MachineName}/{Environment.ProcessId}")
    {
        DebeParar = () => AvisoActualizacion.Buscar(carpetasAviso) is not null,
    };
    if (await motor.LatidoAsync() is null) codigo = 5; // otra ejecución tiene el turno: lo hará ella
    // Respuestas «SÍ»/«NO» a los avisos de lo preparado (plataforma/automatizaciones 2026-12-23 20:11): solo si hay algo esperando revisión, y
    // solo esos correos (el resto del buzón lo atiende el programa al abrirse).
    if (await motor.Repositorio.HayPreparadosAsync())
    {
        try
        {
            var recepcion = new ServicioRecepcionCorreo(bd, new ClientePop3MailKit(), new ServicioCorreo(bd, new TransporteSmtpMailKit()), facturas: null,
                respuestas: new RespuestasCorreoAutomatizaciones(motor));
            await recepcion.AtenderRespuestasAsync();
        }
        catch (Exception ex)
        {
            registro.Registrar(ex, "Agente, al leer las respuestas a los avisos");
        }
    }
}
catch (Exception ex)
{
    registro.Registrar(ex, "Agente, en el latido");
    codigo = 1;
}
// ACE falla al descargarse al salir de un proceso .NET: se termina sin descargarlo (BaseDatosAccess.TerminarProceso).
BaseDatosAccess.TerminarProceso(codigo);
return codigo;
