using ProConta.Inicio.Salud;

namespace ProConta.Inicio.CierreMensual;

/// <summary>Los 14 puntos de la lista del cierre mensual (contabilidad/procesos/cierre-mensual 2026-12-26), en el orden en que se enseñan.</summary>
public enum PuntoCierre { Extractos, Movimientos, Cuadre, Remesas, Compras, Recurrentes, Programadas, Reservas, Comisiones, Nominas, Amortizacion, Salud, Modelos, Iva }

/// <summary>Estado de un punto en un mes. Siempre se enseña con icono y texto, nunca solo con color.</summary>
public enum EstadoPunto
{
    /// <summary>Hecho (✓ verde).</summary>
    Hecho,
    /// <summary>Falta algo, con su detalle (✕ rojo).</summary>
    Falta,
    /// <summary>Faltaba, pero se dio por bueno a mano con una nota (✓ⁿ azul).</summary>
    DadoPorBueno,
    /// <summary>El mes aún no ha terminado (… ámbar).</summary>
    EnCurso,
    /// <summary>No toca en este mes (· gris): sin datos, mes futuro, o un punto de fin de trimestre fuera de su mes.</summary>
    NoToca,
}

/// <summary>Estado de un mes en la cabecera de la rejilla.</summary>
public enum EstadoMes { SinEmpezar, EnCurso, Faltan, ListoParaRevisar, Revisado, CambiadoTrasRevisar }

/// <summary>Grupo de la lista en el que va un punto.</summary>
public enum GrupoCierre { Bancos, Compras, Ventas, Contabilidad, FinDeTrimestre }

/// <summary>Definición de un punto: su clave guardada en la BD, título, grupo, pantalla que lo resuelve y texto cuando está hecho.</summary>
public sealed record DefinicionPunto(PuntoCierre Punto, string Clave, string Titulo, GrupoCierre Grupo, DestinoSalud Destino, string TextoHecho, string QueMira)
{
    /// <summary>Solo toca en marzo, junio, septiembre y diciembre.</summary>
    public bool SoloFinDeTrimestre => Grupo == GrupoCierre.FinDeTrimestre;
}

/// <summary>Los 14 puntos con su pantalla, tal como los fijó la maqueta v1 (propietario 2026-12-26 10:46).</summary>
public static class CatalogoPuntosCierre
{
    private static readonly DestinoSalud Lineas = new(PantallaSalud.LineasN43, "Bancos › Líneas N43");

    public static IReadOnlyList<DefinicionPunto> Todos { get; } =
    [
        new(PuntoCierre.Extractos, "ext", "Extractos importados y sin huecos", GrupoCierre.Bancos, new(PantallaSalud.Bancos, "Bancos › Importar movimientos"),
            "Todos los días del mes están en extractos importados, sin huecos",
            "Que cada banco en uso (no virtual) tenga extractos N43 importados que cubran todos los días del mes y sin saltos de saldo entre uno y el siguiente."),
        new(PuntoCierre.Movimientos, "mov", "Movimientos bancarios con asiento", GrupoCierre.Bancos, Lineas,
            "Todos los movimientos del mes tienen asiento",
            "Que todos los movimientos de los extractos con fecha del mes tengan su asiento (lo mismo que la fila «Bancos conciliados» de Inicio)."),
        new(PuntoCierre.Cuadre, "cua", "Bancos cuadrados con su extracto", GrupoCierre.Bancos, Lineas,
            "El saldo contable de cada banco es el del extracto",
            "Que el saldo contable de cada banco, en el último día del mes con extracto, sea igual al saldo final de ese extracto."),
        new(PuntoCierre.Remesas, "rem", "Remesa cobrada y explotada", GrupoCierre.Bancos, Lineas,
            "Las remesas del mes están cargadas y desglosadas",
            "Que los cargos de remesa del mes estén explotados en sus recibos y que las remesas SEPA con cargo en el mes estén casadas con el banco."),
        new(PuntoCierre.Compras, "com", "Facturas de compra contabilizadas", GrupoCierre.Compras, new(PantallaSalud.FacturasCompra, "Compras › Facturas de compra"),
            "Todas las facturas de compra del mes están contabilizadas",
            "Que las facturas de compra con fecha del mes estén contabilizadas (sin contar las marcadas como duplicadas)."),
        new(PuntoCierre.Recurrentes, "rec", "Facturas recurrentes de proveedores recibidas", GrupoCierre.Compras,
            new(PantallaSalud.FacturasRecurrentes, "Compras › Facturas recurrentes pendientes"),
            "Han llegado las facturas habituales de los proveedores",
            "Que no falte ninguna factura recurrente de proveedor esperada en el mes (las descartadas no cuentan)."),
        new(PuntoCierre.Programadas, "pro", "Facturas programadas emitidas y enviadas", GrupoCierre.Ventas, new(PantallaSalud.Programadas, "Ventas › Facturas programadas"),
            "Las facturas programadas del mes están emitidas y enviadas",
            "Que no quede ningún vencimiento del mes de las facturas programadas activas sin emitir y que los correos de las facturas del mes no estén pendientes ni fallidos."),
        new(PuntoCierre.Reservas, "res", "Reservas con salida en el mes facturadas", GrupoCierre.Ventas, new(PantallaSalud.VentasPorFacturar, "Ventas › Ventas por facturar"),
            "Todas las reservas con salida en el mes están facturadas",
            "Que no quede ninguna venta por facturar con fecha del mes (sin factura o con la factura en borrador), con el mismo criterio que Inicio."),
        new(PuntoCierre.Comisiones, "cmi", "Comisiones de las plataformas compensadas", GrupoCierre.Ventas, new(PantallaSalud.CompensarComisiones, "Ventas › Compensar comisiones"),
            "Las comisiones de las plataformas del mes están compensadas",
            "Que las facturas de comisión de las plataformas con fecha del mes estén compensadas."),
        new(PuntoCierre.Nominas, "nom", "Nóminas y Seguridad Social contabilizadas", GrupoCierre.Contabilidad, new(PantallaSalud.Nominas, "Nóminas"),
            "Las nóminas del mes están contabilizadas",
            "La fila «Nóminas» de Inicio: que la importación de nóminas del mes esté contabilizada. No toca si la sociedad no tiene nóminas."),
        new(PuntoCierre.Amortizacion, "amo", "Amortización contabilizada", GrupoCierre.Contabilidad,
            new(PantallaSalud.Amortizacion, "Contabilidad › Procesos contables › Fin de ejercicio › Amortización de activos"),
            "La amortización del periodo está contabilizada",
            "La fila «Amortizaciones» de Inicio: solo toca en los meses en que acaba un periodo de amortización según su periodicidad (cada mes, cada trimestre o en diciembre)."),
        new(PuntoCierre.Salud, "sal", "Sin avisos graves de Salud con fecha en el mes", GrupoCierre.Contabilidad, new(PantallaSalud.Ninguna, "Inicio › Salud"),
            "Ningún aviso grave de la Salud tiene fecha en el mes",
            "Que no haya asientos descuadrados con fecha del mes ni un banco descuadrado con su extracto de un día del mes (los avisos graves de la Salud de Inicio con fecha)."),
        new(PuntoCierre.Modelos, "mod", "Modelos del trimestre presentados", GrupoCierre.FinDeTrimestre, DestinoSalud.Modelos("303", "1T"),
            "Los modelos trimestrales están presentados",
            "Que los modelos trimestrales de la sociedad («Modelos de la sociedad…») del trimestre consten presentados, desde el programa o traídos con «Consultar a la AEAT»."),
        new(PuntoCierre.Iva, "iva", "IVA del trimestre liquidado", GrupoCierre.FinDeTrimestre, new(PantallaSalud.LiquidacionIva, "Contabilidad › Liquidación de IVA"),
            "El IVA del trimestre está liquidado",
            "La fila «IVA liquidado» de Inicio: que el trimestre tenga su asiento de liquidación del IVA."),
    ];

    public static DefinicionPunto De(PuntoCierre p) => Todos[(int)p];

    public static DefinicionPunto? PorClave(string clave) => Todos.FirstOrDefault(d => d.Clave == clave);

    public static string Texto(GrupoCierre g) => g switch
    {
        GrupoCierre.Bancos => "Bancos",
        GrupoCierre.Compras => "Compras",
        GrupoCierre.Ventas => "Ventas",
        GrupoCierre.Contabilidad => "Contabilidad",
        _ => "Fin de trimestre",
    };
}

/// <summary>Punto dado por bueno a mano en un mes, con su nota, quién y cuándo.</summary>
public sealed record NotaPunto(int Mes, string Punto, string Nota, string? Operador, DateTime FechaHora);

/// <summary>Mes marcado como revisado: quién y cuándo.</summary>
public sealed record RevisionMes(int Mes, DateTime FechaRevision, string? Operador);

/// <summary>Qué le ha pasado a un asiento con fecha de un mes revisado después de la revisión.</summary>
public enum CambioAsiento { Grabado, Modificado, Borrado }

/// <summary>Asiento con fecha del mes creado, modificado o borrado después de marcar el mes como revisado.</summary>
public sealed record AsientoCambiado(int IdAsiento, DateTime FechaContable, string? Descripcion, CambioAsiento Cambio, DateTime FechaHora, string? Operador)
{
    /// <summary>Texto para el operador: «Asiento 9120 del 22/09/2026, grabado el 02/12/2026 a las 10:15 por Ana (Alquiler).».</summary>
    public string Texto =>
        $"Asiento {IdAsiento} del {FechaContable:dd/MM/yyyy}, {Cambio switch { CambioAsiento.Grabado => "grabado", CambioAsiento.Modificado => "modificado", _ => "borrado" }} " +
        $"el {FechaHora:dd/MM/yyyy} a las {FechaHora:HH:mm}" + (string.IsNullOrWhiteSpace(Operador) ? "" : $" por {Operador!.Trim()}") +
        (string.IsNullOrWhiteSpace(Descripcion) ? "" : $" ({Descripcion!.Trim()})");
}

/// <summary>Un punto en un mes: su estado, el detalle (qué falta o qué está hecho) y, si se dio por bueno, la nota.</summary>
/// <param name="Destino">Pantalla del punto en este mes cuando cambia con el mes (el trimestre de la liquidación, el modelo que falta); null: la de su definición.</param>
public sealed record PuntoMes(DefinicionPunto Definicion, EstadoPunto Estado, string Detalle, NotaPunto? Nota = null, DestinoSalud? Destino = null)
{
    /// <summary>La pantalla que abre el punto.</summary>
    public DestinoSalud Pantalla => Destino ?? Definicion.Destino;

    /// <summary>Lo que falta de verdad (sin contar lo dado por bueno): en falta o con el mes en curso.</summary>
    public bool Pendiente => Estado is EstadoPunto.Falta or EstadoPunto.EnCurso;
}

/// <summary>Un mes de la lista: sus 14 puntos, si ha terminado, la revisión y los asientos cambiados después.</summary>
public sealed record MesCierre(int Ejercicio, int Mes, IReadOnlyList<PuntoMes> Puntos, bool Terminado, bool Empezado, RevisionMes? Revision, IReadOnlyList<AsientoCambiado> Cambios)
{
    public string Nombre => RevisionPlazosIva.Mes(Mes);

    public int Faltan => Puntos.Count(p => p.Estado == EstadoPunto.Falta);

    public EstadoMes Estado =>
        !Empezado ? EstadoMes.SinEmpezar
        : Revision is not null ? (Cambios.Count > 0 ? EstadoMes.CambiadoTrasRevisar : EstadoMes.Revisado)
        : !Terminado ? EstadoMes.EnCurso
        : Faltan > 0 ? EstadoMes.Faltan
        : EstadoMes.ListoParaRevisar;

    /// <summary>Texto de la pastilla de la cabecera.</summary>
    public string TextoEstado => Estado switch
    {
        EstadoMes.SinEmpezar => "Sin empezar",
        EstadoMes.EnCurso => "En curso",
        EstadoMes.Faltan => $"Faltan {Faltan}",
        EstadoMes.ListoParaRevisar => "Listo para revisar",
        EstadoMes.Revisado => "Revisado",
        _ => "Cambiado tras revisar",
    };

    /// <summary>Por qué no se puede marcar como revisado; null si se puede (mes terminado y sin nada pendiente).</summary>
    public string? NoSePuedeMarcar =>
        !Terminado ? $"{Capital(Nombre)} todavía no ha terminado: se puede marcar como revisado a partir del día 1 del mes siguiente."
        : Puntos.Count(p => p.Pendiente) is var n and > 0
            ? $"Quedan {n} {(n == 1 ? "punto" : "puntos")} por resolver en {Nombre}: resuélvelos en su pantalla o dalos por buenos con una nota (botón derecho sobre el punto)."
            : null;

    public static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}

/// <summary>La lista de un ejercicio: los 12 meses y cuándo se calculó.</summary>
public sealed record ListaCierreMensual(string IdSociedad, int Ejercicio, DateTime Hoy, IReadOnlyList<MesCierre> Meses)
{
    /// <summary>«n de m meses terminados están revisados».</summary>
    public string Resumen
    {
        get
        {
            var terminados = Meses.Count(m => m.Terminado);
            var revisados = Meses.Count(m => m.Terminado && m.Revision is not null);
            return terminados == 0 ? "Aún no ha terminado ningún mes del ejercicio"
                : $"{revisados} de {terminados} {(terminados == 1 ? "mes terminado está revisado" : "meses terminados están revisados")}";
        }
    }
}
