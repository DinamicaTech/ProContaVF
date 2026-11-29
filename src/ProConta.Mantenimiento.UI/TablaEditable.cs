using System.Collections.ObjectModel;
using System.Globalization;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Mantenimiento.UI;

/// <summary>
/// Quien aloja los campos de edición: la ficha de la pantalla o una fila de una tabla editable. Guarda los valores, da los errores de cada
/// campo y el ejercicio en el que se eligen las cuentas; lo demás (buscador de cuentas, selector de referencias…) es de la pantalla.
/// </summary>
public interface IAnfitrionCampos
{
    PantallaMantenimientoVM Pantalla { get; }
    bool SoloLectura { get; }
    void Cambiar(string clave, object? valor);
    string? ErrorDe(string clave);
    ContextoMantenimiento? ContextoCuentas { get; }
}

/// <summary>Una fila de una tabla editable: el registro como estaba, el que se edita y sus celdas.</summary>
public sealed class FilaEditableVM : ModeloVista, IAnfitrionCampos
{
    private readonly TablaEditableVM _tabla;
    private Dictionary<string, string> _errores = new(StringComparer.OrdinalIgnoreCase);
    private string? _errorGeneral;
    private bool _visible = true;

    internal FilaEditableVM(TablaEditableVM tabla, RegistroMantenimiento original, RegistroMantenimiento edicion)
    {
        _tabla = tabla;
        Original = original;
        Edicion = edicion;
        Celdas = tabla.Columnas.Select(c => new CampoEdicionVM(this, c, Edicion)).ToList();
    }

    public RegistroMantenimiento Original { get; }
    public RegistroMantenimiento Edicion { get; }
    public IReadOnlyList<CampoEdicionVM> Celdas { get; }
    public TablaEditableVM Tabla => _tabla;
    public bool EsNueva => Edicion.EsNuevo;
    public string Titulo => _tabla.Proveedor.TituloRegistro(Edicion);

    /// <summary>Se ve con el filtro de la tabla.</summary>
    public bool Visible { get => _visible; internal set => Fijar(ref _visible, value); }

    public PantallaMantenimientoVM Pantalla => _tabla.Pantalla;
    public bool SoloLectura => _tabla.SoloLectura || Edicion.MotivoSoloLectura is not null;
    public string? MotivoSoloLectura => Edicion.MotivoSoloLectura;

    public ContextoMantenimiento? ContextoCuentas =>
        _tabla.Proveedor.EjercicioDeCuentas(Edicion, Pantalla.Contexto) is { } ej ? Pantalla.Contexto with { Trabajo = ej } : null;

    public void Cambiar(string clave, object? valor)
    {
        Edicion[clave] = valor;
        if (_errores.Remove(clave)) RefrescarErrores();
        _tabla.AlCambiar();
    }

    public string? ErrorDe(string clave) => _errores.TryGetValue(clave, out var e) ? e : null;

    /// <summary>Lo que no es de una celda (o de una celda que no se ve): se enseña en el resumen de la pantalla y en el tooltip de la fila.</summary>
    public string? ErrorGeneral => _errorGeneral;
    public bool TieneErrores => _errores.Count > 0 || _errorGeneral is not null;

    /// <summary>Campos que han cambiado respecto a como estaba (nuevo: todos).</summary>
    public IReadOnlyList<string> CamposCambiados() =>
        _tabla.Proveedor.Campos.Where(c => !PantallaMantenimientoVM.Igual(Original[c.Clave], Edicion[c.Clave])).Select(c => c.Etiqueta).ToList();

    public bool TieneCambios => EsNueva || CamposCambiados().Count > 0;

    internal void MostrarErrores(IReadOnlyList<Error> errores)
    {
        var columnas = _tabla.Columnas.Select(c => c.Clave).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _errores = new(StringComparer.OrdinalIgnoreCase);
        var sueltos = new List<string>();
        foreach (var e in errores)
        {
            if (e.RegistroAfectado is string c && columnas.Contains(c)) _errores.TryAdd(c, e.Mensaje);
            else sueltos.Add(e.TextoOperador());
        }
        _errorGeneral = sueltos.Count > 0 ? string.Join(" ", sueltos) : null;
        RefrescarErrores();
    }

    internal void LimpiarErrores()
    {
        if (!TieneErrores) return;
        _errores = new(StringComparer.OrdinalIgnoreCase);
        _errorGeneral = null;
        RefrescarErrores();
    }

    /// <summary>Hay celdas con un texto que no se entiende (un número mal escrito…): no se puede guardar.</summary>
    internal bool ErrorDeFormato => Celdas.Any(c => c.ErrorDeFormato);

    private void RefrescarErrores()
    {
        foreach (var c in Celdas) c.RefrescarError();
        Avisar(nameof(ErrorGeneral), nameof(TieneErrores));
        _tabla.AlCambiarErrores();
    }

    /// <summary>Resumen de los errores de la fila, para la lista de errores de la pantalla.</summary>
    internal IEnumerable<string> Resumen()
    {
        if (_errorGeneral is not null) yield return $"{Titulo}: {_errorGeneral}";
        foreach (var e in _errores.Values) yield return $"{Titulo}: {e}";
    }
}

/// <summary>
/// Tabla que se edita en la propia tabla y se guarda de una vez (plataforma/mantenimiento 2026-11-29 14:20, respuesta 3 del propietario:
/// «edición en tabla»): el patrón de las tablas pequeñas y el de las tablas hijas dentro de la ficha de su padre. Las filas nuevas y las
/// borradas no tocan la BD hasta «Guardar».
/// </summary>
public sealed class TablaEditableVM : ModeloVista
{
    private readonly List<FilaEditableVM> _borradas = [];
    private readonly List<FilaEditableVM> _quitadas = [];
    private IReadOnlyList<RegistroMantenimiento> _registros = [];
    private string _filtro = "";

    public TablaEditableVM(PantallaMantenimientoVM pantalla, IProveedorMantenimiento proveedor, TablaHija? hija = null)
    {
        Pantalla = pantalla;
        Proveedor = proveedor;
        Hija = hija;
        Columnas = LeerColumnas();
    }

    /// <summary>Las columnas se leen otra vez tras listar: algunos proveedores rellenan las opciones de sus desplegables al listar.</summary>
    private List<CampoMantenimiento> LeerColumnas() =>
        Proveedor.Campos.Where(c => Hija?.CampoPadre is not string padre || !string.Equals(c.Clave, padre, StringComparison.OrdinalIgnoreCase)).ToList();

    public PantallaMantenimientoVM Pantalla { get; }
    public IProveedorMantenimiento Proveedor { get; }
    public TablaHija? Hija { get; }
    public IReadOnlyList<CampoMantenimiento> Columnas { get; private set; }
    public ObservableCollection<FilaEditableVM> Filas { get; } = [];

    public string Titulo => Hija?.Titulo ?? Proveedor.Titulo;
    public string Ayuda => Hija?.Ayuda ?? Proveedor.Finalidad;

    /// <summary>Clave del registro padre (null en una tabla suelta o con el padre aún sin guardar).</summary>
    public object? ClavePadre { get; private set; }

    public bool SoloLectura => Pantalla.SoloLecturaTablas || Proveedor.MotivoSoloConsulta is not null;
    public bool Vincular => Hija?.Vincular == true;
    public bool PuedeAnadir => !SoloLectura && (Vincular || Proveedor.PermiteAlta);
    public bool PuedeQuitar => !SoloLectura && (Vincular || Proveedor.PermiteBaja);

    public string TextoAnadir => Vincular ? $"Añadir {Proveedor.NombreRegistro}…" : $"Añadir {Proveedor.NombreRegistro}";
    public string AyudaAnadir => Vincular
        ? $"Elige un {Proveedor.NombreRegistro} que ya existe para enlazarlo aquí. Se guarda con «Guardar»."
        : $"Añade una fila vacía al final de la tabla. Se guarda con «Guardar».";
    public string TextoQuitar => Vincular ? "Quitar de aquí" : "Borrar la fila";

    /// <summary>Al añadir una fila, la vista pone el cursor en su primera celda.</summary>
    public event EventHandler<FilaEditableVM>? FilaAnadida;

    /// <summary>Cambia la composición de la tabla (filas añadidas, borradas o filtradas): la vista la vuelve a pintar.</summary>
    public event EventHandler? Recompuesta;

    public string Filtro
    {
        get => _filtro;
        set
        {
            if (!Fijar(ref _filtro, value ?? "")) return;
            AplicarFiltro();
        }
    }

    public string Recuento
    {
        get
        {
            var visibles = Filas.Count(f => f.Visible);
            var total = Formatos.Plural(Filas.Count, "fila", "filas");
            return visibles == Filas.Count ? total : $"{visibles} de {total}";
        }
    }

    public int NumeroCambios => _borradas.Count + _quitadas.Count + Filas.Count(f => f.TieneCambios);
    public bool TieneCambios => NumeroCambios > 0;

    public IEnumerable<string> DescribirCambios()
    {
        foreach (var f in Filas.Where(f => f.EsNueva)) yield return $"{Titulo}: fila nueva «{f.Titulo}»";
        foreach (var f in Filas.Where(f => !f.EsNueva && f.TieneCambios)) yield return $"{Titulo}: «{f.Titulo}» ({string.Join(", ", f.CamposCambiados())})";
        foreach (var f in _borradas) yield return $"{Titulo}: se borra «{f.Titulo}»";
        foreach (var f in _quitadas) yield return $"{Titulo}: se quita «{f.Titulo}»";
    }

    public IEnumerable<string> ResumenErrores() => Filas.Concat(_quitadas).Concat(_borradas).SelectMany(f => f.Resumen());

    /// <summary>Pone las filas de los registros (de una tabla hija, solo las del padre) y olvida los cambios.</summary>
    public void Cargar(IReadOnlyList<RegistroMantenimiento> registros, object? clavePadre)
    {
        _registros = registros;
        ClavePadre = clavePadre;
        Columnas = LeerColumnas();
        _borradas.Clear();
        _quitadas.Clear();
        Filas.Clear();
        foreach (var r in registros.Where(EsDelPadre)) Filas.Add(new FilaEditableVM(this, r, r.Copia()));
        AplicarFiltro();
        Avisar(nameof(TieneCambios), nameof(NumeroCambios), nameof(PuedeAnadir), nameof(PuedeQuitar));
    }

    private bool EsDelPadre(RegistroMantenimiento r) =>
        Hija?.CampoPadre is not string campo || (ClavePadre is not null && MismaClave(r[campo], ClavePadre));

    public void Descartar() => Cargar(_registros, ClavePadre);

    public async Task AnadirAsync()
    {
        if (!PuedeAnadir) return;
        FilaEditableVM fila;
        if (Vincular)
        {
            if (Pantalla.ElegirRegistro is null) return;
            var elegido = await Pantalla.ElegirRegistro(Proveedor, null);
            if (elegido is null) return;
            // El selector pudo cambiar el registro: se vuelve a leer la tabla para no pisar nada al guardarlo.
            if (Filas.FirstOrDefault(f => MismaClave(f.Edicion.Clave, elegido.Clave)) is { } ya)
            {
                Pantalla.AvisarOperador($"«{ya.Titulo}» ya está en «{Titulo}».");
                return;
            }
            var quitada = _quitadas.FirstOrDefault(f => MismaClave(f.Edicion.Clave, elegido.Clave));
            if (quitada is not null)
            {
                _quitadas.Remove(quitada);
                fila = quitada;
            }
            else fila = new FilaEditableVM(this, elegido, elegido.Copia());
            Filas.Add(fila);
            if (Hija?.CampoPadre is string campo) fila.Cambiar(campo, ClavePadre);
        }
        else
        {
            var nuevo = await Proveedor.NuevoAsync(Pantalla.Contexto);
            if (Hija?.CampoPadre is string campo && ClavePadre is not null) nuevo[campo] = ClavePadre;
            fila = new FilaEditableVM(this, nuevo.Copia(), nuevo);
            Filas.Add(fila);
        }
        fila.Visible = true;
        AlCambiar();
        Recompuesta?.Invoke(this, EventArgs.Empty);
        FilaAnadida?.Invoke(this, fila);
    }

    /// <summary>Borra la fila (al guardar) o, si es una tabla de enlaces, la quita de aquí; una fila nueva sin guardar simplemente desaparece.</summary>
    public void Quitar(FilaEditableVM fila)
    {
        if (!PuedeQuitar || !Filas.Contains(fila)) return;
        Filas.Remove(fila);
        if (Vincular)
        {
            if (Hija?.CampoPadre is string campo) fila.Cambiar(campo, null);
            // Una que no estaba enlazada al cargar (se añadió y se quita) no hay que guardarla.
            if (EsDelPadre(fila.Original)) _quitadas.Add(fila);
        }
        else if (!fila.EsNueva) _borradas.Add(fila);
        AlCambiar();
        Recompuesta?.Invoke(this, EventArgs.Empty);
    }

    internal void AlCambiar()
    {
        Avisar(nameof(TieneCambios), nameof(NumeroCambios), nameof(Recuento));
        Pantalla.AlCambiarTabla();
    }

    internal void AlCambiarErrores() => Pantalla.AlCambiarErroresTabla();

    private void AplicarFiltro()
    {
        var q = ServicioMantenimiento.Plano(_filtro);
        foreach (var f in Filas)
            f.Visible = q.Length == 0 || f.EsNueva || f.Celdas.Any(c => ServicioMantenimiento.Plano(c.Texto).Contains(q) || ServicioMantenimiento.Plano(c.Opcion?.Texto).Contains(q))
                || ServicioMantenimiento.Plano(f.Titulo).Contains(q);
        Avisar(nameof(Recuento));
        Recompuesta?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Hay celdas con un texto que no se entiende: la primera, para enfocarla.</summary>
    internal FilaEditableVM? PrimeraConErrorDeFormato() => Filas.FirstOrDefault(f => f.ErrorDeFormato);

    /// <summary>
    /// Valida (<paramref name="soloValidar"/>) o guarda todas las filas cambiadas, borradas y quitadas. En una tabla hija, antes pone en cada
    /// fila la clave del padre (<paramref name="clavePadre"/>; null si el padre aún no se ha guardado, y entonces ese campo no se valida).
    /// Los errores quedan en su fila.
    /// </summary>
    public async Task<ResultadoFilas> GuardarAsync(object? clavePadre, bool soloValidar)
    {
        foreach (var f in Filas.Concat(_quitadas).Concat(_borradas)) f.LimpiarErrores();
        if (Hija?.CampoPadre is string campo && clavePadre is not null)
            foreach (var f in Filas) if (!MismaClave(f.Edicion[campo], clavePadre)) f.Edicion[campo] = clavePadre;
        var cambiadas = Filas.Where(f => f.TieneCambios).Concat(_quitadas).ToList();
        var r = await Pantalla.Servicio.GuardarFilasAsync(Proveedor, cambiadas.Select(f => f.Edicion).ToList(), _borradas.Select(f => f.Original).ToList(), Pantalla.Contexto,
            clavePadre is null ? Hija?.CampoPadre : null, soloValidar);
        foreach (var fallo in r.Fallos)
            Filas.Concat(_quitadas).Concat(_borradas).FirstOrDefault(f => ReferenceEquals(f.Edicion, fallo.Registro) || ReferenceEquals(f.Original, fallo.Registro))?.MostrarErrores(fallo.Errores);
        return r;
    }

    internal static bool MismaClave(object? a, object? b) =>
        a is not null && b is not null && string.Equals(Convert.ToString(a, CultureInfo.InvariantCulture)?.Trim(), Convert.ToString(b, CultureInfo.InvariantCulture)?.Trim(), StringComparison.OrdinalIgnoreCase);
}
