using ProConta.Pruebas.Access;
using ProConta.UI.Base.Controles;
using ProConta.WhatsApp.UI.Plantillas;

namespace ProConta.WhatsApp.Tests;

/// <summary>Catálogo de plantillas del programa (integraciones/whatsapp E7a): cada texto base cumple lo que pide Meta.</summary>
[Trait("Area", "WhatsApp")]
public sealed class CatalogoPlantillasWhatsAppTests
{
    [Fact]
    public void Trae_las_doce_plantillas_de_los_procesos()
    {
        Assert.Equal(
            ["contacto_reserva_llegada", "enlace_tasa_turistica", "estancia_lista", "codigo_puerta", "aviso_revision_renta", "aviso_recibo_devuelto", "mandato_sepa", "envio_documento",
             "aviso_llegada", "aviso_cerradura", "cierre_reservas", "cierre_reservas_fallo"],
            CatalogoPlantillasWhatsApp.Todas.Select(p => p.Nombre));
    }

    [Fact]
    public void Cada_texto_base_vale_para_Meta_y_tiene_todos_sus_idiomas()
    {
        foreach (var p in CatalogoPlantillasWhatsApp.Todas)
        {
            Assert.Equal(p.Idiomas.Order(), p.Textos.Keys.Order());
            foreach (var (idioma, texto) in p.Textos)
            {
                var error = PlantillasEditables.ValidarTexto(p.Nombre, idioma, texto, p.Huecos.Select(h => h.Ejemplo).ToList());
                Assert.True(error is null, $"{p.Nombre} {idioma}: {error?.Mensaje}");
                Assert.Equal(p.Huecos.Count, PlantillasEditables.Huecos(texto).Distinct().Count());
            }
        }
    }

    [Theory]
    [InlineData("Hola {{1}}, adiós {{3}}.", "seguidos")]
    [InlineData("{{1}}, hola.", "empezar")]
    [InlineData("Hola, {{1}}", "empezar")]
    [InlineData("", "vacío")]
    public void Rechaza_lo_que_Meta_no_admite(string cuerpo, string pista)
    {
        var e = PlantillasEditables.ValidarTexto("x", "es", cuerpo, ["a", "b", "c"]);
        Assert.NotNull(e);
        Assert.Contains(pista, e!.Mensaje);
    }

    // Reglas de Meta descubiertas el 2027-01-01 con sus respuestas a contacto_reserva (2388299) y cierre_reservas (2388293).
    [Theory]
    [InlineData("Hola, {{1}}, te escribimos por tu reserva en la casa. Un saludo, {{2}}.", "acabar en un hueco")]
    [InlineData("¿{{1}}? Te escribimos por tu reserva en la casa de la playa, {{2}}, hoy.", "empezar")]
    [InlineData("Cierre de reservas del {{1}}: {{2}}. Fin.", "faltan 1")]
    [InlineData("Hola, {{1}}, adjunto {{2}} de {{3}}, ok.", "faltan 5")]
    public void Rechaza_las_reglas_de_Meta_de_huecos_en_los_bordes_y_de_proporcion(string cuerpo, string pista)
    {
        var e = PlantillasEditables.ValidarTexto("x", "es", cuerpo, ["a", "b", "c"]);
        Assert.NotNull(e);
        Assert.Contains(pista, e!.Mensaje);
    }

    [Fact]
    public void Las_plantillas_que_Meta_ya_acepto_siguen_valiendo()
    {
        Assert.Null(PlantillasEditables.ValidarTexto("x", "es", "Hola, {{1}}. Aviso de la cerradura de {{2}}: {{3}}. Revísala cuando puedas.", ["a", "b", "c"]));
        Assert.Null(PlantillasEditables.ValidarTexto("x", "es", "No he podido cerrar las reservas del {{1}}: {{2}}. Revísalo en ProContaVF.", ["a", "b"]));
        Assert.Null(PlantillasEditables.ValidarTexto("x", "es", "Hola, {{1}}, soy {{2}}. Te escribimos por tu reserva. ¡Un saludo!", ["a", "b"]));
        Assert.Equal(6, PlantillasEditables.PalabrasFijas("Hola, {{1}}. Aviso de la cerradura de {{2}}: {{3}}."));
    }

    [Fact]
    public void Pide_el_ejemplo_de_cada_hueco_y_la_vista_previa_los_rellena()
    {
        Assert.NotNull(PlantillasEditables.ValidarTexto("x", "es", "Hola {{1}} y {{2}}.", ["Eda"]));
        Assert.Equal("Hola Eda y {{2}}.", PlantillasEditables.Rellenar("Hola {{1}} y {{2}}.", ["Eda"]));
    }
}

/// <summary>Textos cambiados y plantillas propias sobre una copia sintética, sin Meta (integraciones/whatsapp E7a).</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "WhatsApp")]
public sealed class PlantillasEditablesAccessTests : IDisposable
{
    private const string Sociedad = "T01";
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    public void Dispose() => _copia.Dispose();

    private async Task<PlantillasEditables> PrepararAsync()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, Sociedad, "Sociedad sintética");
        var texto = CatalogoPlantillasWhatsApp.Buscar("aviso_cerradura")!.Textos["es"];
        var componentes = $$"""[{"type":"BODY","text":{{System.Text.Json.JsonSerializer.Serialize(texto)}}}]""";
        await bd.EjecutarAsync(async s =>
        {
            await RepositorioWhatsApp.GuardarPlantillasAsync(s, Sociedad,
                [new PlantillaWhatsApp("aviso_cerradura", "es", "UTILITY", "APPROVED", "1", componentes), new PlantillaWhatsApp("contacto_reserva_llegada", "en", "UTILITY", "REJECTED", "2", "[]")],
                new DateTime(2026, 12, 31));
            return true;
        });
        return new PlantillasEditables(bd, () => new DateTime(2026, 12, 31, 11, 0, 0));
    }

    [Fact]
    public async Task Sin_cambios_vale_el_texto_del_programa_y_el_estado_sale_de_Meta()
    {
        var p = await PrepararAsync();
        var filas = await p.CargarAsync(Sociedad);
        var cerradura = filas.Single(f => f.Nombre == "aviso_cerradura");
        Assert.Equal(EstadoPlantillaIdioma.Aprobada, cerradura.EstadoEn("es"));
        Assert.Equal(EstadoPlantillaIdioma.NoHaceFalta, cerradura.EstadoEn("en"));
        var contacto = filas.Single(f => f.Nombre == "contacto_reserva_llegada");
        Assert.Equal(EstadoPlantillaIdioma.Rechazada, contacto.EstadoEn("en"));
        Assert.Equal(EstadoPlantillaIdioma.Falta, contacto.EstadoEn("de"));
        Assert.Equal(CatalogoPlantillasWhatsApp.Buscar("contacto_reserva_llegada")!.Textos["fr"], contacto.Textos["fr"].Cuerpo);
    }

    // Un texto cambiado que ya no pasa las reglas de Meta se deja de usar y vale el del programa (propietario 2027-01-01 19:53).
    [Fact]
    public async Task Un_texto_cambiado_que_no_pasa_las_reglas_de_Meta_se_pisa_con_el_del_programa()
    {
        var p = await PrepararAsync();
        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("INSERT INTO TextosPlantillasWhatsApp (IdSociedad, Nombre, Idioma, Cuerpo, Ejemplos, FechaCambio, Operador) VALUES (?, ?, ?, ?, ?, ?, ?)",
            Sociedad, "cierre_reservas", "es", "Cierre del {{1}}: {{2}}.", "01/01\nPlaya", DateTime.Now, "Pruebas"));
        var cambiado = "Hola, {{1}}. La cerradura de {{2}} avisa de esto: {{3}}. Mírala hoy mismo, por favor.";
        Assert.True((await p.GuardarTextoAsync(Sociedad, "aviso_cerradura", "es", cambiado, ["Marta", "Playa", "batería baja"], "Pruebas")).EsCorrecto);

        var filas = await p.CargarAsync(Sociedad);
        var cierre = filas.Single(f => f.Nombre == "cierre_reservas").Textos["es"];
        Assert.Equal(CatalogoPlantillasWhatsApp.Buscar("cierre_reservas")!.Textos["es"], cierre.Cuerpo);
        Assert.False(cierre.Cambiado);
        Assert.Equal(cambiado, filas.Single(f => f.Nombre == "aviso_cerradura").Textos["es"].Cuerpo);
    }

    [Fact]
    public async Task Cambiar_una_aprobada_la_marca_como_cambiada_y_restaurar_vuelve_al_programa()
    {
        var p = await PrepararAsync();
        var cuerpo = "Hola, {{1}}. La cerradura de {{2}} avisa de esto: {{3}}. Mírala hoy mismo, por favor.";
        var r = await p.GuardarTextoAsync(Sociedad, "aviso_cerradura", "es", cuerpo, ["Marta", "Playa", "batería baja"], "Pruebas");
        Assert.True(r.EsCorrecto);
        var fila = (await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "aviso_cerradura");
        Assert.Equal(cuerpo, fila.Textos["es"].Cuerpo);
        Assert.True(fila.Textos["es"].Cambiado);
        Assert.Equal(EstadoPlantillaIdioma.Cambiada, fila.EstadoEn("es"));

        await p.RestaurarAsync(Sociedad, "aviso_cerradura", "es");
        fila = (await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "aviso_cerradura");
        Assert.False(fila.Textos["es"].Cambiado);
        Assert.Equal(EstadoPlantillaIdioma.Aprobada, fila.EstadoEn("es"));
    }

    [Fact]
    public async Task No_guarda_un_texto_que_Meta_rechazaria()
    {
        var p = await PrepararAsync();
        var r = await p.GuardarTextoAsync(Sociedad, "aviso_cerradura", "es", "Hola {{1}} y {{4}}.", ["a", "b", "c", "d"], "Pruebas");
        Assert.False(r.EsCorrecto);
        Assert.Equal("WhatsApp.HuecosSaltados", r.Errores[0].Codigo);
    }

    [Fact]
    public async Task Una_plantilla_propia_se_crea_se_cambia_y_se_borra_con_sus_textos()
    {
        var p = await PrepararAsync();
        Assert.False((await p.GuardarPropiaAsync(Sociedad, new PlantillaPropia("Recordatorio Pago", null, false, ["es"], []), "Pruebas")).EsCorrecto);
        Assert.False((await p.GuardarPropiaAsync(Sociedad, new PlantillaPropia("mandato_sepa", null, false, ["es"], []), "Pruebas")).EsCorrecto);
        Assert.True((await p.GuardarPropiaAsync(Sociedad, new PlantillaPropia("recordatorio_pago", "Recordar un pago", false, ["es", "en"], ["Nombre", "Empresa"]), "Pruebas")).EsCorrecto);
        Assert.False((await p.GuardarPropiaAsync(Sociedad, new PlantillaPropia("recordatorio_pago", null, false, ["es"], []), "Pruebas")).EsCorrecto);
        Assert.True((await p.GuardarTextoAsync(Sociedad, "recordatorio_pago", "en", "Hi {{1}}, this is a friendly reminder about your payment. Kind regards, {{2}}. Thank you.", ["Luis", "Empresa"], "Pruebas")).EsCorrecto);

        var propia = (await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "recordatorio_pago");
        Assert.True(propia.Propia);
        Assert.Equal(CatalogoPlantillasWhatsApp.GrupoPropias, propia.Grupo);
        Assert.Equal(["Nombre", "Empresa"], propia.Huecos.Select(h => h.Descripcion));
        Assert.Equal(EstadoPlantillaIdioma.Falta, propia.EstadoEn("en"));

        // Quitar el inglés borra su texto.
        Assert.True((await p.GuardarPropiaAsync(Sociedad, new PlantillaPropia("recordatorio_pago", "Recordar un pago", false, ["es"], ["Nombre", "Empresa"]), "Pruebas", "recordatorio_pago")).EsCorrecto);
        propia = (await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "recordatorio_pago");
        Assert.False(propia.Textos.ContainsKey("en"));

        await p.BorrarPropiaAsync(Sociedad, "recordatorio_pago");
        Assert.DoesNotContain(await p.CargarAsync(Sociedad), f => f.Nombre == "recordatorio_pago");
        Assert.Equal(0, await _copia.Bd().EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TextosPlantillasWhatsApp"))));
    }

    [Fact]
    public async Task La_pantalla_guarda_con_Ctrl_G_el_texto_cambiado_y_restaura_el_del_programa()
    {
        var p = await PrepararAsync();
        var avisos = new List<string>();
        var vm = new EditorPlantillasWhatsAppVM(p, Sociedad, "Pruebas", avisos.Add, (_, _, _, _) => 1, _ => new object()) { LeerAlAbrir = false };
        await vm.CargarAsync(false);
        var celda = vm.Filas.Single(f => f.Nombre == "aviso_cerradura").Celdas.Single(c => c.Idioma == "es");
        vm.Seleccionar(celda);
        Assert.Equal(3, vm.Huecos.Count);
        Assert.Contains("Marta", vm.VistaPrevia);
        Assert.False(vm.PuedeRestaurar);
        Assert.False(vm.GuardarCommand.CanExecute(null));

        vm.Cuerpo = "Hola, {{1}}. La cerradura de {{2}} avisa de esto: {{3}}. Gracias por revisarla.";
        Assert.True(vm.TieneCambios);
        // Botón «Guardar» propio de la pestaña (propietario 2027-01-02 10:18).
        Assert.True(vm.GuardarCommand.CanExecute(null));
        Assert.Equal("1 texto sin guardar", vm.TextoCambios);
        Assert.Equal(EstadoPlantillaIdioma.Cambiada, celda.Estado);
        Assert.Contains("revisión", vm.AvisoTexto);
        Assert.True(vm.PuedeRestaurar);

        vm.Cuerpo = "Hola, {{1}}. La cerradura de {{2}} avisa de esto: {{3}} y también de esto otro: {{4}}. Gracias por revisarla.";
        Assert.Equal(4, vm.Huecos.Count);
        Assert.True(vm.HayError);
        Assert.False(await vm.GuardarAsync());
        vm.Huecos[3].Ejemplo = "sin conexión";
        Assert.False(vm.HayError);
        Assert.True(await vm.GuardarAsync());
        Assert.False(vm.TieneCambios);
        var guardado = (await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "aviso_cerradura").Textos["es"];
        Assert.Equal(["Marta", "Apartamento Playa", "batería baja de la cerradura (18 %)", "sin conexión"], guardado.Ejemplos);

        vm.RestaurarCommand.Execute(null);
        Assert.Equal(CatalogoPlantillasWhatsApp.Buscar("aviso_cerradura")!.Textos["es"], vm.Cuerpo);
        Assert.True(await vm.GuardarAsync());
        Assert.False((await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "aviso_cerradura").Textos["es"].Cambiado);
        Assert.Equal(0, await _copia.Bd().EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TextosPlantillasWhatsApp"))));
    }

    [Fact]
    public async Task El_filtro_Por_hacer_deja_las_que_faltan_rechazadas_o_cambiadas()
    {
        var p = await PrepararAsync();
        var vm = new EditorPlantillasWhatsAppVM(p, Sociedad, "Pruebas", _ => { }, (_, _, _, _) => 1, _ => new object());
        await vm.CargarAsync(false);
        Assert.Equal(12, vm.Filas.Count);
        vm.Filtro = EditorPlantillasWhatsAppVM.FiltroRechazadas;
        Assert.Equal(["contacto_reserva_llegada"], vm.Filas.Select(f => f.Nombre));
        vm.Filtro = EditorPlantillasWhatsAppVM.FiltroPorHacer;
        Assert.DoesNotContain(vm.Filas, f => f.Nombre == "aviso_cerradura");
        Assert.Contains("1 aprobada", vm.Resumen);
    }
}
