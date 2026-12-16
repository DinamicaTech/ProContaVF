using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Identificacion;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Un cambio de la corrección de los NIF: la tabla y la fila, el campo, el valor antes y después, el motivo y una referencia para el operador.</summary>
public sealed record CambioNif(string Tabla, int Id, string Campo, string Antes, string Despues, string Motivo, string Referencia);

/// <summary>Un NIF que la corrección deja como está porque no está claro cuál es el bueno, con el motivo.</summary>
public sealed record NifDudoso(string Tabla, int Id, string Valor, string Motivo, string Referencia);

/// <summary>Lo que cambia la corrección (y lo que deja aparte por dudoso) en una BD.</summary>
public sealed record CorreccionNif(IReadOnlyList<CambioNif> Cambios, IReadOnlyList<NifDudoso> Dudosos);

/// <summary>
/// Corrección de una sola vez de los NIF sin letra y de la marca del 347 de las ventas con retención (terceros/tercero y
/// contabilidad/modelos-tributarios/modelo-347, propietario 2026-12-15 20:12 y 20:16). Solo cambia datos:
/// <list type="number">
/// <item>Terceros: un DNI de 8 cifras o un NIE sin letra recibe su letra de control, si el tercero puede ser español (<see cref="Nif.AdmiteLetra"/>:
/// tipo de identificación NIF, NIE, DNI, CIF, sin indicar u «OTRO», que pasa a NIF o NIE, y país vacío o España). Los pasaportes y los NIF
/// extranjeros no se tocan.</item>
/// <item>Libros de IVA de 2026 (repercutido y soportado): un NIF que no es válido toma el de la ficha del cliente o del proveedor de su
/// factura si ese sí lo es (también cuando el libro tiene el DNI de otra persona en lugar del CIF del cliente); si no tiene ficha, se completa
/// la letra con la misma regla. Un número de IVA de otro país (con su prefijo) no se toca: es dudoso si no es el de la ficha.</item>
/// <item>Facturas de venta de 2026: el NIF de la factura que no es el de la ficha del cliente (sin la letra o, como en las migradas del ERP,
/// el de otro cliente) toma el de la ficha, si esa es válida (propietario 2026-12-16 17:07, «Sí, corrige el NIF por el del cliente»); lo mismo
/// su línea del libro de IVA repercutido. Si la ficha no tiene un NIF válido, es dudoso y no se toca.</item>
/// <item>Libro de IVA repercutido de 2026: las ventas con retención marcadas «no incluir en el 347» pasan a incluirse (el arrendador declara
/// los alquileres de local en el 347; el inquilino, en el 180).</item>
/// </list>
/// Es idempotente: <see cref="CalcularAsync"/> no devuelve cambios en una BD ya corregida.
/// </summary>
public static class CorreccionNifLetra
{
    public const int Ejercicio = 2026;

    private sealed record TerceroNif(int Id, string? Nif, string? Tipo, string? Pais, string Nombre);

    public static async Task<CorreccionNif> CalcularAsync(ISesionDatos s)
    {
        var cambios = new List<CambioNif>();
        var dudosos = new List<NifDudoso>();

        // 1. Fichas de terceros.
        var terceros = (await s.ConsultarAsync("SELECT IdTercero, NIF, TipoIdentificacion, Pais, Nombre, RazonSocial FROM Terceros",
            f => new TerceroNif(f.Entero("IdTercero"), f.Texto("NIF")?.Trim(), f.Texto("TipoIdentificacion"), f.Texto("Pais"),
                ((f.Texto("RazonSocial") is { Length: > 0 } rs ? rs : f.Texto("Nombre")) ?? "").Trim()))).ToList();
        var nifFinal = new Dictionary<int, string?>();
        foreach (var t in terceros)
        {
            var final = t.Nif;
            if (Nif.AdmiteLetra(t.Tipo, t.Pais) && Nif.CompletarLetra(t.Nif) is { } completo)
            {
                cambios.Add(new CambioNif("Terceros", t.Id, "NIF", t.Nif!, completo, "Letra de control añadida", t.Nombre));
                // «OTRO» es como quedaron al migrar los NIF españoles que no validaban: con la letra, NIF o NIE.
                if ((t.Tipo ?? "").Trim().ToUpperInvariant() == "OTRO")
                    cambios.Add(new CambioNif("Terceros", t.Id, "TipoIdentificacion", t.Tipo!.Trim(), Nif.TipoDe(completo), "Tipo de identificación del NIF completado", t.Nombre));
                final = completo;
            }
            nifFinal[t.Id] = final;
        }

        // 2. Libros de IVA de 2026.
        await LibroAsync(s, cambios, dudosos, nifFinal,
            "SELECT r.IdIVARepercutido AS Id, r.IdentificacionFiscalCliente AS Nif, r.PaisCliente AS Pais, r.NombreCliente AS Nombre, r.NumeroFactura, cl.IdTercero " +
            "FROM ((IVARepercutido AS r INNER JOIN SociedadesEjercicios AS e ON r.IdSociedadEjercicio = e.IdSociedadEjercicio) " +
            "LEFT JOIN Facturas AS f ON r.IdFactura = f.IdFactura) LEFT JOIN Clientes AS cl ON f.IdCliente = cl.IdCliente WHERE e.Ejercicio = ?",
            "IVARepercutido", "IdentificacionFiscalCliente", "cliente", corregirValidos: true);
        await LibroAsync(s, cambios, dudosos, nifFinal,
            "SELECT r.IdIVASoportado AS Id, r.IdentificacionFiscalProveedor AS Nif, r.PaisProveedor AS Pais, r.NombreProveedor AS Nombre, r.NumeroFactura, p.IdTercero " +
            "FROM (IVASoportado AS r INNER JOIN SociedadesEjercicios AS e ON r.IdSociedadEjercicio = e.IdSociedadEjercicio) " +
            "LEFT JOIN Proveedores AS p ON r.IdProveedor = p.IdProveedor WHERE e.Ejercicio = ?",
            "IVASoportado", "IdentificacionFiscalProveedor", "proveedor");

        // 3. Facturas de venta de 2026: el NIF de la ficha del cliente si el de la factura es otro (sin letra o de otro cliente).
        var facturas = await s.ConsultarAsync(
            "SELECT f.IdFactura, f.NumeroFactura, f.CIF, f.PaisCliente, f.TipoIdentificacionCliente, f.Nombre, f.RazonSocial, cl.IdTercero " +
            "FROM (Facturas AS f INNER JOIN SociedadesEjercicios AS e ON f.IdSociedadEjercicio = e.IdSociedadEjercicio) " +
            "LEFT JOIN Clientes AS cl ON f.IdCliente = cl.IdCliente WHERE e.Ejercicio = ?",
            f => (Id: f.Entero("IdFactura"), Numero: (f.Texto("NumeroFactura") ?? "").Trim(), Nif: f.Texto("CIF")?.Trim(), Pais: f.Texto("PaisCliente"),
                Tipo: f.Texto("TipoIdentificacionCliente"), Nombre: ((f.Texto("RazonSocial") is { Length: > 0 } rs ? rs : f.Texto("Nombre")) ?? "").Trim(),
                Tercero: f.EnteroNulo("IdTercero")), Ejercicio);
        foreach (var f in facturas)
        {
            if (string.IsNullOrWhiteSpace(f.Nif)) continue;
            var ficha = f.Tercero is int t ? nifFinal.GetValueOrDefault(t) : null;
            if (ficha is not null && Nif.EsValido(ficha))
            {
                var nuevo = Nif.Normalizar(ficha);
                if (Nif.Normalizar(f.Nif) != nuevo)
                    cambios.Add(new CambioNif("Facturas", f.Id, "CIF", f.Nif, nuevo, Nif.CompletarLetra(f.Nif) == nuevo
                        ? "Letra de control añadida (la de la ficha del cliente)" : "El NIF de la ficha del cliente (la factura tenía el de otro)", $"Factura {f.Numero} · {f.Nombre}"));
                continue;
            }
            if (!Nif.AdmiteLetra(f.Tipo, f.Pais) || Nif.CompletarLetra(f.Nif) is not { } completo) continue;
            dudosos.Add(new NifDudoso("Facturas", f.Id, f.Nif!, ficha is null
                        ? $"El cliente no tiene NIF en su ficha; con la letra sería {completo}"
                        : $"Con la letra sería {completo}, pero la ficha del cliente tiene {ficha}: no se toca",
                    $"Factura {f.Numero} · {f.Nombre}"));
        }

        // 4. Ventas de 2026 con retención marcadas «no incluir en el 347».
        var sin347 = await s.ConsultarAsync(
            "SELECT r.IdIVARepercutido, r.NumeroFactura, r.NombreCliente FROM (IVARepercutido AS r INNER JOIN SociedadesEjercicios AS e ON r.IdSociedadEjercicio = e.IdSociedadEjercicio) " +
            "INNER JOIN Facturas AS f ON r.IdFactura = f.IdFactura WHERE e.Ejercicio = ? AND r.IncluidoModelo347 = False AND f.Retencion <> 0",
            f => (Id: f.Entero("IdIVARepercutido"), Numero: (f.Texto("NumeroFactura") ?? "").Trim(), Nombre: (f.Texto("NombreCliente") ?? "").Trim()), Ejercicio);
        cambios.AddRange(sin347.Select(x => new CambioNif("IVARepercutido", x.Id, "IncluidoModelo347", "No", "Sí", "Venta con retención: entra en el 347",
            $"Factura {x.Numero} · {x.Nombre}")));
        return new CorreccionNif(cambios, dudosos);
    }

    private static async Task LibroAsync(ISesionDatos s, List<CambioNif> cambios, List<NifDudoso> dudosos, IReadOnlyDictionary<int, string?> nifFinal, string sql, string tabla, string campo,
        string quien, bool corregirValidos = false)
    {
        var filas = await s.ConsultarAsync(sql, f => (Id: f.Entero("Id"), Nif: f.Texto("Nif")?.Trim(), Pais: f.Texto("Pais"), Nombre: (f.Texto("Nombre") ?? "").Trim(),
            Numero: (f.Texto("NumeroFactura") ?? "").Trim(), Tercero: f.EnteroNulo("IdTercero")), Ejercicio);
        foreach (var r in filas)
        {
            if (string.IsNullOrWhiteSpace(r.Nif)) continue;
            var referencia = $"Factura {r.Numero} · {r.Nombre}";
            var ficha = r.Tercero is int t ? nifFinal.GetValueOrDefault(t) : null;
            if (Nif.EsValido(r.Nif))
            {
                // Ventas: un NIF válido pero de otro cliente (facturas migradas del ERP con el NIF desplazado) toma el de la ficha del cliente de la factura.
                if (corregirValidos && ficha is not null && Nif.EsValido(ficha) && Nif.Normalizar(ficha) != Nif.Normalizar(r.Nif))
                    cambios.Add(new CambioNif(tabla, r.Id, campo, r.Nif, Nif.Normalizar(ficha), $"El NIF de la ficha del {quien} (el libro tenía el de otro)", referencia));
                continue;
            }
            // Un número de IVA de otro país (con su prefijo) no se toca: decide si la operación es intracomunitaria (303 y 349).
            if (r.Nif.Length > 2 && char.IsAsciiLetter(r.Nif[0]) && char.IsAsciiLetter(r.Nif[1]))
            {
                if (ficha is not null && Nif.Normalizar(ficha) != Nif.Normalizar(r.Nif))
                    dudosos.Add(new NifDudoso(tabla, r.Id, r.Nif, $"Número de IVA extranjero; la ficha del {quien} tiene {ficha}: no se toca", referencia));
                continue;
            }
            if (ficha is not null && Nif.EsValido(ficha))
            {
                var nuevo = Nif.Normalizar(ficha);
                if (nuevo != r.Nif)
                    cambios.Add(new CambioNif(tabla, r.Id, campo, r.Nif, nuevo,
                        Nif.CompletarLetra(r.Nif) == nuevo ? "Letra de control añadida" : $"El NIF de la ficha del {quien}", referencia));
            }
            else if (Nif.PaisEspanol(r.Pais) && Nif.CompletarLetra(r.Nif) is { } completo)
                cambios.Add(new CambioNif(tabla, r.Id, campo, r.Nif, completo, "Letra de control añadida", referencia));
        }
    }

    public static async Task AplicarAsync(ISesionDatos s)
    {
        var c = await CalcularAsync(s);
        foreach (var x in c.Cambios)
        {
            var clave = x.Tabla switch { "Terceros" => "IdTercero", "Facturas" => "IdFactura", "IVARepercutido" => "IdIVARepercutido", _ => "IdIVASoportado" };
            if (x.Campo == "IncluidoModelo347")
                await s.EjecutarAsync($"UPDATE [{x.Tabla}] SET IncluidoModelo347 = True WHERE {clave} = ?", x.Id);
            else
                await s.EjecutarAsync($"UPDATE [{x.Tabla}] SET [{x.Campo}] = ? WHERE {clave} = ?", x.Despues, x.Id);
        }
    }

    /// <summary>Hecha si ya no queda nada por cambiar.</summary>
    public static async Task<bool> HechaAsync(ISesionDatos s) => (await CalcularAsync(s)).Cambios.Count == 0;
}
