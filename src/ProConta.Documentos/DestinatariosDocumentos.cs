using ProConta.Datos.Persistencia;

namespace ProConta.Documentos;

/// <summary>Un tercero al que se puede mandar un documento, con su email principal (null si no tiene).</summary>
public sealed record DestinatarioDocumento(int IdTercero, string Nombre, string? Email);

/// <summary>
/// A quién se manda un documento desde Documentos (integraciones/whatsapp E7c, propietario 2026-12-31 12:13): el tercero de la ficha desde la que
/// se envía o, desde la pantalla Documentos (o desde un activo), los terceros vinculados a los documentos y los arrendatarios de sus contratos. El
/// email es el principal del tercero (su ficha) o, si no tiene, el primero activo de sus contactos; en el correo se puede cambiar.
/// </summary>
public static class DestinatariosDocumentos
{
    public static Task<IReadOnlyList<DestinatarioDocumento>> DeAsync(IBaseDatos bd, IReadOnlyList<DocumentoListado> documentos, Vinculo? ficha) =>
        bd.EjecutarAsync<IReadOnlyList<DestinatarioDocumento>>(async s =>
        {
            var ids = new List<int>();
            async Task DeVinculo(Vinculo v)
            {
                if (v.IdEntidad is not int id) return;
                if (string.Equals(v.TipoEntidad, TiposEntidad.Tercero, StringComparison.OrdinalIgnoreCase)) ids.Add(id);
                else if (string.Equals(v.TipoEntidad, TiposEntidad.Contrato, StringComparison.OrdinalIgnoreCase))
                    ids.AddRange(await s.ConsultarAsync("SELECT IdTercero FROM ContratosAlquilerPersonas WHERE IdContratoAlquiler = ? AND Papel = 'ARRENDATARIO' ORDER BY Orden",
                        f => f.Entero("IdTercero"), id));
            }

            if (ficha is not null) await DeVinculo(ficha);
            if (ids.Count == 0)
                foreach (var d in documentos)
                    foreach (var v in d.Vinculos)
                        await DeVinculo(v);

            var r = new List<DestinatarioDocumento>();
            foreach (var id in ids.Distinct())
            {
                var t = await s.ConsultarAsync("SELECT Nombre, Email FROM Terceros WHERE IdTercero = ?", f => (Nombre: f.Texto("Nombre") ?? "", Email: f.Texto("Email")), id);
                if (t.Count == 0) continue;
                r.Add(new DestinatarioDocumento(id, t[0].Nombre.Trim(), await EmailAsync(s, id, t[0].Email)));
            }
            return r;
        });

    /// <summary>El email principal de un tercero (Terceros.Email) o, si no tiene, el primero activo de sus datos de contacto.</summary>
    public static Task<string?> EmailAsync(IBaseDatos bd, int idTercero) => bd.EjecutarAsync(async s =>
        await EmailAsync(s, idTercero, await s.EscalarAsync("SELECT Email FROM Terceros WHERE IdTercero = ?", idTercero) as string));

    private static async Task<string?> EmailAsync(ISesionDatos s, int idTercero, string? principal)
    {
        if (principal is { } p && p.Contains('@')) return p.Trim();
        var otros = await s.ConsultarAsync("SELECT Valor FROM DatosContacto WHERE IdTercero = ? AND Tipo = 'EMAIL' AND Activo = True ORDER BY IdDatoContacto",
            f => (f.Texto("Valor") ?? "").Trim(), idTercero);
        return otros.FirstOrDefault(x => x.Contains('@'));
    }
}
