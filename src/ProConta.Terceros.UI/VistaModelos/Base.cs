using System.Collections;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ProConta.Contabilidad.Cuentas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Organizacion.Geografia;
using ProConta.Terceros.Busqueda;
using ProConta.Terceros.Perfiles;
using ProConta.Terceros.Roles;
using ProConta.UI.Base.Controles;

namespace ProConta.Terceros.UI.VistaModelos;

/// <summary>Modelo de vista con avisos de cambio de propiedad.</summary>
public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Avisar([CallerMemberName] string? propiedad = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propiedad));

    protected void Avisar(params string[] propiedades)
    {
        foreach (var p in propiedades) Avisar(p);
    }

    protected bool Fijar<T>(ref T campo, T valor, [CallerMemberName] string? propiedad = null)
    {
        if (EqualityComparer<T>.Default.Equals(campo, valor)) return false;
        campo = valor;
        Avisar(propiedad);
        return true;
    }
}

/// <summary>
/// Parte editable de la ficha (un domicilio, un email, una relación…): sus errores los calcula la ficha y se ven en el
/// campo (borde rojo, icono y tooltip) a través de <see cref="INotifyDataErrorInfo"/>.
/// </summary>
public abstract class ParteFicha(FichaTerceroVM ficha) : Observable, INotifyDataErrorInfo
{
    protected FichaTerceroVM Ficha { get; } = ficha;

    /// <summary>Objeto del modelo al que se refieren los errores (la clave de <see cref="Logica.ErrorFicha.Objeto"/>).</summary>
    public abstract object Modelo { get; }

    /// <summary>Propiedades que pueden tener error.</summary>
    protected abstract IEnumerable<string> CamposConError { get; }

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public bool HasErrors => CamposConError.Any(c => Ficha.ErrorVisible(Modelo, c) is not null);

    public IEnumerable GetErrors(string? propertyName) =>
        propertyName is not null && Ficha.ErrorVisible(Modelo, propertyName) is { } e ? new[] { e } : Array.Empty<string>();

    /// <summary>Errores que solo conoce esta parte (una fecha mal escrita, una cuenta que no existe).</summary>
    internal virtual IEnumerable<Logica.ErrorFicha> ErroresPropios() => [];

    internal void RefrescarErrores()
    {
        foreach (var c in CamposConError) ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(c));
    }

    /// <summary>El operador ha cambiado algo: la ficha recalcula cambios, errores y destinatarios.</summary>
    protected void Cambiado(string campo)
    {
        Ficha.Tocar(Modelo, campo);
        Ficha.Modificado();
    }
}

/// <summary>Servicios que usan las pantallas de Terceros (los motores y el contexto de trabajo).</summary>
public sealed record ServiciosTerceros(
    IRepositorioTerceros Repositorio,
    IBuscadorTerceros Buscador,
    ICatalogoPerfiles Perfiles,
    ServicioRoles Roles,
    ICatalogoCuentas Cuentas,
    Func<Task<CatalogoGeografico>> Geografia,
    ContextoSociedadEjercicio Contexto,
    string NombreSociedad,
    Actor Actor,
    SubcuentasRoles? Subcuentas = null,
    ProConta.Contabilidad.Asientos.IAsientosBancoEnlazados? AsientosBanco = null,
    CambioSubcuentaTercero? CambioSubcuenta = null,
    LectorAcreedorSepa? AcreedorSepa = null,
    ProConta.Contabilidad.CentrosCoste.ICatalogoCentrosCoste? CentrosCoste = null,
    BajasFusionesTerceros? BajasFusiones = null,
    RepositorioMandatosSepa? Mandatos = null);

/// <summary>
/// Mandato SEPA en su diálogo (facturacion/remesas-sepa 2026-12-12): referencia, fecha de firma y tipo; <paramref name="Imprimir"/>, si
/// además de guardarlo se quiere el PDF para que lo firme el cliente.
/// </summary>
public sealed record EdicionMandatoSepa(string Referencia, DateTime? FechaFirma, string Tipo, bool Imprimir = false);

/// <summary>Diálogos que piden una decisión al operador (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogos : IDialogosBase
{
    /// <summary>Ventana común «Buscar tercero»; null si se cancela.</summary>
    TerceroEncontrado? ElegirTercero(PeticionTercero peticion);

    /// <summary>Pide nombre y descripción de un perfil nuevo; null si se cancela.</summary>
    (string Nombre, string? Descripcion)? PedirPerfilNuevo(string? nombrePropuesto);

    /// <summary>Buscador de subcuentas del ejercicio de trabajo, filtrado por <paramref name="grupos"/>; null si se cancela.</summary>
    CuentaContable? ElegirCuenta(string titulo, IReadOnlyList<string> grupos) => null;

    /// <summary>
    /// Al fusionar, elige la ficha que se queda entre <paramref name="fichas"/> (título y resumen de sus usos), con
    /// <paramref name="recomendada"/> marcada; devuelve su índice o null si se cancela.
    /// </summary>
    int? ElegirFichaBuena(string titulo, string mensaje, IReadOnlyList<(string Titulo, string Detalle)> fichas, int recomendada) => null;

    /// <summary>
    /// Mandato SEPA del cliente: enseña <paramref name="explicacion"/> y deja cambiar la referencia, la fecha de firma y el tipo;
    /// null si se cancela.
    /// </summary>
    EdicionMandatoSepa? EditarMandatoSepa(string titulo, string explicacion, EdicionMandatoSepa actual) => null;

    /// <summary>
    /// «Nuevo titular…» de la cuenta de <paramref name="cliente"/> (terceros/roles 2026-12-26): nombre, apellidos, DNI o NIE y si se
    /// copian el domicilio y los emails y teléfonos del cliente; null si se cancela.
    /// </summary>
    DatosTitularNuevo? PedirTitularNuevo(string cliente) => null;
}
