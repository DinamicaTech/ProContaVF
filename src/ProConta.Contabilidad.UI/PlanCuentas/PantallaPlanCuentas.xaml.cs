using System.Windows.Controls;

namespace ProConta.Contabilidad.UI.PlanCuentas;

/// <summary>Vista de Parámetros y tablas › Contabilidad e IVA › Plan de cuentas; toda la lógica está en <see cref="PlanCuentasVM"/>.</summary>
public partial class PantallaPlanCuentas : UserControl
{
    public PantallaPlanCuentas()
    {
        InitializeComponent();
        // «Apuntes 2026»: el título de la columna lleva el ejercicio de trabajo (las columnas no heredan el DataContext).
        DataContextChanged += (_, _) => { if (DataContext is PlanCuentasVM vm) ColumnaApuntes.Header = vm.TituloApuntes; };
    }
}
