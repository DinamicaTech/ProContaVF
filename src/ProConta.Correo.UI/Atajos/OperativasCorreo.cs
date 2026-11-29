using ProConta.UI.Base.Atajos;

namespace ProConta.Correo.UI.Atajos;

/// <summary>Operativas de la ventana de redactar un correo en el catálogo de atajos (plataforma/atajos-de-teclado 2026-11-29 10:30).</summary>
public static class OperativasCorreo
{
    private static Operativa C(string id, string t, string d, string c, string tecla, string donde) =>
        new(id, t, d, AmbitoAtajo.Pantalla, c, tecla) { Pantalla = "Redactar correo", Ruta = "Ventana de redactar un correo", Donde = donde };

    private static Operativa F(string id, string t, string tecla) =>
        new(id, t, "Tecla del editor de texto del correo", AmbitoAtajo.Fija, "Editor con foco", tecla) { Donde = "Barra del editor" };

    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        C("Correo.Enviar", "Enviar", "Envía el correo", "Con destinatario", "Ctrl+Intro", "Botón Enviar"),
        C("Correo.MostrarCc", "Mostrar CC", "Muestra el campo de copia", "—", "Ctrl+Mayús+C", "Enlace CC"),
        C("Correo.MostrarCco", "Mostrar CCO", "Muestra el campo de copia oculta", "—", "Ctrl+Mayús+B", "Enlace CCO"),
        F("Correo.Negrita", "Negrita", "Ctrl+B"),
        F("Correo.Cursiva", "Cursiva", "Ctrl+I"),
        F("Correo.Enlace", "Insertar enlace", "Ctrl+K"),
    ];
}
