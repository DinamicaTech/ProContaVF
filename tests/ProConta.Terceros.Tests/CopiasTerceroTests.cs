using ProConta.Terceros.Contactos;
using ProConta.Terceros.Perfiles;
using ProConta.Terceros.Roles;

namespace ProConta.Terceros.Tests;

/// <summary>«Duplicar» del buscador (terceros/tercero 2026-12-26) y titular nuevo de la cuenta (terceros/roles 2026-12-26). Datos inventados.</summary>
[Trait("Area", "Terceros")]
public class CopiasTerceroTests
{
    private static Tercero Origen()
    {
        var t = new Tercero
        {
            TipoPersona = TipoPersona.Fisica, NombrePersona = "Ana", PrimerApellido = "Inventada", SegundoApellido = "Ficticia", Nif = "00000000T", TipoIdentificacion = "NIF",
            NombreComercial = "Ana Pruebas", Pais = "724", CodigoPostal = "08001", Poblacion = "Barcelona", Provincia = "Barcelona", Direccion = "Calle Falsa 1",
            FechaNacimiento = new DateTime(1980, 4, 15), Notas = "Nota inventada",
        };
        t.Domicilios.Add(new Domicilio(7, "Envío", "Calle Otra 2", "08002", "Barcelona", "Barcelona", "724"));
        var grupo = new ContactoLibre { Nombre = "Persona inventada" };
        t.ContactosLibres.Add(grupo);
        t.DatosContacto.Add(new DatoContacto { Tipo = TipoDatoContacto.Email, Valor = "ana@ejemplo.invalid", EnvioFacturas = true });
        t.DatosContacto.Add(new DatoContacto { Tipo = TipoDatoContacto.Telefono, Valor = "600000000", ContactoLibre = grupo });
        t.Perfiles.Add(new AsignacionPerfil(3, "Perfil inventado", null, true) { Activo = true });
        t.Perfiles.Add(new AsignacionPerfil(4, "Perfil retirado", null, false) { Activo = true });
        t.Roles.Cliente = new RolCliente { Iban = "ES9121000418450200051332", IdTerceroTitularIban = 5 };
        t.Relaciones.Add(new RelacionContacto { IdTerceroPersona = 5, IdTerceroOrganizacion = 1, TipoRelacion = "Titular de la cuenta" });
        return t;
    }

    [Fact]
    public void DuplicarPoneCopiaDelanteYNoCopiaNifRolesRelacionesNiNacimiento()
    {
        var copia = CopiasTercero.Duplicar(Origen());
        Assert.Equal(("(copia) Ana", "(copia) Inventada", "(copia) Ficticia"), (copia.NombrePersona, copia.PrimerApellido, copia.SegundoApellido));
        Assert.Null(copia.Nif);
        Assert.Null(copia.FechaNacimiento);
        Assert.Null(copia.Roles.Cliente);
        Assert.Empty(copia.Relaciones);
        Assert.Equal(0, copia.IdTercero);
        Assert.Equal(("Calle Falsa 1", "08001", "Ana Pruebas", "Nota inventada"), (copia.Direccion, copia.CodigoPostal, copia.NombreComercial, copia.Notas));
        var dom = Assert.Single(copia.Domicilios);
        Assert.Equal((0, "Calle Otra 2"), (dom.IdDomicilio, dom.Direccion));
        Assert.Equal(2, copia.DatosContacto.Count);
        Assert.True(copia.DatosContacto.Single(d => d.Tipo == TipoDatoContacto.Email).EnvioFacturas);
        // El teléfono sigue con su persona de contacto, que es la copiada (no la del origen).
        Assert.Same(Assert.Single(copia.ContactosLibres), copia.DatosContacto.Single(d => d.Tipo == TipoDatoContacto.Telefono).ContactoLibre);
        Assert.Equal([3], copia.Perfiles.Select(p => p.IdPerfil));
    }

    [Fact]
    public void DuplicarUnaEmpresaPrefijaLaRazonSocial()
    {
        var copia = CopiasTercero.Duplicar(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Empresa inventada SL", Nif = "B00000000" });
        Assert.Equal("(copia) Empresa inventada SL", copia.RazonSocial);
        Assert.Null(copia.Nif);
    }

    [Fact]
    public void ElTitularNuevoEsParticularConSuDniYCopiaLoPedido()
    {
        var t = CopiasTercero.NuevoTitular(Origen(), new DatosTitularNuevo(" Luis ", "Inventado", "", "x1234567l"));
        Assert.Equal((TipoPersona.Fisica, "Luis", "Inventado", null), (t.TipoPersona!.Value, t.NombrePersona, t.PrimerApellido, t.SegundoApellido));
        Assert.Equal("X1234567L", t.Nif);
        Assert.Equal("NIE", t.TipoIdentificacion);
        Assert.Equal("Calle Falsa 1", t.Direccion);
        Assert.Single(t.Domicilios);
        // Solo los emails y teléfonos del propio cliente, no los de sus personas de contacto.
        Assert.Equal(["ana@ejemplo.invalid"], t.DatosContacto.Select(d => d.Valor));
        Assert.False(t.Roles.EsCliente || t.Roles.EsProveedor || t.Roles.EsContacto);

        var sin = CopiasTercero.NuevoTitular(Origen(), new DatosTitularNuevo("Luis", null, null, null, CopiarDomicilio: false, CopiarContacto: false));
        Assert.Null(sin.Direccion);
        Assert.Empty(sin.Domicilios);
        Assert.Empty(sin.DatosContacto);
        Assert.Equal("724", sin.Pais);
    }

    [Fact]
    public void ElMandatoConTitularMuestraSuNif()
    {
        var d = new DatosMandatoSepa("1234", "Titular Inventada", new DomicilioSepa("Calle Falsa 1", "08001", "Barcelona", "Barcelona", "España"), "ES9121000418450200051332",
            new AcreedorSepa("Sociedad de Prueba SL", "B00000000", new DomicilioSepa("Avenida Inventada 2", "08860", "Castelldefels", "Barcelona", "España")),
            new DateTime(2026, 12, 26), NifDeudor: "00000000T");
        var html = MandatoSepa.Html(d);
        Assert.Contains("Titular Inventada", html);
        Assert.Contains("00000000T", html);
        Assert.DoesNotContain("00000000T", MandatoSepa.Html(d with { NifDeudor = null }));
    }
}
