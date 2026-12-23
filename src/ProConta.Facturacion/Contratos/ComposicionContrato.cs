namespace ProConta.Facturacion.Contratos;

/// <summary>
/// Compone el documento de un contrato (facturacion/contratos/generacion) a partir de las secciones de su tipo: las especiales Título, Reunidos y
/// Manifiestan, sin numerar; después «Cláusulas» y cada sección con su ordinal y sus cláusulas numeradas n.m; el cierre, el resumen y las firmas.
/// Sin BD: recibe el contrato, la biblioteca y los datos de fuera, y devuelve el documento con la lista de lo que falta, que solo recoge los datos
/// que usan las cláusulas que salen (propietario 2026-12-10 10:12).
/// </summary>
public static class ComposicionContrato
{
    public static DocumentoContrato Componer(ContratoAlquiler c, BibliotecaContratos biblioteca, DatosContrato d) => new Compositor(c, biblioteca, d).Componer();

    /// <summary>
    /// Vista previa de un texto de cláusula con los datos del contrato abierto (editor de cláusula): un párrafo por repetición (por firmante o por
    /// avalista), con los huecos de lo que falta.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<SegmentoContrato>> Previa(string texto, ContratoAlquiler c, BibliotecaContratos biblioteca, DatosContrato d) =>
        new Compositor(c, biblioteca, d).Repetir(texto, null);

    /// <summary>
    /// Qué cláusulas del tipo salen en el contrato: las fijas, las opcionales marcadas y las automáticas cuya condición se cumple. Las que se
    /// repiten por avalista o firmante salen si hay alguno.
    /// </summary>
    public static bool Sale(ClausulaBiblioteca cl, ContratoAlquiler c, TipoContrato tipo, string? claseFormaPago) =>
        cl.EsFija || (cl.EsOpcional && c.EstaMarcada(cl)) || (cl.EsAutomatica && Cumple(cl.Condicion, c, tipo, claseFormaPago));

    /// <summary>Si se cumple la condición de una cláusula automática.</summary>
    public static bool Cumple(string? condicion, ContratoAlquiler c, TipoContrato tipo, string? claseFormaPago)
    {
        var (nombre, valor) = (condicion ?? "").Split('=', 2) is [var n, var v] ? (n.Trim(), v.Trim()) : ((condicion ?? "").Trim(), "");
        return nombre.ToUpperInvariant() switch
        {
            "" => true,
            "CONIVA" => c.ConIva,
            "FORMAPAGO" => string.Equals(claseFormaPago, valor, StringComparison.OrdinalIgnoreCase),
            "INDICE" => string.Equals(c.Indice, valor, StringComparison.OrdinalIgnoreCase),
            "CONINDICE" => !string.IsNullOrEmpty(c.Indice),
            "CONGARANTIA" => c.GarantiaMensualidades > 0,
            "CONAVALISTAS" or "PORCADAAVALISTA" => c.Avalistas.Any(),
            "TIPO" => string.Equals(tipo.Codigo, valor, StringComparison.OrdinalIgnoreCase),
            // Acuerdo de baja (facturacion/contratos/baja-de-contrato): en un contrato de alta no se cumple ninguna.
            "FIANZA" => c.Baja is { } b && string.Equals(b.DestinoFianza, valor, StringComparison.OrdinalIgnoreCase),
            "CONRETENCION" => c.Baja is { DestinoFianza: DestinosFianza.Devolucion, Retenido: > 0 },
            "SINRETENCION" => c.Baja is { DestinoFianza: DestinosFianza.Devolucion, Retenido: 0 },
            "CONDESPERFECTOS" => c.Baja is { ConDesperfectos: true },
            "SINDESPERFECTOS" => c.Baja is { ConDesperfectos: false },
            "CONPENDIENTE" => c.Baja is { ImportePendiente: > 0 },
            "SINPENDIENTE" => c.Baja is not null and not { ImportePendiente: > 0 },
            "CONCONTINUIDAD" => c.Baja is { ConContinuidad: true },
            "SINCONTINUIDAD" => c.Baja is { ConContinuidad: false },
            _ => false,
        };
    }

    /// <summary>Explicación de una condición para la pestaña Cláusulas: «si la forma de pago es recibo domiciliado».</summary>
    public static string ExplicarCondicion(string? condicion) => (condicion ?? "").Trim() switch
    {
        var s when s.Equals("ConIva", StringComparison.OrdinalIgnoreCase) => "si la renta lleva IVA",
        var s when s.StartsWith("FormaPago=", StringComparison.OrdinalIgnoreCase) => "si la forma de pago es " + (s[10..].Equals("Recibo", StringComparison.OrdinalIgnoreCase) ? "recibo domiciliado" : "transferencia"),
        var s when s.StartsWith("Indice=", StringComparison.OrdinalIgnoreCase) => "si el índice de revisión es " + s[7..],
        var s when s.Equals("ConIndice", StringComparison.OrdinalIgnoreCase) => "si la renta se revisa con un índice",
        var s when s.Equals("ConGarantia", StringComparison.OrdinalIgnoreCase) => "si hay garantía adicional",
        var s when s.Equals("ConAvalistas", StringComparison.OrdinalIgnoreCase) => "si hay avalistas",
        var s when s.Equals("PorCadaAvalista", StringComparison.OrdinalIgnoreCase) => "una por cada avalista",
        var s when s.StartsWith("Tipo=", StringComparison.OrdinalIgnoreCase) => "en los contratos de " + s[5..],
        var s when CamposContrato.CondicionesBaja.FirstOrDefault(x => x.Condicion.Equals(s, StringComparison.OrdinalIgnoreCase)) is { Condicion: not null } x
            => char.ToLowerInvariant(x.Texto[0]) + x.Texto[1..],
        var s => s,
    };

    /// <summary>«DNI», «NIE» o «NIF» según el documento y si es una empresa.</summary>
    public static string EtiquetaIdentidad(string? nif, bool esEmpresa)
    {
        if (esEmpresa) return "NIF";
        var n = (nif ?? "").Trim().ToUpperInvariant();
        return n.Length > 0 && n[0] is 'X' or 'Y' or 'Z' ? "NIE" : "DNI";
    }

    /// <summary>Persona en cuyo nombre se rellena una repetición: el arrendatario (con su representante si es empresa) o el avalista.</summary>
    private sealed record Persona(string Papel, PersonaContrato P, TerceroContrato T);

    private sealed class Compositor(ContratoAlquiler c, BibliotecaContratos b, DatosContrato d)
    {
        private readonly List<ParrafoContrato> _parrafos = [];
        private readonly List<DatoQueFalta> _faltan = [];
        private readonly TipoContrato _tipo = d.Tipo;

        private static SegmentoContrato Fijo(string texto) => new(texto);
        private static SegmentoContrato Negrita(string texto) => new(texto, Negrita: true);

        /// <summary>Un dato: si está vacío, el hueco «falta: …» y se apunta en la lista.</summary>
        private SegmentoContrato Dato(string? valor, DatoQueFalta? siFalta)
        {
            if (!string.IsNullOrWhiteSpace(valor)) return new(valor.Trim(), EsDato: true);
            if (siFalta is null) return new("", EsDato: true);
            Apuntar(siFalta);
            return new("falta: " + siFalta.Etiqueta, EsDato: true, Falta: siFalta);
        }

        private void Apuntar(DatoQueFalta f)
        {
            if (!_faltan.Any(x => x.Origen == f.Origen && x.Campo == f.Campo && x.IdEntidad == f.IdEntidad)) _faltan.Add(f);
        }

        private void Parrafo(TipoParrafo tipo, params SegmentoContrato[] s) => _parrafos.Add(new(tipo, Compactar(s)));

        private static List<SegmentoContrato> Compactar(IEnumerable<SegmentoContrato> segmentos)
        {
            var r = new List<SegmentoContrato>();
            foreach (var s in segmentos)
            {
                if (s.Texto.Length == 0 && s.Falta is null) continue;
                if (r.Count > 0 && !s.EsDato && r[^1] is { EsDato: false } ant && ant.Negrita == s.Negrita) r[^1] = ant with { Texto = ant.Texto + s.Texto };
                else r.Add(s);
            }
            return r;
        }

        private static DatoQueFalta FaltaContrato(string etiqueta, string campo) => new(etiqueta, OrigenDato.Contrato, campo);
        private DatoQueFalta FaltaActivo(string etiqueta, string campo) => new(etiqueta, OrigenDato.Activo, campo, d.Activo?.Id);
        private static DatoQueFalta FaltaTercero(TerceroContrato t, string etiqueta, string campo) => new($"{etiqueta} de {t.Nombre}", OrigenDato.Tercero, campo, t.Id);
        private static DatoQueFalta FaltaSociedad(string etiqueta, string campo) => new(etiqueta, OrigenDato.Sociedad, campo);
        private static DatoQueFalta FaltaArrendatario => FaltaContrato("Al menos un firmante (arrendatario)", "Arrendatarios");

        private List<Persona> Personas(string papel) =>
            c.Personas.Where(p => p.Papel == papel).Select(p => (p, T: d.Tercero(p.IdTercero))).Where(x => x.T is not null)
                .Select(x => new Persona(papel == PapelesContrato.Avalista ? CamposContrato.Avalista : CamposContrato.Firmante, x.p, x.T!)).ToList();

        public DocumentoContrato Componer()
        {
            var arrendatarios = Personas(PapelesContrato.Arrendatario);
            var avalistas = Personas(PapelesContrato.Avalista);
            int nb = 0, total = 0, propias = 0;
            var empezadas = false;
            foreach (var seccion in b.Secciones(_tipo.Id))
            {
                var cuerpo = new List<(List<SegmentoContrato> Seg, bool Propia)>();
                foreach (var cl in b.De(seccion.Id))
                    if (Sale(cl, c, _tipo, d.ClaseFormaPago))
                        cuerpo.AddRange(Repetir(cl.Texto, cl.Condicion).Select(x => (x.ToList(), false)));
                foreach (var pr in c.Propias.Where(x => x.IdBloque == seccion.Id && !string.IsNullOrWhiteSpace(x.Texto)))
                    cuerpo.AddRange(Repetir(pr.Texto.Trim(), null).Select(x => (x.ToList(), true)));
                if (cuerpo.Count == 0) continue;

                if (seccion.EsEspecial)
                {
                    // Título: la primera cláusula es el título del documento y la segunda el subtítulo; las demás, párrafos normales.
                    var esTitulo = seccion.Especial == SeccionesEspeciales.Titulo;
                    if (!esTitulo) _parrafos.Add(new(TipoParrafo.Seccion, [new(seccion.Titulo)]));
                    for (var i = 0; i < cuerpo.Count; i++)
                    {
                        var tipo = !esTitulo ? TipoParrafo.Normal : i == 0 ? TipoParrafo.Titulo : i == 1 ? TipoParrafo.Subtitulo : TipoParrafo.Normal;
                        if (cuerpo[i].Propia) propias++;
                        _parrafos.Add(new(tipo, Compactar(cuerpo[i].Seg), null, cuerpo[i].Propia));
                    }
                    continue;
                }

                if (!empezadas) { _parrafos.Add(new(TipoParrafo.Seccion, [new("Cláusulas")])); empezadas = true; }
                nb++;
                _parrafos.Add(new(TipoParrafo.Seccion, [new($"{TextosContrato.Ordinal(nb)}. {seccion.Titulo}")]));
                for (var i = 0; i < cuerpo.Count; i++)
                {
                    total++;
                    if (cuerpo[i].Propia) propias++;
                    _parrafos.Add(new(TipoParrafo.Clausula, Compactar(cuerpo[i].Seg), $"{nb}.{i + 1}.", cuerpo[i].Propia));
                }
            }
            if (arrendatarios.Count == 0) Apuntar(FaltaArrendatario);

            Parrafo(TipoParrafo.Normal, Fijo($"Y en prueba de conformidad, las partes firman este {(c.EsBaja ? "acuerdo" : "contrato")} por duplicado en el lugar y la fecha del encabezamiento."));

            // Resumen de lo más relevante, antes de las firmas (propietario 2026-12-10 10:12); en un acuerdo de baja, el de la baja.
            if (c.Baja is { } baja) ResumenBaja(baja);
            else Resumen();

            // Un recuadro de firma por persona que firma (propietario 2026-12-10 10:12): el firmante de la sociedad, cada arrendatario
            // (o quien firma por la empresa) y cada avalista, con su nombre y en calidad de qué firma.
            var s = d.Sociedad;
            var firmas = new List<FirmaContrato> { new("Por la parte arrendadora", [s.Firmante?.Nombre ?? "", $"en representación de {s.Nombre}"]) };
            foreach (var x in arrendatarios)
            {
                if (x.T.EsEmpresa)
                {
                    var rep = d.Tercero(x.P.IdTerceroRepresentante);
                    firmas.Add(new("Por la parte arrendataria", [rep?.Nombre ?? "", $"en representación de {x.T.Nombre}"]));
                }
                else firmas.Add(new("La parte arrendataria", [x.T.Nombre, string.IsNullOrWhiteSpace(x.T.Nif) ? "" : $"{EtiquetaIdentidad(x.T.Nif, false)} {x.T.Nif}"]));
            }
            firmas.AddRange(avalistas.Select(x => new FirmaContrato("Avalista", [x.T.Nombre, string.IsNullOrWhiteSpace(x.T.Nif) ? "" : $"{EtiquetaIdentidad(x.T.Nif, false)} {x.T.Nif}"])));
            return new DocumentoContrato(_tipo.Titulo, _parrafos, firmas, _faltan, nb, total, propias, avalistas.Count);
        }

        /// <summary>
        /// Rellena un texto: una vez, o una por firmante o por avalista si tiene sus campos. Sin firmantes, la de firmante deja el hueco de que
        /// falta uno; sin avalistas, la de avalista no sale.
        /// </summary>
        public List<List<SegmentoContrato>> Repetir(string texto, string? condicion)
        {
            var r = new List<List<SegmentoContrato>>();
            switch (CamposContrato.Repeticion(texto, condicion))
            {
                case CamposContrato.Firmante:
                    var arr = Personas(PapelesContrato.Arrendatario);
                    if (arr.Count == 0) { Apuntar(FaltaArrendatario); r.Add([Dato(null, FaltaArrendatario)]); }
                    for (var i = 0; i < arr.Count; i++) r.Add(Rellenar(texto, arr[i]));
                    break;
                case CamposContrato.Avalista:
                    foreach (var av in Personas(PapelesContrato.Avalista)) r.Add(Rellenar(texto, av));
                    break;
                default:
                    r.Add(Rellenar(texto, null));
                    break;
            }
            return r;
        }

        /// <summary>Resumen del contrato: inicio, fin, primera cuota, cuotas restantes, fianza (y garantía) y gastos a cargo del arrendatario.</summary>
        private void Resumen()
        {
            _parrafos.Add(new(TipoParrafo.Seccion, [new("Resumen del contrato")]));
            var iva = c.ConIva ? $" más IVA ({TextosContrato.Porcentaje(c.PorcentajeIva)} %)" + (c.PorcentajeRetencion > 0 ? $" y menos la retención ({TextosContrato.Porcentaje(c.PorcentajeRetencion)} %)" : "") : "";
            // Lo que no está se deja en blanco: el resumen no pide datos que las cláusulas del tipo no usan.
            void Linea(string etiqueta, string? valor) => Parrafo(TipoParrafo.Normal, Negrita(etiqueta + ": "), Dato(valor ?? "—", null));

            Linea("Fecha de inicio", c.FechaInicio is { } i ? TextosContrato.FechaLarga(i) : null);
            Linea("Fecha de fin", c.FechaVencimiento is { } v ? TextosContrato.FechaLarga(v) : null);
            var primera = c.PrimeraCuota is decimal pc && c.Renta is > 0 ? $"{TextosContrato.Cifra(pc)} €{iva}" : null;
            if (primera is not null && c.PrimeraCuotaProrrateada)
                primera += $", del {c.FechaInicio!.Value.Day} al {c.FinPrimeraCuota!.Value.Day} de {TextosContrato.Mes(c.FechaInicio.Value.Month)} de {c.FechaInicio.Value.Year} " +
                           $"({c.DiasPrimeraCuota} de {DateTime.DaysInMonth(c.FechaInicio.Value.Year, c.FechaInicio.Value.Month)} días)";
            Linea("Importe de la primera cuota", primera);
            Linea("Importe de las cuotas restantes", c.Renta is decimal r && r > 0 ? $"{TextosContrato.Cifra(r)} € mensuales{iva}" : null);
            var fianza = c.Renta is > 0 ? $"{TextosContrato.Cifra(c.Fianza)} € ({TextosContrato.Mensualidades(c.FianzaMensualidades)})" : null;
            if (fianza is not null && c.Garantia > 0) fianza += $" y garantía adicional de {TextosContrato.Cifra(c.Garantia)} € ({TextosContrato.Mensualidades(c.GarantiaMensualidades)})";
            Linea("Fianza", fianza);
            var gastos = ConceptoGasto.Todos.Where(g => c.ConceptosArrendatario.Contains(g.Codigo, StringComparer.OrdinalIgnoreCase)).Select(g => g.Texto).ToList();
            Linea("Gastos a cuenta del arrendatario", gastos.Count == 0 ? "ninguno" : TextosContrato.Capitalizar(TextosContrato.Lista(gastos)));
        }

        /// <summary>Resumen de la baja: fecha de efecto, último día de alquiler, fianza depositada y su destino.</summary>
        private void ResumenBaja(DatosBaja b)
        {
            _parrafos.Add(new(TipoParrafo.Seccion, [new("Resumen de la baja")]));
            void Linea(string etiqueta, string? valor) => Parrafo(TipoParrafo.Normal, Negrita(etiqueta + ": "), Dato(valor ?? "—", null));
            Linea("Fecha de la baja", b.FechaEfecto is { } f ? TextosContrato.FechaLarga(f) : null);
            Linea("Último día de alquiler", b.UltimoDia is { } u ? TextosContrato.FechaLarga(u) : null);
            if (b.ImportePendiente is > 0) Linea("Importe pendiente del arrendatario", $"{TextosContrato.Cifra(b.ImportePendiente.Value)} €");
            Linea("Fianza depositada", b.ImporteFianza is decimal fi ? $"{TextosContrato.Cifra(fi)} €" : null);
            if (b.ImporteFianza is null) return;
            switch (b.DestinoFianza)
            {
                case DestinosFianza.Retencion:
                    Linea("Fianza que retiene el arrendador", $"{TextosContrato.Cifra(b.Retenido)} €");
                    break;
                case DestinosFianza.Traspaso:
                    Linea("Fianza que pasa al contrato nuevo", $"{TextosContrato.Cifra(b.ADevolver)} €");
                    break;
                default:
                    if (b.Retenido > 0) Linea("Fianza que retiene el arrendador", $"{TextosContrato.Cifra(b.Retenido)} €");
                    Linea("Fianza que se devuelve", $"{TextosContrato.Cifra(b.ADevolver)} €" +
                        (b.FechaEfecto is { } fe && b.DiasDevolucion is int dd ? $", antes del {TextosContrato.FechaLarga(fe.AddDays(dd))}" : ""));
                    break;
            }
        }

        /// <summary>Campos de un acuerdo de baja; en un contrato de alta salen vacíos (no existen para él).</summary>
        private SegmentoContrato? CampoBaja(string campo)
        {
            if (!CamposContrato.Todos.Any(x => x.Grupo == "Baja" && x.Nombre == campo)) return null;
            if (c.Baja is not { } b) return new("", EsDato: true);
            var o = d.Origen;
            static DatoQueFalta F(string etiqueta, string campoBaja) => FaltaContrato(etiqueta, "Baja" + campoBaja);
            var faltaFianza = F("Fianza depositada", nameof(b.ImporteFianza));
            return campo switch
            {
                "FechaBajaLarga" => Dato(b.FechaEfecto is { } f ? TextosContrato.FechaLarga(f) : null, F("Fecha de la baja", nameof(b.FechaEfecto))),
                "FechaContratoLarga" => Dato((o?.FechaFirma ?? o?.FechaInicio) is { } ff ? TextosContrato.FechaLarga(ff) : null,
                    new DatoQueFalta("Fecha de firma del contrato que termina", OrigenDato.Contrato, "BajaOrigen")),
                "FechaInicioContratoLarga" => Dato(o?.FechaInicio is { } fi ? TextosContrato.FechaLarga(fi) : null,
                    new DatoQueFalta("Fecha de inicio del contrato que termina", OrigenDato.Contrato, "BajaOrigen")),
                "MotivoBaja" => Dato(b.FraseMotivo, F("Causa de la baja", nameof(b.MotivoTexto))),
                "Desperfectos" => Dato(b.Desperfectos, F("Descripción de los desperfectos", nameof(b.Desperfectos))),
                "ImportePendiente" => Dato(b.ImportePendiente is > 0 ? TextosContrato.Cifra(b.ImportePendiente.Value) : null, F("Importe pendiente", nameof(b.ImportePendiente))),
                "ConceptoPendiente" => Dato(b.ConceptoPendiente, F("Concepto del importe pendiente", nameof(b.ConceptoPendiente))),
                "FianzaDepositada" => Dato(b.ImporteFianza is decimal x ? TextosContrato.Cifra(x) : null, faltaFianza),
                "FianzaDepositadaLetra" => Dato(b.ImporteFianza is decimal x ? TextosContrato.Euros(x) : null, faltaFianza),
                "FianzaDevolver" => Dato(b.ImporteFianza is null ? null : TextosContrato.Cifra(b.ADevolver), faltaFianza),
                "FianzaDevolverLetra" => Dato(b.ImporteFianza is null ? null : TextosContrato.Euros(b.ADevolver), faltaFianza),
                "FianzaRetenida" => Dato(b.ImporteFianza is null ? null : TextosContrato.Cifra(b.Retenido), faltaFianza),
                "MotivoRetencion" => Dato(b.MotivoRetencion, F("Motivo de la retención de la fianza", nameof(b.MotivoRetencion))),
                "IbanDevolucion" => Dato(b.IbanDevolucion, F("Cuenta para devolver la fianza", nameof(b.IbanDevolucion))),
                "DiasDevolucionLetra" => Dato(b.DiasDevolucion is int n and > 0 ? TextosContrato.EnLetra(n) : null, F("Plazo de devolución de la fianza (días)", nameof(b.DiasDevolucion))),
                _ => null,
            };
        }

        /// <summary>
        /// Móvil y correo de cada persona que interviene (arrendatarios, quien firma por una empresa y avalistas), solo los que tienen alguno
        /// (propietario 2026-12-10 10:12): «Nombre (móvil 600 000 000, correo a@b.es); …». Sin ninguno, «no se han facilitado».
        /// </summary>
        private string ContactosIntervinientes()
        {
            var personas = new List<TerceroContrato>();
            foreach (var x in Personas(PapelesContrato.Arrendatario))
            {
                personas.Add(x.T);
                if (x.T.EsEmpresa && d.Tercero(x.P.IdTerceroRepresentante) is { } rep) personas.Add(rep);
            }
            personas.AddRange(Personas(PapelesContrato.Avalista).Select(x => x.T));
            var partes = personas.DistinctBy(t => t.Id).Select(t =>
            {
                var datos = new[] { string.IsNullOrWhiteSpace(t.Movil) ? null : "móvil " + t.Movil.Trim(), string.IsNullOrWhiteSpace(t.Email) ? null : "correo " + t.Email.Trim() }.OfType<string>().ToList();
                return datos.Count == 0 ? null : $"{t.Nombre} ({string.Join(", ", datos)})";
            }).OfType<string>().ToList();
            return partes.Count == 0 ? "no se han facilitado" : string.Join("; ", partes);
        }

        /// <summary>Sustituye los campos {Campo} del texto por sus datos; **texto** sale en negrita.</summary>
        private List<SegmentoContrato> Rellenar(string texto, Persona? persona)
        {
            var r = new List<SegmentoContrato>();
            var negrita = false;
            void Fijos(string t)
            {
                var partes = t.Split("**");
                for (var i = 0; i < partes.Length; i++)
                {
                    if (i > 0) negrita = !negrita;
                    if (partes[i].Length > 0) r.Add(new SegmentoContrato(partes[i], Negrita: negrita));
                }
            }
            var desde = 0;
            foreach (System.Text.RegularExpressions.Match mt in CamposContrato.Marcador().Matches(texto))
            {
                if (mt.Index > desde) Fijos(texto[desde..mt.Index]);
                var valor = Valor(CamposContrato.Canonico(mt.Groups[1].Value), persona);
                if (valor is null) Fijos(mt.Value);
                else r.AddRange(valor.Select(v => negrita ? v with { Negrita = true } : v));
                desde = mt.Index + mt.Length;
            }
            if (desde < texto.Length) Fijos(texto[desde..]);
            // Un campo vacío al principio (Avalista.Tratamiento) no deja un espacio delante.
            while (r.Count > 0 && r[0].Texto.Length == 0 && r[0].Falta is null) r.RemoveAt(0);
            if (r.Count > 0 && !r[0].EsDato) r[0] = r[0] with { Texto = r[0].Texto.TrimStart() };
            return r;
        }

        /// <summary>Campo de una persona: {Firmante.Nombre}, {Avalista.Identidad}… Fuera de su repetición, vacío.</summary>
        private List<SegmentoContrato> ValorPersona(string grupo, string campo, Persona? persona)
        {
            if (persona is null || !string.Equals(persona.Papel, grupo, StringComparison.OrdinalIgnoreCase)) return [];
            var t = persona.T;
            var rep = t.EsEmpresa ? d.Tercero(persona.P.IdTerceroRepresentante) : null;
            var faltaRep = new DatoQueFalta($"Representante de {t.Nombre}", OrigenDato.Contrato, "Representante", t.Id);
            List<SegmentoContrato> Identidad(TerceroContrato x, bool empresa) =>
                [Fijo(EtiquetaIdentidad(x.Nif, empresa) + " "), Dato(x.Nif, FaltaTercero(x, empresa ? "NIF" : "DNI", "NIF"))];
            return campo.ToUpperInvariant() switch
            {
                "NOMBRE" => [Dato(t.Nombre, null)],
                "NIF" => [Dato(t.Nif, FaltaTercero(t, t.EsEmpresa ? "NIF" : "DNI", "NIF"))],
                "IDENTIDAD" => Identidad(t, t.EsEmpresa),
                "DOMICILIO" => [Dato(t.Domicilio, FaltaTercero(t, "Domicilio", "Direccion"))],
                "REPRESENTANTE" => t.EsEmpresa ? [Dato(rep?.Nombre, faltaRep)] : [],
                "REPRESENTANTEIDENTIDAD" => t.EsEmpresa ? (rep is null ? [Dato(null, faltaRep)] : Identidad(rep, false)) : [],
                "TELEFONO" => [Dato(t.Telefono, null)],
                "MOVIL" => [Dato(t.Movil, null)],
                "EMAIL" => [Dato(t.Email, null)],
                "IBAN" => [Dato(t.Iban, FaltaTercero(t, "IBAN", "IBAN"))],
                "TRATAMIENTO" => [Fijo("")],
                "COMPARECENCIA" => Comparecencia(t, rep, faltaRep),
                _ => [],
            };
        }

        /// <summary>«Nombre, con DNI x y domicilio en y» y, si es una empresa, «, representada por R, con DNI z».</summary>
        private List<SegmentoContrato> Comparecencia(TerceroContrato t, TerceroContrato? rep, DatoQueFalta faltaRep)
        {
            var seg = new List<SegmentoContrato>
            {
                Dato(t.Nombre, null), Fijo($", con {EtiquetaIdentidad(t.Nif, t.EsEmpresa)} "), Dato(t.Nif, FaltaTercero(t, "NIF", "NIF")),
                Fijo(" y domicilio en "), Dato(t.Domicilio, FaltaTercero(t, "Domicilio", "Direccion")),
            };
            if (t.EsEmpresa)
            {
                seg.Add(Fijo(", representada por "));
                seg.Add(Dato(rep?.Nombre, faltaRep));
                if (rep is not null) { seg.Add(Fijo($", con {EtiquetaIdentidad(rep.Nif, false)} ")); seg.Add(Dato(rep.Nif, FaltaTercero(rep, "DNI", "NIF"))); }
            }
            return seg;
        }

        private List<SegmentoContrato>? Valor(string campo, Persona? persona)
        {
            if (campo.Split('.', 2) is [var grupo, var nombre] &&
                (grupo.Equals(CamposContrato.Firmante, StringComparison.OrdinalIgnoreCase) || grupo.Equals(CamposContrato.Avalista, StringComparison.OrdinalIgnoreCase)))
                return ValorPersona(grupo, nombre, persona);
            return Simple(campo) is { } s ? [s] : null;
        }

        private SegmentoContrato? Simple(string campo)
        {
            var a = d.Activo;
            var s = d.Sociedad;
            var arr = Personas(PapelesContrato.Arrendatario);
            var av = Personas(PapelesContrato.Avalista);
            var primero = arr.Count > 0 ? arr[0].T : null;
            var renta = c.Renta is decimal rr && rr > 0 ? rr : (decimal?)null;
            var faltaRenta = FaltaContrato("Renta mensual", nameof(c.Renta));
            string Contactos(IEnumerable<TerceroContrato> ts) =>
                string.Join("; ", ts.Select(t => string.Join(", ", new[] { t.Nombre, t.Telefono, t.Email }.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()))));
            var gastosArr = ConceptoGasto.Todos.Where(g => c.ConceptosArrendatario.Contains(g.Codigo, StringComparer.OrdinalIgnoreCase)).Select(g => g.Texto).ToList();
            var gastosSoc = ConceptoGasto.Todos.Where(g => !c.ConceptosArrendatario.Contains(g.Codigo, StringComparer.OrdinalIgnoreCase)).Select(g => g.Texto).ToList();
            var faltaActivo = FaltaContrato("Activo", nameof(c.IdActivo));
            DatoQueFalta FA(string etiqueta, string campoActivo) => a is null ? faltaActivo : FaltaActivo(etiqueta, campoActivo);
            var firmante = s.Firmante;

            if (CampoBaja(campo) is { } deBaja) return deBaja;
            return campo switch
            {
                "TituloContrato" => Fijo(_tipo.Titulo),
                "LugarFirma" => Dato(c.LugarFirma, FaltaContrato("Lugar de firma", nameof(c.LugarFirma))),
                "FechaFirmaLarga" => Dato(c.FechaFirma is { } ff ? TextosContrato.FechaLarga(ff) : null, FaltaContrato("Fecha de firma", nameof(c.FechaFirma))),
                "Actividad" => Dato(c.Actividad, FaltaContrato("Actividad", nameof(c.Actividad))),
                "ElInmueble" => Fijo(_tipo.ElInmueble),
                "ElInmuebleMayuscula" => Fijo(TextosContrato.Capitalizar(_tipo.ElInmueble)),
                "UsoManifiestan" => Fijo(_tipo.UsoManifiestan),
                "OcupantesLetra" => Dato(c.Ocupantes is int o && o > 0 ? TextosContrato.EnLetra(o, Genero.Femenino) : null, FaltaContrato("Número máximo de ocupantes", nameof(c.Ocupantes))),
                "DuracionLetra" => Dato(c.DuracionAnios is int du && du > 0 ? TextosContrato.EnLetra(du) : null, FaltaContrato("Duración (años)", nameof(c.DuracionAnios))),
                "FechaInicioLarga" => Dato(c.FechaInicio is { } fi ? TextosContrato.FechaLarga(fi) : null, FaltaContrato("Fecha de inicio", nameof(c.FechaInicio))),
                "FechaVencimientoLarga" => Dato(c.FechaVencimiento is { } fv ? TextosContrato.FechaLarga(fv) : null,
                    c.FechaInicio is null ? FaltaContrato("Fecha de inicio", nameof(c.FechaInicio)) : FaltaContrato("Duración (años)", nameof(c.DuracionAnios))),
                "DiasAvisoNoProrroga" => Dato(c.DiasAvisoNoProrroga?.ToString(System.Globalization.CultureInfo.InvariantCulture), FaltaContrato("Aviso de no prórroga (días)", nameof(c.DiasAvisoNoProrroga))),
                "DiasPreaviso" => Dato(c.DiasPreaviso?.ToString(System.Globalization.CultureInfo.InvariantCulture), FaltaContrato("Preaviso de renuncia (días)", nameof(c.DiasPreaviso))),
                "MesesObligadoLetra" => Dato(c.MesesObligado is int mo ? TextosContrato.EnLetra(mo) : null, FaltaContrato("Obligado cumplimiento (meses)", nameof(c.MesesObligado))),
                "RentaLetra" => Dato(renta is decimal r1 ? TextosContrato.Euros(r1) : null, faltaRenta),
                "Renta" => Dato(renta is decimal r2 ? TextosContrato.Cifra(r2) : null, faltaRenta),
                "PrimeraCuota" => Dato(renta is null ? null : c.PrimeraCuota is decimal pc ? TextosContrato.Cifra(pc) : null,
                    renta is null ? faltaRenta : FaltaContrato("Fecha de inicio", nameof(c.FechaInicio))),
                "PorcentajeIva" => Fijo(TextosContrato.Porcentaje(c.PorcentajeIva)) with { EsDato = true },
                "PorcentajeRetencion" => Fijo(TextosContrato.Porcentaje(c.PorcentajeRetencion)) with { EsDato = true },
                "IbanArrendatario" => primero is null ? Dato(null, FaltaArrendatario) : Dato(primero.Iban, FaltaTercero(primero, "IBAN", "IBAN")),
                "TitularCuentaArrendatario" => Dato(primero?.Nombre, FaltaArrendatario),
                "IbanArrendador" => Dato(s.Iban, FaltaSociedad("IBAN de la sociedad", "IbanDomiciliacion")),
                "NombreArrendador" => Dato(s.Nombre, null),
                "NifArrendador" => Dato(s.Nif, FaltaSociedad("NIF de la sociedad", "CIF")),
                "DomicilioArrendador" => Dato(s.Domicilio, FaltaSociedad("Domicilio fiscal de la sociedad", "DireccionFiscal")),
                "FirmanteArrendador" => Dato(firmante?.Nombre, FaltaSociedad("Firmante de la sociedad (empleado administrador)", "Administrador")),
                "IdentidadFirmanteArrendador" => firmante is null
                    ? Dato(null, FaltaSociedad("Firmante de la sociedad (empleado administrador)", "Administrador"))
                    : Dato(string.IsNullOrWhiteSpace(firmante.Nif) ? null : $"{EtiquetaIdentidad(firmante.Nif, false)} {firmante.Nif}",
                        new DatoQueFalta($"DNI de {firmante.Nombre}", OrigenDato.Tercero, "NIF", firmante.IdTercero)),
                "GastosArrendatario" => Dato(gastosArr.Count == 0 ? "ninguno" : TextosContrato.Lista(gastosArr), null),
                "GastosArrendador" => Dato(gastosSoc.Count == 0 ? "ninguno en particular" : TextosContrato.Lista(gastosSoc), null),
                "FianzaLetra" => Dato(renta is null ? null : TextosContrato.Euros(c.Fianza), faltaRenta),
                "Fianza" => Dato(renta is null ? null : TextosContrato.Cifra(c.Fianza), faltaRenta),
                "FianzaMensualidadesLetra" => Dato(TextosContrato.Mensualidades(c.FianzaMensualidades), null),
                "GarantiaLetra" => Dato(renta is null ? null : TextosContrato.Euros(c.Garantia), faltaRenta),
                "Garantia" => Dato(renta is null ? null : TextosContrato.Cifra(c.Garantia), faltaRenta),
                "GarantiaMensualidadesLetra" => Dato(TextosContrato.Mensualidades(c.GarantiaMensualidades), null),
                "TelefonoArrendador" => Dato(s.Telefono, FaltaSociedad("Teléfono de la sociedad", "Telefono")),
                "EmailArrendador" => Dato(s.Email, FaltaSociedad("Correo de la sociedad (cuenta de correo del ejercicio)", "Email")),
                "ContactosArrendatarios" => Dato(Contactos(arr.Select(x => x.T)), FaltaArrendatario),
                "ContactosAvalistas" => Dato(Contactos(av.Select(x => x.T)), null),
                "ContactosIntervinientes" => Dato(ContactosIntervinientes(), null),
                "DireccionActivo" => Dato(a?.Direccion, FA("Dirección del activo", "Direccion")),
                "MunicipioActivo" => Dato(a?.Poblacion, FA("Municipio del activo", "Municipio")),
                "SuperficieUtil" => Dato(a?.SuperficieUtil is decimal u ? TextosContrato.Superficie(u) : null, FA("Superficie útil", "SuperficieUtil")),
                "SuperficieConstruida" => Dato(a?.SuperficieConstruida is decimal sc ? TextosContrato.Superficie(sc) : null, FA("Superficie construida", "SuperficieConstruida")),
                "ReferenciaCatastral" => Dato(a?.ReferenciaCatastral, FA("Referencia catastral", "ReferenciaCatastral")),
                "CedulaHabitabilidad" => Dato(a?.CedulaHabitabilidad, FA("Cédula de habitabilidad", "CedulaHabitabilidad")),
                "CertificadoEnergetico" => Dato(a?.CertificadoEnergetico, FA("Certificado energético", "CertificadoEnergetico")),
                "LetraConsumo" => Dato(a?.LetraConsumo, FA("Letra de consumo del certificado energético", "LetraConsumo")),
                "LetraEmisiones" => Dato(a?.LetraEmisiones, FA("Letra de emisiones del certificado energético", "LetraEmisiones")),
                "Juzgado" => Dato(!string.IsNullOrWhiteSpace(c.Juzgado) ? c.Juzgado : a?.Municipio, FaltaContrato("Juzgados competentes", nameof(c.Juzgado))),
                _ => null,
            };
        }
    }
}
