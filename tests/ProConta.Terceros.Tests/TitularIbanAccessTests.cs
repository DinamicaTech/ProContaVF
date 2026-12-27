using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.Terceros.Contactos;
using ProConta.Terceros.Roles;

namespace ProConta.Terceros.Tests;

/// <summary>
/// Titular de la cuenta del cliente (Clientes.IdTerceroTitularIban) y fecha de nacimiento del particular (terceros/roles y
/// terceros/tercero 2026-12-26): se guardan con historial, el propio cliente como titular se deja vacío, un titular que ya no existe no se
/// guarda, y bajas y fusiones los respetan.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Terceros")]
public sealed class TitularIbanAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private RepositorioTercerosAccess Repo => new(Bd);
    private CatalogoCuentasAccess Cuentas => new(Bd);
    private BajasFusionesTerceros Bajas => new(Bd, Cuentas, new CambioSubcuentaTercero(Bd, Cuentas, new MotorAsientosAccess(Bd)));

    private Task<int> Contar(string sql, params object?[] p) => Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(sql, p), CultureInfo.InvariantCulture));

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
    }

    private async Task<Tercero> ClienteAsync(string cuenta, string razon = "Cliente inventado SL")
    {
        var alta = await Cuentas.AltaAsync(_ctx, new AltaCuenta(cuenta, razon));
        Assert.True(alta.EsCorrecto, alta.Error?.ToString());
        var t = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = razon, CuentasRoles = new CuentasRolesFicha("T01") };
        t.Roles.Cliente = new RolCliente { Iban = "ES9121000418450200051332" };
        t.CuentasRoles.Cliente = alta.Valor.IdIdentidadContable;
        return await GuardarAsync(t);
    }

    private Task<Tercero> PersonaAsync(string nombre, string apellido) =>
        GuardarAsync(new Tercero { TipoPersona = TipoPersona.Fisica, NombrePersona = nombre, PrimerApellido = apellido });

    private async Task<Tercero> GuardarAsync(Tercero t)
    {
        var r = await Repo.GuardarAsync(t.Clonar(), _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return r.Valor;
    }

    [Fact]
    public async Task ElTitularSeGuardaConSuRelacionYHistorialYSeLeeConSuNombre()
    {
        await PrepararAsync();
        var cliente = await ClienteAsync("4300001");
        var titular = await PersonaAsync("Ana", "Inventada");

        cliente.Roles.Cliente!.IdTerceroTitularIban = titular.IdTercero;
        cliente.Relaciones.Add(new RelacionContacto
        {
            IdTerceroPersona = titular.IdTercero, NombrePersona = titular.Nombre, IdTerceroOrganizacion = cliente.IdTercero, NombreOrganizacion = cliente.Nombre,
            TipoRelacion = "Titular de la cuenta",
        });
        await GuardarAsync(cliente);

        var leido = await Repo.ObtenerAsync(cliente.IdTercero);
        Assert.Equal(titular.IdTercero, leido!.Roles.Cliente!.IdTerceroTitularIban);
        Assert.Equal(titular.Nombre, leido.Roles.Cliente.NombreTitularIban);
        Assert.Contains(leido.Relaciones, r => r.TipoRelacion == "Titular de la cuenta" && r.IdTerceroPersona == titular.IdTercero);
        Assert.Contains(await Repo.HistorialAsync(cliente.IdTercero), h => h.Campo.Contains("TitularIban") && (h.ValorNuevo ?? "").Contains(titular.Nombre));

        leido.Roles.Cliente.IdTerceroTitularIban = null;
        await GuardarAsync(leido);
        Assert.Null((await Repo.ObtenerAsync(cliente.IdTercero))!.Roles.Cliente!.IdTerceroTitularIban);
        Assert.Contains(await Repo.HistorialAsync(cliente.IdTercero), h => h.Campo.Contains("TitularIban") && (h.ValorAntiguo ?? "").Contains(titular.Nombre) && h.ValorNuevo is null);
    }

    [Fact]
    public async Task ElPropioClienteComoTitularSeDejaVacio()
    {
        await PrepararAsync();
        var cliente = await ClienteAsync("4300001");
        cliente.Roles.Cliente!.IdTerceroTitularIban = cliente.IdTercero;
        await GuardarAsync(cliente);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Clientes WHERE IdTerceroTitularIban IS NOT NULL"));
    }

    [Fact]
    public async Task UnTitularQueYaNoExisteNoSeGuardaYDiceQueHacer()
    {
        await PrepararAsync();
        var cliente = await ClienteAsync("4300001");
        cliente.Roles.Cliente!.IdTerceroTitularIban = 999999;
        var r = await Repo.GuardarAsync(cliente, _actor);
        Assert.False(r.EsCorrecto);
        Assert.Equal("Tercero.TitularNoExiste", r.Error!.Codigo);
        Assert.Contains("Titular de la cuenta", r.Error.AccionCorrectora);
    }

    [Fact]
    public async Task LaFechaDeNacimientoSoloSeGuardaEnUnParticularConHistorial()
    {
        await PrepararAsync();
        var persona = await PersonaAsync("Ana", "Inventada");
        persona.FechaNacimiento = new DateTime(1980, 4, 15, 10, 30, 0);
        await GuardarAsync(persona);
        Assert.Equal(new DateTime(1980, 4, 15), (await Repo.ObtenerAsync(persona.IdTercero))!.FechaNacimiento);
        Assert.Contains(await Repo.HistorialAsync(persona.IdTercero), h => h.Campo == "FechaNacimiento" && h.ValorNuevo != null);

        var empresa = await GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Empresa inventada SL", FechaNacimiento = new DateTime(2000, 1, 1) });
        Assert.Null((await Repo.ObtenerAsync(empresa.IdTercero))!.FechaNacimiento);
    }

    [Fact]
    public async Task ElCanalDeLosAvisosSeGuardaConSuHistorialYVacioEsCorreo()
    {
        await PrepararAsync();
        var persona = await PersonaAsync("Ana", "Inventada");
        Assert.Null((await Repo.ObtenerAsync(persona.IdTercero))!.AvisosPor);
        Assert.Equal(CanalesAviso.Correo, CanalesAviso.Texto(null));

        persona.AvisosPor = "whatsapp";
        persona = await GuardarAsync(persona);
        Assert.Equal(CanalesAviso.WhatsApp, (await Repo.ObtenerAsync(persona.IdTercero))!.AvisosPor);
        Assert.Contains(await Repo.HistorialAsync(persona.IdTercero), h => h.Campo == "AvisosPor" && h.ValorAntiguo == "Correo" && h.ValorNuevo == "WhatsApp");

        persona.AvisosPor = CanalesAviso.Correo;
        await GuardarAsync(persona);
        Assert.Null((await Repo.ObtenerAsync(persona.IdTercero))!.AvisosPor);
    }

    [Fact]
    public void UnaFechaDeNacimientoFuturaNoValida()
    {
        var t = new Tercero { TipoPersona = TipoPersona.Fisica, NombrePersona = "Ana", PrimerApellido = "Inventada", FechaNacimiento = DateTime.Today.AddDays(1) };
        var r = t.Validar(null);
        Assert.False(r.EsCorrecto);
        Assert.Contains(r.Errores, e => e.Codigo == "Tercero.NacimientoFuturo");
    }

    [Fact]
    public async Task ElTitularDeOtroClienteNoSeEliminaYAlFusionarPasaALaBuena()
    {
        await PrepararAsync();
        var cliente = await ClienteAsync("4300001");
        var titular = await PersonaAsync("Ana", "Inventada");
        var repetida = await PersonaAsync("Ana", "Inventada");
        repetida.FechaNacimiento = new DateTime(1980, 4, 15);
        await GuardarAsync(repetida);
        cliente.Roles.Cliente!.IdTerceroTitularIban = repetida.IdTercero;
        await GuardarAsync(cliente);

        var d = Assert.Single(await Bajas.DiagnosticarAsync([repetida.IdTercero]));
        Assert.False(d.SePuedeEliminar);
        Assert.Contains("titular de la cuenta", string.Join(" ", d.Impedimentos), StringComparison.OrdinalIgnoreCase);

        var r = await Bajas.FusionarAsync(titular.IdTercero, [repetida.IdTercero], _actor, _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Clientes WHERE IdTercero = ? AND IdTerceroTitularIban = ?", cliente.IdTercero, titular.IdTercero));
        Assert.Equal(new DateTime(1980, 4, 15), (await Repo.ObtenerAsync(titular.IdTercero))!.FechaNacimiento);
    }

    [Fact]
    public async Task SiElClienteSeFusionaConSuTitularElCampoSeVacia()
    {
        await PrepararAsync();
        var cliente = await ClienteAsync("4300001", "Ana Inventada");
        var titular = await PersonaAsync("Ana", "Inventada");
        cliente.Roles.Cliente!.IdTerceroTitularIban = titular.IdTercero;
        await GuardarAsync(cliente);

        var r = await Bajas.FusionarAsync(cliente.IdTercero, [titular.IdTercero], _actor, _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Clientes WHERE IdTerceroTitularIban IS NOT NULL"));
    }
}
