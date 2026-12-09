using ProConta.Facturacion.Contratos;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Contratos de alquiler sin base de datos (facturacion/contratos/generacion): cifras en letra, vencimiento, composición del documento
/// (fijas, opcionales, automáticas, una por avalista y propias), datos que faltan y la copia del texto generado. Datos sintéticos.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class ContratosTests
{
    // ---------- textos ----------

    [Theory]
    [InlineData(780, "SETECIENTOS OCHENTA EUROS")]
    [InlineData(1100, "MIL CIEN EUROS")]
    [InlineData(1, "UN EURO")]
    [InlineData(21, "VEINTIÚN EUROS")]
    [InlineData(2500.50, "DOS MIL QUINIENTOS EUROS CON CINCUENTA CÉNTIMOS")]
    [InlineData(1000000, "UN MILLÓN DE EUROS")]
    public void Euros_en_letra(decimal importe, string esperado) => Assert.Equal(esperado, TextosContrato.Euros(importe));

    [Fact]
    public void Letras_en_femenino_mensualidades_y_cifras()
    {
        Assert.Equal("una mensualidad", TextosContrato.Mensualidades(1));
        Assert.Equal("dos mensualidades", TextosContrato.Mensualidades(2));
        Assert.Equal("veintiuna", TextosContrato.EnLetra(21, Genero.Femenino));
        Assert.Equal("doscientas", TextosContrato.EnLetra(200, Genero.Femenino));
        Assert.Equal("siete", TextosContrato.EnLetra(7));
        Assert.Equal("1.100,00", TextosContrato.Cifra(1100m));
        Assert.Equal("1 de enero de 2027", TextosContrato.FechaLarga(new DateTime(2027, 1, 1)));
        Assert.Equal("Tercera", TextosContrato.Ordinal(3));
        Assert.Equal("IBI, Comunidad y Suministros", TextosContrato.Lista(["IBI", "Comunidad", "Suministros"]));
    }

    [Fact]
    public void Vencimiento_fianza_y_primera_revision()
    {
        var c = new ContratoAlquiler { FechaInicio = new DateTime(2027, 1, 1), DuracionAnios = 7, Renta = 780m, FianzaMensualidades = 1, GarantiaMensualidades = 2, Indice = IndicesContrato.Irav };
        Assert.Equal(new DateTime(2034, 1, 1), c.FechaVencimiento);
        Assert.Equal(780m, c.Fianza);
        Assert.Equal(1560m, c.Garantia);
        Assert.Equal(new DateTime(2028, 1, 1), c.FechaPrimeraRevision);

        c.DuracionAnios = null;
        Assert.Null(c.FechaVencimiento);
        c.Indice = IndicesContrato.Ninguno;
        Assert.Null(c.FechaPrimeraRevision);
    }

    // ---------- composición ----------

    private static TipoContrato Vivienda => new(1, "vivienda", "Alquiler de vivienda", "Contrato de arrendamiento de vivienda", "la vivienda", "como vivienda habitual", ["VIVIENDA"],
        7, 6, 30, 60, ClasesFormaPago.Recibo, IndicesContrato.Irav, false, 0m, 0m, 1, 1, ["IBI"], 1);

    private static TipoContrato Local => new(2, "local", "Alquiler de local", "Contrato de arrendamiento de local", "el local", "para uso distinto del de vivienda", ["LOCAL"],
        5, 12, 60, 90, ClasesFormaPago.Transferencia, IndicesContrato.Ipc, true, 21m, 19m, 2, 0, ["IBI", "Comunidad"], 2);

    private static BibliotecaContratos Biblioteca() => new(
        [Vivienda, Local],
        [new BloqueContrato(10, "objeto", "Objeto y destino", 1), new BloqueContrato(20, "renta", "Renta", 2), new BloqueContrato(30, "fianza", "Fianza", 3), new BloqueContrato(40, "vacio", "Bloque sin cláusulas", 4)],
        [
            new ClausulaBiblioteca(1, "OBJ", 10, ClasesClausula.Fija, "Destino", "Se arrienda {ElInmueble}.", [], null, true, 1),
            new ClausulaBiblioteca(2, "OCUP", 10, ClasesClausula.Opcional, "Ocupantes", "Como máximo {OcupantesLetra} personas.", ["vivienda"], null, false, 2),
            new ClausulaBiblioteca(3, "ANIM", 10, ClasesClausula.Opcional, "Animales", "Se prohíben los animales.", [], null, true, 3),
            new ClausulaBiblioteca(4, "REN", 20, ClasesClausula.Fija, "Importe", "La renta es de {RentaLetra} ({Renta} €).", [], null, true, 1),
            new ClausulaBiblioteca(5, "IVA", 20, ClasesClausula.Automatica, "IVA", "Más el {PorcentajeIva} % de IVA.", [], "ConIva", true, 2),
            new ClausulaBiblioteca(6, "RECIBO", 20, ClasesClausula.Automatica, "Recibo", "Se paga por recibo a la cuenta {IbanArrendatario}.", [], "FormaPago=Recibo", true, 3),
            new ClausulaBiblioteca(7, "TRANSF", 20, ClasesClausula.Automatica, "Transferencia", "Se paga por transferencia a {IbanArrendador}.", [], "FormaPago=Transferencia", true, 4),
            new ClausulaBiblioteca(8, "FIA", 30, ClasesClausula.Fija, "Fianza", "Fianza de {FianzaMensualidadesLetra}.", [], null, true, 1),
            new ClausulaBiblioteca(9, "AVAL", 30, ClasesClausula.Automatica, "Aval", "{NombreAvalista} responde solidariamente.", [], "PorCadaAvalista", true, 2),
        ]);

    private static DatosContrato Datos(TipoContrato tipo, string? clase, bool completo = true) => new(
        tipo,
        new SociedadContrato("Sociedad Sintética SL", "B12345674", "Calle Sintética 1, Barcelona", "930000000", "info@sintetica.test", completo ? "ES0000000000000000000000" : null,
            new PersonaFirma(90, "Ana Administradora", "00000000T")),
        new ActivoContrato(50, "Piso sintético", completo ? "Calle Prueba 2" : null, "Barcelona", "Barcelona", "0000000AA0000A0001AA", 70m, 80m, "C-1", "E-1", "D", "E"),
        new Dictionary<int, TerceroContrato>
        {
            [100] = new(100, "Pedro Inquilino", "11111111H", false, "Calle Uno 1", "600000001", "pedro@ejemplo.test", completo ? "ES1111111111111111111111" : null),
            [101] = new(101, "Inquilinos Sintéticos SL", "B87654323", true, "Calle Dos 2", null, null, null),
            [102] = new(102, "Laura Representante", "22222222J", false, "Calle Dos 2", null, null, null),
            [200] = new(200, "Avalista Primero", "33333333P", false, "Calle Tres 3", null, null, null),
            [201] = new(201, "Avalista Segundo", "X1234567L", false, "Calle Cuatro 4", null, null, null),
        },
        clase);

    private static ContratoAlquiler Contrato(TipoContrato tipo, params PersonaContrato[] personas)
    {
        var c = new ContratoAlquiler { IdSociedad = "T01", IdActivo = 50, LugarFirma = "Barcelona", FechaFirma = new DateTime(2026, 12, 15), FechaInicio = new DateTime(2027, 1, 1), Renta = 780m, Juzgado = "Barcelona", Ocupantes = 3 };
        c.AplicarTipo(tipo, 1);
        c.Personas = personas.Length > 0 ? [.. personas] : [new PersonaContrato(PapelesContrato.Arrendatario, 100)];
        return c;
    }

    [Fact]
    public void Fijas_y_opcionales_por_defecto()
    {
        var doc = ComposicionContrato.Componer(Contrato(Vivienda), Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo));
        var texto = doc.TextoPlano;
        Assert.Contains("Se arrienda la vivienda.", texto);
        Assert.Contains("Calle Prueba 2", texto);
        Assert.Contains("Se prohíben los animales.", texto);           // opcional marcada por defecto
        Assert.DoesNotContain("Como máximo", texto);                     // opcional sin marcar por defecto
        Assert.Contains("SETECIENTOS OCHENTA EUROS (780,00 €)", texto);
        Assert.Contains("Fianza de una mensualidad.", texto);
        Assert.DoesNotContain("Bloque sin cláusulas", texto);            // los bloques vacíos no salen
        Assert.Empty(doc.Faltan);
        Assert.False(doc.EsBorrador);
    }

    [Fact]
    public void Opcionales_marcadas_y_desmarcadas_en_el_contrato()
    {
        var c = Contrato(Vivienda);
        c.Marcadas[2] = true;
        c.Marcadas[3] = false;
        var texto = ComposicionContrato.Componer(c, Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo)).TextoPlano;
        Assert.Contains("Como máximo tres personas.", texto);
        Assert.DoesNotContain("Se prohíben los animales.", texto);
    }

    [Fact]
    public void Automaticas_segun_forma_de_pago_e_iva()
    {
        var vivienda = ComposicionContrato.Componer(Contrato(Vivienda), Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo)).TextoPlano;
        Assert.Contains("Se paga por recibo a la cuenta ES1111111111111111111111.", vivienda);
        Assert.DoesNotContain("transferencia", vivienda);
        Assert.DoesNotContain("IVA", vivienda);

        var local = ComposicionContrato.Componer(Contrato(Local), Biblioteca(), Datos(Local, ClasesFormaPago.Transferencia)).TextoPlano;
        Assert.Contains("Más el 21 % de IVA.", local);
        Assert.Contains("Se paga por transferencia a ES0000000000000000000000.", local);
        Assert.DoesNotContain("recibo", local);
        Assert.DoesNotContain("Como máximo", local);                     // la de ocupantes es solo de vivienda
        Assert.Contains("Fianza de dos mensualidades.", local);
    }

    [Fact]
    public void Una_clausula_y_una_firma_por_avalista()
    {
        var c = Contrato(Vivienda, new PersonaContrato(PapelesContrato.Arrendatario, 100), new PersonaContrato(PapelesContrato.Avalista, 200), new PersonaContrato(PapelesContrato.Avalista, 201));
        var doc = ComposicionContrato.Componer(c, Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo));
        Assert.Contains("Avalista Primero responde solidariamente.", doc.TextoPlano);
        Assert.Contains("Avalista Segundo responde solidariamente.", doc.TextoPlano);
        Assert.Contains("en calidad de avalista", doc.TextoPlano);
        Assert.Contains("NIE X1234567L", doc.TextoPlano);
        Assert.Equal(2, doc.Avalistas);
        Assert.Equal(4, doc.Firmas.Count);                               // sociedad, arrendatario y dos avalistas

        var sin = ComposicionContrato.Componer(Contrato(Vivienda), Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo));
        Assert.DoesNotContain("responde solidariamente", sin.TextoPlano);
    }

    [Fact]
    public void Clausulas_propias_numeradas_tras_las_del_bloque()
    {
        var c = Contrato(Vivienda);
        c.Propias = [new ClausulaPropia(10, "Trastero", "El trastero número 4 se incluye en el arrendamiento.")];
        var doc = ComposicionContrato.Componer(c, Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo));
        var propia = Assert.Single(doc.Parrafos, p => p.Propia);
        Assert.Equal("1.3. El trastero número 4 se incluye en el arrendamiento.", propia.TextoPlano.Trim());
        var delBloque = doc.Parrafos.Where(p => p.Tipo == TipoParrafo.Clausula && p.Numero?.StartsWith("1.", StringComparison.Ordinal) == true).ToList();
        Assert.Same(propia, delBloque[^1]);
        Assert.Equal(1, doc.Propias);
    }

    [Fact]
    public void Empresa_arrendataria_firma_su_representante()
    {
        var c = Contrato(Vivienda, new PersonaContrato(PapelesContrato.Arrendatario, 101, 102));
        var doc = ComposicionContrato.Componer(c, Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo));
        // Requisito del propietario 2026-12-09 20:10: la empresa sale «representada por» otro tercero persona física, con su DNI, y firma esa persona.
        Assert.Contains("Inquilinos Sintéticos SL, con NIF B87654323 y domicilio en Calle Dos 2, representada por Laura Representante, con DNI 22222222J", doc.TextoPlano);
        Assert.Equal(["Laura Representante, por Inquilinos Sintéticos SL"], doc.Firmas.Single(f => f.Papel == "La parte arrendataria").Lineas);
        Assert.DoesNotContain(doc.Faltan, f => f.Campo == "Representante");

        var sinRepresentante = ComposicionContrato.Componer(Contrato(Vivienda, new PersonaContrato(PapelesContrato.Arrendatario, 101)), Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo));
        Assert.Contains(sinRepresentante.Faltan, f => f.Origen == OrigenDato.Contrato && f.Campo == "Representante");
    }

    [Fact]
    public void Faltan_dicen_donde_se_completa_cada_dato()
    {
        var c = Contrato(Vivienda);
        c.Renta = null;
        c.FechaInicio = null;
        var doc = ComposicionContrato.Componer(c, Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo, completo: false));
        Assert.True(doc.EsBorrador);
        Assert.Contains(doc.Faltan, f => f.Origen == OrigenDato.Contrato && f.Campo == nameof(ContratoAlquiler.Renta));
        Assert.Contains(doc.Faltan, f => f.Origen == OrigenDato.Activo && f.Campo == "Direccion" && f.IdEntidad == 50);
        Assert.Contains(doc.Faltan, f => f.Origen == OrigenDato.Tercero && f.Campo == "IBAN" && f.IdEntidad == 100);
        // Un mismo dato que falta en varias cláusulas se pide una sola vez.
        Assert.Single(doc.Faltan, f => f.Campo == nameof(ContratoAlquiler.Renta));
        Assert.Contains(doc.Parrafos.SelectMany(p => p.Segmentos), s => s.Falta is not null);
    }

    [Fact]
    public void El_texto_generado_no_cambia_si_cambia_la_biblioteca()
    {
        var c = Contrato(Vivienda);
        var generado = ComposicionContrato.Componer(c, Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo));
        var json = generado.ComoJson();

        // Se cambia el texto de una cláusula de la biblioteca después de generar.
        var b = Biblioteca();
        var cambiada = b with { Clausulas = b.Clausulas.Select(x => x.Id == 1 ? x with { Texto = "Texto nuevo de la biblioteca." } : x).ToList() };
        var nuevo = ComposicionContrato.Componer(c, cambiada, Datos(Vivienda, ClasesFormaPago.Recibo));
        Assert.Contains("Texto nuevo de la biblioteca.", nuevo.TextoPlano);

        var guardado = DocumentoContrato.DesdeJson(json);
        Assert.NotNull(guardado);
        Assert.Equal(generado.TextoPlano, guardado!.TextoPlano);
        Assert.DoesNotContain("Texto nuevo de la biblioteca.", guardado.TextoPlano);
    }

    [Fact]
    public void Word_y_html_salen_con_la_marca_de_borrador_solo_si_faltan_datos()
    {
        var completo = ComposicionContrato.Componer(Contrato(Vivienda), Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo));
        var c = Contrato(Vivienda);
        c.Renta = null;
        var borrador = ComposicionContrato.Componer(c, Biblioteca(), Datos(Vivienda, ClasesFormaPago.Recibo));

        Assert.DoesNotContain("BORRADOR", SalidaContrato.Html(completo));
        Assert.Contains("BORRADOR", SalidaContrato.Html(borrador));

        var word = SalidaContrato.Word(completo);
        Assert.True(word.Length > 1000);
        Assert.Equal((byte)'P', word[0]);                                // un .docx es un zip
        Assert.Equal((byte)'K', word[1]);
        using var ms = new MemoryStream(SalidaContrato.Word(borrador));
        using var paquete = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(ms, false);
        Assert.Contains("BORRADOR", paquete.MainDocumentPart!.HeaderParts.Single().Header!.OuterXml);
    }
}
