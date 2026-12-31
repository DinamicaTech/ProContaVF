using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Mantenimiento;

/// <summary>
/// Tabla de otro mantenimiento que se edita dentro de la ficha de su padre en vez de tener entrada propia (usabilidad 2026-11-29,
/// maqueta de Parámetros y tablas v2, respuesta 2 del propietario: «las tablas hijas dentro de su padre»).
/// </summary>
/// <param name="Clave">Clave del mantenimiento hijo.</param>
/// <param name="Titulo">Título del apartado dentro de la ficha del padre.</param>
/// <param name="CampoPadre">Campo del hijo con la clave del padre; null si el padre es de registro único y el hijo enseña todas sus filas.</param>
/// <param name="Ayuda">Una frase bajo el título del apartado.</param>
public sealed record TablaHija(string Clave, string Titulo, string? CampoPadre, string Ayuda)
{
    /// <summary>
    /// Las filas no se crean ni se borran: son registros del hijo que ya existen y se enlazan con el padre («Añadir…» elige uno y le pone
    /// la clave del padre; «Quitar» se la quita). Por ejemplo, los centros de coste de una actividad.
    /// </summary>
    public bool Vincular { get; init; }
}

/// <summary>
/// Mantenimiento que se ve como una pestaña más de la ficha de otro, en vez de tener entrada propia en la navegación (propietario 2026-12-31:
/// «una pestaña dentro de la pantalla de configuración de Avaibook para no sobrecargar con más submenús»). Hay dos clases: el que tiene vista
/// propia (un editor completo, con sus cambios y su guardar: su vista ocupa la pestaña entera) y, con <see cref="Tabla"/>, la tabla que se
/// escribe en la propia tabla y se guarda con el «Guardar» de la ficha, como una tabla hija pero en su pestaña.
/// </summary>
/// <param name="Clave">Clave del mantenimiento.</param>
/// <param name="Titulo">Rótulo de la pestaña.</param>
/// <param name="Ayuda">Una frase para la ayuda de la pestaña (y, en una tabla, bajo su título).</param>
public sealed record PestanaFicha(string Clave, string Titulo, string Ayuda)
{
    /// <summary>Es una tabla editable (mantenimiento 1:N sin vista propia), no un editor con vista propia.</summary>
    public bool Tabla { get; init; }
}

/// <summary>Sitio de un mantenimiento en la navegación de Parámetros y tablas y su patrón de edición.</summary>
/// <param name="Clave">Clave del mantenimiento.</param>
/// <param name="Area">Área plegable en la que sale.</param>
/// <param name="Titulo">Título en la navegación y en la cabecera; null, el del proveedor.</param>
/// <param name="EnTabla">Patrón «tabla editable»: se escribe en la propia tabla y se guarda todo junto, sin ficha.</param>
public sealed record SitioMantenimiento(string Clave, string Area, string? Titulo = null, bool EnTabla = false)
{
    public IReadOnlyList<TablaHija> Hijas { get; init; } = [];

    /// <summary>Mantenimientos con vista propia que se ven como pestañas de esta ficha, después de la suya.</summary>
    public IReadOnlyList<PestanaFicha> Pestanas { get; init; } = [];

    /// <summary>Rótulo de la pestaña con la ficha de siempre, cuando hay <see cref="Pestanas"/>.</summary>
    public string TituloPestanaPrincipal { get; init; } = "Datos";
}

/// <summary>
/// Organización de la pantalla Configuración › Parámetros y tablas según la maqueta v2 aceptada por el propietario el 2026-11-29
/// (plataforma/mantenimiento 2026-11-29 14:20): once áreas plegables, el orden de sus entradas, qué tablas se editan en la propia
/// tabla y qué tablas van dentro de la ficha de su padre. Está aquí, en un solo sitio, y no en cada proveedor, para que la pantalla
/// se pueda reorganizar sin tocar los módulos dueños de los datos. Un mantenimiento que no esté en la lista sale en el área de su
/// <see cref="IProveedorMantenimiento.Categoria"/> (o al final, si no es un área conocida): ninguno se queda sin entrada.
/// </summary>
public static class OrganizacionParametros
{
    public static readonly IReadOnlyList<string> Areas =
        ["General", "Empresa", "Contabilidad e IVA", "Cobros y pagos", "Facturación", "Compras", "Activos", "Modelos tributarios", "Documentos", "Correo", "Integraciones"];

    /// <summary>Clave del mantenimiento que junta los tipos y los estados de factura (dos tablas de solo consulta) en una sola entrada.</summary>
    public const string ClaveTiposEstadosFactura = "tiposestadosfactura";

    /// <summary>Las entradas de cada área, en su orden.</summary>
    public static readonly IReadOnlyList<SitioMantenimiento> Sitios =
    [
        new("general", "General"),
        new("atajos", "General"),

        new("sociedades", "Empresa"),
        new("ejercicios", "Empresa"),
        new("cargossociedad", "Empresa"),

        // Plan de cuentas (contabilidad/cuenta-contable/mantenimiento 2026-12-02 19:51): vista propia con el árbol y la ficha, la primera del área.
        new("plancuentas", "Contabilidad e IVA"),
        new("iva", "Contabilidad e IVA", EnTabla: true),
        new("tiposretencion", "Contabilidad e IVA", EnTabla: true),
        new("actividades", "Contabilidad e IVA")
        {
            Hijas =
            [
                new("cambiosdeduccion", "Cambios de deducción", "IdActividad", "Desde qué fecha cambia la deducción del IVA soportado de esta actividad. Cada factura usa la vigente en su fecha."),
                new("actividadcentros", "Centros de coste de la actividad", "IdActividad",
                    "Centros que tienen esta actividad como propia; los que cuelgan de ellos sin actividad propia la heredan. «Añadir centro…» elige uno; «Quitar» lo deja sin actividad propia.")
                    { Vincular = true },
            ],
        },
        // Centros de coste (contabilidad/centros-coste/mantenimiento 2026-12-02 19:42): vista propia con el árbol y la ficha, junto a Actividades.
        new("centroscoste", "Contabilidad e IVA"),
        new("cuentasfiscales", "Contabilidad e IVA"),
        new("plantillasasiento", "Contabilidad e IVA"),

        new("formaspago", "Cobros y pagos", EnTabla: true),
        // Cuentas bancarias de la empresa con su 572 y su 555 (norma43/bancos 2026-12-05 19:19); «Editar cuenta…» de Bancos abre su ficha.
        new("cuentasbancarias", "Cobros y pagos"),
        // Palabras clave bancarias (norma43/asignacion-cuentas/mantenimiento 2026-12-08): vista propia; «Palabras clave…» de Líneas N43 la abre.
        new("palabrasclavebancarias", "Cobros y pagos"),

        new("series", "Facturación"),
        new("conceptos", "Facturación"),
        new("origenesventa", "Facturación", EnTabla: true),
        new("reglasventa", "Facturación"),
        new(ClaveTiposEstadosFactura, "Facturación")
        {
            Hijas =
            [
                new("tiposfactura", "Tipos de factura", null, "Códigos de tipo de factura de la AEAT (F1, R1…)."),
                new("estadosfactura", "Estados de factura", null, "Estados por los que pasa una factura en el programa."),
            ],
        },

        new("reconocimientocompra", "Compras", "Reconocimiento de facturas"),
        new("textosclavecompra", "Compras", EnTabla: true),

        new("activos.tipos", "Activos")
        {
            Hijas = [new("activos.plantillas", "Plantilla de subcuentas", "IdTipoActivo", "Subcuentas que se crean para cada activo de este tipo.")],
        },
        new("activos.tipos-subcuenta", "Activos", EnTabla: true),

        new("empleados190", "Modelos tributarios", "Empleados (190)")
        {
            Hijas = [new("familiaresempleado", "Familiares", "IdEmpleado", "Descendientes y ascendientes del empleado que dan derecho a mínimo familiar en el 190.")],
        },
        new("inmueblesmodelos", "Modelos tributarios", "Inmuebles (180 y 347)", EnTabla: true),
        // Impuesto turístico de Cataluña (facturacion/reservas/impuesto-turistico 2026-12-14): tope de noches y edad exenta, con las tarifas dentro.
        new("impuestoturistico", "Modelos tributarios", "Impuesto turístico")
        {
            Hijas = [new("impuestoturisticotarifas", "Tarifas", null, "Tarifa general y recargo municipal por persona y noche, desde cada fecha. Cada reserva usa la vigente el día de entrada en el municipio de su piso.")],
        },

        new("tiposdocumento", "Documentos", EnTabla: true),

        new("cuentacorreo", "Correo"),
        new("remitentescorreo", "Correo", EnTabla: true),
        new("plantillascorreo", "Correo"),

        new("conexionavaibook", "Integraciones", "Avaibook")
        {
            Hijas = [new("alojamientosavaibook", "Alojamientos", null, "Cada alojamiento de Avaibook con el activo de la empresa al que corresponden sus reservas.")],
            // Mensajes a huéspedes (facturacion/reservas/mensajes-a-huespedes 2026-12-31): es parametrización, no uso diario; pestaña de esta ficha.
            TituloPestanaPrincipal = "Conexión y alojamientos",
            Pestanas = [new("mensajeshuespedes", "Mensajes a huéspedes", "Los mensajes que recibe el huésped: los de Avaibook se escriben aquí y se pegan en sus plantillas; los de ProContaVF se cambian aquí.")],
        },
        // Nuki (integraciones/nuki): token y horas del código, con las cerraduras de cada piso dentro.
        new("conexionnuki", "Integraciones", "Nuki")
        {
            Hijas = [new("cerradurasnuki", "Cerraduras", null, "Cada cerradura de la cuenta de Nuki con el piso donde está: sus reservas reciben el código en ella.")],
            // «Nuki · Avisos por WhatsApp» deja de ser una entrada y pasa a pestaña de esta ficha (propietario 2026-12-31).
            TituloPestanaPrincipal = "Conexión y cerraduras",
            Pestanas = [new("tercerosnukiwhatsapp", "Avisos por WhatsApp", "Quién recibe por WhatsApp los avisos de Nuki y del cierre de reservas y quién puede mandar comandos, por su primer móvil activo.") { Tabla = true }],
        },
        // «WhatsApp · Plantillas» deja de ser una entrada y pasa a pestaña de la ficha de WhatsApp (propietario 2026-12-31 12:45).
        new("conexionwhatsapp", "Integraciones", "WhatsApp")
        {
            TituloPestanaPrincipal = "Conexión",
            Pestanas = [new("plantillaswhatsapp", "Plantillas", "Las plantillas que WhatsApp exige para escribir primero a un cliente: sus textos por idioma, su estado en Meta y las propias para enviar a mano.")],
        },
        new("conexionaws", "Integraciones", "AWS"),
        new("conexioncotizaciones", "Integraciones", "Cotizaciones · EODHD"),
    ];

    /// <summary>
    /// Mantenimientos uno a uno que se ven como columnas o campos de otro (misma clave de registro): las cuentas de cada forma de pago en la
    /// empresa de trabajo van en la tabla de Formas de pago.
    /// </summary>
    public static readonly IReadOnlyList<(string Extra, string Principal, string Grupo)> UnoAUno = [("formaspagosociedad", "formaspago", "empresa")];

    /// <summary>Mantenimientos sin entrada propia: se llega a ellos con la lupa del campo que los usa (Tipos de concepto, desde Conceptos).</summary>
    public static readonly IReadOnlyList<string> SoloPorReferencia = ["tiposconcepto"];

    public static SitioMantenimiento? Sitio(string clave) => Sitios.FirstOrDefault(s => s.Clave == clave);

    /// <summary>
    /// Proveedores tal como los usa la pantalla: los uno a uno, fundidos con su principal, y la entrada que junta tipos y estados de factura.
    /// Los originales se conservan (siguen siendo hijos o destino de referencias).
    /// </summary>
    public static IReadOnlyList<IProveedorMantenimiento> Componer(IEnumerable<IProveedorMantenimiento> proveedores)
    {
        var lista = proveedores.ToList();
        foreach (var (extra, principal, grupo) in UnoAUno)
        {
            var i = lista.FindIndex(p => p.Clave == principal);
            if (i >= 0 && lista.FirstOrDefault(p => p.Clave == extra) is { } e)
                lista[i] = new ProveedorConComplemento(lista[i], new ComplementoUnoAUno(e, grupo));
        }
        if (lista.All(p => p.Clave != ClaveTiposEstadosFactura) && lista.Any(p => p.Clave == "tiposfactura"))
        {
            var i = lista.FindIndex(p => p.Clave == "tiposfactura");
            lista.Insert(i, new ProveedorAgrupacion(ClaveTiposEstadosFactura, "Tipos y estados de factura", "Facturación",
                "Códigos fiscales de la AEAT que usa el programa: los tipos de factura y sus estados. Se consultan, no se cambian.", ["tipo de factura", "estado", "f1", "r1"]));
        }
        return lista;
    }
}

/// <summary>
/// Entrada sin datos propios que solo junta tablas hijas (Tipos y estados de factura): un registro único sin campos ni guardado.
/// </summary>
public sealed class ProveedorAgrupacion(string clave, string titulo, string categoria, string finalidad, IReadOnlyList<string> sinonimos) : ProveedorBase
{
    public override string Clave => clave;
    public override string Titulo => titulo;
    public override string Categoria => categoria;
    public override string Finalidad => finalidad;
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Compartido;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => titulo.ToLowerInvariant();
    public override IReadOnlyList<string> Sinonimos => sinonimos;
    public override IReadOnlyList<CampoMantenimiento> Campos => [];
    public override IReadOnlyList<ColumnaLista> Columnas => [];
    public override string TituloRegistro(RegistroMantenimiento r) => titulo;

    public override Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) =>
        Task.FromResult<IReadOnlyList<RegistroMantenimiento>>([new RegistroMantenimiento(clave)]);

    public override Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<RegistroMantenimiento>.Correcto(registro));
}

/// <summary>
/// Complemento hecho con otro mantenimiento de la misma clave de registro (por ejemplo «Cuentas de las formas de pago» de la empresa de
/// trabajo para «Formas de pago»): sus campos editables se añaden al final, en el grupo <paramref name="grupo"/>, y se guardan con su
/// propio mantenimiento después del principal.
/// </summary>
public sealed class ComplementoUnoAUno(IProveedorMantenimiento extra, string grupo) : IComplementoMantenimiento
{
    private readonly HashSet<string> _propios = [];

    public IProveedorMantenimiento Extra => extra;

    public IReadOnlyList<CampoMantenimiento> Campos => extra.Campos.Where(c => !c.SoloLectura).Select(c => c with { Grupo = grupo, NuevaFila = false }).ToList();
    public IReadOnlyList<AccionMantenimiento> Acciones => [];
    public IReadOnlyList<string> Sinonimos => extra.Sinonimos;
    public bool AlFinal => true;

    public async Task CompletarAsync(IReadOnlyList<RegistroMantenimiento> registros, ContextoMantenimiento contexto)
    {
        var filas = await extra.ListarAsync(contexto);
        foreach (var r in registros)
        {
            var fila = filas.FirstOrDefault(f => Igual(f.Clave, r.Clave));
            if (fila is null) continue;
            foreach (var (k, v) in fila.Valores)
            {
                if (r.Valores.ContainsKey(k) && !_propios.Contains(k)) continue;
                _propios.Add(k);
                r[k] = v;
            }
        }
    }

    public async Task<Resultado> GuardarAsync(object clave, RegistroMantenimiento registro, ContextoMantenimiento contexto)
    {
        var fila = new RegistroMantenimiento(clave);
        foreach (var k in _propios) fila[k] = registro[k];
        foreach (var c in extra.Campos) if (!fila.Valores.ContainsKey(c.Clave)) fila[c.Clave] = registro[c.Clave];
        var errores = extra.Validar(fila);
        if (errores.Count > 0) return Resultado.Fallo(errores.Select(ServicioMantenimiento.ErrorDeCampo));
        var r = await extra.GuardarAsync(fila, contexto);
        return r.EsCorrecto ? Resultado.Correcto() : Resultado.Fallo(r.Errores);
    }

    public Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<ResultadoAccion>.Fallo(ServicioMantenimiento.AccionDesconocida(accion, extra.Titulo)));

    private static bool Igual(object? a, object? b) =>
        a is not null && b is not null && string.Equals(Convert.ToString(a, System.Globalization.CultureInfo.InvariantCulture)?.Trim(),
            Convert.ToString(b, System.Globalization.CultureInfo.InvariantCulture)?.Trim(), StringComparison.OrdinalIgnoreCase);
}
