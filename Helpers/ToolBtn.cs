using System.Windows;

namespace CanetaMagica.Helpers;

/// <summary>Estado "ativo" dos botões da barra, usado pelos triggers do estilo (assim o hover consegue inverter as cores).</summary>
public static class ToolBtn
{
    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.RegisterAttached("IsActive", typeof(bool), typeof(ToolBtn), new PropertyMetadata(false));

    public static bool GetIsActive(DependencyObject d) => (bool)d.GetValue(IsActiveProperty);
    public static void SetIsActive(DependencyObject d, bool value) => d.SetValue(IsActiveProperty, value);
}
