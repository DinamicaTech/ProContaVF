using System.Globalization;
using ProConta.Facturacion.Ventas;
using static ProConta.Inicio.Salud.CalendarioFiscal;

namespace ProConta.Inicio.Salud;

/// <summary>
/// Avisos de las cerraduras Nuki (integraciones/nuki/gestion-cerraduras 2026-12-26 17:05): batería de la cerradura o del teclado baja, cerradura sin conexión
/// más de una hora y reservas que entran mañana sin código en un piso con cerradura vinculada. Inicio no llama a Nuki: usa el último estado guardado (al abrir
/// la pestaña «Cerraduras», con «Actualizar de Nuki» o tras importar de Avaibook) y cada aviso dice cuándo se leyó. Abren la pestaña «Cerraduras».
/// </summary>
public sealed class RevisionCerradurasNuki : IRevisionSalud
{
    public const string Nodo_ = "integraciones/nuki/gestion-cerraduras";

    public string Clave => "cerraduras-nuki";
    public string Nombre => "Cerraduras Nuki: batería, conexión y códigos de mañana";
    public string Nodo => Nodo_;

    private static readonly DestinoSalud Destino = new(PantallaSalud.CerradurasNuki, "Ventas › Ventas por facturar › Cerraduras");

    public async Task<HallazgosSalud> RevisarAsync(IFuenteSalud fuente, ContextoSalud ctx, CancellationToken c) =>
        Evaluar(await fuente.CerradurasNukiAsync(ctx.IdSociedad, c));

    public static HallazgosSalud Evaluar(SaludCerradurasNuki? salud)
    {
        if (salud is null || salud.Cerraduras.Count == 0) return HallazgosSalud.Nada;
        var elementos = new List<ElementoSalud>();
        foreach (var k in salud.Cerraduras)
        {
            if (k.FechaEstado is not DateTime leido) continue;
            var cuando = $"Estado leído de Nuki el {Leido(leido)}.";
            if (k.BateriaCritica || k.Bateria is < ServicioCerradurasNuki.BateriaBaja)
                elementos.Add(new ElementoSalud($"nuki-bateria-{k.IdSmartlock}", TipoSalud.Aviso, k.BateriaCritica ? GravedadSalud.Atencion : GravedadSalud.Aviso,
                    $"Batería baja en la cerradura «{k.Nombre}»",
                    $"{(k.Bateria is int b ? $"La batería está al {b} %" : "Nuki dice que la batería está a punto de acabarse")}{(k.BateriaCritica && k.Bateria is not null ? " y Nuki dice que está a punto de acabarse" : "")}. {cuando}",
                    null, Destino, Nodo_,
                    $"La última lectura de la cerradura da menos del {ServicioCerradurasNuki.BateriaBaja} % de batería o Nuki la marca como crítica.",
                    "Cambia o carga la batería de la cerradura. El aviso desaparece cuando una lectura nueva (al abrir la pestaña «Cerraduras» o con «Actualizar de Nuki») la da bien."));
            if (k.TecladoBateriaCritica)
                elementos.Add(new ElementoSalud($"nuki-teclado-{k.IdSmartlock}", TipoSalud.Aviso, GravedadSalud.Atencion,
                    $"Pilas del teclado bajas en «{k.Nombre}»",
                    $"Nuki dice que las pilas del teclado (Keypad) están a punto de acabarse: sin ellas los huéspedes no pueden marcar su código. {cuando}",
                    null, Destino, Nodo_, "La última lectura de la cerradura marca las pilas del teclado como críticas.",
                    "Cambia las pilas del teclado. El aviso desaparece cuando una lectura nueva las da bien."));
            if (!k.EnLinea && k.SinConexionDesde is DateTime desde && salud.Ahora - desde >= TimeSpan.FromHours(1))
                elementos.Add(new ElementoSalud($"nuki-conexion-{k.IdSmartlock}", TipoSalud.Aviso, GravedadSalud.Atencion,
                    $"La cerradura «{k.Nombre}» está sin conexión",
                    $"Se lee sin conexión desde el {Leido(desde)}: los cambios de códigos no le llegan hasta que vuelva a conectarse. {cuando}",
                    null, Destino, Nodo_, "La cerradura lleva más de una hora sin conexión con Nuki (wifi o Bridge) según las lecturas guardadas.",
                    "Comprueba la wifi del piso o el Bridge y la batería de la cerradura. El aviso desaparece cuando una lectura nueva la da en línea."));
        }
        if (salud.MananaSinCodigo.Count > 0)
        {
            var n = salud.MananaSinCodigo.Count;
            var leidas = salud.Cerraduras.Where(x => x.FechaEstado is not null).Select(x => x.FechaEstado!.Value).DefaultIfEmpty().Max();
            elementos.Add(new ElementoSalud($"nuki-sin-codigo-{salud.Ahora:yyyyMMdd}", TipoSalud.Tarea, GravedadSalud.Atencion,
                $"{N(n, "reserva entra", "reservas entran")} mañana sin código de acceso",
                $"{Apuntes.Lista(salud.MananaSinCodigo, 3)}.{(leidas == default ? "" : $" Estado de Nuki leído el {Leido(leidas)}.")}",
                salud.Ahora.Date.AddDays(1), Destino, Nodo_,
                "Hay reservas no anuladas con entrada mañana en un piso con cerradura Nuki vinculada y sin código de acceso.",
                "En el Planning, botón derecho sobre la reserva › «Crear el código de acceso», o escríbelo en la columna «Código». El aviso desaparece cuando todas lo tienen.")
            { Cantidad = n });
        }
        if (elementos.Count == 0 && salud.Cerraduras.All(x => x.FechaEstado is null)) return HallazgosSalud.Nada;
        return elementos.Count == 0
            ? HallazgosSalud.Correcta($"Cerraduras Nuki bien: {N(salud.Cerraduras.Count, "cerradura", "cerraduras")} con batería y conexión", Nodo_)
            : new HallazgosSalud(elementos, [], [], []);
    }

    private static string Leido(DateTime d) => d.ToString("dd/MM/yyyy 'a las' HH:mm", CultureInfo.InvariantCulture);
}
