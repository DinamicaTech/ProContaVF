using ProConta.UI.Base.Atajos;

namespace ProConta.Nominas.UI.Atajos;

/// <summary>
/// Operativas de los menús contextuales y los botones de las pantallas de este módulo, publicadas sin tecla en el catálogo de atajos
/// (plataforma/atajos-de-teclado, respuesta «Todas» del propietario): el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
/// Cada pantalla las enlaza con su comando con pc:Atajo y su menú enseña la tecla con pc:Tecla.
/// </summary>
public static class OperativasSinTecla
{
    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        // Nóminas
        new("Nominas.Deshacer", "Deshacer la contabilización…", "Deshacer la contabilización…", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Nóminas", Ruta = "Nóminas", Donde = "Menú contextual" },
        new("Nominas.Reemplazar", "Reemplazar con otro fichero…", "Reemplazar con otro fichero…", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Nóminas", Ruta = "Nóminas", Donde = "Menú contextual" },
        new("Nominas.VerAsientos", "Ver los asientos", "Abre los asientos de los periodos elegidos (doble clic en una nómina: el suyo)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Nóminas", Ruta = "Nóminas", Donde = "Menú contextual" },
        new("Nominas.AbrirCorreo", "Abrir el correo de origen", "Abre la pantalla de correo recibido, donde está el mensaje con el Excel (solo si llegó por correo)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Nóminas", Ruta = "Nóminas", Donde = "Menú contextual" },
        new("Nominas.Importar", "Importar fichero…", "Elige el Excel de nóminas de la gestoría e impórtalo (también puedes soltarlo en la pantalla)", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Nóminas", Ruta = "Nóminas", Donde = "Botón y menú contextual" },
        new("Nominas.AbrirFicha", "Abrir la ficha del empleado", "Abre la ficha del tercero, en su pestaña Nóminas. Si no se puede, primero resuelve el trabajador", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Nóminas", Ruta = "Nóminas", Donde = "Menú contextual" },
        new("Nominas.VerAsiento", "Ver el asiento", "Abre el asiento de la nómina (si ya está contabilizada)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Nóminas", Ruta = "Nóminas", Donde = "Menú contextual" },
        new("Nominas.Resolver", "Resolver trabajador…", "Asigna la nómina a un tercero existente o da de alta el empleado (solo si no se ha reconocido)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Nóminas", Ruta = "Nóminas", Donde = "Menú contextual" },
        new("Nominas.ResolverPrimero", "Resolver…", "Resuelve uno a uno los trabajadores sin reconocer de ese periodo y, al terminar, te ofrece contabilizarlo", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Nóminas", Ruta = "Nóminas", Donde = "Botón de la pantalla" },
        // Nóminas del empleado
        new("NominasEmpleado.VerAsiento", "Ver el asiento", "Abre el asiento de la nómina (si ya está contabilizada)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Nóminas del empleado", Ruta = "Ficha del empleado › Nóminas", Donde = "Menú contextual" },
        new("NominasEmpleado.AbrirPeriodo", "Abrir el periodo en Nóminas", "Abre la pantalla Nóminas con ese periodo elegido (solo los del ejercicio activo)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Nóminas del empleado", Ruta = "Ficha del empleado › Nóminas", Donde = "Menú contextual" },
    ];
}
