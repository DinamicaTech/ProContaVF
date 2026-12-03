using System.Text;

namespace ProConta.Datos.Persistencia;

/// <summary>
/// Nombre de un campo de la BD tal como lo lee el operador (usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida):
/// «DescripcionGeneral» → «Descripción general», «IdCliente» → «Cliente», «NIFCliente» → «NIF cliente». Separa las palabras por
/// sus mayúsculas, pone en minúscula todas menos la primera (las siglas se quedan) y repone las tildes de las palabras habituales.
/// </summary>
public static class NombresLegibles
{
    private static readonly Dictionary<string, string> _tildes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["descripcion"] = "descripción", ["razon"] = "razón", ["codigo"] = "código", ["numero"] = "número", ["direccion"] = "dirección",
        ["poblacion"] = "población", ["operacion"] = "operación", ["retencion"] = "retención", ["linea"] = "línea", ["lineas"] = "líneas",
        ["telefono"] = "teléfono", ["pais"] = "país", ["version"] = "versión", ["rectificacion"] = "rectificación", ["emision"] = "emisión",
        ["ultimo"] = "último", ["ultima"] = "última", ["credito"] = "crédito", ["deposito"] = "depósito",
        ["automatico"] = "automático", ["automatica"] = "automática", ["comision"] = "comisión", ["situacion"] = "situación",
        ["identificacion"] = "identificación", ["informacion"] = "información", ["observacion"] = "observación",
        ["regimen"] = "régimen", ["exencion"] = "exención", ["calificacion"] = "calificación", ["amortizacion"] = "amortización",
        ["conciliacion"] = "conciliación", ["liquidacion"] = "liquidación", ["regularizacion"] = "regularización", ["anotacion"] = "anotación",
        ["imputacion"] = "imputación", ["deduccion"] = "deducción", ["valoracion"] = "valoración", ["relacion"] = "relación",
        ["electronico"] = "electrónico", ["electronica"] = "electrónica", ["titulo"] = "título", ["pagina"] = "página", ["dias"] = "días",
        ["dia"] = "día", ["ano"] = "año", ["anos"] = "años", ["metodo"] = "método", ["unico"] = "único", ["basico"] = "básico",
        ["contrasena"] = "contraseña", ["modulo"] = "módulo", ["accion"] = "acción",
        ["condicion"] = "condición", ["posicion"] = "posición", ["tipologia"] = "tipología", ["categoria"] = "categoría",
    };

    /// <summary>Nombre legible de un campo; null o vacío se devuelve tal cual.</summary>
    public static string Campo(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return nombre ?? "";
        var palabras = Palabras(nombre.Trim().Trim('[', ']'));
        // «IdCliente» es el cliente; «Id» solo, el identificador.
        if (palabras.Count > 1 && palabras[0] == "Id") palabras.RemoveAt(0);
        var sb = new StringBuilder();
        for (var i = 0; i < palabras.Count; i++)
        {
            var p = palabras[i];
            var sigla = p.Length > 1 && p.All(c => !char.IsLetter(c) || char.IsUpper(c));
            var texto = sigla ? p : _tildes.TryGetValue(p, out var conTilde) ? conTilde : p.ToLowerInvariant();
            if (i == 0 && !sigla) texto = char.ToUpper(texto[0], System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + texto[1..];
            if (i > 0) sb.Append(' ');
            sb.Append(texto);
        }
        return sb.ToString();
    }

    /// <summary>Corta por cambios de minúscula a mayúscula, por guiones bajos y antes de la última mayúscula de una sigla («NIFCliente» → NIF, Cliente).</summary>
    private static List<string> Palabras(string nombre)
    {
        var palabras = new List<string>();
        var actual = new StringBuilder();
        for (var i = 0; i < nombre.Length; i++)
        {
            var c = nombre[i];
            if (c is '_' or ' ' or '-')
            {
                Cerrar();
                continue;
            }
            if (actual.Length > 0 && char.IsUpper(c))
            {
                var anterior = actual[^1];
                var siguienteMinuscula = i + 1 < nombre.Length && char.IsLower(nombre[i + 1]);
                if (char.IsLower(anterior) || char.IsDigit(anterior) || (char.IsUpper(anterior) && siguienteMinuscula)) Cerrar();
            }
            else if (actual.Length > 0 && char.IsDigit(c) && !char.IsDigit(actual[^1])) Cerrar();
            actual.Append(c);
        }
        Cerrar();
        return palabras;

        void Cerrar()
        {
            if (actual.Length > 0) palabras.Add(actual.ToString());
            actual.Clear();
        }
    }
}
