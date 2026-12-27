using ProConta.Terceros.Contactos;
using ProConta.Terceros.Perfiles;

namespace ProConta.Terceros;

/// <summary>Datos mínimos del titular de una cuenta que se crea desde la ficha del cliente («Nuevo titular…», terceros/roles 2026-12-26).</summary>
/// <param name="Nif">DNI o NIE, ya normalizado; vacío si no se conoce.</param>
/// <param name="CopiarDomicilio">Copiar al titular el domicilio principal y los adicionales del cliente.</param>
/// <param name="CopiarContacto">Copiar al titular los emails y teléfonos del cliente.</param>
public sealed record DatosTitularNuevo(string Nombre, string? PrimerApellido, string? SegundoApellido, string? Nif, bool CopiarDomicilio = true, bool CopiarContacto = true);

/// <summary>
/// Fichas nuevas hechas a partir de otra, sin guardar: «Duplicar» del buscador (terceros/tercero 2026-12-26) y el titular de una
/// cuenta creado en caliente desde la ficha del cliente (terceros/roles 2026-12-26).
/// </summary>
public static class CopiasTercero
{
    /// <summary>Lo que se pone delante del nombre y de los apellidos (o de la razón social) de una ficha duplicada.</summary>
    public const string PrefijoCopia = "(copia) ";

    /// <summary>
    /// Ficha nueva con los datos de <paramref name="origen"/>: tipo de persona e identificación, nombre (con «(copia) » delante del nombre y
    /// de cada apellido, o de la razón social), nombre comercial, domicilio principal y adicionales, emails y teléfonos con sus marcas,
    /// personas de contacto sin ficha, perfiles activos, notas y zona fiscal. No copia el NIF (propietario 2026-12-26: «No se copia»), los
    /// roles, las subcuentas, el IBAN ni su titular, las relaciones, los documentos, las tareas, el historial ni la fecha de nacimiento.
    /// </summary>
    public static Tercero Duplicar(Tercero origen)
    {
        var copia = new Tercero
        {
            TipoPersona = origen.TipoPersona,
            TipoIdentificacion = origen.TipoIdentificacion,
            NombreComercial = origen.NombreComercial,
            Telefono = origen.Telefono,
            Email = origen.Email,
            ZonaFiscal = origen.ZonaFiscal,
            Notas = origen.Notas,
            NotasInternas = origen.NotasInternas,
            Activo = true,
        };
        switch (origen.TipoPersona)
        {
            case TipoPersona.Fisica:
                copia.NombrePersona = Prefijar(origen.NombrePersona);
                copia.PrimerApellido = Prefijar(origen.PrimerApellido);
                copia.SegundoApellido = Prefijar(origen.SegundoApellido);
                break;
            case TipoPersona.Juridica or TipoPersona.EntidadSinPersonalidad:
                copia.RazonSocial = Prefijar(origen.RazonSocial);
                break;
            default:
                copia.Nombre = Prefijar(origen.Nombre) ?? "";
                break;
        }
        CopiarDomicilios(origen, copia);
        var grupos = new Dictionary<ContactoLibre, ContactoLibre>(ReferenceEqualityComparer.Instance);
        foreach (var g in origen.ContactosLibres)
        {
            var nuevo = new ContactoLibre { Nombre = g.Nombre, Departamento = g.Departamento };
            grupos[g] = nuevo;
            copia.ContactosLibres.Add(nuevo);
        }
        foreach (var d in origen.DatosContacto)
            copia.DatosContacto.Add(new DatoContacto
            {
                Tipo = d.Tipo, Etiqueta = d.Etiqueta, Valor = d.Valor, Activo = d.Activo, EnvioFacturas = d.EnvioFacturas, EnviosAdministrativos = d.EnviosAdministrativos, WhatsApp = d.WhatsApp,
                ContactoLibre = d.ContactoLibre is { } g && grupos.TryGetValue(g, out var cg) ? cg : null,
            });
        // Solo los perfiles asignados que el catálogo aún admite: uno retirado del catálogo no se puede asignar a una ficha nueva.
        foreach (var p in origen.Perfiles.Where(p => p.Activo && p.PerfilActivo))
            copia.Perfiles.Add(new AsignacionPerfil(p.IdPerfil, p.Nombre, p.Descripcion, p.PerfilActivo) { Activo = true });
        return copia;
    }

    /// <summary>
    /// Ficha nueva del titular de la cuenta de <paramref name="cliente"/>: persona física con el nombre, los apellidos y el DNI o NIE
    /// indicados y, si se pide, el domicilio principal y los adicionales y los emails y teléfonos del cliente. Sin roles: el rol Contacto
    /// se lo da la relación «Titular de la cuenta» al guardar la ficha del cliente.
    /// </summary>
    public static Tercero NuevoTitular(Tercero cliente, DatosTitularNuevo datos)
    {
        var nif = string.IsNullOrWhiteSpace(datos.Nif) ? null : Nucleo.Identificacion.Nif.Normalizar(datos.Nif);
        var titular = new Tercero
        {
            TipoPersona = TipoPersona.Fisica,
            NombrePersona = datos.Nombre.Trim(),
            PrimerApellido = Vacio(datos.PrimerApellido),
            SegundoApellido = Vacio(datos.SegundoApellido),
            Nif = nif,
            TipoIdentificacion = nif is null ? "NIF" : Nucleo.Identificacion.Nif.TipoDe(nif),
            Pais = datos.CopiarDomicilio ? cliente.Pais : "724",
            Activo = true,
        };
        if (datos.CopiarDomicilio) CopiarDomicilios(cliente, titular);
        if (datos.CopiarContacto)
            foreach (var d in cliente.DatosContacto.Where(d => d.ContactoLibre is null))
                titular.DatosContacto.Add(new DatoContacto
                {
                    Tipo = d.Tipo, Etiqueta = d.Etiqueta, Valor = d.Valor, Activo = d.Activo, EnvioFacturas = d.EnvioFacturas, EnviosAdministrativos = d.EnviosAdministrativos,
                });
        return titular;
    }

    private static void CopiarDomicilios(Tercero origen, Tercero destino)
    {
        destino.Pais = origen.Pais;
        destino.CodigoPostal = origen.CodigoPostal;
        destino.Provincia = origen.Provincia;
        destino.Poblacion = origen.Poblacion;
        destino.Direccion = origen.Direccion;
        foreach (var d in origen.Domicilios) destino.Domicilios.Add(d with { IdDomicilio = 0 });
    }

    /// <summary>«(copia) » delante de un texto; vacío sigue vacío.</summary>
    public static string? Prefijar(string? texto) => string.IsNullOrWhiteSpace(texto) ? texto : PrefijoCopia + texto.Trim();

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
