using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Busqueda;
using ProConta.Terceros.Contactos;
using ProConta.Terceros.Roles;
using ProConta.Terceros.UI.Logica;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;

namespace ProConta.Terceros.UI.VistaModelos;

/// <summary>
/// Titular de la cuenta del cliente (terceros/roles 2026-12-26), fecha de nacimiento de los particulares y ficha duplicada
/// (terceros/tercero 2026-12-26).
/// </summary>
public sealed partial class FichaTerceroVM
{
    /// <summary>Tipo de la relación que une al titular de la cuenta con el cliente (terceros/contactos 2026-12-26).</summary>
    public const string RelacionTitular = "Titular de la cuenta";

    // ---------- fecha de nacimiento ----------
    private string? _textoNacimiento;
    private string? _errorNacimiento;

    /// <summary>Fecha de nacimiento del particular, como día/mes/año; vacía si no se conoce.</summary>
    public string TextoFechaNacimiento
    {
        get => _textoNacimiento ?? T.FechaNacimiento?.ToString("dd/MM/yyyy") ?? "";
        set
        {
            var texto = value ?? "";
            if (texto == TextoFechaNacimiento) return;
            _textoNacimiento = texto;
            if (ValidacionFicha.LeerFecha(texto, out var fecha))
            {
                _errorNacimiento = null;
                T.FechaNacimiento = fecha?.Date;
                _textoNacimiento = null;
            }
            else _errorNacimiento = $"«{texto.Trim()}» no es una fecha: escríbela como día/mes/año (por ejemplo 15/4/1980) o déjala vacía.";
            Avisar(nameof(TextoFechaNacimiento));
            CambiadoAqui(nameof(TextoFechaNacimiento));
        }
    }

    private void OlvidarTextoNacimiento()
    {
        _textoNacimiento = null;
        _errorNacimiento = null;
    }

    private IEnumerable<ErrorFicha> ErroresNacimiento()
    {
        if (_errorNacimiento is { } e && EsFisica) yield return new(PestanaFicha.Tercero, T, nameof(TextoFechaNacimiento), e);
    }

    // ---------- titular de la cuenta ----------

    /// <summary>Nombre del titular de la cuenta; vacío si es el propio cliente (la ficha enseña entonces «El propio cliente» en gris).</summary>
    public string NombreTitularIban => T.Roles.Cliente?.IdTerceroTitularIban is null ? "" : T.Roles.Cliente.NombreTitularIban?.Trim() ?? $"Tercero {T.Roles.Cliente.IdTerceroTitularIban}";

    public bool SinTitularIban => T.Roles.Cliente?.IdTerceroTitularIban is null;

    public string AyudaTitularIban => SinTitularIban
        ? "Titular de la cuenta del IBAN: vacío, es el propio cliente. Si la cuenta es de otra persona (un familiar, el pagador), elígela con la lupa o créala con «Nuevo titular…»: los mandatos SEPA y los recibos irán a su nombre"
        : $"La cuenta es de {NombreTitularIban}: los mandatos SEPA y los recibos van a su nombre. Supr la vacía (el titular vuelve a ser el cliente); la lupa elige otro";

    private ICommand? _elegirTitular, _quitarTitular, _nuevoTitular, _abrirTitular;

    /// <summary>Lupa del titular: la ventana común «Buscar tercero».</summary>
    public ICommand ElegirTitularCommand => _elegirTitular ??= new ComandoDelegado(ElegirTitular, () => ClienteActivo);

    /// <summary>Supr en el campo del titular: el titular vuelve a ser el propio cliente.</summary>
    public ICommand QuitarTitularCommand => _quitarTitular ??= new ComandoDelegado(QuitarTitular, () => ClienteActivo && !SinTitularIban);

    /// <summary>«Nuevo titular…»: crea al momento la ficha del titular con los datos mínimos y la asigna.</summary>
    public ICommand NuevoTitularCommand => _nuevoTitular ??= new ComandoDelegado(() => _ = NuevoTitularAsync(), () => ClienteActivo);

    /// <summary>Abre la ficha del titular.</summary>
    public ICommand AbrirTitularCommand => _abrirTitular ??= new ComandoDelegado(() =>
    {
        if (T.Roles.Cliente?.IdTerceroTitularIban is int id) AbrirOtraFicha(id);
    }, () => !SinTitularIban);

    private void ElegirTitular()
    {
        if (T.Roles.Cliente is null) return;
        var elegido = Dialogos.ElegirTercero(new PeticionTercero("Titular de la cuenta")
        {
            Explicacion = $"Elige la persona u organización titular de la cuenta de {NombreCabecera}. Si es el propio cliente, deja el campo vacío. " +
                "Se añade también la relación «Titular de la cuenta» en la pestaña Tercero.",
            Admite = t => t.IdTercero != T.IdTercero,
            SiNoEsta = "Si aún no tiene ficha, cierra esta ventana y pulsa «Nuevo titular…».",
        });
        if (elegido is null) return;
        if (elegido.IdTercero == T.IdTercero && !T.EsNuevo)
        {
            // El propio cliente: el campo se deja vacío (terceros/roles 2026-12-26).
            QuitarTitular();
            AvisoEstado("El titular es el propio cliente: el campo queda vacío.");
            return;
        }
        AsignarTitular(elegido.IdTercero, elegido.Nombre);
    }

    /// <summary>
    /// Pone el titular de la cuenta y, si la ficha no tiene ya una relación vigente igual, añade la relación «Titular de la cuenta»
    /// (persona = titular, organización = este cliente), que se guarda con la ficha (propietario 2026-12-26: «Sí»).
    /// </summary>
    internal void AsignarTitular(int idTitular, string nombre)
    {
        if (T.Roles.Cliente is not { } c) return;
        var anterior = c.IdTerceroTitularIban;
        if (anterior is int a && a != idTitular) QuitarRelacionNuevaTitular(a);
        c.IdTerceroTitularIban = idTitular;
        c.NombreTitularIban = nombre.Trim();
        var hoy = DateTime.Today;
        if (!T.Relaciones.Any(r => r.IdTerceroPersona == idTitular && r.IdTerceroOrganizacion == T.IdTercero && r.EsVigente(hoy)
                && string.Equals(r.TipoRelacion.Trim(), RelacionTitular, StringComparison.OrdinalIgnoreCase)))
        {
            var r = new RelacionContacto
            {
                IdTerceroPersona = idTitular, NombrePersona = nombre.Trim(), IdTerceroOrganizacion = T.IdTercero, NombreOrganizacion = NombreCabecera,
                TipoRelacion = RelacionTitular, FechaInicio = hoy,
            };
            T.Relaciones.Add(r);
            Relaciones.Add(new RelacionVM(this, r));
        }
        AvisarTitular();
    }

    private void QuitarTitular()
    {
        if (T.Roles.Cliente is not { IdTerceroTitularIban: int id } c) return;
        QuitarRelacionNuevaTitular(id);
        c.IdTerceroTitularIban = null;
        c.NombreTitularIban = null;
        AvisarTitular();
    }

    /// <summary>La relación «Titular de la cuenta» que esta edición había añadido (aún sin guardar) se quita con el titular; una guardada se conserva.</summary>
    private void QuitarRelacionNuevaTitular(int idTitular)
    {
        foreach (var vm in Relaciones.Where(v => v.EsNueva && v.Relacion.IdTerceroPersona == idTitular
                     && string.Equals(v.Relacion.TipoRelacion.Trim(), RelacionTitular, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            T.Relaciones.Remove(vm.Relacion);
            Relaciones.Remove(vm);
        }
    }

    private void AvisarTitular()
    {
        Avisar(nameof(NombreTitularIban), nameof(SinTitularIban), nameof(AyudaTitularIban), nameof(HayRelaciones));
        CambiadoAqui("TitularIban");
    }

    private async Task NuevoTitularAsync()
    {
        if (T.Roles.Cliente is null) return;
        var datos = Dialogos.PedirTitularNuevo(NombreCabecera);
        if (datos is null) return;
        try
        {
            var titular = CopiasTercero.NuevoTitular(T, datos);
            var r = await Servicios.Repositorio.GuardarAsync(titular, Servicios.Actor);
            if (!r.EsCorrecto)
            {
                Dialogos.MostrarErrores("No he podido crear la ficha del titular", r.Errores,
                    "No he creado nada: corrige el dato que se indica y vuelve a pulsar «Nuevo titular…».");
                return;
            }
            AsignarTitular(r.Valor.IdTercero, r.Valor.Nombre);
            _modulo?.TercerosCambiados();
            AvisoEstado($"He creado la ficha de {r.Valor.Nombre} y la he puesto como titular de la cuenta; la relación se guarda con esta ficha.");
        }
        catch (ExcepcionDatos ex)
        {
            MostrarError("No he podido crear la ficha del titular", ex.Error);
        }
    }

    // ---------- mandato SEPA ----------

    /// <summary>
    /// Deudor del mandato SEPA (terceros/roles/mandato-sepa 2026-12-26): el titular de la cuenta, con su nombre, su NIF y su domicilio,
    /// cuando la ficha lo indica; si no, el cliente con su nombre y su domicilio, como hasta ahora.
    /// </summary>
    internal static (string Nombre, string? Nif, DomicilioSepa Domicilio) DeudorMandato(Tercero cliente, string nombreCliente, Tercero? titular)
    {
        var t = titular ?? cliente;
        var nombre = titular is null ? nombreCliente : (titular.NombreCalculado() is { Length: > 0 } n ? n : titular.Nombre).Trim();
        var domicilio = new DomicilioSepa(t.Direccion?.Trim() ?? "", t.CodigoPostal?.Trim() ?? "", t.Poblacion?.Trim() ?? "", t.Provincia?.Trim() ?? "",
            Paises.EsEspana(t.Pais) ? "España" : Paises.Nombre(t.Pais));
        return (nombre, titular is null ? null : string.IsNullOrWhiteSpace(titular.Nif) ? null : titular.Nif.Trim(), domicilio);
    }

    // ---------- duplicar ----------

    /// <summary>
    /// Ficha nueva, sin guardar, con los datos de otra («Duplicar» del buscador, terceros/tercero 2026-12-26): ver
    /// <see cref="CopiasTercero.Duplicar"/>. Solo se crea al pulsar Guardar.
    /// </summary>
    internal async Task DuplicarAsync(int idOrigen)
    {
        Estado = EstadoVista.Cargando;
        TituloEstado = "Preparando la copia…";
        try
        {
            Geografia ??= await Servicios.Geografia();
            _catalogoPerfiles = await Servicios.Perfiles.ListarAsync();
            await CargarFormasPagoAsync();
            var origen = await Servicios.Repositorio.ObtenerAsync(idOrigen);
            if (origen is null)
            {
                Estado = EstadoVista.Error;
                TituloEstado = "Este tercero ya no existe";
                MensajeEstado = $"No encuentro el tercero {idOrigen} para duplicarlo: puede que lo hayan borrado. Cierra esta pestaña y búscalo de nuevo en Terceros.";
                return;
            }
            var copia = CopiasTercero.Duplicar(origen);
            copia.CuentasRoles = new CuentasRolesFicha(Servicios.Contexto.IdSociedad);
            // La ficha original es una vacía: todo lo copiado cuenta como cambio pendiente y cerrar la pestaña avisa.
            _original = new Tercero { CuentasRoles = new CuentasRolesFicha(Servicios.Contexto.IdSociedad) };
            _rolNuevo = null;
            await CargarOperadorAsync(null);
            T = copia;
            _zonaManual = copia.ZonaFiscal is not null;
            _motivoZona = null;
            OlvidarTextoNacimiento();
            Reconstruir();
            await ResolverCuentasAsync();
            Estado = EstadoVista.Contenido;
            PestanaActiva = (int)PestanaFicha.Tercero;
            AvisoEstado($"Copia de {origen.Nombre} preparada: revisa los datos, escribe su NIF y pulsa Guardar para crearla.");
        }
        catch (ExcepcionDatos ex)
        {
            Estado = EstadoVista.Error;
            TituloEstado = "No he podido duplicar la ficha";
            MensajeEstado = ex.Error.TextoOperador();
        }
    }
}
