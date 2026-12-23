using System.Globalization;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Bancos;

/// <summary>
/// Parámetros y tablas › Cobros y pagos › «Cuentas bancarias» (norma43/bancos 2026-12-05 19:19): alta, cambio y baja de las cuentas
/// bancarias de la empresa de trabajo con su 572, su 555 de pendientes y su 555 de divisiones (norma43/dividir-linea). «Editar cuenta…» de la pantalla Bancos abre aquí la ficha de la
/// cuenta elegida. Se encuentra también como «bancos» y «bancarias» (requisito del propietario).
/// </summary>
public sealed class ProveedorCuentasBancarias(MantenimientoCuentasBancarias servicio) : ProveedorBase
{
    public const string ClaveProveedor = "cuentasbancarias";

    private static readonly string[] CamposCcc = ["Entidad", "Oficina", "Cuenta", "Divisa"];

    public override string Clave => ClaveProveedor;
    public override string Titulo => "Cuentas bancarias";
    public override string Categoria => "Cobros y pagos";
    public override string Finalidad => "Cuentas bancarias de la empresa de trabajo: sus datos, la 572 del banco y la 555 de los movimientos pendientes de contabilizar.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override string NombreRegistro => "cuenta bancaria";
    public override IReadOnlyList<string> Sinonimos =>
        ["bancos", "banco", "bancarias", "cuenta bancaria", "cuentas bancarias", "iban", "ccc", "572", "555", "pendientes", "divisiones", "norma 43", "n43", "tesoreria"];

    public override IReadOnlyList<GrupoCampos> Grupos =>
    [
        new("datos", "Datos de la cuenta") { Descripcion = "Basta con el IBAN: la entidad, la oficina y el número de cuenta se sacan de él al guardar." },
        new("contable", "Cuentas contables") { Descripcion = "Cambiarlas no toca los asientos ya grabados: los movimientos que se contabilicen desde ahora usan las nuevas." },
    ];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Nombre", "Nombre") { Grupo = "datos", Longitud = 100, Ancho = "l", Sinonimos = ["banco", "nombre"],
            Ayuda = "Nombre con que reconoces la cuenta en Bancos, en las líneas bancarias y en las formas de pago (por ejemplo «Santander»). Vacío: la entidad, la oficina y la cuenta." },
        new("Iban", "IBAN", TipoCampo.Codigo) { Grupo = "datos", Longitud = 34, Ancho = "m", Sinonimos = ["iban", "transferencia"],
            Ayuda = "IBAN de la cuenta, con o sin espacios. Sale en las facturas de las formas de pago que se cobran en ella. Se comprueban sus dígitos de control." },
        new("Activa", "Activa", TipoCampo.Logico) { Grupo = "datos", Sinonimos = ["activa", "inactiva", "baja"],
            Ayuda = "Desmárcala en una cuenta que ya no usas: deja de ofrecerse al importar y en las formas de pago, y conserva su historia." },
        new("Virtual", "Virtual", TipoCampo.Logico) { Grupo = "datos", Sinonimos = ["virtual", "ficticia", "remesas", "sepa", "devueltos", "divisiones"],
            Ayuda = "Márcala en una cuenta que no es una cuenta real del banco (remesas SEPA, recibos devueltos, divisiones): Inicio no avisa de que le faltan extractos " +
                "y Bancos no le busca huecos. Sus movimientos se siguen contabilizando y cuadrando como los de cualquier banco." },
        new("Entidad", "Entidad", TipoCampo.Codigo) { Grupo = "datos", Longitud = 4, Ancho = "xs", NuevaFila = true, Sinonimos = ["entidad", "ccc"],
            Ayuda = "Código de la entidad, cuatro cifras (posiciones 5 a 8 del IBAN). Con él, la oficina, la cuenta y la divisa reconoce el Norma 43 la cuenta. Vacío: se saca del IBAN." },
        new("Oficina", "Oficina", TipoCampo.Codigo) { Grupo = "datos", Longitud = 4, Ancho = "xs", Sinonimos = ["oficina", "sucursal", "ccc"],
            Ayuda = "Código de la oficina, cuatro cifras (posiciones 9 a 12 del IBAN). Vacío: se saca del IBAN." },
        new("Cuenta", "Número de cuenta", TipoCampo.Codigo) { Grupo = "datos", Longitud = 10, Ancho = "s", Sinonimos = ["numero de cuenta", "ccc"],
            Ayuda = "Las diez últimas cifras del IBAN, tal como vienen en el fichero Norma 43. No es una cuenta contable. Vacío: se saca del IBAN." },
        new("Divisa", "Divisa", TipoCampo.Codigo) { Grupo = "datos", Longitud = 3, Ancho = "xs", Sinonimos = ["divisa", "moneda", "eur"],
            Ayuda = "Moneda de la cuenta (código ISO, EUR para euros). Vacía: EUR." },
        new("Extractos", "Extractos importados") { Grupo = "datos", SoloLectura = true, Ancho = "s",
            Ayuda = "Cuántos extractos Norma 43 tiene importados. Con alguno, la entidad, la oficina, la cuenta y la divisa ya no se pueden cambiar ni la cuenta borrar." },

        new("Cuenta572", "572 del banco", TipoCampo.Cuenta) { Grupo = "contable", Longitud = 20, Ancho = "s", GruposCuenta = ["572"], Sinonimos = ["572", "subcuenta", "cuenta contable", "banco"],
            Ayuda = "Subcuenta del banco en el ejercicio de trabajo (grupo 57): la que llevan los apuntes de banco de la conciliación y con la que Bancos calcula el saldo contable. " +
                "Cada cuenta activa necesita la suya. Las cuentas ficticias de remesas, devoluciones y divisiones llevan aquí su 555. " +
                "Se guarda su identidad contable, así vale en los demás ejercicios aunque cambie el código." },
        new("Nombre572", "Nombre de la 572") { Grupo = "contable", SoloLectura = true, Ancho = "l",
            Ayuda = "Nombre de la 572 en el ejercicio de trabajo, para comprobar que es la buena. Se rellena solo." },
        new("Cuenta555", "555 de pendientes", TipoCampo.Cuenta) { Grupo = "contable", Longitud = 20, Ancho = "s", NuevaFila = true, GruposCuenta = ["555"],
            Sinonimos = ["555", "pendientes", "cuenta puente", "partidas pendientes"],
            Ayuda = "Subcuenta de partidas pendientes de aplicación (grupo 55) de este banco: a ella van los movimientos que «Contabilizar pendientes» de Líneas N43 aparca sin cuenta. " +
                "Vacía: esos movimientos no se pueden aparcar." },
        new("Nombre555", "Nombre de la 555") { Grupo = "contable", SoloLectura = true, Ancho = "l",
            Ayuda = "Nombre de la 555 en el ejercicio de trabajo. Se rellena solo." },
        new("Cuenta555Divisiones", "555 de divisiones", TipoCampo.Cuenta) { Grupo = "contable", Longitud = 20, Ancho = "s", NuevaFila = true, GruposCuenta = ["555"],
            Sinonimos = ["555", "divisiones", "dividir", "split", "partes"],
            Ayuda = "Subcuenta (grupo 55) a la que va un movimiento de este banco cuando lo divides en partes con «Dividir línea…» en Líneas N43; cada parte va de ella a su cuenta " +
                "y, contabilizadas todas, queda a cero. Vacía: se crea sola (la siguiente 555 libre) la primera vez que divides un movimiento del banco." },
        new("Nombre555Divisiones", "Nombre de la 555 de divisiones") { Grupo = "contable", SoloLectura = true, Ancho = "l",
            Ayuda = "Nombre de la 555 de divisiones en el ejercicio de trabajo. Se rellena solo." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas =>
        [new("NombreLista", "Nombre"), new("IbanAgrupado", "IBAN", 230), new("Cuenta572", "572", 80), new("Cuenta555", "555", 80), new("Estado", "Estado", 110)];

    public override string TituloRegistro(RegistroMantenimiento r) =>
        r.EsNuevo ? "Nueva cuenta bancaria" : r.Texto("Nombre") ?? $"Cuenta {r.Texto("Entidad")} {r.Texto("Oficina")} {r.Texto("Cuenta")} (sin nombre)";
    public override string? SubtituloRegistro(RegistroMantenimiento r) => r.EsNuevo ? null : Ibanes.Agrupar(r.Texto("Iban"));

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto) =>
        (await servicio.ListarAsync(contexto.Trabajo)).Select(AsRegistro).ToList();

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento contexto)
    {
        var r = new RegistroMantenimiento(null, Campos.ToDictionary(c => c.Clave, c => c.Tipo == TipoCampo.Logico ? (object?)false : null));
        r["Activa"] = true;
        r["Divisa"] = "EUR";
        return Task.FromResult(r);
    }

    internal static RegistroMantenimiento AsRegistro(FichaCuentaBancaria x)
    {
        // Sin IBAN guardado (las cuentas del ERP no lo traen), se propone el calculado con la entidad, la oficina y la cuenta; se guarda al guardar la ficha.
        // Las ficticias de remesas, devoluciones y divisiones no son cuentas reales: no se les propone IBAN.
        var ficticia = Remesas.ServicioRemesasN43.EsCuentaFicticia(x.Cuenta);
        var iban = x.Iban ?? (ficticia ? null : ProConta.Norma43.Cuaderno43.LectorCuaderno43.Iban(x.Entidad.Trim(), x.Oficina.Trim(), x.Cuenta.Trim()));
        var r = new RegistroMantenimiento(x.IdCuentaBancaria, new Dictionary<string, object?>
        {
            ["Nombre"] = x.Nombre, ["NombreLista"] = string.IsNullOrWhiteSpace(x.Nombre) ? $"{x.Entidad.Trim()} {x.Oficina.Trim()} {x.Cuenta.Trim()} (sin nombre)" : x.Nombre,
            ["Iban"] = iban, ["IbanAgrupado"] = Ibanes.Agrupar(iban), ["Activa"] = x.Activa, ["Virtual"] = x.EsVirtual, ["Estado"] = (x.Activa ? "Activa" : "Inactiva") + (x.EsVirtual ? " · virtual" : ""),
            ["Entidad"] = x.Entidad.Trim(), ["Oficina"] = x.Oficina.Trim(), ["Cuenta"] = x.Cuenta.Trim(), ["Divisa"] = x.Divisa.Trim(),
            ["Extractos"] = x.Extractos == 0 ? "Ninguno" : x.Extractos.ToString(CultureInfo.CurrentCulture),
            ["Cuenta572"] = x.Codigo572, ["_Cuenta572Original"] = x.Codigo572, ["_Identidad572"] = x.IdIdentidad572,
            ["Nombre572"] = x.Codigo572 is null ? null : x.Cuenta572EnEjercicio ? x.Nombre572 : $"{x.Nombre572} (no existe en este ejercicio)",
            ["Cuenta555"] = x.Codigo555, ["_Cuenta555Original"] = x.Codigo555, ["_Identidad555"] = x.IdIdentidad555,
            ["Nombre555"] = x.Codigo555 is null ? null : x.Cuenta555EnEjercicio ? x.Nombre555 : $"{x.Nombre555} (no existe en este ejercicio)",
            ["Cuenta555Divisiones"] = x.CodigoDivisiones, ["_Cuenta555DivisionesOriginal"] = x.CodigoDivisiones, ["_Identidad555Divisiones"] = x.IdIdentidadDivisiones,
            ["Nombre555Divisiones"] = x.CodigoDivisiones is null ? null : x.CuentaDivisionesEnEjercicio ? x.NombreDivisiones : $"{x.NombreDivisiones} (no existe en este ejercicio)",
            ["_572EnEjercicio"] = x.Cuenta572EnEjercicio, ["_555EnEjercicio"] = x.Cuenta555EnEjercicio, ["_555DivisionesEnEjercicio"] = x.CuentaDivisionesEnEjercicio,
        });
        if (x.Extractos > 0)
            foreach (var c in CamposCcc)
                r.Bloqueos[c] = "La cuenta tiene extractos Norma 43 importados: con otros datos el fichero ya no la reconocería. Si está mal, da de alta otra y desmarca «Activa» en esta.";
        return r;
    }

    /// <summary>Si el código no se ha tocado y no existe en el ejercicio de trabajo, se conserva la identidad que tenía.</summary>
    private static int? Conservar(RegistroMantenimiento r, string campo) =>
        !r.EsNuevo && r.Texto(campo) is { } t && t == r[$"_{campo}Original"] as string && !r.Logico($"_{campo[6..]}EnEjercicio") ? r[$"_Identidad{campo[6..]}"] as int? : null;

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento contexto)
    {
        var id = r.EsNuevo ? (int?)null : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture);
        var datos = new DatosCuentaBancaria(id, r.Texto("Nombre"), r.Texto("Iban"), r.Texto("Entidad"), r.Texto("Oficina"), r.Texto("Cuenta"), r.Texto("Divisa"),
            r.Logico("Activa"), r.Texto("Cuenta572"), r.Texto("Cuenta555"), Conservar(r, "Cuenta572"), Conservar(r, "Cuenta555"))
        {
            GuardarDivisiones = true, Cuenta555Divisiones = r.Texto("Cuenta555Divisiones"), Conservar555Divisiones = Conservar(r, "Cuenta555Divisiones"),
            GuardarVirtual = true, EsVirtual = r.Logico("Virtual"),
        };
        var g = await servicio.GuardarAsync(datos, contexto.Trabajo);
        if (!g.EsCorrecto) return Resultado<RegistroMantenimiento>.Fallo(g.Errores);
        var ficha = await servicio.FichaAsync(contexto.Trabajo, g.Valor);
        return ficha is null
            ? Resultado<RegistroMantenimiento>.Fallo(new Error("Bancos.NoExiste", "La cuenta bancaria guardada no aparece al volver a leerla.", null,
                "Puede que otra persona la haya borrado a la vez.", "Pulsa Actualizar para volver a leer la lista."))
            : Resultado<RegistroMantenimiento>.Correcto(AsRegistro(ficha));
    }

    public override Task<Resultado> EliminarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        servicio.BorrarAsync(Convert.ToInt32(registro.Clave, CultureInfo.InvariantCulture), contexto.Trabajo);
}
