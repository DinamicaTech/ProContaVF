using ProConta.UI.Base.Formato;

namespace ProConta.UI.Base.Tests;

/// <summary>Lectura común de las fechas que escribe el operador (usabilidad 2026-12-21).</summary>
[Trait("Area", "UIBase")]
public class LecturaFechasTests
{
    [Theory]
    [InlineData("1/1/2027", 2027, 1, 1)]
    [InlineData("01/01/2027", 2027, 1, 1)]
    [InlineData("1/3/2027", 2027, 3, 1)]
    [InlineData("31/12/2026", 2026, 12, 31)]
    [InlineData("1/1/27", 2027, 1, 1)]
    [InlineData("1/1/49", 2049, 1, 1)]
    [InlineData("1/1/50", 1950, 1, 1)]
    [InlineData("1-3-2027", 2027, 3, 1)]
    [InlineData("1.3.2027", 2027, 3, 1)]
    [InlineData("01032027", 2027, 3, 1)]
    [InlineData("010327", 2027, 3, 1)]
    [InlineData("2027-03-01", 2027, 3, 1)]
    [InlineData("  1/3/2027 ", 2027, 3, 1)]
    public void Acepta_las_formas_habituales_de_escribir_una_fecha(string texto, int a, int m, int d)
    {
        Assert.True(Formatos.LeerFecha(texto, out var f));
        Assert.Equal(new DateTime(a, m, d), f);
    }

    [Theory]
    [InlineData("1/3")]
    [InlineData("1-3")]
    [InlineData("1.3")]
    public void Sin_anio_toma_el_que_se_le_da(string texto)
    {
        Assert.True(Formatos.LeerFecha(texto, out var f, 2025));
        Assert.Equal(new DateTime(2025, 3, 1), f);
    }

    [Fact]
    public void Sin_anio_toma_el_ejercicio_de_trabajo_y_sin_el_el_actual()
    {
        var antes = Formatos.EjercicioDeTrabajo;
        try
        {
            Formatos.EjercicioDeTrabajo = 2024;
            Assert.True(Formatos.LeerFecha("15/6", out var f));
            Assert.Equal(new DateTime(2024, 6, 15), f);
            Formatos.EjercicioDeTrabajo = null;
            Assert.True(Formatos.LeerFecha("15/6", out var g));
            Assert.Equal(new DateTime(DateTime.Today.Year, 6, 15), g);
        }
        finally { Formatos.EjercicioDeTrabajo = antes; }
    }

    [Theory]
    [InlineData("31/02/2026")]
    [InlineData("29/2", 2026)]
    [InlineData("1/13/2027")]
    [InlineData("hoy")]
    [InlineData("1/1/2027/1")]
    [InlineData("12345")]
    public void Rechaza_lo_que_no_es_una_fecha(string texto, int anio = 2026) =>
        Assert.False(Formatos.LeerFecha(texto, out _, anio));

    [Fact]
    public void El_29_de_febrero_sin_anio_vale_en_un_anio_bisiesto()
    {
        Assert.True(Formatos.LeerFecha("29/2", out var f, 2028));
        Assert.Equal(new DateTime(2028, 2, 29), f);
    }

    [Fact]
    public void Vacia_es_valida_y_nula_solo_en_la_lectura_opcional()
    {
        Assert.False(Formatos.LeerFecha("", out _));
        Assert.True(Formatos.LeerFechaOpcional("  ", out var vacia));
        Assert.Null(vacia);
        Assert.False(Formatos.LeerFechaOpcional("32/1/2027", out _));
        Assert.Null(Formatos.FechaONula("xx"));
        Assert.Equal(new DateTime(2027, 1, 1), Formatos.FechaONula("1/1/2027"));
    }
}
