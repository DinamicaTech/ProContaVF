using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Plantillas;

/// <summary>Pestaña de la ficha de una plantilla en la que está un problema.</summary>
public enum PestanaPlantilla { General, Datos, Lineas, Ejemplo }

/// <summary>
/// Un error (bloquea Guardar) o un aviso (no bloquea) de una plantilla en el mantenimiento, con dónde está y cómo arreglarlo. Si un nombre está
/// mal escrito y hay uno parecido, <see cref="Sugerencia"/> lo dice y <see cref="FormulaCorregida"/> es la fórmula con el cambio hecho.
/// </summary>
/// <param name="Donde">«General», «Dato «X» · valor propuesto», «Asiento 1, línea 2 · Cuenta», «Ejemplo»…</param>
/// <param name="Indice">Posición del dato o de la línea en la plantilla (desde 0), si el problema es de uno.</param>
/// <param name="Campo">Campo de la fila: Nombre, ValorPropuesto, FiltroCuenta… en un dato; Cuenta, Lado, Importe, Concepto, Centro, Condicion en una línea.</param>
public sealed record ProblemaPlantilla(string Donde, string Mensaje, bool Bloquea, PestanaPlantilla Pestana, int? Indice = null, string? Campo = null,
    string? Sugerencia = null, string? FormulaCorregida = null)
{
    public bool EsAviso => !Bloquea;
    public bool TieneArreglo => FormulaCorregida is not null;
    public override string ToString() => $"{Donde}: {Mensaje}";
}

/// <summary>Resultado de comprobar una plantilla: sus problemas y la vista previa con su ejemplo (si se ha podido calcular).</summary>
public sealed record ComprobacionPlantilla(IReadOnlyList<ProblemaPlantilla> Problemas, PropuestaPlantilla? VistaPrevia, EjemploPlantilla? Ejemplo)
{
    public IReadOnlyList<ProblemaPlantilla> Errores => Problemas.Where(p => p.Bloquea).ToList();
    public IReadOnlyList<ProblemaPlantilla> Avisos => Problemas.Where(p => !p.Bloquea).ToList();
    public bool SePuedeGuardar => Problemas.All(p => !p.Bloquea);
}

/// <summary>
/// Comprobación de una plantilla en el mantenimiento (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44, punto 6), sin BD: la de
/// <see cref="MotorPlantillas.Validar"/> y además nombres de datos válidos, sin repetir y distintos de los campos del origen, nombres de las
/// fórmulas que existen (con el parecido si están mal escritos), longitudes de la BD, un ejemplo que sirve para su origen y que cuadra. Da todos
/// los problemas a la vez. Bloquean Guardar los errores; un dato que ninguna línea usa o sin valor en el ejemplo es solo un aviso.
/// </summary>
public static class ComprobadorPlantillas
{
    /// <summary>Un nombre de dato: letras, números y «_», empezando por letra o «_».</summary>
    public static readonly Regex NombreValido = new(@"^[\p{L}_][\p{L}\p{N}_]*$", RegexOptions.CultureInvariant);

    /// <summary>Lados que se eligen de la lista (además se admite una fórmula que dé uno de ellos).</summary>
    public static IReadOnlyList<string> LadosFijos { get; } = ["D", "H", "SIGNO", "MISMO", "CONTRARIO"];

    private static readonly (string Campo, string Titulo, int Largo)[] _camposLinea =
        [("Cuenta", "Cuenta", 255), ("Lado", "Lado", 255), ("Importe", "Importe", 255), ("Concepto", "Concepto", 255), ("Centro", "Centro", 255), ("Condicion", "Condición", 255)];

    public static ComprobacionPlantilla Comprobar(PlantillaAsiento p)
    {
        var problemas = new List<ProblemaPlantilla>();
        void Error(string donde, string mensaje, PestanaPlantilla pestana, int? indice = null, string? campo = null) =>
            problemas.Add(new ProblemaPlantilla(donde, mensaje, true, pestana, indice, campo));
        void Aviso(string donde, string mensaje, PestanaPlantilla pestana, int? indice = null, string? campo = null) =>
            problemas.Add(new ProblemaPlantilla(donde, mensaje, false, pestana, indice, campo));

        // ---------- General ----------
        if (string.IsNullOrWhiteSpace(p.Nombre)) Error("General", "Falta el nombre: es lo que verás en las listas del asiento manual o del asistente de corrección. Escríbelo en la pestaña General.", PestanaPlantilla.General, campo: "Nombre");
        else if (p.Nombre.Trim().Length > 100) Error("General", $"El nombre tiene {p.Nombre.Trim().Length} caracteres y caben 100. Acórtalo.", PestanaPlantilla.General, campo: "Nombre");
        if ((p.MotivoPropuesto ?? "").Trim().Length > 255) Error("General", "El motivo propuesto pasa de 255 caracteres. Acórtalo.", PestanaPlantilla.General, campo: "MotivoPropuesto");
        if (p.Tipo == TipoPlantilla.Usuario)
        {
            if (p.Clase == ClasePlantilla.Guia && p.Origen != OrigenPlantilla.Ninguno)
                Error("General", "Una guía no parte de nada: su origen es «Ninguno». Cambia el origen o la clase a Corrección.", PestanaPlantilla.General, campo: "Origen");
            if (p.Clase == ClasePlantilla.Correccion && p.Origen is not (OrigenPlantilla.Asiento or OrigenPlantilla.Apunte or OrigenPlantilla.Subcuenta))
                Error("General", "Una corrección parte de un asiento, de un apunte o de una subcuenta del Mayor. Elige su origen en la pestaña General.", PestanaPlantilla.General, campo: "Origen");
            if (p.Clase is ClasePlantilla.Asistente or ClasePlantilla.Proceso)
                Error("General", "Aquí solo se crean guías y correcciones. Cambia la clase en la pestaña General.", PestanaPlantilla.General, campo: "Clase");
            if (p.ReglaFecha == ReglaFecha.FechaOrigen && !p.ParteDeUnApunte)
                Error("General", "«Fecha del origen» necesita un asiento o un apunte de origen. Elige «Trimestre activo».", PestanaPlantilla.General, campo: "ReglaFecha");
        }

        // ---------- Datos de entrada ----------
        var delOrigen = AyudaFormulas.NombresDelOrigen(p.Origen);
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var conocidos = AyudaFormulas.NombresConocidos(p.Origen, p.Datos.Select(d => d.Nombre), p.ClaveProceso);
        var proceso = p.Origen == OrigenPlantilla.Proceso ? p.ClaveProceso : null;
        for (var i = 0; i < p.Datos.Count; i++)
        {
            var d = p.Datos[i];
            var nombre = (d.Nombre ?? "").Trim();
            var donde = $"Dato «{(nombre.Length == 0 ? "(sin nombre)" : nombre)}»";
            if (!NombreValido.IsMatch(nombre))
                Error(donde, "El nombre solo admite letras, números y «_», sin espacios, y empieza por una letra (p. ej. ImportePago).", PestanaPlantilla.Datos, i, "Nombre");
            else if (delOrigen.Contains(nombre))
                Error(donde, $"«{nombre}» ya es un campo del origen o de la empresa: las fórmulas no sabrían cuál usar. Ponle otro nombre (p. ej. {nombre}Nuevo).", PestanaPlantilla.Datos, i, "Nombre");
            else if (MotorPlantillas.NombresReservados.Contains(nombre) || Formula.Funciones.Contains(nombre, StringComparer.OrdinalIgnoreCase))
                Error(donde, $"«{nombre}» es un nombre reservado de las fórmulas. Ponle otro nombre (p. ej. {nombre}Dato).", PestanaPlantilla.Datos, i, "Nombre");
            else if (!vistos.Add(nombre))
                Error(donde, "Hay dos datos con el mismo nombre: cambia uno de los dos.", PestanaPlantilla.Datos, i, "Nombre");
            if (nombre.Length > 50) Error(donde, "El nombre pasa de 50 caracteres. Acórtalo.", PestanaPlantilla.Datos, i, "Nombre");
            if ((d.Etiqueta ?? "").Trim().Length > 100) Error(donde, "La etiqueta pasa de 100 caracteres. Acórtala.", PestanaPlantilla.Datos, i, "Etiqueta");
            if ((d.Ayuda ?? "").Trim().Length > 255) Error(donde, "La ayuda pasa de 255 caracteres. Acórtala.", PestanaPlantilla.Datos, i, "Ayuda");
            if (d.FiltroCuenta is { Length: > 0 } filtro && (filtro.Trim().Length > 30 || !filtro.Trim().All(char.IsAsciiDigit)))
                Error(donde, "El filtro de cuenta es el principio del código de las cuentas que admite: solo dígitos (p. ej. 551).", PestanaPlantilla.Datos, i, "FiltroCuenta");
            ComprobarFormula(problemas, d.ValorPropuesto, $"{donde} · valor propuesto", PestanaPlantilla.Datos, i, "ValorPropuesto", conocidos, proceso);
        }

        // ---------- Líneas ----------
        if (p.Lineas.Count == 0)
            Error("Líneas", "La plantilla no tiene ninguna línea. Añade al menos dos (un apunte al Debe y otro al Haber) en la pestaña Líneas.", PestanaPlantilla.Lineas);
        var usados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in p.Datos) foreach (var n in Formula.Nombres(d.ValorPropuesto)) if (!string.Equals(n.Nombre, d.Nombre, StringComparison.OrdinalIgnoreCase)) usados.Add(n.Nombre);
        for (var i = 0; i < p.Lineas.Count; i++)
        {
            var l = p.Lineas[i];
            var orden = p.Lineas.Take(i + 1).Count(x => x.NumeroAsiento == l.NumeroAsiento);
            var donde = $"Asiento {l.NumeroAsiento}, línea {orden}";
            foreach (var (campo, titulo, largo) in _camposLinea)
            {
                var formula = Valor(l, campo);
                foreach (var n in Formula.Nombres(formula)) usados.Add(n.Nombre);
                if (campo == "Lado")
                {
                    if (string.IsNullOrWhiteSpace(formula)) { Error($"{donde} · Lado", "Falta el lado: Debe, Haber, Por signo, Mismo o Contrario.", PestanaPlantilla.Lineas, i, campo); continue; }
                    if (formula.Trim().ToUpperInvariant() is "MISMO" or "CONTRARIO" && p.Origen == OrigenPlantilla.Ninguno)
                    {
                        Error($"{donde} · Lado", "«Mismo» y «Contrario» son respecto al apunte de origen, y una guía no tiene. Usa Debe, Haber o Por signo.", PestanaPlantilla.Lineas, i, campo);
                        continue;
                    }
                    if (LadosFijos.Contains(formula.Trim().ToUpperInvariant()) || formula.Trim().ToUpperInvariant() is "DEBE" or "HABER") continue;
                }
                if (campo is "Cuenta" or "Importe" && string.IsNullOrWhiteSpace(formula))
                {
                    Error($"{donde} · {titulo}", campo == "Cuenta"
                        ? "Falta la cuenta: un código entre comillas (\"5700000\"), un campo como Cuenta, un dato o CuentaTesoreria."
                        : "Falta el importe: un número, un campo como Importe o un dato de importe.", PestanaPlantilla.Lineas, i, campo);
                    continue;
                }
                if ((formula ?? "").Length > largo) { Error($"{donde} · {titulo}", $"La fórmula pasa de {largo} caracteres. Acórtala.", PestanaPlantilla.Lineas, i, campo); continue; }
                ComprobarFormula(problemas, formula, $"{donde} · {titulo}", PestanaPlantilla.Lineas, i, campo, conocidos, proceso);
            }
            if (l.PorCadaApunte && !p.ParteDeUnApunte)
                Error(donde, "«Por cada apunte» repite la línea por cada apunte del asiento de origen, y esta plantilla no parte de un asiento. Quítalo o cambia el origen a Asiento.", PestanaPlantilla.Lineas, i, "PorCadaApunte");
        }

        // Lo de MotorPlantillas.Validar que no haya salido ya con su sitio.
        if (problemas.All(x => !x.Bloquea) && MotorPlantillas.Validar(p) is { EsCorrecto: false } v)
            foreach (var e in v.Errores) Error("Plantilla", e.TextoOperador(), PestanaPlantilla.General);

        // ---------- Datos sin usar ----------
        for (var i = 0; i < p.Datos.Count; i++)
            if (p.Datos[i].Nombre is { Length: > 0 } n && NombreValido.IsMatch(n) && !usados.Contains(n))
                Aviso($"Dato «{n}»", "No lo usa ninguna línea ni otro dato: se pedirá, pero no cambia el asiento.", PestanaPlantilla.Datos, i, "Nombre");

        // ---------- Ejemplo y vista previa ----------
        if (p.Tipo == TipoPlantilla.Sistema) return new ComprobacionPlantilla(problemas, null, null);
        var (propuesta, ejemplo) = VistaPrevia(p, problemas);
        return new ComprobacionPlantilla(problemas, propuesta, ejemplo);
    }

    private static (PropuestaPlantilla?, EjemploPlantilla?) VistaPrevia(PlantillaAsiento p, List<ProblemaPlantilla> problemas)
    {
        void Error(string mensaje, PestanaPlantilla pestana = PestanaPlantilla.Ejemplo) => problemas.Add(new ProblemaPlantilla("Ejemplo", mensaje, true, pestana));
        var editable = EjemploEditable.Leer(p.Ejemplo);
        if (editable.ErrorLectura is { } mal) { Error($"El ejemplo guardado no se puede leer ({mal}). Rellénalo de nuevo en la pestaña Ejemplo."); return (null, null); }
        if (p.ParteDeUnApunte && (!editable.TieneAsiento || editable.Apuntes.Count == 0))
        {
            Error("El ejemplo no tiene asiento de origen. Rellénalo en la pestaña Ejemplo o usa «Copiar de un asiento real…».");
            return (null, null);
        }
        if (p.Origen == OrigenPlantilla.Subcuenta && editable.Subcuenta.Trim().Length == 0)
        {
            Error("El ejemplo no tiene subcuenta. Escribe una subcuenta y su saldo en la pestaña Ejemplo.");
            return (null, null);
        }
        if (p.ParteDeUnApunte && editable.Apuntes.Any(a => a.Cuenta.Trim().Length == 0))
        {
            Error("Un apunte del asiento de ejemplo no tiene cuenta. Escríbela o quita ese apunte en la pestaña Ejemplo.");
            return (null, null);
        }

        EjemploPlantilla ejemplo;
        try { ejemplo = PlantillasJson.LeerEjemplo(editable.Json(p.Origen, p.Datos.Select(d => d.Nombre))); }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Error("El ejemplo no se puede leer: algún valor no tiene el tipo esperado (un importe o un número escrito como texto, una fecha mal escrita) o le falta la lista de apuntes. Revísalo en la pestaña Ejemplo.");
            return (null, null);
        }

        // Datos sin valor en el ejemplo: aviso; la vista previa los toma como vacíos.
        var conValor = MotorPlantillas.ValoresPropuestos(p with { Activa = true }, ejemplo.Origen, ejemplo.Entorno);
        for (var i = 0; i < p.Datos.Count; i++)
        {
            var d = p.Datos[i];
            if (!d.Obligatorio || !NombreValido.IsMatch(d.Nombre ?? "")) continue;
            if (ejemplo.Datos.TryGetValue(d.Nombre!, out var v) && !string.IsNullOrWhiteSpace(v)) continue;
            if (conValor.TryGetValue(d.Nombre!, out var prop) && !string.IsNullOrWhiteSpace(prop)) continue;
            problemas.Add(new ProblemaPlantilla($"Dato «{d.Nombre}»", "El ejemplo no le da valor: la vista previa lo toma como vacío. Ponle uno en la pestaña Ejemplo.", false,
                PestanaPlantilla.Ejemplo, i, "Valor"));
        }
        if (problemas.Any(x => x.Bloquea)) return (null, ejemplo);

        // La vista previa: sin datos obligatorios (los que faltan valen vacío), activa, con 113 y 570 aunque el ejemplo no las tenga, y las
        // cuentas que el ejemplo no nombra se dan por existentes (no es la contabilidad real).
        var previa = p with { Activa = true, Datos = p.Datos.Select(d => d with { Obligatorio = false }).ToList() };
        var cuentas = new Dictionary<string, string>(ejemplo.Entorno.Cuentas ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        var entorno = ejemplo.Entorno with
        {
            CuentaCuadres = ejemplo.Entorno.CuentaCuadres ?? "1130000",
            CuentaTesoreria = ejemplo.Entorno.CuentaTesoreria ?? "5700000",
            Cuentas = cuentas,
        };
        var origen = ejemplo.Origen;
        for (var intento = 0; intento < 50; intento++)
        {
            var r = MotorPlantillas.Proponer(previa, origen, ejemplo.Datos, entorno);
            if (r.EsCorrecto) return (r.Valor, ejemplo);
            var e = r.Errores[0];
            if (e.Codigo == "Plantillas.CuentaNoExiste" && Regex.Match(e.Mensaje, @"cuenta (\S+) ") is { Success: true } m && !cuentas.ContainsKey(m.Groups[1].Value))
            {
                cuentas[m.Groups[1].Value] = "";
                continue;
            }
            if (e.Codigo == "Plantillas.SinApuntes")
                problemas.Add(new ProblemaPlantilla("Ejemplo", "Con este ejemplo la plantilla no genera ningún apunte: todas las líneas dan 0 o su condición es falsa. Cambia el ejemplo para ver la vista previa.", false, PestanaPlantilla.Ejemplo));
            else if (e.Codigo == "Plantillas.Descuadrada")
                problemas.Add(new ProblemaPlantilla(Regex.Match(e.Causa ?? "", @"asiento (\d+)") is { Success: true } a ? $"Asiento {a.Groups[1].Value}" : "Líneas",
                    $"No cuadra con el ejemplo: {e.Causa} Revisa los lados o los importes de sus líneas.", true, PestanaPlantilla.Lineas));
            else
                problemas.Add(new ProblemaPlantilla("Vista previa", $"{e.Mensaje} {e.Causa} {e.AccionCorrectora}".Trim(), true, PestanaPlantilla.Lineas));
            return (null, ejemplo);
        }
        return (null, ejemplo);
    }

    /// <summary>Sintaxis de la fórmula y nombres que no existen (con el parecido y la fórmula corregida, si lo hay).</summary>
    private static void ComprobarFormula(List<ProblemaPlantilla> problemas, string? formula, string donde, PestanaPlantilla pestana, int indice, string campo,
        IReadOnlySet<string>? conocidos, string? proceso = null)
    {
        if (string.IsNullOrWhiteSpace(formula)) return;
        if (Formula.Validar(formula) is { } e)
        {
            problemas.Add(new ProblemaPlantilla(donde, $"«{formula}» {e.Causa} {e.Accion}", true, pestana, indice, campo));
            return;
        }
        if (conocidos is null) return;
        foreach (var (nombre, _) in Formula.Nombres(formula))
        {
            if (conocidos.Contains(nombre)) continue;
            var parecido = AyudaFormulas.Parecido(nombre, conocidos);
            var mensaje = (proceso is null
                    ? $"«{nombre}» no es un campo del origen, ni un dato de entrada, ni una cuenta de la empresa."
                    : $"«{nombre}» no es un campo que dé el proceso «{proceso}», ni un dato de entrada, ni una cuenta de la empresa: al contabilizar fallaría.") +
                (parecido is null ? " Elígelo en la ayuda de campos y funciones, o declara el dato en la pestaña Datos de entrada." : $" ¿Querías decir «{parecido}»?");
            problemas.Add(new ProblemaPlantilla(donde, mensaje, true, pestana, indice, campo, parecido,
                parecido is null ? null : Formula.Renombrar(formula, nombre, parecido).Formula));
        }
    }

    /// <summary>Fórmula de un campo de la línea por su nombre.</summary>
    public static string? Valor(LineaPlantilla l, string campo) => campo switch
    {
        "Cuenta" => l.Cuenta,
        "Lado" => l.Lado,
        "Importe" => l.Importe,
        "Concepto" => l.Concepto,
        "Centro" => l.Centro,
        "Condicion" => l.Condicion,
        _ => null,
    };

    internal static string Importe(decimal d) => d.ToString("#,##0.00", CultureInfo.GetCultureInfo("es-ES"));
}
