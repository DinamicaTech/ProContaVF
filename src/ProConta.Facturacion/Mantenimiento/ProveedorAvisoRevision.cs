using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Programadas.Revision;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Mantenimiento;

/// <summary>
/// Parámetros y tablas › Facturación › «Aviso de revisión de renta» (facturacion/contratos 2026-12-04 19:12): asunto y texto del
/// correo con que se avisa al inquilino de la revisión IPC/IRAV y el texto corto para avisar a mano. Uno por empresa; si no lo ha
/// cambiado, se usa el del programa.
/// </summary>
public sealed class ProveedorAvisoRevision(IBaseDatos bd) : ProveedorBase
{
    private const string Tabla = "PlantillasAvisoRevision";

    public override string Clave => "avisorevision";
    public override string Titulo => "Aviso de revisión de renta";
    public override string Categoria => "Facturación";
    public override string Finalidad => "Texto con que se avisa al inquilino de la revisión anual de su renta con el IPC o el IRAV: el correo y el texto corto para avisar a mano.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "aviso";
    public override IReadOnlyList<string> Sinonimos => ["ipc", "irav", "revision", "renta", "alquiler", "aviso", "plantilla", "inquilino", "actualizacion"];

    public override IReadOnlyList<AccionMantenimiento> Acciones =>
        [new("predeterminado", "Volver al texto del programa", "Borra el texto propio de la empresa: desde ese momento los avisos usan el del programa.")];

    private const string AyudaMarcadores = "Marcadores que se sustituyen al preparar cada aviso: " + PlantillaAviso.Marcadores + ".";

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Asunto", "Asunto del correo") { Obligatorio = true, Longitud = 255, Ancho = "l", Ayuda = AyudaMarcadores },
        new("Cuerpo", "Texto del correo", TipoCampo.TextoLargo) { Obligatorio = true, Ancho = "f", Ayuda = "Se envía como texto. " + AyudaMarcadores },
        new("TextoCorto", "Texto corto (aviso a mano)", TipoCampo.TextoLargo) { Obligatorio = true, Ancho = "f",
            Ayuda = "El que se copia con «Copiar el texto» para avisar por WhatsApp, SMS o carta a los inquilinos que se avisan a mano. " + AyudaMarcadores },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("Asunto", "Asunto")];

    public override string TituloRegistro(RegistroMantenimiento r) => "Aviso de revisión de renta";

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        var p = await PlantillaAviso.LeerAsync(bd, c.Trabajo.IdSociedad);
        return [Registro(c.Trabajo.IdSociedad, p)];
    }

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) => Task.FromResult(Registro(c.Trabajo.IdSociedad, PlantillaAviso.Predeterminada));

    private static RegistroMantenimiento Registro(string idSociedad, PlantillaAviso p) =>
        new(idSociedad, new Dictionary<string, object?> { ["Asunto"] = p.Asunto, ["Cuerpo"] = p.Cuerpo, ["TextoCorto"] = p.TextoCorto });

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var sociedad = c.Trabajo.IdSociedad;
        var operador = c.Actor.Nombre.Length > 30 ? c.Actor.Nombre[..30] : c.Actor.Nombre;
        await bd.EnTransaccionAsync(async s =>
        {
            var existe = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {Tabla} WHERE IdSociedad = ?", sociedad), System.Globalization.CultureInfo.InvariantCulture) > 0;
            if (existe)
                await s.EjecutarAsync($"UPDATE {Tabla} SET Asunto = ?, Cuerpo = ?, TextoCorto = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdSociedad = ?",
                    r.Texto("Asunto"), r.Texto("Cuerpo"), r.Texto("TextoCorto"), DateTime.Now, operador, sociedad);
            else
                await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad, Asunto, Cuerpo, TextoCorto, FechaModificacion, OperadorModificacion) VALUES (?, ?, ?, ?, ?, ?)",
                    sociedad, r.Texto("Asunto"), r.Texto("Cuerpo"), r.Texto("TextoCorto"), DateTime.Now, operador);
            return true;
        });
        return Resultado<RegistroMantenimiento>.Correcto(Registro(sociedad, await PlantillaAviso.LeerAsync(bd, sociedad)));
    }

    public override async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c)
    {
        if (accion != "predeterminado") return await base.EjecutarAsync(accion, registro, c);
        await bd.EjecutarAsync(s => s.EjecutarAsync($"DELETE FROM {Tabla} WHERE IdSociedad = ?", c.Trabajo.IdSociedad));
        return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion("He vuelto al texto del programa."));
    }
}
