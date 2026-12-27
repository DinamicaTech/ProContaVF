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

        var tipo = (await BibliotecaAsync()).Tipos.FirstOrDefault(t => t.Id == c.IdTipoContrato);
        var datos = await DatosAsync(c, tipo ?? throw new InvalidOperationException($"El tipo de contrato {c.IdTipoContrato} no existe."), contexto.IdSociedadEjercicio);
        if (datos.Activo is not { } activo)
            return Resultado<CertificadoGenerado>.Fallo(new Error("Contratos.CertificadoSinInmueble", $"No encuentro el inmueble de {c.Rotulo}.", c.Rotulo, "Se ha eliminado el activo.", "Elige otro inmueble en la ficha del contrato."));
        var arrendatarios = c.Arrendatarios.Select(p => datos.Tercero(p.IdTercero)).OfType<TerceroContrato>().ToList();
        var hoy = _reloj.Ahora.Date;
        var certificado = new DatosCertificadoEmpadronamiento(datos.Sociedad, activo, arrendatarios, c.FechaFirma, c.FechaInicio, c.FechaVencimiento,
            string.IsNullOrWhiteSpace(c.LugarFirma) ? activo.Municipio ?? "" : c.LugarFirma.Trim(), hoy, c.Rotulo);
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
            var g = await new ProConta.Documentos.ServicioDocumentos(_bd, actor.Nombre, _reloj).GuardarAsync(new ProConta.Documentos.SolicitudDocumento(
                c.IdSociedad, "CERTIFICADO", titulo, "Contratos", nombre, hoy, hoy.Year, "CONTRATO", vinculos, Motivo: "Certificado de empadronamiento generado",
                VersionSiMismoNombre: true), bytes);
            if (!g.EsCorrecto) return Resultado<CertificadoGenerado>.Fallo(g.Errores);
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

    /// <summary>Arrendatarios del contrato con su nombre (para elegir a quién mandar el contrato o el certificado por WhatsApp).</summary>
    public Task<IReadOnlyList<(int IdTercero, string Nombre)>> ArrendatariosAsync(ContratoAlquiler c) => _bd.EjecutarAsync<IReadOnlyList<(int, string)>>(async s =>
    {
        var r = new List<(int, string)>();
        foreach (var p in c.Arrendatarios)
            if (await s.EscalarAsync("SELECT Nombre FROM Terceros WHERE IdTercero = ?", p.IdTercero) is string n) r.Add((p.IdTercero, n.Trim()));
        return r;
    });
}
