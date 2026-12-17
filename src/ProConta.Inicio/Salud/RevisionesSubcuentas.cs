using ProConta.Contabilidad.Cuentas;
using static ProConta.Inicio.Salud.CalendarioFiscal;

namespace ProConta.Inicio.Salud;

/// <summary>
/// Aviso «N subcuentas sin descripción» (contabilidad/cuenta-contable/buscar-por-nombre-comercial 2026-12-17): subcuentas de cliente, proveedor,
/// acreedor o empleado con la descripción vacía aunque su tercero tiene nombre comercial, así que el buscador de subcuentas no las encuentra
/// por él. Antes, la revisión de la migración del nombre comercial impedía abrir la BD por esto (Ronald: «como mucho debería ser un aviso en
/// la pantalla de inicio»). Su botón les pone el nombre comercial.
/// </summary>
public sealed class RevisionSubcuentasSinDescripcion : IRevisionSalud
{
    public const string NodoDueno = "contabilidad/cuenta-contable/buscar-por-nombre-comercial";

    public string Clave => "subcuentas-sin-descripcion";
    public string Nombre => "Subcuentas de terceros con su nombre comercial";
    public string Nodo => NodoDueno;

    public async Task<HallazgosSalud> RevisarAsync(IFuenteSalud fuente, ContextoSalud ctx, CancellationToken c) =>
        Evaluar(await fuente.SubcuentasSinDescripcionAsync(ctx.IdSociedad, c));

    public static HallazgosSalud Evaluar(IReadOnlyList<SubcuentaSinDescripcion> subcuentas)
    {
        if (subcuentas.Count == 0) return HallazgosSalud.Correcta("Las subcuentas de clientes, proveedores, acreedores y empleados llevan su nombre comercial", NodoDueno);
        var lista = string.Join(", ", subcuentas.Take(6).Select(s => $"{s.Codigo} ({s.NombreComercial})")) + (subcuentas.Count > 6 ? $" y {subcuentas.Count - 6} más" : "");
        return HallazgosSalud.De(new ElementoSalud("subcuentas-sin-descripcion", TipoSalud.Aviso, GravedadSalud.Aviso,
            $"{N(subcuentas.Count, "subcuenta", "subcuentas")} sin descripción",
            $"{lista}. Su tercero tiene nombre comercial, pero la subcuenta no lo lleva en la descripción y el buscador de subcuentas no la encuentra por él.",
            null, new DestinoSalud(PantallaSalud.CompletarDescripcionSubcuentas, "Poner el nombre comercial"), NodoDueno,
            "Alguna subcuenta de cliente (430), proveedor (400), acreedor (410) o empleado (465) tiene la descripción vacía en algún ejercicio y su tercero tiene " +
            "nombre comercial. Suele pasar al importar ContaSol, que escribe la descripción que trae, aunque venga vacía.",
            "Pulsa «Poner el nombre comercial» (doble clic o Intro): copia el nombre comercial del tercero en la descripción vacía de esas subcuentas, en todos " +
            "sus ejercicios. No cambia ninguna descripción escrita. También puedes escribirla a mano en Contabilidad › Plan de cuentas.")
        { Cantidad = subcuentas.Count });
    }
}
