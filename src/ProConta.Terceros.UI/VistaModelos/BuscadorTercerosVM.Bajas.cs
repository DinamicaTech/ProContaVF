using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.Terceros.Busqueda;
using ProConta.UI.Base.Controles;

namespace ProConta.Terceros.UI.VistaModelos;

/// <summary>
/// Eliminar y fusionar desde el menú contextual del buscador (terceros/pantallas 2026-11-30): actúan sobre las filas seleccionadas
/// (selección normal de Windows). «Eliminar…» borra las fichas que nada usa y explica las demás; «Fusionar…» pide la ficha que se
/// queda (con una sola seleccionada, primero la otra) y pasa a ella todo lo de las demás.
/// </summary>
public sealed partial class BuscadorTercerosVM
{
    private IReadOnlyList<FilaBuscador> _seleccion = [];

    /// <summary>Filas seleccionadas en la tabla (la vista la mantiene al día).</summary>
    public IReadOnlyList<FilaBuscador> Seleccion
    {
        get => _seleccion;
        set { _seleccion = value ?? []; Avisar(nameof(Seleccion)); CommandManager.InvalidateRequerySuggested(); }
    }

    /// <summary>Las filas sobre las que actúa el menú: las seleccionadas o, si no hay, la actual.</summary>
    internal IReadOnlyList<FilaBuscador> Elegidas => _seleccion.Count > 0 ? _seleccion : Seleccionada is { } f ? [f] : [];

    public ICommand EliminarCommand { get; }
    public ICommand FusionarCommand { get; }

    private bool? _puede;

    /// <summary>Se ofrecen en la pestaña Terceros (no en el modo selección) si el contenedor ha conectado el servicio y el operador tiene permiso.</summary>
    public bool PuedeEliminarOFusionar => _modulo?.BajasFusiones is not null && _puede != false;

    /// <summary>Lee una vez el permiso del operador (el menú se desactiva si no lo tiene).</summary>
    private async Task ComprobarPermisoAsync()
    {
        if (_puede is not null || _modulo?.PuedeEliminarOFusionar is not { } puede) return;
        try { _puede = await puede(); }
        catch (ExcepcionDatos) { _puede = null; }
        Avisar(nameof(PuedeEliminarOFusionar));
        CommandManager.InvalidateRequerySuggested();
    }

    internal void PrepararMenu() => _ = ComprobarPermisoAsync();

    private static readonly OpcionMensaje Cerrar = new("Cerrar", "Cierra el mensaje sin hacer nada", Cancelar: true);

    private void MostrarError(string titulo, string texto) => _dialogos?.Preguntar(titulo, texto, null, Cerrar);

    /// <summary>Error que bloquea, con el aviso común: mensaje, causa, qué hacer y detalle técnico.</summary>
    private void MostrarError(string titulo, Nucleo.Resultados.Error error) => _dialogos?.MostrarErrores(titulo, [error], null, Cerrar);

    private bool ComprobarFichasSinCambios(IReadOnlyCollection<int> ids, string accion)
    {
        var conCambios = _modulo!.FichasConCambios(ids);
        if (conCambios.Count == 0) return true;
        _dialogos!.Preguntar("Fichas con cambios sin guardar",
            $"Antes de {accion}, guarda o descarta los cambios de estas fichas abiertas: si no, se perderían o volverían a crear lo que se elimina.", conCambios, Cerrar);
        return false;
    }

    // ---------- eliminar ----------

    internal async Task EliminarAsync()
    {
        if (_modulo?.BajasFusiones is not { } servicio || _dialogos is null) return;
        var filas = Elegidas;
        if (filas.Count == 0) return;
        var ids = filas.Select(f => f.IdTercero).ToList();
        if (!ComprobarFichasSinCambios(ids, "eliminar")) return;
        IReadOnlyList<DiagnosticoTercero> diags;
        try { diags = await Task.Run(() => servicio.DiagnosticarAsync(ids)); }
        catch (ExcepcionDatos ex) { MostrarError("No he podido revisar las fichas", ex.Error); return; }
        var si = diags.Where(d => d.SePuedeEliminar).ToList();
        var no = diags.Where(d => !d.SePuedeEliminar).ToList();
        var motivos = no.Select(d => $"{d.Nombre} (Id {d.IdTercero}): {string.Join(" ", d.Impedimentos)}").ToList();

        if (si.Count == 0)
        {
            if (no.Count == 0) { _modulo.TercerosCambiados(); return; }
            var uno = no.Count == 1;
            var opciones = new List<OpcionMensaje>();
            if (uno) opciones.Add(new OpcionMensaje("Fusionar con otra ficha…", "Si es una ficha repetida, pasa todo lo suyo a la buena (o lo de la otra a esta) y elimina la repetida", Principal: true));
            opciones.Add(new OpcionMensaje(uno ? "Desactivar la ficha" : "Desactivar las fichas",
                "Desmarca «Ficha activa»: deja de salir en los buscadores (salvo con «Incluir inactivos») y conserva sus facturas y apuntes"));
            opciones.Add(Cerrar);
            var o = _dialogos.Preguntar(uno ? "No se puede eliminar" : "No se pueden eliminar",
                uno ? $"{no[0].Nombre} está en uso, así que no la elimino para no dejar facturas ni apuntes sin ficha." : "Todas las fichas elegidas están en uso, así que no elimino ninguna.",
                motivos, [.. opciones]);
            if (uno && o == 0) await FusionarAsync([filas.First(f => f.IdTercero == no[0].IdTercero)]);
            else if (o == (uno ? 1 : 0)) await DesactivarAsync(no);
            return;
        }

        var detalles = si.Select(d => $"{d.Nombre} (Id {d.IdTercero}{(string.IsNullOrWhiteSpace(d.Nif) ? "" : $", NIF {d.Nif!.Trim()}")})").ToList();
        if (no.Count > 0)
        {
            detalles.Add(no.Count == 1 ? "No se elimina, porque está en uso:" : $"No se eliminan estas {no.Count}, porque están en uso:");
            detalles.AddRange(motivos);
        }
        var mensaje = si.Count == 1
            ? $"Voy a eliminar la ficha de {si[0].Nombre}. No tiene facturas, apuntes ni otros usos: se borran con ella sus emails, teléfonos, domicilios, perfiles y subcuentas sin apuntes. No se puede deshacer."
            : $"Voy a eliminar estas {si.Count} fichas. No tienen facturas, apuntes ni otros usos: se borran con ellas sus emails, teléfonos, domicilios, perfiles y subcuentas sin apuntes. No se puede deshacer.";
        var opcion = _dialogos.Preguntar(si.Count == 1 ? "Eliminar el tercero" : "Eliminar terceros", mensaje, detalles,
            new OpcionMensaje(si.Count == 1 ? "Eliminar" : $"Eliminar {si.Count}", "Elimina las fichas que no están en uso", Peligro: true),
            new OpcionMensaje("Cancelar", "No elimina nada", Cancelar: true));
        if (opcion != 0) return;
        var aEliminar = si.Select(d => d.IdTercero).ToList();
        _modulo.CerrarFichas(aEliminar);
        try
        {
            var r = await Task.Run(() => servicio.EliminarAsync(aEliminar, _s.Actor));
            if (!r.EsCorrecto) { MostrarError("No he eliminado las fichas", r.Error!); return; }
            _modulo.TercerosCambiados();
            if (r.Valor.Eliminadas.Count == aEliminar.Count && r.Valor.Textos.Count <= 1) _modulo.Avisar(string.Join(" ", r.Valor.Textos));
            else _dialogos.Preguntar("Terceros eliminados", $"He eliminado {Fichas(r.Valor.Eliminadas.Count)}.", r.Valor.Textos, Cerrar);
        }
        catch (ExcepcionDatos ex) { MostrarError("No he eliminado las fichas", ex.Error); }
    }

    private static string Fichas(int n) => n == 1 ? "1 ficha" : $"{n} fichas";

    /// <summary>Desmarca «Ficha activa» de las fichas en uso que no se pueden eliminar.</summary>
    private async Task DesactivarAsync(IReadOnlyList<DiagnosticoTercero> fichas)
    {
        var textos = new List<string>();
        foreach (var d in fichas)
        {
            try
            {
                var t = await Task.Run(() => _s.Repositorio.ObtenerAsync(d.IdTercero));
                if (t is null || !t.Activo) continue;
                t.Activo = false;
                var r = await Task.Run(() => _s.Repositorio.GuardarAsync(t, _s.Actor));
                if (!r.EsCorrecto) textos.Add($"{d.Nombre}: {r.Error!.TextoOperador()}");
            }
            catch (ExcepcionDatos ex) { textos.Add($"{d.Nombre}: {ex.Error.TextoOperador()}"); }
        }
        _modulo!.TercerosCambiados();
        if (textos.Count > 0) _dialogos!.Preguntar("No he desactivado todas", "Estas fichas siguen activas:", textos, Cerrar);
        else _modulo.Avisar(fichas.Count == 1 ? $"He desactivado la ficha de {fichas[0].Nombre}." : $"He desactivado {fichas.Count} fichas.");
    }

    // ---------- fusionar ----------

    internal Task FusionarAsync() => FusionarAsync(Elegidas);

    private async Task FusionarAsync(IReadOnlyList<FilaBuscador> filas)
    {
        if (_modulo?.BajasFusiones is not { } servicio || _dialogos is null || filas.Count == 0) return;
        var ids = filas.Select(f => f.IdTercero).Distinct().ToList();
        if (ids.Count == 1)
        {
            var otra = _dialogos.ElegirTercero(new PeticionTercero("Fusionar con otra ficha")
            {
                Explicacion = $"Elige la otra ficha de {filas[0].Nombre}, sea la repetida o la buena; después eliges cuál se queda.",
                Filtro = new FiltroTerceros(filas[0].Nombre, IncluirInactivos: true), Admite = t => t.IdTercero != ids[0],
                SiNoEsta = "La ficha que has seleccionado no sale en la lista.",
            });
            if (otra is null) return;
            if (otra.IdTercero == ids[0]) { MostrarError("La misma ficha", "Has elegido la misma ficha. Elige la otra ficha del mismo tercero."); return; }
            ids.Add(otra.IdTercero);
        }
        if (!ComprobarFichasSinCambios(ids, "fusionar")) return;
        try
        {
            var diags = await Task.Run(() => servicio.DiagnosticarAsync(ids));
            if (diags.Count < 2) { _modulo.TercerosCambiados(); MostrarError("No hay qué fusionar", "Alguna de las fichas ya no existe: otra persona la ha eliminado o fusionado."); return; }
            // Se propone la que más se usa; a igualdad, la más antigua.
            var recomendada = diags.Select((d, i) => (d, i)).OrderByDescending(x => x.d.Peso).ThenBy(x => x.d.IdTercero).First().i;
            var elegida = _dialogos.ElegirFichaBuena("Fusionar terceros",
                "Elige la ficha que se queda. Las demás le pasan todo lo suyo (facturas, apuntes, contactos, documentos…) y después se eliminan. Te propongo la que más uso tiene.",
                diags.Select(d => ($"{d.Nombre} · Id {d.IdTercero}{(string.IsNullOrWhiteSpace(d.Nif) ? "" : $" · NIF {d.Nif!.Trim()}")}{(d.Activo ? "" : " · inactiva")}",
                    d.ResumenUsos)).ToList(),
                recomendada);
            if (elegida is not int indice) return;
            var buena = diags[indice];
            var repetidas = diags.Where(d => d.IdTercero != buena.IdTercero).Select(d => d.IdTercero).ToList();
            var p = await Task.Run(() => servicio.ProponerFusionAsync(buena.IdTercero, repetidas));
            if (!p.EsCorrecto) { MostrarError("No se pueden fusionar", p.Error!); return; }
            if (!p.Valor.SePuedeFusionar)
            {
                var o = _dialogos.Preguntar("No se pueden fusionar todavía", "Antes hay que resolver esto en las fichas:", p.Valor.Impedimentos,
                    new OpcionMensaje("Abrir las fichas", "Abre las fichas elegidas para resolverlo en la pestaña Roles", Principal: true), Cerrar);
                if (o == 0) foreach (var id in diags.Select(d => d.IdTercero)) _modulo.AbrirFicha(id);
                return;
            }
            var opcion = _dialogos.Preguntar("Fusionar terceros", $"Voy a fusionar {Fichas(repetidas.Count)} en {buena.Nombre}. No se puede deshacer.", p.Valor.Detalles,
                new OpcionMensaje("Fusionar", $"Pasa todo a {buena.Nombre} y elimina las demás fichas", Principal: true),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
            if (opcion != 0) return;
            _modulo.CerrarFichas(ids);
            var r = await Task.Run(() => servicio.FusionarAsync(buena.IdTercero, repetidas, _s.Actor, _s.Contexto));
            _modulo.TercerosCambiados();
            if (!r.EsCorrecto) { MostrarError("No he fusionado las fichas", r.Error!); return; }
            var fin = _dialogos.Preguntar("Fichas fusionadas", $"{buena.Nombre} tiene ya todo lo de las otras fichas.", r.Valor.Textos,
                new OpcionMensaje("Abrir la ficha", $"Abre la ficha de {buena.Nombre}", Principal: true), Cerrar);
            if (fin == 0) _modulo.AbrirFicha(buena.IdTercero);
        }
        catch (ExcepcionDatos ex)
        {
            _modulo.TercerosCambiados();
            MostrarError("No he fusionado las fichas", ex.Error);
        }
    }
}
