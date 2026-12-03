using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.UI.Base.Formato;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.Nucleo.Contexto;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.Asientos;

/// <summary>Pestaña del contenedor con la pantalla de asiento manual.</summary>
public sealed class PestanaAsientoManual : IPestanaTrabajo
{
    private readonly PantallaAsientoManual _vista;
    private bool _guardadoFallido;

    internal PestanaAsientoManual(AsientoManualVM vm)
    {
        Modelo = vm;
        _vista = new PantallaAsientoManual { DataContext = vm };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(AsientoManualVM.TieneCambios) or nameof(AsientoManualVM.Titulo))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TieneCambios)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Titulo)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Ayuda)));
            }
        };
    }

    public AsientoManualVM Modelo { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Titulo => Modelo.Titulo;
    public string Ayuda => Modelo.TieneCambios ? $"{Modelo.Titulo}: cambios sin guardar" : $"{Modelo.Titulo}: {Modelo.Subtitulo}";
    public string Icono => "edit";
    public bool TieneCambios => Modelo.TieneCambios;
    public bool GuardadoFallido => _guardadoFallido;
    public object Vista => _vista;
    public IReadOnlyList<string> DescribirCambios() => Modelo.DescribirCambios();

    public async Task<bool> GuardarAsync()
    {
        var ok = await Modelo.GuardarAsync();
        _guardadoFallido = !ok;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GuardadoFallido)));
        return ok;
    }

    public void Descartar() => Modelo.Descartar();
    public void AlCerrar() { }
}

/// <summary>Diálogos de la pantalla de asiento manual: el buscador común de cuentas (con «Crear subcuenta») y los avisos de error.</summary>
public sealed class DialogosAsiento(ICatalogoCuentas cuentas, ICatalogoCentrosCoste centros, ContextoSociedadEjercicio contexto, Func<Window?> propietario) : IDialogosAsiento
{
    public void MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, errores);

    public (string Codigo, string Nombre)? ElegirCuenta(string? texto, IReadOnlyList<string> grupos, string titulo)
    {
        var vm = new BuscadorCuentasVM(cuentas, contexto, grupos, texto, centros);
        return DialogoCuentas.Elegir(propietario(), vm, titulo) is { } c ? (c.Codigo, c.Nombre) : null;
    }

    public void Error(string titulo, string mensaje) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, null, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));

    public decimal? PedirImporte(string titulo, string explicacion)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 560, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var valor = new TextBox { Width = 160, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo.Importe"),
            ToolTip = "Importe en euros: escribe solo el número (la coma es el decimal), por ejemplo 1.210,00" };
        panel.Children.Add(valor);
        var aviso = new TextBlock { Foreground = (Brush)d.FindResource("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        panel.Children.Add(aviso);
        d.Content = panel;
        decimal leido = 0m;
        var aceptar = new Button { Content = "Aceptar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Usa este importe" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Vuelve sin rellenar la rejilla" };
        aceptar.Click += (_, _) =>
        {
            if (!Formatos.LeerImporte(valor.Text, out leido) || leido == 0m)
            {
                aviso.Text = "Escribe un importe distinto de 0, por ejemplo 1210,00.";
                aviso.Visibility = Visibility.Visible;
                valor.Focus();
                return;
            }
            d.DialogResult = true;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => valor.Focus();
        return d.ShowDialog() == true ? leido : null;
    }
}

/// <summary>
/// La pantalla de asiento manual dentro del contenedor (contabilidad/pantallas, PR 2 de contabilidad/plantillas-asiento): abre un asiento
/// nuevo (desde el menú o desde el Mayor con la cuenta y el importe de la selección), el asistente de corrección de un apunte o un asiento
/// para modificarlo, cada uno en su pestaña. Al guardar cierra la pestaña, avisa en la barra de estado y llama a <see cref="Guardado"/>.
/// </summary>
public sealed class ModuloAsientos(Func<IFuenteAsientoManual> fuente, IAnfitrionPestanas anfitrion, IDialogosAsiento dialogos)
{
    /// <summary>Después de guardar (para refrescar el Mayor).</summary>
    public event Action<IReadOnlyList<int>>? Guardado;

    public Task AbrirNuevoAsync(string? cuenta = null, decimal? importe = null) =>
        AbrirAsync(async vm => { await vm.IniciarNuevoAsync(cuenta, importe); return ProConta.Nucleo.Resultados.Resultado.Correcto(); });

    /// <summary>Asistente de corrección: con un apunte (y su cuenta), o solo con una subcuenta si la selección del Mayor es de varias filas de una cuenta.</summary>
    public Task AbrirCorreccionAsync(int? idApunte, string? cuenta) => AbrirAsync(vm => vm.IniciarCorreccionAsync(idApunte, cuenta));

    /// <summary>
    /// Fuente y diálogos para un ejercicio que no es el de trabajo (el Diario modifica también asientos del anterior si no está cerrado,
    /// contabilidad/diario 2026-11-14 21:31): sin ella, esos asientos se abren en solo lectura.
    /// </summary>
    public Func<ProConta.Nucleo.Contexto.ContextoSociedadEjercicio, (IFuenteAsientoManual Fuente, IDialogosAsiento Dialogos)>? ParaEjercicio { get; set; }

    /// <summary>
    /// Abre un asiento para modificarlo. Uno automático se abre en solo lectura, salvo con <paramref name="corregirAutomatico"/>, que deja
    /// corregir sus cuentas e importes con los bloqueos del motor. Con <paramref name="ejercicio"/>, en ese ejercicio en vez del de trabajo.
    /// </summary>
    public Task AbrirModificarAsync(int idAsiento, bool corregirAutomatico = false, ProConta.Nucleo.Contexto.ContextoSociedadEjercicio? ejercicio = null)
    {
        if (anfitrion.Pestanas.OfType<PestanaAsientoManual>().FirstOrDefault(p => p.Modelo.Modo == ModoAsientoManual.Modificar && p.Modelo.Titulo == $"Asiento {idAsiento}") is { } abierta)
        {
            // Si estaba abierto en solo lectura y ahora se pide corregirlo, se vuelve a abrir en ese modo.
            if (!corregirAutomatico || !abierta.Modelo.SoloLectura)
            {
                anfitrion.Activar(abierta);
                return Task.CompletedTask;
            }
            anfitrion.Cerrar(abierta);
        }
        return AbrirAsync(vm => vm.IniciarModificarAsync(idAsiento, corregirAutomatico), ejercicio);
    }

    /// <summary>
    /// Abre Parámetros y tablas › Plantillas de asiento con la plantilla de ese id elegida («Editar esta plantilla…» del asiento manual y del
    /// asistente de corrección). Lo conecta la aplicación; sin él, el botón no se ve.
    /// </summary>
    public Action<int>? EditarPlantilla { get; set; }

    /// <summary>Asiento nuevo con una guía ya elegida («Probar en el asiento manual…» del mantenimiento de plantillas).</summary>
    public Task AbrirNuevoConPlantillaAsync(int idPlantilla) => AbrirAsync(async vm =>
    {
        await vm.IniciarNuevoAsync();
        return vm.ElegirPlantilla(idPlantilla) ? ProConta.Nucleo.Resultados.Resultado.Correcto()
            : ProConta.Nucleo.Resultados.Resultado.Fallo(new ProConta.Nucleo.Resultados.Error("Plantillas.NoSeOfrece", "Esta plantilla no se ofrece en el asiento manual.", null,
                "Solo se ofrecen las guías activas de esta empresa (las correcciones salen en el asistente de corrección del Mayor).",
                "Actívala, o guarda antes sus cambios, y vuelve a probarla."));
    });

    /// <summary>Asiento nuevo con las cuentas e importes de otro («Usar como base de un asiento nuevo»).</summary>
    public Task AbrirNuevoDesdeAsync(int idAsiento) => AbrirAsync(vm => vm.IniciarNuevoDesdeAsync(idAsiento));

    private async Task AbrirAsync(Func<AsientoManualVM, Task<ProConta.Nucleo.Resultados.Resultado>> iniciar, ProConta.Nucleo.Contexto.ContextoSociedadEjercicio? ejercicio = null)
    {
        var deTrabajo = fuente();
        var otro = ejercicio is not null && ejercicio.IdSociedadEjercicio != deTrabajo.Contexto.IdSociedadEjercicio && ParaEjercicio is { } crear ? crear(ejercicio) : ((IFuenteAsientoManual, IDialogosAsiento)?)null;
        var vm = new AsientoManualVM(otro?.Item1 ?? deTrabajo, otro?.Item2 ?? dialogos);
        if (EditarPlantilla is { } editar) vm.EditarPlantillaPedida += editar;
        var r = await iniciar(vm);
        if (!r.EsCorrecto)
        {
            dialogos.Error("No puedo abrir el asiento", string.Join(" ", r.Errores.Select(e => e.TextoOperador())));
            return;
        }
        var pestana = new PestanaAsientoManual(vm);
        vm.Guardado += ids =>
        {
            anfitrion.Cerrar(pestana);
            anfitrion.Avisar(ids.Count == 1 ? $"Asiento {ids[0]} guardado" : $"Asientos {string.Join(", ", ids)} guardados");
            Guardado?.Invoke(ids);
        };
        vm.Cancelado += () =>
        {
            vm.Descartar();
            anfitrion.Cerrar(pestana);
        };
        anfitrion.Abrir(pestana);
    }
}
