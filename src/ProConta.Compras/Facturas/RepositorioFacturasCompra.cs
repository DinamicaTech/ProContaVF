using System.Globalization;
using System.Text;
using ProConta.Compras.Reconocimiento;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Ficheros;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Lectura y escritura de FacturasCompra, DesglosesFacturaCompra y ConfiguracionReconocimientoFacturasCompra dentro de una
/// sesión. Es interno: el resto del programa usa <see cref="ServicioFacturasCompra"/>.
/// </summary>
internal static class RepositorioFacturasCompra
{
    /// <summary>Registro que ya tiene ese PDF (mismo MD5), si lo hay.</summary>
    public static Task<(int IdRegistro, string? Archivo)> BuscarPorMd5Async(ISesionDatos s, string md5) =>
        s.ConsultarPrimeroAsync(
            "SELECT TOP 1 IdRegistro, ArchivoOriginal, Archivo FROM FacturasCompra WHERE MD5 = ? ORDER BY IdRegistro",
            f => (f.Entero("IdRegistro"), RaicesFicheros.Completa(f.Texto("ArchivoOriginal") ?? f.Texto("Archivo")) is { Length: > 0 } a ? a : null), md5);

    /// <summary>Todos los MD5 registrados, en minúsculas (el ERP los guardaba igual).</summary>
    public static async Task<HashSet<string>> Md5RegistradosAsync(ISesionDatos s) =>
        (await s.ConsultarAsync("SELECT DISTINCT MD5 FROM FacturasCompra WHERE MD5 Is Not Null", f => f.Texto("MD5")!.Trim().ToLowerInvariant()))
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Inserta la cabecera y sus desgloses. Debe llamarse dentro de una transacción: comprueba el MD5 en la misma
    /// transacción y, si el PDF ya está, no inserta nada.
    /// </summary>
    public static async Task<Resultado<int>> InsertarAsync(ISesionDatos s, FacturaCompra f, DateTime ahora)
    {
        if (!s.EnTransaccion) throw new InvalidOperationException("La factura de compra se inserta dentro de una transacción.");
        var (idExistente, archivo) = await BuscarPorMd5Async(s, f.Md5);
        if (idExistente != 0)
            return Resultado<int>.Fallo(new Error("Compras.Duplicada", "Este PDF ya está registrado; no creo otra factura de compra.", f.Rotulo,
                $"Sus bytes son idénticos a los de la factura {idExistente}{(string.IsNullOrWhiteSpace(archivo) ? "" : $" ({archivo})")}.",
                "Si es otro documento, comprueba que el PDF sea el correcto."));

        // Una factura nueva trae la forma de pago y el producto del proveedor; sin producto, bienes (compras/pantallas 2026-11-06 13:36).
        f.IdFormaPago ??= await FormaPagoDefectoAsync(s, f);
        f.Producto ??= await ProductoDefectoAsync(s, f) ?? ProductoCompra.Bienes;
        // La operación, el producto y la ISP salen del tipo, en un solo sitio (compras/factura-compra/tipo-de-operacion 2026-12-09).
        f.AplicarTipo(f.Producto);
        await s.EjecutarAsync(
            "INSERT INTO FacturasCompra (Sociedad, Ejercicio, IdSociedadEjercicio, IdProveedor, CuentaContableProveedor, NIF, NombreProveedorAeat, " +
            "NumeroFactura, Fecha, Concepto, ImporteBI, ImporteIVA, ImporteTotal, PorcentajeRetencion, ImporteRetencion, InversionSujetoPasivo, " +
            "Divisa, ImporteTotalDivisa, TipoCambioAplicado, FechaTipoCambio, IdRegistroFacturaRectificada, ArchivoOriginal, Carpeta, NombreFichero, MD5, " +
            "Pagada, Exportada, Duplicada, FechaHoraRegistro, ConfianzaImportacion, RequiereRevisionImportacion, FuenteImportacion, LOGImportacion, Version, " +
            "TipoOperacion, TipoProducto, TipoRetencion, Suplido, ConceptoGasto, IdCentroCoste, CuentaFormaPago, NotasFactura, IdFormaPago, " +
            "ConceptoFactura, ConceptoAbreviado, OrigenDocumento, " + ColumnasTipo + ") " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            f.Ejercicio.IdSociedad, f.Ejercicio.Ejercicio.ToString(CultureInfo.InvariantCulture), f.Ejercicio.IdSociedadEjercicio, f.IdProveedor,
            Nulo(f.CuentaContableProveedor), Nulo(f.NifProveedor), Nulo(f.NombreProveedorAeat),
            Nulo(f.NumeroFactura), f.Fecha?.Date, Nulo(f.Concepto), f.BaseImponible, f.CuotaIva, f.ImporteTotal,
            f.PorcentajeRetencion is { } pr ? (float)pr : null, f.ImporteRetencion, f.InversionSujetoPasivo,
            f.Divisa, f.ImporteTotalDivisa, f.TipoCambioAplicado is { } tc ? (double)tc : null, f.FechaTipoCambio?.Date, f.IdRegistroFacturaRectificada,
            RaicesFicheros.ParaGuardar(f.RutaPdf), Nulo(f.Carpeta), f.NombreFichero, f.Md5,
            false, false, false, ahora, f.Confianza, f.RequiereRevision, f.Fuente, Nulo(f.Log), 0,
            (int)f.Operacion, f.Producto is { } p ? (int)p : null, f.ClaseRetencion is { } cr ? (byte)cr : null, f.Suplido,
            Nulo(f.CuentaGasto), f.IdCentroCoste, Nulo(f.CuentaFormaPago), Nulo(f.Notas), f.IdFormaPago,
            Recortar(Nulo(f.ConceptoFactura), 255), Recortar(Nulo(f.ConceptoAbreviado), 60), Recortar(Nulo(f.OrigenDocumento), 10),
            (byte)f.TipoFactura, f.IvaCobradoPorError, f.LlevaNuestroNif, f.EsActivo, f.IdActivo, Recortar(Nulo(f.NumeroDua), 40),
            f.BaseImportacion, f.CuotaImportacion, f.Aranceles, Recortar(Nulo(f.CuentaAranceles), 10));
        var id = await s.UltimoIdAsync();

        foreach (var d in f.Desgloses)
            await s.EjecutarAsync(
                "INSERT INTO DesglosesFacturaCompra (IdRegistro, Orden, TipoIVA, BaseImponible, CuotaIVA, Confianza, Evidencia) VALUES (?, ?, ?, ?, ?, ?, ?)",
                id, d.Orden, d.TipoIva, d.BaseImponible, d.CuotaIva, d.Confianza, Recortar(d.Evidencia, 255));
        return Resultado<int>.Correcto(id);
    }

    /// <summary>
    /// Guarda los datos editables de una factura sin contabilizar, con control de versión: si otro operador la cambió
    /// después de leerla, no se pisa. Los desgloses se sustituyen enteros. Debe llamarse dentro de una transacción.
    /// </summary>
    /// <remarks><paramref name="permitirExportada"/>: al re-exportar, los cambios se guardan en la misma transacción que el asiento nuevo.</remarks>
    public static async Task<Resultado<int>> ActualizarAsync(ISesionDatos s, FacturaCompra f, bool permitirExportada = false)
    {
        if (!s.EnTransaccion) throw new InvalidOperationException("La factura de compra se guarda dentro de una transacción.");
        var estado = await s.ConsultarPrimeroAsync("SELECT Exportada, Version FROM FacturasCompra WHERE IdRegistro = ?",
            r => (Existe: true, Exportada: r.Logico("Exportada"), Version: r.EnteroNulo("Version") ?? 0), f.IdRegistro);
        if (!estado.Existe)
            return Resultado<int>.Fallo(new Error("Compras.NoExiste", "La factura de compra ya no existe.", f.Rotulo, "Otro operador la ha borrado.", "Actualiza la lista."));
        // Una contabilizada se guarda sin re-exportar solo si el cambio no toca el asiento (notas, forma de pago).
        if (estado.Exportada && !permitirExportada && await CargarAsync(s, f.IdRegistro) is { } guardada && FacturaCompra.AfectaAlAsiento(guardada, f))
            return Resultado<int>.Fallo(new Error("Compras.Contabilizada", "Este cambio afecta al asiento de la factura, que ya está contabilizada.", f.Rotulo, null,
                "Usa «Guardar y re-exportar», que actualiza el asiento (o hace contra-asiento si es de un trimestre cerrado)."));
        if (estado.Version != f.Version)
            return Resultado<int>.Fallo(new Error("Compras.Concurrencia", "Otro operador ha cambiado esta factura mientras la tenías abierta.", f.Rotulo,
                "Tus cambios no se han guardado para no pisar los suyos.", "Actualiza la lista y vuelve a hacer tus cambios."));

        var nueva = f.Version + 1;
        f.AplicarTipo(f.Producto);
        await s.EjecutarAsync(
            "UPDATE FacturasCompra SET IdProveedor = ?, CuentaContableProveedor = ?, NIF = ?, NumeroFactura = ?, Fecha = ?, Concepto = ?, " +
            "ImporteBI = ?, ImporteIVA = ?, ImporteTotal = ?, PorcentajeRetencion = ?, ImporteRetencion = ?, InversionSujetoPasivo = ?, " +
            "Divisa = ?, ImporteTotalDivisa = ?, TipoCambioAplicado = ?, FechaTipoCambio = ?, IdRegistroFacturaRectificada = ?, " +
            "TipoOperacion = ?, TipoProducto = ?, TipoRetencion = ?, Suplido = ?, ConceptoGasto = ?, IdCentroCoste = ?, CuentaFormaPago = ?, IdFormaPago = ?, " +
            "NotasFactura = ?, ConceptoFactura = ?, ConceptoAbreviado = ?, RequiereRevisionImportacion = ?, ConfianzaImportacion = ?, FuenteImportacion = ?, LOGImportacion = ?, " +
            "TipoFactura = ?, IvaCobradoPorError = ?, LlevaNuestroNif = ?, EsActivo = ?, IdActivo = ?, NumeroDua = ?, BaseImportacion = ?, CuotaImportacion = ?, Aranceles = ?, CuentaAranceles = ?, " +
            "Version = ? WHERE IdRegistro = ? AND Version = ?",
            f.IdProveedor, Nulo(f.CuentaContableProveedor), Nulo(f.NifProveedor), Nulo(f.NumeroFactura), f.Fecha?.Date, Nulo(f.Concepto),
            f.BaseImponible, f.CuotaIva, f.ImporteTotal, f.PorcentajeRetencion is { } pr ? (float)pr : null, f.ImporteRetencion, f.InversionSujetoPasivo,
            f.Divisa, f.ImporteTotalDivisa, f.TipoCambioAplicado is { } tc ? (double)tc : null, f.FechaTipoCambio?.Date, f.IdRegistroFacturaRectificada,
            (int)f.Operacion, f.Producto is { } p ? (int)p : null, f.ClaseRetencion is { } cr ? (byte)cr : null, f.Suplido,
            Nulo(f.CuentaGasto), f.IdCentroCoste, Nulo(f.CuentaFormaPago), f.IdFormaPago, Nulo(f.Notas), Recortar(Nulo(f.ConceptoFactura), 255), Recortar(Nulo(f.ConceptoAbreviado), 60), f.RequiereRevision, f.Confianza, Nulo(f.Fuente), Nulo(f.Log),
            (byte)f.TipoFactura, f.IvaCobradoPorError, f.LlevaNuestroNif, f.EsActivo, f.IdActivo, Recortar(Nulo(f.NumeroDua), 40),
            f.BaseImportacion, f.CuotaImportacion, f.Aranceles, Recortar(Nulo(f.CuentaAranceles), 10),
            nueva, f.IdRegistro, f.Version);
        // Las del ERP no traían el ejercicio: se graba el resuelto al cargarlas.
        if (f.Ejercicio.IdSociedadEjercicio > 0)
            await s.EjecutarAsync("UPDATE FacturasCompra SET IdSociedadEjercicio = ? WHERE IdRegistro = ? AND IdSociedadEjercicio Is Null", f.Ejercicio.IdSociedadEjercicio, f.IdRegistro);
        // La forma de pago elegida pasa a ser la del proveedor por defecto (compras/pantallas 2026-11-06).
        if (f.IdFormaPago is { } fp && f.IdProveedor is { } prov)
            await s.EjecutarAsync("UPDATE CuentasProveedoresSociedad SET IdFormaPagoDefecto = ? WHERE IdProveedor = ? AND IdSociedad = ?", fp, prov, f.Ejercicio.IdSociedad);
        // Igual el producto (compras/pantallas 2026-11-06 13:36).
        if (f.Producto is { } producto && f.IdProveedor is { } prov2)
            await s.EjecutarAsync("UPDATE CuentasProveedoresSociedad SET TipoProductoDefecto = ? WHERE IdProveedor = ? AND IdSociedad = ?", (byte)producto, prov2, f.Ejercicio.IdSociedad);
        // Y la cuenta de gasto (por su identidad) y el centro de coste (compras/pantallas 2026-11-06 17:02).
        if (f.IdProveedor is { } prov3)
        {
            if (Nulo(f.CuentaGasto) is { } gasto && await s.EscalarAsync("SELECT IdIdentidadContable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?",
                    f.Ejercicio.IdSociedadEjercicio, gasto) is { } identidad and not DBNull)
                await s.EjecutarAsync("UPDATE CuentasProveedoresSociedad SET IdIdentidadGastoDefecto = ? WHERE IdProveedor = ? AND IdSociedad = ?",
                    Convert.ToInt32(identidad, CultureInfo.InvariantCulture), prov3, f.Ejercicio.IdSociedad);
            if (f.IdCentroCoste is { } centro)
                await s.EjecutarAsync("UPDATE CuentasProveedoresSociedad SET IdCentroCosteDefecto = ? WHERE IdProveedor = ? AND IdSociedad = ?", centro, prov3, f.Ejercicio.IdSociedad);
            // Sin concepto leído, el abreviado escrito a mano pasa a ser el del proveedor (propietario 2026-11-07 19:21).
            if (Nulo(f.ConceptoFactura) is null && Nulo(f.ConceptoAbreviado) is { } abreviado)
                await s.EjecutarAsync("UPDATE CuentasProveedoresSociedad SET ConceptoAbreviadoDefecto = ? WHERE IdProveedor = ? AND IdSociedad = ?",
                    Recortar(abreviado.Trim(), 60), prov3, f.Ejercicio.IdSociedad);
        }
        await s.EjecutarAsync("DELETE FROM DesglosesFacturaCompra WHERE IdRegistro = ?", f.IdRegistro);
        foreach (var d in f.Desgloses)
            await s.EjecutarAsync(
                "INSERT INTO DesglosesFacturaCompra (IdRegistro, Orden, TipoIVA, BaseImponible, CuotaIVA, Confianza, Evidencia) VALUES (?, ?, ?, ?, ?, ?, ?)",
                f.IdRegistro, d.Orden, d.TipoIva, d.BaseImponible, d.CuotaIva, d.Confianza, Recortar(d.Evidencia, 255));
        return Resultado<int>.Correcto(nueva);
    }

    /// <summary>
    /// Asiento de una factura contabilizada en el ERP (compras/pantallas 2026-11-05 20:29). ASIAPU no es el IdAsiento: el
    /// enlace es el apunte del proveedor con el número de la factura. Entre los asientos que lo llevan, el de la factura es el
    /// que tiene Documento (la ruta del PDF, que el pago no lleva) o, en los importados de ContaSol, que no lo rellenan, el que
    /// tiene registro en el libro de IVA soportado (contabilidad/mayor 2026-12-12: CONRAD 9789882199 perdió su enlace al
    /// reimportar ContaSol y la ficha no lo encontraba).
    /// </summary>
    public static async Task<AsientoFactura?> AsientoErpAsync(ISesionDatos s, int idSociedadEjercicio, string numeroFactura, string cuentaProveedor)
    {
        var candidatos = await s.ConsultarAsync(
            "SELECT a.IdAsiento, a.FechaContable, a.Descripcion, ap.Documento FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento " +
            "WHERE a.IdSociedadEjercicio = ? AND ap.NumeroDocumento = ? AND ap.CuentaContable = ? ORDER BY a.IdAsiento",
            r => (Id: r.Entero("IdAsiento"), Fecha: r.FechaNula("FechaContable"), Descripcion: r.Texto("Descripcion") ?? "", ConRuta: !string.IsNullOrWhiteSpace(r.Texto("Documento"))),
            idSociedadEjercicio, numeroFactura, cuentaProveedor);
        if (candidatos.Count == 0) return null;
        var elegido = candidatos.FirstOrDefault(c => c.ConRuta);
        if (elegido.Id == 0)
            foreach (var c in candidatos.DistinctBy(c => c.Id))
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM IVASoportado WHERE IdAsiento = ?", c.Id), CultureInfo.InvariantCulture) > 0) { elegido = c; break; }
        if (elegido.Id == 0) return null;
        return await AsientoAsync(s, idSociedadEjercicio, elegido.Id, elegido.Fecha, elegido.Descripcion);
    }

    /// <summary>Asiento exportado por ProContaVF (FacturasCompra.IdAsientoContable).</summary>
    public static async Task<AsientoFactura?> AsientoPorIdAsync(ISesionDatos s, int idSociedadEjercicio, int idAsiento)
    {
        var cabecera = await s.ConsultarPrimeroAsync("SELECT IdAsiento, FechaContable, Descripcion FROM Asientos WHERE IdAsiento = ?",
            r => (Id: r.Entero("IdAsiento"), Fecha: r.FechaNula("FechaContable"), Descripcion: r.Texto("Descripcion") ?? ""), idAsiento);
        return cabecera.Id == 0 ? null : await AsientoAsync(s, idSociedadEjercicio, cabecera.Id, cabecera.Fecha, cabecera.Descripcion);
    }

    private static async Task<AsientoFactura> AsientoAsync(ISesionDatos s, int idSociedadEjercicio, int idAsiento, DateTime? fechaContable, string descripcion)
    {
        var cabecera = (Id: idAsiento, Fecha: fechaContable, Descripcion: descripcion);
        // Sin parámetros en el ON: Access los recibe en otro orden y devolvía los apuntes de otro asiento.
        var leidos = await s.ConsultarAsync(
            "SELECT Orden, CuentaContable, ImporteDebe, ImporteHaber, Descripcion FROM Apuntes WHERE IdAsiento = ? ORDER BY Orden",
            r => (Cuenta: r.Texto("CuentaContable")?.Trim() ?? "", Debe: r.DecimalNulo("ImporteDebe") ?? 0m, Haber: r.DecimalNulo("ImporteHaber") ?? 0m,
                Descripcion: r.Texto("Descripcion")?.Trim()),
            cabecera.Id);
        var nombres = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var cuenta in leidos.Select(x => x.Cuenta).Where(x => x.Length > 0).Distinct())
            nombres[cuenta] = (await s.EscalarAsync("SELECT TOP 1 Nombre FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?",
                idSociedadEjercicio, cuenta) as string)?.Trim();
        var apuntes = leidos.Select(x => new ApunteFactura(x.Cuenta, nombres.GetValueOrDefault(x.Cuenta), x.Debe, x.Haber, x.Descripcion)).ToList();
        // Antes de 1901 es la fecha vacía del ERP.
        var fecha = cabecera.Fecha is { Year: > 1900 } f ? f : (DateTime?)null;
        return new AsientoFactura(cabecera.Id, fecha, cabecera.Descripcion, apuntes);
    }

    /// <summary>
    /// La factura pasa a otro PDF (la primera parte al separar facturas): sus datos y su reconocimiento se sustituyen por los
    /// de la nueva lectura, con el mismo control de versión que al guardar. Debe llamarse dentro de una transacción.
    /// </summary>
    public static async Task<Resultado<int>> ReemplazarPdfAsync(ISesionDatos s, FacturaCompra f)
    {
        var r = await ActualizarAsync(s, f);
        if (!r.EsCorrecto) return r;
        await s.EjecutarAsync(
            "UPDATE FacturasCompra SET MD5 = ?, NombreFichero = ?, ConfianzaImportacion = ?, FuenteImportacion = ?, LOGImportacion = ? WHERE IdRegistro = ?",
            f.Md5, f.NombreFichero, f.Confianza, f.Fuente, Nulo(f.Log), f.IdRegistro);
        return r;
    }

    /// <summary>
    /// Facturas de compra del ejercicio de la empresa para la lista de la pantalla, con el nombre del proveedor. Las del ERP
    /// sin IdSociedadEjercicio se reconocen por su sociedad y su año.
    /// </summary>
    public static Task<IReadOnlyList<FilaFacturaCompra>> ListarAsync(ISesionDatos s, ContextoSociedadEjercicio ctx) => ListarAsync(s, ctx, null, null);

    /// <summary>
    /// Como <see cref="ListarAsync(ISesionDatos, ContextoSociedadEjercicio)"/>, pero solo las de unos proveedores (o, sin proveedor
    /// grabado, las de su NIF): la pestaña Compras de la ficha del tercero (terceros/pantallas 2026-12-01).
    /// </summary>
    public static async Task<IReadOnlyList<FilaFacturaCompra>> ListarAsync(ISesionDatos s, ContextoSociedadEjercicio ctx, IReadOnlyList<int>? idsProveedor, string? nif)
    {
        var filtro = "";
        var parametros = new List<object?> { ctx.IdSociedadEjercicio, ctx.IdSociedad, ctx.Ejercicio.ToString(CultureInfo.InvariantCulture) };
        if (idsProveedor is not null)
        {
            var ids = idsProveedor.Count == 0 ? "0" : string.Join(", ", idsProveedor.Select(i => i.ToString(CultureInfo.InvariantCulture)));
            filtro = string.IsNullOrWhiteSpace(nif) ? $" AND fc.IdProveedor IN ({ids})" : $" AND (fc.IdProveedor IN ({ids}) OR (fc.IdProveedor Is Null AND fc.NIF = ?))";
            if (!string.IsNullOrWhiteSpace(nif)) parametros.Add(nif.Trim());
        }
        var filas = await s.ConsultarAsync(
            "SELECT fc.IdRegistro, fc.IdProveedor, fc.NIF, fc.NumeroFactura, fc.Fecha, fc.ImporteBI, fc.ImporteIVA, fc.ImporteTotal, fc.ImporteRetencion, " +
            "fc.PorcentajeRetencion, fc.Suplido, fc.InversionSujetoPasivo, fc.TipoOperacion, fc.TipoProducto, fc.TipoFactura, fc.CuotaImportacion, fc.Aranceles, fc.EsActivo, fc.IdActivo, fc.Divisa, fc.IdRegistroFacturaRectificada, fc.Exportada, " +
            "fc.Duplicada, fc.DuplicadaRevisada, fc.ArchivoOriginal, fc.Archivo, fc.Carpeta, fc.ConceptoGasto, fc.IdCentroCoste, fc.ConceptoAbreviado, fc.ConfianzaImportacion, " +
            "fc.RequiereRevisionImportacion, fc.FechaHoraRegistro, fc.ASIAPU, fc.IdAsientoContable, fc.LOGImportacion, fc.Version, fc.OrigenDocumento, fc.FechaHoraExportacion, t.Nombre AS NombreTercero, t.RazonSocial, t.NombreComercial, fc.NombreProveedorAeat " +
            "FROM (FacturasCompra AS fc LEFT JOIN Proveedores AS p ON fc.IdProveedor = p.IdProveedor) LEFT JOIN Terceros AS t ON p.IdTercero = t.IdTercero " +
            "WHERE (fc.IdSociedadEjercicio = ? OR (fc.IdSociedadEjercicio Is Null AND fc.Sociedad = ? AND fc.Ejercicio = ?))" + filtro,
            r => new FilaFacturaCompra
            {
                IdRegistro = r.Entero("IdRegistro"),
                IdProveedor = r.EnteroNulo("IdProveedor"),
                Proveedor = Primero(r.Texto("NombreComercial"), r.Texto("RazonSocial"), r.Texto("NombreTercero"), r.Texto("NombreProveedorAeat")),
                Nif = r.Texto("NIF")?.Trim(),
                NumeroFactura = r.Texto("NumeroFactura")?.Trim() ?? "",
                Fecha = r.FechaNula("Fecha"),
                BaseImponible = r.DecimalNulo("ImporteBI"),
                CuotaIva = r.DecimalNulo("ImporteIVA"),
                ImporteTotal = r.DecimalNulo("ImporteTotal"),
                ImporteRetencion = r.DecimalNulo("ImporteRetencion"),
                TieneRetencion = (r.DecimalNulo("ImporteRetencion") ?? 0m) != 0m || (!r.EsNulo("PorcentajeRetencion") && r.Doble("PorcentajeRetencion") != 0d),
                Suplido = r.DecimalNulo("Suplido"),
                InversionSujetoPasivo = r.Logico("InversionSujetoPasivo"),
                Operacion = r.EnteroNulo("TipoOperacion") is int op && Enum.IsDefined((OperacionCompra)op) ? (OperacionCompra)op : OperacionCompra.Nacional,
                TipoFactura = r.EnteroNulo("TipoFactura") is int tf && Enum.IsDefined((TipoFacturaCompra)tf) ? (TipoFacturaCompra)tf
                    : TiposFacturaCompra.DesdeCampos(r.EnteroNulo("TipoOperacion") is int op2 && Enum.IsDefined((OperacionCompra)op2) ? (OperacionCompra)op2 : OperacionCompra.Nacional,
                        r.EnteroNulo("TipoProducto") is int tp && Enum.IsDefined((ProductoCompra)tp) ? (ProductoCompra)tp : null, r.Logico("InversionSujetoPasivo")),
                CuotaImportacion = r.DecimalNulo("CuotaImportacion"),
                Aranceles = r.DecimalNulo("Aranceles"),
                EsActivo = !r.EsNulo("EsActivo") && r.Logico("EsActivo"),
                IdActivo = r.EnteroNulo("IdActivo"),
                Divisa = r.Texto("Divisa")?.Trim() is { Length: 3 } d ? d : "EUR",
                IdRegistroFacturaRectificada = r.EnteroNulo("IdRegistroFacturaRectificada"),
                Contabilizada = r.Logico("Exportada"),
                Duplicada = r.Logico("Duplicada"),
                DuplicadaRevisada = !r.EsNulo("DuplicadaRevisada") && r.Logico("DuplicadaRevisada"),
                RutaPdf = RaicesFicheros.Completa(r.Texto("ArchivoOriginal") ?? r.Texto("Archivo")),
                RutasGuardadas = Rutas(r),
                Carpeta = r.Texto("Carpeta")?.Trim() ?? "",
                CuentaGasto = r.Texto("ConceptoGasto")?.Trim(),
                IdCentroCoste = r.EnteroNulo("IdCentroCoste"),
                ConceptoAbreviado = r.Texto("ConceptoAbreviado")?.Trim(),
                Confianza = r.DecimalNulo("ConfianzaImportacion"),
                RequiereRevision = !r.EsNulo("RequiereRevisionImportacion") && r.Logico("RequiereRevisionImportacion"),
                FechaHoraRegistro = r.FechaNula("FechaHoraRegistro"),
                // Solo el asiento de ProContaVF: ASIAPU es el número de ContaSol y se confundía con otro asiento (contabilidad/mayor 2026-12-12).
                Asiento = r.Logico("Exportada") ? r.EnteroNulo("IdAsientoContable") : null,
                ConfianzaMinima = ConfianzaMinima(r.Texto("LOGImportacion")),
                Version = r.EnteroNulo("Version") ?? 0,
                OrigenDocumento = r.Texto("OrigenDocumento")?.Trim(),
                FechaHoraExportacion = r.FechaNula("FechaHoraExportacion")
            },
            parametros.ToArray());
        return filas;
    }

    /// <summary>
    /// Facturas de compra de la empresa de todos los ejercicios, con lo justo para buscar duplicadas (compras/factura-compra
    /// 2026-12-12). Con <paramref name="idProveedor"/> o <paramref name="nif"/>, solo las de ese proveedor o ese NIF (el filtro fino
    /// lo hace <see cref="ValidacionesCompra.Duplicadas(FacturaParaDuplicados, IEnumerable{FacturaParaDuplicados})"/>).
    /// </summary>
    public static async Task<IReadOnlyList<FacturaParaDuplicados>> ParaDuplicadosAsync(ISesionDatos s, string idSociedad, int? idProveedor = null, string? nif = null)
    {
        var parametros = new List<object?> { idSociedad, idSociedad };
        var filtro = "";
        var condiciones = new List<string>();
        if (idProveedor is int id) { condiciones.Add("fc.IdProveedor = ?"); parametros.Add(id); }
        if (!string.IsNullOrWhiteSpace(nif))
        {
            var compacto = new string(nif.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
            condiciones.Add("fc.NIF = ?"); parametros.Add(nif.Trim());
            if (compacto.Length > 0 && compacto != nif.Trim()) { condiciones.Add("fc.NIF = ?"); parametros.Add(compacto); }
        }
        if (condiciones.Count > 0) filtro = " AND (" + string.Join(" OR ", condiciones) + ")";
        return await s.ConsultarAsync(
            "SELECT fc.IdRegistro, fc.IdProveedor, fc.NIF, fc.NumeroFactura, fc.Fecha, fc.ImporteTotal, fc.Exportada, fc.Duplicada, fc.DuplicadaRevisada, fc.Ejercicio, se.Ejercicio AS AnioEjercicio " +
            "FROM FacturasCompra AS fc LEFT JOIN SociedadesEjercicios AS se ON fc.IdSociedadEjercicio = se.IdSociedadEjercicio " +
            "WHERE (se.IdSociedad = ? OR (fc.IdSociedadEjercicio Is Null AND fc.Sociedad = ?))" + filtro,
            r => new FacturaParaDuplicados(r.Entero("IdRegistro"), r.EnteroNulo("IdProveedor"), r.Texto("NIF")?.Trim(), r.Texto("NumeroFactura")?.Trim() ?? "",
                r.FechaNula("Fecha"), r.DecimalNulo("ImporteTotal"),
                int.TryParse(r.Texto("AnioEjercicio") ?? r.Texto("Ejercicio"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var e) ? e : 0,
                r.Logico("Exportada"), !r.EsNulo("Duplicada") && r.Logico("Duplicada"), !r.EsNulo("DuplicadaRevisada") && r.Logico("DuplicadaRevisada")),
            parametros.ToArray());
    }

    /// <summary>
    /// Proveedores de la empresa con su tercero, su nombre y su forma de pago por defecto, para buscar por NIF, abrir la
    /// ficha y proponer la forma de pago.
    /// </summary>
    public static async Task<IReadOnlyList<ProveedorFicha>> ProveedoresFichaAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync(
            "SELECT p.IdProveedor, p.IdTercero, t.NIF, t.Nombre, t.RazonSocial, t.NombreComercial, cps.IdFormaPagoDefecto, cps.TipoProductoDefecto, cps.ConceptoAbreviadoDefecto, p.EstadoVies, p.ClaseConfirmada, t.ZonaFiscal FROM (CuentasProveedoresSociedad AS cps " +
            "INNER JOIN Proveedores AS p ON cps.IdProveedor = p.IdProveedor) INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero WHERE cps.IdSociedad = ?",
            r => new ProveedorFicha(r.Entero("IdProveedor"), r.Entero("IdTercero"), r.Texto("NIF")?.Trim() ?? "",
                Primero(r.Texto("NombreComercial"), r.Texto("RazonSocial"), r.Texto("Nombre")),
                r.EnteroNulo("IdFormaPagoDefecto") is int fp ? (byte)fp : null,
                r.EnteroNulo("TipoProductoDefecto") is int tp && Enum.IsDefined((ProductoCompra)tp) ? (ProductoCompra)tp : null,
                Nulo(r.Texto("ConceptoAbreviadoDefecto")), Nulo(r.Texto("RazonSocial")) ?? Nulo(r.Texto("Nombre")), Nulo(r.Texto("NombreComercial")), Nulo(r.Texto("EstadoVies")))
                { ClaseConfirmada = !r.EsNulo("ClaseConfirmada") && r.Logico("ClaseConfirmada"), ZonaFiscal = Nucleo.Identificacion.ZonasFiscales.Desde(r.Texto("ZonaFiscal")) }, idSociedad);
        // Un proveedor puede tener varias cuentas en la empresa: uno por proveedor, con la forma de pago que tenga alguna.
        return filas.GroupBy(p => p.IdProveedor)
            .Select(g => g.First() with
            {
                IdFormaPagoDefecto = g.Select(p => p.IdFormaPagoDefecto).FirstOrDefault(x => x is not null),
                ProductoDefecto = g.Select(p => p.ProductoDefecto).FirstOrDefault(x => x is not null),
                ConceptoAbreviadoDefecto = g.Select(p => p.ConceptoAbreviadoDefecto).FirstOrDefault(x => x is not null)
            }).ToList();
    }

    /// <summary>La confianza más baja de NIF, número, fecha e importes según el log del reconocimiento; null sin log.</summary>
    internal static decimal? ConfianzaMinima(string? log)
    {
        var c = ConfianzaCampos.DesdeLog(log);
        var valores = new[] { c.Nif, c.Numero, c.Fecha, c.Importes }.Where(v => v is not null).Select(v => v!.Value).ToList();
        return valores.Count == 0 ? null : valores.Min();
    }

    /// <summary>Rutas del PDF guardadas en la fila (ArchivoOriginal y Archivo), sin vacías ni repetidas.</summary>
    private static IReadOnlyList<string> Rutas(IFilaDatos r) =>
        new[] { r.Texto("ArchivoOriginal")?.Trim(), r.Texto("Archivo")?.Trim() }
            .Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static string Primero(params string?[] textos) => textos.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))?.Trim() ?? "";

    /// <summary>La forma de pago por defecto del proveedor en la empresa, para una factura nueva suya.</summary>
    private static async Task<byte?> FormaPagoDefectoAsync(ISesionDatos s, FacturaCompra f)
    {
        if (f.IdProveedor is not { } prov) return null;
        var v = await s.EscalarAsync("SELECT TOP 1 IdFormaPagoDefecto FROM CuentasProveedoresSociedad WHERE IdProveedor = ? AND IdSociedad = ? AND IdFormaPagoDefecto Is Not Null",
            prov, f.Ejercicio.IdSociedad);
        return v is null or DBNull ? null : Convert.ToByte(v, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Cuenta de gasto (código en el ejercicio de la factura) y centro de coste por defecto del proveedor en la empresa. La
    /// cuenta que no existe en el ejercicio o no admite apuntes, y el centro inactivo o no imputable, no se proponen.
    /// </summary>
    public static async Task<(string? Cuenta, int? IdCentroCoste)> ImputacionDefectoAsync(ISesionDatos s, ContextoSociedadEjercicio ctx, int? idProveedor)
    {
        if (idProveedor is not { } prov) return (null, null);
        var filas = await s.ConsultarAsync("SELECT IdIdentidadGastoDefecto, IdCentroCosteDefecto FROM CuentasProveedoresSociedad WHERE IdProveedor = ? AND IdSociedad = ?",
            r => (Identidad: r.EnteroNulo("IdIdentidadGastoDefecto"), Centro: r.EnteroNulo("IdCentroCosteDefecto")), prov, ctx.IdSociedad);
        string? cuenta = null;
        if (filas.Select(f => f.Identidad).FirstOrDefault(x => x is not null) is int identidad)
            cuenta = await s.ConsultarPrimeroAsync("SELECT Codigo FROM CuentasContables WHERE IdSociedadEjercicio = ? AND IdIdentidadContable = ? AND EsImputable = True",
                r => r.Texto("Codigo")?.Trim(), ctx.IdSociedadEjercicio, identidad);
        int? centro = filas.Select(f => f.Centro).FirstOrDefault(x => x is not null) is int c && await CentroImputableAsync(s, ctx.IdSociedad, c) ? c : null;
        return (cuenta, centro);
    }

    /// <summary>Concepto abreviado por defecto del proveedor en la empresa, o null.</summary>
    public static async Task<string?> ConceptoAbreviadoDefectoAsync(ISesionDatos s, string idSociedad, int? idProveedor)
    {
        if (idProveedor is not { } prov) return null;
        var v = await s.EscalarAsync("SELECT TOP 1 ConceptoAbreviadoDefecto FROM CuentasProveedoresSociedad WHERE IdProveedor = ? AND IdSociedad = ? AND ConceptoAbreviadoDefecto Is Not Null",
            prov, idSociedad);
        return v is string t && t.Trim().Length > 0 ? t.Trim() : null;
    }

    /// <summary>Centro de coste por defecto de una subcuenta del ejercicio (CuentasContables.IdCentroCostePredeterminado), si es imputable.</summary>
    public static async Task<int?> CentroDeCuentaAsync(ISesionDatos s, ContextoSociedadEjercicio ctx, string cuenta)
    {
        var v = await s.EscalarAsync("SELECT IdCentroCostePredeterminado FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", ctx.IdSociedadEjercicio, cuenta);
        if (v is null or DBNull) return null;
        var c = Convert.ToInt32(v, CultureInfo.InvariantCulture);
        return await CentroImputableAsync(s, ctx.IdSociedad, c) ? c : null;
    }

    /// <summary>El centro es de la empresa, está activo y admite apuntes.</summary>
    public static async Task<bool> CentroImputableAsync(ISesionDatos s, string idSociedad, int idCentroCoste)
    {
        var c = await s.ConsultarPrimeroAsync("SELECT IdSociedad, EstaActivo, EsImputable FROM CentrosCoste WHERE IdCentroCoste = ?",
            r => (Sociedad: r.Texto("IdSociedad")?.Trim(), Activo: r.Logico("EstaActivo"), Imputable: r.Logico("EsImputable")), idCentroCoste);
        return c.Sociedad == idSociedad && c.Activo && c.Imputable;
    }

    /// <summary>El producto por defecto del proveedor en la empresa, para una factura nueva suya.</summary>
    private static async Task<ProductoCompra?> ProductoDefectoAsync(ISesionDatos s, FacturaCompra f)
    {
        if (f.IdProveedor is not { } prov) return null;
        var v = await s.EscalarAsync("SELECT TOP 1 TipoProductoDefecto FROM CuentasProveedoresSociedad WHERE IdProveedor = ? AND IdSociedad = ? AND TipoProductoDefecto Is Not Null",
            prov, f.Ejercicio.IdSociedad);
        return v is null or DBNull || !Enum.IsDefined((ProductoCompra)Convert.ToInt32(v, CultureInfo.InvariantCulture)) ? null : (ProductoCompra)Convert.ToInt32(v, CultureInfo.InvariantCulture);
    }

    /// <summary>Tipo de la última factura del proveedor (por fecha), sin contar <paramref name="excluir"/>: entra en la propuesta del tipo.</summary>
    public static async Task<TipoFacturaCompra?> UltimoTipoAsync(ISesionDatos s, int idProveedor, int excluir = 0)
    {
        var v = await s.EscalarAsync("SELECT TOP 1 TipoFactura FROM FacturasCompra WHERE IdProveedor = ? AND IdRegistro <> ? AND TipoFactura Is Not Null " +
            "ORDER BY Fecha DESC, IdRegistro DESC", idProveedor, excluir);
        return v is null or DBNull || !Enum.IsDefined((TipoFacturaCompra)Convert.ToByte(v, CultureInfo.InvariantCulture)) ? null : (TipoFacturaCompra)Convert.ToByte(v, CultureInfo.InvariantCulture);
    }

    public static async Task<FacturaCompra?> CargarAsync(ISesionDatos s, int idRegistro)
    {
        var respaldo = await EjercicioDeRegistroAsync(s, idRegistro);
        var f = await s.ConsultarPrimeroAsync(
            "SELECT fc.*, se.IdSociedad AS SociedadEjercicio, se.Ejercicio AS AnioEjercicio FROM FacturasCompra AS fc " +
            "LEFT JOIN SociedadesEjercicios AS se ON fc.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE fc.IdRegistro = ?", r => Mapear(r, respaldo), idRegistro);
        if (f is null) return null;
        f.IdProveedor ??= await ProveedorDeErpAsync(s, f);
        f.Desgloses.AddRange(await s.ConsultarAsync(
            "SELECT Orden, TipoIVA, BaseImponible, CuotaIVA, Confianza, Evidencia FROM DesglosesFacturaCompra WHERE IdRegistro = ? ORDER BY Orden",
            r => new DesgloseFacturaCompra((short)r.Entero("Orden"), r.Decimal("TipoIVA"), r.Decimal("BaseImponible"), r.Decimal("CuotaIVA"),
                r.DecimalNulo("Confianza"), r.Texto("Evidencia")), idRegistro));
        return f;
    }

    /// <summary>
    /// Carpeta a la que se mueve un PDF de la carpeta raíz (compras 2026-11-07): la que el proveedor ya usa (la de su última
    /// factura en la empresa); si no tiene, su nombre comercial y, sin él, la razón social. Sin caracteres no válidos.
    /// </summary>
    public static async Task<string?> CarpetaProveedorAsync(ISesionDatos s, string idSociedad, int idProveedor)
    {
        var usada = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 Carpeta FROM FacturasCompra WHERE IdProveedor = ? AND Sociedad = ? AND Carpeta Is Not Null AND Carpeta <> '' ORDER BY IdRegistro DESC",
            r => r.Texto("Carpeta")?.Trim(), idProveedor, idSociedad);
        if (NombreCarpeta(usada) is { } carpeta) return carpeta;
        var t = await s.ConsultarPrimeroAsync(
            "SELECT t.NombreComercial, t.RazonSocial, t.Nombre FROM Proveedores AS p INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero WHERE p.IdProveedor = ?",
            r => (Comercial: r.Texto("NombreComercial"), Razon: r.Texto("RazonSocial"), Nombre: r.Texto("Nombre")), idProveedor);
        return NombreCarpeta(t.Comercial) ?? NombreCarpeta(t.Razon) ?? NombreCarpeta(t.Nombre);
    }

    /// <summary>Nombre válido de carpeta: sin caracteres prohibidos ni puntos o espacios al final; null si queda vacío o es «Proveedores».</summary>
    internal static string? NombreCarpeta(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return null;
        var limpio = new string(nombre.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) || "<>:\"/\\|?*".Contains(c) ? ' ' : c).ToArray());
        limpio = string.Join(' ', limpio.Split(' ', StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ' ');
        return limpio.Length == 0 || limpio.Equals("Proveedores", StringComparison.OrdinalIgnoreCase) ? null : limpio;
    }

    /// <summary>Nueva ubicación del PDF, sin tocar la versión (no es un cambio del operador).</summary>
    public static Task ReubicarPdfAsync(ISesionDatos s, int idRegistro, string ruta, string carpeta) =>
        s.EjecutarAsync("UPDATE FacturasCompra SET ArchivoOriginal = ?, Carpeta = ?, NombreFichero = ? WHERE IdRegistro = ?",
            RaicesFicheros.ParaGuardar(ruta), Recortar(carpeta, 255), Recortar(Path.GetFileName(ruta), 255), idRegistro);

    /// <summary>
    /// IdSociedadEjercicio de una sociedad y un año. Las facturas del ERP no lo tienen grabado (solo Sociedad y Ejercicio).
    /// </summary>
    public static async Task<int?> IdEjercicioAsync(ISesionDatos s, string? idSociedad, int ejercicio)
    {
        if (string.IsNullOrWhiteSpace(idSociedad) || ejercicio == 0) return null;
        var v = await s.EscalarAsync("SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ? AND Ejercicio = ?",
            idSociedad.Trim(), ejercicio.ToString(CultureInfo.InvariantCulture));
        return v is null or DBNull ? null : Convert.ToInt32(v, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Proveedor de una factura del ERP sin IdProveedor grabado: el de su cuenta (CuentaContableProveedor en el ejercicio,
    /// por su identidad contable en CuentasProveedoresSociedad) o, si no, el único proveedor de la empresa con su NIF.
    /// </summary>
    internal static async Task<int?> ProveedorDeErpAsync(ISesionDatos s, FacturaCompra f)
    {
        if (Nulo(f.CuentaContableProveedor) is { } cuenta && f.Ejercicio.IdSociedadEjercicio > 0)
        {
            var porCuenta = await s.ConsultarAsync(
                "SELECT DISTINCT cps.IdProveedor FROM CuentasProveedoresSociedad AS cps INNER JOIN CuentasContables AS cc ON cc.IdIdentidadContable = cps.IdIdentidadContable " +
                "WHERE cc.IdSociedadEjercicio = ? AND cc.Codigo = ? AND cps.IdSociedad = ?",
                r => r.Entero("IdProveedor"), f.Ejercicio.IdSociedadEjercicio, cuenta, f.Ejercicio.IdSociedad);
            if (porCuenta.Count == 1) return porCuenta[0];
        }
        if (Nulo(f.NifProveedor) is { } nif)
        {
            // Con o sin el prefijo ES y los separadores (compras/pantallas 2026-12-12): se compara fuera de la consulta.
            var deLaSociedad = await s.ConsultarAsync(
                "SELECT DISTINCT p.IdProveedor, t.NIF FROM (Proveedores AS p INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero) " +
                "INNER JOIN CuentasProveedoresSociedad AS cps ON cps.IdProveedor = p.IdProveedor WHERE cps.IdSociedad = ?",
                r => (Id: r.Entero("IdProveedor"), Nif: r.Texto("NIF")), f.Ejercicio.IdSociedad);
            var porNif = deLaSociedad.Where(p => ComparadorNif.Mismo(p.Nif, nif)).Select(p => p.Id).Distinct().ToList();
            if (porNif.Count == 1) return porNif[0];
        }
        return null;
    }

    /// <summary>
    /// IdSociedadEjercicio de una factura: el grabado o, en las del ERP que no lo tienen, el de su sociedad y su año.
    /// </summary>
    public static async Task<int> EjercicioDeRegistroAsync(ISesionDatos s, int idRegistro)
    {
        var fila = await s.ConsultarPrimeroAsync("SELECT IdSociedadEjercicio, Sociedad, Ejercicio FROM FacturasCompra WHERE IdRegistro = ?",
            r => (Id: r.EnteroNulo("IdSociedadEjercicio"), Sociedad: r.Texto("Sociedad"), Anio: r.Texto("Ejercicio")), idRegistro);
        if (fila.Id is int id) return id;
        return int.TryParse(fila.Anio, NumberStyles.Integer, CultureInfo.InvariantCulture, out var anio)
            && await IdEjercicioAsync(s, fila.Sociedad, anio) is int resuelto ? resuelto : 0;
    }

    /// <summary>Columnas del tipo de factura y del activo (esquema 113), en el orden de los valores de alta.</summary>
    private const string ColumnasTipo = "TipoFactura, IvaCobradoPorError, LlevaNuestroNif, EsActivo, IdActivo, NumeroDua, BaseImportacion, CuotaImportacion, Aranceles, CuentaAranceles";

    private static FacturaCompra Mapear(IFilaDatos r, int respaldo)
    {
        var idSe = r.EnteroNulo("IdSociedadEjercicio") ?? respaldo;
        var sociedad = r.Texto("SociedadEjercicio") ?? r.Texto("Sociedad") ?? string.Empty;
        var anio = int.TryParse(r.Texto("AnioEjercicio") ?? r.Texto("Ejercicio"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : 0;
        var f = new FacturaCompra
        {
            IdRegistro = r.Entero("IdRegistro"),
            Ejercicio = new ContextoSociedadEjercicio(sociedad.Trim(), idSe, anio),
            IdProveedor = r.EnteroNulo("IdProveedor"),
            CuentaContableProveedor = r.Texto("CuentaContableProveedor"),
            NifProveedor = r.Texto("NIF"),
            NombreProveedorAeat = r.Texto("NombreProveedorAeat"),
            NumeroFactura = r.Texto("NumeroFactura") ?? string.Empty,
            Fecha = r.FechaNula("Fecha"),
            Concepto = r.Texto("Concepto") ?? string.Empty,
            ConceptoFactura = r.Texto("ConceptoFactura"),
            ConceptoAbreviado = r.Texto("ConceptoAbreviado"),
            OrigenDocumento = r.Texto("OrigenDocumento")?.Trim(),
            BaseImponible = r.DecimalNulo("ImporteBI"),
            CuotaIva = r.DecimalNulo("ImporteIVA"),
            ImporteTotal = r.DecimalNulo("ImporteTotal"),
            PorcentajeRetencion = r.EsNulo("PorcentajeRetencion") ? null : Math.Round((decimal)r.Doble("PorcentajeRetencion"), 4),
            ImporteRetencion = r.DecimalNulo("ImporteRetencion"),
            InversionSujetoPasivo = r.Logico("InversionSujetoPasivo"),
            Divisa = r.Texto("Divisa")?.Trim() is { Length: 3 } d ? d : "EUR",
            ImporteTotalDivisa = r.DecimalNulo("ImporteTotalDivisa"),
            TipoCambioAplicado = r.DecimalNulo("TipoCambioAplicado"),
            FechaTipoCambio = r.FechaNula("FechaTipoCambio"),
            IdRegistroFacturaRectificada = r.EnteroNulo("IdRegistroFacturaRectificada"),
            RutaPdf = RaicesFicheros.Completa(r.Texto("ArchivoOriginal") ?? r.Texto("Archivo")),
            RutasGuardadas = Rutas(r),
            Carpeta = r.Texto("Carpeta") ?? string.Empty,
            Md5 = r.Texto("MD5")?.Trim().ToLowerInvariant() ?? string.Empty,
            Confianza = r.DecimalNulo("ConfianzaImportacion") ?? 0m,
            RequiereRevision = !r.EsNulo("RequiereRevisionImportacion") && r.Logico("RequiereRevisionImportacion"),
            Fuente = r.Texto("FuenteImportacion") ?? string.Empty,
            Log = r.Texto("LOGImportacion") ?? string.Empty,
            FechaHoraRegistro = r.FechaNula("FechaHoraRegistro") ?? DateTime.MinValue,
            Version = r.EnteroNulo("Version") ?? 0,
            Operacion = r.EnteroNulo("TipoOperacion") is int op && Enum.IsDefined((OperacionCompra)op) ? (OperacionCompra)op : OperacionCompra.Nacional,
            Producto = r.EnteroNulo("TipoProducto") is int tp && Enum.IsDefined((ProductoCompra)tp) ? (ProductoCompra)tp : null,
            ClaseRetencion = r.EnteroNulo("TipoRetencion") is int cr && Enum.IsDefined((ClaseRetencion)cr) ? (ClaseRetencion)cr : null,
            Suplido = r.DecimalNulo("Suplido"),
            CuentaGasto = r.Texto("ConceptoGasto")?.Trim(),
            IdCentroCoste = r.EnteroNulo("IdCentroCoste"),
            CuentaFormaPago = r.Texto("CuentaFormaPago")?.Trim(),
            IdFormaPago = r.EsNulo("IdFormaPago") ? null : (byte)r.Entero("IdFormaPago"),
            Notas = r.Texto("NotasFactura"),
            Contabilizada = r.Logico("Exportada"),
            IdAsientoContable = r.EnteroNulo("IdAsientoContable"),
            Duplicada = r.Logico("Duplicada"),
            DuplicadaRevisada = !r.EsNulo("DuplicadaRevisada") && r.Logico("DuplicadaRevisada"),
            IvaCobradoPorError = !r.EsNulo("IvaCobradoPorError") && r.Logico("IvaCobradoPorError"),
            LlevaNuestroNif = r.EsNulo("LlevaNuestroNif") || r.Logico("LlevaNuestroNif"),
            EsActivo = !r.EsNulo("EsActivo") && r.Logico("EsActivo"),
            IdActivo = r.EnteroNulo("IdActivo"),
            NumeroDua = r.Texto("NumeroDua")?.Trim(),
            BaseImportacion = r.DecimalNulo("BaseImportacion"),
            CuotaImportacion = r.DecimalNulo("CuotaImportacion"),
            Aranceles = r.DecimalNulo("Aranceles"),
            CuentaAranceles = r.Texto("CuentaAranceles")?.Trim()
        };
        // Sin tipo (una factura grabada por un programa anterior al esquema 113): el de su operación, producto e ISP.
        f.TipoFactura = r.EnteroNulo("TipoFactura") is int tf && Enum.IsDefined((TipoFacturaCompra)tf)
            ? (TipoFacturaCompra)tf : TiposFacturaCompra.DesdeCampos(f.Operacion, f.Producto, f.InversionSujetoPasivo);
        return f;
    }

    /// <summary>
    /// Configuración del reconocimiento de la empresa; sin fila, la predeterminada (activo, sin OCR ni VIES). Las claves de AWS del OCR
    /// salen de Integraciones › «AWS» (ConexionesAws, plataforma/mantenimiento/conexion-aws).
    /// </summary>
    public static async Task<ConfiguracionReconocimiento> ConfiguracionAsync(ISesionDatos s, string idSociedad)
    {
        var (credenciales, motivo) = await Mantenimiento.ProveedorConexionAws.CredencialesAsync(s, idSociedad);
        var config = await s.ConsultarPrimeroAsync(
            "SELECT Activo, SociedadTieneVies, UsarTextract, UmbralAceptacion, UmbralDiscrepanciaImporte " +
            "FROM ConfiguracionReconocimientoFacturasCompra WHERE IdSociedad = ?",
            r => new ConfiguracionReconocimiento
            {
                Activo = r.Logico("Activo"),
                SociedadTieneVies = r.Logico("SociedadTieneVies"),
                UsarOcr = r.Logico("UsarTextract"),
                UmbralAceptacion = r.Decimal("UmbralAceptacion"),
                UmbralDiscrepanciaImporte = r.Decimal("UmbralDiscrepanciaImporte"),
            }, idSociedad) ?? new ConfiguracionReconocimiento();
        return new ConfiguracionReconocimiento
        {
            Activo = config.Activo,
            SociedadTieneVies = config.SociedadTieneVies,
            UsarOcr = config.UsarOcr,
            UmbralAceptacion = config.UmbralAceptacion,
            UmbralDiscrepanciaImporte = config.UmbralDiscrepanciaImporte,
            CredencialesOcr = credenciales,
            MotivoCredencialesOcr = motivo,
        };
    }

    /// <summary>Carpeta de facturas de compra del ejercicio (SociedadesEjercicios.CarpetaFacturasCompra), o null si no la tiene.</summary>
    public static async Task<string?> CarpetaComprasEjercicioAsync(ISesionDatos s, int idSociedadEjercicio) =>
        await s.EscalarAsync("SELECT CarpetaFacturasCompra FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?", idSociedadEjercicio) is string c && c.Trim().Length > 0 ? c.Trim() : null;

    /// <summary>Carpeta de documentos de la empresa (Sociedades.RutaDocumentos) y su nombre.</summary>
    public static Task<(string Nombre, string? Raiz)> EmpresaAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarPrimeroAsync("SELECT Nombre, RutaDocumentos FROM Sociedades WHERE IdSociedad = ?",
            r => (r.Texto("Nombre") ?? idSociedad, r.Texto("RutaDocumentos")), idSociedad);

    /// <summary>NIF de todas las empresas, para no tomar nunca el del receptor como el del proveedor.</summary>
    public static async Task<IReadOnlyList<string>> NifsEmpresasAsync(ISesionDatos s) =>
        (await s.ConsultarAsync("SELECT CIF FROM Sociedades WHERE CIF Is Not Null", r => r.Texto("CIF")?.Trim() ?? ""))
        .Where(n => n.Length > 0).ToList();

    /// <summary>
    /// Proveedores de la empresa con su NIF del catálogo de terceros y los códigos de cuenta que han tenido en sus ejercicios
    /// (CuentasProveedoresSociedad → Proveedores → Terceros, y la identidad contable → CuentasContables).
    /// </summary>
    public static async Task<IReadOnlyList<ProveedorEmpresa>> ProveedoresAsync(ISesionDatos s, string idSociedad, int idSociedadEjercicio)
    {
        var filas = await s.ConsultarAsync(
            "SELECT cps.IdProveedor, cps.Clase, cps.IdIdentidadContable, t.NIF FROM (CuentasProveedoresSociedad AS cps " +
            "INNER JOIN Proveedores AS p ON cps.IdProveedor = p.IdProveedor) INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero WHERE cps.IdSociedad = ?",
            r => (IdProveedor: r.Entero("IdProveedor"), Clase: r.Texto("Clase")?.Trim() ?? "", Identidad: r.Entero("IdIdentidadContable"), Nif: r.Texto("NIF")?.Trim() ?? ""),
            idSociedad);
        var cuentas = await s.ConsultarAsync(
            "SELECT cc.IdIdentidadContable, cc.Codigo, cc.IdSociedadEjercicio FROM CuentasContables AS cc INNER JOIN SociedadesEjercicios AS se " +
            "ON cc.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE se.IdSociedad = ?",
            r => (Identidad: r.Entero("IdIdentidadContable"), Codigo: r.Texto("Codigo")?.Trim() ?? "", IdSe: r.Entero("IdSociedadEjercicio")), idSociedad);
        var porIdentidad = cuentas.Where(c => c.Codigo.Length > 0).GroupBy(c => c.Identidad).ToDictionary(g => g.Key, g => g.ToList());
        // Un proveedor puede tener cuenta de proveedor y de acreedor: se unen, con la de proveedor primero.
        return filas.GroupBy(f => f.IdProveedor).Select(g =>
        {
            var orden = g.OrderBy(f => f.Clase.Equals("PROVEEDOR", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
            var suyas = orden.SelectMany(f => porIdentidad.TryGetValue(f.Identidad, out var l) ? l : []).ToList();
            return new ProveedorEmpresa(g.Key, orden.Select(f => f.Nif).FirstOrDefault(n => n.Length > 0) ?? "",
                suyas.Where(c => c.IdSe == idSociedadEjercicio).Select(c => c.Codigo).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                suyas.Select(c => c.Codigo).ToHashSet(StringComparer.OrdinalIgnoreCase));
        }).ToList();
    }

    /// <summary>Carpetas de proveedor que ya tienen facturas de la empresa, con la cuenta o el proveedor de esas facturas.</summary>
    public static Task<IReadOnlyList<(string Carpeta, string? Cuenta, int? IdProveedor)>> CarpetasHistoricasAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync(
            "SELECT Carpeta, CuentaContableProveedor, IdProveedor FROM FacturasCompra WHERE Sociedad = ? AND Carpeta Is Not Null " +
            "GROUP BY Carpeta, CuentaContableProveedor, IdProveedor",
            r => (r.Texto("Carpeta")!.Trim(), r.Texto("CuentaContableProveedor")?.Trim(), r.EnteroNulo("IdProveedor")), idSociedad);

    /// <summary>
    /// Hasta veinte números recientes del proveedor (por fecha y, a igualdad, por registro), como el ERP, y cuántas facturas
    /// completas tiene (número, fecha y total), que es el histórico que consolida la confianza.
    /// </summary>
    public static async Task<(IReadOnlyList<string> Numeros, int Completas)> HistoricoProveedorAsync(
        ISesionDatos s, string idSociedad, int? idProveedor, IReadOnlyCollection<string> cuentas)
    {
        if (idProveedor is null && cuentas.Count == 0) return ([], 0);
        var filtro = new StringBuilder("Sociedad = ? AND (");
        var parametros = new List<object?> { idSociedad };
        var condiciones = new List<string>();
        if (idProveedor is { } id) { condiciones.Add("IdProveedor = ?"); parametros.Add(id); }
        if (cuentas.Count > 0)
        {
            condiciones.Add($"CuentaContableProveedor IN ({string.Join(", ", cuentas.Select(_ => "?"))})");
            parametros.AddRange(cuentas);
        }
        filtro.Append(string.Join(" OR ", condiciones)).Append(')');
        var numeros = await s.ConsultarAsync(
            $"SELECT TOP 20 NumeroFactura, Fecha, IdRegistro FROM FacturasCompra WHERE {filtro} AND NumeroFactura Is Not Null AND Trim(NumeroFactura) <> '' " +
            "ORDER BY Fecha DESC, IdRegistro DESC", r => r.Texto("NumeroFactura")!.Trim(), [.. parametros]);
        var completas = Convert.ToInt32(await s.EscalarAsync(
            $"SELECT COUNT(*) FROM FacturasCompra WHERE {filtro} AND NumeroFactura Is Not Null AND Fecha Is Not Null AND ImporteTotal Is Not Null",
            [.. parametros]), CultureInfo.InvariantCulture);
        return (numeros, completas);
    }

    private static string? Nulo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? Recortar(string? s, int max) => Nulo(s) is { } t ? (t.Length > max ? t[..max] : t) : null;
}

/// <summary>Proveedor de la empresa tal como lo necesita la ficha: su tercero (para abrir su ficha), su NIF y su nombre.</summary>
public sealed record ProveedorFicha(int IdProveedor, int IdTercero, string Nif, string Nombre, byte? IdFormaPagoDefecto = null, ProductoCompra? ProductoDefecto = null,
    string? ConceptoAbreviadoDefecto = null, string? RazonSocial = null, string? NombreComercial = null, string? EstadoVies = null)
{
    /// <summary>Ya se sabe si es proveedor (400) o acreedor (410): no se pregunta al exportar (Proveedores.ClaseConfirmada, compras/pantallas 2026-12-06).</summary>
    public bool ClaseConfirmada { get; init; }

    /// <summary>Zona fiscal de su tercero (terceros/tercero/zona-fiscal); null si aún no la tiene.</summary>
    public Nucleo.Identificacion.ZonaFiscal? ZonaFiscal { get; init; }

    /// <summary>«RAZÓN SOCIAL (NOMBRE COMERCIAL)», o solo la razón social si no hay nombre comercial o es el mismo (compras/pantallas 2026-11-07 20:10).</summary>
    public string NombreCompleto
    {
        get
        {
            var razon = string.IsNullOrWhiteSpace(RazonSocial) ? Nombre : RazonSocial.Trim();
            return NombreComercial is { Length: > 0 } c && !string.Equals(c.Trim(), razon, StringComparison.OrdinalIgnoreCase) ? $"{razon} ({c.Trim()})" : razon;
        }
    }
}

/// <summary>Factura de compra resumida para la lista de la pantalla.</summary>
public sealed class FilaFacturaCompra
{
    public int IdRegistro { get; init; }
    public int? IdProveedor { get; init; }
    public string Proveedor { get; init; } = "";
    public string? Nif { get; init; }
    public string NumeroFactura { get; init; } = "";
    public DateTime? Fecha { get; init; }
    public decimal? BaseImponible { get; init; }
    public decimal? CuotaIva { get; init; }
    public decimal? ImporteTotal { get; init; }
    public decimal? ImporteRetencion { get; init; }
    public bool TieneRetencion { get; init; }
    public decimal? Suplido { get; init; }
    public bool InversionSujetoPasivo { get; init; }
    public OperacionCompra Operacion { get; init; }
    /// <summary>Tipo de factura (compras/factura-compra/tipo-de-operacion): filtro de la lista y aviso V1.</summary>
    public TipoFacturaCompra TipoFactura { get; init; } = TipoFacturaCompra.Nacional;
    /// <summary>Marcada como activo (activos/alta-desde-compra) y el activo dado de alta, si se terminó el asistente.</summary>
    public bool EsActivo { get; init; }
    public int? IdActivo { get; init; }
    public string Divisa { get; init; } = "EUR";
    public int? IdRegistroFacturaRectificada { get; init; }
    public bool Contabilizada { get; init; }
    public bool Duplicada { get; init; }
    /// <summary>Revisada como correcta frente a sus posibles duplicadas (compras/factura-compra 2026-12-16).</summary>
    public bool DuplicadaRevisada { get; init; }
    /// <summary>Ruta del PDF: la guardada si existe; si no, la reubicada en la carpeta de la empresa (ver ServicioFacturasCompra.LocalizarPdf).</summary>
    public string RutaPdf { get; set; } = "";
    /// <summary>Rutas tal como están grabadas (ArchivoOriginal y Archivo); no se modifican.</summary>
    public IReadOnlyList<string> RutasGuardadas { get; init; } = [];
    public string Carpeta { get; init; } = "";
    /// <summary>carpeta, raiz o email (<see cref="FacturaCompra.OrigenDocumento"/>).</summary>
    public string? OrigenDocumento { get; init; }
    /// <summary>Cuándo la exportó ProContaVF por última vez (filtro «Contabilizadas hoy»); null en las del ERP.</summary>
    public DateTime? FechaHoraExportacion { get; init; }
    public string? CuentaGasto { get; init; }
    public int? IdCentroCoste { get; init; }
    /// <summary>Texto abreviado que va en los apuntes (columna «Abreviado» de la lista).</summary>
    public string? ConceptoAbreviado { get; init; }
    public decimal? Confianza { get; init; }
    public bool RequiereRevision { get; init; }
    public DateTime? FechaHoraRegistro { get; init; }
    /// <summary>Número de asiento del ERP (ASIAPU), si está contabilizada.</summary>
    public int? Asiento { get; init; }
    /// <summary>La confianza más baja de los campos reconocidos (columna «Mín. %»); null sin reconocimiento.</summary>
    public decimal? ConfianzaMinima { get; init; }
    /// <summary>Versión de la fila: mayor que 0 si alguien la ha guardado desde la pantalla (revisada).</summary>
    public int Version { get; init; }

    public string NombreFichero => Path.GetFileName(RutaPdf);

    /// <summary>IVA de importación y aranceles del DUA (solo en Despacho de aduanas), que también suman al total.</summary>
    public decimal? CuotaImportacion { get; init; }
    public decimal? Aranceles { get; init; }

    /// <summary>Misma regla de cuadre que la ficha (<see cref="CuadreImportesCompra"/>): con el DUA y la tolerancia de redondeo.</summary>
    public bool Cuadra => CuadreImportesCompra.Cuadra(ImportesCuadre);

    public CuadreImportesCompra.Importes ImportesCuadre => new(BaseImponible, CuotaIva,
        TipoFactura == TipoFacturaCompra.DespachoAduanas ? CuotaImportacion ?? 0m : 0m, TipoFactura == TipoFacturaCompra.DespachoAduanas ? Aranceles ?? 0m : 0m,
        ImporteRetencion, Suplido, ImporteTotal);

    /// <summary>Con proveedor, número, fecha e importes que cuadran.</summary>
    public bool Lista => Pendiente().Count == 0;

    /// <summary>Lo que falta para que esté lista, con las mismas palabras que la ficha (<see cref="FacturaCompra.Pendiente"/>).</summary>
    public IReadOnlyList<string> Pendiente()
    {
        var l = new List<string>();
        if (IdProveedor is null && string.IsNullOrWhiteSpace(Nif)) l.Add("proveedor");
        if (NumeroFactura.Length == 0) l.Add("número");
        if (Fecha is null) l.Add("fecha");
        if (ImporteTotal is null) l.Add("total");
        else if (!Cuadra) l.Add(CuadreImportesCompra.TextoPendiente(ImportesCuadre));
        if (BaseImponible is { } bi && ImporteTotal is { } it && bi != 0 && it != 0 && bi < 0 != it < 0)
            l.Add("el mismo signo en la base y el total (en un abono, los dos en negativo)");
        if (string.IsNullOrWhiteSpace(CuentaGasto)) l.Add("cuenta de gasto");
        return l;
    }

    /// <summary>Sin nada reconocido ni escrito todavía.</summary>
    public bool Vacia => NumeroFactura.Length == 0 && Fecha is null && ImporteTotal is null;

    public bool EsRectificativa => IdRegistroFacturaRectificada is not null || ImporteTotal < 0;
}

/// <summary>Asiento de una factura de compra, para la pastilla de solo lectura de la ficha.</summary>
public sealed record AsientoFactura(int IdAsiento, DateTime? Fecha, string Descripcion, IReadOnlyList<ApunteFactura> Apuntes);

/// <summary>Un apunte del asiento de la factura.</summary>
public sealed record ApunteFactura(string Cuenta, string? NombreCuenta, decimal Debe, decimal Haber, string? Descripcion);

/// <summary>Proveedor de una empresa: su NIF de terceros, su cuenta en el ejercicio y los códigos que ha tenido.</summary>
internal sealed record ProveedorEmpresa(int IdProveedor, string Nif, IReadOnlyList<string> CuentasEjercicio, IReadOnlySet<string> Codigos)
{
    /// <summary>Cuenta del ejercicio para la factura: la de sus facturas anteriores si la tiene en este ejercicio; si no, la primera.</summary>
    public string? CuentaPara(string? cuentaHistorica) =>
        cuentaHistorica is not null && CuentasEjercicio.Contains(cuentaHistorica, StringComparer.OrdinalIgnoreCase) ? cuentaHistorica : CuentasEjercicio.FirstOrDefault();
}
