using System.Globalization;
using ProConta.Activos.Subcuentas;
using ProConta.Datos;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Activos.Gestion;

/// <summary>Qué es la compra en el primer paso del asistente de «¿Es activo?» (activos/alta-desde-compra 2026-12-09).</summary>
public enum QueEsLaCompra
{
    /// <summary>Un activo nuevo: se da de alta con su plan y sus subcuentas.</summary>
    ActivoNuevo,
    /// <summary>Una mejora de un activo que ya existe: la factura va a la subcuenta de ese activo.</summary>
    Mejora,
    /// <summary>No es un activo: la casilla se desmarca y la factura sigue en su cuenta de gasto.</summary>
    NoEsActivo
}

/// <summary>
/// Datos del activo nuevo que da de alta el asistente desde la factura: tipo, código, nombre, fecha de compra (la de la factura), coste (la base),
/// centro de coste, % anual y si lleva subcuentas propias o usa las comunes del tipo (2170000, 2817000, 6817000…).
/// </summary>
public sealed record DatosActivoCompra(int IdTipoActivo, string CodigoTipo, string Codigo, string Nombre, DateTime FechaCompra, decimal Coste, int? IdCentroCoste,
    decimal PorcentajeAnual, bool SubcuentasPropias, int IdRegistroCompra, string RotuloCompra);

/// <summary>El activo de la factura y la subcuenta de rol ACTIVO que toma la factura como cuenta.</summary>
public sealed record ActivoDeCompra(int IdActivo, string Cuenta, string NombreCuenta);

/// <summary>Un activo de la sociedad para elegirlo en «Mejora de un activo que ya tengo».</summary>
public sealed record ActivoParaMejora(int IdActivo, string Codigo, string Nombre, string Tipo)
{
    public string Texto => $"{Codigo} · {Nombre} ({Tipo})";
    public override string ToString() => Texto;
}

public sealed partial class ServicioActivos
{
    /// <summary>Marca que el asistente deja en la descripción del activo: solo se deshace el activo que dio de alta esa factura.</summary>
    public static string MarcaCompra(int idRegistro, string rotulo) => $"Alta desde la factura de compra {rotulo} (registro {idRegistro}).";

    private static bool EsDeLaCompra(string? descripcion, int idRegistro) =>
        (descripcion ?? "").Contains($"(registro {idRegistro.ToString(CultureInfo.InvariantCulture)}).", StringComparison.Ordinal);

    /// <summary>Código de la subcuenta común de una línea de plantilla: el prefijo con ceros hasta 7 dígitos (2170 → 2170000).</summary>
    public static string CodigoComun(string prefijo) => (prefijo ?? "").Trim().PadRight(7, '0');

    /// <summary>Activos materiales e intangibles de la sociedad (sin baja) para elegir el que mejora la compra.</summary>
    public Task<IReadOnlyList<ActivoParaMejora>> ActivosParaMejoraAsync(string idSociedad) => _bd.EjecutarAsync<IReadOnlyList<ActivoParaMejora>>(async s =>
        await s.ConsultarAsync(
            "SELECT a.IdActivo, a.Codigo, a.Nombre, t.Nombre AS Tipo FROM Activos AS a INNER JOIN TiposActivo AS t ON a.IdTipoActivo = t.IdTipoActivo " +
            "WHERE a.IdSociedad = ? AND a.FechaBaja IS NULL AND a.EsAjeno = False ORDER BY a.Codigo",
            f => new ActivoParaMejora(f.Entero("IdActivo"), (f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim(), (f.Texto("Tipo") ?? "").Trim()), idSociedad));

    /// <summary>
    /// «Crear el activo» del asistente: da de alta el activo con su plan (lineal, desde la fecha de la factura, base = coste) y sus subcuentas, propias
    /// (las de la plantilla del tipo) o las comunes del tipo (que se crean si no existen). Si algo falla, no deja nada a medias.
    /// </summary>
    public async Task<Resultado<ActivoDeCompra>> AltaDesdeCompraAsync(ContextoSociedadEjercicio ctx, DatosActivoCompra d)
    {
        var registro = $"Activo {d.Codigo.Trim()} (factura {d.RotuloCompra})";
        var datos = new DatosActivo
        {
            Codigo = d.Codigo, Nombre = d.Nombre, IdTipoActivo = d.IdTipoActivo, CodigoTipo = d.CodigoTipo, FechaCompra = d.FechaCompra.Date, Coste = d.Coste,
            IdCentroCoste = d.IdCentroCoste, SeAmortiza = d.PorcentajeAnual > 0m, InicioAmortizacion = d.FechaCompra.Date, BaseAmortizable = d.Coste,
            PorcentajeAnual = d.PorcentajeAnual, Notas = MarcaCompra(d.IdRegistroCompra, d.RotuloCompra)
        };
        var alta = await AltaAsync(ctx, new AltaActivo(datos));
        if (!alta.EsCorrecto) return Resultado<ActivoDeCompra>.Fallo(alta.Errores);
        var id = alta.Valor;
        IReadOnlyCollection<DecisionSubcuenta>? decisiones = null;
        if (!d.SubcuentasPropias)
        {
            var lineas = await _bd.EjecutarAsync(s => s.ConsultarAsync(
                "SELECT p.IdPlantillaSubcuentaActivo, p.Prefijo, t.Nombre FROM PlantillasSubcuentasActivo AS p INNER JOIN TiposSubcuentaActivo AS t " +
                "ON p.IdTipoSubcuentaActivo = t.IdTipoSubcuentaActivo WHERE p.IdTipoActivo = ? AND p.EstaActiva = True",
                f => (Id: f.Entero("IdPlantillaSubcuentaActivo"), Prefijo: (f.Texto("Prefijo") ?? "").Trim(), Nombre: (f.Texto("Nombre") ?? "").Trim()), d.IdTipoActivo));
            var tipo = (await TiposAsync()).FirstOrDefault(t => t.IdTipoActivo == d.IdTipoActivo)?.Nombre ?? d.CodigoTipo;
            var lista = new List<DecisionSubcuenta>();
            foreach (var l in lineas)
            {
                var codigo = CodigoComun(l.Prefijo);
                var cuenta = await _cuentas.ResolverAsync(ctx, codigo);
                if (!cuenta.EsCorrecto)
                    cuenta = await _cuentas.AltaSubcuentaAsync(ctx, codigo, ReglasSubcuentaActivo.Nombre(l.Nombre, tipo));
                if (!cuenta.EsCorrecto)
                {
                    await BorrarActivoAsync(ctx, id);
                    return Resultado<ActivoDeCompra>.Fallo(new Error("Activos.SubcuentaComun", $"No he podido usar ni crear la subcuenta común {codigo}.", registro,
                        cuenta.Error?.Mensaje, "No he creado el activo. Revisa esa cuenta en el Plan de cuentas o elige «Subcuentas propias» y vuelve a pulsar «Crear el activo»."));
                }
                lista.Add(new DecisionSubcuenta(id, l.Id, EleccionSubcuenta.Usar, cuenta.Valor.IdIdentidadContable));
            }
            decisiones = lista;
        }
        var g = await GenerarSubcuentasAsync(ctx, [id], decisiones);
        if (!g.EsCorrecto || g.Valor.Errores.Count > 0)
        {
            await BorrarActivoAsync(ctx, id);
            var motivo = g.EsCorrecto ? string.Join(" ", g.Valor.Errores) : g.Error?.Mensaje;
            return Resultado<ActivoDeCompra>.Fallo(new Error("Activos.SubcuentasCompra", "No he podido crear las subcuentas del activo.", registro, motivo,
                "No he creado el activo. Corrige lo que dice el motivo y vuelve a pulsar «Crear el activo»."));
        }
        return await SubcuentaActivoAsync(ctx, id, registro) is { } r ? r
            : Resultado<ActivoDeCompra>.Fallo(new Error("Activos.SinSubcuentaActivo", "El activo no tiene subcuenta de valor (rol ACTIVO).", registro,
                "La plantilla del tipo no tiene ninguna línea con ese papel.", "Revisa la plantilla del tipo en Activos › Tipos de activo."));
    }

    /// <summary>«Mejora de un activo que ya tengo»: la factura va a la subcuenta de rol ACTIVO de ese activo.</summary>
    public async Task<Resultado<ActivoDeCompra>> MejoraDesdeCompraAsync(ContextoSociedadEjercicio ctx, int idActivo)
    {
        var registro = $"Activo {idActivo}";
        return await SubcuentaActivoAsync(ctx, idActivo, registro) is { } r ? r
            : Resultado<ActivoDeCompra>.Fallo(new Error("Activos.SinSubcuentaActivo", "Ese activo no tiene subcuenta de valor en este ejercicio.", registro,
                "Le faltan las subcuentas de su plantilla (o no tiene la de rol ACTIVO).", "Ábrelo en Activos y pulsa «Generar las que falten…»; después vuelve a elegirlo."));
    }

    private async Task<Resultado<ActivoDeCompra>?> SubcuentaActivoAsync(ContextoSociedadEjercicio ctx, int idActivo, string registro)
    {
        var enlaces = await _bd.EjecutarAsync(s => EnlacesAsync(s, ctx.IdSociedad, idActivo));
        if (enlaces.FirstOrDefault(e => e.Rol == RolesSubcuentaActivo.Activo) is not { } enlace) return null;
        var cuenta = await _cuentas.CuentaDeIdentidadAsync(ctx, enlace.IdIdentidad);
        return cuenta is null ? null : Resultado<ActivoDeCompra>.Correcto(new ActivoDeCompra(idActivo, cuenta.Codigo, cuenta.Nombre));
    }

    /// <summary>
    /// Desmarcar «¿Es activo?»: si el activo lo dio de alta esta factura, lo borra con su plan y sus subcuentas propias (las comunes se quedan), solo si
    /// no tiene apuntes ni amortizaciones y ninguna otra factura lo usa. True si lo ha borrado; false si no era de la factura (una mejora: solo se desenlaza).
    /// </summary>
    public async Task<Resultado<bool>> DeshacerDesdeCompraAsync(ContextoSociedadEjercicio ctx, int idActivo, int idRegistroCompra)
    {
        var registro = $"Activo {idActivo}";
        if (!await PuedeAsync()) return Resultado<bool>.Fallo(SinPermiso(registro));
        var activo = await _bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT Codigo, Nombre, Descripcion FROM Activos WHERE IdActivo = ?",
            f => (Codigo: (f.Texto("Codigo") ?? "").Trim(), Nombre: (f.Texto("Nombre") ?? "").Trim(), Descripcion: f.Texto("Descripcion")), idActivo));
        if (activo.Codigo is null) return Resultado<bool>.Correcto(false);
        if (!EsDeLaCompra(activo.Descripcion, idRegistroCompra)) return Resultado<bool>.Correcto(false);
        registro = $"Activo {activo.Codigo}";
        var (otras, amortizaciones, apuntes, propias) = await _bd.EjecutarAsync(async s =>
        {
            var otras = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM FacturasCompra WHERE IdActivo = ? AND IdRegistro <> ?", idActivo, idRegistroCompra), CultureInfo.InvariantCulture)
                + Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM LineasFactura WHERE IdActivo = ?", idActivo), CultureInfo.InvariantCulture);
            // Las amortizaciones llevan «Amortización <periodo> · <nombre del activo>» en el concepto (contabilidad/amortizacion).
            var amort = Convert.ToInt32(await s.EscalarAsync(
                "SELECT COUNT(*) FROM Apuntes AS p INNER JOIN Asientos AS a ON p.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio IN " +
                "(SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ?) AND p.MotivoGeneracion = 'Amortización de activos' AND p.Descripcion LIKE ?",
                ctx.IdSociedad, "% · " + activo.Nombre), CultureInfo.InvariantCulture);
            var enlaces = await EnlacesAsync(s, ctx.IdSociedad, idActivo);
            var propias = enlaces.Where(e => !e.AsignadaAMano).ToList();
            var apuntes = 0;
            foreach (var e in propias)
                apuntes += Convert.ToInt32(await s.EscalarAsync(
                    // Access no admite esa unión doble en ON: va en el WHERE.
                    "SELECT COUNT(*) FROM Apuntes AS p, Asientos AS a, CuentasContables AS c WHERE p.IdAsiento = a.IdAsiento " +
                    "AND c.IdSociedadEjercicio = a.IdSociedadEjercicio AND c.Codigo = p.CuentaContable AND c.IdIdentidadContable = ?", e.IdIdentidad), CultureInfo.InvariantCulture);
            return (otras, amort, apuntes, propias);
        });
        if (otras > 0)
            return Resultado<bool>.Fallo(new Error("Activos.DeshacerConOtras", $"El activo {activo.Codigo} ya lo usan otras facturas: no lo he borrado.", registro,
                "Otras facturas de compra o de venta están enlazadas a él.", "Si quieres quitarlo, ábrelo en Activos y dalo de baja; aquí deja la casilla marcada."));
        if (amortizaciones > 0 || apuntes > 0)
            return Resultado<bool>.Fallo(new Error("Activos.DeshacerConApuntes", $"El activo {activo.Codigo} ya tiene {(amortizaciones > 0 ? "amortizaciones" : "apuntes")}: no lo he borrado.", registro,
                "Borrarlo dejaría esos asientos sin su activo.", amortizaciones > 0
                    ? "Deshaz primero la amortización (Contabilidad › Amortización) y vuelve a desmarcar la casilla."
                    : "Deshaz primero los asientos de sus subcuentas (o la exportación de la factura) y vuelve a desmarcar la casilla."));
        var avisos = new List<string>();
        foreach (var e in propias)
        {
            var r = await _cuentas.EliminarSinApuntesAsync(ctx, e.IdIdentidad,
                s => s.EjecutarAsync("DELETE FROM SubcuentasActivo WHERE IdSubcuentaActivo = ?", e.IdSubcuentaActivo));
            if (!r.EsCorrecto) avisos.Add(r.Error!.Mensaje);
        }
        if (avisos.Count > 0)
            return Resultado<bool>.Fallo(new Error("Activos.DeshacerSubcuentas", $"No he podido borrar las subcuentas del activo {activo.Codigo}.", registro,
                string.Join(" ", avisos), "Revísalas en el Plan de cuentas; el activo sigue dado de alta y la casilla, marcada."));
        await BorrarActivoAsync(ctx, idActivo);
        return Resultado<bool>.Correcto(true);
    }

    /// <summary>Borra el activo y lo que cuelga de él (enlaces a subcuentas, plan, inmueble, exclusiones) y lo quita de sus facturas de compra.</summary>
    private Task BorrarActivoAsync(ContextoSociedadEjercicio ctx, int idActivo) => _bd.EnTransaccionAsync(async s =>
    {
        foreach (var sql in new[]
        {
            "DELETE FROM SubcuentasActivo WHERE IdActivo = ?", "DELETE FROM SubcuentasActivoOmitidas WHERE IdActivo = ?", "DELETE FROM PlanesAmortizacionActivo WHERE IdActivo = ?",
            "DELETE FROM ActivosInmuebles WHERE IdActivo = ?", "DELETE FROM AmortizacionExclusiones WHERE IdActivo = ?",
            "UPDATE FacturasCompra SET IdActivo = NULL WHERE IdActivo = ?", "UPDATE Tareas SET IdActivo = NULL, Version = Version + 1 WHERE IdActivo = ?",
            "DELETE FROM Activos WHERE IdActivo = ?"
        })
            await s.EjecutarAsync(sql, idActivo);
        return Resultado.Correcto();
    });
}
