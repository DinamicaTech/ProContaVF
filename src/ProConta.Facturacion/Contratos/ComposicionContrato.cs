using System.Text.RegularExpressions;

namespace ProConta.Facturacion.Contratos;

/// <summary>
/// Compone el documento de un contrato (facturacion/contratos/generacion): título, lugar y fecha, Reunidos, Manifiestan, los bloques de
/// cláusulas con su ordinal y la numeración n.m, el cierre y las firmas. Sin BD: recibe el contrato, la biblioteca y los datos de fuera, y
/// devuelve el documento con la lista de lo que falta.
/// </summary>
public static partial class ComposicionContrato
{
    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Marcador();

    public static DocumentoContrato Componer(ContratoAlquiler c, BibliotecaContratos biblioteca, DatosContrato d)
    {
        var x = new Compositor(c, biblioteca, d);
        return x.Componer();
    }

    /// <summary>
    /// Qué cláusulas de la biblioteca salen en el contrato: las fijas de su tipo, las opcionales marcadas y las automáticas cuya condición se
    /// cumple (la de avalista, si hay alguno). Para la pestaña Cláusulas y para la composición.
    /// </summary>
    public static bool Sale(ClausulaBiblioteca cl, ContratoAlquiler c, TipoContrato tipo, string? claseFormaPago) =>
        cl.ParaTipo(tipo.Codigo) && (cl.EsFija || (cl.EsOpcional && c.EstaMarcada(cl)) || (cl.EsAutomatica && Cumple(cl.Condicion, c, tipo, claseFormaPago)));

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
            _ => false,
        };
    }

    /// <summary>Explicación de una condición para la pestaña Cláusulas: «porque la forma de pago es recibo».</summary>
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
        var s => s,
    };

    /// <summary>«DNI», «NIE» o «NIF» según el documento y si es una empresa.</summary>
    public static string EtiquetaIdentidad(string? nif, bool esEmpresa)
    {
        if (esEmpresa) return "NIF";
        var n = (nif ?? "").Trim().ToUpperInvariant();
        return n.Length > 0 && n[0] is 'X' or 'Y' or 'Z' ? "NIE" : "DNI";
    }

    private sealed class Compositor(ContratoAlquiler c, BibliotecaContratos b, DatosContrato d)
    {
        private readonly List<ParrafoContrato> _parrafos = [];
        private readonly List<DatoQueFalta> _faltan = [];
        private readonly TipoContrato _tipo = d.Tipo;

        private SegmentoContrato Fijo(string texto) => new(texto);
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
                if (r.Count > 0 && !s.EsDato && !s.Negrita && r[^1] is { EsDato: false, Negrita: false } ant) r[^1] = ant with { Texto = ant.Texto + s.Texto };
                else r.Add(s);
            }
            return r;
        }

        private static DatoQueFalta FaltaContrato(string etiqueta, string campo) => new(etiqueta, OrigenDato.Contrato, campo);
        private DatoQueFalta FaltaActivo(string etiqueta, string campo) => new(etiqueta, OrigenDato.Activo, campo, d.Activo?.Id);
        private static DatoQueFalta FaltaTercero(TerceroContrato t, string etiqueta, string campo) => new($"{etiqueta} de {t.Nombre}", OrigenDato.Tercero, campo, t.Id);
        private static DatoQueFalta FaltaSociedad(string etiqueta, string campo) => new(etiqueta, OrigenDato.Sociedad, campo);

        private List<(PersonaContrato P, TerceroContrato T)> Personas(string papel) =>
            c.Personas.Where(p => p.Papel == papel).Select(p => (p, d.Tercero(p.IdTercero))).Where(x => x.Item2 is not null).Select(x => (x.p, x.Item2!)).ToList();

        public DocumentoContrato Componer()
        {
            var arrendatarios = Personas(PapelesContrato.Arrendatario);
            var avalistas = Personas(PapelesContrato.Avalista);
            var a = d.Activo;

            // Título y dirección
            Parrafo(TipoParrafo.Titulo, Fijo(_tipo.Titulo));
            if (a is null) Parrafo(TipoParrafo.Subtitulo, Dato(null, FaltaContrato("Inmueble (activo)", nameof(c.IdActivo))));
            else Parrafo(TipoParrafo.Subtitulo, Dato(a.Direccion, FaltaActivo("Dirección del inmueble", "Direccion")), Fijo(", "), Dato(a.Poblacion, FaltaActivo("Municipio del inmueble", "Municipio")));

            Parrafo(TipoParrafo.Normal, Fijo("En "), Dato(c.LugarFirma, FaltaContrato("Lugar de firma", nameof(c.LugarFirma))), Fijo(", a "),
                Dato(c.FechaFirma is { } ff ? TextosContrato.FechaLarga(ff) : null, FaltaContrato("Fecha de firma", nameof(c.FechaFirma))), Fijo("."));

            // Reunidos
            Parrafo(TipoParrafo.Seccion, Fijo("Reunidos"));
            var s = d.Sociedad;
            var firmante = s.Firmante;
            Parrafo(TipoParrafo.Normal, Fijo("De una parte, "), Dato(s.Nombre, null), Fijo(", con NIF "), Dato(s.Nif, FaltaSociedad("NIF de la sociedad", "CIF")),
                Fijo(" y domicilio en "), Dato(s.Domicilio, FaltaSociedad("Domicilio fiscal de la sociedad", "DireccionFiscal")), Fijo(", representada por "),
                Dato(firmante?.Nombre, FaltaSociedad("Firmante de la sociedad (empleado administrador)", "Administrador")),
                Fijo(", con " + EtiquetaIdentidad(firmante?.Nif, false) + " "),
                Dato(firmante?.Nif, firmante is null ? null : new DatoQueFalta($"DNI de {firmante.Nombre}", OrigenDato.Tercero, "NIF", firmante.IdTercero)),
                Fijo(", en adelante "), Negrita("la parte arrendadora"), Fijo("."));

            if (arrendatarios.Count == 0) Apuntar(FaltaContrato("Al menos un arrendatario", "Arrendatarios"));
            for (var i = 0; i < arrendatarios.Count; i++)
            {
                var (p, t) = arrendatarios[i];
                var seg = new List<SegmentoContrato>
                {
                    Fijo(i == 0 ? "Y de otra, " : "Y "), Dato(t.Nombre, null), Fijo($", con {EtiquetaIdentidad(t.Nif, t.EsEmpresa)} "),
                    Dato(t.Nif, FaltaTercero(t, "NIF", "NIF")), Fijo(" y domicilio en "), Dato(t.Domicilio, FaltaTercero(t, "Domicilio", "Direccion")),
                };
                if (t.EsEmpresa)
                {
                    var rep = d.Tercero(p.IdTerceroRepresentante);
                    seg.Add(Fijo(", representada por "));
                    seg.Add(Dato(rep?.Nombre, new DatoQueFalta($"Representante de {t.Nombre}", OrigenDato.Contrato, "Representante", t.Id)));
                    if (rep is not null)
                    {
                        seg.Add(Fijo($", con {EtiquetaIdentidad(rep.Nif, false)} "));
                        seg.Add(Dato(rep.Nif, FaltaTercero(rep, "DNI", "NIF")));
                    }
                }
                if (i == arrendatarios.Count - 1) { seg.Add(Fijo(", en adelante ")); seg.Add(Negrita("la parte arrendataria")); seg.Add(Fijo(".")); }
                else seg.Add(Fijo(","));
                Parrafo(TipoParrafo.Normal, [.. seg]);
            }
            foreach (var (_, t) in avalistas)
                Parrafo(TipoParrafo.Normal, Fijo("Y "), Dato(t.Nombre, null), Fijo($", con {EtiquetaIdentidad(t.Nif, t.EsEmpresa)} "), Dato(t.Nif, FaltaTercero(t, "DNI", "NIF")),
                    Fijo(" y domicilio en "), Dato(t.Domicilio, FaltaTercero(t, "Domicilio", "Direccion")), Fijo(", en calidad de "), Negrita("avalista"),
                    Fijo(" (fiador solidario)."));
            Parrafo(TipoParrafo.Normal, Fijo("Las partes se reconocen capacidad legal para firmar este contrato."));

            // Manifiestan
            Parrafo(TipoParrafo.Seccion, Fijo("Manifiestan"));
            var m = new List<SegmentoContrato>
            {
                Fijo("Que la parte arrendadora es titular de la finca situada en "),
                Dato(a?.Direccion, a is null ? null : FaltaActivo("Dirección del inmueble", "Direccion")), Fijo(", "), Dato(a?.Poblacion, null),
                Fijo(", con una superficie útil de "),
                Dato(a?.SuperficieUtil is decimal u ? TextosContrato.Superficie(u) : null, a is null ? null : FaltaActivo("Superficie útil", "SuperficieUtil")), Fijo(" m²"),
            };
            if (_tipo.EsVivienda)
            {
                m.Add(Fijo(" y construida de "));
                m.Add(Dato(a?.SuperficieConstruida is decimal sc ? TextosContrato.Superficie(sc) : null, a is null ? null : FaltaActivo("Superficie construida", "SuperficieConstruida")));
                m.Add(Fijo(" m²"));
            }
            m.Add(Fijo(" y referencia catastral "));
            m.Add(Dato(a?.ReferenciaCatastral, a is null ? null : FaltaActivo("Referencia catastral", "ReferenciaCatastral")));
            m.Add(Fijo("."));
            Parrafo(TipoParrafo.Normal, [.. m]);
            Parrafo(TipoParrafo.Normal, Fijo($"Que la parte arrendataria está interesada en arrendarla {_tipo.UsoManifiestan}, y ambas partes lo acuerdan con las siguientes"));

            // Cláusulas
            Parrafo(TipoParrafo.Seccion, Fijo("Cláusulas"));
            int nb = 0, total = 0, propias = 0;
            foreach (var bloque in b.Bloques.OrderBy(x => x.Orden))
            {
                var cuerpo = new List<(List<SegmentoContrato> Seg, bool Propia)>();
                foreach (var cl in b.Clausulas.Where(x => x.IdBloque == bloque.Id).OrderBy(x => x.Orden))
                {
                    if (!Sale(cl, c, _tipo, d.ClaseFormaPago)) continue;
                    if (cl.EsPorAvalista)
                        foreach (var (_, av) in avalistas) cuerpo.Add((Rellenar(cl.Texto, arrendatarios, avalistas, av), false));
                    else cuerpo.Add((Rellenar(cl.Texto, arrendatarios, avalistas, null), false));
                }
                foreach (var pr in c.Propias.Where(x => x.IdBloque == bloque.Id && !string.IsNullOrWhiteSpace(x.Texto)))
                    cuerpo.Add(([new SegmentoContrato(pr.Texto.Trim())], true));
                if (cuerpo.Count == 0) continue;
                nb++;
                _parrafos.Add(new(TipoParrafo.Seccion, [new($"{TextosContrato.Ordinal(nb)}. {bloque.Titulo}")]));
                for (var i = 0; i < cuerpo.Count; i++)
                {
                    total++;
                    if (cuerpo[i].Propia) propias++;
                    _parrafos.Add(new(TipoParrafo.Clausula, Compactar(cuerpo[i].Seg), $"{nb}.{i + 1}.", cuerpo[i].Propia));
                }
            }

            Parrafo(TipoParrafo.Normal, Fijo("Y en prueba de conformidad, las partes firman este contrato por duplicado en el lugar y la fecha del encabezamiento."));

            // Resumen de lo más relevante, antes de las firmas (propietario 2026-12-10 10:12).
            Resumen(arrendatarios);

            // Un recuadro de firma por persona que firma (propietario 2026-12-10 10:12): el firmante de la sociedad, cada arrendatario
            // (o quien firma por la empresa) y cada avalista, con su nombre y en calidad de qué firma.
            var firmas = new List<FirmaContrato> { new("Por la parte arrendadora", [firmante?.Nombre ?? "", $"en representación de {s.Nombre}"]) };
            foreach (var (p, t) in arrendatarios)
            {
                if (t.EsEmpresa)
                {
                    var rep = d.Tercero(p.IdTerceroRepresentante);
                    firmas.Add(new("Por la parte arrendataria", [rep?.Nombre ?? "", $"en representación de {t.Nombre}"]));
                }
                else firmas.Add(new("La parte arrendataria", [t.Nombre, string.IsNullOrWhiteSpace(t.Nif) ? "" : $"{EtiquetaIdentidad(t.Nif, false)} {t.Nif}"]));
            }
            firmas.AddRange(avalistas.Select(x => new FirmaContrato("Avalista", [x.T.Nombre, string.IsNullOrWhiteSpace(x.T.Nif) ? "" : $"{EtiquetaIdentidad(x.T.Nif, false)} {x.T.Nif}"])));
            return new DocumentoContrato(_tipo.Titulo, _parrafos, firmas, _faltan, nb, total, propias, avalistas.Count);
        }

        /// <summary>«Resumen del contrato»: inicio, fin, primera cuota, cuotas restantes, fianza (y garantía) y gastos a cargo del arrendatario.</summary>
        private void Resumen(List<(PersonaContrato P, TerceroContrato T)> arrendatarios)
        {
            _parrafos.Add(new(TipoParrafo.Seccion, [new("Resumen del contrato")]));
            var faltaRenta = FaltaContrato("Renta mensual", nameof(c.Renta));
            var faltaInicio = FaltaContrato("Fecha de inicio", nameof(c.FechaInicio));
            var iva = c.ConIva ? $" más IVA ({TextosContrato.Porcentaje(c.PorcentajeIva)} %)" + (c.PorcentajeRetencion > 0 ? $" y menos la retención ({TextosContrato.Porcentaje(c.PorcentajeRetencion)} %)" : "") : "";
            void Linea(string etiqueta, params SegmentoContrato[] valor) => Parrafo(TipoParrafo.Normal, [Negrita(etiqueta + ": "), .. valor]);

            Linea("Fecha de inicio", Dato(c.FechaInicio is { } i ? TextosContrato.FechaLarga(i) : null, faltaInicio));
            Linea("Fecha de fin", Dato(c.FechaVencimiento is { } v ? TextosContrato.FechaLarga(v) : null,
                c.FechaInicio is null ? faltaInicio : FaltaContrato("Duración (años)", nameof(c.DuracionAnios))));
            var primera = c.PrimeraCuota is decimal pc && c.Renta is > 0 ? $"{TextosContrato.Cifra(pc)} €{iva}" : null;
            if (primera is not null && c.PrimeraCuotaProrrateada)
                primera += $", del {c.FechaInicio!.Value.Day} al {c.FinPrimeraCuota!.Value.Day} de {TextosContrato.Mes(c.FechaInicio.Value.Month)} de {c.FechaInicio.Value.Year} " +
                           $"({c.DiasPrimeraCuota} de {DateTime.DaysInMonth(c.FechaInicio.Value.Year, c.FechaInicio.Value.Month)} días)";
            Linea("Importe de la primera cuota", Dato(primera, c.Renta is > 0 ? faltaInicio : faltaRenta));
            Linea("Importe de las cuotas restantes", Dato(c.Renta is decimal r && r > 0 ? $"{TextosContrato.Cifra(r)} € mensuales{iva}" : null, faltaRenta));
            var fianza = c.Renta is > 0 ? $"{TextosContrato.Cifra(c.Fianza)} € ({TextosContrato.Mensualidades(c.FianzaMensualidades)})" : null;
            if (fianza is not null && c.Garantia > 0) fianza += $" y garantía adicional de {TextosContrato.Cifra(c.Garantia)} € ({TextosContrato.Mensualidades(c.GarantiaMensualidades)})";
            Linea("Fianza", Dato(fianza, faltaRenta));
            var gastos = ConceptoGasto.Todos.Where(g => c.ConceptosArrendatario.Contains(g.Codigo, StringComparer.OrdinalIgnoreCase)).Select(g => g.Texto).ToList();
            Linea("Gastos a cuenta del arrendatario", Dato(gastos.Count == 0 ? "ninguno" : TextosContrato.Capitalizar(TextosContrato.Lista(gastos)), null));
        }

        /// <summary>
        /// Móvil y correo de cada persona que interviene (arrendatarios, quien firma por una empresa y avalistas), solo los que tienen alguno
        /// (propietario 2026-12-10 10:12): «Nombre (móvil 600 000 000, correo a@b.es); …». Sin ninguno, «no se han facilitado».
        /// </summary>
        private string ContactosIntervinientes(List<(PersonaContrato P, TerceroContrato T)> arr, List<(PersonaContrato P, TerceroContrato T)> av)
        {
            var personas = new List<TerceroContrato>();
            foreach (var (p, t) in arr)
            {
                personas.Add(t);
                if (t.EsEmpresa && d.Tercero(p.IdTerceroRepresentante) is { } rep) personas.Add(rep);
            }
            personas.AddRange(av.Select(x => x.T));
            var partes = personas.DistinctBy(t => t.Id).Select(t =>
            {
                var datos = new[] { string.IsNullOrWhiteSpace(t.Movil) ? null : "móvil " + t.Movil.Trim(), string.IsNullOrWhiteSpace(t.Email) ? null : "correo " + t.Email.Trim() }.OfType<string>().ToList();
                return datos.Count == 0 ? null : $"{t.Nombre} ({string.Join(", ", datos)})";
            }).OfType<string>().ToList();
            return partes.Count == 0 ? "no se han facilitado" : string.Join("; ", partes);
        }

        /// <summary>Sustituye los marcadores {Campo} del texto de una cláusula por sus datos.</summary>
        private List<SegmentoContrato> Rellenar(string texto, List<(PersonaContrato P, TerceroContrato T)> arr, List<(PersonaContrato P, TerceroContrato T)> av, TerceroContrato? avalista)
        {
            var r = new List<SegmentoContrato>();
            var desde = 0;
            foreach (Match mt in Marcador().Matches(texto))
            {
                if (mt.Index > desde) r.Add(Fijo(texto[desde..mt.Index]));
                r.Add(Valor(mt.Groups[1].Value, arr, av, avalista) ?? Fijo(mt.Value));
                desde = mt.Index + mt.Length;
            }
            if (desde < texto.Length) r.Add(Fijo(texto[desde..]));
            // Un marcador vacío al principio (TratamientoAvalista) no deja un espacio delante.
            while (r.Count > 0 && r[0].Texto.Length == 0 && r[0].Falta is null) r.RemoveAt(0);
            if (r.Count > 0 && !r[0].EsDato) r[0] = r[0] with { Texto = r[0].Texto.TrimStart() };
            return r;
        }

        private SegmentoContrato? Valor(string campo, List<(PersonaContrato P, TerceroContrato T)> arr, List<(PersonaContrato P, TerceroContrato T)> av, TerceroContrato? avalista)
        {
            var a = d.Activo;
            var s = d.Sociedad;
            var primero = arr.Count > 0 ? arr[0].T : null;
            var renta = c.Renta is decimal rr && rr > 0 ? rr : (decimal?)null;
            var faltaRenta = FaltaContrato("Renta mensual", nameof(c.Renta));
            string Contactos(IEnumerable<TerceroContrato> ts) =>
                string.Join("; ", ts.Select(t => string.Join(", ", new[] { t.Nombre, t.Telefono, t.Email }.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()))));
            var gastosArr = ConceptoGasto.Todos.Where(g => c.ConceptosArrendatario.Contains(g.Codigo, StringComparer.OrdinalIgnoreCase)).Select(g => g.Texto).ToList();
            var gastosSoc = ConceptoGasto.Todos.Where(g => !c.ConceptosArrendatario.Contains(g.Codigo, StringComparer.OrdinalIgnoreCase)).Select(g => g.Texto).ToList();
            DatoQueFalta? FA(string etiqueta, string campoActivo) => a is null ? FaltaContrato("Inmueble (activo)", nameof(c.IdActivo)) : FaltaActivo(etiqueta, campoActivo);

            return campo switch
            {
                "Actividad" => Dato(c.Actividad, FaltaContrato("Actividad del local", nameof(c.Actividad))),
                "ElInmueble" => Fijo(_tipo.ElInmueble),
                "ElInmuebleMayuscula" => Fijo(TextosContrato.Capitalizar(_tipo.ElInmueble)),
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
                "PorcentajeIva" => Fijo(TextosContrato.Porcentaje(c.PorcentajeIva)) with { EsDato = true },
                "PorcentajeRetencion" => Fijo(TextosContrato.Porcentaje(c.PorcentajeRetencion)) with { EsDato = true },
                "IbanArrendatario" => primero is null ? Dato(null, FaltaContrato("Al menos un arrendatario", "Arrendatarios")) : Dato(primero.Iban, FaltaTercero(primero, "IBAN", "IBAN")),
                "TitularCuentaArrendatario" => Dato(primero?.Nombre, FaltaContrato("Al menos un arrendatario", "Arrendatarios")),
                "IbanArrendador" => Dato(s.Iban, FaltaSociedad("IBAN de la sociedad", "IbanDomiciliacion")),
                "NombreArrendador" => Dato(s.Nombre, null),
                "GastosArrendatario" => Dato(gastosArr.Count == 0 ? "ninguno" : TextosContrato.Lista(gastosArr), null),
                "GastosArrendador" => Dato(gastosSoc.Count == 0 ? "ninguno en particular" : TextosContrato.Lista(gastosSoc), null),
                "FianzaLetra" => Dato(renta is null ? null : TextosContrato.Euros(c.Fianza), faltaRenta),
                "Fianza" => Dato(renta is null ? null : TextosContrato.Cifra(c.Fianza), faltaRenta),
                "FianzaMensualidadesLetra" => Dato(TextosContrato.Mensualidades(c.FianzaMensualidades), null),
                "GarantiaLetra" => Dato(renta is null ? null : TextosContrato.Euros(c.Garantia), faltaRenta),
                "Garantia" => Dato(renta is null ? null : TextosContrato.Cifra(c.Garantia), faltaRenta),
                "GarantiaMensualidadesLetra" => Dato(TextosContrato.Mensualidades(c.GarantiaMensualidades), null),
                "TratamientoAvalista" => Fijo(""),
                "NombreAvalista" => Dato(avalista?.Nombre, null),
                "TelefonoArrendador" => Dato(s.Telefono, FaltaSociedad("Teléfono de la sociedad", "Telefono")),
                "EmailArrendador" => Dato(s.Email, FaltaSociedad("Correo de la sociedad (cuenta de correo del ejercicio)", "Email")),
                "ContactosArrendatarios" => Dato(Contactos(arr.Select(x => x.T)), FaltaContrato("Al menos un arrendatario", "Arrendatarios")),
                "ContactosAvalistas" => Dato(Contactos(av.Select(x => x.T)), null),
                "ContactosIntervinientes" => Dato(ContactosIntervinientes(arr, av), null),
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
