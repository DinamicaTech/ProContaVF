using ProConta.Activos.Mantenimiento;
using ProConta.Compras.Mantenimiento;
using ProConta.Correo.Mantenimiento;
using ProConta.Facturacion.Ventas;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Fichas de Parámetros y tablas según la maqueta (2026-11-29 16:52): Cuenta de correo por apartados (correo/pantallas/cuenta-correo-apartados),
/// estado de la conexión de las integraciones (plataforma/mantenimiento/estado-conexion-integraciones) y Configuración general por temas
/// (plataforma/mantenimiento/configuracion-general-temas). Sin BD.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class FichasConfiguracionTests
{
    private static readonly ContextoMantenimiento Ctx = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("prueba"));

    private static RegistroMantenimiento Registro(params (string Clave, object? Valor)[] valores) =>
        new("T01", valores.ToDictionary(v => v.Clave, v => v.Valor));

    // ---------- Cuenta de correo ----------
    [Fact]
    public void Cuenta_de_correo_va_en_tres_apartados_con_cada_prueba_en_el_suyo()
    {
        var p = new ProveedorCuentaCorreo(null!, null!, null!);
        Assert.True(p.SoloApartados);
        Assert.Equal(["Cuenta", "Envío (SMTP)", "Recepción (POP3)"], p.Grupos.Select(g => g.Titulo));
        Assert.Equal(["probarenvio"], p.Grupos.Single(g => g.Clave == "smtp").Acciones);
        Assert.Equal(["probarrecepcion"], p.Grupos.Single(g => g.Clave == "pop").Acciones);
        Assert.Empty(p.Grupos.Single(g => g.Clave == "cta").Acciones);
        // Las dos pruebas siguen en «Acciones» y cada botón apunta a una acción que existe.
        Assert.All(p.Grupos.SelectMany(g => g.Acciones), a => Assert.Contains(p.Acciones, x => x.Clave == a));
        // Ningún campo se queda fuera de los tres apartados.
        Assert.All(p.Campos, c => Assert.Contains(p.Grupos, g => g.Clave == c.Grupo));
    }

    // ---------- Configuración general ----------
    [Fact]
    public void Configuracion_general_va_por_temas_con_la_identificacion_plegada_al_final()
    {
        var p = new ProveedorConfiguracionGeneral(null!);
        Assert.True(p.SoloApartados);
        Assert.Equal(["Contabilidad", "Carpetas de documentos", "Correo", "Acceso", "Servicios externos", "VeriFactu", "Identificación del sistema informático"], p.Grupos.Select(g => g.Titulo));
        Assert.Equal([false, false, false, false, false, false, true], p.Grupos.Select(g => g.Plegado));
        // Cada campo visible está en uno de los temas; «Modificado el / por» no se ve en la ficha: va al pie.
        Assert.All(p.Campos.Where(c => !c.Oculto), c => Assert.Contains(p.Grupos, g => g.Clave == c.Grupo));
        Assert.Equal(["FechaModificacion", "OperadorModificacion"], p.Campos.Where(c => c.Oculto).Select(c => c.Clave));
        Assert.Contains(p.Campos, c => c.Clave == "UmbralCuadreMayor" && c.Grupo == "con");
        Assert.Contains(p.Campos, c => c.Clave == "OcultarListaOperadoresAcceso" && c.Grupo == "acc");
        Assert.Contains(p.Campos, c => c.Clave == "VeriFactuActivo" && c.Grupo == "vf");
        Assert.Contains(p.Campos, c => c.Clave == "RutaDatosVeriFactu" && c.Grupo == "vf");
        Assert.Contains(p.Campos, c => c.Clave == "EndpointIPC" && c.Grupo == "ext");
    }

    [Fact]
    public void La_politica_de_contrasenas_va_en_Acceso_y_no_exige_mas_tipos_que_caracteres()
    {
        // seguridad/permisos/politica-contrasenas 2026-11-30.
        var p = new ProveedorConfiguracionGeneral(null!);
        Assert.Equal(["OcultarListaOperadoresAcceso", "ContrasenaObligatoria", "ContrasenaLongitudMinima", "ContrasenaTiposCaracter"],
            p.Campos.Where(c => c.Grupo == "acc").Select(c => c.Clave));
        Assert.Equal((0m, 64m), p.Campos.Where(c => c.Clave == "ContrasenaLongitudMinima").Select(c => (c.Minimo!.Value, c.Maximo!.Value)).Single());
        Assert.Equal((0m, 4m), p.Campos.Where(c => c.Clave == "ContrasenaTiposCaracter").Select(c => (c.Minimo!.Value, c.Maximo!.Value)).Single());

        IReadOnlyList<ErrorCampo> Errores(int longitud, int tipos) =>
            p.Validar(Registro(("ContrasenaLongitudMinima", (decimal)longitud), ("ContrasenaTiposCaracter", (decimal)tipos))).Where(e => e.Campo == "ContrasenaTiposCaracter").ToList();
        Assert.Single(Errores(3, 4));
        Assert.Empty(Errores(8, 2));
        Assert.Empty(Errores(0, 4)); // sin longitud mínima no hay choque
        Assert.Single(Errores(8, 5)); // fuera de rango
    }

    [Fact]
    public void La_identificacion_plegada_se_resume_en_una_linea()
    {
        var sis = new ProveedorConfiguracionGeneral(null!).Grupos.Single(g => g.Clave == "sis");
        var r = Registro(("SistemaInformaticoNombre", "ProContaVF"), ("SistemaInformaticoVersion", "1.4"), ("SistemaInformaticoNumeroInstalacion", "0001"),
            ("SistemaInformaticoNIF", "B00000000"));
        Assert.Equal("ProContaVF · versión 1.4 · instalación 0001 · productor B00000000", sis.Resumen!(r));
        Assert.Equal("Sin rellenar", sis.Resumen!(Registro()));
    }

    [Fact]
    public void El_pie_dice_cuando_y_quien_cambio_la_configuracion()
    {
        var p = new ProveedorConfiguracionGeneral(null!);
        Assert.Equal("Modificado el 27/11/2026 por Ronald", p.TextoPie(Registro(("FechaModificacion", new DateTime(2026, 11, 27, 9, 30, 0)), ("OperadorModificacion", "Ronald"))));
        Assert.Null(p.TextoPie(Registro(("FechaModificacion", null), ("OperadorModificacion", null))));
    }

    // ---------- Estado de la conexión: lo que dice cada integración según lo guardado ----------
    [Fact]
    public void Aws_dice_su_estado_segun_las_claves_guardadas()
    {
        IConEstadoConexion p = new ProveedorConexionAws(null!);
        Assert.Equal("probar", p.AccionProbar);
        var sinClaves = p.EstadoGuardado(Registro(("Region", null), ("ClaveAcceso", null), ("EstadoSecreto", "No")));
        Assert.Equal(NivelConexion.SinProbar, sinClaves.Nivel);
        Assert.Contains("perfil de AWS", sinClaves.Detalle);
        var guardadas = p.EstadoGuardado(Registro(("Region", "eu-west-1"), ("ClaveAcceso", "AKIAEJEMPLO12345678"), ("EstadoSecreto", "Sí")));
        Assert.Equal(NivelConexion.SinProbar, guardadas.Nivel);
        Assert.Contains("AKIA…5678", guardadas.Detalle);
        Assert.DoesNotContain("EJEMPLO", guardadas.Detalle);
        Assert.Equal(NivelConexion.Fallida, p.EstadoGuardado(Registro(("Region", "eu-west-1"), ("ClaveAcceso", "AKIAEJEMPLO12345678"), ("EstadoSecreto", "No se puede leer: escríbela de nuevo"))).Nivel);
    }

    [Fact]
    public void Eodhd_dice_su_estado_y_su_prueba_se_llama_probar_la_conexion()
    {
        var proveedor = new ProveedorConexionCotizaciones(null!, null);
        IConEstadoConexion p = proveedor;
        Assert.Equal("Probar la conexión", proveedor.Acciones.Single(a => a.Clave == p.AccionProbar).Texto);
        Assert.Equal(NivelConexion.Neutro, p.EstadoGuardado(Registro(("Activa", true), ("EstadoClave", "No"))).Nivel);
        Assert.Equal(NivelConexion.SinProbar, p.EstadoGuardado(Registro(("Activa", true), ("EstadoClave", "Sí"))).Nivel);
        Assert.Equal("Clave guardada, consulta desactivada", p.EstadoGuardado(Registro(("Activa", false), ("EstadoClave", "Sí"))).Titulo);
        Assert.Equal(NivelConexion.Fallida, p.EstadoGuardado(Registro(("Activa", true), ("EstadoClave", "No se puede leer: escríbela de nuevo"))).Nivel);
    }

    [Fact]
    public void Avaibook_dice_su_estado_con_la_ultima_importacion()
    {
        IConEstadoConexion p = new ProveedorConexionAvaibook(null!, null!);
        var guardado = p.EstadoGuardado(Registro(("Activa", true), ("EstadoToken", "Sí"), ("UltimaImportacion", "28/11/2026 08:00 · prueba · 3 reservas")));
        Assert.Equal(NivelConexion.SinProbar, guardado.Nivel);
        Assert.Contains("Última importación: 28/11/2026 08:00", guardado.Detalle);
        Assert.Equal(NivelConexion.Neutro, p.EstadoGuardado(Registro(("Activa", false), ("EstadoToken", "Sí"), ("UltimaImportacion", "Nunca"))).Nivel);
        Assert.Equal(NivelConexion.Neutro, p.EstadoGuardado(Registro(("Activa", true), ("EstadoToken", "No"), ("UltimaImportacion", "Nunca"))).Nivel);
    }

    // ---------- Estado de la conexión: la última prueba, mientras el programa está abierto ----------
    [Fact]
    public async Task La_ultima_prueba_se_pinta_encima_de_lo_guardado_y_se_olvida_al_guardar()
    {
        var p = new ConexionFalsa();
        var servicio = new ServicioMantenimiento([p], () => Task.FromResult(true));
        var r = Registro(("Clave", "x"));

        Assert.Equal(NivelConexion.SinProbar, servicio.EstadoConexion(p, r, Ctx)!.Nivel);

        p.Correcta = true;
        await servicio.EjecutarAsync(p, "probar", r, Ctx);
        var bien = servicio.EstadoConexion(p, r, Ctx)!;
        Assert.Equal(NivelConexion.Correcta, bien.Nivel);
        Assert.Equal("Conectado", bien.Titulo);
        Assert.Contains("Responde bien", bien.Detalle);
        Assert.Contains("hoy a las", bien.Detalle);

        p.Correcta = false;
        await servicio.EjecutarAsync(p, "probar", r, Ctx);
        var mal = servicio.EstadoConexion(p, r, Ctx)!;
        Assert.Equal(NivelConexion.Fallida, mal.Nivel);
        Assert.Contains("No responde", mal.Detalle);

        // Otra sociedad no ve la prueba de esta.
        var otra = Ctx with { Trabajo = new ContextoSociedadEjercicio("T02", 9002, 2026) };
        Assert.Equal(NivelConexion.SinProbar, servicio.EstadoConexion(p, r, otra)!.Nivel);

        // Con datos nuevos guardados, la prueba anterior ya no vale.
        await servicio.GuardarAsync(p, r, Ctx);
        Assert.Equal(NivelConexion.SinProbar, servicio.EstadoConexion(p, r, Ctx)!.Nivel);
    }

    [Fact]
    public async Task Sin_datos_que_probar_no_se_pinta_ninguna_prueba_y_sin_integracion_no_hay_banda()
    {
        var p = new ConexionFalsa { Correcta = true };
        var servicio = new ServicioMantenimiento([p], () => Task.FromResult(true));
        await servicio.EjecutarAsync(p, "probar", Registro(("Clave", "x")), Ctx);
        Assert.Equal(NivelConexion.Neutro, servicio.EstadoConexion(p, Registro(("Clave", null)), Ctx)!.Nivel);
        Assert.Null(servicio.EstadoConexion(new ProveedorConfiguracionGeneral(null!), Registro(), Ctx));
    }

    private sealed class ConexionFalsa : ProveedorBase, IConEstadoConexion
    {
        public bool Correcta { get; set; }
        public override string Clave => "conexionfalsa";
        public override string Titulo => "Conexión falsa";
        public override string Categoria => "Integraciones";
        public override string Finalidad => "Prueba.";
        public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
        public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
        public override string NombreRegistro => "conexión";
        public override IReadOnlyList<CampoMantenimiento> Campos => [new("Clave", "Clave") { Ayuda = "Clave de prueba." }];
        public override IReadOnlyList<ColumnaLista> Columnas => [];
        public override IReadOnlyList<AccionMantenimiento> Acciones => [new("probar", "Probar la conexión", "Prueba.", Modifica: false)];
        public string AccionProbar => "probar";

        public EstadoConexion EstadoGuardado(RegistroMantenimiento r) => r.Texto("Clave") is null
            ? new(NivelConexion.Neutro, "Sin clave", "Escribe la clave.")
            : new(NivelConexion.SinProbar, "Clave guardada", "Sin probar.");

        public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) => Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([]);
        public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c) => Task.FromResult(Resultado<RegistroMantenimiento>.Correcto(r));

        public override Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento r, ContextoMantenimiento c) => Task.FromResult(Correcta
            ? Resultado<ResultadoAccion>.Correcto(new ResultadoAccion("Responde bien."))
            : Resultado<ResultadoAccion>.Fallo(new Error("Prueba.Falla", "No responde.")));
    }
}
