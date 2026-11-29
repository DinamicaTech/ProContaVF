using System.Windows;
using System.Windows.Input;

namespace ProConta.UI.Base.Atajos;

/// <summary>
/// Enlace de una operativa del catálogo con el comando que la ejecuta en un elemento (plataforma/atajos-de-teclado). Va en
/// <c>InputBindings</c> del elemento donde aplica: la pantalla (operativas de pantalla y comunes), la tabla (abrir lo seleccionado,
/// puntear…), el campo con lupa o la ventana (globales). No lleva tecla: la tecla sale del <see cref="CatalogoAtajos"/> y la ejecuta la
/// escucha única de la ventana (<see cref="EscuchaAtajos"/>), que recorre del control con el foco hacia arriba.
/// <code>&lt;UserControl.InputBindings&gt;&lt;pc:Atajo Id="Pantalla.Actualizar" Command="{Binding RefrescarCommand}" /&gt;&lt;/UserControl.InputBindings&gt;</code>
/// </summary>
public sealed class Atajo : InputBinding
{
    public static readonly DependencyProperty IdProperty =
        DependencyProperty.Register(nameof(Id), typeof(string), typeof(Atajo), new PropertyMetadata(""));

    public static readonly DependencyProperty MotivoProperty =
        DependencyProperty.Register(nameof(Motivo), typeof(string), typeof(Atajo), new PropertyMetadata(null));

    public Atajo() { }

    public Atajo(string id, ICommand comando, object? parametro = null)
    {
        Id = id;
        Command = comando;
        CommandParameter = parametro;
    }

    /// <summary>Id de la operativa en el catálogo.</summary>
    public string Id { get => (string)GetValue(IdProperty); set => SetValue(IdProperty, value); }

    /// <summary>
    /// Qué le falta al operador cuando el comando no se puede ejecutar («selecciona al menos una línea»); sin él, se explica con la condición
    /// de la operativa.
    /// </summary>
    public string? Motivo { get => (string?)GetValue(MotivoProperty); set => SetValue(MotivoProperty, value); }

    protected override Freezable CreateInstanceCore() => new Atajo();
}
