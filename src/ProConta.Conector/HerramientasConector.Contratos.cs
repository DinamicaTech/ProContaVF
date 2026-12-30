using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace ProConta.Conector;

/// <summary>
/// Herramientas de contratos firmados y de datos de terceros (facturacion/contratos/generacion/generar-contratos-a-partir-de-pdf): de lectura, de
/// propuesta (valida sin grabar) y de grabación, que solo se usa con el OK expreso del operador.
/// </summary>
public sealed partial class HerramientasConector
{
    [McpServerTool(Name = "buscar_terceros", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Busca terceros (personas y empresas) por nombre, razón social, nombre comercial o NIF y devuelve su identidad y contacto: id, tipo de persona, nombre y apellidos, " +
        "NIF y su tipo de identificación (NIF, NIE, PASAPORTE…), teléfono, email y si es cliente.")]
    public Task<string> BuscarTerceros([Description("Parte del nombre, de un apellido o del NIF.")] string texto, [Description("Máximo de terceros (1-50).")] int maximo = 20) =>
        Proteger("buscar_terceros", null, null, async () => Texto(await servicio.BuscarTercerosAsync(texto, maximo)));

    [McpServerTool(Name = "ver_tercero", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Identidad y contacto de un tercero por su id.")]
    public Task<string> VerTercero([Description("Id del tercero.")] int idTercero) =>
        Proteger("ver_tercero", null, null, async () => Texto(await servicio.VerTerceroAsync(idTercero)));

    [McpServerTool(Name = "buscar_activos", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Busca los activos (inmuebles, vehículos…) de una sociedad por código, nombre o alias; sin texto, los lista todos (hasta 50).")]
    public Task<string> BuscarActivos(string idSociedad, [Description("Parte del código, del nombre o del alias.")] string? texto = null) =>
        Proteger("buscar_activos", idSociedad, null, async () => Texto(await servicio.BuscarActivosAsync(idSociedad, texto)));

    [McpServerTool(Name = "datos_contratos", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Lo que hace falta para proponer un contrato: los tipos de contrato con sus valores por defecto, las formas de pago (id), los códigos de los gastos que " +
        "pueden ir a cargo del arrendatario y los contratos que ya tiene la sociedad.")]
    public Task<string> DatosContratos(string idSociedad) =>
        Proteger("datos_contratos", idSociedad, null, async () => Texto(await servicio.DatosContratosAsync(idSociedad)));

    [McpServerTool(Name = "programadas", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Facturas programadas de la sociedad, primero las que tienen líneas del activo indicado y las de los terceros indicados: id, cliente, importe mensual, " +
        "si está activa, los activos de sus líneas y el contrato con el que ya está enlazada (si lo está, no se puede enlazar con otro).")]
    public Task<string> Programadas(string idSociedad, [Description("Activo del contrato.")] int? idActivo = null,
        [Description("Arrendatarios del contrato (ids de tercero).")] List<int>? terceros = null, [Description("Máximo (1-100).")] int maximo = 20) =>
        Proteger("programadas", idSociedad, null, async () => Texto(await servicio.ProgramadasAsync(idSociedad, idActivo, terceros, maximo)));

    [McpServerTool(Name = "ver_contrato", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Datos de un contrato de alquiler (C-0001 = 1): estado, activo, firmantes, fechas, renta, fianza, programada enlazada y sus documentos.")]
    public Task<string> VerContrato([Description("Número del contrato.")] int id) =>
        Proteger("ver_contrato", null, null, async () => Texto(await servicio.VerContratoAsync(id)));

    [McpServerTool(Name = "proponer_contrato", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Valida SIN GRABAR NADA un contrato de alquiler ya firmado fuera del programa y devuelve un número de propuesta. Los datos salen del contrato firmado: " +
        "la renta es la de la firma (no la actualizada), y lo que no se indica toma el valor por defecto del tipo. Con 'idProgramada' se enlaza con la factura programada " +
        "que ya lo factura (no se crea otra ni la primera factura); con 'rutaPdfFirmado' se adjunta el PDF firmado y el contrato queda «Firmado». " +
        "Enseña la propuesta al operador en una tabla, con los avisos, y espera su OK antes de llamar a grabar_propuesta_contrato.")]
    public Task<string> ProponerContrato(string idSociedad,
        [Description("Código del tipo de contrato (de datos_contratos, p. ej. «vivienda» o «local»).")] string tipo,
        [Description("Arrendatarios: id del tercero y, si es una empresa, idRepresentante (la persona que firma por ella).")] List<FirmantePedido> arrendatarios,
        [Description("Activo alquilado (de buscar_activos).")] int? idActivo = null,
        [Description("Avalistas (fiadores solidarios): ids de tercero, personas físicas.")] List<FirmantePedido>? avalistas = null,
        [Description("Población donde se firmó.")] string? lugarFirma = null,
        [Description("Fecha de firma, AAAA-MM-DD.")] DateTime? fechaFirma = null,
        [Description("Fecha de inicio del alquiler, AAAA-MM-DD.")] DateTime? fechaInicio = null,
        [Description("Duración en años (el vencimiento es inicio + duración).")] int? duracionAnios = null,
        [Description("Meses de obligado cumplimiento.")] int? mesesObligado = null,
        [Description("Días de preaviso de renuncia del arrendatario.")] int? diasPreaviso = null,
        [Description("Días de aviso de no prórroga del arrendador.")] int? diasAvisoNoProrroga = null,
        [Description("Renta mensual sin IVA de la firma, en euros.")] decimal? renta = null,
        [Description("Forma de pago (id de datos_contratos).")] byte? formaDePago = null,
        [Description("Índice de revisión: IRAV, IPC o vacío (sin revisión).")] string? indice = null,
        [Description("Fianza legal en mensualidades.")] int? fianzaMensualidades = null,
        [Description("Garantía adicional en mensualidades.")] int? garantiaMensualidades = null,
        [Description("Gastos a cargo del arrendatario (códigos de datos_contratos).")] List<string>? gastosArrendatario = null,
        [Description("Número máximo de ocupantes.")] int? ocupantes = null,
        [Description("Juzgados a los que se someten (la población).")] string? juzgado = null,
        [Description("Actividad a la que se destina (locales).")] string? actividad = null,
        [Description("Notas internas: lo que el contrato firmado dice distinto de la ficha (cláusulas propias, primera mensualidad, lecturas…).")] string? notas = null,
        [Description("Factura programada que ya factura este alquiler (de programadas).")] int? idProgramada = null,
        [Description("Ruta completa del PDF firmado en este equipo.")] string? rutaPdfFirmado = null,
        [Description("Poner a los arrendatarios personas el domicilio del activo (por defecto sí; las empresas conservan el suyo). Los cambios salen en «domicilios» y se graban con el contrato.")] bool domicilioDelActivo = true) =>
        Proteger("proponer_contrato", idSociedad, null, async () =>
    {
        var r = await servicio.ProponerContratoAsync(new PeticionContrato(idSociedad, tipo, idActivo, arrendatarios ?? [], avalistas, lugarFirma, fechaFirma, fechaInicio,
            duracionAnios, mesesObligado, diasPreaviso, diasAvisoNoProrroga, renta, formaDePago, indice, fianzaMensualidades, garantiaMensualidades, gastosArrendatario,
            ocupantes, juzgado, actividad, notas, idProgramada, rutaPdfFirmado, domicilioDelActivo));
        return r.EsCorrecto
            ? JsonSerializer.Serialize(new
            {
                propuesta = r.Valor.Numero,
                estado = "Validada, sin grabar",
                r.Valor.Tipo,
                firmantes = r.Valor.Firmantes,
                vencimiento = r.Valor.Vencimiento,
                programada = r.Valor.Programada,
                pdfFirmado = r.Valor.RutaPdf,
                datos = r.Valor.Peticion,
                domicilios = r.Valor.Domicilios,
                avisos = r.Valor.Avisos,
                siguientePaso = $"Enseña el contrato al operador. Solo si dice que está bien, llama a grabar_propuesta_contrato con propuesta = {r.Valor.Numero}.",
            }, Json)
            : Errores(r.Errores);
    });

    [McpServerTool(Name = "grabar_propuesta_contrato", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Graba en ProContaVF una propuesta de proponer_contrato: da de alta el contrato sin crear programada, lo enlaza con la programada indicada y adjunta el PDF " +
        "firmado a Documentos (vinculado al contrato, a los firmantes y al activo); el contrato queda «Firmado». Antes graba los domicilios de «domicilios» (el del activo en los arrendatarios personas). Úsala SOLO cuando el operador haya aceptado expresamente esa propuesta.")]
    public Task<string> GrabarPropuestaContrato([Description("Número de propuesta que devolvió proponer_contrato.")] int propuesta) =>
        Proteger("grabar_propuesta_contrato", null, null, async () =>
    {
        var r = await servicio.GrabarContratoAsync(propuesta);
        return r.EsCorrecto
            ? JsonSerializer.Serialize(new { grabada = propuesta, contrato = r.Valor, nota = "Se ve en Facturación › Contratos de ProContaVF (pulsa Actualizar si está abierto)." }, Json)
            : Errores(r.Errores);
    }, $"propuesta {propuesta}");

    [McpServerTool(Name = "proponer_cambio_tercero", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Valida SIN GRABAR un cambio en la identidad o el contacto de un tercero (p. ej. corregir su nombre o su documento con el del contrato firmado). " +
        "Lo que no se pasa no cambia; un texto vacío borra el teléfono, el email o un campo del domicilio. Devuelve el antes y el después: enséñalo al operador y espera su OK antes de grabar_cambio_tercero.")]
    public Task<string> ProponerCambioTercero([Description("Id del tercero.")] int idTercero,
        [Description("Por qué se cambia, con las palabras del operador.")] string motivo,
        [Description("Nombre de la persona (sin apellidos).")] string? nombrePersona = null,
        string? primerApellido = null, string? segundoApellido = null,
        [Description("Razón social (empresas).")] string? razonSocial = null,
        [Description("NIF, NIE o número de pasaporte.")] string? nif = null,
        [Description("NIF, NIE, CIF, PASAPORTE u otro documento.")] string? tipoIdentificacion = null,
        string? telefono = null, string? email = null,
        [Description("Dirección (vía, número, piso…).")] string? direccion = null, string? codigoPostal = null, string? poblacion = null, string? provincia = null,
        [Description("País, código numérico (724 = España).")] string? pais = null) =>
        Proteger("proponer_cambio_tercero", null, null, async () =>
    {
        var r = await servicio.ProponerCambioTerceroAsync(new PeticionCambioTercero(idTercero, motivo, nombrePersona, primerApellido, segundoApellido, razonSocial, nif,
            tipoIdentificacion, telefono, email, direccion, codigoPostal, poblacion, provincia, pais));
        return r.EsCorrecto
            ? JsonSerializer.Serialize(new
            {
                propuesta = r.Valor.Numero,
                estado = "Validado, sin grabar",
                tercero = idTercero,
                cambios = r.Valor.Cambios,
                siguientePaso = $"Enseña los cambios al operador. Solo si dice que están bien, llama a grabar_cambio_tercero con propuesta = {r.Valor.Numero}.",
            }, Json)
            : Errores(r.Errores);
    }, $"tercero {idTercero}");

    [McpServerTool(Name = "proponer_alta_tercero", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Valida SIN GRABAR el alta de un tercero nuevo (p. ej. un arrendatario del contrato firmado que no está en ProConta; búscalo antes con buscar_terceros). " +
        "Nace sin roles. Rechaza un NIF que ya tiene otro tercero. Enseña los datos al operador y espera su OK antes de grabar_alta_tercero.")]
    public Task<string> ProponerAltaTercero(
        [Description("Por qué se da de alta, con las palabras del operador.")] string motivo,
        [Description("Fisica (persona), Juridica (empresa) o EntidadSinPersonalidad.")] string tipoPersona,
        [Description("Nombre de la persona (sin apellidos).")] string? nombrePersona = null,
        string? primerApellido = null, string? segundoApellido = null,
        [Description("Razón social (empresas).")] string? razonSocial = null,
        [Description("NIF, NIE o número de pasaporte.")] string? nif = null,
        [Description("NIF, NIE, CIF, PASAPORTE u otro documento.")] string? tipoIdentificacion = null,
        string? telefono = null, string? email = null,
        [Description("Dirección (vía, número, piso…).")] string? direccion = null, string? codigoPostal = null, string? poblacion = null, string? provincia = null,
        [Description("País, código numérico (724 = España).")] string? pais = null) =>
        Proteger("proponer_alta_tercero", null, null, async () =>
    {
        var r = await servicio.ProponerAltaTerceroAsync(new PeticionAltaTercero(motivo, tipoPersona, nombrePersona, primerApellido, segundoApellido, razonSocial, nif,
            tipoIdentificacion, telefono, email, direccion, codigoPostal, poblacion, provincia, pais));
        return r.EsCorrecto
            ? JsonSerializer.Serialize(new
            {
                propuesta = r.Valor.Numero,
                estado = "Validado, sin grabar",
                datos = r.Valor.Datos,
                siguientePaso = $"Enseña los datos al operador. Solo si dice que están bien, llama a grabar_alta_tercero con propuesta = {r.Valor.Numero}.",
            }, Json)
            : Errores(r.Errores);
    });

    [McpServerTool(Name = "grabar_alta_tercero", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Da de alta el tercero de proponer_alta_tercero; queda en su historial. Úsala SOLO cuando el operador haya aceptado expresamente esa propuesta.")]
    public Task<string> GrabarAltaTercero([Description("Número de propuesta que devolvió proponer_alta_tercero.")] int propuesta) =>
        Proteger("grabar_alta_tercero", null, null, async () =>
    {
        var r = await servicio.GrabarAltaTerceroAsync(propuesta);
        return r.EsCorrecto ? JsonSerializer.Serialize(new { grabada = propuesta, tercero = r.Valor }, Json) : Errores(r.Errores);
    }, $"propuesta {propuesta}");

    [McpServerTool(Name = "grabar_cambio_tercero", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Graba un cambio de tercero de proponer_cambio_tercero, si su ficha no ha cambiado desde entonces; queda en el historial del tercero. " +
        "Úsala SOLO cuando el operador haya aceptado expresamente ese cambio.")]
    public Task<string> GrabarCambioTercero([Description("Número de propuesta que devolvió proponer_cambio_tercero.")] int propuesta) =>
        Proteger("grabar_cambio_tercero", null, null, async () =>
    {
        var r = await servicio.GrabarCambioTerceroAsync(propuesta);
        return r.EsCorrecto ? JsonSerializer.Serialize(new { grabada = propuesta, tercero = r.Valor }, Json) : Errores(r.Errores);
    }, $"propuesta {propuesta}");
}
