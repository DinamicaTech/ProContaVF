using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Conceptos;
using ProConta.Facturacion.Facturas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.Sociedades;
using ProConta.Seguridad.Permisos;
using ProConta.Terceros;
using ProConta.Terceros.Contactos;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.Ventas;

/// <summary>Huéspedes dados de alta como clientes (reglas «Factura nominal al huésped»): cuántos, a cuántas ventas se ha puesto y qué no se ha podido hacer.</summary>
/// <summary>Resultado de corregir las ventas asignadas por el email ficticio de la plataforma (facturacion/reservas 2026-12-04 13:40).</summary>
public sealed record CorreccionHuespedes(int Ventas, int Facturas, int Apuntes, int Altas, int EmailsQuitados, IReadOnlyList<string> Detalle, IReadOnlyList<string> Incidencias);

/// <summary>
/// Resultado de completar los huéspedes con el parte de viajeros de Avaibook (facturacion/reservas 2026-12-14 09:38): reservas del
/// parte, cruzadas con su venta, fichas completadas, titulares sin documento, facturas emitidas completadas (y cuántas pasan a
/// completa), borradores que cambian de tipo, reservas que no cruzan y avisos.
/// </summary>
public sealed record CompletadoViajeros(int Reservas, int Cruzadas, int Fichas, int SinDocumento, int Facturas, int PasanACompleta, int Borradores,
    IReadOnlyList<string> SinCruzar, IReadOnlyList<string> Incidencias);

public sealed record AltaHuespedes(int Altas, int Ventas, IReadOnlyList<string> Incidencias)
{
    public static readonly AltaHuespedes Nada = new(0, 0, []);
}

/// <summary>Resultado de guardar una venta: la guardada o, si no se ha guardado, por qué (con el campo que corregir).</summary>
public sealed record ResultadoVenta(VentaPorFacturar? Venta, IReadOnlyList<Incidencia> Incidencias)
{
    public bool Guardada => Venta is not null;
}

/// <summary>Factura creada por «Facturar todo».</summary>
public sealed record FacturaDeVentas(int IdFactura, string Rotulo, string Cliente, string Descripcion, int Ventas, decimal Total, bool Validada, bool PendienteAeat = false);

/// <summary>Resultado de «Facturar todo»: las facturas creadas y lo que no se ha podido facturar (no detiene a los demás grupos).</summary>
public sealed record ResultadoFacturarVentas(IReadOnlyList<FacturaDeVentas> Facturas, IReadOnlyList<string> Incidencias)
{
    public bool SinIncidencias => Incidencias.Count == 0;
}

/// <summary>
/// Servicio de las ventas por facturar (facturacion/reservas): alta y edición manual, anulación, borrado de las manuales y
/// «Facturar todo». Los permisos son los de las facturas: FACTURAS.EDITAR (validar las creadas lo comprueba el servicio
/// de facturas con FACTURAS.VALIDAR).
/// </summary>
public sealed partial class ServicioVentas
{
    private readonly IBaseDatos _bd;
    private readonly IServicioSociedades _sociedades;
    private readonly ServicioFacturas _facturas;
    private readonly CatalogoConceptos _conceptos;
    private readonly IAutorizadorAcciones _autorizador;
    private readonly IReloj _reloj;
    private readonly IRepositorioTerceros? _terceros;
    private readonly ServicioRoles? _roles;

    /// <param name="terceros">Para dar de alta a los huéspedes como clientes (reglas «Factura nominal al huésped»); sin él, no se dan de alta.</param>
    /// <param name="roles">Rol de cliente y 430 de los huéspedes; sin él, no se dan de alta.</param>
    public ServicioVentas(IBaseDatos bd, IServicioSociedades sociedades, ServicioFacturas facturas, CatalogoConceptos conceptos, IAutorizadorAcciones? autorizador = null, IReloj? reloj = null,
        IRepositorioTerceros? terceros = null, ServicioRoles? roles = null)
    {
        _bd = bd;
        _sociedades = sociedades;
        _facturas = facturas;
        _conceptos = conceptos;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
        _reloj = reloj ?? RelojSistema.Instancia;
        _terceros = terceros;
        _roles = roles;
    }

    public CatalogoConceptos Conceptos => _conceptos;

    // ---------- lectura ----------

    public Task<VentaPorFacturar?> ObtenerAsync(int id) => _bd.EjecutarAsync(s => RepositorioVentas.CargarAsync(s, id));

    public Task<IReadOnlyList<VentaPorFacturar>> ListarAsync(string idSociedad, DateTime? desde = null, DateTime? hasta = null) =>
        _bd.EjecutarAsync(s => RepositorioVentas.ListarAsync(s, idSociedad, desde, hasta));

    /// <summary>
    /// Orígenes de la sociedad. Si aún no tiene ninguno, crea los habituales (Airbnb, Booking y Directa); el concepto, el IVA
    /// y el cliente de cada uno se ponen en Parámetros y tablas › Reglas de venta.
    /// </summary>
    public Task<IReadOnlyList<OrigenVenta>> OrigenesAsync(string idSociedad) =>
        _bd.EnTransaccionAsync(async s =>
        {
            var lista = await RepositorioVentas.OrigenesAsync(s, idSociedad);
            if (lista.Count > 0) return lista;
            foreach (var o in OrigenesIniciales(idSociedad)) await RepositorioVentas.InsertarOrigenAsync(s, o);
            return await RepositorioVentas.OrigenesAsync(s, idSociedad);
        });

    public static IReadOnlyList<OrigenVenta> OrigenesIniciales(string idSociedad) =>
    [
        new(0, idSociedad, "AIRBNB", "Airbnb", "Airbnb", false, true),
        new(0, idSociedad, "BOOKING", "Booking", "Booking.com;Booking", false, true),
        new(0, idSociedad, "DIRECTA", "Directa", null, true, true),
    ];

    public Task<IReadOnlyList<AlojamientoAvaibook>> AlojamientosAsync(string idSociedad) =>
        _bd.EjecutarAsync(s => RepositorioVentas.AlojamientosAsync(s, idSociedad));

    /// <summary>Reglas de venta de la sociedad (concepto, IVA y cliente por origen y activo).</summary>
    public Task<IReadOnlyList<ReglaVenta>> ReglasAsync(string idSociedad) =>
        _bd.EjecutarAsync(s => RepositorioVentas.ReglasAsync(s, idSociedad));

    /// <summary>Activos propios de la sociedad (no ajenos), para elegir el activo relacionado de una venta.</summary>
    public Task<IReadOnlyList<ActivoVenta>> ActivosAsync(string idSociedad) =>
        _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdActivo, Nombre, Codigo, IdCentroCoste FROM Activos WHERE IdSociedad = ? AND EsAjeno = False ORDER BY Nombre",
            f => new ActivoVenta(f.Entero("IdActivo"), (f.Texto("Nombre") ?? f.Texto("Codigo") ?? $"Activo {f.Entero("IdActivo")}").Trim(), f.EnteroNulo("IdCentroCoste")), idSociedad));

    /// <summary>Nombre de cada cliente (el de su tercero).</summary>
    public Task<IReadOnlyDictionary<int, string>> NombresClientesAsync() =>
        _bd.EjecutarAsync(async s =>
        {
            var filas = await s.ConsultarAsync("SELECT c.IdCliente, t.Nombre FROM Clientes AS c INNER JOIN Terceros AS t ON c.IdTercero = t.IdTercero",
                f => (f.Entero("IdCliente"), (f.Texto("Nombre") ?? "").Trim()));
            return (IReadOnlyDictionary<int, string>)filas.GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.First().Item2);
        });

    /// <summary>Nombre de cada proveedor (el de su tercero), para elegir el acreedor de la plataforma en las reglas de venta.</summary>
    public Task<IReadOnlyDictionary<int, string>> NombresProveedoresAsync() =>
        _bd.EjecutarAsync(async s =>
        {
            var filas = await s.ConsultarAsync("SELECT p.IdProveedor, t.Nombre FROM Proveedores AS p INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero WHERE p.Activo = True",
                f => (f.Entero("IdProveedor"), (f.Texto("Nombre") ?? "").Trim()));
            return (IReadOnlyDictionary<int, string>)filas.GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.First().Item2);
        });

    // ---------- alta y edición manual ----------

    public VentaPorFacturar Nueva(string idSociedad, OrigenVenta? origen) => new()
    {
        IdSociedad = idSociedad,
        IdOrigenVenta = origen?.IdOrigenVenta ?? 0,
        FechaReferencia = _reloj.Ahora.Date,
        Cantidad = 1m,
        Fuente = FuenteVenta.Manual,
    };

    /// <summary>Todo lo que impediría guardar la venta tal como está.</summary>
    public async Task<IReadOnlyList<Incidencia>> ComprobarAsync(VentaPorFacturar v)
    {
        var r = new List<Incidencia>();
        var origenes = await OrigenesAsync(v.IdSociedad);
        var origen = origenes.FirstOrDefault(o => o.IdOrigenVenta == v.IdOrigenVenta);
        var res = AgrupadorVentas.Resolver(v, await ReglasAsync(v.IdSociedad));
        if (origen is null) r.Add(new("Ventas.SinOrigen", "Elige el origen de la venta (Airbnb, Booking, Directa…).", "IdOrigenVenta"));
        else if (res.IdCliente is null && res.Regla is { FacturaAlHuesped: true } nominal)
        {
            // La regla factura a nombre de cada huésped: el cliente se da de alta al facturar con la 430 del cliente de la regla.
            if (nominal.IdCliente is null)
                r.Add(new("Ventas.SinCliente", $"La regla de venta de «{origen.Nombre}» factura a cada huésped pero no tiene el cliente que presta su cuenta 430: ponlo en Parámetros y tablas › Reglas de venta (o elige aquí el cliente de esta venta).", "IdCliente"));
            else if (string.IsNullOrWhiteSpace(v.Titular))
                r.Add(new("Ventas.SinHuesped", "Su regla de venta factura a nombre de cada huésped: escribe el nombre del huésped (o elige aquí el cliente de esta venta).", "Titular"));
        }
        else if (res.IdCliente is null)
            r.Add(new("Ventas.SinCliente", $"No hay regla de venta con cliente para «{origen.Nombre}» y este activo: elige el cliente al que se factura esta venta (o ponlo en Parámetros y tablas › Reglas de venta).", "IdCliente"));
        if (v.FechaReferencia == default) r.Add(new("Ventas.SinFecha", "Escribe la fecha de la venta (en una reserva, la de entrada): decide el mes en que se factura.", "FechaReferencia"));
        if (v.FechaFin is DateTime fin && fin.Date < v.FechaReferencia.Date)
            r.Add(new("Ventas.FechasAlReves", "La fecha final es anterior a la de entrada. Corrígela.", "FechaFin"));
        if (v.Cantidad <= 0m) r.Add(new("Ventas.CantidadNoValida", "La cantidad (noches) debe ser mayor que cero.", "Cantidad"));
        if (v.Importe == 0m) r.Add(new("Ventas.SinImporte", "Escribe el importe que se factura (lo que paga el huésped, comisión incluida).", "Importe"));
        if (origen is not null && res.IdConcepto is null)
            r.Add(new("Ventas.SinConcepto", $"No hay regla de venta con concepto para «{origen.Nombre}» y este activo: elige el concepto de esta venta (o ponlo en Parámetros y tablas › Reglas de venta).", "IdConcepto"));
        if (!string.IsNullOrWhiteSpace(v.CausaExencion) && v.TipoIva is > 0m)
            r.Add(new("Ventas.ExentaConIva", "Una venta exenta no lleva IVA: quita la causa de exención o el porcentaje.", "TipoIva"));
        if (!string.IsNullOrWhiteSpace(v.CausaExencion) && v.CausaExencion.Trim() is not ("E1" or "E2" or "E3" or "E4" or "E5" or "E6"))
            r.Add(new("Ventas.CausaNoValida", "La causa de exención debe ser E1 a E6, o quedar vacía si la venta no está exenta.", "CausaExencion"));
        return r;
    }

    /// <summary>Guarda una venta nueva o pendiente (concurrencia optimista). Una venta en borrador, facturada o anulada no se edita.</summary>
    public async Task<ResultadoVenta> GuardarAsync(VentaPorFacturar venta, Actor actor)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return new(null, [new("Seguridad.SinPermiso", "No tienes permiso para editar ventas por facturar. Pídeselo a quien administra los permisos.")]);
        var incidencias = await ComprobarAsync(venta);
        if (incidencias.Count > 0) return new(null, incidencias);
        try
        {
            var id = await _bd.EnTransaccionAsync(async s =>
            {
                var v = venta.Clonar();
                v.FechaModificacion = _reloj.Ahora;
                if (v.EsNueva)
                {
                    v.FechaAlta = _reloj.Ahora;
                    v.OperadorAlta = actor.Nombre;
                    return await RepositorioVentas.InsertarAsync(s, v);
                }
                var actual = await RepositorioVentas.CargarAsync(s, v.IdVentaPorFacturar)
                    ?? throw new ConflictoConcurrenciaException(new Error("Ventas.NoExiste", "La venta ya no existe: otro operador la ha borrado.", v.Rotulo, null, "Actualiza la lista de Ventas por facturar; si hay que registrarla, dala de alta de nuevo."));
                if (!actual.EsEditable)
                    throw new ConflictoConcurrenciaException(new Error("Ventas.NoEditable", $"La venta está {VentaPorFacturar.TextoEstado(actual.Estado).ToLowerInvariant()} y ya no se edita.", v.Rotulo,
                        "Otro operador la ha facturado o anulado mientras la tenías abierta.", "Actualiza la lista de Ventas por facturar; si está en un borrador y hay que cambiarla, borra antes ese borrador (vuelve a pendiente)."));
                await RepositorioVentas.ActualizarAsync(s, v);
                return v.IdVentaPorFacturar;
            });
            return new(await ObtenerAsync(id), []);
        }
        catch (ExcepcionDatos ex)
        {
            return new(null, [new(ex.Error.Codigo, ex.Error.Codigo.StartsWith("Ventas.", StringComparison.Ordinal) ? ex.Error.Mensaje
                : ex is ConflictoConcurrenciaException ? "Otro operador ha cambiado esta venta después de abrirla. Vuelve a abrirla y repite el cambio."
                : ex.Error.TextoOperador())]);
        }
    }

    /// <summary>Anula una venta pendiente (una reserva cancelada): ya no se factura. Se puede reactivar.</summary>
    public Task<Resultado> AnularAsync(int id, int versionLeida, string? motivo, Actor actor) => CambiarAnuladaAsync(id, versionLeida, true, motivo, actor);

    public Task<Resultado> ReactivarAsync(int id, int versionLeida, Actor actor) => CambiarAnuladaAsync(id, versionLeida, false, null, actor);

    private async Task<Resultado> CambiarAnuladaAsync(int id, int versionLeida, bool anular, string? motivo, Actor actor)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return SinPermiso<bool>(anular ? "anular ventas" : "reactivar ventas", VentaPorFacturar.RotuloDe(id));
        try
        {
            return await _bd.EnTransaccionAsync(async s =>
            {
                var v = await RepositorioVentas.CargarAsync(s, id);
                if (v is null) return Resultado.Fallo(new Error("Ventas.NoExiste", "La venta ya no existe.", VentaPorFacturar.RotuloDe(id), "Otro operador la ha borrado.", "Actualiza la lista."));
                if (v.Version != versionLeida) return Resultado.Fallo(new Error("Ventas.Conflicto", "Otro operador ha cambiado esta venta.", v.Rotulo, null, "Actualiza la lista y repite."));
                if (anular && !v.EsEditable)
                    return Resultado.Fallo(new Error("Ventas.NoAnulable", $"Solo se anula una venta pendiente; esta está {VentaPorFacturar.TextoEstado(v.Estado).ToLowerInvariant()}.", v.Rotulo, null,
                        v.Estado == EstadoVenta.EnBorrador ? "Borra antes el borrador de su factura (vuelve a pendiente) y anúlala después." : "Para corregir una venta facturada, rectifica su factura."));
                if (!anular && v.Estado != EstadoVenta.Anulada) return Resultado.Correcto();
                v.Anulada = anular;
                v.MotivoAnulacion = anular ? (string.IsNullOrWhiteSpace(motivo) ? $"Anulada por {actor.Nombre}" : motivo.Trim()) : null;
                v.FechaModificacion = _reloj.Ahora;
                await RepositorioVentas.ActualizarAsync(s, v);
                return Resultado.Correcto();
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado.Fallo(ex.Error);
        }
    }

    /// <summary>Borra una venta manual pendiente o anulada. Las importadas no se borran (volverían a entrar): se anulan.</summary>
    public async Task<Resultado> EliminarAsync(int id, int versionLeida)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return SinPermiso<bool>("eliminar ventas", VentaPorFacturar.RotuloDe(id));
        try
        {
            return await _bd.EnTransaccionAsync(async s =>
            {
                var v = await RepositorioVentas.CargarAsync(s, id);
                if (v is null) return Resultado.Correcto();
                if (v.Version != versionLeida) return Resultado.Fallo(new Error("Ventas.Conflicto", "Otro operador ha cambiado esta venta.", v.Rotulo, null, "Actualiza la lista y repite."));
                if (v.Fuente != FuenteVenta.Manual)
                    return Resultado.Fallo(new Error("Ventas.Importada", $"La venta viene de {(v.Fuente == FuenteVenta.Avaibook ? "Avaibook" : "el ERP")} y no se borra: volvería a entrar en la próxima importación.", v.Rotulo, null, "Anúlala si no se ha de facturar."));
                if (v.Estado is EstadoVenta.EnBorrador or EstadoVenta.Facturada)
                    return Resultado.Fallo(new Error("Ventas.ConFactura", $"La venta está en {v.RotuloFactura} y no se borra.", v.Rotulo, null, "Borra antes el borrador (vuelve a pendiente)."));
                await RepositorioVentas.BorrarAsync(s, id);
                return Resultado.Correcto();
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado.Fallo(ex.Error);
        }
    }

    // ---------- huéspedes como clientes ----------

    /// <summary>
    /// Factura nominal al huésped (facturacion/reservas 2026-11-25 14:13): cada venta pendiente sin cliente cuya regla de venta
    /// lo pide recibe como cliente a su huésped. El huésped se da de alta como tercero (persona física con el nombre, el email
    /// y el teléfono de la reserva, sin NIF hasta que se escriba en su ficha) con el rol de cliente y, como cuenta, la misma
    /// 430 que el cliente de la regla, que es la de todos los huéspedes del origen. Un huésped que repite (mismo email o, si
    /// no, mismo nombre y apellido entre los clientes de esa 430; el email solo si la ficha tiene el mismo nombre y no es el ficticio de la plataforma) reutiliza su ficha; con solo el nombre de pila, cada reserva tiene la suya. Es idempotente: lo llaman la importación de Avaibook y «Facturar todo».
    /// </summary>
    public async Task<AltaHuespedes> AsegurarClientesHuespedAsync(string idSociedad, Actor actor)
    {
        if (_terceros is null || _roles is null) return AltaHuespedes.Nada;
        var reglas = await ReglasAsync(idSociedad);
        if (!reglas.Any(r => r.Activa && r.FacturaAlHuesped)) return AltaHuespedes.Nada;
        await AjustarTipoBorradoresHuespedAsync(idSociedad, reglas);
        var pendientes = await _bd.EjecutarAsync(s => RepositorioVentas.PendientesAsync(s, idSociedad));
        var candidatas = pendientes
            .Select(v => (Venta: v, Regla: ReglaVenta.Para(reglas, v.IdOrigenVenta, v.IdActivo)))
            .Where(x => x.Venta.IdCliente is null && x.Regla is { FacturaAlHuesped: true } && !string.IsNullOrWhiteSpace(x.Venta.Titular))
            .ToList();
        if (candidatas.Count == 0) return AltaHuespedes.Nada;

        var estado = new EstadoHuespedes(await NombresClientesAsync());
        int ventas = 0;
        foreach (var (v, regla) in candidatas)
        {
            var idCliente = await ClienteDelHuespedAsync(v, regla!, idSociedad, actor, estado);
            if (idCliente is null) continue;
            var ahora = _reloj.Ahora;
            if (await _bd.EjecutarAsync(s => RepositorioVentas.AsignarClienteHuespedAsync(s, v.IdVentaPorFacturar, idCliente.Value, ahora))) ventas++;
        }
        return new AltaHuespedes(estado.Altas, ventas, estado.Incidencias);
    }

    /// <summary>Lo que se recuerda mientras se da de alta a los huéspedes de una tanda (para no consultar ni avisar dos veces).</summary>
    private sealed class EstadoHuespedes(IReadOnlyDictionary<int, string> nombres)
    {
        public IReadOnlyDictionary<int, string> Nombres { get; } = nombres;
        public List<string> Incidencias { get; } = [];
        public HashSet<int> Avisadas { get; } = [];
        public Dictionary<int, int?> Identidades { get; } = [];
        public Dictionary<(int, string), (int Id, string Nombre)> PorEmail { get; } = [];
        public Dictionary<(int, string), int> PorNombre { get; } = [];
        public int Altas { get; set; }
    }

    /// <summary>
    /// El cliente que corresponde al huésped de una venta cuya regla factura al huésped: su ficha si ya existe (mismo email real
    /// y mismo nombre, o mismo nombre completo, entre los clientes de la 430 de la regla) o una nueva. Null si no se puede
    /// (la incidencia queda en el estado).
    /// </summary>
    private async Task<int?> ClienteDelHuespedAsync(VentaPorFacturar v, ReglaVenta regla, string idSociedad, Actor actor, EstadoHuespedes estado)
    {
        if (regla.IdCliente is not int idClienteRegla)
        {
            if (estado.Avisadas.Add(regla.IdReglaVenta))
                estado.Incidencias.Add("Una regla de venta factura al huésped pero no tiene cliente: elige en ella el cliente cuya 430 compartirán los huéspedes (Parámetros y tablas › Reglas de venta).");
            return null;
        }
        if (!estado.Identidades.TryGetValue(idClienteRegla, out var identidad))
            estado.Identidades[idClienteRegla] = identidad = await _bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
                "SELECT IdIdentidadContable FROM CuentasClientesSociedad WHERE IdCliente = ? AND IdSociedad = ? AND Clase = 'CLIENTE'",
                f => f.EnteroNulo("IdIdentidadContable"), idClienteRegla, idSociedad));
        if (identidad is not int idIdentidad)
        {
            if (estado.Avisadas.Add(regla.IdReglaVenta))
                estado.Incidencias.Add($"El cliente «{estado.Nombres.GetValueOrDefault(idClienteRegla, $"cliente {idClienteRegla}")}» de una regla que factura al huésped no tiene cuenta 430 en esta sociedad: " +
                                       "ponle la 430 que compartirán los huéspedes en su ficha (Terceros) y vuelve a importar o a facturar.");
            return null;
        }

        // El email solo reconoce al huésped si es suyo y la ficha que lo tiene es de alguien con el mismo nombre: Airbnb no da el
        // email y Avaibook pone el mismo ficticio a todas sus reservas, que juntaba a todos los huéspedes en una ficha
        // (facturacion/reservas 2026-12-04 13:40).
        var email = EmailDelHuesped(v.EmailTitular);
        var nombre = NormalizarNombre(v.Titular);
        int? idCliente = null;
        if (email is not null)
        {
            if (estado.PorEmail.TryGetValue((idIdentidad, email.ToLowerInvariant()), out var yaVisto) && yaVisto.Nombre == nombre) idCliente = yaVisto.Id;
            else
            {
                var conEseEmail = await _bd.EjecutarAsync(s => s.ConsultarAsync(
                    "SELECT c.IdCliente, t.Nombre FROM (Terceros AS t INNER JOIN Clientes AS c ON c.IdTercero = t.IdTercero) " +
                    "INNER JOIN CuentasClientesSociedad AS x ON x.IdCliente = c.IdCliente " +
                    "WHERE t.Email = ? AND x.IdSociedad = ? AND x.Clase = 'CLIENTE' AND x.IdIdentidadContable = ? AND c.IdCliente <> ? ORDER BY c.IdCliente",
                    f => (Id: f.Entero("IdCliente"), Nombre: f.Texto("Nombre")), email, idSociedad, idIdentidad, idClienteRegla));
                idCliente = conEseEmail.Where(c => NormalizarNombre(c.Nombre) == nombre).Select(c => (int?)c.Id).FirstOrDefault();
            }
        }
        // Sin coincidencia por email (Booking inventa uno distinto en cada reserva), el mismo nombre completo entre los
        // huéspedes de esa 430 es el mismo huésped (facturacion/reservas 2026-11-30 17:50), pero solo con nombre y apellido: un nombre
        // de pila solo juntaría a huéspedes distintos, y entonces cada reserva tiene su ficha (2026-11-30 18:04).
        var nombreCompleto = nombre.Contains(' ');
        var nombreBuscado = string.Join(' ', v.Titular!.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (idCliente is null && nombreCompleto)
        {
            if (estado.PorNombre.TryGetValue((idIdentidad, nombre), out var yaVisto)) idCliente = yaVisto;
            else idCliente = await _bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
                "SELECT TOP 1 c.IdCliente FROM (Terceros AS t INNER JOIN Clientes AS c ON c.IdTercero = t.IdTercero) " +
                "INNER JOIN CuentasClientesSociedad AS x ON x.IdCliente = c.IdCliente " +
                "WHERE t.Nombre = ? AND x.IdSociedad = ? AND x.Clase = 'CLIENTE' AND x.IdIdentidadContable = ? AND c.IdCliente <> ? ORDER BY c.IdCliente",
                f => (int?)f.Entero("IdCliente"), nombreBuscado, idSociedad, idIdentidad, idClienteRegla));
        }
        if (idCliente is null)
        {
            var alta = await AltaHuespedAsync(v, idSociedad, idIdentidad, actor);
            if (!alta.EsCorrecto)
            {
                estado.Incidencias.Add($"{v.Rotulo} ({v.FechaReferencia:dd/MM/yyyy}): no he podido dar de alta a su huésped como cliente. {alta.Error!.TextoOperador()}");
                return null;
            }
            idCliente = alta.Valor;
            estado.Altas++;
        }
        if (email is not null) estado.PorEmail[(idIdentidad, email.ToLowerInvariant())] = (idCliente.Value, nombre);
        if (nombreCompleto) estado.PorNombre[(idIdentidad, nombre)] = idCliente.Value;
        return idCliente;
    }

    /// <summary>
    /// Corrección de una vez (facturacion/reservas 2026-12-04 13:40, opción A del propietario): las ventas cuya regla factura al
    /// huésped y que llegaron con el email ficticio de la plataforma se asignaron a la ficha del primer huésped con ese email.
    /// Cada una pasa a la ficha de su huésped (la que ya tenga por su nombre completo, o una nueva), y su factura, si es del
    /// cliente equivocado y no va a VeriFactu, cambia de destinatario sin cambiar número, importes ni cuenta (la 430 es la misma):
    /// cliente, nombre y razón social de la factura, una línea en su historial, y el cliente y el nombre en el texto de los
    /// apuntes de su asiento, con su rastro en el registro de cambios de apuntes. Después quita el email ficticio de ventas,
    /// fichas, contactos y facturas. Es idempotente: una segunda pasada no encuentra nada.
    /// </summary>
    public async Task<CorreccionHuespedes> CorregirHuespedesConEmailFicticioAsync(string idSociedad, Actor actor)
    {
        if (_terceros is null || _roles is null) return new CorreccionHuespedes(0, 0, 0, 0, 0, [], ["Faltan los servicios de terceros y roles."]);
        var reglas = await ReglasAsync(idSociedad);
        var todas = await _bd.EjecutarAsync(s => RepositorioVentas.ListarAsync(s, idSociedad));
        var estado = new EstadoHuespedes(await NombresClientesAsync());
        var detalle = new List<string>();
        int ventas = 0, facturas = 0, apuntes = 0;
        var lote = Guid.NewGuid();
        foreach (var v in todas.OrderBy(x => x.FechaReferencia).ThenBy(x => x.IdVentaPorFacturar))
        {
            if (v.IdCliente is not int idViejo || v.FacturadaFuera || string.IsNullOrWhiteSpace(v.Titular)) continue;
            if (string.IsNullOrWhiteSpace(v.EmailTitular) || EmailDelHuesped(v.EmailTitular) is not null) continue;
            if (ReglaVenta.Para(reglas, v.IdOrigenVenta, v.IdActivo) is not { FacturaAlHuesped: true } regla) continue;
            var nombreViejo = estado.Nombres.GetValueOrDefault(idViejo, "");
            if (NormalizarNombre(nombreViejo) == NormalizarNombre(v.Titular)) continue;

            v.EmailTitular = null;
            var idNuevo = await ClienteDelHuespedAsync(v, regla, idSociedad, actor, estado);
            if (idNuevo is not int idCliente || idCliente == idViejo) continue;
            var nombreNuevo = (await _bd.EjecutarAsync(s => s.EscalarAsync(
                "SELECT t.Nombre FROM Clientes AS c INNER JOIN Terceros AS t ON c.IdTercero = t.IdTercero WHERE c.IdCliente = ?", idCliente)))?.ToString()?.Trim() ?? v.Titular.Trim();
            var ahora = _reloj.Ahora;
            var (f, a, texto) = await _bd.EnTransaccionAsync<(int, int, string?)>(async s =>
            {
                if (await s.EjecutarAsync("UPDATE VentasPorFacturar SET IdCliente = ?, FechaModificacion = ?, Version = Version + 1 WHERE IdVentaPorFacturar = ? AND IdCliente = ?",
                        idCliente, ahora, v.IdVentaPorFacturar, idViejo) != 1)
                    return (0, 0, (string?)null);
                if (v.IdFactura is not int idFactura) return (0, 0, $"{v.Rotulo}: {nombreViejo} → {nombreNuevo} (sin factura)");
                var fac = await s.ConsultarPrimeroAsync("SELECT IdCliente, NumeroFactura, SinVeriFactu, IdAsientoContable, Historial FROM Facturas WHERE IdFactura = ?",
                    x => (Cliente: x.EnteroNulo("IdCliente"), Numero: x.Texto("NumeroFactura"), SinVeriFactu: x.Logico("SinVeriFactu"), Asiento: x.EnteroNulo("IdAsientoContable"), Historial: x.Texto("Historial")), idFactura);
                if (fac.Cliente != idViejo) return (0, 0, $"{v.Rotulo}: {nombreViejo} → {nombreNuevo}; su factura es de otro cliente y no se toca");
                if (!fac.SinVeriFactu)
                {
                    estado.Incidencias.Add($"La factura {fac.Numero} ({v.Rotulo}) se registró con VeriFactu: no cambio su destinatario. Si hace falta, rectifícala a nombre de {nombreNuevo}.");
                    return (0, 0, $"{v.Rotulo}: {nombreViejo} → {nombreNuevo}; factura {fac.Numero} sin tocar (VeriFactu)");
                }
                var linea = $"{ahora:dd/MM/yyyy HH:mm} · {actor} · Destinatario corregido: {nombreViejo} → {nombreNuevo} (huésped de la reserva; la venta llegó con el email ficticio de la plataforma)";
                await s.EjecutarAsync("UPDATE Facturas SET IdCliente = ?, Nombre = ?, RazonSocial = ?, EmailCliente = NULL, Historial = ?, Version = Version + 1 WHERE IdFactura = ?",
                    idCliente, nombreNuevo, nombreNuevo, string.IsNullOrEmpty(fac.Historial) ? linea : fac.Historial + Environment.NewLine + linea, idFactura);
                // Su registro del libro de IVA repercutido también pasa al huésped: el 347 y los libros leen el nombre de ahí (facturacion/factura-venta,
                // propietario 2026-12-16 18:44).
                await s.EjecutarAsync("UPDATE IVARepercutido SET IdCliente = ?, NombreCliente = ? WHERE IdFactura = ? AND IdCliente = ?",
                    idCliente, Recortar(nombreNuevo, 150), idFactura, idViejo);
                var cambiados = 0;
                if (fac.Asiento is int idAsiento)
                {
                    var filas = await s.ConsultarAsync("SELECT IdApunte, Orden, Descripcion, IdCliente FROM Apuntes WHERE IdAsiento = ?",
                        x => (Id: x.Entero("IdApunte"), Orden: x.Entero("Orden"), Descripcion: x.Texto("Descripcion"), Cliente: x.EnteroNulo("IdCliente")), idAsiento);
                    var motivo = $"Destinatario de la factura {fac.Numero} corregido: {nombreViejo} → {nombreNuevo}";
                    foreach (var ap in filas)
                    {
                        var descripcion = ap.Descripcion?.Replace(nombreViejo, nombreNuevo, StringComparison.Ordinal);
                        var cliente = ap.Cliente == idViejo ? idCliente : ap.Cliente;
                        if (descripcion == ap.Descripcion && cliente == ap.Cliente) continue;
                        await s.EjecutarAsync("UPDATE Apuntes SET Descripcion = ?, IdCliente = ? WHERE IdApunte = ?", descripcion, cliente, ap.Id);
                        foreach (var (campo, antes, despues) in new[] { ("Descripcion", ap.Descripcion, descripcion), ("IdCliente", ap.Cliente?.ToString(), cliente?.ToString()) })
                            if (antes != despues)
                                await s.EjecutarAsync(
                                    "INSERT INTO RegistroCambiosApuntes (IdLote, FechaHora, Operador, Motivo, IdAsiento, IdApunte, Orden, Operacion, Campo, ValorAntiguo, ValorNuevo) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                                    lote.ToString(), ahora, actor.ToString(), motivo, idAsiento, ap.Id, (short)ap.Orden, "MODIFICACION", campo, antes, despues);
                        cambiados++;
                    }
                }
                return (1, cambiados, $"{v.Rotulo}: {nombreViejo} → {nombreNuevo}; factura {fac.Numero} y {cambiados} apuntes");
            });
            if (texto is null) continue;
            ventas++; facturas += f; apuntes += a;
            detalle.Add(texto);
        }

        // El email ficticio no es de nadie: fuera de ventas, fichas, contactos y facturas.
        var quitados = await _bd.EnTransaccionAsync(async s =>
        {
            var n = 0;
            foreach (var (tabla, clave, campo) in new[] { ("VentasPorFacturar", "IdVentaPorFacturar", "EmailTitular"), ("Terceros", "IdTercero", "Email"), ("Facturas", "IdFactura", "EmailCliente") })
            {
                var filas = await s.ConsultarAsync($"SELECT {clave}, {campo} FROM {tabla} WHERE {campo} IS NOT NULL", x => (Id: x.Entero(clave), Email: x.Texto(campo)));
                foreach (var fila in filas.Where(x => !string.IsNullOrWhiteSpace(x.Email) && EmailDelHuesped(x.Email) is null && x.Email!.Contains('@')))
                    n += await s.EjecutarAsync($"UPDATE {tabla} SET {campo} = NULL WHERE {clave} = ?", fila.Id);
            }
            var contactos = await s.ConsultarAsync("SELECT IdDatoContacto, Valor FROM DatosContacto WHERE Tipo = 'EMAIL'", x => (Id: x.Entero("IdDatoContacto"), Email: x.Texto("Valor")));
            foreach (var c in contactos.Where(x => !string.IsNullOrWhiteSpace(x.Email) && x.Email!.Contains('@') && EmailDelHuesped(x.Email) is null))
                n += await s.EjecutarAsync("DELETE FROM DatosContacto WHERE IdDatoContacto = ?", c.Id);
            return n;
        });
        return new CorreccionHuespedes(ventas, facturas, apuntes, estado.Altas, quitados, detalle, estado.Incidencias);
    }

    /// <summary>
    /// El email del huésped que sirve para reconocerlo y para su ficha, o null si no hay o es uno ficticio de la plataforma
    /// («no_email_from_airbnb@guest.airbnb.com», «noreply@…»), que comparten huéspedes distintos (facturacion/reservas 2026-12-04 13:40).
    /// </summary>
    public static string? EmailDelHuesped(string? email)
    {
        var e = email?.Trim();
        if (string.IsNullOrEmpty(e)) return null;
        var arroba = e.IndexOf('@');
        if (arroba <= 0 || arroba == e.Length - 1) return null;
        var local = new string(e[..arroba].Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return local.StartsWith("noemail", StringComparison.Ordinal) || local.StartsWith("noreply", StringComparison.Ordinal)
            || local.StartsWith("donotreply", StringComparison.Ordinal) ? null : e;
    }

    /// <summary>Nombre para comparar huéspedes: sin mayúsculas ni espacios repetidos.</summary>
    internal static string NormalizarNombre(string? nombre) =>
        string.Join(' ', (nombre ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    private async Task<Resultado<int>> AltaHuespedAsync(VentaPorFacturar v, string idSociedad, int idIdentidad, Actor actor)
    {
        var nombre = v.Titular!.Trim();
        var tercero = new Tercero
        {
            TipoPersona = TipoPersona.Fisica,
            NombrePersona = nombre.Length <= 100 ? nombre : nombre[..100],
            Email = RepositorioVentas.Recortar(EmailDelHuesped(v.EmailTitular), 254),
            Telefono = RepositorioVentas.Recortar(v.TelefonoTitular, 50),
            Notas = $"Huésped dado de alta desde la venta {v.Rotulo}{(string.IsNullOrWhiteSpace(v.Referencia) ? "" : $" (reserva {v.Referencia.Trim()})")}. Escribe aquí su NIF y su dirección si pide factura completa.",
        };
        // El email y el teléfono van también a la lista de contactos, como los de cualquier ficha (terceros/contactos).
        if (tercero.Email?.Trim() is { Length: > 2 } correo && correo.IndexOf('@') is > 0 && !correo.EndsWith('@') && !correo.Contains(' '))
            tercero.DatosContacto.Add(new DatoContacto { Tipo = TipoDatoContacto.Email, Etiqueta = "Principal", Valor = correo, Activo = true });
        if (tercero.Telefono?.Trim() is { Length: > 0 } telefono)
            tercero.DatosContacto.Add(new DatoContacto { Tipo = TipoDatoContacto.Telefono, Etiqueta = "Principal", Valor = telefono, Activo = true });
        tercero.Roles.Cliente = new RolCliente { Activo = true };
        var guardado = await _terceros!.GuardarAsync(tercero, actor);
        if (!guardado.EsCorrecto) return Resultado<int>.Fallo(guardado.Errores);
        var rol = await _roles!.AsegurarClienteAsync(guardado.Valor.IdTercero);
        if (!rol.EsCorrecto) return rol;
        var cuenta = await _roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, rol.Valor, idSociedad, idIdentidad);
        return cuenta.EsCorrecto ? rol : Resultado<int>.Fallo(cuenta.Errores);
    }

    /// <summary>
    /// Importe con IVA hasta el que una factura simplificada es válida (RD 1619/2012, art. 4.1; el de 3.000 € es solo para la
    /// restauración, no para el alojamiento). Fijo por ley, no por regla (facturacion/reservas 2026-12-14 09:38).
    /// </summary>
    public const decimal LimiteSimplificada = 400m;

    /// <summary>
    /// Tipo de la factura nominal al huésped (facturacion/reservas 2026-12-14 09:38, sustituye a la de 2026-11-27 14:38): completa
    /// (F1) si el huésped tiene documento y la reserva pasa de <see cref="LimiteSimplificada"/>; si no, simplificada (F2), con el
    /// documento si lo tiene. Sin documento, simplificada sea cual sea el importe (decisión del propietario: muchos huéspedes no
    /// dan el NIF y asume el riesgo formal).
    /// </summary>
    public static string TipoFacturaHuesped(bool tieneNif, decimal total) => tieneNif && total > LimiteSimplificada ? "F1" : "F2";

    /// <summary>
    /// Los borradores de reservas con regla nominal se ponen en el tipo que toca con la ficha actual del huésped
    /// (<see cref="TipoFacturaHuesped"/>): un F1 sin documento o de hasta 400 € pasa a F2, y un F2 de más de 400 € cuyo huésped ya
    /// tiene documento pasa a F1 (facturacion/reservas 2026-11-27 14:38 y 2026-12-14 09:38). Devuelve los borradores cambiados.
    /// </summary>
    private async Task<int> AjustarTipoBorradoresHuespedAsync(string idSociedad, IReadOnlyList<ReglaVenta> reglas)
    {
        var borradores = await _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT DISTINCT f.IdFactura, f.TipoFactura, f.ImporteTotal, v.IdOrigenVenta, v.IdActivo, t.NIF FROM ((Facturas AS f INNER JOIN VentasPorFacturar AS v ON v.IdFactura = f.IdFactura) " +
            "INNER JOIN Clientes AS c ON c.IdCliente = f.IdCliente) INNER JOIN Terceros AS t ON t.IdTercero = c.IdTercero " +
            "WHERE v.IdSociedad = ? AND f.EstadoFactura = ? AND f.TipoFactura IN ('F1', 'F2')",
            x => (Id: x.Entero("IdFactura"), Tipo: x.Texto("TipoFactura")?.Trim(), Total: x.DecimalNulo("ImporteTotal") ?? 0m, Origen: x.Entero("IdOrigenVenta"), Activo: x.EnteroNulo("IdActivo"), Nif: x.Texto("NIF")),
            idSociedad, (byte)EstadoFactura.Borrador));
        var cambios = borradores.Where(b => ReglaVenta.Para(reglas, b.Origen, b.Activo) is { FacturaAlHuesped: true })
            .Select(b => (b.Id, Antes: b.Tipo, Despues: TipoFacturaHuesped(!string.IsNullOrWhiteSpace(b.Nif), b.Total)))
            .Where(b => b.Antes != b.Despues).DistinctBy(b => b.Id).ToList();
        var n = 0;
        foreach (var (id, antes, despues) in cambios)
            n += await _bd.EjecutarAsync(s => s.EjecutarAsync(
                "UPDATE Facturas SET TipoFactura = ?, Version = Version + 1 WHERE IdFactura = ? AND EstadoFactura = ? AND TipoFactura = ?", despues, id, (byte)EstadoFactura.Borrador, antes));
        return n;
    }

    // ---------- ocupación para el impuesto turístico ----------

    /// <summary>
    /// Guarda a mano el móvil de WhatsApp de la reserva (integraciones/whatsapp E5): vale en cualquier estado porque no cambia lo que se factura, y
    /// desde ese momento la importación de Avaibook ya no lo toca, tampoco si se deja vacío. Se guarda como «+» y las cifras con su prefijo.
    /// </summary>
    public async Task<Resultado> GuardarMovilWhatsAppAsync(int id, string? movil)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return Resultado.Fallo(SinPermiso<VentaPorFacturar>("cambiar el WhatsApp de las reservas", VentaPorFacturar.RotuloDe(id)).Errores);
        string? normalizado = null;
        if (!string.IsNullOrWhiteSpace(movil) && (normalizado = MovilesReserva.Normalizar(movil)) is null)
            return Resultado.Fallo(new Error("Ventas.WhatsAppNoValido", $"«{movil.Trim()}» no parece un móvil.", VentaPorFacturar.RotuloDe(id),
                "Para WhatsApp hace falta el móvil con su prefijo de país.", "Escríbelo con el prefijo, por ejemplo +34 600 000 001 o +44 7700 900123, o deja el campo vacío."));
        await _bd.EjecutarAsync(async s => { await RepositorioVentas.GuardarMovilWhatsAppAsync(s, id, normalizado); return true; });
        return Resultado.Correcto();
    }

    /// <summary>
    /// Guarda a mano las personas, los menores y la exención de una venta (facturacion/reservas/impuesto-turistico): vale en cualquier estado,
    /// también facturada o anulada, porque no cambia lo que se factura. Lo que cambia queda «a mano» y ninguna importación lo pisa; vaciar un
    /// número lo devuelve a «sin dato» para que la siguiente importación lo rellene.
    /// </summary>
    public async Task<Resultado<VentaPorFacturar>> GuardarOcupacionAsync(int id, int? personas, int? menores, bool exenta, string? motivo, Actor actor)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return SinPermiso<VentaPorFacturar>("cambiar las personas de las ventas", VentaPorFacturar.RotuloDe(id));
        if (personas is < 1 or > 99)
            return Resultado<VentaPorFacturar>.Fallo(new Error("Ventas.PersonasNoValidas", "Las personas deben ser entre 1 y 99.", VentaPorFacturar.RotuloDe(id), null,
                "Escribe cuántas personas se alojan (adultos más niños, sin bebés) o deja el campo vacío si no lo sabes."));
        if (menores is < 0 || menores is int m && personas is int p && m > p)
            return Resultado<VentaPorFacturar>.Fallo(new Error("Ventas.MenoresNoValidos", "Los menores no pueden ser negativos ni más que las personas.", VentaPorFacturar.RotuloDe(id), null,
                "Corrige el número de menores de 17 años, que se cuentan dentro de las personas."));
        var guardada = await _bd.EnTransaccionAsync(async s =>
        {
            var v = await RepositorioVentas.CargarAsync(s, id);
            if (v is null) return null;
            if (v.Personas != personas)
            {
                v.Personas = personas;
                v.OrigenPersonas = personas is null ? null : OrigenOcupacion.Mano;
            }
            if (v.Menores != menores)
            {
                v.Menores = menores;
                v.OrigenMenores = menores is null ? null : OrigenOcupacion.Mano;
            }
            v.EstanciaExenta = exenta;
            v.MotivoExencion = exenta ? Recortar(motivo, 255) : null;
            await RepositorioVentas.GuardarOcupacionAsync(s, v);
            // Revisadas las personas, el aviso de que Avaibook da otro número ya no hace falta.
            if (v.Incidencia?.Contains(TextoIncidenciaPersonas, StringComparison.Ordinal) == true)
            {
                await RepositorioVentas.AnotarIncidenciaAsync(s, id, null);
                v.Incidencia = null;
            }
            return v;
        });
        return guardada is null
            ? Resultado<VentaPorFacturar>.Fallo(new Error("Ventas.NoExiste", "La venta ya no existe.", VentaPorFacturar.RotuloDe(id), "Otro operador la ha borrado.", "Actualiza la lista."))
            : Resultado<VentaPorFacturar>.Correcto(guardada);
    }

    /// <summary>Final del texto de la incidencia de personas que cambian en Avaibook (lo reconoce <see cref="GuardarOcupacionAsync"/> para quitarla).</summary>
    internal const string TextoIncidenciaPersonas = "Revisa las personas en su ficha.";

    // ---------- parte de viajeros de Avaibook ----------

    /// <summary>
    /// Completa la identificación de los huéspedes con el parte de viajeros de Avaibook (facturacion/reservas 2026-12-14 09:38).
    /// Cada reserva del parte se cruza con su venta por el código de Avaibook (IdAvaibook) o, si ninguna lo tiene, por fecha de entrada, fecha de salida y nombre del titular (al menos dos palabras
    /// en común con un viajero); solo cuentan las ventas con regla «a cada huésped» cuyo cliente es la ficha del huésped. Del
    /// titular se escriben en esa ficha el documento, su clase y el país y, si vienen, el municipio y el código postal, pero solo en
    /// los campos vacíos: lo que ya tiene la ficha nunca se pisa. Del resto de viajeros no se guarda nada. Después:
    /// <list type="bullet">
    /// <item>los borradores se ponen en su tipo (<see cref="TipoFacturaHuesped"/>) y al validarse toman la ficha;</item>
    /// <item>una factura ya emitida de ese huésped sin identificación y sin VeriFactu recibe el documento, el país y la población en la
    /// factura y en su registro de IVA, con una línea en su historial, sin cambiar número, importes ni asiento; si pasa de 400 €
    /// pasa a completa (F1) y si no, sigue simplificada (F2) con el documento;</item>
    /// <item>una factura registrada con VeriFactu no se toca: queda como incidencia.</item>
    /// </list>
    /// Es idempotente: una segunda pasada con el mismo fichero no cambia nada.
    /// </summary>
    /// <remarks>Con <paramref name="simular"/> no escribe nada: solo cuenta las fichas que completaría (lo enseña el diálogo antes de «Aplicar»).</remarks>
    public async Task<Resultado<CompletadoViajeros>> CompletarConViajerosAsync(string idSociedad, IReadOnlyList<ReservaViajerosAvaibook> parte, Actor actor, bool simular = false)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return SinPermiso<CompletadoViajeros>("completar los huéspedes de las ventas", null);
        if (_terceros is null) return Resultado<CompletadoViajeros>.Fallo(new Error("Ventas.SinTerceros", "No puedo completar las fichas de los huéspedes.", null,
            "Falta el servicio de terceros en esta pantalla.", "Avisa a quien te da soporte con «Copiar»."));
        var reglas = await ReglasAsync(idSociedad);
        var ventas = (await _bd.EjecutarAsync(s => RepositorioVentas.ListarAsync(s, idSociedad)))
            .Where(v => !v.Anulada && v.IdCliente is int c && !string.IsNullOrWhiteSpace(v.Titular) && v.FechaFin is not null
                && ReglaVenta.Para(reglas, v.IdOrigenVenta, v.IdActivo) is { FacturaAlHuesped: true } r && r.IdCliente != c)
            .ToList();
        var porFechas = ventas.ToLookup(v => (v.FechaReferencia.Date, v.FechaFin!.Value.Date));
        var porCodigo = ventas.Where(v => !string.IsNullOrWhiteSpace(v.IdAvaibook)).GroupBy(v => v.IdAvaibook!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var sinCruzar = new List<string>();
        var incidencias = new List<string>();
        var cruces = new List<(VentaPorFacturar Venta, ViajeroAvaibook Titular, ReservaViajerosAvaibook Reserva)>();
        foreach (var reserva in parte)
        {
            // Primero por el código de Avaibook de la venta (facturacion/reservas 2026-12-15 18:22): la reserva es segura y basta con
            // reconocer al titular entre sus viajeros, con dos palabras del nombre o, si no, con una que solo comparta él.
            if (porCodigo.GetValueOrDefault(reserva.IdAvaibook.Trim()) is VentaPorFacturar porId)
            {
                if ((TitularEnParte(porId.Titular, reserva.Viajeros) ?? TitularEnParte(porId.Titular, reserva.Viajeros, 1)) is ViajeroAvaibook titularPorId)
                    cruces.Add((porId, titularPorId, reserva));
                else
                    sinCruzar.Add($"Reserva {reserva.IdAvaibook} ({porId.Rotulo}, {reserva.Viajeros.Count} viajeros): no reconozco al titular {porId.Titular!.Trim()} entre los viajeros registrados; completa su ficha a mano.");
                continue;
            }
            var candidatas = porFechas[(reserva.Entrada.Date, reserva.Salida.Date)]
                .Select(v => (Venta: v, Titular: TitularEnParte(v.Titular, reserva.Viajeros)))
                .Where(x => x.Titular is not null).ToList();
            if (candidatas.Count == 1) cruces.Add((candidatas[0].Venta, candidatas[0].Titular!, reserva));
            else sinCruzar.Add($"Reserva {reserva.IdAvaibook} ({reserva.Entrada:dd/MM/yyyy}–{reserva.Salida:dd/MM/yyyy}, {reserva.Viajeros.Count} viajeros): " +
                (candidatas.Count == 0 ? "no hay ninguna venta de un huésped con esas fechas y ese nombre." : $"casa con {candidatas.Count} ventas a la vez; complétala a mano."));
        }

        int fichas = 0, facturas = 0, completas = 0, sinDocumento = 0;
        var hechas = new HashSet<int>();
        foreach (var (venta, titular, reserva) in cruces)
        {
            if (titular.Identificacion() is not IdentificacionViajero id)
            {
                sinDocumento++;
                continue;
            }
            var idTercero = await _bd.EjecutarAsync(s => Instantaneas.TerceroDelClienteAsync(s, venta.IdCliente!.Value));
            if (idTercero is not int it || await _terceros.ObtenerAsync(it) is not Tercero t) continue;
            if (hechas.Add(it))
            {
                if (simular)
                {
                    if (string.IsNullOrWhiteSpace(t.Nif)) fichas++;
                    continue;
                }
                if (string.IsNullOrWhiteSpace(t.Nif))
                {
                    t.Nif = id.Documento;
                    t.TipoIdentificacion = id.Tipo;
                    if (string.IsNullOrWhiteSpace(t.Pais) && id.Pais is not null) t.Pais = id.Pais;
                    if (string.IsNullOrWhiteSpace(t.Poblacion) && !string.IsNullOrWhiteSpace(titular.Municipio)) t.Poblacion = Recortar(titular.Municipio, 100);
                    if (string.IsNullOrWhiteSpace(t.CodigoPostal) && !string.IsNullOrWhiteSpace(titular.CodigoPostal)) t.CodigoPostal = Recortar(titular.CodigoPostal, 20);
                    var guardado = await _terceros.GuardarAsync(t, actor);
                    if (!guardado.EsCorrecto)
                    {
                        incidencias.Add($"{venta.Rotulo}: no he podido completar la ficha de {venta.Titular!.Trim()}. {string.Join(" ", guardado.Errores.Select(e => e.TextoOperador()))}");
                        continue;
                    }
                    fichas++;
                }
                else if (!string.Equals(Nif.Normalizar(t.Nif), Nif.Normalizar(id.Documento), StringComparison.Ordinal))
                    incidencias.Add($"{venta.Rotulo}: la ficha de {venta.Titular!.Trim()} ya tiene otro documento y no lo cambio; revísala si el del parte de viajeros es el bueno.");
            }
            if (simular) continue;
            if (venta.IdFactura is int idFactura)
            {
                var r = await CompletarFacturaEmitidaAsync(idFactura, venta, actor);
                if (r.Incidencia is not null) incidencias.Add(r.Incidencia);
                if (r.Cambiada) facturas++;
                if (r.Completa) completas++;
            }
        }
        var borradores = simular ? 0 : await AjustarTipoBorradoresHuespedAsync(idSociedad, reglas);
        return Resultado<CompletadoViajeros>.Correcto(new CompletadoViajeros(parte.Count, cruces.Count, fichas, sinDocumento, facturas, completas, borradores, sinCruzar, incidencias));
    }

    /// <summary>
    /// El viajero de la reserva que es el titular de la venta: el único con al menos <paramref name="minimo"/> palabras (dos por defecto) de su
    /// nombre completo en común con el titular (sin mayúsculas ni acentos), o null si no hay ninguno o hay varios.
    /// </summary>
    internal static ViajeroAvaibook? TitularEnParte(string? titular, IReadOnlyList<ViajeroAvaibook> viajeros, int minimo = 2)
    {
        var palabras = Palabras(titular);
        if (palabras.Count < minimo) return null;
        var casan = viajeros.Where(v => Palabras(v.NombreCompleto).Intersect(palabras).Count() >= minimo).ToList();
        return casan.Count == 1 ? casan[0] : null;
    }

    private static HashSet<string> Palabras(string? texto)
    {
        var sinAcentos = new string((texto ?? "").Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        return sinAcentos.ToLowerInvariant().Split([' ', '-', '\'', ','], StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length > 1).ToHashSet();
    }

    private static string? Recortar(string? texto, int maximo)
    {
        var t = texto?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= maximo ? t : t[..maximo];
    }

    /// <summary>
    /// Identificación del huésped en una factura suya ya emitida (validada y sin VeriFactu) que no la tenía: documento, clase, país,
    /// código postal y población de la ficha actual, en la factura y en su registro de IVA, y una línea en su historial. Pasa a
    /// completa si supera <see cref="LimiteSimplificada"/>. No cambia número, importes, cuentas ni asiento.
    /// </summary>
    private async Task<(bool Cambiada, bool Completa, string? Incidencia)> CompletarFacturaEmitidaAsync(int idFactura, VentaPorFacturar venta, Actor actor)
    {
        var instantanea = await _facturas.InstantaneaClienteAsync(venta.IdCliente!.Value);
        if (instantanea is null || string.IsNullOrWhiteSpace(instantanea.Nif)) return (false, false, null);
        var ahora = _reloj.Ahora;
        return await _bd.EnTransaccionAsync<(bool, bool, string?)>(async s =>
        {
            var f = await s.ConsultarPrimeroAsync("SELECT IdCliente, NumeroFactura, EstadoFactura, TipoFactura, CIF, SinVeriFactu, ImporteTotal, CodigoPostalCliente, PoblacionCliente, Historial FROM Facturas WHERE IdFactura = ?",
                x => (Cliente: x.EnteroNulo("IdCliente"), Numero: x.Texto("NumeroFactura"), Estado: x.EnteroNulo("EstadoFactura"), Tipo: x.Texto("TipoFactura")?.Trim(), Cif: x.Texto("CIF"),
                    SinVeriFactu: x.Logico("SinVeriFactu"), Total: x.DecimalNulo("ImporteTotal") ?? 0m, Cp: x.Texto("CodigoPostalCliente"), Poblacion: x.Texto("PoblacionCliente"), Historial: x.Texto("Historial")), idFactura);
            if (f == default || f.Cliente != venta.IdCliente || f.Estado != (int)EstadoFactura.Validada || f.Tipo is not ("F1" or "F2") || !string.IsNullOrWhiteSpace(f.Cif))
                return (false, false, null);
            if (!f.SinVeriFactu)
                return (false, false, $"La factura {f.Numero} ({venta.Rotulo}) se registró con VeriFactu: no le añado el documento del huésped. Si lo pide, hazle una factura en sustitución de la simplificada.");
            var tipo = TipoFacturaHuesped(true, f.Total) == "F1" ? "F1" : f.Tipo;
            var cp = string.IsNullOrWhiteSpace(f.Cp) ? instantanea.CodigoPostal : f.Cp;
            var poblacion = string.IsNullOrWhiteSpace(f.Poblacion) ? instantanea.Poblacion : f.Poblacion;
            var linea = $"{ahora:dd/MM/yyyy HH:mm} · {actor} · Documento del huésped añadido desde el parte de viajeros de Avaibook" +
                (tipo != f.Tipo ? $"; pasa de simplificada a completa (más de {LimiteSimplificada:N0} €)" : "") + ". Regenera el PDF si lo vas a enviar.";
            await s.EjecutarAsync("UPDATE Facturas SET CIF = ?, PaisCliente = ?, TipoIdentificacionCliente = ?, CodigoPostalCliente = ?, PoblacionCliente = ?, TipoFactura = ?, Historial = ?, Version = Version + 1 WHERE IdFactura = ?",
                instantanea.Nif, instantanea.Pais, instantanea.TipoIdentificacion, cp, poblacion, tipo,
                string.IsNullOrEmpty(f.Historial) ? linea : f.Historial + Environment.NewLine + linea, idFactura);
            await s.EjecutarAsync("UPDATE IVARepercutido SET IdentificacionFiscalCliente = ?, PaisCliente = ? WHERE IdFactura = ? AND (IdentificacionFiscalCliente IS NULL OR IdentificacionFiscalCliente = '')",
                Recortar(instantanea.Nif, 30), Recortar(instantanea.Pais, 3), idFactura);
            return (true, tipo == "F1" && f.Tipo != "F1", null);
        });
    }

    // ---------- facturación ----------

    /// <summary>Catálogos para resolver y agrupar las ventas de la sociedad, con los conceptos en el ejercicio de hoy (el de las facturas).</summary>
    public async Task<(DatosVentas Datos, SociedadEjercicio? Ejercicio)> DatosAsync(string idSociedad)
    {
        var hoy = _reloj.Ahora.Date;
        var ejercicio = (await _sociedades.ListarEjerciciosAsync(idSociedad)).FirstOrDefault(e => e.Ejercicio == hoy.Year);
        var conceptos = ejercicio is null ? [] : await _conceptos.ListarAsync(ejercicio.Contexto);
        return (new DatosVentas((await OrigenesAsync(idSociedad)).ToDictionary(o => o.IdOrigenVenta), await ReglasAsync(idSociedad), await NombresClientesAsync(),
            (await ActivosAsync(idSociedad)).ToDictionary(a => a.IdActivo), conceptos.ToDictionary(c => c.IdConcepto)), ejercicio);
    }

    /// <summary>
    /// Qué haría «Facturar todo» con las ventas pendientes indicadas (todas si no se indican; con <paramref name="hasta"/>, solo
    /// las de fecha de referencia hasta ese día): los grupos (una factura cada uno) y las ventas que no se pueden facturar con
    /// su motivo. No cambia nada.
    /// </summary>
    public async Task<IReadOnlyList<GrupoVentas>> PrevisualizarAsync(string idSociedad, IReadOnlySet<int>? soloVentas = null, DateTime? hasta = null, Actor? actor = null)
    {
        // Con el operador, antes se dan de alta los huéspedes de las reglas nominales, para que la previsualización ya los vea como clientes.
        if (actor is not null && await _autorizador.PuedeAsync(Acciones.FacturasEditar)) await AsegurarClientesHuespedAsync(idSociedad, actor);
        var (d, _) = await DatosAsync(idSociedad);
        var pendientes = await _bd.EjecutarAsync(s => RepositorioVentas.PendientesAsync(s, idSociedad, hasta));
        return AgrupadorVentas.Agrupar(soloVentas is null ? pendientes : pendientes.Where(v => soloVentas.Contains(v.IdVentaPorFacturar)), d);
    }

    /// <summary>
    /// «Facturar todo» (facturacion/reservas 2026-11-14 17:15): factura las ventas pendientes indicadas según su regla de
    /// venta: una factura por cliente, origen, periodo (el de la agrupación de la regla) y, si la regla separa por activo,
    /// activo; con fecha de hoy, en la serie predeterminada del ejercicio de hoy. Cada factura y el enlace de sus ventas se
    /// guardan en una sola transacción: si otra sesión ya ha facturado alguna de sus ventas, no se crea esa factura. Las
    /// reglas que piden «facturar y exportar» pasan después cada factura por la validación normal (número, instantánea, paso
    /// fiscal y asiento); si no se puede validar, queda en borrador y se avisa. <paramref name="validar"/> impone lo mismo a
    /// todas, diga lo que diga su regla.
    /// </summary>
    public async Task<Resultado<ResultadoFacturarVentas>> FacturarAsync(string idSociedad, Actor actor, IReadOnlySet<int>? soloVentas = null, DateTime? hasta = null, bool? validar = null)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return SinPermiso<ResultadoFacturarVentas>("facturar ventas", null);
        var (d, ejercicio) = await DatosAsync(idSociedad);
        var hoy = _reloj.Ahora.Date;
        if (ejercicio is null)
            return Resultado<ResultadoFacturarVentas>.Fallo(new Error("Ventas.SinEjercicio", $"La sociedad no tiene el ejercicio {hoy.Year}, que es donde van las facturas de hoy.", null, null, "Créalo en Parámetros y tablas › Ejercicios."));
        if (ejercicio.Cerrado)
            return Resultado<ResultadoFacturarVentas>.Fallo(new Error("Ventas.EjercicioCerrado", $"El ejercicio {hoy.Year} está cerrado y no admite facturas nuevas.", null,
                "Las facturas de las ventas se crean con la fecha de hoy, y un ejercicio cerrado solo se puede consultar.", "Si hay que facturar en él, reabre el ejercicio con el proceso contable autorizado y vuelve a «Facturar todo»."));

        var huespedes = await AsegurarClientesHuespedAsync(idSociedad, actor);
        if (huespedes.Altas > 0 || huespedes.Ventas > 0) (d, _) = await DatosAsync(idSociedad);
        var pendientes = await _bd.EjecutarAsync(s => RepositorioVentas.PendientesAsync(s, idSociedad, hasta));
        var grupos = AgrupadorVentas.Agrupar(soloVentas is null ? pendientes : pendientes.Where(v => soloVentas.Contains(v.IdVentaPorFacturar)), d);
        var incidencias = grupos.Where(g => !g.Facturable)
            .Select(g => $"{g.Ventas[0].Rotulo} ({g.Ventas[0].FechaReferencia:dd/MM/yyyy}, {g.Ventas[0].Importe:N2} €): {g.Problema}").ToList();
        incidencias.AddRange(huespedes.Incidencias);
        var creadas = new List<FacturaDeVentas>();

        foreach (var g in grupos.Where(g => g.Facturable))
        {
            var borrador = await _facturas.NuevoBorradorAsync(ejercicio.Contexto);
            if (!borrador.EsCorrecto)
            {
                incidencias.Add($"{g.Descripcion}: {string.Join(" ", borrador.Errores.Select(e => e.TextoOperador()))}");
                continue;
            }
            var propuesta = await _facturas.PropuestaClienteAsync(g.Clave!.IdCliente, idSociedad);
            // A nombre del huésped paga la plataforma: forma y día de pago de la última factura del cliente de la regla
            // (facturacion/reservas 2026-11-30 18:45), no los de por defecto del ejercicio.
            var reglaGrupo = AgrupadorVentas.Resolver(g.Ventas[0], d.Reglas).Regla;
            if (reglaGrupo is { FacturaAlHuesped: true, IdCliente: int idPagador } && idPagador != g.Clave.IdCliente)
                propuesta = await _facturas.PropuestaClienteAsync(idPagador, idSociedad);
            FacturaVenta f = borrador.Valor;
            f.IdCliente = g.Clave.IdCliente;
            f.FechaFactura = hoy;
            f.FechaOperacion = g.Clave.Hasta < hoy ? g.Clave.Hasta : hoy;
            f.FechaInicioValidez = g.Clave.Desde;
            f.FechaFinValidez = g.Clave.Hasta;
            f.Descripcion = g.Descripcion;
            if (propuesta?.FormaDePago is byte forma) f.FormaDePago = forma;
            if (propuesta?.DiaDePago is byte dia) f.DiaDePago = dia;
            f.TipoRetencion = 0m;
            if (reglaGrupo is { FacturaAlHuesped: true })
                f.TipoFactura = TipoFacturaHuesped(await TieneNifAsync(g.Clave.IdCliente), g.Total);
            foreach (var v in g.Ventas)
            {
                var res = AgrupadorVentas.Resolver(v, d.Reglas);
                f.AnadirLinea(AgrupadorVentas.Linea(v, res, d.Conceptos[res.IdConcepto!.Value], v.IdActivo is int a ? d.Activos[a] : null, d.Origenes.GetValueOrDefault(v.IdOrigenVenta)));
            }
            var ahora = _reloj.Ahora;
            f.Anotar(ahora, actor.Nombre, $"Creada por «Facturar todo» con {g.Ventas.Count} {(g.Ventas.Count == 1 ? "venta" : "ventas")} ({string.Join(", ", g.Ventas.Select(v => v.IdVentaPorFacturar))})");
            try
            {
                var idFactura = await _bd.EnTransaccionAsync(async s =>
                {
                    var id = await RepositorioFacturas.InsertarAsync(s, f);
                    foreach (var v in g.Ventas)
                        if (!await RepositorioVentas.EnlazarFacturaAsync(s, v.IdVentaPorFacturar, v.Version, id, ahora))
                            throw new ConflictoConcurrenciaException(new Error("Ventas.Conflicto", $"{v.Rotulo} ha cambiado o ya está facturada.", v.Rotulo, "Otro operador la ha cambiado o facturado a la vez; no se ha creado la factura de su grupo.", "Actualiza la lista de Ventas por facturar y vuelve a «Facturar todo» si sigue pendiente."));
                    return id;
                });
                var rotulo = FacturaVenta.RotuloBorrador(idFactura);
                var validada = false;
                var pendienteAeat = false;
                if (validar ?? g.Validar)
                {
                    var leida = await _facturas.ObtenerAsync(idFactura);
                    var r = await _facturas.ValidarAsync(idFactura, leida!.Version, actor, aceptarAvisos: true);
                    // Con VeriFactu, numerada sin aceptar por la AEAT: sigue pendiente de validar y no cuenta como validada.
                    validada = r.Validada && !r.PendienteAeat;
                    if (r.PendienteAeat)
                    {
                        pendienteAeat = true;
                        rotulo = r.Factura!.NumeroFactura ?? rotulo;
                        incidencias.Add($"{rotulo} ({g.Descripcion}): {r.MotivoPendiente}");
                    }
                    else if (r.Validada)
                    {
                        rotulo = r.Factura!.NumeroFactura ?? rotulo;
                        if (!r.Contabilizada)
                            incidencias.Add($"{rotulo} validada sin asiento: {string.Join(" ", (r.ErrorContabilizacion ?? []).Select(e => e.Mensaje))} Contabilízala desde Facturas.");
                    }
                    else
                        incidencias.Add($"{rotulo} ({g.Descripcion}) creado pero no validado; queda como borrador. {string.Join(" ", r.Incidencias.Select(i => i.Mensaje))}");
                }
                creadas.Add(new FacturaDeVentas(idFactura, rotulo, g.Cliente, g.Descripcion, g.Ventas.Count, g.Total, validada, pendienteAeat));
            }
            catch (ExcepcionDatos ex)
            {
                incidencias.Add($"{g.Descripcion}: no se ha creado la factura. {ex.Error.Mensaje} Actualiza la lista y vuelve a facturar si hace falta.");
            }
        }
        return Resultado<ResultadoFacturarVentas>.Correcto(new ResultadoFacturarVentas(creadas, incidencias));
    }

    private Task<bool> TieneNifAsync(int idCliente) =>
        _bd.EjecutarAsync(async s => await s.EscalarAsync("SELECT t.NIF FROM Clientes AS c INNER JOIN Terceros AS t ON c.IdTercero = t.IdTercero WHERE c.IdCliente = ?", idCliente)
            is string nif && !string.IsNullOrWhiteSpace(nif));

    private static Resultado<T> SinPermiso<T>(string que, string? registro) =>
        Resultado<T>.Fallo(new Error("Seguridad.SinPermiso", $"No tienes permiso para {que}.", registro, null, "Pídeselo a quien administra los permisos."));
}
