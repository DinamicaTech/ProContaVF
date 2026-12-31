using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Documentos;
using ProConta.Pruebas.Access;

namespace ProConta.Documentos.Tests;

/// <summary>A quién se manda un documento desde Documentos (integraciones/whatsapp E7c).</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Documentos")]
public sealed class DestinatariosDocumentosAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    public void Dispose() => _copia.Dispose();
    private IBaseDatos Bd => _copia.Bd();

    private Task<int> TerceroAsync(string nombre, string? email) => Bd.EjecutarAsync(async s =>
    {
        await s.EjecutarAsync("INSERT INTO Terceros (TipoPersona, Nombre, NIF, Email, Activo, FechaAlta, Version) VALUES ('FISICA', ?, ?, ?, True, ?, 0)",
            nombre, "X" + nombre.Length.ToString(CultureInfo.InvariantCulture) + nombre[0], email, DateTime.Today);
        return await s.UltimoIdAsync();
    });

    private Task<int> ContratoAsync(params int[] arrendatarios) => Bd.EjecutarAsync(async s =>
    {
        await s.EjecutarAsync("INSERT INTO TiposContrato (Codigo, Nombre, Titulo, ElInmueble, ConIva, Orden, EstaActivo) VALUES (?, ?, ?, ?, ?, ?, ?)",
            "PRUEBA-DD", "Tipo inventado", "Contrato inventado", "la vivienda", false, (short)99, true);
        var tipo = Convert.ToInt32(await s.EscalarAsync("SELECT MIN(IdTipoContrato) FROM TiposContrato WHERE Codigo = 'PRUEBA-DD'"), CultureInfo.InvariantCulture);
        await s.EjecutarAsync("INSERT INTO ContratosAlquiler (IdSociedad, IdTipoContrato, Estado, ConIva, CrearProgramada, GeneradoComoBorrador, FechaAlta, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", tipo, "BORRADOR", false, false, false, new DateTime(2026, 11, 2), 1);
        var contrato = await s.UltimoIdAsync();
        short orden = 0;
        foreach (var t in arrendatarios)
            await s.EjecutarAsync("INSERT INTO ContratosAlquilerPersonas (IdContratoAlquiler, Papel, Orden, IdTercero) VALUES (?, ?, ?, ?)", contrato, "ARRENDATARIO", ++orden, t);
        return contrato;
    });

    private static DocumentoListado Documento(params Vinculo[] vinculos) => new(1, "T01", "OTRO", "Otro", "Cédula de habitabilidad", new DateTime(2026, 12, 1), 2026,
        EstadosDocumento.Archivado, "MANUAL", null, Confianza.Ninguna, "", DateTime.Today, null, 1, vinculos);

    [Fact]
    public async Task Desde_la_ficha_va_a_su_tercero_y_si_no_a_los_vinculados_y_a_los_arrendatarios()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        var ana = await TerceroAsync("Ana", "ana@ejemplo.test");
        var luis = await TerceroAsync("Luis", null);
        var marta = await TerceroAsync("Marta", "  ");
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos) VALUES (?, 'EMAIL', 'Otro', 'marta@ejemplo.test', True, False, False)", marta));
        var contrato = await ContratoAsync(luis, marta);

        var doc = Documento(new Vinculo(TiposEntidad.Tercero, ana, null, "Ana"), new Vinculo(TiposEntidad.Contrato, contrato, null, "C-0001"));

        // Desde la ficha de Luis: solo Luis, aunque el documento esté vinculado a más (sin email: se escribe a mano).
        var deFicha = await DestinatariosDocumentos.DeAsync(Bd, [doc], new Vinculo(TiposEntidad.Tercero, luis, null, "Luis"));
        Assert.Equal([(luis, (string?)null)], deFicha.Select(d => (d.IdTercero, d.Email)));

        // Desde la ficha del contrato: sus arrendatarios; el email de Marta sale de sus contactos.
        var deContrato = await DestinatariosDocumentos.DeAsync(Bd, [doc], new Vinculo(TiposEntidad.Contrato, contrato, null, "C-0001"));
        Assert.Equal([luis, marta], deContrato.Select(d => d.IdTercero));
        Assert.Equal("marta@ejemplo.test", deContrato[1].Email);

        // Desde la pantalla Documentos: los vinculados, sin repetir.
        var dePantalla = await DestinatariosDocumentos.DeAsync(Bd, [doc, doc], null);
        Assert.Equal([ana, luis, marta], dePantalla.Select(d => d.IdTercero));
        Assert.Equal("ana@ejemplo.test", dePantalla[0].Email);

        // Sin terceros ni contratos vinculados: nadie (se abre el buscador).
        Assert.Empty(await DestinatariosDocumentos.DeAsync(Bd, [Documento(new Vinculo(TiposEntidad.Ejercicio, 2026, null, "2026"))], null));
    }
}
