using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.WhatsApp.UI.Plantillas;

/// <summary>
/// Parámetros y tablas › Integraciones › WhatsApp › pestaña «Plantillas» (integraciones/whatsapp E7a, propietario 2026-12-31; pestaña desde 2026-12-31 12:45): dentro de la ficha de WhatsApp,
/// como «Nuki · Avisos por WhatsApp». Vista propia con la matriz de plantillas por idioma (<see cref="EditorPlantillasWhatsAppVM"/>).
/// </summary>
public sealed class ProveedorPlantillasWhatsApp(IBaseDatos bd, ServicioWhatsApp? whatsapp = null) : ProveedorBase, IProveedorConVistaPropia
{
    public const string ClaveProveedor = "plantillaswhatsapp";

    public override string Clave => ClaveProveedor;
    public override string Titulo => "WhatsApp · Plantillas";
    public override string Categoria => "Integraciones";
    public override string Finalidad =>
        "Las plantillas de WhatsApp que usa el programa y las tuyas, en cada idioma, con su estado en Meta. Revisa y cambia aquí sus textos, " +
        "créalas o manda sus cambios a Meta para que las apruebe y crea plantillas propias para enviar a mano.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "plantilla";
    public override IReadOnlyList<string> Sinonimos => ["whatsapp", "plantillas", "mensajes", "meta", "idiomas", "traducciones", "avisos"];
    public override IReadOnlyList<CampoMantenimiento> Campos => [];
    public override IReadOnlyList<ColumnaLista> Columnas => [];

    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);

    public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<RegistroMantenimiento>.Fallo(new Error("PlantillasWhatsApp.VistaPropia", "Las plantillas no se guardan desde esta lista.", null,
            "Las plantillas de WhatsApp tienen su propia pantalla.", "Cámbialas en Parámetros y tablas › Integraciones › WhatsApp › pestaña «Plantillas» y guarda con Ctrl+G.")));

    public IEditorMantenimiento CrearEditor(ContextoMantenimiento contexto, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar) =>
        new EditorPlantillasWhatsAppVM(new PlantillasEditables(bd, null, whatsapp), contexto.Trabajo.IdSociedad, contexto.Actor.Nombre, avisar, preguntar)
        {
            LeerPlantillasMeta = whatsapp is null ? null : async () =>
            {
                var r = await whatsapp.ActualizarPlantillasAsync(contexto.Trabajo.IdSociedad);
                return r.EsCorrecto ? Resultado.Correcto() : Resultado.Fallo(r.Errores);
            },
        };
}
