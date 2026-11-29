using ProConta.UI.Base.Atajos;

namespace ProConta.Activos.UI.Atajos;

/// <summary>
/// Operativas de los menús contextuales y los botones de las pantallas de este módulo, publicadas sin tecla en el catálogo de atajos
/// (plataforma/atajos-de-teclado, respuesta «Todas» del propietario): el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
/// Cada pantalla las enlaza con su comando con pc:Atajo y su menú enseña la tecla con pc:Tecla.
/// </summary>
public static class OperativasSinTecla
{
    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        // Activos
        new("Activos.CuentaResultados", "Ver su cuenta de resultados", "Abre la ficha en Cuenta de resultados: sus ingresos y gastos del año, mes a mes (solo con uno seleccionado y que no sea ajeno)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Activos", Ruta = "Datos maestros › Activos", Donde = "Menú contextual" },
        new("Activos.Mayor", "Ver el Mayor de sus subcuentas", "Abre el Mayor con todas las subcuentas de los activos seleccionados en el ejercicio de trabajo (los ajenos no tienen subcuentas)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Activos", Ruta = "Datos maestros › Activos", Donde = "Menú contextual" },
        new("Activos.NuevaCompra", "Nueva compra…", "Anota otra compra de participaciones del activo financiero seleccionado: fecha (hoy por defecto) y participaciones; el precio del día se consulta solo (solo con un activo financiero seleccionado)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Activos", Ruta = "Datos maestros › Activos", Donde = "Menú contextual" },
        new("Activos.Vender", "Vender…", "Anota una venta de participaciones del activo financiero seleccionado: participaciones, fecha (hoy por defecto) e importe total (opcional; si no, con el precio del día). Si no le quedan, pasa a inactivo", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Activos", Ruta = "Datos maestros › Activos", Donde = "Menú contextual" },
        new("Activos.GenerarMarcados", "Generar las subcuentas que les falten…", "Propone las subcuentas de la plantilla de su tipo que les faltan (o con otro nombre) y las crea al confirmar. No vale para ajenos ni activos de baja", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Activos", Ruta = "Datos maestros › Activos", Donde = "Menú contextual" },
        new("Activos.Nuevo", "Nuevo activo…", "Da de alta un activo paso a paso: qué es, la compra, la amortización y un repaso de lo que se va a crear (ficha, centro y subcuentas). No graba asientos", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Activos", Ruta = "Datos maestros › Activos", Donde = "Botón de la pantalla" },
        new("Activos.AnalisisFinanciero", "Activos financieros", "Abre la cartera de los activos financieros (ETFs, fondos y participaciones): su valor, su rentabilidad, la comparativa y la tabla por activo", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Activos", Ruta = "Datos maestros › Activos", Donde = "Botón de la pantalla" },
        new("Activos.GenerarTodas", "Generar subcuentas…", "Para todos los activos propios en uso, propone las subcuentas de la plantilla de su tipo que faltan en el ejercicio de trabajo (o con otro nombre) y las crea al confirmar", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Activos", Ruta = "Datos maestros › Activos", Donde = "Botón de la pantalla" },
        // Ficha del activo
        new("FichaActivo.CambiarCoste", "Cambiar el importe…", "Pone el importe total que te ha confirmado el bróker para la compra o venta marcada; el coste del activo se recalcula (no en las ya conciliadas con el banco)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Ficha del activo", Ruta = "Datos maestros › Activos › ficha", Donde = "Menú contextual" },
        new("FichaActivo.NuevaCompra", "Nueva compra…", "Anota otra compra de participaciones: fecha (hoy por defecto) y participaciones; el precio del día se consulta solo", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Ficha del activo", Ruta = "Datos maestros › Activos › ficha", Donde = "Botón de la pantalla" },
        new("FichaActivo.Vender", "Vender…", "Anota una venta de participaciones: participaciones, fecha (hoy por defecto) e importe total (opcional; si no, con el precio del día). Si no le quedan, el activo pasa a inactivo", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Ficha del activo", Ruta = "Datos maestros › Activos › ficha", Donde = "Botón de la pantalla" },
        new("FichaActivo.Mayor", "Ver el Mayor", "Abre el Mayor con todas las subcuentas del activo en el ejercicio de trabajo", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Ficha del activo", Ruta = "Datos maestros › Activos › ficha", Donde = "Botón de la pantalla" },
        new("FichaActivo.ElegirCentro", "Elegir…", "Elige el centro de coste del activo entre los centros activos e imputables de la sociedad", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Ficha del activo", Ruta = "Datos maestros › Activos › ficha", Donde = "Botón de la pantalla" },
        new("FichaActivo.CalcularConstruccion", "Calcular", "Vuelve a calcular el % con los valores catastrales (construcción / suelo + construcción)", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Ficha del activo", Ruta = "Datos maestros › Activos › ficha", Donde = "Botón de la pantalla" },
        new("FichaActivo.ExportarCuenta", "Exportar a Excel", "Guarda en Excel la cuenta de resultados que se ve, con los doce meses, el año y la comparación", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Ficha del activo", Ruta = "Datos maestros › Activos › ficha", Donde = "Botón de la pantalla" },
        new("FichaActivo.GenerarSubcuentas", "Generar las que falten…", "Propone las subcuentas de su plantilla que le faltan en el ejercicio de trabajo (o con otro nombre) y las crea al confirmar", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Ficha del activo", Ruta = "Datos maestros › Activos › ficha", Donde = "Botón de la pantalla" },
        new("FichaActivo.AbrirAmortizacion", "Abrir Amortización de activos", "Abre la pantalla del proceso de amortización de todos los activos", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Ficha del activo", Ruta = "Datos maestros › Activos › ficha", Donde = "Botón de la pantalla" },

        // Activos financieros (la cartera)
        new("CarteraFinanciera.NuevaCompra", "Nueva compra…", "Anota otra compra de participaciones del activo seleccionado; el precio del día se consulta solo (no para activos de baja)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Activos financieros", Ruta = "Datos maestros › Activos › Activos financieros", Donde = "Menú contextual" },
        new("CarteraFinanciera.Vender", "Vender…", "Anota una venta de participaciones del activo seleccionado; si no le quedan, pasa a inactivo (no para activos vendidos o de baja)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Activos financieros", Ruta = "Datos maestros › Activos › Activos financieros", Donde = "Menú contextual" },
        new("CarteraFinanciera.NuevoActivo", "Nuevo activo financiero…", "Da de alta un ETF, un fondo o unas acciones por su ISIN, con su primera compra", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Activos financieros", Ruta = "Datos maestros › Activos › Activos financieros", Donde = "Botón de la pantalla" },
        new("CarteraFinanciera.ActualizarCotizaciones", "Actualizar cotizaciones", "Completa el histórico con Yahoo Finance y pide la cotización del momento. La primera vez del día, el precio sale de EODHD y se guarda; después, de Yahoo. También se hace al abrir la pantalla", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Activos financieros", Ruta = "Datos maestros › Activos › Activos financieros", Donde = "Botón de la pantalla" },
        new("CarteraFinanciera.AbrirListado", "Listado de activos", "Abre Datos maestros › Activos, con todos los activos de la sociedad", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Activos financieros", Ruta = "Datos maestros › Activos › Activos financieros", Donde = "Botón de la pantalla" },
    ];
}
