using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// Aviso común de errores (plataforma/ui-base; usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida): siempre
/// enseña mensaje, registro afectado, causa y «Qué hacer», y el detalle técnico se puede copiar.
/// </summary>
[Trait("Area", "UIBase")]
public sealed class AvisoErroresTests
{
    private static readonly Error Completo = new("Datos.Obligatorio", "No puedo guardar porque falta un dato obligatorio: «Descripción» (Facturas).",
        "Tabla Facturas, campo Descripcion", "La base de datos exige ese dato y ha llegado vacío.", "Rellena «Descripción» y vuelve a guardar.", "ACE 3314: Escriba un valor…");

    /// <summary>Diálogos de prueba que solo saben preguntar: el aviso común cae en Preguntar con todo el texto.</summary>
    private sealed class DialogosDePrueba : IDialogosBase
    {
        public List<(string Titulo, string Mensaje, IReadOnlyList<string>? Detalles, OpcionMensaje[] Opciones)> Preguntas { get; } = [];

        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones)
        {
            Preguntas.Add((titulo, mensaje, detalles, opciones));
            return 0;
        }
    }

    [Fact]
    public void Con_un_error_el_aviso_enseña_registro_causa_y_que_hacer()
    {
        IDialogosBase d = new DialogosDePrueba();
        d.MostrarErrores("No se ha guardado el borrador", [Completo]);
        var p = ((DialogosDePrueba)d).Preguntas.Single();
        Assert.Equal(Completo.Mensaje, p.Mensaje);
        Assert.Equal(["Afecta a: Tabla Facturas, campo Descripcion", "Causa: La base de datos exige ese dato y ha llegado vacío.",
            "Qué hacer: Rellena «Descripción» y vuelve a guardar."], p.Detalles);
        // Sin opciones, «Entendido», que también cierra con Esc.
        Assert.Equal("Entendido", Assert.Single(p.Opciones).Texto);
        Assert.True(p.Opciones[0].Cancelar);
    }

    [Fact]
    public void Con_varios_errores_cada_uno_lleva_su_texto_completo()
    {
        var otro = new Error("X", "Falta la fecha.", Causa: "Es obligatoria.", AccionCorrectora: "Escríbela.");
        var (mensaje, detalles) = AvisoErrores.ComoTexto([Completo, otro], "Hay 2 cosas que corregir:");
        Assert.Equal("Hay 2 cosas que corregir:", mensaje);
        Assert.Equal(2, detalles!.Count);
        Assert.Equal("Falta la fecha. Causa: Es obligatoria. Qué hacer: Escríbela.", detalles[1]);
    }

    [Fact]
    public void El_texto_copiable_lleva_el_detalle_tecnico_y_el_codigo()
    {
        var texto = AvisoErrores.TextoCopiable("No se ha guardado", [Completo]);
        Assert.Contains("Qué hacer: Rellena «Descripción» y vuelve a guardar.", texto);
        Assert.Contains("Detalle técnico: ACE 3314", texto);
        Assert.Contains("Código: Datos.Obligatorio", texto);
    }

    [Fact]
    public void El_cuerpo_pinta_las_partes_y_el_desplegable_del_detalle_con_su_boton_de_copiar() => EnSta(() =>
    {
        var recursos = new Border();
        foreach (var k in new[] { "Pincel.Texto2", "Pincel.Linea", "Pincel.Fondo" }) recursos.Resources[k] = Brushes.Gray;
        recursos.Resources["Boton.Enlace"] = new Style(typeof(Button));
        var cuerpo = AvisoErrores.Cuerpo(recursos, [Completo], null);
        var textos = Descendientes(cuerpo).OfType<TextBlock>().Select(t => string.Concat(t.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text))).ToList();
        Assert.Contains(textos, t => t.StartsWith("Causa: "));
        Assert.Contains(textos, t => t.StartsWith("Qué hacer: "));
        Assert.Contains(textos, t => t.StartsWith("Afecta a: "));
        var detalle = Assert.Single(Descendientes(cuerpo).OfType<Expander>());
        Assert.Equal("Detalle técnico", detalle.Header);
        var panel = (StackPanel)detalle.Content;
        Assert.Contains(panel.Children.OfType<Button>(), b => (string)b.Content == "Copiar el detalle");
        Assert.Contains(panel.Children.OfType<TextBox>(), t => t.Text == Completo.DetalleTecnico);
    });

    private static IEnumerable<object> Descendientes(object raiz)
    {
        yield return raiz;
        IEnumerable<object> hijos = raiz switch
        {
            Panel p => p.Children.Cast<object>(),
            Decorator d when d.Child is not null => [d.Child],
            ContentControl c when c.Content is not null => [c.Content],
            _ => [],
        };
        foreach (var h in hijos)
            foreach (var x in Descendientes(h)) yield return x;
    }

    private static void EnSta(Action accion)
    {
        Exception? error = null;
        var hilo = new Thread(() => { try { accion(); } catch (Exception ex) { error = ex; } });
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        hilo.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }
}
