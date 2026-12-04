using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.VeriFactu;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Organizacion.Sociedades;
using ProConta.Pruebas.Access;
using ProConta.Terceros;
using ProConta.Terceros.Roles;
using Xunit.Abstractions;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// AEAT real con trampas para la batería: altera el siguiente registro antes de enviarlo (rechazo), descarta la respuesta del siguiente
/// envío ya recibido por la AEAT (comunicación dudosa con el registro dentro) o simula que el siguiente envío no sale (red cortada).
/// Cada trampa vale para un solo envío.
/// </summary>
[Trait("Area", "Facturacion")]
internal sealed class AeatConTrampas(IClienteAeatVeriFactu real) : IClienteAeatVeriFactu
{
    public Func<RegistroAltaVeriFactu, RegistroAltaVeriFactu>? Alterar { get; set; }
    public bool PerderRespuesta { get; set; }
    public bool NoTransmitir { get; set; }
    public int Altas { get; private set; }
    public int Reenvios { get; private set; }

    public RespuestaAeatVeriFactu EnviarAlta(RegistroAltaVeriFactu registro, ConfiguracionEnvioVeriFactu configuracion)
    {
        if (NoTransmitir)
        {
            NoTransmitir = false;
            return new RespuestaAeatVeriFactu { FalloComunicacion = true, CodigoError = "PRUEBA", DescripcionError = "Red cortada a propósito por la batería: no ha salido nada." };
        }
        Altas++;
        if (Alterar is { } alterar)
        {
            Alterar = null;
            registro = alterar(registro);
        }
        var r = real.EnviarAlta(registro, configuracion);
        if (!PerderRespuesta) return r;
        PerderRespuesta = false;
        return r with
        {
            FalloComunicacion = true, RespuestaCompleta = null, Csv = null, EstadoEnvioBiblioteca = null, CodigoError = "PRUEBA",
            DescripcionError = $"Respuesta descartada a propósito por la batería (la AEAT había contestado {r.EstadoEnvioBiblioteca}, CSV {r.Csv}).",
        };
    }

    public RespuestaAeatVeriFactu Reenviar(RegistroAltaVeriFactu registro, string? xmlOriginal, ConfiguracionEnvioVeriFactu configuracion)
    {
        Reenvios++;
        return real.Reenviar(registro, xmlOriginal, configuracion);
    }

    public RespuestaConsultaVeriFactu Consultar(ConsultaFacturaVeriFactu consulta, ConfiguracionEnvioVeriFactu configuracion) => real.Consultar(consulta, configuracion);
}

/// <summary>
/// Batería de casos 1–17 de facturacion/verifactu («Lo que necesita el corte», «Casos») contra el entorno de pruebas de la AEAT
/// (facturacion/verifactu/paso-a-produccion 2026-12-04). Usa una copia de pruebas con datos sintéticos y el NIF y el certificado de la
/// empresa que se prueba, y deja un informe en Markdown con el resultado y el CSV de cada caso.
/// <para>Solo corre a propósito: sin PROCONTA_VERIFACTU_HUELLA no hace nada. Variables: PROCONTA_VERIFACTU_HUELLA (huella del certificado
/// instalado), PROCONTA_VERIFACTU_NIF y PROCONTA_VERIFACTU_EMISOR (NIF y razón social de la empresa), PROCONTA_VERIFACTU_CARPETA (carpeta de
/// datos; la cadena de pruebas va en su subcarpeta PRUEBAS), PROCONTA_VERIFACTU_CLIENTE_NIF y PROCONTA_VERIFACTU_CLIENTE (cliente censado;
/// por defecto, la propia empresa) y PROCONTA_VERIFACTU_INFORME (ruta del informe; por defecto, en la carpeta de datos). Nunca envía a
/// producción: la copia es de pruebas y la empresa está en Pruebas, y se comprueba antes de enviar nada.</para>
/// </summary>
[Trait("Categoria", "AeatPruebas")]
[Trait("Area", "Facturacion")]
public sealed class BateriaVeriFactuAeatTests(ITestOutputHelper salida) : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("bateria.verifactu");
    private readonly RelojFijo _reloj = new(DateTime.Now);
    private readonly List<CasoBateria> _casos = [];
    private IBaseDatos _bd = null!;
    private ContextoSociedadEjercicio _ctx = null!;
    private int _idCliente, _idMostrador;
    private string _serie = "";
    private DateTime _inicio;
    private AeatConTrampas _aeat = null!;

    public void Dispose() => _copia.Dispose();

    private sealed record CasoBateria(string Caso, string Que, string Esperado, string Obtenido, bool Bien, string? Factura = null, string? Csv = null);

    private static string? Variable(string nombre) => Environment.GetEnvironmentVariable(nombre) is { Length: > 0 } v ? v.Trim() : null;

    [Fact]
    public async Task Bateria_de_casos_1_a_17_en_el_entorno_de_pruebas_de_la_AEAT()
    {
        if (Variable("PROCONTA_VERIFACTU_HUELLA") is not { } huella) return;
        var nif = Variable("PROCONTA_VERIFACTU_NIF") ?? throw new InvalidOperationException("Falta PROCONTA_VERIFACTU_NIF.");
        var emisor = Variable("PROCONTA_VERIFACTU_EMISOR") ?? throw new InvalidOperationException("Falta PROCONTA_VERIFACTU_EMISOR.");
        var carpeta = Variable("PROCONTA_VERIFACTU_CARPETA") ?? throw new InvalidOperationException("Falta PROCONTA_VERIFACTU_CARPETA.");
        await PrepararAsync(huella, nif, emisor, carpeta);

        // Nunca a producción: la configuración tiene que salir completa y en Pruebas antes de enviar nada.
        var estado = await new LectorConfiguracionVeriFactu(_bd).ObtenerAsync("T01");
        Assert.True(estado.Completa, string.Join(" ", estado.Faltas));
        Assert.Equal(EntornoVeriFactu.Pruebas, estado.Configuracion!.Entorno);

        _aeat = new AeatConTrampas(new ClienteAeatBiblioteca());
        var servicio = Servicio(_bd);

        await CasoAsync("1", "F1 con un tipo de IVA", "ACEPTADO, con CSV, huella encadenada a la anterior y URL de validación", async () =>
        {
            var anterior = await UltimaHuellaAsync();
            var v = await EmitirAsync(servicio, "Caso 1: factura ordinaria", [Linea(1000m)]);
            var e = await EnvioAsync(v.Factura!.IdFactura);
            var bien = e.Resultado == "ACEPTADO" && !string.IsNullOrEmpty(e.Csv) && !string.IsNullOrEmpty(e.Url) && (anterior is null || e.HuellaAnterior == anterior);
            return (bien, $"{e.Resultado}; huella anterior {(anterior is null ? "(primera de la cadena)" : e.HuellaAnterior == anterior ? "= la del último registro" : "DISTINTA de la del último registro")}; URL {e.Url}", v.Factura.NumeroFactura, e.Csv);
        });

        await CasoAsync("2", "Varios tipos de IVA y retención; recargo de equivalencia", "ACEPTADO; desglose agrupado por tipo; la retención no va en el registro ni resta del total; con recargo, error antes de enviar (aún no se contabiliza)", async () =>
        {
            var lineas = new[] { Linea(500m), Linea(300m), Linea(200m, 10m) };
            var v = await EmitirAsync(servicio, "Caso 2: varios tipos y retención", lineas, f => f.TipoRetencion = 15m);
            var e = await EnvioAsync(v.Factura!.IdFactura);
            var desgloses = Regex.Matches(e.Xml ?? "", "<[^/>]*DetalleDesglose>").Count;
            var esperado = lineas.Sum(l => l.BaseImponible.Valor + l.CuotaIva.Valor);
            // El recargo de equivalencia aún no se contabiliza: la validación lo frena antes de numerar y no se envía nada.
            var b = await BorradorAsync(servicio, "Caso 2: con recargo (no debe salir)", [Linea(100m, recargo: 5.2m)]);
            var r = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);
            var frenada = r.Factura is null && r.Incidencias.Any(i => i.Codigo == "Contabilizacion.RecargoNoAdmitido") && (await IntentosAsync(b.IdFactura)) == 0;
            await servicio.EliminarBorradorAsync(b.IdFactura, (await servicio.ObtenerAsync(b.IdFactura))!.Version, _actor);
            var bien = e.Resultado == "ACEPTADO" && desgloses == 2 && Total(e.Xml) == esperado && frenada;
            return (bien, $"{e.Resultado}; {desgloses} líneas de desglose; ImporteTotal {Total(e.Xml)} (bases + cuotas = {esperado}, sin restar la retención del 15 %); " +
                $"con recargo {(frenada ? "frenada antes de numerar, nada enviado" : "NO frenada")}", v.Factura.NumeroFactura, e.Csv);
        });

        await CasoAsync("3", "Factura con suplidos", "ACEPTADO; el suplido no va en el desglose ni en el total del registro, sí en el de la factura", async () =>
        {
            var v = await EmitirAsync(servicio, "Caso 3: con suplido", [Linea(400m), Linea(60m, 0m, suplido: true)]);
            var e = await EnvioAsync(v.Factura!.IdFactura);
            var bien = e.Resultado == "ACEPTADO" && Total(e.Xml) == 484m && v.Factura.Totales.ImporteTotal.Valor == 544m;
            return (bien, $"{e.Resultado}; total del registro {Total(e.Xml)}; total de la factura {v.Factura.Totales.ImporteTotal.Valor}", v.Factura.NumeroFactura, e.Csv);
        });

        await CasoAsync("4", "Descuentos por porcentaje e importe fijo", "ACEPTADO; los importes de la BD y del XML coinciden", async () =>
        {
            var v = await EmitirAsync(servicio, "Caso 4: descuentos", [Linea(250m, descuento: 10m), Linea(120m, descuentoImporte: 20m)]);
            var e = await EnvioAsync(v.Factura!.IdFactura);
            var bd = v.Factura.Lineas.Sum(l => l.BaseImponible.Valor + l.CuotaIva.Valor);
            var bien = e.Resultado == "ACEPTADO" && Total(e.Xml) == bd;
            return (bien, $"{e.Resultado}; total en la BD {bd}; ImporteTotal del XML {Total(e.Xml)}", v.Factura.NumeroFactura, e.Csv);
        });

        await CasoAsync("5", "Factura a cero", "Pide confirmar la advertencia y, confirmada, ACEPTADO", async () =>
        {
            var b = await BorradorAsync(servicio, "Caso 5: factura a cero", [Linea(0m)]);
            var sinConfirmar = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);
            var aviso = sinConfirmar.SoloAvisos && sinConfirmar.Incidencias.Any(i => i.Codigo == Incidencia.ImporteCero);
            var v = await servicio.ValidarAsync(b.IdFactura, (await servicio.ObtenerAsync(b.IdFactura))!.Version, _actor, aceptarAvisos: true);
            var e = await EnvioAsync(b.IdFactura);
            return (aviso && e.Resultado == "ACEPTADO", $"advertencia {(aviso ? "mostrada" : "NO mostrada")}; {e.Resultado}", v.Factura?.NumeroFactura, e.Csv);
        });

        await CasoAsync("6", "Exenta (E1) y no sujeta (N2); tipo de IVA en una exenta", "ACEPTADO; con tipo en una exenta, error antes de enviar", async () =>
        {
            var exenta = Linea(300m, 0m);
            exenta.CausaExencion = "E1";
            exenta.Recalcular();
            var noSujeta = Linea(150m, 0m);
            noSujeta.CalificacionOperacion = "N2";
            noSujeta.Recalcular();
            var v = await EmitirAsync(servicio, "Caso 6: exenta y no sujeta", [exenta, noSujeta]);
            var e = await EnvioAsync(v.Factura!.IdFactura);
            var mala = Linea(100m, 21m);
            mala.CausaExencion = "E1";
            mala.Recalcular();
            var b = await BorradorAsync(servicio, "Caso 6: exenta con IVA (no debe salir)", [mala]);
            var r = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);
            var frenada = r.Factura is null && r.Incidencias.Any(i => i.Codigo == "Facturas.ExentaConTipo") && (await IntentosAsync(b.IdFactura)) == 0;
            await servicio.EliminarBorradorAsync(b.IdFactura, (await servicio.ObtenerAsync(b.IdFactura))!.Version, _actor);
            return (e.Resultado == "ACEPTADO" && frenada, $"{e.Resultado}; exenta con IVA {(frenada ? "frenada antes de numerar, nada enviado" : "NO frenada")}", v.Factura.NumeroFactura, e.Csv);
        });

        FacturaVenta? simplificada = null;
        await CasoAsync("7", "Simplificada F2 y su rectificativa", "F2 ACEPTADO; su rectificativa es R5 y ACEPTADO", async () =>
        {
            var v = await EmitirAsync(servicio, "Caso 7: simplificada", [Linea(50m)], f => { f.TipoFactura = "F2"; f.IdCliente = _idMostrador; });
            var e = await EnvioAsync(v.Factura!.IdFactura);
            simplificada = v.Factura;
            var rect = await servicio.CrearRectificativaAsync(v.Factura.IdFactura, "Caso 7: rectificativa de la simplificada", _ctx, _actor);
            Assert.True(rect.EsCorrecto, rect.Error?.ToString());
            var vr = await servicio.ValidarAsync(rect.Valor!.IdFactura, rect.Valor.Version, _actor, aceptarAvisos: true);
            var er = await EnvioAsync(rect.Valor.IdFactura);
            var bien = e.Resultado == "ACEPTADO" && rect.Valor.TipoFactura == "R5" && er.Resultado == "ACEPTADO";
            return (bien, $"F2 {e.Resultado} (CSV {e.Csv}); rectificativa {rect.Valor.TipoFactura} {vr.Factura?.NumeroFactura} {er.Resultado} (CSV {er.Csv})", v.Factura.NumeroFactura, e.Csv);
        });

        await CasoAsync("8", "Rectificativa R4 por diferencias", "ACEPTADO con la factura rectificada informada; la original pasa a Rectificada; borrar el borrador la devuelve a Validada", async () =>
        {
            var o = await EmitirAsync(servicio, "Caso 8: original", [Linea(800m)]);
            var original = o.Factura!;
            // Primero: borrar el borrador de una rectificativa devuelve la original a Validada.
            var tanteo = await servicio.CrearRectificativaAsync(original.IdFactura, "Caso 8: rectificativa que se borra", _ctx, _actor, "R4");
            var enPendiente = (await servicio.ObtenerAsync(original.IdFactura))!.Estado;
            await servicio.EliminarBorradorAsync(tanteo.Valor!.IdFactura, tanteo.Valor.Version, _actor);
            var trasBorrar = (await servicio.ObtenerAsync(original.IdFactura))!.Estado;
            var rect = await servicio.CrearRectificativaAsync(original.IdFactura, "Caso 8: rectificativa por diferencias", _ctx, _actor, "R4");
            var vr = await servicio.ValidarAsync(rect.Valor!.IdFactura, rect.Valor.Version, _actor, aceptarAvisos: true);
            var er = await EnvioAsync(rect.Valor.IdFactura);
            var informada = (er.Xml ?? "").Contains(original.NumeroFactura!, StringComparison.Ordinal) && Regex.IsMatch(er.Xml ?? "", "<[^>]*TipoRectificativa>I<");
            var final = (await servicio.ObtenerAsync(original.IdFactura))!.Estado;
            var bien = er.Resultado == "ACEPTADO" && informada && enPendiente == EstadoFactura.RectificacionPendiente && trasBorrar == EstadoFactura.Validada && final == EstadoFactura.Rectificada;
            return (bien, $"{vr.Factura?.NumeroFactura} {er.Resultado}; original {original.NumeroFactura} {(informada ? "informada" : "NO informada")} (por diferencias); " +
                $"original: {enPendiente} → borrar el borrador → {trasBorrar} → al aceptarse → {final}", vr.Factura?.NumeroFactura, er.Csv);
        });

        await CasoAsync("9", "Rechazo de la AEAT", "RECHAZADO con el motivo; la factura sigue pendiente; tras consultar vuelve a borrador y se valida de nuevo con su número", async () =>
        {
            var b = await BorradorAsync(servicio, "Caso 9: rechazo de la AEAT", [Linea(90m)]);
            // El programa frena antes de numerar lo que la AEAT rechazaría; para forzar un rechazo se manda con un NIF de emisor que el certificado no representa.
            _aeat.Alterar = r => r with { NifEmisor = "B12345674" };
            var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);
            var e = await EnvioAsync(b.IdFactura);
            var pendiente = v.PendienteAeat;
            var vuelta = await servicio.VolverABorradorAsync(b.IdFactura, _actor);
            var otra = await servicio.ValidarAsync(b.IdFactura, (await servicio.ObtenerAsync(b.IdFactura))!.Version, _actor);
            var e2 = await EnvioAsync(b.IdFactura);
            var bien = e.Resultado == "RECHAZADO" && pendiente && vuelta.Valor?.Desenlace == DesenlaceVolverABorrador.Borrador
                && e2.Resultado == "ACEPTADO" && otra.Factura?.NumeroFactura == v.Factura?.NumeroFactura;
            return (bien, $"{e.Resultado}: «{e.Mensaje}»; {(pendiente ? "sigue pendiente" : "NO queda pendiente")}; volver a borrador: {vuelta.Valor?.Desenlace} ({vuelta.Valor?.Mensaje}); " +
                $"validada de nuevo: {e2.Resultado} con el número {otra.Factura?.NumeroFactura}", v.Factura?.NumeroFactura, e2.Csv);
        });

        await CasoAsync("10", "Error previo al envío (certificado no encontrado)", "No se numera ni se transmite nada; el mensaje dice qué hacer", async () =>
        {
            var sinCertificado = Servicio(_bd, new LectorConfiguracionVeriFactu(_bd, (_, _) => null));
            var b = await BorradorAsync(sinCertificado, "Caso 10: sin certificado (no debe salir)", [Linea(70m)]);
            var v = await sinCertificado.ValidarAsync(b.IdFactura, b.Version, _actor);
            var mensaje = string.Join(" ", v.Incidencias.Select(i => i.Mensaje));
            var bien = v.Factura is null && (await IntentosAsync(b.IdFactura)) == 0 && mensaje.Contains("certificado", StringComparison.OrdinalIgnoreCase);
            await servicio.EliminarBorradorAsync(b.IdFactura, (await servicio.ObtenerAsync(b.IdFactura))!.Version, _actor);
            return (bien, $"{(v.Factura is null ? "sin numerar" : "NUMERADA")}, nada transmitido; mensaje: «{mensaje}»", null, null);
        });

        await CasoAsync("11", "Comunicación dudosa con la AEAT ya en posesión del registro", "COMUNICACION_DUDOSA; el reintento reenvía el mismo registro y queda ACEPTADO o ACEPTADO_DUPLICADO, sin alta nueva ni otra huella", async () =>
        {
            var b = await BorradorAsync(servicio, "Caso 11: comunicación dudosa", [Linea(110m)]);
            _aeat.PerderRespuesta = true;
            var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);
            var e1 = await EnvioAsync(b.IdFactura);
            var (altas, reenvios) = (_aeat.Altas, _aeat.Reenvios);
            var r = await servicio.EnviarAVeriFactuAsync(b.IdFactura, _actor);
            var e2 = await EnvioAsync(b.IdFactura);
            var mismoRegistro = _aeat.Altas == altas && _aeat.Reenvios == reenvios + 1 && e2.Huella == e1.Huella;
            // Riesgo conocido de la biblioteca (facturacion/verifactu 2026-11-30 10:43): un duplicado sin CSV puede deshacer el eslabón local.
            // La siguiente factura tiene que encadenar con la de este caso.
            var siguiente = await EmitirAsync(servicio, "Caso 11: siguiente de la cadena", [Linea(115m)]);
            var es = await EnvioAsync(siguiente.Factura!.IdFactura);
            var cadena = es.HuellaAnterior == e1.Huella && es.Resultado == "ACEPTADO";
            var bien = e1.Resultado == "COMUNICACION_DUDOSA" && v.PendienteAeat && e2.Resultado is "ACEPTADO" or "ACEPTADO_DUPLICADO" && mismoRegistro
                && r.Factura?.Estado == EstadoFactura.Validada && cadena;
            return (bien, $"intento 1 {e1.Resultado}; reintento {e2.Resultado} (duplicado {e2.EstadoDuplicado ?? "no"}); {(mismoRegistro ? "mismo registro y misma huella" : "OTRO registro")}; factura {r.Factura?.Estado}; " +
                $"la siguiente ({siguiente.Factura.NumeroFactura}, {es.Resultado}) {(cadena ? "encadena con ella" : "NO encadena con ella: la biblioteca ha deshecho el eslabón")}",
                v.Factura?.NumeroFactura, e2.Csv ?? e1.Csv);
        });

        await CasoAsync("12", "Duplicado de un registro aceptado", "Reenviar un registro aceptado: la AEAT lo da por duplicado aceptado y cuenta como éxito", async () =>
        {
            var v = await EmitirAsync(servicio, "Caso 12: duplicado", [Linea(130m)]);
            var e = await EnvioAsync(v.Factura!.IdFactura);
            var r = new ClienteAeatBiblioteca().Reenviar(TraductorVeriFactu.Traducir(v.Factura), e.Xml, estado.Configuracion);
            var c = ClasificadorVeriFactu.Clasificar(r);
            return (c.Estado == EstadoEnvioVeriFactu.AceptadoDuplicado, $"primer envío {e.Resultado}; reenvío: {TextosVeriFactu.Codigo(c.Estado)} (duplicado {c.EstadoDuplicado}). " +
                "El duplicado de un registro anulado no se puede provocar (no hay anulación registral): lo cubre la prueba Sin_respuesta_de_la_AEAT_o_con_el_registro_anulado_sigue_pendiente.",
                v.Factura.NumeroFactura, e.Csv);
        });

        await CasoAsync("13", "Volver a borrador una pendiente", "Encontrada → queda validada; rechazada → vuelve (caso 9); no encontrada → espera 5 minutos y después vuelve", async () =>
        {
            // Encontrada: la AEAT la tiene, pero se perdió la respuesta.
            var b1 = await BorradorAsync(servicio, "Caso 13: pendiente que la AEAT tiene", [Linea(140m)]);
            _aeat.PerderRespuesta = true;
            var v1 = await servicio.ValidarAsync(b1.IdFactura, b1.Version, _actor);
            var encontrada = await servicio.VolverABorradorAsync(b1.IdFactura, _actor);
            // No encontrada: el envío no llegó a salir.
            var b2 = await BorradorAsync(servicio, "Caso 13: pendiente que la AEAT no tiene", [Linea(150m)]);
            _aeat.NoTransmitir = true;
            var v2 = await servicio.ValidarAsync(b2.IdFactura, b2.Version, _actor);
            var antes = await servicio.VolverABorradorAsync(b2.IdFactura, _actor);
            _reloj.Ahora = _reloj.Ahora.AddMinutes(6);
            var despues = await servicio.VolverABorradorAsync(b2.IdFactura, _actor);
            var otra = await servicio.ValidarAsync(b2.IdFactura, (await servicio.ObtenerAsync(b2.IdFactura))!.Version, _actor);
            var e2 = await EnvioAsync(b2.IdFactura);
            var bien = encontrada.Valor?.Desenlace == DesenlaceVolverABorrador.Validada && antes.Valor?.Desenlace == DesenlaceVolverABorrador.Esperar
                && despues.Valor?.Desenlace == DesenlaceVolverABorrador.Borrador && e2.Resultado == "ACEPTADO" && otra.Factura?.NumeroFactura == v2.Factura?.NumeroFactura;
            return (bien, $"encontrada ({v1.Factura?.NumeroFactura}): {encontrada.Valor?.Desenlace}; no encontrada ({v2.Factura?.NumeroFactura}): antes de 5 min {antes.Valor?.Desenlace}, " +
                $"después {despues.Valor?.Desenlace}, validada de nuevo {e2.Resultado}. «Sin respuesta» de la consulta lo cubre la prueba Sin_respuesta_de_la_AEAT_o_con_el_registro_anulado_sigue_pendiente.",
                v2.Factura?.NumeroFactura, e2.Csv);
        });

        await CasoAsync("14", "Dos sesiones validando a la vez en la misma serie", "Números consecutivos sin huecos y cadena sin bifurcar", async () =>
        {
            var otraSesion = Servicio(_copia.Bd());
            var b1 = await BorradorAsync(servicio, "Caso 14: sesión A", [Linea(160m)]);
            var b2 = await BorradorAsync(otraSesion, "Caso 14: sesión B", [Linea(170m)]);
            var anterior = await UltimaHuellaAsync();
            var resultados = await Task.WhenAll(
                Task.Run(() => servicio.ValidarAsync(b1.IdFactura, b1.Version, _actor)),
                Task.Run(() => otraSesion.ValidarAsync(b2.IdFactura, b2.Version, new Actor("bateria.otra.sesion"))));
            var envios = new[] { await EnvioAsync(b1.IdFactura), await EnvioAsync(b2.IdFactura) }.OrderBy(x => x.Enviado).ToList();
            var numeros = resultados.Select(r => r.Factura?.NumeroFactura).OrderBy(n => n, StringComparer.Ordinal).ToList();
            var consecutivos = numeros.All(n => n is not null) && Correlativo(numeros[1]!) == Correlativo(numeros[0]!) + 1;
            var cadena = envios[0].HuellaAnterior == anterior && envios[1].HuellaAnterior == envios[0].Huella;
            var bien = envios.All(x => x.Resultado == "ACEPTADO") && consecutivos && cadena;
            return (bien, $"{string.Join(" y ", numeros)} {(consecutivos ? "consecutivos" : "NO consecutivos")}; {string.Join(", ", envios.Select(x => x.Resultado))}; " +
                $"cadena {(cadena ? "lineal (la segunda encadena con la primera)" : "BIFURCADA")}", string.Join(", ", numeros), string.Join(", ", envios.Select(x => x.Csv)));
        });

        // 15 a 17 no dependen de lo que conteste la AEAT: los cubren pruebas automáticas con la AEAT simulada y la pantalla.
        _casos.Add(new("15", "Programadas en lote con validación automática", "Un rechazo no detiene el lote",
            "Cubierto por la prueba En_un_lote_de_programadas_un_rechazo_no_detiene_a_las_demas (AEAT simulada).", true));
        _casos.Add(new("16", "Fallo de PDF o de correo tras la aceptación", "La factura sigue validada; regenerar el PDF no cambia número, huella ni QR",
            "Cubierto por Aceptada_su_PDF_lleva_el_QR_del_envio_aceptado_y_regenerarlo_no_lo_cambia y Pendiente_de_la_AEAT_su_PDF_es_temporal_sin_QR_y_no_se_envia_por_correo (entrega 3).", true));
        _casos.Add(new("17", "Empresa en Pruebas; pasar a Producción", "Marca de pruebas en pantalla y PDF; pasar a Producción exige la confirmación de administrador",
            "Marca: Aceptada_en_el_entorno_de_pruebas_lleva_la_marca_de_pruebas_y_sin_URL_guardada_se_calcula (entrega 3). Producción: Pasar_a_produccion_es_de_administrador_comprueba_todo_y_nombra_la_empresa y " +
            "No_vuelve_a_pruebas_si_ya_envio_algo_en_produccion_ni_pasa_si_la_aeat_no_responde (Compras).", true));

        var informe = Variable("PROCONTA_VERIFACTU_INFORME") ?? Path.Combine(carpeta, $"bateria-verifactu-{_reloj.Ahora:yyyyMMdd-HHmm}.md");
        await File.WriteAllTextAsync(informe, Informe(emisor, nif, estado.Configuracion.CarpetaDatos), new UTF8Encoding(false));
        salida.WriteLine($"Informe en {informe}");
        foreach (var c in _casos) salida.WriteLine($"{c.Caso} {(c.Bien ? "OK" : "FALLA")} · {c.Factura} · CSV {c.Csv} · {c.Obtenido}");
        Assert.True(_casos.All(c => c.Bien), "Fallan: " + string.Join(" | ", _casos.Where(c => !c.Bien).Select(c => $"{c.Caso}: {c.Obtenido}")));
    }

    private async Task CasoAsync(string caso, string que, string esperado, Func<Task<(bool Bien, string Obtenido, string? Factura, string? Csv)>> ejecutar)
    {
        try
        {
            var (bien, obtenido, factura, csv) = await ejecutar();
            _casos.Add(new(caso, que, esperado, obtenido, bien, factura, csv));
        }
        catch (Exception ex)
        {
            _casos.Add(new(caso, que, esperado, $"Excepción: {ex.GetType().Name}: {ex.Message}", false));
        }
    }

    private string Informe(string emisor, string nif, string carpeta)
    {
        static string C(string? t) => (t ?? "").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        var sb = new StringBuilder();
        sb.AppendLine($"# Batería de VeriFactu contra el entorno de pruebas de la AEAT");
        sb.AppendLine();
        sb.AppendLine($"- Fecha: {_inicio:dd/MM/yyyy HH:mm} (al empezar)");
        sb.AppendLine($"- Emisor: {emisor} (NIF {nif}), entorno PRUEBAS");
        sb.AppendLine($"- Biblioteca VeriFactu {ClienteAeatBiblioteca.VersionBiblioteca}; cadena de pruebas en {carpeta}");
        sb.AppendLine($"- Resultado: {_casos.Count(c => c.Bien)} de {_casos.Count} casos bien");
        sb.AppendLine();
        sb.AppendLine("| Caso | Qué | Esperado | Obtenido | Factura | CSV | Bien |");
        sb.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var c in _casos)
            sb.AppendLine($"| {c.Caso} | {C(c.Que)} | {C(c.Esperado)} | {C(c.Obtenido)} | {C(c.Factura)} | {C(c.Csv)} | {(c.Bien ? "Sí" : "**No**")} |");
        sb.AppendLine();
        sb.AppendLine("Para comprobar en el portal de pruebas de la AEAT (Sede › VeriFactu › entorno de pruebas › consulta de facturas emitidas): casos 1, 8 y 11, por su número de factura y su CSV.");
        return sb.ToString();
    }

    /// <summary>Contador de la factura: lo que sigue al prefijo de la serie (el prefijo también lleva cifras, BT + fecha y hora).</summary>
    private long Correlativo(string numero) => long.Parse(numero[_serie.Length..], CultureInfo.InvariantCulture);

    private static decimal? Total(string? xml) =>
        Regex.Match(xml ?? "", "<[^>]*ImporteTotal>([-0-9.]+)<") is { Success: true } m ? decimal.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    private sealed record EnvioLeido(short Numero, string? Resultado, string? Mensaje, string? Csv, string? Huella, string? HuellaAnterior, string? Url, string? Xml,
        string? EstadoDuplicado, DateTime? Enviado);

    /// <summary>Último intento de la factura, con su respuesta.</summary>
    private async Task<EnvioLeido> EnvioAsync(int idFactura) =>
        (await _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT e.NumeroIntento, r.ResultCode, r.ResultMessage, r.CSV, e.Huella, e.HuellaAnterior, e.URLValidacion, e.XMLSolicitud, r.EstadoRegistroDuplicado, e.FechaHoraEnvio " +
            "FROM VeriFactuEnvios AS e LEFT JOIN VeriFactuRespuestas AS r ON r.IdEnvio = e.IdEnvio WHERE e.IdFactura = ? ORDER BY e.NumeroIntento DESC",
            x => new EnvioLeido((short)x.Entero("NumeroIntento"), x.Texto("ResultCode"), x.Texto("ResultMessage"), x.Texto("CSV"), x.Texto("Huella"), x.Texto("HuellaAnterior"),
                x.Texto("URLValidacion"), x.Texto("XMLSolicitud"), x.Texto("EstadoRegistroDuplicado"), x.FechaNula("FechaHoraEnvio")), idFactura)))
        .FirstOrDefault() ?? new EnvioLeido(0, null, null, null, null, null, null, null, null, null);

    private Task<int> IntentosAsync(int idFactura) =>
        _bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM VeriFactuEnvios WHERE IdFactura = ?", idFactura), CultureInfo.InvariantCulture));

    /// <summary>Huella del último registro aceptado de la cadena (null si aún no hay ninguno en esta copia).</summary>
    private Task<string?> UltimaHuellaAsync() =>
        _bd.EjecutarAsync(async s => await s.EscalarAsync(
            "SELECT TOP 1 e.Huella FROM VeriFactuEnvios AS e INNER JOIN VeriFactuRespuestas AS r ON r.IdEnvio = e.IdEnvio " +
            "WHERE r.ResultCode IN ('ACEPTADO', 'ACEPTADO_DUPLICADO') AND e.Huella Is Not Null ORDER BY e.FechaHoraEnvio DESC, e.IdEnvio DESC") as string);

    private static LineaFacturaVenta Linea(decimal precio, decimal iva = 21m, decimal descuento = 0m, decimal descuentoImporte = 0m, decimal recargo = 0m, bool suplido = false)
    {
        var l = new LineaFacturaVenta
        {
            Nombre = suplido ? "Suplido" : "Servicio", PrecioUnitario = precio, TipoIva = iva, DescuentoPorcentaje = descuento, DescuentoImporte = descuentoImporte,
            TipoRecargo = recargo, EsSuplido = suplido, CuentaContable = "7520001",
        };
        l.Recalcular();
        return l;
    }

    private ServicioFacturas Servicio(IBaseDatos bd, LectorConfiguracionVeriFactu? lector = null)
    {
        var cuentas = new CatalogoCuentasAccess(bd);
        var roles = new ServicioRoles(bd, cuentas);
        var sociedades = new ServicioSociedadesAccess(bd);
        return new ServicioFacturas(bd, sociedades, new RepositorioTercerosAccess(bd, _reloj), roles, cuentas,
            new ContabilizadorVentas(bd, new MotorAsientosAccess(bd, reloj: _reloj), cuentas, roles, sociedades, _reloj), reloj: _reloj,
            veriFactu: new ServicioVeriFactu(bd, _aeat, lector, _reloj));
    }

    private async Task<FacturaVenta> BorradorAsync(ServicioFacturas servicio, string descripcion, IEnumerable<LineaFacturaVenta> lineas, Action<FacturaVenta>? ajustar = null)
    {
        var f = (await servicio.NuevoBorradorAsync(_ctx)).Valor!;
        f.IdCliente = _idCliente;
        f.Descripcion = descripcion;
        foreach (var l in lineas) f.AnadirLinea(l);
        ajustar?.Invoke(f);
        var b = await servicio.GuardarBorradorAsync(f, _actor);
        Assert.True(b.EsCorrecto, b.Error?.ToString());
        return b.Valor!;
    }

    private async Task<ResultadoValidacion> EmitirAsync(ServicioFacturas servicio, string descripcion, IEnumerable<LineaFacturaVenta> lineas, Action<FacturaVenta>? ajustar = null)
    {
        var b = await BorradorAsync(servicio, descripcion, lineas, ajustar);
        var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor, aceptarAvisos: true);
        Assert.True(v.Factura is not null, string.Join(" ", v.Incidencias.Select(i => i.Mensaje)));
        return v;
    }

    private async Task PrepararAsync(string huella, string nif, string emisor, string carpeta)
    {
        _bd = _copia.Bd();
        var ejercicio = _reloj.Ahora.Year;
        _ctx = new ContextoSociedadEjercicio("T01", 9001, ejercicio);
        var cuentas = new CatalogoCuentasAccess(_bd);
        var roles = new ServicioRoles(_bd, cuentas);

        await DatosSinteticos.SociedadAsync(_bd, "T01", emisor, nif);
        await _bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET DireccionFiscal = ?, CodigoPostalFiscal = ?, PoblacionFiscal = ? WHERE IdSociedad = ?", "Calle de pruebas 1", "08001", "Barcelona", "T01"));
        await DatosSinteticos.EjercicioAsync(_bd, 9001, "T01", ejercicio);
        await DatosSinteticos.TiposIvaAsync(_bd, 21m, 10m, 0m);
        await _bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaSuplido = ? WHERE IdSociedadEjercicio = ?", "5550001", 9001));
        // Serie única por ejecución: la AEAT de pruebas guarda todo lo recibido y un número repetido sería un duplicado.
        _inicio = _reloj.Ahora;
        var serie = _serie = "BT" + _reloj.Ahora.ToString("yyMMddHHmm", CultureInfo.InvariantCulture);
        await _bd.EjecutarAsync(async s =>
        {
            foreach (var (tipo, descripcion, rect) in new[] { ("F1", "Factura", false), ("F2", "Factura simplificada", false), ("R1", "Rectificativa (art. 80.1, 2 y 6)", true),
                         ("R4", "Rectificativa (resto)", true), ("R5", "Rectificativa de simplificada", true) })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = ?", tipo)) == 0)
                    await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES (?, ?, ?)", tipo, descripcion, rect);
            foreach (var (id, nombre) in new[] { ((byte)0, "Pendiente de validar"), ((byte)1, "Validada"), ((byte)2, "Rectificada"), ((byte)3, "Borrador"), ((byte)4, "Rectificación pendiente") })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM EstadosFactura WHERE IdEstado = ?", id)) == 0)
                    await s.EjecutarAsync("INSERT INTO EstadosFactura (IdEstado, Nombre, EsModificable, EsTerminal) VALUES (?, ?, ?, ?)", id, nombre, id == 3, id == 2);
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Batería VeriFactu", 1, 99999, serie, false, true);
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Rectificativas de la batería", 1, 99999, "R" + serie, true, false);
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Configuracion")) == 0)
                await s.EjecutarAsync("INSERT INTO Configuracion (IdConfiguracion, VeriFactuActivo) VALUES (?, ?)", (byte)1, true);
            await s.EjecutarAsync("UPDATE Configuracion SET VeriFactuActivo = ?, RutaDatosVeriFactu = ?, SistemaInformaticoNombreRazon = ?, SistemaInformaticoNIF = ?, " +
                "SistemaInformaticoNombre = ?, SistemaId = ?, SistemaInformaticoVersion = ?, SistemaInformaticoNumeroInstalacion = ?",
                true, carpeta, emisor, nif, "ProContaVF", "PV", "1.0", "PRUEBAS-AEAT-01");
            if (s.LeerEsquema().ExisteColumna("Configuracion", "EntornoPruebas"))
                await s.EjecutarAsync("UPDATE Configuracion SET EntornoPruebas = ?", true);
            await s.EjecutarAsync("INSERT INTO VeriFactuConfiguracion (IdVeriFactuConfiguracion, IdSociedad, CertificateThumbprint, Entorno) VALUES (?, ?, ?, ?)",
                9001, "T01", huella, "PRUEBAS");
            return 0;
        });

        foreach (var (codigo, nombre) in new[] { ("4300001", "Cliente de pruebas"), ("4300002", "Clientes de mostrador"), ("7520001", "Ingresos"), ("4770021", "IVA 21"),
                     ("4770010", "IVA 10"), ("4770000", "IVA 0"), ("4775052", "Recargo 5,2"), ("4730000", "Retenciones"), ("5550001", "Suplidos") })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);
        var repositorio = new RepositorioTercerosAccess(_bd, _reloj);
        var t = await repositorio.GuardarAsync(new Tercero
        {
            TipoPersona = TipoPersona.Juridica, RazonSocial = Variable("PROCONTA_VERIFACTU_CLIENTE") ?? emisor, Nif = Variable("PROCONTA_VERIFACTU_CLIENTE_NIF") ?? nif,
            Direccion = "Calle de pruebas 2", CodigoPostal = "08001", Poblacion = "Barcelona", Pais = "724",
        }, _actor);
        Assert.True(t.EsCorrecto, t.Error?.ToString());
        _idCliente = (await roles.AsegurarClienteAsync(t.Valor!.IdTercero)).Valor;
        Assert.True((await roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, _idCliente, "T01", (await cuentas.ResolverAsync(_ctx, "4300001")).Valor!.IdIdentidadContable)).EsCorrecto);
        Assert.True((await roles.AsignarCuentaAsync(ClaseCuentaRol.Retencion, _idCliente, "T01", (await cuentas.ResolverAsync(_ctx, "4730000")).Valor!.IdIdentidadContable)).EsCorrecto);
        var m = await repositorio.GuardarAsync(new Tercero { TipoPersona = TipoPersona.Fisica, NombrePersona = "Cliente de mostrador", Pais = "724" }, _actor);
        Assert.True(m.EsCorrecto, m.Error?.ToString());
        _idMostrador = (await roles.AsegurarClienteAsync(m.Valor!.IdTercero)).Valor;
        Assert.True((await roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, _idMostrador, "T01", (await cuentas.ResolverAsync(_ctx, "4300002")).Valor!.IdIdentidadContable)).EsCorrecto);
    }
}
