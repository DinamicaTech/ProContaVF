using System.Net;
using System.Net.Http;
using System.Text.Json;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;
using ProConta.UI.Base.Controles;
using ProConta.WhatsApp.UI.Plantillas;

namespace ProConta.WhatsApp.Tests;

/// <summary>Crear, cambiar y borrar plantillas en Meta desde la pestaña «Plantillas» de WhatsApp (integraciones/whatsapp E7b), con Meta falsa.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "WhatsApp")]
public sealed class PlantillasMetaAccessTests : IDisposable
{
    private const string Sociedad = "T01";
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    public void Dispose() => _copia.Dispose();

    /// <summary>Meta falsa que guarda las plantillas creadas y las devuelve al leer.</summary>
    private sealed class MetaConPlantillas
    {
        public readonly List<(string Nombre, string Idioma, string Estado, string Id, string Cuerpo)> Plantillas = [];
        public string? ErrorCrear;
        public MetaFalsa Http { get; }

        public MetaConPlantillas(params (string, string, string, string, string)[] iniciales)
        {
            Plantillas.AddRange(iniciales);
            Http = new MetaFalsa(Responder);
        }

        private (HttpStatusCode, string) Responder(HttpRequestMessage p, string? cuerpo)
        {
            var url = p.RequestUri!.ToString();
            if (p.Method == HttpMethod.Get && url.Contains("/message_templates"))
                return (HttpStatusCode.OK, JsonSerializer.Serialize(new
                {
                    data = Plantillas.Select(x => new { name = x.Nombre, language = x.Idioma, status = x.Estado, category = "UTILITY", id = x.Id, parameter_format = "POSITIONAL",
                        components = new object[] { new { type = "BODY", text = x.Cuerpo } } }),
                }));
            if (p.Method == HttpMethod.Get && url.EndsWith("/app")) return (HttpStatusCode.OK, """{"id":"777","name":"App"}""");
            if (p.Method == HttpMethod.Post && url.Contains("/777/uploads")) return (HttpStatusCode.OK, """{"id":"upload:SESION"}""");
            if (p.Method == HttpMethod.Post && url.Contains("/upload:SESION")) return (HttpStatusCode.OK, """{"h":"4::MANEJADOR"}""");
            if (p.Method == HttpMethod.Post && url.Contains("/message_templates"))
            {
                if (ErrorCrear is not null) return (HttpStatusCode.Forbidden, ErrorCrear);
                using var j = JsonDocument.Parse(cuerpo!);
                var nombre = j.RootElement.GetProperty("name").GetString()!;
                var idioma = j.RootElement.GetProperty("language").GetString()!;
                var texto = j.RootElement.GetProperty("components").EnumerateArray().First(c => c.GetProperty("type").GetString() == "BODY") is var b && b.TryGetProperty("text", out var tx) ? tx.GetString()! : "";
                var id = (900 + Plantillas.Count).ToString();
                Plantillas.Add((nombre, idioma, "PENDING", id, texto));
                return (HttpStatusCode.OK, $$"""{"id":"{{id}}","status":"PENDING","category":"UTILITY"}""");
            }
            if (p.Method == HttpMethod.Post)
            {
                var id = url[(url.LastIndexOf('/') + 1)..];
                var i = Plantillas.FindIndex(x => x.Id == id);
                using var j = JsonDocument.Parse(cuerpo!);
                var texto = j.RootElement.GetProperty("components").EnumerateArray().First(c => c.GetProperty("type").GetString() == "BODY") is var b && b.TryGetProperty("text", out var tx) ? tx.GetString()! : "";
                Plantillas[i] = Plantillas[i] with { Estado = "PENDING", Cuerpo = texto };
                return (HttpStatusCode.OK, """{"success":true}""");
            }
            if (p.Method == HttpMethod.Delete)
            {
                var nombre = Uri.UnescapeDataString(url[(url.IndexOf("name=") + 5)..]);
                Plantillas.RemoveAll(x => x.Nombre == nombre);
                return (HttpStatusCode.OK, """{"success":true}""");
            }
            return (HttpStatusCode.NotFound, "{}");
        }
    }

    private async Task<(PlantillasEditables Plantillas, MetaConPlantillas Meta)> PrepararAsync(params (string, string, string, string, string)[] enMeta)
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, Sociedad, "Sociedad sintética");
        await bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO ConexionesWhatsApp (IdSociedad, Activa, IdNumeroTelefono, IdCuentaWhatsApp, TokenProtegido, RegionAws, BucketAws) VALUES (?, True, '1000001', '2000002', ?, 'eu-west-1', 'bucket')",
            Sociedad, SecretoProtegido.Proteger("EAAprueba")));
        var meta = new MetaConPlantillas(enMeta);
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta.Http)), _ => Task.FromResult<CredencialesAwsWhatsApp?>(null), null,
            () => new DateTime(2026, 12, 31, 12, 0, 0));
        await servicio.ActualizarPlantillasAsync(Sociedad);
        return (new PlantillasEditables(bd, () => new DateTime(2026, 12, 31, 12, 0, 0), servicio), meta);
    }

    [Fact]
    public async Task Crear_manda_Utility_con_sus_ejemplos_y_el_estado_queda_en_revision()
    {
        var (p, meta) = await PrepararAsync();
        var r = await p.EnviarAMetaAsync(Sociedad, "estancia_lista", "de");
        Assert.True(r.EsCorrecto, r.EsCorrecto ? "" : r.Errores[0].Mensaje);

        var crear = meta.Http.Peticiones.Single(x => x.Peticion.Method == HttpMethod.Post && x.Peticion.RequestUri!.ToString().Contains("/2000002/message_templates"));
        using var j = JsonDocument.Parse(crear.Cuerpo!);
        Assert.Equal("estancia_lista", j.RootElement.GetProperty("name").GetString());
        Assert.Equal("de", j.RootElement.GetProperty("language").GetString());
        Assert.Equal("UTILITY", j.RootElement.GetProperty("category").GetString());
        var cuerpo = j.RootElement.GetProperty("components")[0];
        Assert.Equal(CatalogoPlantillasWhatsApp.Buscar("estancia_lista")!.Textos["de"], cuerpo.GetProperty("text").GetString());
        Assert.Equal(7, cuerpo.GetProperty("example").GetProperty("body_text")[0].GetArrayLength());

        var fila = (await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "estancia_lista");
        Assert.Equal(EstadoPlantillaIdioma.EnRevision, fila.EstadoEn("de"));
    }

    // Los dígitos de la puerta van en una de Autenticación (propietario 2027-01-02 11:15 y 11:57): texto de Meta, botón «Copiar código», sin aviso ni caducidad.
    [Fact]
    public async Task Crear_codigo_puerta_manda_Autenticacion_con_el_boton_de_copiar_y_sin_aviso_ni_caducidad()
    {
        var (p, meta) = await PrepararAsync();
        var r = await p.EnviarAMetaAsync(Sociedad, "codigo_puerta", "fr");
        Assert.True(r.EsCorrecto, r.EsCorrecto ? "" : r.Errores[0].Mensaje);
        var crear = meta.Http.Peticiones.Single(x => x.Peticion.Method == HttpMethod.Post && x.Peticion.RequestUri!.ToString().Contains("/2000002/message_templates"));
        using var j = JsonDocument.Parse(crear.Cuerpo!);
        var raiz = j.RootElement;
        Assert.Equal("AUTHENTICATION", raiz.GetProperty("category").GetString());
        Assert.Equal(900, raiz.GetProperty("message_send_ttl_seconds").GetInt32());
        Assert.False(raiz.TryGetProperty("parameter_format", out _));
        var c = raiz.GetProperty("components");
        Assert.Equal(2, c.GetArrayLength());
        Assert.Equal("BODY", c[0].GetProperty("type").GetString());
        Assert.False(c[0].GetProperty("add_security_recommendation").GetBoolean());
        Assert.False(c[0].TryGetProperty("text", out _));
        var boton = c[1].GetProperty("buttons")[0];
        Assert.Equal(("OTP", "COPY_CODE"), (boton.GetProperty("type").GetString(), boton.GetProperty("otp_type").GetString()));

        // Su texto no se edita.
        Assert.False((await p.GuardarTextoAsync(Sociedad, "codigo_puerta", "es", "Otro texto {{1}} cualquiera aquí.", ["1"], "Pruebas")).EsCorrecto);
        Assert.True((await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "codigo_puerta").Autenticacion);
    }

    [Fact]
    public void Enviar_una_de_Autenticacion_pone_el_codigo_en_el_cuerpo_y_en_el_boton()
    {
        var l = PlantillaWhatsApp.DeRespuesta("""{"data":[{"name":"codigo_puerta","language":"es","status":"APPROVED","category":"AUTHENTICATION","id":"9","components":[{"type":"BODY","text":"Tu código de verificación es *{{1}}*."},{"type":"BUTTONS","buttons":[{"type":"URL","text":"Copiar código","url":"https://www.whatsapp.com/otp/code/?otp_type=COPY_CODE&code=otp{{1}}"}]}]}]}""");
        var plantilla = Assert.Single(l);
        var valores = ServicioWhatsApp.ValoresAviso(plantilla, ["918273"]);
        Assert.Empty(plantilla.HuecosVacios(valores));
        var json = JsonSerializer.Serialize(plantilla.ComponentesEnvio(valores));
        Assert.Equal("""[{"type":"body","parameters":[{"type":"text","text":"918273"}]},{"type":"button","sub_type":"url","index":"0","parameters":[{"type":"text","text":"918273"}]}]""", json);
    }

    // Meta exige la misma categoría en todos los idiomas de un nombre (error 2388026 del 2027-01-01, al recategorizar contacto_reserva a MARKETING).
    [Fact]
    public async Task Crear_otro_idioma_usa_la_categoria_que_Meta_ya_tiene_para_ese_nombre()
    {
        var (p, meta) = await PrepararAsync(("enlace_tasa_turistica", "es", "PENDING", "701", CatalogoPlantillasWhatsApp.Buscar("enlace_tasa_turistica")!.Textos["es"]));
        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("UPDATE PlantillasWhatsApp SET Categoria = 'MARKETING' WHERE Nombre = 'enlace_tasa_turistica'"));
        Assert.True((await p.EnviarAMetaAsync(Sociedad, "enlace_tasa_turistica", "en")).EsCorrecto);

        var crear = meta.Http.Peticiones.Single(x => x.Peticion.Method == HttpMethod.Post && x.Peticion.RequestUri!.ToString().Contains("/2000002/message_templates"));
        using var j = JsonDocument.Parse(crear.Cuerpo!);
        Assert.Equal("MARKETING", j.RootElement.GetProperty("category").GetString());
    }

    // Historial por plantilla e idioma (propietario 2027-01-02 09:12-09:13): envíos con su respuesta y lecturas; al abrir, solo lo que cambia.
    [Fact]
    public async Task El_historial_anota_el_envio_y_las_lecturas_y_al_abrir_solo_si_cambia()
    {
        var (p, _) = await PrepararAsync();
        Assert.True((await p.EnviarAMetaAsync(Sociedad, "aviso_cerradura", "es", "Pruebas")).EsCorrecto);
        var h = await p.HistorialAsync(Sociedad, "aviso_cerradura", "es");
        var envio = Assert.Single(h);
        Assert.Equal(PlantillasEditables.AccionCrear, envio.Accion);
        Assert.True(envio.Correcto);
        Assert.Equal("PENDING", envio.Estado);
        Assert.Equal("Pruebas", envio.Operador);

        Assert.True((await p.LeerDeMetaAsync(Sociedad, null, siempre: false)).EsCorrecto);
        Assert.Single(await p.HistorialAsync(Sociedad, "aviso_cerradura", "es"));

        Assert.True((await p.LeerDeMetaAsync(Sociedad, "Pruebas", siempre: true, solo: ("aviso_cerradura", "es"))).EsCorrecto);
        h = await p.HistorialAsync(Sociedad, "aviso_cerradura", "es");
        Assert.Equal(2, h.Count);
        Assert.Equal(PlantillasEditables.AccionLeer, h[0].Accion);
        Assert.Empty(await p.HistorialAsync(Sociedad, "cierre_reservas", "es"));

        Assert.True((await p.LeerDeMetaAsync(Sociedad, "Pruebas", siempre: true)).EsCorrecto);
        var falta = Assert.Single(await p.HistorialAsync(Sociedad, "cierre_reservas", "es"));
        Assert.Equal("No está en Meta.", falta.Motivo);
    }

    [Fact]
    public void La_lista_de_Meta_trae_el_motivo_del_rechazo()
    {
        var l = PlantillaWhatsApp.DeRespuesta("""{"data":[{"name":"estancia_lista","language":"es","status":"REJECTED","category":"UTILITY","id":"1","rejected_reason":"INCORRECT_CATEGORY","components":[]},{"name":"x","language":"es","status":"APPROVED","category":"UTILITY","id":"2","rejected_reason":"NONE","components":[]}]}""");
        Assert.Equal("INCORRECT_CATEGORY", l[0].Motivo);
        Assert.Null(l[1].Motivo);
    }

    [Fact]
    public async Task Con_documento_sube_antes_el_PDF_de_ejemplo_y_manda_su_manejador()
    {
        var (p, meta) = await PrepararAsync();
        Assert.True((await p.EnviarAMetaAsync(Sociedad, "mandato_sepa", "es")).EsCorrecto);
        var crear = meta.Http.Peticiones.Single(x => x.Peticion.Method == HttpMethod.Post && x.Peticion.RequestUri!.ToString().Contains("/message_templates"));
        using var j = JsonDocument.Parse(crear.Cuerpo!);
        var cabecera = j.RootElement.GetProperty("components")[0];
        Assert.Equal("DOCUMENT", cabecera.GetProperty("format").GetString());
        Assert.Equal("4::MANEJADOR", cabecera.GetProperty("example").GetProperty("header_handle")[0].GetString());
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(ClienteWhatsApp.PdfEjemplo, 0, 5));
    }

    [Fact]
    public async Task Un_texto_cambiado_se_manda_como_cambio_de_la_plantilla_que_ya_esta()
    {
        var texto = CatalogoPlantillasWhatsApp.Buscar("aviso_cerradura")!.Textos["es"];
        var (p, meta) = await PrepararAsync(("aviso_cerradura", "es", "APPROVED", "501", texto));
        Assert.Equal(AccionMeta.Ninguna, PlantillasEditables.AccionPara((await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "aviso_cerradura"), "es"));

        await p.GuardarTextoAsync(Sociedad, "aviso_cerradura", "es", "Hola, {{1}}. La cerradura de {{2}} avisa de esto: {{3}}. Gracias por revisarla.", ["Marta", "Playa", "batería baja"], "Pruebas");
        var fila = (await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "aviso_cerradura");
        Assert.Equal(AccionMeta.Cambiar, PlantillasEditables.AccionPara(fila, "es"));
        Assert.True((await p.EnviarAMetaAsync(Sociedad, "aviso_cerradura", "es")).EsCorrecto);

        Assert.Contains(meta.Http.Peticiones, x => x.Peticion.Method == HttpMethod.Post && x.Peticion.RequestUri!.AbsolutePath.EndsWith("/501"));
        fila = (await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "aviso_cerradura");
        Assert.Equal(EstadoPlantillaIdioma.EnRevision, fila.EstadoEn("es"));
    }

    [Fact]
    public async Task Sin_permiso_lo_explica_y_no_cambia_nada()
    {
        var (p, meta) = await PrepararAsync();
        meta.ErrorCrear = """{"error":{"message":"(#200) Permissions error","code":200}}""";
        var r = await p.EnviarAMetaAsync(Sociedad, "estancia_lista", "es");
        Assert.False(r.EsCorrecto);
        Assert.Contains("whatsapp_business_management", r.Errores[0].AccionCorrectora);
        Assert.Equal(EstadoPlantillaIdioma.Falta, (await p.CargarAsync(Sociedad)).Single(f => f.Nombre == "estancia_lista").EstadoEn("es"));
    }

    [Fact]
    public async Task La_pantalla_crea_las_que_faltan_tras_confirmar_y_borra_la_propia_tambien_en_Meta()
    {
        var (p, meta) = await PrepararAsync();
        var avisos = new List<string>();
        var vm = new EditorPlantillasWhatsAppVM(p, Sociedad, "Pruebas", avisos.Add, (_, _, _, _) => 0, _ => new object()) { LeerAlAbrir = false };
        await vm.CargarAsync(false);
        var total = vm.NumeroFaltan;
        Assert.Equal(CatalogoPlantillasWhatsApp.Todas.Sum(x => x.Idiomas.Count), total);
        vm.CrearFaltanCommand.Execute(null);
        await EsperarAsync(() => !vm.Ocupado && meta.Plantillas.Count == total, () => $"{meta.Plantillas.Count}/{total} · {string.Join(" | ", avisos)}");
        Assert.Equal(0, vm.NumeroFaltan);

        Assert.True((await p.GuardarPropiaAsync(Sociedad, new PlantillaPropia("recordatorio_pago", "Recordar", false, ["es"], ["Nombre", "Empresa"]), "Pruebas")).EsCorrecto);
        Assert.True((await p.GuardarTextoAsync(Sociedad, "recordatorio_pago", "es", "Hola {{1}}, te recordamos el pago pendiente de este mes. Un saludo, {{2}}. Gracias.", ["Luis", "Empresa"], "Pruebas")).EsCorrecto);
        Assert.True((await p.EnviarAMetaAsync(Sociedad, "recordatorio_pago", "es")).EsCorrecto);
        await vm.CargarAsync(false);
        vm.Seleccionar(vm.Filas.Single(f => f.Nombre == "recordatorio_pago").Celdas.Single(c => c.Idioma == "es"));
        vm.BorrarPropiaCommand.Execute(null);
        await EsperarAsync(() => vm.Filas.All(f => f.Nombre != "recordatorio_pago"), () => string.Join(" | ", avisos));
        Assert.DoesNotContain(meta.Plantillas, x => x.Nombre == "recordatorio_pago");
        Assert.Contains(meta.Http.Peticiones, x => x.Peticion.Method == HttpMethod.Delete);
    }

    private static async Task EsperarAsync(Func<bool> condicion, Func<string> estado)
    {
        for (var i = 0; i < 1200 && !condicion(); i++) await Task.Delay(50);
        Assert.True(condicion(), estado());
    }
}
