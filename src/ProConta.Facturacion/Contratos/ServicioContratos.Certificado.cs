using ProConta.Datos.Persistencia;
using ProConta.Informes;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Contratos;

/// <summary>El certificado de empadronamiento generado: dónde está, su documento en el gestor y a qué arrendatarios va.</summary>
public sealed record CertificadoGenerado(string Ruta, int IdDocumento, string NombreFichero, IReadOnlyList<TerceroContrato> Arrendatarios);

public sealed partial class ServicioContratos
{
    /// <summary>
    /// Firma electrónica del certificado de empadronamiento (contabilidad/modelos-tributarios/certificados/firma-digital-pdf), si la empresa tiene marcada
    /// «Firmar los certificados al generarlos»; null: la de la empresa con su certificado del almacén de Windows. Las pruebas ponen una con un certificado de prueba.
    /// </summary>
    public ProConta.Contabilidad.Certificados.FirmaCertificados? Firma { get; set; }

    /// <summary>
    /// Genera el certificado de alquiler para el empadronamiento de un contrato (facturacion/contratos/certificado-empadronamiento): PDF con los
    /// datos de la sociedad, del inmueble, de los arrendatarios y del contrato, guardado en el gestor documental (tipo Certificado) vinculado al
    /// contrato, a los arrendatarios y al activo. Cada vez se guarda una versión nueva del mismo documento, con la fecha del día.
    /// </summary>
    public async Task<Resultado<CertificadoGenerado>> GenerarCertificadoEmpadronamientoAsync(int id, Actor actor, ContextoSociedadEjercicio contexto)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<CertificadoGenerado>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para generar documentos de contratos.", ContratoAlquiler.RotuloDe(id), null,
                "Pídeselo a quien administra los permisos."));
        var c = await CargarAsync(id);
        if (c is null) return Resultado<CertificadoGenerado>.Fallo(new Error("Contratos.NoExiste", "El contrato ya no existe.", ContratoAlquiler.RotuloDe(id), "Otro operador lo ha eliminado.", "Actualiza el listado."));
        if (c.EsBaja || c.EstaDeBaja)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Contratos.CertificadoBaja", $"{c.Rotulo} {(c.EsBaja ? "es un acuerdo de baja" : "está de baja")}: no se certifica que los arrendatarios vivan en la vivienda.", c.Rotulo,
                null, "Genera el certificado desde el contrato vigente."));
        if (c.IdActivo is null)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Contratos.CertificadoSinInmueble", $"{c.Rotulo} no tiene inmueble.", c.Rotulo,
                "El certificado dice en qué vivienda residen los arrendatarios.", "Elige el inmueble en la ficha del contrato y guarda."));
        if (!c.Arrendatarios.Any())
            return Resultado<CertificadoGenerado>.Fallo(new Error("Contratos.CertificadoSinArrendatarios", $"{c.Rotulo} no tiene arrendatarios.", c.Rotulo,
                "El certificado es para empadronar a los arrendatarios.", "Añade los arrendatarios en la ficha del contrato y guarda."));
        if (HtmlAPdf is null)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Contratos.SinMotorPdf", "No puedo generar el PDF en este equipo.", c.Rotulo, "Falta el motor de PDF.", "Cierra y vuelve a abrir el programa."));

        if (await DatosCertificadoAsync(c, contexto) is not { } certificado)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Contratos.CertificadoSinInmueble", $"No encuentro el inmueble de {c.Rotulo}.", c.Rotulo, "Se ha eliminado el activo.", "Elige otro inmueble en la ficha del contrato."));
        var activo = certificado.Activo;
        var arrendatarios = certificado.Arrendatarios.ToList();
        var hoy = certificado.Fecha;
        if (CertificadoEmpadronamiento.Faltan(certificado) is { Count: > 0 } faltan)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Contratos.CertificadoIncompleto",
                $"Al certificado de {c.Rotulo} le {(faltan.Count == 1 ? "falta" : "faltan")} {string.Join(", ", faltan)}.", c.Rotulo,
                "El ayuntamiento lo rechazaría sin esos datos.", "Complétalos en la ficha de la empresa, del inmueble, de los arrendatarios o del contrato y vuelve a generarlo."));

        var quien = string.Join(", ", arrendatarios.Select(t => t.Nombre));
        var limpio = new string(quien.Where(ch => !Path.GetInvalidFileNameChars().Contains(ch)).ToArray()).Trim();
        if (limpio.Length > 60) limpio = limpio[..60].Trim();
        var nombre = $"Certificado empadronamiento {c.Id:0000} {limpio}.pdf";
        var titulo = $"Certificado de empadronamiento · {c.Rotulo} · {quien}";
        var vinculos = new List<ProConta.Documentos.Vinculo> { new(ProConta.Documentos.TiposEntidad.Contrato, c.Id, null, titulo) };
        foreach (var t in arrendatarios) vinculos.Add(new(ProConta.Documentos.TiposEntidad.Tercero, t.Id, null, t.Nombre));
        vinculos.Add(new(ProConta.Documentos.TiposEntidad.Activo, activo.Id, null, activo.Nombre));
        try
        {
            var bytes = await Task.Run(() => HtmlAPdf(CertificadoEmpadronamiento.Html(certificado)));
            // Siempre es definitivo: se firma si la empresa lo tiene activado; si no se puede, no se guarda (se espera firmado).
            var firma = Firma ?? new ProConta.Contabilidad.Certificados.FirmaCertificados(_bd, _reloj);
            ProConta.Contabilidad.Certificados.PdfFirmado? firmado = null;
            if (await firma.AlGenerarAsync(c.IdSociedad))
            {
                var f = await firma.FirmarAsync(c.IdSociedad, ProConta.Contabilidad.Certificados.TipoCertificado.Empadronamiento, bytes, c.Rotulo,
                    string.IsNullOrWhiteSpace(certificado.Lugar) ? null : certificado.Lugar);
                if (!f.EsCorrecto)
                    return Resultado<CertificadoGenerado>.Fallo(f.Error! with
                    {
                        Mensaje = "No he generado el certificado de empadronamiento porque no he podido firmarlo. " + f.Error!.Mensaje,
                        AccionCorrectora = f.Error.AccionCorrectora + " Si lo quieres sin firma, desmarca «Firmar los certificados al generarlos» en la ficha de la empresa.",
                    });
                firmado = f.Valor;
                bytes = firmado.Pdf;
            }
            var g = await new ProConta.Documentos.ServicioDocumentos(_bd, actor.Nombre, _reloj).GuardarAsync(new ProConta.Documentos.SolicitudDocumento(
                c.IdSociedad, "CERTIFICADO", titulo, "Contratos", nombre, hoy, hoy.Year, "CONTRATO", vinculos,
                Motivo: firmado is null ? "Certificado de empadronamiento generado" : "Certificado de empadronamiento generado y firmado", VersionSiMismoNombre: true), bytes);
            if (!g.EsCorrecto) return Resultado<CertificadoGenerado>.Fallo(g.Errores);
            // Los certificados de Contabilidad › Certificados con este documento dicen si su versión vigente está firmada.
            await _bd.EjecutarAsync(async s =>
            {
                await ProConta.Contabilidad.Certificados.FirmaCertificados.AnotarAsync(s, g.Valor.IdDocumento, firmado?.Fecha, firmado?.Firmante);
                return true;
            });
            return Resultado<CertificadoGenerado>.Correcto(new CertificadoGenerado(g.Valor.RutaCompleta, g.Valor.IdDocumento, nombre, arrendatarios));
        }
        catch (ErrorMotorPdf ex)
        {
            return Resultado<CertificadoGenerado>.Fallo(new Error("Contratos.PdfSinMotor", $"No he podido generar el PDF del certificado de {c.Rotulo}.", c.Rotulo,
                "El PDF se genera con el componente WebView2 de Microsoft Edge, y en este equipo falta o no ha arrancado.",
                "Cierra y vuelve a abrir el programa; si se repite, instala WebView2 desde " + ConversorHtmlPdf.UrlInstalador + ".", ErrorDeExcepcion.Tecnico(ex)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Resultado<CertificadoGenerado>.Fallo(ErrorDeExcepcion.Explicar(ex, "Contratos.NoGuardado", $"No he podido guardar el certificado de {c.Rotulo}.",
                "El fichero está abierto en otro programa, o la carpeta de documentos de la empresa no está disponible.",
                "Cierra el certificado si lo tienes abierto, comprueba la carpeta de documentos en Configuración › Parámetros y tablas › Empresas y repite.", c.Rotulo));
        }
    }

    /// <summary>Los datos del certificado de un contrato con la fecha de hoy; null si el contrato no tiene inmueble.</summary>
    private async Task<DatosCertificadoEmpadronamiento?> DatosCertificadoAsync(ContratoAlquiler c, ContextoSociedadEjercicio contexto)
    {
        var tipo = (await BibliotecaAsync()).Tipos.FirstOrDefault(t => t.Id == c.IdTipoContrato)
            ?? throw new InvalidOperationException($"El tipo de contrato {c.IdTipoContrato} ya no existe.");
        var datos = await DatosAsync(c, tipo, contexto.IdSociedadEjercicio);
        if (datos.Activo is not { } activo) return null;
        var arrendatarios = c.Arrendatarios.Select(p => datos.Tercero(p.IdTercero)).OfType<TerceroContrato>().ToList();
        return new DatosCertificadoEmpadronamiento(datos.Sociedad, activo, arrendatarios, c.FechaFirma, c.FechaInicio, c.FechaVencimiento,
            string.IsNullOrWhiteSpace(c.LugarFirma) ? activo.Municipio ?? "" : c.LugarFirma.Trim(), _reloj.Ahora.Date, c.Rotulo);
    }

    /// <summary>El HTML del certificado de un contrato tal como saldría hoy (la vista previa de Contabilidad › Certificados), aunque le falten datos.</summary>
    public async Task<string> HtmlCertificadoEmpadronamientoAsync(int id, ContextoSociedadEjercicio contexto)
    {
        var c = await CargarAsync(id) ?? throw new InvalidOperationException($"El contrato {ContratoAlquiler.RotuloDe(id)} ya no existe.");
        var d = await DatosCertificadoAsync(c, contexto) ?? throw new InvalidOperationException($"{c.Rotulo} no tiene inmueble: elígelo en la ficha del contrato.");
        return CertificadoEmpadronamiento.Html(d);
    }

    /// <summary>
    /// Los arrendatarios de los contratos de alta de la sociedad vigentes en algún momento del ejercicio y que no están de baja, con su inmueble y la
    /// renta: las filas del tipo «Empadronamiento» de Contabilidad › Certificados.
    /// </summary>
    public async Task<IReadOnlyList<ProConta.Contabilidad.Certificados.ArrendatarioEmpadronamiento>> ArrendatariosEmpadronamientoAsync(ContextoSociedadEjercicio contexto)
    {
        var desde = new DateTime(contexto.Ejercicio, 1, 1);
        var hasta = new DateTime(contexto.Ejercicio, 12, 31);
        var r = new List<ProConta.Contabilidad.Certificados.ArrendatarioEmpadronamiento>();
        foreach (var resumen in await ListarAsync(contexto.IdSociedad))
        {
            if (resumen.IdContratoOrigen is not null || resumen.Estado == EstadosContrato.Baja || resumen.FechaInicio is not { } inicio || inicio.Date > hasta) continue;
            if (resumen.FechaVencimiento is { } fin && fin.Date < desde) continue;
            if (await CargarAsync(resumen.Id) is not { IdActivo: not null, EsBaja: false, EstaDeBaja: false } c) continue;
            var personas = await _bd.EjecutarAsync<IReadOnlyList<(int Id, string Nombre, string Nif)>>(async s =>
            {
                var l = new List<(int, string, string)>();
                foreach (var p in c.Arrendatarios)
                    if (await s.ConsultarPrimeroAsync("SELECT Nombre, NIF FROM Terceros WHERE IdTercero = ?",
                        f => ((f.Texto("Nombre") ?? "").Trim(), (f.Texto("NIF") ?? "").Trim()), p.IdTercero) is var (n, nif) && n is not null)
                        l.Add((p.IdTercero, n, nif));
                return l;
            });
            foreach (var p in personas)
                r.Add(new(c.Id, c.Rotulo, string.IsNullOrWhiteSpace(resumen.Activo) ? "sin inmueble" : resumen.Activo.Trim(), p.Id, p.Nombre, p.Nif, c.Renta ?? 0m));
        }
        return r;
    }

    /// <summary>Arrendatarios del contrato con su nombre (para elegir a quién mandar el contrato o el certificado por WhatsApp).</summary>
    public Task<IReadOnlyList<(int IdTercero, string Nombre)>> ArrendatariosAsync(ContratoAlquiler c) => _bd.EjecutarAsync<IReadOnlyList<(int, string)>>(async s =>
    {
        var r = new List<(int, string)>();
        foreach (var p in c.Arrendatarios)
            if (await s.EscalarAsync("SELECT Nombre FROM Terceros WHERE IdTercero = ?", p.IdTercero) is string n) r.Add((p.IdTercero, n.Trim()));
        return r;
    });
}

/// <summary>
/// Los certificados de empadronamiento para Contabilidad › Certificados (tipo 7): lista los arrendatarios de los contratos vigentes, enseña la
/// vista previa y genera el PDF con el servicio de contratos (el mismo que el botón de la ficha del contrato).
/// </summary>
public sealed class FuenteEmpadronamientoContratos(ServicioContratos contratos) : ProConta.Contabilidad.Certificados.IFuenteEmpadronamiento
{
    public Task<IReadOnlyList<ProConta.Contabilidad.Certificados.ArrendatarioEmpadronamiento>> ArrendatariosAsync(ContextoSociedadEjercicio ctx, CancellationToken c = default) =>
        contratos.ArrendatariosEmpadronamientoAsync(ctx);

    public Task<string> HtmlAsync(int idContrato, ContextoSociedadEjercicio ctx) => contratos.HtmlCertificadoEmpadronamientoAsync(idContrato, ctx);

    public async Task<Resultado<(int IdDocumento, string Ruta)>> GenerarAsync(int idContrato, ContextoSociedadEjercicio ctx, Actor actor)
    {
        var r = await contratos.GenerarCertificadoEmpadronamientoAsync(idContrato, actor, ctx);
        return r.EsCorrecto ? Resultado<(int, string)>.Correcto((r.Valor.IdDocumento, r.Valor.Ruta)) : Resultado<(int, string)>.Fallo(r.Errores);
    }
}
