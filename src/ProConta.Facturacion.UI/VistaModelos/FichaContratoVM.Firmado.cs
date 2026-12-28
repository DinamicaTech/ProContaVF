using System.Windows.Input;
using ProConta.Facturacion.Contratos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// Contratos ya firmados fuera del programa (facturacion/contratos/generacion/generar-contratos-a-partir-de-pdf): «Adjuntar el contrato firmado…»
/// guarda el PDF firmado en Documentos y deja el contrato «Firmado»; «Enlazar con la programada…» lo une con la factura programada que ya existía.
/// </summary>
public sealed partial class FichaContratoVM
{
    private ICommand? _adjuntarFirmado, _enlazarProgramada;

    public ICommand AdjuntarFirmadoCommand => _adjuntarFirmado ??= new ComandoDelegado(() => _ = AdjuntarFirmadoAsync(), () => _puedeEditar && !_cargando && !EsBaja);
    public ICommand EnlazarProgramadaCommand => _enlazarProgramada ??= new ComandoDelegado(() => _ = EnlazarProgramadaAsync(),
        () => _puedeEditar && !_cargando && !EsBaja && _original.IdFacturaProgramada is null);

    private async Task AdjuntarFirmadoAsync()
    {
        if ((_tieneCambios || _original.EsNuevo) && !await GuardarAsync()) return;
        var ruta = _modulo.Dialogos.PedirRutaAbrir($"Contrato firmado de {_original.Rotulo}", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PDF (*.pdf)|*.pdf");
        if (ruta is null) return;
        var r = await _servicio.AdjuntarFirmadoAsync(_original.Id, ruta, _modulo.Servicios.Actor);
        if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he adjuntado el contrato firmado", r.Errores); return; }
        if (await _servicio.CargarAsync(_original.Id) is { } c) await Mostrar(c);
        _modulo.ContratoGuardado(this, false);
        _modulo.Avisar($"Contrato firmado guardado en Documentos, vinculado al contrato, a los firmantes y al activo. {_original.Rotulo} queda «Firmado».");
    }

    private async Task EnlazarProgramadaAsync()
    {
        if ((_tieneCambios || _original.EsNuevo) && !await GuardarAsync()) return;
        var c = _original;
        // Solo las que tienen alguna línea del activo del contrato: así la lista es corta y no se enlaza la de otro inquilino por error.
        var todas = await _servicio.ProgramadasElegiblesAsync(c);
        var candidatas = todas.Where(p => p.IdContratoEnlazado is null && p.Activos.Contains(c.IdActivo ?? -1)).Take(4).ToList();
        if (candidatas.Count == 0)
        {
            _modulo.Dialogos.Preguntar("Enlazar con la programada", $"No encuentro ninguna factura programada libre del activo de {c.Rotulo}.",
                ["Solo se proponen las programadas con alguna línea de ese activo que no estén ya enlazadas con otro contrato.",
                 "Pon el activo en la línea del alquiler de la programada (Facturación › Facturas programadas) y vuelve a pulsar «Enlazar con la programada…»."],
                AvisoErrores.Entendido);
            return;
        }
        var o = _modulo.Dialogos.Preguntar("Enlazar con la programada", $"¿Con qué factura programada enlazo {c.Rotulo}?",
            ["El contrato queda unido a ella para la revisión de la renta y la baja; no se crea otra programada ni la primera factura."],
            [.. candidatas.Select((p, i) => new OpcionMensaje(p.Texto, $"Enlaza el contrato con {p.Rotulo}", Principal: i == 0)), new OpcionMensaje("Cancelar", "No hace nada", Cancelar: true)]);
        if (o < 0 || o >= candidatas.Count) return;
        var r = await _servicio.EnlazarProgramadaAsync(c.Id, candidatas[o].Id, c.Version, _modulo.Servicios.Actor);
        if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he enlazado la factura programada", r.Errores); return; }
        if (await _servicio.CargarAsync(c.Id) is { } nuevo) await Mostrar(nuevo);
        _modulo.ContratoGuardado(this, false);
        _modulo.Avisar($"{c.Rotulo} enlazado con la factura programada {candidatas[o].Rotulo}.");
    }
}
