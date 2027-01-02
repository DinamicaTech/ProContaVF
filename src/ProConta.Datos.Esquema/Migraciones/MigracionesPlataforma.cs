namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Migraciones pedidas por los nodos de plataforma (docs/plataforma.md).</summary>
public static class MigracionesPlataforma
{
    /// <summary>
    /// Entorno de pruebas (plataforma/entorno-pruebas 2026-11-16): la marca que dice que esta BD es una copia de pruebas
    /// viaja dentro del propio fichero, no en su ruta. La pone solo el refresco de la copia de pruebas, junto con la fecha
    /// de la copia y la BD de producción de la que sale; una BD de producción nunca la tiene.
    /// </summary>
    public static Migracion EntornoPruebas { get; } = new(
        "20261116_1400_ENTORNO_PRUEBAS", 261116014,
        "Entorno de pruebas: marca de BD de pruebas con la fecha y el origen de la copia de producción.",
        "plataforma/entorno-pruebas",
        new AnadirColumnaObligatoria("Configuracion", "EntornoPruebas", "YESNO", "No"),
        new AnadirColumna("Configuracion", "CopiaProduccionFecha", "DATETIME"),
        new AnadirColumna("Configuracion", "CopiaProduccionOrigen", "TEXT(255)"))
    {
        Descripciones =
        [
            new("Configuracion", "EntornoPruebas", "Sí si esta BD es la copia de pruebas (la pone el refresco desde producción). En producción, siempre No."),
            new("Configuracion", "CopiaProduccionFecha", "Fecha y hora en que se copió de producción esta BD de pruebas. Nulo en producción."),
            new("Configuracion", "CopiaProduccionOrigen", "Ruta de la BD de producción de la que sale esta copia de pruebas. Nulo en producción."),
        ],
    };

    /// <summary>
    /// Conexión de AWS en Integraciones (plataforma/mantenimiento/conexion-aws 2026-11-24): la región y las claves de AWS de cada
    /// sociedad pasan de la configuración del reconocimiento de compras a una tabla propia, ConexionesAws, que comparten Textract
    /// y lo que use AWS después. Copia las claves guardadas (el secreto, tal cual, ya cifrado) y quita las columnas antiguas.
    /// </summary>
    public static Migracion ConexionAws { get; } = new(
        "20261124_1300_CONEXION_AWS", 261124130,
        "Conexión de AWS por sociedad en Integraciones: tabla ConexionesAws con las claves que estaban en la configuración del reconocimiento de compras.",
        "plataforma/mantenimiento/conexion-aws",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ModelosSociedad o ConexionesAvaibook).
        new CrearTabla("ConexionesAws",
            "CREATE TABLE ConexionesAws (IdSociedad TEXT(3) NOT NULL CONSTRAINT PK_ConexionesAws PRIMARY KEY, " +
            "Region TEXT(30), ClaveAcceso TEXT(128), SecretoProtegido LONGTEXT)"),
        new PasoDatos(
            "Copiar a ConexionesAws las claves de AWS guardadas en la configuración del reconocimiento de compras",
            "INSERT INTO ConexionesAws (IdSociedad, Region, ClaveAcceso, SecretoProtegido) SELECT IdSociedad, RegionAWS, ClaveAccesoAWS, SecretoAWSProtegido " +
            "FROM ConfiguracionReconocimientoFacturasCompra WHERE (RegionAWS Is Not Null OR ClaveAccesoAWS Is Not Null) AND IdSociedad NOT IN (SELECT IdSociedad FROM ConexionesAws)",
            async (s, esquema) => !esquema.ExisteColumna(ReconocimientoCompras, "ClaveAccesoAWS") || !esquema.ExisteColumna(ReconocimientoCompras, "RegionAWS")
                || !esquema.ExisteColumna(ReconocimientoCompras, "SecretoAWSProtegido")
                || (esquema.ExisteTabla("ConexionesAws") && Convert.ToInt32(await s.EscalarAsync(
                    $"SELECT COUNT(*) FROM {ReconocimientoCompras} WHERE (RegionAWS Is Not Null OR ClaveAccesoAWS Is Not Null) " +
                    "AND IdSociedad NOT IN (SELECT IdSociedad FROM ConexionesAws)"), System.Globalization.CultureInfo.InvariantCulture) == 0),
            (s, _) => s.EjecutarAsync(
                "INSERT INTO ConexionesAws (IdSociedad, Region, ClaveAcceso, SecretoProtegido) SELECT IdSociedad, RegionAWS, ClaveAccesoAWS, SecretoAWSProtegido " +
                $"FROM {ReconocimientoCompras} WHERE (RegionAWS Is Not Null OR ClaveAccesoAWS Is Not Null) AND IdSociedad NOT IN (SELECT IdSociedad FROM ConexionesAws)")),
        new QuitarColumna(ReconocimientoCompras, "RegionAWS"),
        new QuitarColumna(ReconocimientoCompras, "ClaveAccesoAWS"),
        new QuitarColumna(ReconocimientoCompras, "SecretoAWSProtegido"))
    {
        Descripciones =
        [
            new("ConexionesAws", null, "Conexión de una sociedad con Amazon Web Services (Parámetros › Integraciones › «AWS · Conexión»): la usan el OCR de Textract y lo que use AWS después."),
            new("ConexionesAws", "IdSociedad", "Sociedad."),
            new("ConexionesAws", "Region", "Región de AWS (eu-west-1…). Obligatoria si hay clave de acceso."),
            new("ConexionesAws", "ClaveAcceso", "Clave de acceso (Access key ID) del usuario de AWS del programa. Vacía: cada equipo usa su perfil de AWS."),
            new("ConexionesAws", "SecretoProtegido", "Clave secreta (Secret access key), cifrada; no se vuelve a mostrar."),
        ],
    };

    /// <summary>
    /// Atajos de teclado (plataforma/atajos-de-teclado 2026-11-29 10:30): las teclas que el operador ha cambiado en Parámetros y tablas ›
    /// General › «Atajos de teclado». El catálogo por defecto vive en el código; aquí solo están las operativas cuya tecla difiere de la de
    /// por defecto, y una Tecla vacía es una operativa a la que se le quitó la tecla. Comunes a todos los operadores, sin sociedad.
    /// </summary>
    public static Migracion AtajosTeclado { get; } = new(
        "20261129_1200_ATAJOS_TECLADO", 261129120,
        "Atajos de teclado: tabla AtajosTeclado con las teclas personalizadas de las operativas, comunes a todos los operadores.",
        "plataforma/atajos-de-teclado",
        new CrearTabla("AtajosTeclado",
            "CREATE TABLE AtajosTeclado (IdOperativa TEXT(100) NOT NULL CONSTRAINT PK_AtajosTeclado PRIMARY KEY, Tecla TEXT(40))"))
    {
        Descripciones =
        [
            new("AtajosTeclado", null, "Teclas de las operativas que el operador ha cambiado en Parámetros y tablas › General › «Atajos de teclado». Solo las que difieren de la tecla por defecto del catálogo del programa; comunes a todos los operadores."),
            new("AtajosTeclado", "IdOperativa", "Id de la operativa en el catálogo de atajos del programa (por ejemplo LineasN43.BuscarPorImporte)."),
            new("AtajosTeclado", "Tecla", "Tecla asignada en texto español (por ejemplo Ctrl+Mayús+F4). Vacía: la operativa no tiene tecla y se ejecuta solo desde su menú o botón."),
        ],
    };

    /// <summary>
    /// Accesos rápidos personalizables (usabilidad/accesos-rapidos-personalizables 2026-12-04 14:45): las opciones del menú lateral que cada
    /// operador ha marcado para tenerlas en la cabecera, en su orden. Por operador y sin sociedad, para que le sigan en cualquier equipo.
    /// </summary>
    public static Migracion AccesosRapidos { get; } = new(
        "20261204_1500_ACCESOS_RAPIDOS", 261204150,
        "Accesos rápidos: tabla AccesosRapidos con las opciones del menú que cada operador tiene en la cabecera, en su orden.",
        "usabilidad/accesos-rapidos-personalizables",
        new CrearTabla("AccesosRapidos",
            "CREATE TABLE AccesosRapidos (IdOperador LONG NOT NULL CONSTRAINT FK_AccesosRapidos_Operador REFERENCES OperadoresSeguridad (IdOperador), " +
            "IdOpcion TEXT(100) NOT NULL, Orden INTEGER NOT NULL, CONSTRAINT PK_AccesosRapidos PRIMARY KEY (IdOperador, IdOpcion))"))
    {
        Descripciones =
        [
            new("AccesosRapidos", null, "Accesos rápidos de cada operador: las opciones del menú lateral que ha marcado con clic derecho para tenerlas como botones en la cabecera de la ventana principal."),
            new("AccesosRapidos", "IdOperador", "Operador al que pertenece el acceso."),
            new("AccesosRapidos", "IdOpcion", "Opción del menú lateral, por su título (por ejemplo «Líneas N43»). Si la opción ya no existe, el acceso no se muestra."),
            new("AccesosRapidos", "Orden", "Posición del acceso en la cabecera, de izquierda a derecha, empezando por 1 (Alt+1 abre el primero)."),
        ],
    };

    /// <summary>
    /// Mayor interactivo para la gestoría (informes/mayor-interactivo 2026-12-19): la conexión de cada sociedad con GitHub Pages (Parámetros y
    /// tablas › Integraciones › «GitHub Pages · Conexión»), con el token y la clave de la página cifrados, y la última publicación.
    /// </summary>
    public static Migracion ConexionesGitHubPages { get; } = new(
        "20261219_2000_CONEXIONES_GITHUB_PAGES", 261219200,
        "Mayor interactivo: tabla ConexionesGitHubPages con el repositorio, el token y la clave de la página que se publica para la gestoría.",
        "informes/mayor-interactivo",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ConexionesAws o ConexionesPayPal).
        new CrearTabla("ConexionesGitHubPages",
            "CREATE TABLE ConexionesGitHubPages (IdSociedad TEXT(3) NOT NULL CONSTRAINT PK_ConexionesGitHubPages PRIMARY KEY, " +
            "Repositorio TEXT(100), TokenProtegido LONGTEXT, ClaveProtegida LONGTEXT, UrlPagina TEXT(255), " +
            "UltimaPublicacion DATETIME, OperadorUltimaPublicacion TEXT(100), ResumenUltimaPublicacion TEXT(255))"))
    {
        Descripciones =
        [
            new("ConexionesGitHubPages", null, "Conexión de una sociedad con GitHub Pages (Parámetros › Integraciones › «GitHub Pages · Conexión», informes/mayor-interactivo): dónde se publica el mayor interactivo cifrado para la gestoría."),
            new("ConexionesGitHubPages", "IdSociedad", "Sociedad."),
            new("ConexionesGitHubPages", "Repositorio", "Repositorio público de GitHub donde se publica la página, como propietario/nombre (por ejemplo DinamicaTech/mayor)."),
            new("ConexionesGitHubPages", "TokenProtegido", "Token de GitHub limitado a ese repositorio (Contents y Pages), cifrado; no se vuelve a mostrar."),
            new("ConexionesGitHubPages", "ClaveProtegida", "Clave de la página, cifrada: la genera el programa, descifra los datos en el navegador y va al final del enlace tras «#». «Cambiar la clave» pone otra."),
            new("ConexionesGitHubPages", "UrlPagina", "Dirección de la página que dio GitHub Pages en la última publicación, sin la clave."),
            new("ConexionesGitHubPages", "UltimaPublicacion", "Fecha y hora de la contabilidad publicada por última vez, en hora de Madrid."),
            new("ConexionesGitHubPages", "OperadorUltimaPublicacion", "Operador que publicó por última vez."),
            new("ConexionesGitHubPages", "ResumenUltimaPublicacion", "Ejercicios y número de asientos de la última publicación."),
        ],
    };

    private const string ReconocimientoCompras = "ConfiguracionReconocimientoFacturasCompra";

    /// <summary>
    /// Raíces de las rutas de documentos (plataforma/configuracion/raices-documentos 2026-12-21): la carpeta del NAS pasa a la configuración
    /// general (la de documentos ya está en Sociedades.RutaDocumentos) y las rutas completas de documentos que cuelgan de una de las dos se
    /// guardan con la marca de su raíz (%DOCUMENTOS%\… o %NAS%\…), para que otro puesto que vea esas carpetas en otro sitio encuentre los
    /// ficheros. La carpeta del NAS se deduce de las carpetas de compras guardadas con ruta completa (lo que va delante de «\&lt;año&gt;\Proveedores»).
    /// Las rutas que no cuelgan de ninguna raíz se quedan como estaban y se avisan al terminar, con la lista en un fichero junto a la BD.
    /// </summary>
    public static Migracion RaicesDocumentos { get; } = new(
        "20261221_1145_RAICES_DOCUMENTOS", 261221114,
        "Rutas de documentos relativas a dos raíces: carpeta del NAS en la configuración general y conversión de las rutas completas a %DOCUMENTOS% y %NAS%.",
        "plataforma/configuracion/raices-documentos",
        new AnadirColumna("Configuracion", "RutaNas", "TEXT(255)"),
        new PasoDatos(
            "Deducir la carpeta del NAS de las carpetas de compras de los ejercicios",
            "UPDATE Configuracion SET RutaNas = <lo que va delante de \\<año>\\Proveedores en CarpetaFacturasCompra> WHERE RutaNas Is Null",
            async (s, _) => await s.EscalarAsync("SELECT TOP 1 RutaNas FROM Configuracion") is string { Length: > 0 }
                || await ConversionRutasDocumentos.DeducirNasAsync(s, null) is null,
            async (s, c) =>
            {
                var (raices, _) = await ConversionRutasDocumentos.RaicesBdAsync(s, c.RutaBd);
                if (await ConversionRutasDocumentos.DeducirNasAsync(s, raices.DocumentosBd) is { } nas)
                    await s.EjecutarAsync("UPDATE Configuracion SET RutaNas = ? WHERE RutaNas Is Null OR RutaNas = ''", nas);
            }),
        new PasoDatos(
            "Convertir a %DOCUMENTOS% y %NAS% las rutas completas de documentos que cuelgan de esas carpetas",
            "UPDATE <tabla> SET <ruta> = %DOCUMENTOS%\\… o %NAS%\\… en " + string.Join(", ", ConversionRutasDocumentos.Columnas.Select(x => x.Tabla + "." + x.Columna)),
            async (s, _) => !await ConversionRutasDocumentos.HayConvertiblesAsync(s, (await ConversionRutasDocumentos.RaicesBdAsync(s, null)).Raices),
            async (s, c) =>
            {
                var (raices, aviso) = await ConversionRutasDocumentos.RaicesBdAsync(s, c.RutaBd);
                var informe = await ConversionRutasDocumentos.ConvertirAsync(s, raices, aviso);
                foreach (var a in ConversionRutasDocumentos.Avisos(informe, c.RutaBd, DateTime.Now)) c.Avisos.Add(a);
            }))
    {
        Descripciones =
        [
            new("Configuracion", "RutaNas",
                "Carpeta del NAS tal como la ve el equipo principal (p. ej. D:\\SynologyBox\\SynologyDrive). Las rutas guardadas que empiezan por %NAS% cuelgan de ella; " +
                "cada equipo puede situarla en otro sitio en «Carpetas en este equipo»."),
        ],
    };

    /// <summary>
    /// Automatizaciones (plataforma/automatizaciones 2026-12-23): la agenda de las acciones desatendidas por sociedad (nivel, horario,
    /// correo y última ejecución), su historial (una fila solo cuando una acción ha hecho, preparado o fallado algo) y el estado
    /// común del agente (pausa, último latido, equipo que lo ejecuta y el turno que impide dos ejecuciones a la vez).
    /// </summary>
    /// <remarks>Sin relación con Sociedades: Access no admite más índices en esa tabla (como Tareas).</remarks>
    public static Migracion Automatizaciones { get; } = new(
        "20261223_1130_AUTOMATIZACIONES", 261223113,
        "Automatizaciones: agenda de las acciones desatendidas por sociedad, su historial y el estado del agente (pausa, latido y turno).",
        "plataforma/automatizaciones",
        new CrearTabla("AutomatizacionesAgenda",
            "CREATE TABLE AutomatizacionesAgenda (IdAutomatizacion COUNTER CONSTRAINT PK_AutomatizacionesAgenda PRIMARY KEY, IdSociedad TEXT(10) NOT NULL, " +
            "CodigoAccion TEXT(40) NOT NULL, Nivel TEXT(20) NOT NULL, Horario TEXT(12) NOT NULL, Hora TEXT(5), DiaSemana SHORT, DiaMes SHORT, " +
            "CorreoHecho YESNO NOT NULL, Parametros TEXT(255), UltimaEjecucion DATETIME, UltimoResultado TEXT(20), UltimoTexto TEXT(255), UltimoPeriodo DATETIME, " +
            "FechaModificacion DATETIME, OperadorModificacion TEXT(30), Version LONG NOT NULL)"),
        new CrearIndice("AutomatizacionesAgenda", "UX_AutomatizacionesAgenda_Accion",
            "CREATE UNIQUE INDEX UX_AutomatizacionesAgenda_Accion ON AutomatizacionesAgenda (IdSociedad, CodigoAccion)"),
        new CrearTabla("AutomatizacionesHistorial",
            "CREATE TABLE AutomatizacionesHistorial (IdEjecucion COUNTER CONSTRAINT PK_AutomatizacionesHistorial PRIMARY KEY, IdSociedad TEXT(10) NOT NULL, " +
            "CodigoAccion TEXT(40) NOT NULL, Inicio DATETIME NOT NULL, Fin DATETIME NOT NULL, Operador TEXT(30) NOT NULL, Resultado TEXT(20) NOT NULL, " +
            "Texto TEXT(255) NOT NULL, Detalle MEMO, QueHaPasado TEXT(255), PorQue MEMO, QueHacer MEMO, RutaRegistroErrores TEXT(255), Intentos LONG NOT NULL, " +
            "UltimoIntento DATETIME, Preparado MEMO, EstadoPreparado TEXT(20), FechaResuelto DATETIME, OperadorResuelto TEXT(30), IdEjecucionOrigen LONG, " +
            "Correo TEXT(255))"),
        new CrearIndice("AutomatizacionesHistorial", "IX_AutomatizacionesHistorial_Accion",
            "CREATE INDEX IX_AutomatizacionesHistorial_Accion ON AutomatizacionesHistorial (IdSociedad, CodigoAccion, Inicio)"),
        new CrearTabla("AutomatizacionesEstado",
            "CREATE TABLE AutomatizacionesEstado (IdEstado LONG CONSTRAINT PK_AutomatizacionesEstado PRIMARY KEY, Pausada YESNO NOT NULL, PausadaDesde DATETIME, " +
            "PausadaPor TEXT(30), UltimoLatido DATETIME, EquipoLatido TEXT(60), EquipoAgente TEXT(60), TurnoPropietario TEXT(100), TurnoCaduca DATETIME)"))
    {
        Descripciones =
        [
            new("AutomatizacionesAgenda", null, "Agenda de las automatizaciones de cada sociedad (Configuración › Automatizaciones): una fila por acción configurada. Sin fila, la acción tiene sus valores por defecto."),
            new("AutomatizacionesAgenda", "IdAutomatizacion", "Identificador de la fila de la agenda."),
            new("AutomatizacionesAgenda", "IdSociedad", "Sociedad de la automatización (sin relación: Sociedades está en el máximo de Access)."),
            new("AutomatizacionesAgenda", "CodigoAccion", "Acción automatizada (PRUEBA, AVAIBOOK…): la define el programa, no se escribe a mano."),
            new("AutomatizacionesAgenda", "Nivel", "Automatica (lo hace sola), PrepararYAvisar (deja el trabajo listo y espera la revisión; solo en las acciones que emiten o envían) o Apagada."),
            new("AutomatizacionesAgenda", "Horario", "Cada cuánto comprueba el agente si hay algo pendiente: CadaLatido, CadaHora, CadaDia, CadaSemana o CadaMes."),
            new("AutomatizacionesAgenda", "Hora", "Hora a partir de la que se hace (HH:mm) en los horarios de día, semana y mes."),
            new("AutomatizacionesAgenda", "DiaSemana", "Día de la semana del horario semanal (1 lunes … 7 domingo)."),
            new("AutomatizacionesAgenda", "DiaMes", "Día del mes del horario mensual (1 a 28, para que exista en todos los meses)."),
            new("AutomatizacionesAgenda", "CorreoHecho", "Sí: manda un correo de resumen cuando la acción ha hecho o preparado algo. El de fallo se manda siempre."),
            new("AutomatizacionesAgenda", "Parametros", "Ajustes propios de la acción (por ejemplo, el comportamiento de la acción de prueba)."),
            new("AutomatizacionesAgenda", "UltimaEjecucion", "Fecha y hora de la última vez que la acción hizo, preparó o falló algo."),
            new("AutomatizacionesAgenda", "UltimoResultado", "Resultado de esa última ejecución: Hecho, Preparado, Fallo o Descartado."),
            new("AutomatizacionesAgenda", "UltimoTexto", "Qué hizo, preparó o por qué falló, en una frase."),
            new("AutomatizacionesAgenda", "UltimoPeriodo", "Última vez que el agente comprobó la acción en su horario y la dejó al día: hasta el siguiente periodo no la vuelve a mirar."),
            new("AutomatizacionesAgenda", "FechaModificacion", "Fecha y hora del último cambio de la configuración."),
            new("AutomatizacionesAgenda", "OperadorModificacion", "Operador del último cambio de la configuración."),
            new("AutomatizacionesAgenda", "Version", "Número de cambios: evita que dos operadores se pisen."),
            new("AutomatizacionesHistorial", null, "Historial de las automatizaciones: una fila cuando una acción ha hecho, preparado o fallado algo. Los latidos sin nada pendiente no dejan fila."),
            new("AutomatizacionesHistorial", "IdEjecucion", "Identificador de la ejecución."),
            new("AutomatizacionesHistorial", "IdSociedad", "Sociedad de la ejecución."),
            new("AutomatizacionesHistorial", "CodigoAccion", "Acción ejecutada."),
            new("AutomatizacionesHistorial", "Inicio", "Fecha y hora en que empezó."),
            new("AutomatizacionesHistorial", "Fin", "Fecha y hora en que terminó: con el inicio da la duración."),
            new("AutomatizacionesHistorial", "Operador", "Quién la lanzó: «Agente» o el operador que pulsó «Ejecutar ahora»."),
            new("AutomatizacionesHistorial", "Resultado", "Hecho, Preparado (espera la revisión del operador) o Fallo."),
            new("AutomatizacionesHistorial", "Texto", "Qué hizo, qué dejó preparado o qué falló, en una frase."),
            new("AutomatizacionesHistorial", "Detalle", "Detalle de lo hecho o preparado, una línea por elemento."),
            new("AutomatizacionesHistorial", "QueHaPasado", "En un fallo, qué ha pasado."),
            new("AutomatizacionesHistorial", "PorQue", "En un fallo, por qué."),
            new("AutomatizacionesHistorial", "QueHacer", "En un fallo, qué hacer para resolverlo."),
            new("AutomatizacionesHistorial", "RutaRegistroErrores", "En un fallo inesperado, fichero del registro de errores donde quedó su detalle técnico."),
            new("AutomatizacionesHistorial", "Intentos", "Veces que se ha intentado: un fallo que se repite en los reintentos suma aquí en vez de abrir otra fila."),
            new("AutomatizacionesHistorial", "UltimoIntento", "Fecha y hora del último reintento de un fallo repetido."),
            new("AutomatizacionesHistorial", "Preparado", "Lo que dejó preparado la acción, para ejecutarlo tal cual al revisarlo (lo interpreta la propia acción)."),
            new("AutomatizacionesHistorial", "EstadoPreparado", "De lo preparado: Pendiente (espera la revisión), Ejecutado o Descartado."),
            new("AutomatizacionesHistorial", "FechaResuelto", "Fecha y hora en que se ejecutó o se descartó lo preparado."),
            new("AutomatizacionesHistorial", "OperadorResuelto", "Operador que ejecutó o descartó lo preparado."),
            new("AutomatizacionesHistorial", "IdEjecucionOrigen", "Ejecución preparada de la que sale esta (al ejecutar lo preparado)."),
            new("AutomatizacionesHistorial", "Correo", "Qué pasó con el correo de resumen: a quién se envió, o por qué no se pudo enviar."),
            new("AutomatizacionesEstado", null, "Estado común de las automatizaciones de esta BD (una sola fila): pausa, último latido del agente y turno contra dos ejecuciones a la vez."),
            new("AutomatizacionesEstado", "IdEstado", "Siempre 1: la tabla tiene una sola fila."),
            new("AutomatizacionesEstado", "Pausada", "Sí: «Pausar todo» está puesto y el agente no ejecuta ninguna acción, sin cambiar su configuración."),
            new("AutomatizacionesEstado", "PausadaDesde", "Desde cuándo están en pausa."),
            new("AutomatizacionesEstado", "PausadaPor", "Operador que las puso en pausa."),
            new("AutomatizacionesEstado", "UltimoLatido", "Última vez que Windows despertó al agente (aunque no tuviera nada que hacer)."),
            new("AutomatizacionesEstado", "EquipoLatido", "Equipo de ese último latido."),
            new("AutomatizacionesEstado", "EquipoAgente", "Equipo en el que se creó la tarea de Windows: el único que ejecuta las automatizaciones."),
            new("AutomatizacionesEstado", "TurnoPropietario", "Quién está ejecutando automatizaciones ahora (el agente o una pantalla): nadie más empieza mientras tanto."),
            new("AutomatizacionesEstado", "TurnoCaduca", "Hasta cuándo vale ese turno: si el que lo tenía se cerró de golpe, caduca y otro puede seguir."),
        ],
    };

    /// <summary>
    /// Responder para ejecutar (plataforma/automatizaciones 2026-12-23 20:11, desde facturacion/reservas/impuesto-turistico/enlace-para-el-huesped):
    /// destinatarios propios de los avisos de cada acción, la clave que lleva el asunto del aviso de lo preparado para ejecutarlo o descartarlo
    /// contestando al correo, y el permiso del remitente autorizado para hacerlo. Solo añade.
    /// </summary>
    public static Migracion RespuestaAutomatizaciones { get; } = new(
        "20261223_2015_AUTOMATIZACIONES_RESPUESTA", 261223201,
        "Automatizaciones: correo de avisos por acción, clave para ejecutar lo preparado contestando al aviso y permiso del remitente autorizado para hacerlo.",
        "plataforma/automatizaciones",
        new AnadirColumna("AutomatizacionesAgenda", "CorreoAvisos", "TEXT(255)"),
        new AnadirColumna("AutomatizacionesHistorial", "ClaveRespuesta", "TEXT(20)"),
        new AnadirColumna("RemitentesAutorizadosCorreo", "PuedeEjecutarAutomatizaciones", "YESNO NOT NULL DEFAULT No"))
    {
        Descripciones =
        [
            new("AutomatizacionesAgenda", "CorreoAvisos", "Direcciones a las que van los correos de aviso de esta acción, separadas por «;»; vacío, a los operadores administradores."),
            new("AutomatizacionesHistorial", "ClaveRespuesta", "En lo preparado, clave secreta que lleva el asunto del aviso: contestar «SÍ» o «NO» a ese correo lo ejecuta o lo descarta."),
            new("RemitentesAutorizadosCorreo", "PuedeEjecutarAutomatizaciones", "Puede ejecutar o descartar lo preparado por una automatización contestando a su correo de aviso."),
        ],
    };

    /// <summary>
    /// WhatsApp (integraciones/whatsapp, entrega 1): conexión de cada sociedad con la API de WhatsApp Business de Meta (identificadores del número y de la
    /// cuenta, token, App secret y token de verificación del webhook, cifrados) y el intermediario instalado en su cuenta de AWS. Solo añade.
    /// </summary>
    public static Migracion ConexionesWhatsApp { get; } = new(
        "20261226_2115_CONEXIONES_WHATSAPP", 261226211,
        "WhatsApp: conexión por sociedad con la API de WhatsApp Business (número, cuenta, token, App secret y token de verificación del webhook) y datos del intermediario en AWS.",
        "integraciones/whatsapp",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ConexionesAws o ConexionesNuki).
        new CrearTabla("ConexionesWhatsApp",
            "CREATE TABLE ConexionesWhatsApp (IdSociedad TEXT(3) NOT NULL CONSTRAINT PK_ConexionesWhatsApp PRIMARY KEY, Activa YESNO NOT NULL, " +
            "IdNumeroTelefono TEXT(30), IdCuentaWhatsApp TEXT(30), NumeroVisible TEXT(30), NombreVisible TEXT(100), " +
            "TokenProtegido LONGTEXT, SecretoAppProtegido LONGTEXT, TokenVerificacionProtegido LONGTEXT, MovilPrueba TEXT(20), " +
            "RegionAws TEXT(30), NombrePilaAws TEXT(128), BucketAws TEXT(63), UrlWebhook TEXT(255), FechaInstalacion DATETIME, " +
            "FechaModificacion DATETIME, OperadorModificacion TEXT(100))"))
    {
        Descripciones =
        [
            new("ConexionesWhatsApp", null, "Conexión de cada sociedad con la API de WhatsApp Business de Meta y su intermediario en AWS (Parámetros › Integraciones › «WhatsApp»)."),
            new("ConexionesWhatsApp", "IdSociedad", "Sociedad de la conexión (sin relación: Sociedades está en el máximo de Access)."),
            new("ConexionesWhatsApp", "Activa", "Desactivada, el programa no envía ni recoge nada por WhatsApp."),
            new("ConexionesWhatsApp", "IdNumeroTelefono", "Identificador del número de teléfono en Meta (phone_number_id), de WhatsApp › Configuración de la API; no es el número en sí."),
            new("ConexionesWhatsApp", "IdCuentaWhatsApp", "Identificador de la cuenta de WhatsApp Business en Meta (WABA id), de WhatsApp › Configuración de la API."),
            new("ConexionesWhatsApp", "NumeroVisible", "Número de teléfono tal como lo enseña Meta; lo rellena «Probar la conexión»."),
            new("ConexionesWhatsApp", "NombreVisible", "Nombre verificado del número en WhatsApp; lo rellena «Probar la conexión»."),
            new("ConexionesWhatsApp", "TokenProtegido", "Token permanente del usuario del sistema de Meta, cifrado; no se vuelve a mostrar."),
            new("ConexionesWhatsApp", "SecretoAppProtegido", "Clave secreta de la app de Meta (App secret), cifrada: el intermediario la usa para comprobar la firma de cada aviso de Meta."),
            new("ConexionesWhatsApp", "TokenVerificacionProtegido", "Token de verificación del webhook, generado por el programa y cifrado: se pega en Meta al dar la URL del webhook."),
            new("ConexionesWhatsApp", "MovilPrueba", "Móvil, con prefijo internacional (+34…), al que «Enviar mensaje de prueba» manda la plantilla hello_world."),
            new("ConexionesWhatsApp", "RegionAws", "Región de AWS donde está instalado el intermediario (la de Integraciones › «AWS» al instalarlo)."),
            new("ConexionesWhatsApp", "NombrePilaAws", "Nombre de la pila de CloudFormation del intermediario (proconta-whatsapp-<sociedad>)."),
            new("ConexionesWhatsApp", "BucketAws", "Bucket privado de S3 donde el intermediario deja los mensajes y ficheros recibidos."),
            new("ConexionesWhatsApp", "UrlWebhook", "Dirección pública (Function URL) del intermediario, que se pega en Meta como URL del webhook."),
            new("ConexionesWhatsApp", "FechaInstalacion", "Cuándo se instaló o actualizó por última vez el intermediario en AWS."),
            new("ConexionesWhatsApp", "FechaModificacion", "Cuándo se guardó por última vez."),
            new("ConexionesWhatsApp", "OperadorModificacion", "Quién la guardó por última vez."),
        ],
    };

    /// <summary>
    /// WhatsApp, entrega 2 (integraciones/whatsapp 2026-12-27 09:20): plantillas leídas de Meta, mensajes enviados con su estado de entrega y
    /// la casilla WhatsApp de los teléfonos del tercero. Solo añade; la casilla nace sin marcar.
    /// </summary>
    public static Migracion MensajesWhatsApp { get; } = new(
        "20261227_0930_MENSAJES_WHATSAPP", 261227093,
        "WhatsApp: plantillas leídas de Meta, mensajes con su estado de entrega y casilla WhatsApp en los teléfonos de los terceros.",
        "integraciones/whatsapp",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ConexionesWhatsApp).
        new CrearTabla("PlantillasWhatsApp",
            "CREATE TABLE PlantillasWhatsApp (IdPlantillaWhatsApp COUNTER CONSTRAINT PK_PlantillasWhatsApp PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "Nombre TEXT(255) NOT NULL, Idioma TEXT(15) NOT NULL, Categoria TEXT(30), Estado TEXT(30), IdMeta TEXT(30), HuecosConNombre YESNO NOT NULL, " +
            "Componentes LONGTEXT, FechaLectura DATETIME NOT NULL)"),
        new CrearIndice("PlantillasWhatsApp", "UX_PlantillasWhatsApp_Nombre",
            "CREATE UNIQUE INDEX UX_PlantillasWhatsApp_Nombre ON PlantillasWhatsApp (IdSociedad, Nombre, Idioma)"),
        new CrearTabla("MensajesWhatsApp",
            "CREATE TABLE MensajesWhatsApp (IdMensajeWhatsApp COUNTER CONSTRAINT PK_MensajesWhatsApp PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "IdTercero LONG CONSTRAINT FK_MensajesWhatsApp_Tercero REFERENCES Terceros (IdTercero), Movil TEXT(20) NOT NULL, Sentido TEXT(10) NOT NULL, " +
            "Tipo TEXT(20) NOT NULL, Plantilla TEXT(255), IdiomaPlantilla TEXT(15), Parametros LONGTEXT, Texto LONGTEXT, IdMeta TEXT(255), " +
            "Estado TEXT(20) NOT NULL, Error LONGTEXT, FechaMensaje DATETIME NOT NULL, FechaEstado DATETIME, Operador TEXT(100))"),
        new CrearIndice("MensajesWhatsApp", "IX_MensajesWhatsApp_Tercero", "CREATE INDEX IX_MensajesWhatsApp_Tercero ON MensajesWhatsApp (IdSociedad, IdTercero, FechaMensaje)"),
        new CrearIndice("MensajesWhatsApp", "IX_MensajesWhatsApp_Movil", "CREATE INDEX IX_MensajesWhatsApp_Movil ON MensajesWhatsApp (IdSociedad, Movil, FechaMensaje)"),
        new CrearIndice("MensajesWhatsApp", "IX_MensajesWhatsApp_IdMeta", "CREATE INDEX IX_MensajesWhatsApp_IdMeta ON MensajesWhatsApp (IdMeta)"),
        new AnadirColumna("DatosContacto", "WhatsApp", "YESNO"))
    {
        Descripciones =
        [
            new("PlantillasWhatsApp", null, "Plantillas de mensaje de WhatsApp de cada sociedad, dadas de alta a mano en Meta y leídas por el programa («Leer plantillas de Meta»)."),
            new("PlantillasWhatsApp", "IdPlantillaWhatsApp", "Identificador de la plantilla en el programa."),
            new("PlantillasWhatsApp", "IdSociedad", "Sociedad cuya cuenta de WhatsApp tiene la plantilla (sin relación: Sociedades está en el máximo de Access)."),
            new("PlantillasWhatsApp", "Nombre", "Nombre de la plantilla en Meta (minúsculas y guiones bajos)."),
            new("PlantillasWhatsApp", "Idioma", "Idioma de la plantilla en Meta (es, es_ES, en, en_US…): una misma plantilla puede estar en varios."),
            new("PlantillasWhatsApp", "Categoria", "Categoría en Meta: UTILITY (avisos de servicio), MARKETING o AUTHENTICATION."),
            new("PlantillasWhatsApp", "Estado", "Estado de aprobación en Meta al leerla: APPROVED, PENDING, REJECTED, PAUSED…; solo se envían las aprobadas."),
            new("PlantillasWhatsApp", "IdMeta", "Identificador de la plantilla en Meta."),
            new("PlantillasWhatsApp", "HuecosConNombre", "Los huecos tienen nombre ({{nombre}}) en vez de número ({{1}})."),
            new("PlantillasWhatsApp", "Componentes", "Cabecera, cuerpo, pie y botones tal como los da Meta (JSON): de aquí salen el texto y los huecos que hay que rellenar."),
            new("PlantillasWhatsApp", "FechaLectura", "Cuándo se leyó de Meta por última vez."),
            new("MensajesWhatsApp", null, "Mensajes de WhatsApp de cada sociedad con su estado de entrega: el historial que se ve en la pestaña WhatsApp del tercero."),
            new("MensajesWhatsApp", "IdMensajeWhatsApp", "Identificador del mensaje en el programa."),
            new("MensajesWhatsApp", "IdSociedad", "Sociedad que envía o recibe el mensaje (sin relación: Sociedades está en el máximo de Access)."),
            new("MensajesWhatsApp", "IdTercero", "Tercero del mensaje; vacío si el número no es de ningún tercero o si la ficha se eliminó."),
            new("MensajesWhatsApp", "Movil", "Móvil del cliente en el formato de Meta: cifras con el prefijo del país y sin «+» (34630…)."),
            new("MensajesWhatsApp", "Sentido", "Enviado (de la sociedad al cliente) o Recibido (del cliente)."),
            new("MensajesWhatsApp", "Tipo", "Plantilla (mensaje con una plantilla aprobada) o Texto (texto libre dentro de las 24 horas)."),
            new("MensajesWhatsApp", "Plantilla", "Nombre de la plantilla enviada; vacío si es texto libre."),
            new("MensajesWhatsApp", "IdiomaPlantilla", "Idioma de la plantilla enviada."),
            new("MensajesWhatsApp", "Parametros", "Valores con que se rellenaron los huecos de la plantilla (JSON)."),
            new("MensajesWhatsApp", "Texto", "El mensaje tal como lo ve el cliente, con los huecos rellenos."),
            new("MensajesWhatsApp", "IdMeta", "Identificador del mensaje en WhatsApp (wamid): con él llegan sus avisos de entregado y leído."),
            new("MensajesWhatsApp", "Estado", "Enviado, Entregado, Leido o Fallido (los enviados); Recibido (los del cliente)."),
            new("MensajesWhatsApp", "Error", "Por qué ha fallado, según Meta."),
            new("MensajesWhatsApp", "FechaMensaje", "Cuándo se envió o se recibió."),
            new("MensajesWhatsApp", "FechaEstado", "Cuándo cambió por última vez el estado (entregado, leído o fallido)."),
            new("MensajesWhatsApp", "Operador", "Quién lo envió."),
            new("DatosContacto", "WhatsApp", "Móvil con WhatsApp cuyo titular ha aceptado recibir mensajes de la sociedad por WhatsApp; la casilla la marca el operador."),
        ],
    };

    /// <summary>
    /// WhatsApp, entrega 3 (integraciones/whatsapp 2026-12-27): mensajes recibidos recogidos del intermediario de AWS, con la reserva a la que se
    /// asignan, si ya se han visto, el nombre de perfil del cliente y la clave del fichero en el bucket; y la fecha de la última recogida de cada
    /// conexión. Solo añade; los mensajes ya enviados quedan como vistos.
    /// </summary>
    public static Migracion RecepcionWhatsApp { get; } = new(
        "20261227_1130_RECEPCION_WHATSAPP", 261227113,
        "WhatsApp: mensajes recibidos, asignación a reservas, no leídos y última recogida del intermediario.",
        "integraciones/whatsapp",
        new AnadirColumna("MensajesWhatsApp", "IdVentaPorFacturar", "LONG CONSTRAINT FK_MensajesWhatsApp_Reserva REFERENCES VentasPorFacturar (IdVentaPorFacturar)"),
        new AnadirColumnaObligatoria("MensajesWhatsApp", "Visto", "YESNO", "True"),
        // Access añade un sí/no nuevo a No en las filas que ya hay: los mensajes de antes (los enviados de la entrega 2) se marcan como vistos.
        new PasoDatos("Marcar como vistos los mensajes de WhatsApp anteriores a la recepción",
            "UPDATE MensajesWhatsApp SET Visto = True WHERE Visto = False AND ClaveAlmacen IS NULL",
            async (s, _) => !s.LeerEsquema().ExisteColumna("MensajesWhatsApp", "ClaveAlmacen")
                ? Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM MensajesWhatsApp WHERE Visto = False") ?? 0) == 0
                : Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM MensajesWhatsApp WHERE Visto = False AND ClaveAlmacen IS NULL") ?? 0) == 0,
            async (s, _) => await s.EjecutarAsync(s.LeerEsquema().ExisteColumna("MensajesWhatsApp", "ClaveAlmacen")
                ? "UPDATE MensajesWhatsApp SET Visto = True WHERE Visto = False AND ClaveAlmacen IS NULL"
                : "UPDATE MensajesWhatsApp SET Visto = True WHERE Visto = False")),
        new AnadirColumna("MensajesWhatsApp", "FechaVisto", "DATETIME"),
        new AnadirColumna("MensajesWhatsApp", "NombrePerfil", "TEXT(255)"),
        new AnadirColumna("MensajesWhatsApp", "ClaveAlmacen", "TEXT(255)"),
        new AnadirColumna("MensajesWhatsApp", "Fichero", "TEXT(255)"),
        new CrearIndice("MensajesWhatsApp", "IX_MensajesWhatsApp_Clave", "CREATE INDEX IX_MensajesWhatsApp_Clave ON MensajesWhatsApp (ClaveAlmacen)"),
        new CrearIndice("MensajesWhatsApp", "IX_MensajesWhatsApp_Visto", "CREATE INDEX IX_MensajesWhatsApp_Visto ON MensajesWhatsApp (IdSociedad, Visto)"),
        new AnadirColumna("ConexionesWhatsApp", "UltimaRecogida", "DATETIME"))
    {
        Descripciones =
        [
            new("MensajesWhatsApp", "IdVentaPorFacturar", "Reserva a la que se asigna el mensaje (por el móvil del titular o a mano desde «Sin asignar»); vacía si es de un tercero o no se ha asignado."),
            new("MensajesWhatsApp", "Visto", "El operador ya ha visto el mensaje recibido; los enviados nacen vistos. Los no vistos salen en el aviso de Inicio y en negrita en la pantalla de WhatsApp."),
            new("MensajesWhatsApp", "FechaVisto", "Cuándo se abrió la conversación con el mensaje recibido."),
            new("MensajesWhatsApp", "NombrePerfil", "Nombre que el cliente tiene puesto en su perfil de WhatsApp, tal como lo manda Meta."),
            new("MensajesWhatsApp", "ClaveAlmacen", "Fichero JSON del mensaje recibido en el bucket del intermediario: con ella no se recoge dos veces."),
            new("MensajesWhatsApp", "Fichero", "Fichero adjunto del mensaje recibido (documento, imagen, audio o vídeo) en el bucket del intermediario."),
            new("ConexionesWhatsApp", "UltimaRecogida", "Cuándo se recogieron por última vez los mensajes recibidos del intermediario."),
        ],
    };

    /// <summary>
    /// WhatsApp, entrega 4 (integraciones/whatsapp 2026-12-27): documentos enviados por WhatsApp (factura, contrato, certificados) con el origen
    /// del envío y el PDF en el gestor documental, para abrirlo desde la conversación. Solo añade.
    /// </summary>
    public static Migracion DocumentosWhatsApp { get; } = new(
        "20261227_1400_DOCUMENTOS_WHATSAPP", 261227140,
        "WhatsApp: origen y documento de los PDF enviados (facturas, contratos y certificados).",
        "integraciones/whatsapp",
        new AnadirColumna("MensajesWhatsApp", "TipoOrigen", "TEXT(30)"),
        new AnadirColumna("MensajesWhatsApp", "IdOrigen", "LONG"),
        new AnadirColumna("MensajesWhatsApp", "IdDocumento", "LONG CONSTRAINT FK_MensajesWhatsApp_Documento REFERENCES Documentos (IdDocumento)"))
    {
        Descripciones =
        [
            new("MensajesWhatsApp", "TipoOrigen", "De dónde se mandó el documento: Factura, Contrato, CertificadoEmpadronamiento o Certificado (como en el correo enviado)."),
            new("MensajesWhatsApp", "IdOrigen", "Identificador del registro de origen (la factura, el contrato o el certificado)."),
            new("MensajesWhatsApp", "IdDocumento", "PDF enviado en la cabecera de la plantilla, guardado en el gestor documental; vacío en los mensajes sin documento."),
        ],
    };

    /// <summary>
    /// WhatsApp, entrega 4b (integraciones/whatsapp 2026-12-27): canal por el que el tercero recibe los avisos (subida IPC/IRAV, recibo devuelto,
    /// mandato SEPA). Vacío, por correo. Solo añade.
    /// </summary>
    public static Migracion AvisosPorTercero { get; } = new(
        "20261227_1730_AVISOS_POR_TERCERO", 261227173,
        "Terceros: canal de los avisos (correo o WhatsApp).",
        "integraciones/whatsapp",
        new AnadirColumna("Terceros", "AvisosPor", "TEXT(10)"))
    {
        Descripciones =
        [
            new("Terceros", "AvisosPor", "Canal por el que el tercero recibe los avisos (subida IPC/IRAV, recibo devuelto, mandato SEPA): WhatsApp o vacío, que es por correo. Con WhatsApp y sin móvil con la casilla WhatsApp, el aviso va por correo."),
        ],
    };

    /// <summary>
    /// WhatsApp, entrega 5 (integraciones/whatsapp 2026-12-27 19:05): el móvil de WhatsApp de cada reserva (relleno desde el teléfono de Avaibook
    /// y editable a mano) y la copia de la conversación de Avaibook de las reservas, con lo ya visto. Solo añade.
    /// </summary>
    public static Migracion MensajesReservas { get; } = new(
        "20261227_1915_MENSAJES_RESERVAS", 261227191,
        "Reservas: móvil de WhatsApp y copia de los mensajes de Avaibook.",
        "integraciones/whatsapp",
        new AnadirColumna("VentasPorFacturar", "MovilWhatsApp", "TEXT(20)"),
        new AnadirColumnaObligatoria("VentasPorFacturar", "MovilWhatsAppManual", "YESNO", "False"),
        new CrearTabla("MensajesAvaibook",
            "CREATE TABLE MensajesAvaibook (IdMensajeAvaibook COUNTER CONSTRAINT PK_MensajesAvaibook PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "IdVentaPorFacturar LONG NOT NULL CONSTRAINT FK_MensajesAvaibook_Reserva REFERENCES VentasPorFacturar (IdVentaPorFacturar), " +
            "Fecha DATETIME NOT NULL, Remitente TEXT(20) NOT NULL, Texto LONGTEXT, Huella TEXT(32) NOT NULL, Visto YESNO NOT NULL, FechaVisto DATETIME, " +
            "FechaLectura DATETIME NOT NULL)"),
        new CrearIndice("MensajesAvaibook", "UX_MensajesAvaibook_Huella",
            "CREATE UNIQUE INDEX UX_MensajesAvaibook_Huella ON MensajesAvaibook (IdVentaPorFacturar, Huella)"),
        new CrearIndice("MensajesAvaibook", "IX_MensajesAvaibook_Visto", "CREATE INDEX IX_MensajesAvaibook_Visto ON MensajesAvaibook (IdSociedad, Visto)"))
    {
        Descripciones =
        [
            new("VentasPorFacturar", "MovilWhatsApp", "Móvil de WhatsApp del huésped (con su prefijo, +34…): se rellena desde el teléfono de Avaibook si está vacío y se puede cambiar a mano. Con él, el enlace de la tasa y el código de acceso salen también por WhatsApp."),
            new("VentasPorFacturar", "MovilWhatsAppManual", "El móvil de WhatsApp lo ha puesto o quitado el operador: la importación de Avaibook ya no lo toca."),
            new("MensajesAvaibook", null, "Copia de la conversación de Avaibook de cada reserva (también la de Airbnb y Booking), leída por el programa para «Mensajes de la reserva…» y el bloque de Inicio."),
            new("MensajesAvaibook", "IdMensajeAvaibook", "Identificador del mensaje en el programa."),
            new("MensajesAvaibook", "IdSociedad", "Sociedad de la reserva."),
            new("MensajesAvaibook", "IdVentaPorFacturar", "Reserva de cuya conversación de Avaibook es el mensaje."),
            new("MensajesAvaibook", "Fecha", "Fecha y hora del mensaje en Avaibook."),
            new("MensajesAvaibook", "Remitente", "Quién lo escribe, como lo da Avaibook: GUEST (el huésped), OWNER (nosotros) o DEFAULT (mensaje automático)."),
            new("MensajesAvaibook", "Texto", "Texto del mensaje (dato personal)."),
            new("MensajesAvaibook", "Huella", "Resumen de la fecha, el remitente y el texto: Avaibook no da un número de mensaje y con ella no se guarda dos veces."),
            new("MensajesAvaibook", "Visto", "El operador ya lo ha visto (al abrir «Mensajes de la reserva…»); los nuestros, los automáticos y los del huésped ya contestados nacen vistos."),
            new("MensajesAvaibook", "FechaVisto", "Cuándo se vio el mensaje del huésped."),
            new("MensajesAvaibook", "FechaLectura", "Cuándo se leyó de Avaibook."),
        ],
    };

    /// <summary>
    /// WhatsApp, entrega 6 (integraciones/whatsapp 2026-12-28): aviso por WhatsApp de la primera entrada de cada huésped por Nuki. En el tercero, si
    /// quiere esos avisos (nace a No); en la reserva, cuándo se avisó. El intermediario de AWS mira el registro de Nuki y manda el aviso; el programa
    /// solo publica las reservas y recoge lo enviado. Solo añade.
    /// </summary>
    public static Migracion AvisosLlegada { get; } = new(
        "20261228_1000_AVISOS_LLEGADA", 261228100,
        "WhatsApp: aviso de la primera entrada de cada huésped por Nuki a los terceros elegidos en «Nuki · Avisos por WhatsApp».",
        "integraciones/whatsapp",
        new CrearTabla("NukiTercerosWhatsApp",
            "CREATE TABLE NukiTercerosWhatsApp (IdNukiTerceroWhatsApp COUNTER CONSTRAINT PK_NukiTercerosWhatsApp PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "IdTercero LONG NOT NULL CONSTRAINT FK_NukiTercerosWhatsApp_Tercero REFERENCES Terceros (IdTercero), Funcion TEXT(20) NOT NULL, Activo YESNO NOT NULL)"),
        new CrearIndice("NukiTercerosWhatsApp", "UX_NukiTercerosWhatsApp_Funcion",
            "CREATE UNIQUE INDEX UX_NukiTercerosWhatsApp_Funcion ON NukiTercerosWhatsApp (IdSociedad, IdTercero, Funcion)"),
        new AnadirColumna("VentasPorFacturar", "AvisoLlegada", "DATETIME"))
    {
        Descripciones =
        [
            new("NukiTercerosWhatsApp", null, "Terceros que intervienen por WhatsApp en lo de Nuki de la sociedad, cada uno con su función (AVISO_LLEGADA: reciben el aviso de la primera entrada de cada huésped; AVISO_CERRADURA: el de batería baja o cerradura sin conexión). Se eligen en Integraciones › «Nuki · Avisos por WhatsApp»."),
            new("NukiTercerosWhatsApp", "IdNukiTerceroWhatsApp", "Identificador de la fila."),
            new("NukiTercerosWhatsApp", "IdSociedad", "Sociedad de las cerraduras."),
            new("NukiTercerosWhatsApp", "IdTercero", "Tercero (persona) al que se le escribe a su primer móvil activo con la casilla WhatsApp."),
            new("NukiTercerosWhatsApp", "Funcion", "Para qué: AVISO_LLEGADA, recibe el aviso de la primera entrada de cada huésped; AVISO_CERRADURA, el de batería baja o cerradura sin conexión (los manda el intermediario de AWS, también con el programa cerrado)."),
            new("NukiTercerosWhatsApp", "Activo", "Desactivado, se conserva pero no se le escribe."),
            new("VentasPorFacturar", "AvisoLlegada", "Cuándo se avisó por WhatsApp de la primera entrada del huésped por Nuki; vacía si aún no ha entrado o no se ha avisado. Con ella no se avisa dos veces."),
        ],
    };

    /// <summary>
    /// Publicación automática del mayor interactivo (informes/mayor-interactivo/publicacion-automatica 2026-12-30): la huella de los datos de la
    /// última publicación, para que la automatización «Publicar el Mayor (web)» solo vuelva a publicar si la contabilidad ha cambiado.
    /// </summary>
    public static Migracion HuellaMayorWeb { get; } = new(
        "20261230_1420_HUELLA_MAYOR_WEB", 261230142,
        "Mayor interactivo: columna ConexionesGitHubPages.HuellaPublicada con la huella de los datos de la última publicación.",
        "informes/mayor-interactivo/publicacion-automatica",
        new AnadirColumna("ConexionesGitHubPages", "HuellaPublicada", "TEXT(64)"))
    {
        Descripciones =
        [
            new("ConexionesGitHubPages", "HuellaPublicada", "Huella (SHA-256) de los datos de la última publicación, sin la hora de generación: la automatización «Publicar el Mayor (web)» solo publica si la de ahora es distinta. Vacía tras «Cambiar la clave», para que se vuelva a publicar."),
        ],
    };

    /// <summary>
    /// WhatsApp, entrega 7a (integraciones/whatsapp 2026-12-31 10:22): textos de las plantillas cambiados en Integraciones › «WhatsApp · Plantillas»
    /// y plantillas propias para enviar a mano. Sin fila, vale el texto que trae el programa. Solo añade.
    /// </summary>
    public static Migracion FirmaMensajesWhatsApp { get; } = new(
        "20270101_1310_FIRMA_MENSAJES_WHATSAPP", 270101131,
        "WhatsApp: columna ConexionesWhatsApp.FirmaMensajes con la firma de los mensajes a huéspedes y clientes.",
        "integraciones/whatsapp",
        new AnadirColumna("ConexionesWhatsApp", "FirmaMensajes", "TEXT(100)"))
    {
        Descripciones =
        [
            new("ConexionesWhatsApp", "FirmaMensajes", "Cómo se firman los WhatsApp a huéspedes y clientes (el hueco «Firma» de las plantillas), por ejemplo «Marta». Vacía, firma con el nombre de la sociedad."),
        ],
    };

    /// <summary>
    /// Historial de cada plantilla de WhatsApp por idioma (integraciones/whatsapp, propietario 2027-01-02 09:12-09:13: «un log del estado de esa
    /// plantilla (envíos realizados, respuesta a cada envío, etc.)» y «que también muestre el resultado de Leer plantillas»), y el motivo del rechazo
    /// que da Meta en la lista de plantillas leídas.
    /// </summary>
    public static Migracion HistorialPlantillasWhatsApp { get; } = new(
        "20270102_0920_HISTORIAL_PLANTILLAS_WHATSAPP", 270102092,
        "WhatsApp: tabla HistorialPlantillasWhatsApp con los envíos a Meta y las lecturas de cada plantilla e idioma, y columna PlantillasWhatsApp.Motivo con el motivo del rechazo.",
        "integraciones/whatsapp",
        new CrearTabla("HistorialPlantillasWhatsApp",
            "CREATE TABLE HistorialPlantillasWhatsApp (IdHistorialPlantillaWhatsApp COUNTER CONSTRAINT PK_HistorialPlantillasWhatsApp PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "Nombre TEXT(255) NOT NULL, Idioma TEXT(15) NOT NULL, Fecha DATETIME NOT NULL, Operador TEXT(100), Accion TEXT(30) NOT NULL, Correcto YESNO NOT NULL, " +
            "Estado TEXT(30), Categoria TEXT(30), Motivo TEXT(255), Detalle LONGTEXT)"),
        new CrearIndice("HistorialPlantillasWhatsApp", "IX_HistorialPlantillasWhatsApp_Nombre",
            "CREATE INDEX IX_HistorialPlantillasWhatsApp_Nombre ON HistorialPlantillasWhatsApp (IdSociedad, Nombre, Idioma, Fecha)"),
        new AnadirColumna("PlantillasWhatsApp", "Motivo", "TEXT(255)"))
    {
        Descripciones =
        [
            new("HistorialPlantillasWhatsApp", null, "Lo que ha pasado con cada plantilla de WhatsApp en cada idioma: envíos a Meta (crear, reenviar, borrar) con su respuesta, y lecturas del estado. Se ve en la pestaña «Plantillas», bajo los huecos."),
            new("HistorialPlantillasWhatsApp", "IdHistorialPlantillaWhatsApp", "Identificador de la anotación."),
            new("HistorialPlantillasWhatsApp", "IdSociedad", "Sociedad de la plantilla (cada sociedad tiene su número de WhatsApp)."),
            new("HistorialPlantillasWhatsApp", "Nombre", "Nombre de la plantilla en Meta."),
            new("HistorialPlantillasWhatsApp", "Idioma", "Idioma (es, en, de, fr, it); vacío si la acción vale para todos sus idiomas, como borrarla."),
            new("HistorialPlantillasWhatsApp", "Fecha", "Cuándo se hizo."),
            new("HistorialPlantillasWhatsApp", "Operador", "Quién lo hizo; vacío si fue automático, como la lectura al abrir la pestaña."),
            new("HistorialPlantillasWhatsApp", "Accion", "Qué se hizo: Crear, Reenviar, Cambiar, Borrar, Leer (a mano) o Leer al abrir."),
            new("HistorialPlantillasWhatsApp", "Correcto", "Meta aceptó la petición (aunque después la rechace en su revisión)."),
            new("HistorialPlantillasWhatsApp", "Estado", "Estado en Meta después: APPROVED, PENDING, REJECTED… o vacío si no está."),
            new("HistorialPlantillasWhatsApp", "Categoria", "Categoría en Meta después: UTILITY, MARKETING…"),
            new("HistorialPlantillasWhatsApp", "Motivo", "Por qué Meta la rechazó o no aceptó la petición, en sus palabras."),
            new("HistorialPlantillasWhatsApp", "Detalle", "Detalle técnico del error de Meta (código y subcódigo) para consultarlo."),
            new("PlantillasWhatsApp", "Motivo", "Motivo del rechazo que da Meta (rejected_reason), por ejemplo INCORRECT_CATEGORY; vacío si no está rechazada."),
        ],
    };

    public static Migracion TextosPlantillasWhatsApp { get; } = new(
        "20261231_1120_TEXTOS_PLANTILLAS_WHATSAPP", 261231112,
        "WhatsApp: textos cambiados de las plantillas y plantillas propias para envío manual.",
        "integraciones/whatsapp",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como PlantillasWhatsApp).
        new CrearTabla("PlantillasWhatsAppPropias",
            "CREATE TABLE PlantillasWhatsAppPropias (IdPlantillaWhatsAppPropia COUNTER CONSTRAINT PK_PlantillasWhatsAppPropias PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "Nombre TEXT(255) NOT NULL, Uso TEXT(255), CabeceraDocumento YESNO NOT NULL, Idiomas TEXT(50) NOT NULL, Huecos LONGTEXT, FechaAlta DATETIME NOT NULL, Operador TEXT(100))"),
        new CrearIndice("PlantillasWhatsAppPropias", "UX_PlantillasWhatsAppPropias_Nombre",
            "CREATE UNIQUE INDEX UX_PlantillasWhatsAppPropias_Nombre ON PlantillasWhatsAppPropias (IdSociedad, Nombre)"),
        new CrearTabla("TextosPlantillasWhatsApp",
            "CREATE TABLE TextosPlantillasWhatsApp (IdTextoPlantillaWhatsApp COUNTER CONSTRAINT PK_TextosPlantillasWhatsApp PRIMARY KEY, IdSociedad TEXT(3) NOT NULL, " +
            "Nombre TEXT(255) NOT NULL, Idioma TEXT(15) NOT NULL, Cuerpo LONGTEXT NOT NULL, Ejemplos LONGTEXT, FechaCambio DATETIME NOT NULL, Operador TEXT(100))"),
        new CrearIndice("TextosPlantillasWhatsApp", "UX_TextosPlantillasWhatsApp_Nombre",
            "CREATE UNIQUE INDEX UX_TextosPlantillasWhatsApp_Nombre ON TextosPlantillasWhatsApp (IdSociedad, Nombre, Idioma)"))
    {
        Descripciones =
        [
            new("PlantillasWhatsAppPropias", null, "Plantillas de WhatsApp creadas por el operador en Integraciones › «WhatsApp · Plantillas» para enviar a mano (las de los procesos vienen con el programa). Sus textos van en TextosPlantillasWhatsApp."),
            new("PlantillasWhatsAppPropias", "IdPlantillaWhatsAppPropia", "Identificador de la plantilla propia."),
            new("PlantillasWhatsAppPropias", "IdSociedad", "Sociedad de la plantilla (cada sociedad tiene su número de WhatsApp)."),
            new("PlantillasWhatsAppPropias", "Nombre", "Nombre de la plantilla en Meta: minúsculas, números y guion bajo."),
            new("PlantillasWhatsAppPropias", "Uso", "Para qué sirve, en palabras del operador."),
            new("PlantillasWhatsAppPropias", "CabeceraDocumento", "Lleva un documento PDF en la cabecera, que se adjunta al enviarla."),
            new("PlantillasWhatsAppPropias", "Idiomas", "Idiomas en que se quiere la plantilla, separados por comas (es, en, de, fr, it)."),
            new("PlantillasWhatsAppPropias", "Huecos", "Qué va en cada hueco {{1}}, {{2}}…, uno por línea."),
            new("PlantillasWhatsAppPropias", "FechaAlta", "Cuándo se creó."),
            new("PlantillasWhatsAppPropias", "Operador", "Quién la creó."),
            new("TextosPlantillasWhatsApp", null, "Texto de una plantilla de WhatsApp en un idioma, cuando el operador lo ha cambiado o es una plantilla propia. Sin fila, vale el texto que trae el programa."),
            new("TextosPlantillasWhatsApp", "IdTextoPlantillaWhatsApp", "Identificador del texto."),
            new("TextosPlantillasWhatsApp", "IdSociedad", "Sociedad de la plantilla."),
            new("TextosPlantillasWhatsApp", "Nombre", "Nombre de la plantilla (de las del programa o de las propias)."),
            new("TextosPlantillasWhatsApp", "Idioma", "Idioma del texto: es, en, de, fr o it."),
            new("TextosPlantillasWhatsApp", "Cuerpo", "Cuerpo del mensaje con sus huecos {{1}}, {{2}}…"),
            new("TextosPlantillasWhatsApp", "Ejemplos", "Ejemplo de cada hueco para la revisión de Meta, uno por línea."),
            new("TextosPlantillasWhatsApp", "FechaCambio", "Cuándo se cambió por última vez."),
            new("TextosPlantillasWhatsApp", "Operador", "Quién lo cambió."),
        ],
    };
}
