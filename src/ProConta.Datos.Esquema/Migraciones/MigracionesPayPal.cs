namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Migraciones pedidas por la integración con PayPal (docs/norma43/integracion-con-paypal.md).</summary>
public static class MigracionesPayPal
{
    /// <summary>
    /// Entrega 1: la conexión por sociedad (Integraciones › «PayPal · Conexión») y los movimientos descargados del API de PayPal, una fila por
    /// transacción y sociedad. No toca extractos ni contabilidad.
    /// </summary>
    public static Migracion MovimientosPayPal { get; } = new(
        "20261205_0940_MOVIMIENTOS_PAYPAL", 261205094,
        "PayPal: conexión por sociedad (ConexionesPayPal) y movimientos descargados del API (MovimientosPayPal), sin tocar la contabilidad.",
        "norma43/integracion-con-paypal",
        // Sin relación con Sociedades: Access no admite más índices en esa tabla (como ConexionesAws o ConexionesAvaibook).
        new CrearTabla("ConexionesPayPal",
            "CREATE TABLE ConexionesPayPal (IdSociedad TEXT(3) NOT NULL CONSTRAINT PK_ConexionesPayPal PRIMARY KEY, " +
            "ClienteId TEXT(128), SecretoProtegido LONGTEXT, DescargarDesde DATETIME, FormasPagoEmpresa TEXT(255), " +
            "UltimaDescarga DATETIME, OperadorUltimaDescarga TEXT(100), ResumenUltimaDescarga TEXT(255))"),
        new CrearTabla("MovimientosPayPal",
            "CREATE TABLE MovimientosPayPal (IdMovimientoPayPal COUNTER CONSTRAINT PK_MovimientosPayPal PRIMARY KEY, " +
            "IdSociedad TEXT(3) NOT NULL, IdTransaccion TEXT(30) NOT NULL, Fecha DATETIME NOT NULL, FechaActualizacion DATETIME, " +
            "Evento TEXT(10) NOT NULL, Estado TEXT(2), Importe CURRENCY NOT NULL, Moneda TEXT(3) NOT NULL, Comision CURRENCY, ImporteEur CURRENCY, " +
            "IdReferencia TEXT(30), TipoReferencia TEXT(10), ReferenciaBanco TEXT(30), NumeroFactura TEXT(127), " +
            "NombreContraparte TEXT(150), CorreoContraparte TEXT(150), TipoInstrumento TEXT(50), SubtipoInstrumento TEXT(80), Articulo TEXT(255), " +
            "JsonBruto LONGTEXT, FechaDescarga DATETIME NOT NULL)"),
        new CrearIndice("MovimientosPayPal", "UX_MovimientosPayPal_Transaccion",
            "CREATE UNIQUE INDEX UX_MovimientosPayPal_Transaccion ON MovimientosPayPal (IdSociedad, IdTransaccion)"),
        new CrearIndice("MovimientosPayPal", "IX_MovimientosPayPal_Referencia",
            "CREATE INDEX IX_MovimientosPayPal_Referencia ON MovimientosPayPal (IdSociedad, IdReferencia)"))
    {
        Descripciones =
        [
            new("ConexionesPayPal", null, "Conexión de una sociedad con el API de PayPal (Parámetros › Integraciones › «PayPal · Conexión», norma43/integracion-con-paypal): las claves con que se descargan sus movimientos."),
            new("ConexionesPayPal", "IdSociedad", "Sociedad."),
            new("ConexionesPayPal", "ClienteId", "Client ID de la app REST «Live» de PayPal, con el permiso «Transaction search»."),
            new("ConexionesPayPal", "SecretoProtegido", "Secret de la app de PayPal, cifrado; no se vuelve a mostrar."),
            new("ConexionesPayPal", "DescargarDesde", "Primer día que se descarga; después, cada descarga sigue desde el último movimiento guardado."),
            new("ConexionesPayPal", "FormasPagoEmpresa", "Formas de pago de la cuenta PayPal que son de la empresa; las usará el filtro de movimientos de empresa (entrega 2)."),
            new("ConexionesPayPal", "UltimaDescarga", "Fecha y hora de la última descarga, en hora de Madrid."),
            new("ConexionesPayPal", "OperadorUltimaDescarga", "Operador de la última descarga."),
            new("ConexionesPayPal", "ResumenUltimaDescarga", "Resumen de la última descarga, sin datos personales."),
            new("MovimientosPayPal", null, "Movimientos de la cuenta PayPal descargados del API de transacciones, uno por transacción y sociedad (norma43/integracion-con-paypal). Aún no son líneas de extracto ni asientos."),
            new("MovimientosPayPal", "IdMovimientoPayPal", "Identificador."),
            new("MovimientosPayPal", "IdSociedad", "Sociedad."),
            new("MovimientosPayPal", "IdTransaccion", "Identificador de la transacción en PayPal (transaction_id); único por sociedad: repetir la descarga no la duplica."),
            new("MovimientosPayPal", "Fecha", "Fecha y hora de inicio de la transacción, en hora de Madrid."),
            new("MovimientosPayPal", "FechaActualizacion", "Última vez que PayPal cambió la transacción, en hora de Madrid."),
            new("MovimientosPayPal", "Evento", "Código de evento de PayPal (T0003 pago a comercio, T0300 recarga desde el banco, T0700 cargo en tarjeta, T0200 conversión de moneda…)."),
            new("MovimientosPayPal", "Estado", "Estado en PayPal: S completada, P pendiente, V anulada, D denegada, F reembolsada."),
            new("MovimientosPayPal", "Importe", "Importe con signo en su moneda: negativo, sale de PayPal; positivo, entra."),
            new("MovimientosPayPal", "Moneda", "Moneda del importe (ISO 4217)."),
            new("MovimientosPayPal", "Comision", "Comisión de PayPal, si la hay (negativa)."),
            new("MovimientosPayPal", "ImporteEur", "Importe en euros: el mismo si la moneda es EUR; si no, el de la conversión de moneda de PayPal (T0200) que apunta a la transacción. Vacío si PayPal no convirtió."),
            new("MovimientosPayPal", "IdReferencia", "Transacción relacionada (paypal_reference_id): por ejemplo, el pago que cubre una recarga desde el banco o la tarjeta."),
            new("MovimientosPayPal", "TipoReferencia", "Tipo de la referencia: TXN transacción, ODR pedido, RP pago recurrente…"),
            new("MovimientosPayPal", "ReferenciaBanco", "Referencia del banco: en una recarga desde la cuenta bancaria (T0300), la del cargo en el extracto del banco."),
            new("MovimientosPayPal", "NumeroFactura", "Número de factura o pedido que da el comercio (invoice_id), si lo da."),
            new("MovimientosPayPal", "NombreContraparte", "Nombre del comercio o persona con quien es la transacción."),
            new("MovimientosPayPal", "CorreoContraparte", "Correo de PayPal de la contraparte."),
            new("MovimientosPayPal", "TipoInstrumento", "Forma de pago según PayPal (instrument_type): PayPal, Credit Card, Apple Pay…"),
            new("MovimientosPayPal", "SubtipoInstrumento", "Detalle de la forma de pago (instrument_sub_type): PayPal Wallet, Debit Card-Visa…"),
            new("MovimientosPayPal", "Articulo", "Artículos del carrito o asunto de la transacción."),
            new("MovimientosPayPal", "JsonBruto", "La transacción entera tal como la da el API (fields=all), para decidir después qué movimientos son de empresa."),
            new("MovimientosPayPal", "FechaDescarga", "Cuándo se guardó o se actualizó por última vez desde PayPal, en hora de Madrid."),
        ],
    };

    /// <summary>
    /// Entrega 2: la cuenta PayPal como una cuenta bancaria más (su extracto, creado desde los movimientos de empresa) y el cruce con el banco.
    /// Marca manual de empresa o particular por pago, la línea de extracto que generó cada movimiento y la línea del banco con que se cruzó su
    /// recarga o retirada por la referencia bancaria; en la conexión, la cuenta bancaria «PayPal» de la sociedad.
    /// </summary>
    public static Migracion ExtractoPayPal { get; } = new(
        "20261205_1200_EXTRACTO_PAYPAL", 261205120,
        "PayPal: marca de empresa o particular por movimiento, enlace con la línea del extracto de PayPal y con la del banco, y cuenta bancaria PayPal y subcuenta de socios en la conexión.",
        "norma43/integracion-con-paypal",
        new AnadirColumna("MovimientosPayPal", "Marca", "TEXT(10)"),
        new AnadirColumna("MovimientosPayPal", "FechaMarca", "DATETIME"),
        new AnadirColumna("MovimientosPayPal", "OperadorMarca", "TEXT(100)"),
        new AnadirColumna("MovimientosPayPal", "IdLineaExtractoBancario", "LONG"),
        new AnadirColumna("MovimientosPayPal", "IdLineaBanco", "LONG"),
        new AnadirColumna("ConexionesPayPal", "IdCuentaBancaria", "LONG"),
        new AnadirColumna("ConexionesPayPal", "CuentaSocios", "TEXT(20)"),
        new CrearIndice("MovimientosPayPal", "IX_MovimientosPayPal_Linea",
            "CREATE INDEX IX_MovimientosPayPal_Linea ON MovimientosPayPal (IdLineaExtractoBancario)"),
        new CrearIndice("MovimientosPayPal", "IX_MovimientosPayPal_LineaBanco",
            "CREATE INDEX IX_MovimientosPayPal_LineaBanco ON MovimientosPayPal (IdLineaBanco)"))
    {
        Descripciones =
        [
            new("MovimientosPayPal", "Marca", "Marca puesta a mano en la vista previa: EMPRESA o PARTICULAR; vacía, manda la regla (cubierto desde la cuenta bancaria, empresa; con tarjeta, particular; sin recarga, pagado con saldo)."),
            new("MovimientosPayPal", "FechaMarca", "Cuándo se puso o quitó la marca, en hora de Madrid."),
            new("MovimientosPayPal", "OperadorMarca", "Quién puso o quitó la marca."),
            new("MovimientosPayPal", "IdLineaExtractoBancario", "Línea del extracto de PayPal creada para este movimiento («Crear el extracto de PayPal…»); vacía si no va al extracto o aún no se ha creado."),
            new("MovimientosPayPal", "IdLineaBanco", "Línea del extracto del banco (p. ej. Santander) que corresponde a esta recarga o retirada, cruzada por la referencia bancaria al reasignar las líneas de PayPal del banco."),
            new("ConexionesPayPal", "IdCuentaBancaria", "Cuenta bancaria «PayPal» de la sociedad (con su 572), donde va el extracto creado desde los movimientos de empresa."),
            new("ConexionesPayPal", "CuentaSocios", "Subcuenta de socios contra la que se compensa la parte de los pagos de empresa pagada con saldo de PayPal, para que la 572 de PayPal quede a cero; vacía, la 5510001."),
        ],
    };
}
