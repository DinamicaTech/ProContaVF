using ProConta.Inicio.CierreMensual;
using ProConta.Inicio.Salud;
using ProConta.Inicio.UI;

namespace ProConta.Inicio.Tests;

/// <summary>
/// Línea «Cierre mensual» de la salud de Inicio (pantalla-de-inicio 2026-12-28, contabilidad/procesos/cierre-mensual entrega 2): sustituye a la rejilla
/// «Estado de los periodos», enseña los 12 meses con icono y texto, abre el cierre mensual en el mes pulsado y no cambia los avisos de la Salud.
/// </summary>
[Trait("Area", "Inicio")]
public sealed class LineaCierreInicioTests
{
    private sealed class Dialogos : IDialogosInicio
    {
        public EleccionInicio? Personalizar(IReadOnlyList<BloqueInicio> bloques, IReadOnlySet<string> ocultos, IReadOnlyList<CuentaBancoInicio> bancos) => null;
        public void VerRatio(FichaRatioVM ficha) { }
        public void PorQue(PorQueSaludVM porQue) { }
        public void Copiar(string texto) { }
    }

    private static readonly DefinicionPunto Movimientos = CatalogoPuntosCierre.De(PuntoCierre.Movimientos);

    private static MesCierre Mes(int mes, EstadoPunto estado, bool terminado = true, bool empezado = true, RevisionMes? revision = null, IReadOnlyList<AsientoCambiado>? cambios = null) =>
        new(2026, mes, [new PuntoMes(Movimientos, estado, "detalle")], terminado, empezado, revision, cambios ?? []);

    /// <summary>Un mes de cada estado: enero revisado, febrero cambiado, marzo con 1 en falta, abril listo, mayo en curso, el resto sin empezar.</summary>
    private static ListaCierreMensual Lista()
    {
        var cambio = new AsientoCambiado(7, new DateTime(2026, 2, 3), "Gasto", CambioAsiento.Grabado, new DateTime(2026, 5, 2, 9, 0, 0), "otro");
        var meses = new List<MesCierre>
        {
            Mes(1, EstadoPunto.Hecho, revision: new RevisionMes(1, new DateTime(2026, 2, 5), "ana")),
            Mes(2, EstadoPunto.Hecho, revision: new RevisionMes(2, new DateTime(2026, 3, 5), "ana"), cambios: [cambio]),
            Mes(3, EstadoPunto.Falta),
            Mes(4, EstadoPunto.Hecho),
            Mes(5, EstadoPunto.EnCurso, terminado: false),
        };
        for (var m = 6; m <= 12; m++) meses.Add(Mes(m, EstadoPunto.NoToca, terminado: false, empezado: false));
        return new ListaCierreMensual("T01", 2026, new DateTime(2026, 5, 15), meses);
    }

    [Fact]
    public void Cada_mes_lleva_icono_y_texto_de_su_estado_y_el_tooltip_dice_que_abre()
    {
        var abiertos = new List<int>();
        var meses = SaludVM.MesesDe(Lista(), puede: true, abiertos.Add);
        Assert.Equal(12, meses.Count);
        Assert.Equal(["E", "F", "M", "A", "M", "J", "J", "A", "S", "O", "N", "D"], meses.Select(m => m.Letra));
        Assert.Equal(["✓", "!", "✕1", "○", "…", "·"], meses.Take(6).Select(m => m.Icono));
        Assert.Equal(["Revisado", "Cambiado tras revisar", "Faltan 1", "Listo para revisar", "En curso", "Todavía no toca"], meses.Take(6).Select(m => m.Texto));
        Assert.Equal(["Revisado", "CambiadoTrasRevisar", "Faltan", "ListoParaRevisar", "EnCurso", "SinEmpezar"], meses.Take(6).Select(m => m.Estado));
        Assert.Equal("Enero de 2026: revisado, por ana el 05/02/2026. Pulsa para abrir Contabilidad › Cierre mensual en enero.", meses[0].Ayuda);
        Assert.Contains("1 asiento cambiado después de marcarlo", meses[1].Ayuda);
        Assert.Contains("faltan 1: movimientos bancarios con asiento", meses[2].Ayuda);

        Assert.True(meses[2].Abrir.CanExecute(null));
        meses[2].Abrir.Execute(null);
        meses[8].Abrir.Execute(null);
        Assert.Equal([3, 9], abiertos);
    }

    [Fact]
    public void Sin_permiso_la_linea_se_ve_pero_no_abre_y_el_tooltip_lo_dice()
    {
        var abiertos = new List<int>();
        var meses = SaludVM.MesesDe(Lista(), puede: false, abiertos.Add);
        Assert.Equal(12, meses.Count);
        Assert.All(meses, m => Assert.False(m.Abrir.CanExecute(null)));
        Assert.All(meses, m => Assert.Contains("No tienes permiso para abrir el cierre mensual (PROCESOS.CIERRE_MENSUAL)", m.Ayuda));
        Assert.Empty(abiertos);
    }

    private static FuenteSaludFija ConCosas() => new()
    {
        Ejercicios = [new(9002, 2026)],
        Ventas = new VentasPendientes(3, 900m, 0, 0),
        Compras = new ComprasPendientes(2, 50m, new DateTime(2026, 10, 1)),
        Saldos = new Dictionary<string, decimal> { ["4300001"] = -20m },
        Liquidaciones = [new LiquidacionIva(2026, new DateTime(2026, 3, 31)), new LiquidacionIva(2026, new DateTime(2026, 6, 30))],
    };

    private static SaludVM Vm(AccionesInicio acciones) =>
        new(new ServicioSalud(ConCosas(), hoy: () => new DateTime(2026, 11, 15)), new ContextoInicio("T01", 2026, "Sociedad", _ => { }), acciones, new Dialogos(),
            () => new HashSet<string>());

    [Fact]
    public async Task La_linea_se_calcula_con_la_misma_revision_de_la_salud_y_los_avisos_no_cambian()
    {
        InformeSalud? recibido = null;
        var abiertos = new List<int>();
        var con = Vm(new AccionesInicio
        {
            LeerCierreMensual = informe => { recibido = informe; return Task.FromResult(Lista()); },
            PuedeCierreMensual = () => Task.FromResult(true),
            AbrirCierreMensual = abiertos.Add,
        });
        var sin = Vm(new AccionesInicio());
        await con.RevisarAsync();
        await sin.RevisarAsync();

        Assert.Same(con.Informe, recibido);   // no repite la revisión: usa el informe de la salud
        Assert.True(con.HayCierre);
        Assert.False(con.CargandoCierre);
        Assert.Null(con.ErrorCierre);
        Assert.Equal(12, con.MesesCierre.Count);
        Assert.Equal("2 de 4 meses terminados están revisados", con.ResumenCierre);   // el cambiado tras revisar cuenta como revisado
        con.MesesCierre[3].Abrir.Execute(null);
        Assert.Equal([4], abiertos);

        // Los avisos, tareas y hechas de la salud son los mismos con línea de cierre que sin ella.
        Assert.Equal(sin.Elementos.Select(e => (e.Seccion, e.Clave, e.Titulo)), con.Elementos.Select(e => (e.Seccion, e.Clave, e.Titulo)));
        Assert.Equal(sin.Numero, con.Numero);
        Assert.Equal(sin.Urgente?.Titulo, con.Urgente?.Titulo);
    }

    [Fact]
    public async Task Si_el_cierre_falla_lo_dice_en_su_sitio_y_la_salud_sigue_igual()
    {
        var vm = Vm(new AccionesInicio
        {
            LeerCierreMensual = _ => throw new InvalidOperationException("prueba"),
            AbrirCierreMensual = _ => { },
        });
        await vm.RevisarAsync();
        Assert.Null(vm.Error);
        Assert.NotEmpty(vm.Elementos);
        Assert.Empty(vm.MesesCierre);
        Assert.True(vm.HayCierre);
        Assert.Contains("No he podido calcular el estado del cierre mensual", vm.ErrorCierre);
    }
}
