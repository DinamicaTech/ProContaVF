using ProConta.UI.Base.Atajos;

namespace ProConta.Terceros.UI.Atajos;

/// <summary>
/// Operativas de los menús contextuales y los botones de las pantallas de este módulo, publicadas sin tecla en el catálogo de atajos
/// (plataforma/atajos-de-teclado, respuesta «Todas» del propietario): el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
/// Cada pantalla las enlaza con su comando con pc:Atajo y su menú enseña la tecla con pc:Tecla.
/// </summary>
public static class OperativasSinTecla
{
    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        // Buscador de terceros
        new("BuscadorTerceros.QuitarFiltros", "Quitar búsqueda y filtros", "Vacía la búsqueda y quita todos los filtros", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Buscador de terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("BuscadorTerceros.Eliminar", "Eliminar…", "Elimina las fichas seleccionadas que nada usa (sin facturas, apuntes ni otros usos); de las demás explica por qué no", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Buscador de terceros", Ruta = "Datos maestros › Terceros", Donde = "Menú contextual" },
        new("BuscadorTerceros.Duplicar", "Duplicar", "Abre una ficha nueva, sin guardar, con los datos del tercero seleccionado y «(copia)» delante del nombre; no copia el NIF, los roles ni las cuentas", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Buscador de terceros", Ruta = "Datos maestros › Terceros", Donde = "Menú contextual" },
        new("BuscadorTerceros.Fusionar", "Fusionar…", "Fusiona fichas repetidas del mismo tercero: eliges la que se queda y las demás le pasan todo lo suyo y se eliminan", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Buscador de terceros", Ruta = "Datos maestros › Terceros", Donde = "Menú contextual" },
        // Terceros
        new("Terceros.VerCambios", "Ver cuáles", "Muestra la lista de cambios pendientes de guardar", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.AnadirDomicilio", "Añadir domicilio", "Añade un domicilio adicional con su finalidad (envío, almacén…)", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.AnadirEmail", "Añadir email", "Añade una dirección de email a la lista", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.PasarEmailPrincipal", "Añadirlo a la lista", "Copia este email a la lista, donde se le pueden marcar finalidades; el programa antiguo lo guardaba aparte", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.AnadirTelefono", "Añadir teléfono", "Añade un número de teléfono a la lista", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.PasarTelefonoPrincipal", "Añadirlo a la lista", "Copia este teléfono a la lista; el programa antiguo lo guardaba aparte", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.AnadirGrupo", "Añadir persona", "Añade una persona de contacto sin crear una ficha de tercero para ella; luego le asignas emails y teléfonos en la columna «Persona»", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.VincularPersona", "Vincular persona…", "Elige en el buscador de terceros una persona que es contacto de este tercero; al guardar recibe el rol Contacto si no lo tiene", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.VincularOrganizacion", "Vincular a organización…", "Elige en el buscador la organización de la que este tercero es contacto; al guardar recibe el rol Contacto si no lo tiene", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.NuevoTitular", "Nuevo titular…", "Crea al momento la ficha del titular de la cuenta del cliente (nombre, apellidos y DNI, con su domicilio y contacto si se pide) y lo vincula con la relación «Titular de la cuenta»", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.MandatoSepa", "Mandato SEPA…", "Mandato SEPA…", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.PasarOperador", "Pasar aquí un operador…", "Si esta persona ya entra en ProContaVF desde otra ficha (por ejemplo, una ficha repetida que creó la migración), pasa aquí ese operador al momento, con su nombre de entrada, su contraseña y sus grupos", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.CambiarContrasenaOperador", "Contraseña…", "Pone, cambia o quita su contraseña al momento, según la política de contraseñas (la que pones a otro es provisional: la cambia al entrar). Disponible cuando el operador ya está guardado y activo", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.NuevoPerfil", "Nuevo perfil…", "Crea un perfil nuevo en el catálogo (al momento) y lo asigna a esta ficha (se guarda con la ficha)", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
        new("Terceros.RecargarHistorial", "Actualizar", "Vuelve a leer el historial de la base de datos", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Botón de la pantalla" },
    ];
}
