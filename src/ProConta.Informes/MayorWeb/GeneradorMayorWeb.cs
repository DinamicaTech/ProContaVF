using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ProConta.Informes.MayorWeb;

/// <summary>
/// Página del mayor interactivo (informes/mayor-interactivo): la plantilla de la maqueta v2 con los datos dentro, en JSON comprimido con gzip y
/// cifrado con AES-GCM. La clave de 256 bits sale de la clave de acceso con PBKDF2-SHA256, que el navegador repite con la API de cifrado
/// estándar (Web Crypto), sin librerías. El texto de la página no lleva ningún nombre ni importe legible: solo la pantalla de acceso.
/// </summary>
/// <remarks>
/// Formato del bloque de datos (base64): versión (1 byte, 1), iteraciones de PBKDF2 (4 bytes, big-endian), sal (16), IV (12) y los datos
/// cifrados seguidos de la etiqueta de 16 bytes, como los espera <c>crypto.subtle.decrypt</c>. Los importes van en céntimos (enteros),
/// redondeados a 2 decimales lejos del cero.
/// </remarks>
public static class GeneradorMayorWeb
{
    public const byte Version = 1;
    public const int Iteraciones = 200_000;
    private const int Sal = 16, Iv = 12, Etiqueta = 16, Cabecera = 1 + 4 + Sal + Iv;
    private const string Marcador = "{{DATOS}}";

    /// <summary>Clave nueva para el enlace: 144 bits aleatorios en base64 para URL (24 caracteres, sin «=»).</summary>
    public static string NuevaClave() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    /// <summary>La página completa, lista para publicar.</summary>
    public static string Html(ContabilidadWeb datos, string clave)
    {
        var bloque = Convert.ToBase64String(Cifrar(Comprimir(Json(datos)), clave));
        return Plantilla().Replace(Marcador, bloque, StringComparison.Ordinal);
    }

    /// <summary>Los datos en JSON compacto: <c>{empresa, generado, cuentas:{código:nombre}, ejercicios:[{anio, asientos:[[n, fecha, tipo, descripción, [[cuenta, debe, haber, concepto, documento]…]]…]}]}</c>.
    /// El concepto va vacío si es la descripción del asiento.</summary>
    public static byte[] Json(ContabilidadWeb datos)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("empresa", datos.Empresa);
            w.WriteString("generado", datos.Generado.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
            w.WriteStartObject("cuentas");
            foreach (var (codigo, nombre) in datos.Nombres.OrderBy(n => n.Key, StringComparer.Ordinal)) w.WriteString(codigo, nombre);
            w.WriteEndObject();
            w.WriteStartArray("ejercicios");
            foreach (var e in datos.Ejercicios)
            {
                w.WriteStartObject();
                w.WriteNumber("anio", e.Anio);
                w.WriteStartArray("asientos");
                foreach (var a in e.Asientos)
                {
                    w.WriteStartArray();
                    w.WriteNumberValue(a.Numero);
                    w.WriteStringValue(a.Fecha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
                    w.WriteNumberValue(a.Tipo);
                    w.WriteStringValue(a.Descripcion);
                    w.WriteStartArray();
                    foreach (var p in a.Apuntes)
                    {
                        w.WriteStartArray();
                        w.WriteStringValue(p.Cuenta);
                        w.WriteNumberValue(Centimos(p.Debe));
                        w.WriteNumberValue(Centimos(p.Haber));
                        w.WriteStringValue(p.Concepto == a.Descripcion ? "" : p.Concepto);
                        w.WriteStringValue(p.Documento ?? "");
                        w.WriteEndArray();
                    }
                    w.WriteEndArray();
                    w.WriteEndArray();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    /// <summary>
    /// Huella de los datos (SHA-256 del JSON en hexadecimal, 64 caracteres) sin la hora de generación: es la misma mientras no cambien la
    /// empresa, los nombres de las cuentas ni los asientos contabilizados, y cambia si se graba, modifica o borra cualquiera de ellos. La usa
    /// la publicación automática para publicar solo si hay cambios (informes/mayor-interactivo/publicacion-automatica).
    /// </summary>
    public static string Huella(ContabilidadWeb datos) => Convert.ToHexString(SHA256.HashData(Json(datos with { Generado = default })));

    /// <summary>Importe en céntimos, redondeado a 2 decimales lejos del cero (los apuntes ya van a 2 decimales).</summary>
    public static long Centimos(decimal importe) => (long)Math.Round(importe * 100m, 0, MidpointRounding.AwayFromZero);

    public static byte[] Comprimir(byte[] datos)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.SmallestSize)) gz.Write(datos);
        return ms.ToArray();
    }

    public static byte[] Descomprimir(byte[] datos)
    {
        using var entrada = new GZipStream(new MemoryStream(datos), CompressionMode.Decompress);
        using var salida = new MemoryStream();
        entrada.CopyTo(salida);
        return salida.ToArray();
    }

    /// <summary>Cifra con la clave de acceso (ver el formato en las notas de la clase).</summary>
    public static byte[] Cifrar(byte[] claro, string clave, int iteraciones = Iteraciones)
    {
        ArgumentException.ThrowIfNullOrEmpty(clave);
        var salida = new byte[Cabecera + claro.Length + Etiqueta];
        salida[0] = Version;
        BinaryPrimitives.WriteUInt32BigEndian(salida.AsSpan(1, 4), (uint)iteraciones);
        RandomNumberGenerator.Fill(salida.AsSpan(5, Sal + Iv));
        var k = Derivar(clave, salida.AsSpan(5, Sal), iteraciones);
        using var aes = new AesGcm(k, Etiqueta);
        aes.Encrypt(salida.AsSpan(5 + Sal, Iv), claro, salida.AsSpan(Cabecera, claro.Length), salida.AsSpan(Cabecera + claro.Length, Etiqueta));
        return salida;
    }

    /// <summary>Descifra un bloque de <see cref="Cifrar"/>; null si la clave no es la correcta o el bloque está alterado.</summary>
    public static byte[]? Descifrar(byte[] bloque, string clave)
    {
        if (bloque.Length < Cabecera + Etiqueta || bloque[0] != Version) return null;
        var iteraciones = (int)BinaryPrimitives.ReadUInt32BigEndian(bloque.AsSpan(1, 4));
        var k = Derivar(clave, bloque.AsSpan(5, Sal), iteraciones);
        var claro = new byte[bloque.Length - Cabecera - Etiqueta];
        try
        {
            using var aes = new AesGcm(k, Etiqueta);
            aes.Decrypt(bloque.AsSpan(5 + Sal, Iv), bloque.AsSpan(Cabecera, claro.Length), bloque.AsSpan(Cabecera + claro.Length, Etiqueta), claro);
            return claro;
        }
        catch (AuthenticationTagMismatchException) { return null; }
    }

    /// <summary>El bloque de datos cifrado que lleva una página generada; null si no lo encuentra.</summary>
    public static byte[]? BloqueDe(string html)
    {
        const string inicio = "<script id=\"datos\" type=\"application/octet-stream\">";
        var i = html.IndexOf(inicio, StringComparison.Ordinal);
        if (i < 0) return null;
        i += inicio.Length;
        var j = html.IndexOf("</script>", i, StringComparison.Ordinal);
        return j < 0 ? null : Convert.FromBase64String(html[i..j].Trim());
    }

    private static byte[] Derivar(string clave, ReadOnlySpan<byte> sal, int iteraciones) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(clave), sal, iteraciones, HashAlgorithmName.SHA256, 32);

    /// <summary>La plantilla (recurso incrustado, copia de la maqueta v2 sin datos ficticios ni fuentes de fuera).</summary>
    public static string Plantilla()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ProConta.Informes.MayorWeb.PlantillaMayorWeb.html")
                      ?? throw new InvalidOperationException("Falta la plantilla del mayor interactivo dentro de ProConta.Informes.dll.");
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }
}
