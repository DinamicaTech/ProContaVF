using System.Globalization;
namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Migraciones pedidas por contabilidad/procesos/aplicacion-resultado (socios y reparto de dividendos).</summary>
public static class MigracionesDividendos
{
    /// <summary>
    /// Socios y reparto de dividendos (contabilidad/procesos/aplicacion-resultado 2026-11-16 17:55): el rol Socio de los terceros con su %
    /// de participación y sus subcuentas 526 (dividendo a pagar) y 4751 (retención) por sociedad (terceros/roles), cada reparto con su detalle
    /// por socio y, en SociedadesEjercicios, el % de retención de dividendos y la cuenta de reservas de la que salen (vacíos: 19 % y 1130000).
    /// Solo estructura, sin datos.
    /// </summary>
    public static Migracion Dividendos { get; } = new(
        "20261116_1800_DIVIDENDOS", 261116018,
        "Socios por sociedad, repartos de dividendos y retención y reservas de dividendos del ejercicio.",
        "contabilidad/procesos/aplicacion-resultado",
        new CrearTabla("Socios",
            "CREATE TABLE Socios (IdSocio COUNTER CONSTRAINT PK_Socios PRIMARY KEY, " +
            "IdTercero LONG NOT NULL CONSTRAINT FK_Socios_Tercero REFERENCES Terceros (IdTercero), " +
            "Activo YESNO NOT NULL, FechaAlta DATETIME NOT NULL, Notas LONGTEXT)"),
        new CrearIndice("Socios", "UX_Socios_Tercero", "CREATE UNIQUE INDEX UX_Socios_Tercero ON Socios (IdTercero)"),
        new CrearTabla("SociosSociedad",
            "CREATE TABLE SociosSociedad (IdSocioSociedad COUNTER CONSTRAINT PK_SociosSociedad PRIMARY KEY, " +
            "IdSocio LONG NOT NULL CONSTRAINT FK_SociosSociedad_Socio REFERENCES Socios (IdSocio), " +
            "IdSociedad TEXT(3) NOT NULL CONSTRAINT FK_SociosSociedad_Sociedad REFERENCES Sociedades (IdSociedad), " +
            "Participacion DECIMAL(9,4), " +
            "IdIdentidadDividendos LONG CONSTRAINT FK_SociosSociedad_Dividendos REFERENCES IdentidadesContables (IdIdentidadContable), " +
            "IdIdentidadRetencion LONG CONSTRAINT FK_SociosSociedad_Retencion REFERENCES IdentidadesContables (IdIdentidadContable), " +
            "Activo YESNO NOT NULL)"),
        new CrearIndice("SociosSociedad", "UX_SociosSociedad_SocioSociedad",
            "CREATE UNIQUE INDEX UX_SociosSociedad_SocioSociedad ON SociosSociedad (IdSocio, IdSociedad)"),
        new CrearTabla("RepartosDividendos",
            "CREATE TABLE RepartosDividendos (IdRepartoDividendos COUNTER CONSTRAINT PK_RepartosDividendos PRIMARY KEY, " +
            "IdSociedadEjercicio LONG NOT NULL CONSTRAINT FK_RepartosDividendos_Ejercicio REFERENCES SociedadesEjercicios (IdSociedadEjercicio), " +
            "Fecha DATETIME NOT NULL, PorcentajeRetencion DECIMAL(9,4) NOT NULL, CuentaReservas TEXT(10) NOT NULL, " +
            "Neto CURRENCY NOT NULL, Bruto CURRENCY NOT NULL, Retencion CURRENCY NOT NULL, Motivo TEXT(255), IdAsiento LONG, " +
            "Operador TEXT(100), FechaHoraConfirmacion DATETIME NOT NULL)"),
        new CrearIndice("RepartosDividendos", "IX_RepartosDividendos_Ejercicio",
            "CREATE INDEX IX_RepartosDividendos_Ejercicio ON RepartosDividendos (IdSociedadEjercicio, Fecha)"),
        new CrearTabla("RepartosDividendosSocios",
            "CREATE TABLE RepartosDividendosSocios (IdRepartoDividendosSocio COUNTER CONSTRAINT PK_RepartosDividendosSocios PRIMARY KEY, " +
            "IdRepartoDividendos LONG NOT NULL CONSTRAINT FK_RepartosDividendosSocios_Reparto REFERENCES RepartosDividendos (IdRepartoDividendos), " +
            "IdSocio LONG NOT NULL CONSTRAINT FK_RepartosDividendosSocios_Socio REFERENCES Socios (IdSocio), " +
            "Participacion DECIMAL(9,4), Neto CURRENCY NOT NULL, Bruto CURRENCY NOT NULL, Retencion CURRENCY NOT NULL, " +
            "CuentaDividendos TEXT(10) NOT NULL, CuentaRetencion TEXT(10) NOT NULL)"),
        new CrearIndice("RepartosDividendosSocios", "UX_RepartosDividendosSocios_RepartoSocio",
            "CREATE UNIQUE INDEX UX_RepartosDividendosSocios_RepartoSocio ON RepartosDividendosSocios (IdRepartoDividendos, IdSocio)"),
        new AnadirColumna("SociedadesEjercicios", "PorcentajeRetencionDividendos", "DECIMAL(9,4)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaReservasDividendos", "TEXT(10)"))
    {
        Descripciones =
        [
            new("Socios", null, "Rol Socio de un tercero (terceros/roles): la persona que participa en el capital de una sociedad y cobra dividendos."),
            new("Socios", "IdSocio", "Identificador del rol Socio."),
            new("Socios", "IdTercero", "Tercero que tiene el rol (uno como mucho por tercero)."),
            new("Socios", "Activo", "Si el rol está activo en alguna sociedad; al quitarlo la fila se conserva."),
            new("Socios", "FechaAlta", "Día en que se dio el rol."),
            new("Socios", "Notas", "Notas del rol."),
            new("SociosSociedad", null, "Datos del socio en cada sociedad: su % de participación vigente y sus subcuentas 526 y 4751 (terceros/roles). Los cambios del % quedan en el historial de la ficha."),
            new("SociosSociedad", "IdSocioSociedad", "Identificador de la fila."),
            new("SociosSociedad", "IdSocio", "Socio."),
            new("SociosSociedad", "IdSociedad", "Sociedad de la que es socio."),
            new("SociosSociedad", "Participacion", "Participación vigente en el capital, en porcentaje (50 = 50 %). Reparte los dividendos y los pagos entre socios."),
            new("SociosSociedad", "IdIdentidadDividendos", "Subcuenta 526 (dividendo activo a pagar) del socio; en cada ejercicio se usa la cuenta de esta identidad."),
            new("SociosSociedad", "IdIdentidadRetencion", "Subcuenta 4751 (retención de dividendos) del socio; en cada ejercicio se usa la cuenta de esta identidad."),
            new("SociosSociedad", "Activo", "Si es socio de la sociedad; al quitarlo la fila se conserva con sus subcuentas."),
            new("RepartosDividendos", null, "Reparto de dividendos confirmado: su fecha, retención, cuenta de reservas, totales y su asiento (lote contabilidad/procesos/aplicacion-resultado · DIVIDENDOS · IdRepartoDividendos)."),
            new("RepartosDividendos", "IdRepartoDividendos", "Identificador del reparto; es la clave del lote de su asiento."),
            new("RepartosDividendos", "IdSociedadEjercicio", "Ejercicio en que se reparte."),
            new("RepartosDividendos", "Fecha", "Fecha del reparto y de su asiento."),
            new("RepartosDividendos", "PorcentajeRetencion", "Retención aplicada, en porcentaje (19 = 19 %)."),
            new("RepartosDividendos", "CuentaReservas", "Cuenta de reservas que se carga por el bruto."),
            new("RepartosDividendos", "Neto", "Suma de lo que perciben los socios."),
            new("RepartosDividendos", "Bruto", "Suma de los brutos de los socios: lo que sale de reservas."),
            new("RepartosDividendos", "Retencion", "Suma de las retenciones de los socios (a ingresar en Hacienda)."),
            new("RepartosDividendos", "Motivo", "Motivo de la última corrección (vacío en el primer reparto)."),
            new("RepartosDividendos", "IdAsiento", "Asiento del reparto."),
            new("RepartosDividendos", "Operador", "Operador que lo confirmó o corrigió por última vez."),
            new("RepartosDividendos", "FechaHoraConfirmacion", "Fecha y hora de la última confirmación."),
            new("RepartosDividendosSocios", null, "Detalle por socio de un reparto de dividendos."),
            new("RepartosDividendosSocios", "IdRepartoDividendosSocio", "Identificador de la fila."),
            new("RepartosDividendosSocios", "IdRepartoDividendos", "Reparto."),
            new("RepartosDividendosSocios", "IdSocio", "Socio."),
            new("RepartosDividendosSocios", "Participacion", "Participación del socio al repartir, en porcentaje."),
            new("RepartosDividendosSocios", "Neto", "Lo que percibe el socio."),
            new("RepartosDividendosSocios", "Bruto", "Neto / (1 − retención), redondeado al céntimo (al alza en el medio céntimo)."),
            new("RepartosDividendosSocios", "Retencion", "Bruto − neto."),
            new("RepartosDividendosSocios", "CuentaDividendos", "Subcuenta 526 del socio usada en el asiento."),
            new("RepartosDividendosSocios", "CuentaRetencion", "Subcuenta 4751 del socio usada en el asiento."),
            new("SociedadesEjercicios", "PorcentajeRetencionDividendos", "Retención de los dividendos del ejercicio, en porcentaje (vacía: 19 %)."),
            new("SociedadesEjercicios", "CuentaReservasDividendos", "Cuenta de reservas de la que salen los dividendos (vacía: 1130000)."),
        ],
    };

    /// <summary>
    /// Aplicación del resultado y acta del reparto de dividendos (contabilidad/procesos/aplicacion-resultado 2026-11-17 20:10): cada aplicación del
    /// resultado de un ejercicio (129 a reservas, a la 121 o a dividendos) con su asiento; en Ejercicios, las cuentas de reserva legal (112) y de
    /// resultados negativos (121); en Empresas, el valor nominal de la participación; en el rol Socio, sus participaciones, su numeración y su
    /// cargo en la junta (Presidente o Secretario); en el rol Empleado, si es administrador y con qué cargo, y en Empleados la nacionalidad, la
    /// profesión y el estado civil que salen en el acta. Solo estructura, sin datos.
    /// </summary>
    public static Migracion AplicacionResultado { get; } = new(
        "20261117_2010_APLICACION_RESULTADO", 261117020,
        "Aplicación del resultado del ejercicio y datos de socios y administrador para el acta del reparto de dividendos.",
        "contabilidad/procesos/aplicacion-resultado",
        new CrearTabla("AplicacionesResultado",
            "CREATE TABLE AplicacionesResultado (IdAplicacionResultado COUNTER CONSTRAINT PK_AplicacionesResultado PRIMARY KEY, " +
            "IdSociedadEjercicio LONG NOT NULL CONSTRAINT FK_AplicacionesResultado_Ejercicio REFERENCES SociedadesEjercicios (IdSociedadEjercicio), " +
            "EjercicioResultado LONG NOT NULL, Fecha DATETIME NOT NULL, Resultado CURRENCY NOT NULL, Compensacion CURRENCY NOT NULL, ReservaLegal CURRENCY NOT NULL, " +
            "Dividendos CURRENCY NOT NULL, Voluntarias CURRENCY NOT NULL, CuentaResultado TEXT(10) NOT NULL, CuentaReservaLegal TEXT(10) NOT NULL, " +
            "CuentaVoluntarias TEXT(10) NOT NULL, CuentaResultadosNegativos TEXT(10) NOT NULL, IdRepartoDividendos LONG, IdAsiento LONG, Motivo TEXT(255), " +
            "Operador TEXT(100), FechaHoraConfirmacion DATETIME NOT NULL)"),
        new CrearIndice("AplicacionesResultado", "UX_AplicacionesResultado_Ejercicio",
            "CREATE UNIQUE INDEX UX_AplicacionesResultado_Ejercicio ON AplicacionesResultado (IdSociedadEjercicio, EjercicioResultado)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaReservaLegal", "TEXT(10)"),
        new AnadirColumna("SociedadesEjercicios", "CuentaResultadosNegativos", "TEXT(10)"),
        new AnadirColumna("Sociedades", "ValorNominalParticipacion", "CURRENCY"),
        new AnadirColumna("SociosSociedad", "Participaciones", "LONG"),
        new AnadirColumna("SociosSociedad", "NumeracionParticipaciones", "TEXT(255)"),
        new AnadirColumna("SociosSociedad", "CargoJunta", "TEXT(20)"),
        new AnadirColumna("EmpleadosSociedad", "Administrador", "YESNO"),
        new AnadirColumna("EmpleadosSociedad", "CargoAdministrador", "TEXT(50)"),
        new AnadirColumna("Empleados", "Nacionalidad", "TEXT(50)"),
        new AnadirColumna("Empleados", "Profesion", "TEXT(100)"),
        new AnadirColumna("Empleados", "EstadoCivil", "TEXT(150)"))
    {
        Descripciones =
        [
            new("AplicacionesResultado", null, "Aplicación del resultado de un ejercicio, grabada en el siguiente: la 129 a la 121, a reserva legal, a dividendos y a voluntarias (lote contabilidad/procesos/aplicacion-resultado · APLICACION · año del resultado)."),
            new("AplicacionesResultado", "IdAplicacionResultado", "Identificador de la aplicación."),
            new("AplicacionesResultado", "IdSociedadEjercicio", "Ejercicio en que se graba (el siguiente al del resultado)."),
            new("AplicacionesResultado", "EjercicioResultado", "Año del resultado que se aplica."),
            new("AplicacionesResultado", "Fecha", "Fecha de la aplicación (la de la junta) y de su asiento."),
            new("AplicacionesResultado", "Resultado", "Resultado aplicado: saldo acreedor de la cuenta de resultados (negativo si hubo pérdida)."),
            new("AplicacionesResultado", "Compensacion", "Parte del beneficio que compensa resultados negativos de ejercicios anteriores (121)."),
            new("AplicacionesResultado", "ReservaLegal", "Parte del beneficio que va a reserva legal (112)."),
            new("AplicacionesResultado", "Dividendos", "Parte del beneficio que va a dividendos (bruto), con su reparto en RepartosDividendos."),
            new("AplicacionesResultado", "Voluntarias", "Resto del beneficio, a reservas voluntarias (113)."),
            new("AplicacionesResultado", "CuentaResultado", "Cuenta de resultados que se salda (129)."),
            new("AplicacionesResultado", "CuentaReservaLegal", "Cuenta de reserva legal usada."),
            new("AplicacionesResultado", "CuentaVoluntarias", "Cuenta de reservas voluntarias usada."),
            new("AplicacionesResultado", "CuentaResultadosNegativos", "Cuenta de resultados negativos de ejercicios anteriores usada (121)."),
            new("AplicacionesResultado", "IdRepartoDividendos", "Reparto de dividendos con cargo al resultado que se hizo con la aplicación (vacío: sin dividendos)."),
            new("AplicacionesResultado", "IdAsiento", "Asiento de la aplicación."),
            new("AplicacionesResultado", "Motivo", "Motivo de la última corrección."),
            new("AplicacionesResultado", "Operador", "Operador que la confirmó o corrigió por última vez."),
            new("AplicacionesResultado", "FechaHoraConfirmacion", "Fecha y hora de la última confirmación."),
            new("SociedadesEjercicios", "CuentaReservaLegal", "Cuenta de reserva legal de la aplicación del resultado (vacía: 1120000)."),
            new("SociedadesEjercicios", "CuentaResultadosNegativos", "Cuenta de resultados negativos de ejercicios anteriores de la aplicación del resultado (vacía: 1210000)."),
            new("Sociedades", "ValorNominalParticipacion", "Valor nominal de cada participación social en euros; con las participaciones de cada socio da su capital en el acta del reparto de dividendos."),
            new("SociosSociedad", "Participaciones", "Número de participaciones sociales del socio (sale en el acta del reparto de dividendos)."),
            new("SociosSociedad", "NumeracionParticipaciones", "Numeración de las participaciones del socio, en texto (por ejemplo «Del 951 al 1.950, ambos inclusive»)."),
            new("SociosSociedad", "CargoJunta", "Cargo del socio en la junta: PRESIDENTE o SECRETARIO (vacío: ninguno). Sale en el acta del reparto de dividendos."),
            new("EmpleadosSociedad", "Administrador", "Si el empleado es administrador de la sociedad (sale en el acta del reparto de dividendos)."),
            new("EmpleadosSociedad", "CargoAdministrador", "Cargo del administrador (vacío: Administrador único)."),
            new("Empleados", "Nacionalidad", "Nacionalidad de la persona (para el acta del reparto de dividendos si es administrador)."),
            new("Empleados", "Profesion", "Profesión de la persona (para el acta del reparto de dividendos si es administrador)."),
            new("Empleados", "EstadoCivil", "Estado civil y régimen económico de la persona (por ejemplo «casado en régimen de separación de bienes»)."),
        ],
    };

    /// <summary>
    /// Pagos a cuenta en el reparto de dividendos y acta vinculada a su reparto (contabilidad/procesos/aplicacion-resultado 2026-12-04 10:05): en
    /// Ejercicios, la cuenta de anticipos de dividendos (opcional, 551); en cada reparto, el anticipo que imputa (cuenta, socio e importe) y, por
    /// socio, lo pagado a cuenta que imputa. Vincula las actas de reparto ya guardadas (tipo ACTA, origen DIVIDENDOS) a su reparto cuando la fecha
    /// del documento es la de un único reparto de la sociedad.
    /// </summary>
    public static Migracion PagosACuenta { get; } = new(
        "20261204_1100_DIVIDENDOS_PAGOS_A_CUENTA", 261204011,
        "Pagos a cuenta y anticipos en el reparto de dividendos; actas vinculadas a su reparto.",
        "contabilidad/procesos/aplicacion-resultado",
        new AnadirColumna("SociedadesEjercicios", "CuentaAnticiposDividendos", "TEXT(10)"),
        new AnadirColumna("RepartosDividendos", "CuentaAnticipo", "TEXT(10)"),
        new AnadirColumna("RepartosDividendos", "IdSocioAnticipo", "LONG"),
        new AnadirColumna("RepartosDividendos", "ImporteAnticipo", "CURRENCY"),
        new AnadirColumna("RepartosDividendosSocios", "PagadoACuenta", "CURRENCY"),
        new PasoPersonalizado(
            "Vincular las actas de reparto de dividendos ya guardadas a su reparto",
            "INSERT INTO DocumentosVinculos: actas ACTA/DIVIDENDOS → REPARTO_DIVIDENDOS por la fecha del reparto",
            async (s, e) => !e.ExisteTabla("DocumentosVinculos") || !e.ExisteTabla("RepartosDividendos") || (await ActasSinVincularAsync(s)).Count == 0,
            async (s, _) =>
            {
                foreach (var (doc, reparto, fecha) in await ActasSinVincularAsync(s))
                    await s.EjecutarAsync("INSERT INTO DocumentosVinculos (IdDocumento, TipoEntidad, IdEntidad, ClaveEntidad, Etiqueta, FechaAlta, Operador) VALUES (?, ?, ?, ?, ?, ?, ?)",
                        doc, "REPARTO_DIVIDENDOS", reparto, null, $"{reparto} · {fecha:dd/MM/yyyy}", DateTime.Now, "Actualización de la BD");
            }))
    {
        Descripciones =
        [
            new("SociedadesEjercicios", "CuentaAnticiposDividendos", "Cuenta de anticipos de dividendos del ejercicio (551; opcional). Si tiene saldo deudor, el reparto de dividendos ofrece imputarlo a un socio (526 al Debe, esta cuenta al Haber)."),
            new("RepartosDividendos", "CuentaAnticipo", "Cuenta de anticipos de dividendos imputada en el reparto (vacía: sin anticipo)."),
            new("RepartosDividendos", "IdSocioAnticipo", "Socio a cuya 526 se imputa el anticipo (Socios.IdSocio)."),
            new("RepartosDividendos", "ImporteAnticipo", "Importe del anticipo imputado: cuenta como pagado a cuenta de ese socio."),
            new("RepartosDividendosSocios", "PagadoACuenta", "Pagos a cuenta (y anticipo) que el reparto imputa al socio, como mucho su neto. Neto − PagadoACuenta es lo que quedó pendiente de pago en su 526."),
        ],
    };

    /// <summary>
    /// Anticipo repartido por participación (contabilidad/procesos/aplicacion-resultado 2026-12-04 14:25): la parte del anticipo de la cuenta de
    /// anticipos que el reparto imputa a cada socio, en RepartosDividendosSocios.AnticipoImputado; RepartosDividendos.IdSocioAnticipo vacío con anticipo
    /// = «Todos, por participación». Rellena los repartos ya grabados con el anticipo de un socio: ese socio lleva todo el importe.
    /// </summary>
    public static Migracion AnticipoPorParticipacion { get; } = new(
        "20261204_1500_DIVIDENDOS_ANTICIPO_POR_PARTICIPACION", 261204150,
        "Reparto de dividendos: anticipo imputado a cada socio (también repartido por participación).",
        "contabilidad/procesos/aplicacion-resultado",
        new AnadirColumna("RepartosDividendosSocios", "AnticipoImputado", "CURRENCY"),
        new PasoPersonalizado(
            "Rellenar el anticipo imputado de los repartos ya grabados con el anticipo de un socio",
            "UPDATE RepartosDividendosSocios SET AnticipoImputado = RepartosDividendos.ImporteAnticipo WHERE IdSocio = IdSocioAnticipo",
            async (s, e) => e.ExisteColumna("RepartosDividendosSocios", "AnticipoImputado") && e.ExisteColumna("RepartosDividendos", "IdSocioAnticipo") &&
                Convert.ToInt32(await s.EscalarAsync(
                    "SELECT COUNT(*) FROM RepartosDividendosSocios AS rs INNER JOIN RepartosDividendos AS r ON rs.IdRepartoDividendos = r.IdRepartoDividendos " +
                    "WHERE r.IdSocioAnticipo = rs.IdSocio AND r.ImporteAnticipo IS NOT NULL AND rs.AnticipoImputado IS NULL"), CultureInfo.InvariantCulture) == 0,
            (s, _) => s.EjecutarAsync(
                "UPDATE RepartosDividendosSocios AS rs INNER JOIN RepartosDividendos AS r ON rs.IdRepartoDividendos = r.IdRepartoDividendos " +
                "SET rs.AnticipoImputado = r.ImporteAnticipo WHERE r.IdSocioAnticipo = rs.IdSocio AND r.ImporteAnticipo IS NOT NULL AND rs.AnticipoImputado IS NULL")))
    {
        Descripciones =
        [
            new("RepartosDividendosSocios", "AnticipoImputado", "Parte del anticipo de la cuenta de anticipos de dividendos (551) que el reparto imputa al socio: va al Debe de su 526 y está incluida en PagadoACuenta. Vacío: ninguna."),
            new("RepartosDividendos", "IdSocioAnticipo", "Socio a cuya 526 se imputa todo el anticipo (Socios.IdSocio). Vacío con anticipo: «Todos, por participación», repartido por el % de los socios del reparto (ver RepartosDividendosSocios.AnticipoImputado)."),
            new("RepartosDividendos", "ImporteAnticipo", "Importe total del anticipo imputado en el reparto (al Haber de la cuenta de anticipos); cada socio lleva su parte en RepartosDividendosSocios.AnticipoImputado."),
        ],
    };

    /// <summary>Actas de reparto (tipo ACTA, origen DIVIDENDOS) sin vínculo con un reparto cuya fecha es la de un único reparto de su sociedad.</summary>
    private static async Task<IReadOnlyList<(int Documento, int Reparto, DateTime Fecha)>> ActasSinVincularAsync(ProConta.Datos.Persistencia.ISesionDatos s)
    {
        var actas = await s.ConsultarAsync(
            "SELECT d.IdDocumento, d.IdSociedad, d.FechaDocumento FROM Documentos AS d WHERE d.Tipo = 'ACTA' AND d.Origen = 'DIVIDENDOS' AND d.FechaDocumento IS NOT NULL " +
            "AND d.IdDocumento NOT IN (SELECT v.IdDocumento FROM DocumentosVinculos AS v WHERE v.TipoEntidad = 'REPARTO_DIVIDENDOS')",
            f => (Id: f.Entero("IdDocumento"), Sociedad: (f.Texto("IdSociedad") ?? "").Trim(), Fecha: f.Fecha("FechaDocumento").Date));
        if (actas.Count == 0) return [];
        var repartos = await s.ConsultarAsync(
            "SELECT r.IdRepartoDividendos, r.Fecha, e.IdSociedad FROM RepartosDividendos AS r INNER JOIN SociedadesEjercicios AS e ON r.IdSociedadEjercicio = e.IdSociedadEjercicio",
            f => (Id: f.Entero("IdRepartoDividendos"), Fecha: f.Fecha("Fecha").Date, Sociedad: (f.Texto("IdSociedad") ?? "").Trim()));
        var r = new List<(int, int, DateTime)>();
        foreach (var a in actas)
            if (repartos.Where(x => x.Sociedad == a.Sociedad && x.Fecha == a.Fecha).ToList() is [var unico]) r.Add((a.Id, unico.Id, unico.Fecha));
        return r;
    }
}
