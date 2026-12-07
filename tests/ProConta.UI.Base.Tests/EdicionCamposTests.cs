using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using System.Windows.Data;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Controles;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// Guardar en un paso (usabilidad/guardar-en-un-paso): el campo de texto que aún no ha pasado su valor se detecta y se recoge antes de
/// guardar, como si se saliera de él; si su valor no vale, no se guarda y se dice por qué.
/// </summary>
[Trait("Area", "UIBase")]
public sealed class EdicionCamposTests
{
    private sealed class FichaDePrueba : IEdicionEnCurso, INotifyPropertyChanged
    {
        private string _nombre = "Original";
        private int _importe = 10;
        public event PropertyChangedEventHandler? PropertyChanged;
        public string Nombre { get => _nombre; set { _nombre = value; Avisar(); } }
        public int Importe { get => _importe; set { _importe = value; Avisar(); } }
        public string? CampoEnEdicion { get; set; }
        private void Avisar([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    }

    /// <summary>
    /// Un campo dentro de un panel cuyo modelo es la ficha, enlazado como las fichas de Compras (pasa el valor al salir). Fuera de una ventana el
    /// enlace por DataContext no se activa hasta que se pinta, así que la prueba le da la ficha como origen.
    /// </summary>
    private static (FichaDePrueba Ficha, TextBox Campo) Montar(string ruta)
    {
        var ficha = new FichaDePrueba();
        var campo = new TextBox();
        campo.SetBinding(TextBox.TextProperty, new Binding(ruta) { Source = ficha, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus, ValidatesOnExceptions = true });
        var panel = new StackPanel { DataContext = ficha };
        panel.Children.Add(campo);
        return (ficha, campo);
    }

    [Fact]
    public void Lo_escrito_sin_salir_del_campo_queda_pendiente_y_su_ficha_es_el_destino() => EnSta(() =>
    {
        var (ficha, campo) = Montar(nameof(FichaDePrueba.Nombre));
        Assert.Null(EdicionCampos.Pendiente(campo));
        campo.Text = "Nuevo";
        Assert.NotNull(EdicionCampos.Pendiente(campo));
        Assert.Equal("Original", ficha.Nombre);
        Assert.Same(ficha, EdicionCampos.Destino(campo));
    });

    [Fact]
    public void Recoger_pasa_el_valor_a_la_ficha_y_quita_el_campo_en_edicion() => EnSta(() =>
    {
        var (ficha, campo) = Montar(nameof(FichaDePrueba.Nombre));
        campo.Text = "Nuevo";
        ficha.CampoEnEdicion = nameof(FichaDePrueba.Nombre);
        Assert.True(EdicionCampos.Recoger(campo, out var motivo));
        Assert.Null(motivo);
        Assert.Equal("Nuevo", ficha.Nombre);
        Assert.Null(ficha.CampoEnEdicion);
        Assert.Null(EdicionCampos.Pendiente(campo));
    });

    [Fact]
    public void Con_un_valor_que_no_vale_no_se_guarda_y_se_dice_por_que() => EnSta(() =>
    {
        var (ficha, campo) = Montar(nameof(FichaDePrueba.Importe));
        campo.Text = "doce";
        Assert.False(EdicionCampos.Recoger(campo, out var motivo));
        Assert.StartsWith("No he guardado:", motivo);
        Assert.Contains("vuelve a guardar", motivo);
        Assert.Equal(10, ficha.Importe);
    });

    [Fact]
    public void Sin_nada_a_medias_recoger_no_hace_nada() => EnSta(() =>
    {
        var (ficha, campo) = Montar(nameof(FichaDePrueba.Nombre));
        Assert.True(EdicionCampos.Recoger(campo, out var motivo));
        Assert.True(EdicionCampos.Recoger(null, out _));
        Assert.Null(motivo);
        Assert.Equal("Original", ficha.Nombre);
    });

    [Theory]
    [InlineData(OperativasPlataforma.Guardar, true)]
    [InlineData("Compras.GuardarYExportar", true)]
    [InlineData("Compras.GuardarYReexportar", true)]
    [InlineData("Diario.GuardarFicha", true)]
    [InlineData(OperativasPlataforma.Actualizar, false)]
    [InlineData(OperativasPlataforma.CerrarPestana, false)]
    public void Las_teclas_de_guardar_recogen_antes_el_campo(string id, bool recoge) => Assert.Equal(recoge, EscuchaAtajos.EsDeGuardar(id));

    [Fact]
    public void Los_botones_Guardar_ensenan_su_tecla_en_gris_y_la_quitan_sin_operativa() => EnSta(() =>
    {
        var boton = new Button { Content = "Guardar" };
        TeclaEnBoton.SetOperativa(boton, OperativasPlataforma.Guardar);
        Assert.NotNull(boton.ContentTemplate);
        Assert.Equal("Guardar", boton.Content);
        TeclaEnBoton.SetOperativa(boton, null);
        Assert.Null(boton.ContentTemplate);
    });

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
