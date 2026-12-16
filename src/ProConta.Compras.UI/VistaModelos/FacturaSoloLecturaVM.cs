using System.Globalization;
using System.IO;
using ProConta.Compras.Facturas;
using ProConta.UI.Base.Formato;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>
/// Una factura de compra de otro ejercicio, en solo lectura y con su PDF (compras/factura-compra 2026-12-16): para comparar una posible duplicada
/// sin cambiar de ejercicio. Para cambiarla hay que ir a su ejercicio.
/// </summary>
public sealed class FacturaSoloLecturaVM
{
    private FacturaSoloLecturaVM(string titulo, IReadOnlyList<(string Etiqueta, string Valor)> datos, string? rutaPdf, string nota)
    {
        Titulo = titulo;
        Datos = datos.Select(d => new DatoFactura(d.Etiqueta, d.Valor)).ToList();
        RutaPdf = rutaPdf;
        Nota = nota;
    }

    public string Titulo { get; }
    public IReadOnlyList<DatoFactura> Datos { get; }
    /// <summary>Ruta del PDF, null si no tiene (si no se encuentra, el visor lo dice).</summary>
    public string? RutaPdf { get; }
    public string TituloVisor => Titulo;
    public string Nota { get; }

    /// <summary>Los datos de la factura que sirven para decidir si es la misma: proveedor, número, fecha, importes, estado y PDF.</summary>
    public static FacturaSoloLecturaVM De(FacturaCompra f, string? proveedor, PosibleDuplicada? motivo = null)
    {
        var ejercicio = f.Ejercicio.Ejercicio.ToString(CultureInfo.InvariantCulture);
        var registro = f.IdRegistro.ToString(CultureInfo.InvariantCulture);
        var numero = f.NumeroFactura.Length > 0 ? f.NumeroFactura : "sin número";
        var datos = new List<(string, string)>
        {
            ("Ejercicio", ejercicio),
            ("Registro", registro),
            ("Proveedor", string.IsNullOrWhiteSpace(proveedor) ? f.NombreProveedorAeat ?? f.Carpeta : proveedor),
            ("NIF", f.NifProveedor ?? ""),
            ("Número", numero),
            ("Fecha", f.Fecha is { } d ? Formatos.Fecha(d) : ""),
            ("Base imponible", f.BaseImponible is { } b ? Formatos.Importe(b) : ""),
            ("IVA", f.CuotaIva is { } i ? Formatos.Importe(i) : ""),
        };
        if (f.ImporteRetencion is { } r && r != 0m) datos.Add(("Retención", Formatos.Importe(r)));
        if (f.Suplido is { } s && s != 0m) datos.Add(("Suplidos", Formatos.Importe(s)));
        datos.Add(("Total", f.ImporteTotal is { } t ? Formatos.Importe(t) : ""));
        datos.Add(("Concepto", f.Concepto));
        datos.Add(("Cuenta de gasto", f.CuentaGasto ?? ""));
        datos.Add(("Estado", f.Duplicada ? "Duplicada" : f.Contabilizada
            ? "Contabilizada" + (f.IdAsientoContable is int a ? $" (asiento {a.ToString(CultureInfo.InvariantCulture)})" : "")
            : "Sin contabilizar"));
        datos.Add(("PDF", f.RutaPdf.Length > 0 ? Path.GetFileName(f.RutaPdf) : "sin PDF"));
        if (motivo is not null) datos.Add(("Por qué se parece", motivo.Tipo switch
        {
            TipoDuplicada.MismaFechaYTotal => "misma fecha y mismo total, con otro número",
            _ => "mismo proveedor y mismo número",
        }));
        var pdf = f.RutaPdf.Length > 0 ? f.RutaPdf : null;
        return new FacturaSoloLecturaVM($"Factura {numero} de {ejercicio} (registro {registro})", datos.Where(x => x.Item2.Length > 0).ToList(), pdf,
            $"Solo lectura. Para cambiarla, cambia al ejercicio {ejercicio} en la barra de estado y búscala por su número o su registro.");
    }
}

/// <summary>Una línea de la factura en solo lectura.</summary>
public sealed record DatoFactura(string Etiqueta, string Valor);
