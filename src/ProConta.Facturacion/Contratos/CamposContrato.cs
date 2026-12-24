using System.Text.RegularExpressions;

namespace ProConta.Facturacion.Contratos;

/// <summary>Un campo que se puede escribir entre llaves en el texto de una cláusula, con su explicación para «Insertar campo».</summary>
public sealed record CampoContrato(string Nombre, string Grupo, string Descripcion)
{
    /// <summary>Lo que se escribe en el texto: «{Renta}».</summary>
    public string Marcador => "{" + Nombre + "}";
    public override string ToString() => $"{Grupo} · {Nombre}";
}

/// <summary>
/// Catálogo de los campos de las cláusulas (facturacion/contratos/plantillas-de-contrato). Los campos de una persona llevan delante
/// «Firmante.» o «Avalista.» ({Firmante.Nombre}, {Avalista.Identidad}): la cláusula que tiene alguno sale una vez por cada firmante (cada
/// arrendatario) o por cada avalista, y si no hay ninguno, no sale (propietario 2026-12-10 10:12). La sociedad y su firmante son campos normales.
/// El texto admite **negrita** entre dos asteriscos dobles.
/// </summary>
public static partial class CamposContrato
{
    public const string Firmante = "Firmante";
    public const string Avalista = "Avalista";

    [GeneratedRegex(@"\{([\w\.]+)\}")]
    internal static partial Regex Marcador();

    /// <summary>Campos de cada persona; se escriben con el prefijo «Firmante.» o «Avalista.».</summary>
    public static IReadOnlyList<(string Campo, string Descripcion)> DePersona { get; } =
    [
        ("Comparecencia", "Su presentación completa: nombre, DNI o NIF y domicilio; si es una empresa, «representada por» quien firma por ella con su DNI"),
        ("Nombre", "Nombre completo o razón social"),
        ("Identidad", "Su documento con la etiqueta: «DNI 12345678Z», «NIE X1234567L» o «NIF B12345678»"),
        ("NIF", "Solo el número de su DNI, NIE o NIF"),
        ("Domicilio", "Domicilio de su ficha de tercero"),
        ("Representante", "Si es una empresa, quien firma por ella"),
        ("RepresentanteIdentidad", "DNI de quien firma por la empresa, con la etiqueta"),
        ("Telefono", "Teléfono de su ficha o de sus datos de contacto"),
        ("Movil", "Móvil (el contacto etiquetado «móvil» o el primer teléfono que empieza por 6 o 7)"),
        ("Email", "Correo electrónico"),
        ("Iban", "Cuenta bancaria (la de su rol de cliente)"),
        ("Tratamiento", "Vacío: se deja por compatibilidad con los textos de serie"),
    ];

    /// <summary>Todos los campos para la lista «Insertar campo», agrupados.</summary>
    public static IReadOnlyList<CampoContrato> Todos { get; } = Construir();

    private static List<CampoContrato> Construir()
    {
        var r = new List<CampoContrato>
        {
            new("TituloContrato", "Contrato", "Título del tipo de contrato («Contrato de arrendamiento de vivienda»)"),
            new("LugarFirma", "Contrato", "Lugar de la firma"),
            new("FechaFirmaLarga", "Contrato", "Fecha de la firma en letra («15 de diciembre de 2026»)"),
            new("FechaInicioLarga", "Contrato", "Fecha de inicio en letra"),
            new("FechaVencimientoLarga", "Contrato", "Fecha de vencimiento (inicio más la duración) en letra"),
            new("DuracionLetra", "Contrato", "Duración en años, en letra («cinco»)"),
            new("MesesObligadoLetra", "Contrato", "Meses de obligado cumplimiento, en letra"),
            new("DiasPreaviso", "Contrato", "Días de preaviso de renuncia"),
            new("DiasAvisoNoProrroga", "Contrato", "Días de aviso de no prórroga"),
            new("Actividad", "Contrato", "Actividad a la que se destina (local)"),
            new("OcupantesLetra", "Contrato", "Número máximo de ocupantes, en letra"),
            new("Juzgado", "Contrato", "Juzgados competentes (por defecto, los del municipio del activo)"),
            new("Renta", "Renta y pagos", "Renta mensual en cifra («780,00»)"),
            new("RentaLetra", "Renta y pagos", "Renta mensual en letra («SETECIENTOS OCHENTA EUROS»)"),
            new("PrimeraCuota", "Renta y pagos", "Primera cuota en cifra (prorrateada si no empieza el día 1)"),
            new("PorcentajeIva", "Renta y pagos", "IVA de la renta, en tanto por cien"),
            new("PorcentajeRetencion", "Renta y pagos", "Retención de la renta, en tanto por cien"),
            new("IbanArrendatario", "Renta y pagos", "Cuenta del primer arrendatario (recibo domiciliado)"),
            new("TitularCuentaArrendatario", "Renta y pagos", "Titular de la cuenta del primer arrendatario"),
            new("IbanArrendador", "Renta y pagos", "Cuenta de la sociedad (transferencia)"),
            new("GastosArrendatario", "Renta y pagos", "Gastos a cargo del arrendatario («el IBI y la comunidad»)"),
            new("GastosArrendador", "Renta y pagos", "Gastos a cargo del arrendador"),
            new("Fianza", "Fianza", "Fianza legal en cifra"),
            new("FianzaLetra", "Fianza", "Fianza legal en letra"),
            new("FianzaMensualidadesLetra", "Fianza", "Mensualidades de fianza («una mensualidad»)"),
            new("Garantia", "Fianza", "Garantía adicional en cifra"),
            new("GarantiaLetra", "Fianza", "Garantía adicional en letra"),
            new("GarantiaMensualidadesLetra", "Fianza", "Mensualidades de garantía adicional"),
            new("ElInmueble", "Activo", "Cómo llama el tipo al objeto («la vivienda», «el local»)"),
            new("ElInmuebleMayuscula", "Activo", "Lo mismo, con mayúscula inicial"),
            new("UsoManifiestan", "Activo", "Uso que se declara («como vivienda habitual»)"),
            new("DireccionActivo", "Activo", "Dirección del activo"),
            new("MunicipioActivo", "Activo", "Código postal y municipio del activo"),
            new("SuperficieUtil", "Activo", "Superficie útil en m²"),
            new("SuperficieConstruida", "Activo", "Superficie construida en m²"),
            new("ReferenciaCatastral", "Activo", "Referencia catastral"),
            new("CedulaHabitabilidad", "Activo", "Cédula de habitabilidad"),
            new("CertificadoEnergetico", "Activo", "Código del certificado energético"),
            new("LetraConsumo", "Activo", "Letra de consumo del certificado energético"),
            new("LetraEmisiones", "Activo", "Letra de emisiones del certificado energético"),
            new("NombreArrendador", "Sociedad", "Nombre de la sociedad arrendadora"),
            new("NifArrendador", "Sociedad", "NIF de la sociedad"),
            new("DomicilioArrendador", "Sociedad", "Domicilio fiscal de la sociedad"),
            new("FirmanteArrendador", "Sociedad", "Quien firma por la sociedad (empleado administrador)"),
            new("IdentidadFirmanteArrendador", "Sociedad", "DNI de quien firma por la sociedad, con la etiqueta"),
            new("TelefonoArrendador", "Sociedad", "Teléfono de la sociedad"),
            new("EmailArrendador", "Sociedad", "Correo de la sociedad"),
            new("ContactosIntervinientes", "Personas", "Móvil y correo de todas las personas que intervienen y los tienen"),
            new("ContactosArrendatarios", "Personas", "Nombre, teléfono y correo de los arrendatarios"),
            new("ContactosAvalistas", "Personas", "Nombre, teléfono y correo de los avalistas"),
            new("FechaBajaLarga", "Baja", "Fecha de efecto de la baja, en letra"),
            new("FechaContratoLarga", "Baja", "Fecha de firma del contrato que termina, en letra"),
            new("FechaInicioContratoLarga", "Baja", "Fecha de inicio del contrato que termina, en letra"),
            new("MotivoBaja", "Baja", "Causa de la baja («la renuncia de la parte arrendataria»)"),
            new("Desperfectos", "Baja", "Descripción de los desperfectos"),
            new("ImportePendiente", "Baja", "Importe que adeuda el arrendatario en la fecha de la baja, en cifra"),
            new("ConceptoPendiente", "Baja", "De qué es el importe pendiente"),
            new("FianzaDepositada", "Baja", "Fianza que tenía depositada el arrendatario, en cifra"),
            new("FianzaDepositadaLetra", "Baja", "Fianza depositada, en letra"),
            new("FianzaDevolver", "Baja", "Fianza que se devuelve (o que pasa al contrato nuevo), en cifra"),
            new("FianzaDevolverLetra", "Baja", "Fianza que se devuelve, en letra"),
            new("FianzaRetenida", "Baja", "Parte de la fianza que no se devuelve, en cifra"),
            new("MotivoRetencion", "Baja", "Por qué se retiene esa parte de la fianza"),
            new("IbanDevolucion", "Baja", "Cuenta a la que se devuelve la fianza"),
            new("DiasDevolucionLetra", "Baja", "Plazo para devolver la fianza, en días y en letra («treinta»)"),
        };
        r.AddRange(DePersona.Select(p => new CampoContrato($"{Firmante}.{p.Campo}", "Cada firmante", p.Descripcion + ". La cláusula se repite por cada firmante.")));
        r.AddRange(DePersona.Select(p => new CampoContrato($"{Avalista}.{p.Campo}", "Cada avalista", p.Descripcion + ". La cláusula se repite por cada avalista; sin avalistas no sale.")));
        return r;
    }

    /// <summary>Nombres antiguos de los textos de serie, que siguen valiendo.</summary>
    internal static string Canonico(string campo) => campo switch
    {
        "NombreAvalista" => "Avalista.Nombre",
        "TratamientoAvalista" => "Avalista.Tratamiento",
        _ => campo,
    };

    /// <summary>
    /// Por quién se repite un texto: <see cref="Firmante"/> si tiene algún campo de firmante, <see cref="Avalista"/> si tiene alguno de avalista
    /// (o la condición antigua «PorCadaAvalista»); null si sale una vez. Con los dos, manda el de firmante.
    /// </summary>
    public static string? Repeticion(string? texto, string? condicion = null)
    {
        var campos = Marcador().Matches(texto ?? "").Select(m => Canonico(m.Groups[1].Value)).ToList();
        if (campos.Any(c => c.StartsWith(Firmante + ".", StringComparison.OrdinalIgnoreCase))) return Firmante;
        if (campos.Any(c => c.StartsWith(Avalista + ".", StringComparison.OrdinalIgnoreCase))) return Avalista;
        return string.Equals(condicion?.Trim(), "PorCadaAvalista", StringComparison.OrdinalIgnoreCase) ? Avalista : null;
    }

    /// <summary>Los campos de un texto que no existen (para avisar en el editor).</summary>
    public static IReadOnlyList<string> Desconocidos(string? texto)
    {
        var nombres = Todos.Select(c => c.Nombre).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Marcador().Matches(texto ?? "").Select(m => m.Groups[1].Value).Where(c => !nombres.Contains(Canonico(c))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Condiciones de una cláusula automática para elegir de una lista, con su explicación.</summary>
    public static IReadOnlyList<(string Condicion, string Texto)> Condiciones { get; } =
    [
        ("ConIva", "Si la renta lleva IVA"),
        ("FormaPago=Recibo", "Si la forma de pago es recibo domiciliado"),
        ("FormaPago=Transferencia", "Si la forma de pago es transferencia"),
        ("ConIndice", "Si la renta se revisa con un índice"),
        ("Indice=IRAV", "Si el índice de revisión es el IRAV"),
        ("Indice=IPC", "Si el índice de revisión es el IPC"),
        ("ConGarantia", "Si hay garantía adicional"),
        ("ConAvalistas", "Si hay avalistas"),
    ];

    /// <summary>Condiciones de las cláusulas automáticas de un acuerdo de baja (facturacion/contratos/baja-de-contrato).</summary>
    public static IReadOnlyList<(string Condicion, string Texto)> CondicionesBaja { get; } =
    [
        ("Fianza=Devolucion", "Si la fianza se devuelve"),
        ("Fianza=Retencion", "Si el arrendador se queda la fianza"),
        ("Fianza=Traspaso", "Si la fianza pasa al contrato nuevo"),
        ("ConRetencion", "Si se devuelve la fianza con un descuento"),
        ("SinRetencion", "Si la fianza se devuelve entera"),
        ("ConDesperfectos", "Si hay desperfectos"),
        ("SinDesperfectos", "Si no hay desperfectos"),
        ("ConPendiente", "Si el arrendatario adeuda algún importe"),
        ("SinPendiente", "Si el arrendatario no adeuda nada"),
        ("ConContinuidad", "Si se firma un contrato nuevo en el mismo acto"),
        ("SinContinuidad", "Si no hay contrato nuevo"),
    ];
}
