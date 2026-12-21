namespace ProConta.Contabilidad.Plantillas;

/// <summary>Un nombre, una función o un operador de la ayuda de fórmulas: lo que se inserta en el cursor y su explicación.</summary>
/// <param name="Insertar">Texto que se inserta en la fórmula.</param>
/// <param name="Ayuda">Para qué sirve (tooltip).</param>
public sealed record ElementoAyuda(string Insertar, string Ayuda)
{
    /// <summary>Texto del botón (sin los espacios de alrededor).</summary>
    public string Texto => Insertar.Trim();

    /// <summary>Posición del cursor después de insertarlo: dentro del primer paréntesis si la función lleva valores; si no, al final.</summary>
    public int Cursor
    {
        get
        {
            var abre = Insertar.IndexOf('(');
            return abre >= 0 && Insertar.IndexOf(')') > abre + 1 ? abre + 1 : Insertar.Length;
        }
    }
}

/// <summary>
/// Ayuda de fórmulas del mantenimiento de plantillas (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44, punto 4): los campos
/// del origen según el origen de la plantilla, las cuentas de la empresa, las funciones y los operadores, con su explicación. Es también
/// la lista de nombres conocidos con la que se comprueban las fórmulas y se sugiere el nombre parecido.
/// </summary>
public static class AyudaFormulas
{
    private static readonly Dictionary<string, string> _ayudaCampo = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cuenta"] = "Subcuenta del apunte (o de la subcuenta) de origen",
        ["NombreCuenta"] = "Nombre de esa subcuenta",
        ["Lado"] = "D o H: el lado del apunte, o el del saldo de la subcuenta",
        ["Importe"] = "Importe del apunte, o el saldo de la subcuenta sin signo",
        ["Debe"] = "Debe del apunte",
        ["Haber"] = "Haber del apunte",
        ["Concepto"] = "Concepto del apunte (o la descripción del asiento si no tiene); en una subcuenta, su nombre",
        ["Documento"] = "Documento del apunte",
        ["Fecha"] = "Fecha del asiento de origen (día/mes/año)",
        ["Centro"] = "Centro de coste del apunte",
        ["DescripcionAsiento"] = "Descripción del asiento de origen",
        ["EsApunteOrigen"] = "Verdadero en la repetición del apunte elegido (líneas «por cada apunte»)",
        ["Saldo"] = "Saldo de la subcuenta en el ejercicio (Debe − Haber, con signo)",
        ["SaldoApertura"] = "Saldo de apertura de la subcuenta (saldo inicial y asientos de apertura)",
        ["CuentaCuadres"] = "Cuenta 113 de cuadres de la empresa (Parámetros › Empresas)",
        ["CuentaTesoreria"] = "Cuenta 570 de tesorería de la empresa (Parámetros › Empresas)",
        ["Ejercicio"] = "Año del ejercicio de trabajo",
    };

    private static readonly string[] _deApunte =
        ["Cuenta", "NombreCuenta", "Lado", "Importe", "Debe", "Haber", "Concepto", "Documento", "Fecha", "Centro", "DescripcionAsiento"];

    private static readonly string[] _deSubcuenta =
        ["Cuenta", "NombreCuenta", "Saldo", "SaldoApertura", "Lado", "Importe", "Debe", "Haber", "Concepto", "Documento", "Centro"];

    /// <summary>Cuentas y datos de la empresa que ven todas las fórmulas.</summary>
    public static IReadOnlyList<ElementoAyuda> Empresa { get; } =
        new[] { "CuentaCuadres", "CuentaTesoreria", "Ejercicio" }.Select(n => new ElementoAyuda(n, _ayudaCampo[n])).ToList();

    public static IReadOnlyList<ElementoAyuda> Funciones { get; } =
    [
        new("Si( ; ; )", "Si(condición; si es verdad; si no)"),
        new("Redondear( )", "Redondea a 2 decimales, la mitad hacia arriba"),
        new("Abs( )", "El valor sin signo"),
        new("Subcuenta( ; )", "Subcuenta(prefijo; cuenta): el prefijo completado con los últimos dígitos de la cuenta"),
        new("UltimaUsada()", "Solo en el valor propuesto de un dato de tipo cuenta: la última subcuenta usada con esta plantilla que cumple su filtro"),
    ];

    public static IReadOnlyList<ElementoAyuda> Operadores { get; } =
    [
        new("&", "Une textos: \"Pago: \" & Concepto"),
        new("+", "Suma"), new("-", "Resta"), new("*", "Multiplica"), new("/", "Divide"),
        new("=", "Igual (compara números o textos sin distinguir mayúsculas)"), new("<>", "Distinto"),
        new(" Y ", "Las dos condiciones a la vez"), new(" O ", "Una de las dos condiciones"), new("No ", "Lo contrario de la condición"),
        new("\"texto\"", "Un texto va entre comillas"),
        new("572?", "Cuenta con «?»: se completa con los últimos dígitos de la primera cuenta de su asiento y se crea al grabar si no existe"),
    ];

    /// <summary>Campos que ve una fórmula según el origen de la plantilla, con su explicación (una guía no tiene ninguno).</summary>
    public static IReadOnlyList<ElementoAyuda> CamposOrigen(OrigenPlantilla origen) => origen switch
    {
        OrigenPlantilla.Asiento => _deApunte.Append("EsApunteOrigen").Select(Elemento).ToList(),
        OrigenPlantilla.Apunte => _deApunte.Select(Elemento).ToList(),
        OrigenPlantilla.Subcuenta => _deSubcuenta.Select(Elemento).ToList(),
        _ => [],
    };

    /// <summary>Descripción para el usuario del origen.</summary>
    public static string TextoOrigen(OrigenPlantilla origen) => origen switch
    {
        OrigenPlantilla.Asiento => "Asiento",
        OrigenPlantilla.Apunte => "Apunte",
        OrigenPlantilla.Subcuenta => "Subcuenta",
        OrigenPlantilla.Proceso => "Proceso",
        _ => "Ninguno",
    };

    /// <summary>
    /// Nombres que entiende una fórmula de una plantilla con este origen y estos datos: los campos del origen (y los mismos con «Origen.» en las
    /// de asiento y apunte), las cuentas de la empresa y los datos de entrada. En una de proceso, los campos que ha registrado el proceso
    /// (<see cref="CamposProcesos"/>); null si el proceso no los ha registrado, y entonces no se comprueban.
    /// </summary>
    public static IReadOnlySet<string>? NombresConocidos(OrigenPlantilla origen, IEnumerable<string> datos, string? claveProceso = null)
    {
        var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (origen == OrigenPlantilla.Proceso)
        {
            if (CamposProcesos.De(claveProceso) is not { } delProceso) return null;
            r.UnionWith(delProceso);
            foreach (var e in Empresa) r.Add(e.Insertar);
            foreach (var d in datos.Where(d => !string.IsNullOrWhiteSpace(d))) r.Add(d.Trim());
            return r;
        }
        foreach (var c in CamposOrigen(origen)) r.Add(c.Insertar);
        if (origen is OrigenPlantilla.Asiento or OrigenPlantilla.Apunte)
            foreach (var c in _deApunte) r.Add("Origen." + c);
        foreach (var e in Empresa) r.Add(e.Insertar);
        foreach (var d in datos.Where(d => !string.IsNullOrWhiteSpace(d))) r.Add(d.Trim());
        return r;
    }

    /// <summary>Nombres del origen y de la empresa (con los que un dato de entrada no puede llamarse).</summary>
    public static IReadOnlySet<string> NombresDelOrigen(OrigenPlantilla origen) =>
        new HashSet<string>(CamposOrigen(origen).Concat(Empresa).Select(e => e.Insertar), StringComparer.OrdinalIgnoreCase);

    /// <summary>El nombre conocido más parecido a <paramref name="nombre"/> (mal escrito), o null si ninguno se le parece lo bastante.</summary>
    public static string? Parecido(string nombre, IEnumerable<string> conocidos)
    {
        string? mejor = null;
        var distancia = int.MaxValue;
        foreach (var c in conocidos)
        {
            var d = Distancia(nombre.ToLowerInvariant(), c.ToLowerInvariant());
            if (d < distancia) { distancia = d; mejor = c; }
        }
        return mejor is not null && distancia > 0 && distancia <= Math.Max(2, nombre.Length / 4) && distancia < nombre.Length ? mejor : null;
    }

    private static int Distancia(string a, string b)
    {
        var fila = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var anterior = fila[0];
            fila[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var tmp = fila[j];
                fila[j] = Math.Min(Math.Min(fila[j] + 1, fila[j - 1] + 1), anterior + (a[i - 1] == b[j - 1] ? 0 : 1));
                anterior = tmp;
            }
        }
        return fila[b.Length];
    }

    private static ElementoAyuda Elemento(string nombre) => new(nombre, _ayudaCampo[nombre]);
}
