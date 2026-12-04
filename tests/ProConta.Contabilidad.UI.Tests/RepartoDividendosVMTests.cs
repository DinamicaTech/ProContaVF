using System.Windows;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Dividendos;
using ProConta.Contabilidad.UI.Dividendos;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>
/// Pantalla Contabilidad › Reparto de dividendos (contabilidad/procesos/aplicacion-resultado 2026-11-16 17:55): humo de la vista y, contra Access, la
/// ficha de un reparto nuevo con el neto total repartido por participación, agrupada en un asiento por socio, y su confirmación. Datos sintéticos.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class RepartoDividendosVMTests
{
    private sealed class Dialogos : IDialogosRepartoDividendos
    {
        public List<string> Errores { get; } = [];
        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) => 0;
        public string? PedirMotivo(string titulo, string explicacion) => "Prueba";
        public void Error(string titulo, string mensaje) => Errores.Add($"{titulo}: {mensaje}");
        public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones)
        {
            Errores.AddRange(errores.Select(e => $"{titulo}: {e.TextoOperador()}"));
            return 0;
        }
    }

    private sealed class RelojFijo(DateTime ahora) : IReloj { public DateTime Ahora => ahora; }

    [Fact]
    public void La_pantalla_se_construye_con_los_recursos_de_la_aplicacion() => EnSta(() =>
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Application.Current!.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/ProConta.UI.Base;component/Themes/ProConta.xaml", UriKind.Absolute),
        });
        var servicio = new ServicioDividendos(null!, null!, null!);
        var vm = new RepartoDividendosVM(new ContextoRepartoDividendos(servicio, new ContextoSociedadEjercicio("T01", 1, 2026), "Demo", new Actor("Prueba"), _ => { }), new Dialogos());
        var vista = (FrameworkElement)vm.Vista;
        vista.Measure(new Size(1200, 700));
        Assert.Equal("Confirmar el reparto", vm.TextoConfirmar);
        Assert.NotNull(vm.PorQueNoConfirmar);
    });

    [Fact]
    [Trait("Categoria", "Access")]
    public async Task Nuevo_reparto_reparte_el_neto_total_por_participacion_y_se_confirma()
    {
        using var copia = BdPruebas.Nueva();
        var bd = copia.Bd();
        var ctx = new ContextoSociedadEjercicio("T01", 9001, 2026);
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(bd, 9001, "T01", 2026);
        var cuentas = new CatalogoCuentasAccess(bd);
        var ids = new Dictionary<string, int>();
        foreach (var codigo in new[] { "1130000", "5260001", "5260002", "4751011", "4751012" })
            ids[codigo] = (await cuentas.AltaAsync(ctx, new AltaCuenta(codigo, $"Cuenta {codigo}"))).Valor.IdIdentidadContable;
        await bd.EjecutarAsync(async s =>
        {
            foreach (var (nombre, c526, c4751) in new[] { ("Socia Uno", "5260001", "4751011"), ("Socio Dos", "5260002", "4751012") })
            {
                await s.EjecutarAsync("INSERT INTO Terceros (Nombre, Activo, Version) VALUES (?, ?, ?)", nombre, true, 0);
                var t = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO Socios (IdTercero, Activo, FechaAlta) VALUES (?, ?, ?)", t, true, new DateTime(2020, 1, 1));
                var socio = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO SociosSociedad (IdSocio, IdSociedad, Participacion, IdIdentidadDividendos, IdIdentidadRetencion, Activo) VALUES (?, ?, ?, ?, ?, ?)",
                    socio, "T01", 50m, ids[c526], ids[c4751], true);
            }
            return true;
        });
        var servicio = new ServicioDividendos(bd, new MotorAsientosAccess(bd), cuentas, null, new RelojFijo(new DateTime(2026, 12, 15, 10, 0, 0)));
        var avisos = new List<string>();
        var dialogos = new Dialogos();
        var vistos = new List<int>();
        var vm = new RepartoDividendosVM(new ContextoRepartoDividendos(servicio, ctx, "Demo", new Actor("Prueba"), avisos.Add)
        {
            VerAsientos = ids => { vistos.AddRange(ids); return Task.CompletedTask; },
        }, dialogos);
        await vm.CargarAsync();
        Assert.False(vm.FichaAbierta);
        await vm.NuevoAsync();
        Assert.True(vm.FichaAbierta);
        Assert.Equal("15/12/2026", vm.FechaTexto);
        Assert.Equal(2, vm.Socios.Count);

        vm.NetoTotalTexto = "100.000";
        vm.RepartirCommand.Execute(null);
        await vm.ProponerAsync();
        Assert.Equal(["50.000,00", "50.000,00"], vm.Socios.Select(s => s.NetoTexto));
        // La ficha enseña un asiento por socio: título, sus líneas y su total (2026-12-04 18:10).
        Assert.Equal(TipoFilaDividendos.Cabecera, vm.Lineas[0].Tipo);
        Assert.Equal("Asiento 1 de 2 · Reparto de dividendos 15/12/2026 Socia Uno", vm.Lineas[0].Concepto);
        Assert.Equal(ProConta.UI.Base.Formato.Formatos.Importe(61728.40m), vm.Lineas[1].Debe);
        Assert.Equal(2, vm.Lineas.Count(l => l.EsCabecera));
        Assert.All(vm.Lineas.Where(l => l.EsTotal), t => Assert.Equal(t.Debe, t.Haber));
        Assert.Equal(8, vm.LineasAsiento.Count);
        Assert.StartsWith("Total de los 2 asientos", vm.TituloTotales);
        Assert.Equal(vm.TotalDebe, vm.TotalHaber);
        Assert.Null(vm.PorQueNoConfirmar);

        vm.ConfirmarCommand.Execute(null);
        for (var i = 0; i < 100 && vm.Repartos.Count == 0; i++) await Task.Delay(100);
        Assert.Empty(dialogos.Errores);
        var fila = Assert.Single(vm.Repartos);
        Assert.Equal(ProConta.UI.Base.Formato.Formatos.Importe(123456.80m), fila.Bruto);
        Assert.Contains(avisos, a => a.StartsWith("Reparto de dividendos", StringComparison.Ordinal) && a.Contains("asientos"));
        // La lista enseña los números de los dos asientos y «Ver el asiento» los abre todos en el Diario.
        Assert.Equal(2, fila.Datos.IdAsientos.Count);
        Assert.Equal(string.Join(", ", fila.Datos.IdAsientos.Select(n => n.ToString("#,##0", ProConta.UI.Base.Formato.Formatos.Cultura))), fila.Asiento);
        Assert.Contains(", ", fila.Asiento);
        Assert.Contains("Un asiento por socio", fila.AyudaAsiento);
        vm.Seleccion = fila;
        Assert.True(vm.VerAsientoCommand.CanExecute(null));
        vm.VerAsientoCommand.Execute(null);
        for (var i = 0; i < 50 && vistos.Count == 0; i++) await Task.Delay(50);
        Assert.Equal(fila.Datos.IdAsientos, vistos);
    }

    [Fact]
    [Trait("Categoria", "Access")]
    public async Task El_anticipo_sale_por_defecto_todos_por_participacion_y_al_corregir_un_reparto_sin_anticipo_no_queda_vacio()
    {
        using var copia = BdPruebas.Nueva();
        var bd = copia.Bd();
        var ctx = new ContextoSociedadEjercicio("T01", 9001, 2026);
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(bd, 9001, "T01", 2026);
        var cuentas = new CatalogoCuentasAccess(bd);
        var ids = new Dictionary<string, int>();
        foreach (var codigo in new[] { "1130000", "5260001", "5260002", "4751011", "4751012", "5510001", "5720001" })
            ids[codigo] = (await cuentas.AltaAsync(ctx, new AltaCuenta(codigo, $"Cuenta {codigo}"))).Valor.IdIdentidadContable;
        var asiento = new Asiento(ctx, new DateTime(2026, 1, 1), "Datos sintéticos");
        asiento.Apuntes.AddRange([Apunte.AlDebe("5720001", 300000m), Apunte.AlHaber("1130000", 300000m), Apunte.AlDebe("5510001", 49113.81m), Apunte.AlHaber("5720001", 49113.81m)]);
        Assert.True((await new MotorAsientosAccess(bd).GuardarManualesAsync([asiento], new Actor("Prueba"), "Datos sintéticos")).EsCorrecto);
        await bd.EjecutarAsync(async s =>
        {
            foreach (var (nombre, c526, c4751) in new[] { ("Socia Uno", "5260001", "4751011"), ("Socio Dos", "5260002", "4751012") })
            {
                await s.EjecutarAsync("INSERT INTO Terceros (Nombre, Activo, Version) VALUES (?, ?, ?)", nombre, true, 0);
                var t = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO Socios (IdTercero, Activo, FechaAlta) VALUES (?, ?, ?)", t, true, new DateTime(2020, 1, 1));
                var socio = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO SociosSociedad (IdSocio, IdSociedad, Participacion, IdIdentidadDividendos, IdIdentidadRetencion, Activo) VALUES (?, ?, ?, ?, ?, ?)",
                    socio, "T01", 50m, ids[c526], ids[c4751], true);
            }
            await s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaAnticiposDividendos = '5510001' WHERE IdSociedadEjercicio = 9001");
            return true;
        });
        var servicio = new ServicioDividendos(bd, new MotorAsientosAccess(bd), cuentas, null, new RelojFijo(new DateTime(2026, 12, 15, 10, 0, 0)));
        var dialogos = new Dialogos();
        var vm = new RepartoDividendosVM(new ContextoRepartoDividendos(servicio, ctx, "Demo", new Actor("Prueba"), _ => { }), dialogos);
        await vm.CargarAsync();

        // Primero, un reparto sin anticipo.
        await vm.NuevoAsync();
        Assert.True(vm.HayAnticipo);
        Assert.False(vm.ImputarAnticipo);
        Assert.Equal(OpcionSocioAnticipo.Todos, vm.SocioAnticipo);
        Assert.Equal([OpcionSocioAnticipo.TextoTodos, "Socia Uno", "Socio Dos"], vm.SociosAnticipo.Select(o => o.Nombre));
        vm.NetoTotalTexto = "1.000";
        vm.RepartirCommand.Execute(null);
        await vm.ProponerAsync();
        vm.ConfirmarCommand.Execute(null);
        for (var i = 0; i < 100 && vm.Repartos.Count == 0; i++) await Task.Delay(100);
        Assert.Empty(dialogos.Errores);

        // Al corregirlo, el desplegable no queda vacío: «Todos, por participación».
        vm.Seleccion = Assert.Single(vm.Repartos);
        for (var i = 0; i < 100 && !(vm.EsCorreccion && vm.Propuesta is not null); i++) await Task.Delay(100);
        Assert.False(vm.ImputarAnticipo);
        Assert.Equal(OpcionSocioAnticipo.Todos, vm.SocioAnticipo);
        vm.SocioAnticipo = null!; // lo que manda WPF si el elegido no está en la lista nueva: se ignora
        Assert.Equal(OpcionSocioAnticipo.Todos, vm.SocioAnticipo);

        // Un reparto nuevo con el anticipo por participación: 24.556,91 + 24.556,90 y neto = pagado, sin 0,01 pendiente.
        await vm.NuevoAsync();
        vm.ImputarAnticipo = true;
        await vm.ProponerAsync();
        Assert.Equal([24556.91m, 24556.90m], vm.Socios.Select(s => s.PagadoTotal));
        Assert.Equal([24556.91m, 24556.90m], vm.Socios.Select(s => s.Neto));
        Assert.Contains(vm.Lineas, l => l.Cuenta == "5260001" && l.Debe == ProConta.UI.Base.Formato.Formatos.Importe(24556.91m));
        Assert.Contains(vm.Lineas, l => l.Cuenta == "5260002" && l.Debe == ProConta.UI.Base.Formato.Formatos.Importe(24556.90m));
        // Un asiento por socio: cada uno lleva su parte del anticipo al Haber de la 5510001.
        Assert.Contains(vm.Lineas, l => l.Cuenta == "5510001" && l.Haber == ProConta.UI.Base.Formato.Formatos.Importe(24556.91m));
        Assert.Contains(vm.Lineas, l => l.Cuenta == "5510001" && l.Haber == ProConta.UI.Base.Formato.Formatos.Importe(24556.90m));
        Assert.Equal(vm.TotalDebe, vm.TotalHaber);
        Assert.Equal(0m, vm.Propuesta!.Pendiente);
        Assert.Null(vm.PorQueNoConfirmar);

        // Elegir un socio concreto lo imputa entero a ese socio.
        vm.SocioAnticipo = vm.SociosAnticipo.Single(o => o.Nombre == "Socio Dos");
        await vm.ProponerAsync();
        Assert.Equal([0m, 49113.81m], vm.Socios.Select(s => s.PagadoTotal));
        Assert.Contains(vm.Lineas, l => l.Cuenta == "5260002" && l.Debe == ProConta.UI.Base.Formato.Formatos.Importe(49113.81m));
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
