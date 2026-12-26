using ProConta.Terceros.Contactos;
using ProConta.Terceros.Perfiles;
using ProConta.Terceros.Roles;
using ProConta.Terceros.UI.Logica;

namespace ProConta.Terceros.UI.Tests;

[Trait("Area", "Terceros")]
public class GestorFichasTests
{
    private static FichaAbierta F(int clave, long orden, bool cambios = false) => new(clave, orden, cambios);

    [Fact]
    public void UnaFichaYaAbiertaSoloSeActiva() =>
        Assert.Equal(new DecisionApertura(AccionApertura.Activar, 7), GestorFichas.Decidir([F(7, 1)], 7));

    [Fact]
    public void ConSitioSeAbreOtra()
    {
        Assert.Equal(AccionApertura.Abrir, GestorFichas.Decidir([F(1, 1), F(2, 2), F(3, 3), F(4, 4)], 9).Accion);
        Assert.Equal(AccionApertura.Abrir, GestorFichas.Decidir([], null).Accion);
    }

    [Fact]
    public void LaSextaSustituyeALaMasAntiguaSinCambios()
    {
        var abiertas = new[] { F(10, 1, cambios: true), F(11, 2), F(12, 3), F(13, 4, cambios: true), F(14, 5) };
        Assert.Equal(new DecisionApertura(AccionApertura.Sustituir, 11), GestorFichas.Decidir(abiertas, 99));
        Assert.Equal(new DecisionApertura(AccionApertura.Sustituir, 11), GestorFichas.Decidir(abiertas, null)); // también una ficha nueva
    }

    [Fact]
    public void SiTodasTienenCambiosNoSeAbre() =>
        Assert.Equal(AccionApertura.Rechazar, GestorFichas.Decidir(Enumerable.Range(1, 5).Select(i => F(i, i, cambios: true)).ToList(), 99).Accion);
}

[Trait("Area", "Terceros")]
public class CambiosFichaTests
{
    private static Tercero Base()
    {
        var t = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Talleres Sintéticos, S.L.", Pais = "724", CodigoPostal = "46980" };
        t.DatosContacto.Add(new DatoContacto { Tipo = TipoDatoContacto.Email, Valor = "facturas@ejemplo.test", EnvioFacturas = true });
        t.Roles.Cliente = new RolCliente();
        t.AsignarPerfil(new Perfil(1, "Proveedor homologado", null, true));
        return t;
    }

    [Fact]
    public void SinTocarNadaNoHayCambios() => Assert.Empty(CambiosFicha.Comparar(Base(), Base().Clonar()));

    [Fact]
    public void CadaCambioSeCuentaEnSuPestana()
    {
        var original = Base();
        var editada = original.Clonar();
        editada.RazonSocial = "Talleres Sintéticos Nuevos, S.L.";
        editada.CodigoPostal = "46988";
        editada.DatosContacto[0].EnvioFacturas = false;
        editada.DatosContacto.Add(new DatoContacto { Tipo = TipoDatoContacto.Telefono, Valor = "961 234 567" });
        editada.Roles.Cliente!.Activo = false;
        editada.RetirarPerfil(1);
        editada.NotasInternas = "Revisar tarifas";
        var cambios = CambiosFicha.Comparar(original, editada);
        Assert.Equal(7, cambios.Count);
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Tercero && c.Descripcion == "Razón social");
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Tercero && c.Descripcion.Contains("CP"));
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Tercero && c.Descripcion.StartsWith("Email"));
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Tercero && c.Descripcion.StartsWith("Teléfono añadido"));
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Roles && c.Descripcion == "Rol Cliente desactivado");
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Perfiles && c.Descripcion.StartsWith("Perfil retirado"));
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Notas && c.Descripcion == "Notas internas");
    }

    [Fact]
    public void LaFechaDeNacimientoYElTitularDeLaCuentaSeCuentanEnSuPestana()
    {
        // terceros/tercero y terceros/roles 2026-12-26.
        var original = Base();
        var editada = original.Clonar();
        editada.FechaNacimiento = new DateTime(1980, 4, 15);
        editada.Roles.Cliente!.IdTerceroTitularIban = 5;
        editada.Roles.Cliente.Iban = "ES9121000418450200051332";
        var cambios = CambiosFicha.Comparar(original, editada);
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Tercero && c.Descripcion == "Fecha de nacimiento");
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Roles && c.Descripcion == "Cliente · Titular de la cuenta");
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Roles && c.Descripcion == "Cliente · IBAN");
    }

    [Fact]
    public void ElDeudorDelMandatoEsElTitularConSuNifOElPropioClienteSinNif()
    {
        var cliente = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Cliente inventado SL", Nif = "B00000000", Direccion = "Calle Falsa 1", Pais = "724" };
        var titular = new Tercero { TipoPersona = TipoPersona.Fisica, NombrePersona = "Ana", PrimerApellido = "Inventada", Nif = "00000000T", Direccion = "Calle Otra 2", Pais = "724" };
        var (nombre, nif, domicilio) = ProConta.Terceros.UI.VistaModelos.FichaTerceroVM.DeudorMandato(cliente, "Cliente inventado SL", titular);
        Assert.Equal(("Ana Inventada", "00000000T", "Calle Otra 2", "España"), (nombre, nif, domicilio.Direccion, domicilio.Pais));
        var (propio, sinNif, suyo) = ProConta.Terceros.UI.VistaModelos.FichaTerceroVM.DeudorMandato(cliente, "Cliente inventado SL", null);
        Assert.Equal(("Cliente inventado SL", null, "Calle Falsa 1"), (propio, sinNif, suyo.Direccion));
    }

    [Fact]
    public void ElRolEmpleadoSuCodigoYSu465SeCuentanEnRoles()
    {
        var original = Base();
        original.CuentasRoles = new CuentasRolesFicha("T01");
        var editada = original.Clonar();
        editada.Roles.Empleado = new RolEmpleado("T01") { CodigoTrabajador = "000123" };
        editada.CuentasRoles!.Empleado = 77;
        var cambios = CambiosFicha.Comparar(original, editada);
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Roles && c.Descripcion == "Rol Empleado activado");
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Roles && c.Descripcion.StartsWith("Empleado · Código en la gestoría"));
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Roles && c.Descripcion == "Cuenta 465 del empleado");

        var deBaja = editada.Clonar();
        deBaja.Roles.Empleado!.Activo = false;
        Assert.Contains(CambiosFicha.Comparar(editada, deBaja), c => c.Descripcion == "Rol Empleado desactivado");
    }

    [Fact]
    public void DeshacerAManoElCambioLoQuitaDeLaLista()
    {
        var original = Base();
        var editada = original.Clonar();
        editada.RazonSocial = "Otra";
        Assert.Single(CambiosFicha.Comparar(original, editada));
        editada.RazonSocial = "Talleres Sintéticos, S.L. ";
        Assert.Empty(CambiosFicha.Comparar(original, editada)); // los espacios de los extremos no cuentan
    }

    [Fact]
    public void CerrarUnaRelacionYCambiarUnaCuentaSonCambios()
    {
        var original = Base();
        original.CuentasRoles = new CuentasRolesFicha("T01") { Cliente = 5 };
        var relacion = new RelacionContacto { IdTerceroPersona = 3, NombrePersona = "Lucía", NombreOrganizacion = "Talleres" };
        typeof(RelacionContacto).GetProperty(nameof(RelacionContacto.IdRelacionContacto))!.SetValue(relacion, 8);
        original.Relaciones.Add(relacion);
        var editada = original.Clonar();
        editada.Relaciones[0].FechaFin = new DateTime(2026, 11, 1);
        editada.CuentasRoles!.Cliente = 6;
        var cambios = CambiosFicha.Comparar(original, editada);
        Assert.Contains(cambios, c => c.Descripcion.StartsWith("Relación cerrada"));
        Assert.Contains(cambios, c => c.Pestana == PestanaFicha.Roles && c.Descripcion == "Cuenta de cliente");
    }
}

[Trait("Area", "Terceros")]
public class DestinatariosFichaTests
{
    private static DatoContacto Email(string v, bool activo = true, bool facturas = false, bool admin = false) =>
        new() { Tipo = TipoDatoContacto.Email, Valor = v, Activo = activo, EnvioFacturas = facturas, EnviosAdministrativos = admin };

    [Fact]
    public void ConEmailsMarcadosNoHayImplicitosNiAvisos()
    {
        var e = DestinatariosFicha.Calcular([Email("facturas@ejemplo.test", facturas: true), Email("admin@ejemplo.test", admin: true), Email("viejo@ejemplo.test", activo: false, facturas: true)]);
        Assert.Empty(e.FacturasImplicitas);
        Assert.Empty(e.AdministrativosImplicitos);
        Assert.Null(e.AvisoFacturas);
        Assert.Null(e.AvisoAdministrativos);
    }

    [Fact]
    public void ElUnicoEmailActivoRecibeSinEstarMarcadoYSeActualizaAlEditar()
    {
        var a = Email("a@ejemplo.test");
        var datos = new List<DatoContacto> { a, Email("b@ejemplo.test", activo: false) };
        var e = DestinatariosFicha.Calcular(datos);
        Assert.True(e.RecibeImplicito(a, FinalidadEnvio.Facturas));
        Assert.True(e.RecibeImplicito(a, FinalidadEnvio.Administrativos));

        var b = Email("b@ejemplo.test");
        datos.Add(b);
        e = DestinatariosFicha.Calcular(datos);
        Assert.False(e.RecibeImplicito(a, FinalidadEnvio.Facturas));
        Assert.Contains("ninguno marcado", e.AvisoFacturas);

        b.EnvioFacturas = true;
        e = DestinatariosFicha.Calcular(datos);
        Assert.Null(e.AvisoFacturas);
        Assert.Empty(e.FacturasImplicitas);
        Assert.NotNull(e.AvisoAdministrativos); // administrativos sigue sin marcar
    }

    [Fact]
    public void SinEmailsNoHayAvisoEnLaColumna() => Assert.Null(DestinatariosFicha.Calcular([]).AvisoFacturas);
}

[Trait("Area", "Terceros")]
public class ValidacionFichaTests
{
    private sealed record Dom(string Etiqueta, string? Pais, string? CodigoPostal, string? Direccion, string? TipoDomicilio, bool EsPrincipal) : IDomicilioEditable;

    [Fact]
    public void ElCodigoPostalEspanolTieneCincoDigitos()
    {
        Assert.NotNull(ValidacionFicha.ErrorCodigoPostal("724", "4698", "Fiscal"));
        Assert.Null(ValidacionFicha.ErrorCodigoPostal("724", "46980", "Fiscal"));
        Assert.Null(ValidacionFicha.ErrorCodigoPostal("250", "F-75001", "Fiscal")); // fuera de España no se comprueba
    }

    [Fact]
    public void LosErroresSeAsignanASuCampoYPestana()
    {
        var t = new Tercero { TipoPersona = TipoPersona.Juridica };
        t.DatosContacto.Add(new DatoContacto { Tipo = TipoDatoContacto.Email, Valor = "administracion@talleresalbora" });
        var dom = new Dom("Fiscal", "724", "4698", "Calle", "FISCAL", false);
        var errores = ValidacionFicha.Revisar(t, [dom]);
        Assert.Contains(errores, e => e.Pestana == PestanaFicha.Tercero && e.Campo == "RazonSocial" && ReferenceEquals(e.Objeto, t));
        Assert.Contains(errores, e => e.Pestana == PestanaFicha.Tercero && e.Campo == "CodigoPostal" && ReferenceEquals(e.Objeto, dom));
        Assert.Contains(errores, e => e.Pestana == PestanaFicha.Tercero && e.Campo == "Valor" && e.Mensaje.Contains("administracion@talleresalbora"));
    }

    [Fact]
    public void LaZonaFiscalEsObligatoriaSoloAlDarDeAltaUnProveedor()
    {
        var t = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Proveedor inventado SL" };
        t.Roles.Proveedor = new RolProveedor();
        var error = Assert.Single(ValidacionFicha.Revisar(t, [], proveedorNuevo: true), e => e.Campo == "ZonaFiscal");
        Assert.Equal(PestanaFicha.Tercero, error.Pestana);
        // Un proveedor antiguo sin zona no impide guardar: sale en el aviso de Inicio.
        Assert.DoesNotContain(ValidacionFicha.Revisar(t, [], proveedorNuevo: false), e => e.Campo == "ZonaFiscal");
        t.ZonaFiscal = ProConta.Nucleo.Identificacion.ZonaFiscal.UnionEuropea;
        Assert.DoesNotContain(ValidacionFicha.Revisar(t, [], proveedorNuevo: true), e => e.Campo == "ZonaFiscal");
    }

    [Theory]
    [InlineData("01/03/2021", 2021, 3, 1)]
    [InlineData("1-3-2021", 2021, 3, 1)]
    [InlineData("01032021", 2021, 3, 1)]
    public void LeeFechasEscritasDeVariasFormas(string texto, int a, int m, int d)
    {
        Assert.True(ValidacionFicha.LeerFecha(texto, out var f));
        Assert.Equal(new DateTime(a, m, d), f);
    }

    [Fact]
    public void UnaFechaMalEscritaSeRechazaYUnaVaciaNo()
    {
        Assert.False(ValidacionFicha.LeerFecha("31/02/2026", out _));
        Assert.True(ValidacionFicha.LeerFecha("", out var vacia));
        Assert.Null(vacia);
    }
}
