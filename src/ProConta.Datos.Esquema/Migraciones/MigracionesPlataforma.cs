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
}
