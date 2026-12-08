using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Lineas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>
/// Aplicar palabras clave a las líneas tras crearlas o corregirlas (norma43/asignacion-cuentas/guardar-y-aplicar): «A todas las pendientes» y
/// «Aplicar a todas» enseñan antes la lista de líneas con «Aplicar» y «Cancelar». Lo usan Líneas N43 (Ctrl+K) y la pantalla de mantenimiento
/// de las palabras clave (norma43/asignacion-cuentas/mantenimiento). Cada acción devuelve las líneas que ha tocado, para refrescarlas.
/// </summary>
public sealed class AplicacionPalabrasN43(ServicioLineasN43 servicio, AsignadorCuentasN43 asignador, ServicioConciliacionN43 conciliacion,
    ConsultaLineasN43 consulta, IDialogosLineasN43 dialogos, ContextoSociedadEjercicio trabajo, Actor actor, Action<string> avisar)
{
    /// <summary>
    /// Busca palabra clave para las líneas sin cuenta o en la 555 con el motor completo, enseña cuáles cambiarían y, si se acepta, se la pone.
    /// Con <paramref name="soloPalabras"/>, solo las líneas que ganaría alguna de esas palabras.
    /// </summary>
    public async Task<IReadOnlyList<int>> AplicarAPendientesAsync(IReadOnlyCollection<int>? soloPalabras = null)
    {
        var soc = trabajo.IdSociedad;
        var reciben = (await asignador.SimularAsync(trabajo)).Lineas
            .Where(l => l.RecibeCuenta && (soloPalabras is null || soloPalabras.Contains(l.Eleccion.Palabra!.Id))).ToList();
        if (reciben.Count == 0)
        {
            avisar(soloPalabras is null
                ? "Ninguna línea sin cuenta ni en la 555 encaja con una palabra clave con cuenta: no hay nada que aplicar."
                : "Ninguna línea sin cuenta ni en la 555 tomaría la cuenta de esta palabra clave: no hay nada que aplicar.");
            return [];
        }
        var lineas = (await consulta.LineasAsync(soc, null, reciben.Select(l => l.IdLinea).ToList())).ToDictionary(l => l.Id);
        var cuentas = (await servicio.PalabrasSociedadAsync(soc)).ToDictionary(p => p.Id, p => p.Cuenta ?? "");
        var filas = reciben.Where(a => lineas.ContainsKey(a.IdLinea)).Select(a =>
        {
            var l = lineas[a.IdLinea];
            var p = a.Eleccion.Palabra!;
            return FilaRevisionN43.De(l, cuentas.GetValueOrDefault(p.Id),
                $"Palabra clave «{p.PalabraClave}»" + (l.AparcadaContabilizada ? "; regenera su asiento de la 555 con esta cuenta" : ""));
        }).ToList();
        var vm = new RevisionLineasN43VM("Aplicar a todas las pendientes",
            "Estas líneas sin cuenta (o aparcadas en la 555) tomarían la cuenta de la palabra clave que encaja con ellas. Revisa que todas sean lo que esperas.",
            filas, $"Aplicar a {Formatos.Plural(filas.Count, "línea", "líneas")}");
        if (!dialogos.RevisarLineas(vm)) return [];
        var ids = filas.Select(f => f.Id).ToList();
        var r = await asignador.ReasignarLineasAsync(trabajo, ids);
        var texto = r.Texto.TrimEnd('.') + await RegenerarAsientosAsync(r.Recontabilizar);
        avisar(texto + ".");
        return ids;
    }

    /// <summary>
    /// «Aplicar a todas» tras cambiar la cuenta de una palabra clave: su cuenta nueva a todas las líneas que asignó, con el criterio de
    /// «Asignar cuenta…», tras enseñar la lista.
    /// </summary>
    public async Task<IReadOnlyList<int>> AplicarATodasAsync(PalabraCuentaCambiadaN43 c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var soc = trabajo.IdSociedad;
        var ids = await servicio.LineasDePalabraAsync(soc, c.Id);
        if (ids.Count == 0)
        {
            avisar($"La palabra clave {c.Texto} no había asignado ninguna línea: no hay nada que cambiar.");
            return [];
        }
        var bloqueos = await servicio.BloqueosAsync(soc, ids, c.Id);
        var lineas = await consulta.LineasAsync(soc, null, ids);
        var filas = lineas.OrderBy(l => l.FechaOperacion).Select(l =>
            bloqueos.TryGetValue(l.Id, out var e) ? FilaRevisionN43.De(l, l.CuentaDestino, "No cambia: " + e.TextoOperador(), noCambia: true)
            : l.CuentaDestino == c.Cuenta ? FilaRevisionN43.De(l, c.Cuenta, "Ya tiene esta cuenta", noCambia: true)
            : FilaRevisionN43.De(l, c.Cuenta, l.IdAsiento is null ? "Toma la cuenta nueva"
                : l.Estado == EstadoLineaN43.ContabilizadaErp ? $"Toma la cuenta nueva y su asiento del ERP ({l.IdAsiento}) se sustituye por uno de ProContaVF"
                : "Toma la cuenta nueva y se regenera su asiento con el mismo número")).ToList();
        var cambian = filas.Where(f => !f.NoCambia).Select(f => f.Id).ToList();
        var vm = new RevisionLineasN43VM($"Aplicar a todas las líneas de {c.Texto}",
            $"Las líneas que asignó esta palabra clave pasan a la {c.CuentaConNombre}, con el criterio de «Asignar cuenta…». Las que no se pueden tocar salen apagadas y dicen por qué.",
            filas, $"Aplicar a {Formatos.Plural(cambian.Count, "línea", "líneas")}");
        if (!dialogos.RevisarLineas(vm) || cambian.Count == 0) return [];
        var r = await servicio.AplicarCuentaDePalabraAsync(soc, c.Id, cambian, actor);
        var texto = $"{c.CuentaConNombre} puesta a {Formatos.Plural(r.Hechas.Count, "línea", "líneas")}" + await RegenerarAsientosAsync(r.Recontabilizar);
        avisar(texto + ".");
        InformarRechazos("Algunas líneas no han cambiado", r.Rechazadas.ToDictionary(x => x.Key, x => (IReadOnlyList<Error>)[x.Value]), r.Hechas.Count, texto);
        return cambian;
    }

    /// <summary>Regenera el asiento de las líneas contabilizadas que han cambiado de cuenta; devuelve el trozo de texto para el aviso.</summary>
    public async Task<string> RegenerarAsientosAsync(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return "";
        var c = await conciliacion.ContabilizarLineasAsync(trabajo.IdSociedad, ids, actor);
        InformarRechazos("Algún asiento no se ha regenerado", c.Rechazadas, c.Hechas, "La cuenta sí se ha asignado");
        return $"; {Formatos.Plural(c.Hechas, "asiento regenerado", "asientos regenerados")} con la cuenta nueva";
    }

    public void InformarRechazos(string titulo, IReadOnlyDictionary<int, IReadOnlyList<Error>> rechazadas, int hechas, string queSiHizo)
    {
        if (rechazadas.Count == 0) return;
        var errores = rechazadas.SelectMany(r => r.Value).DistinctBy(e => e.TextoOperador()).Take(40).ToList();
        dialogos.MostrarErrores(titulo, errores,
            (hechas > 0 ? $"{queSiHizo}. " : "") + $"{Formatos.Plural(rechazadas.Count, "línea no se ha podido tratar", "líneas no se han podido tratar")}: cada aviso dice por qué y cómo resolverlo.",
            new OpcionMensaje("Entendido", "Cierra el aviso; las líneas que fallaron siguen como estaban", Principal: true, Cancelar: true));
    }
}
