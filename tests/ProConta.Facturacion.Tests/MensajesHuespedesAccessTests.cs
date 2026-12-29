using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Ventas;
using ProConta.Pruebas.Access;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Mensajes a huéspedes contra una copia de pruebas con datos sintéticos (facturacion/reservas/mensajes-a-huespedes): sin nada guardado valen los textos
/// de fábrica; un mensaje marcado como pegado está al día hasta que cambia su texto o un dato del piso que usa; cada piso lleva su marca.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class MensajesHuespedesAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private Task<int> PisoAsync(string codigo) => Bd.EjecutarAsync(async s =>
    {
        var tipo = Convert.ToInt32(await s.EscalarAsync("SELECT MIN(IdTipoActivo) FROM TiposActivo"));
        await s.EjecutarAsync(
            "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, DeterioroAcumulado, " +
            "ValorContable, EstadoCalculo, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", tipo, codigo, "Piso " + codigo, new DateTime(2020, 1, 1), (byte)1, true, 0m, 0m, 0m, 0m, (byte)0, false, 0);
        return await s.UltimoIdAsync();
    });

    [Fact]
    public async Task LoPegadoEstaAlDiaHastaQueCambiaElTextoOUnDatoDelPiso()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        var (a, b) = (await PisoAsync("A"), await PisoAsync("B"));
        var servicio = new ServicioMensajesHuespedes(Bd);

        // Sin nada guardado: textos de fábrica, el 5 en español sin pegar y en alemán sin traducir.
        var e = await servicio.LeerAsync("T01");
        Assert.Empty(e.Textos);
        Assert.NotNull(e.Texto("5", "es"));
        Assert.Null(e.Texto("5", "de"));
        Assert.Equal(EstadoPegadoMensaje.SinPegar, e.Estado("5", a, "es"));
        Assert.Equal(EstadoPegadoMensaje.SinTraducir, e.Estado("5", a, "de"));

        // Datos del piso A y marca de pegado del 5 en español.
        await servicio.GuardarDatoPisoAsync("T01", a, "CAJA", "0000");
        await servicio.GuardarDatoPisoAsync("T01", a, "WIFI_RED", "RedA");
        e = await servicio.LeerAsync("T01");
        var texto = e.Texto("5", "es")!;
        await servicio.MarcarPegadoAsync("T01", "5", a, "es", FormatoMensajeHuesped.Huella(texto.Asunto, texto.Cuerpo, e.Datos(a)), "Ronald");
        e = await servicio.LeerAsync("T01");
        Assert.Equal(EstadoPegadoMensaje.AlDia, e.Estado("5", a, "es"));
        Assert.Equal(EstadoPegadoMensaje.SinPegar, e.Estado("5", b, "es"));

        // Cambiar un dato que el 5 usa lo deja «cambiado»; volver a ponerlo, al día otra vez.
        await servicio.GuardarDatoPisoAsync("T01", a, "CAJA", "1234");
        Assert.Equal(EstadoPegadoMensaje.Cambiado, (await servicio.LeerAsync("T01")).Estado("5", a, "es"));
        await servicio.GuardarDatoPisoAsync("T01", a, "CAJA", "0000");
        Assert.Equal(EstadoPegadoMensaje.AlDia, (await servicio.LeerAsync("T01")).Estado("5", a, "es"));

        // Cambiar el texto también; con emojis, que se guardan tal cual.
        await servicio.GuardarTextoAsync("T01", "5", "es", "Cómo entrar", "🔑 Caja: {Código de la caja de llaves}\n\n**Wifi** {Wifi red}", "Ronald");
        e = await servicio.LeerAsync("T01");
        Assert.Equal(EstadoPegadoMensaje.Cambiado, e.Estado("5", a, "es"));
        Assert.Equal("🔑 Caja: {Código de la caja de llaves}\n\n**Wifi** {Wifi red}", e.Texto("5", "es")!.Cuerpo.Replace("\r\n", "\n"));
        Assert.NotNull(e.Texto("5", "es")!.FechaCambio);

        // Una traducción nueva queda sin pegar; borrar el texto guardado devuelve el de fábrica.
        await servicio.GuardarTextoAsync("T01", "5", "de", "So kommen Sie rein", "Hallo", "Ronald");
        Assert.Equal(EstadoPegadoMensaje.SinPegar, (await servicio.LeerAsync("T01")).Estado("5", a, "de"));
        await servicio.GuardarTextoAsync("T01", "5", "es", "", "", "Ronald");
        e = await servicio.LeerAsync("T01");
        Assert.Null(e.Texto("5", "es")!.FechaCambio);
        Assert.Equal(EstadoPegadoMensaje.AlDia, e.Estado("5", a, "es"));

        // Quitar la marca y borrar un dato.
        await servicio.DesmarcarPegadoAsync(a, "5", "es");
        await servicio.GuardarDatoPisoAsync("T01", a, "WIFI_RED", " ");
        e = await servicio.LeerAsync("T01");
        Assert.Equal(EstadoPegadoMensaje.SinPegar, e.Estado("5", a, "es"));
        Assert.False(e.Datos(a).ContainsKey("WIFI_RED"));
    }
}
