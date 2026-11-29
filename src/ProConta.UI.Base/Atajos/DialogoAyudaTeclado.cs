using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.UI.Base.Controles;

namespace ProConta.UI.Base.Atajos;

/// <summary>Un grupo de la ayuda de teclado: su título y sus operativas con la tecla actual.</summary>
public sealed record GrupoAyudaTeclado(string Titulo, IReadOnlyList<(Operativa Operativa, string Tecla)> Operativas);

/// <summary>
/// Ayuda de teclado (F1, plataforma/atajos-de-teclado y plataforma/contenedor 2026-11-29 10:30): los atajos de la pestaña activa, los de las tablas
/// y los campos con lupa y los globales, con la tecla que tienen ahora; y el enlace «Cambiar atajos…» a Parámetros y tablas › General ›
/// Atajos de teclado.
/// </summary>
public sealed class DialogoAyudaTeclado : DialogoProConta
{
    /// <summary>Los grupos de la ayuda para la pestaña activa: lo que enlaza la pantalla, lo de tablas y campos, y lo global.</summary>
    public static IReadOnlyList<GrupoAyudaTeclado> Grupos(CatalogoAtajos catalogo, string? tituloPantalla, IEnumerable<string> idsPantalla)
    {
        var enPantalla = idsPantalla.Distinct().Select(catalogo.Buscar).OfType<Operativa>().ToList();
        var grupos = new List<GrupoAyudaTeclado>();
        var propias = enPantalla.Where(o => o.Ambito is AmbitoAtajo.Pantalla or AmbitoAtajo.Comun).OrderBy(o => o.Ambito == AmbitoAtajo.Comun).ToList();
        if (propias.Count > 0) grupos.Add(new(tituloPantalla is { Length: > 0 } t ? "En " + t : "En esta pantalla", propias.Select(o => (o, catalogo.Tecla(o.Id))).ToList()));
        var tablas = catalogo.Operativas.Where(o => o.Ambito is AmbitoAtajo.Tabla or AmbitoAtajo.Campo).ToList();
        if (tablas.Count > 0) grupos.Add(new("En las tablas y los campos con lupa", tablas.Select(o => (o, catalogo.Tecla(o.Id))).ToList()));
        var globales = catalogo.Operativas.Where(o => o.Ambito == AmbitoAtajo.Global).ToList();
        if (globales.Count > 0) grupos.Add(new("En cualquier pantalla", globales.Select(o => (o, catalogo.Tecla(o.Id))).ToList()));
        return grupos;
    }

    /// <summary>El operador ha pulsado «Cambiar atajos…».</summary>
    public bool CambiarAtajos { get; private set; }

    public DialogoAyudaTeclado(IReadOnlyList<GrupoAyudaTeclado> grupos, bool puedeCambiar)
    {
        Title = "Atajos de teclado";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Min(760, SystemParameters.WorkArea.Height - 40);

        var cuerpo = new StackPanel { Margin = new Thickness(18, 10, 18, 10) };
        cuerpo.Children.Add(new TextBlock
        {
            Text = "Las teclas de la pantalla activa y las que funcionan en todo el programa. Las que no tienen tecla se ejecutan desde su menú o botón.",
            TextWrapping = TextWrapping.Wrap, Foreground = Pincel("Pincel.Apagado"), Margin = new Thickness(0, 0, 0, 6)
        });
        foreach (var g in grupos)
        {
            cuerpo.Children.Add(new TextBlock { Text = g.Titulo, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4), Foreground = Pincel("Pincel.Texto2") });
            foreach (var (o, tecla) in g.Operativas)
            {
                var fila = new DockPanel { Margin = new Thickness(0, 2, 0, 2), ToolTip = o.Descripcion + (o.CondicionTexto != "Siempre" ? ". Cuándo: " + o.CondicionTexto : "") };
                var kbd = new Border
                {
                    Width = 140, Margin = new Thickness(0, 0, 12, 0), HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new Border
                    {
                        HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(5),
                        BorderThickness = tecla.Length > 0 ? new Thickness(1, 1, 1, 2) : new Thickness(1),
                        BorderBrush = tecla.Length > 0 ? new SolidColorBrush(Color.FromRgb(0xCF, 0xCA, 0xC0)) : Pincel("Pincel.Linea3"),
                        Background = tecla.Length > 0 ? Brushes.White : Brushes.Transparent,
                        Child = new TextBlock
                        {
                            Text = tecla.Length > 0 ? tecla : "sin tecla", FontStyle = tecla.Length > 0 ? FontStyles.Normal : FontStyles.Italic,
                            FontFamily = TryFindResource("Fuente.Mono") as FontFamily ?? new FontFamily("Consolas"),
                            Foreground = tecla.Length > 0 ? Pincel("Pincel.Tinta") : Pincel("Pincel.Apagado")
                        }
                    }
                };
                DockPanel.SetDock(kbd, Dock.Left);
                fila.Children.Add(kbd);
                fila.Children.Add(new TextBlock { Text = o.Texto, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                cuerpo.Children.Add(fila);
            }
        }
        Content = new ScrollViewer { Content = cuerpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        var botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cambiar = new Button
        {
            Content = "Cambiar atajos…", Margin = new Thickness(0, 0, 8, 0), IsEnabled = true,
            ToolTip = puedeCambiar
                ? "Abre Parámetros y tablas › General › Atajos de teclado para cambiar las teclas (comunes a todos los operadores)"
                : "Abre Parámetros y tablas › General › Atajos de teclado; tu perfil es de consulta, así que podrás verlas pero no cambiarlas"
        };
        cambiar.Click += (_, _) => { CambiarAtajos = true; DialogResult = true; };
        var cerrar = new Button { Content = "Cerrar", IsCancel = true, IsDefault = true, ToolTip = "Cierra la ayuda (Esc)" };
        cerrar.Click += (_, _) => DialogResult = false;
        if (TryFindResource("Boton.Primario") is Style primario) cerrar.Style = primario;
        botones.Children.Add(cambiar);
        botones.Children.Add(cerrar);
        Botones = botones;
    }

    private Brush Pincel(string clave) => TryFindResource(clave) as Brush ?? Brushes.Black;
}
