using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using CanetaMagica.Helpers;
using Forms = System.Windows.Forms;

namespace CanetaMagica.Windows;

public partial class TrayMenuWindow : Window
{
    private readonly Action _onShowBar;
    private readonly Action _onToggleTheme;
    private readonly Action _onOpenSettings;
    private readonly Action _onExit;
    private bool _closing;

    public TrayMenuWindow(
        bool isDarkTheme,
        Action onShowBar,
        Action onToggleTheme,
        Action onOpenSettings,
        Action onExit)
    {
        InitializeComponent();

        _onShowBar = onShowBar;
        _onToggleTheme = onToggleTheme;
        _onOpenSettings = onOpenSettings;
        _onExit = onExit;

        TxtThemeLabel.Text = isDarkTheme ? "Tema claro" : "Tema escuro";

        SourceInitialized += (_, _) => NativeMethods.SetToolWindow(this);
        Loaded += (_, _) => PositionNearCursor();
    }

    private void PositionNearCursor()
    {
        if (!NativeMethods.GetCursorPos(out var pt)) return;

        var screen = Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y));
        var wa = screen.WorkingArea;

        var source = PresentationSource.FromVisual(this);
        double scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        double cursorX = pt.X / scaleX;
        double cursorY = pt.Y / scaleY;
        double waLeft = wa.Left / scaleX;
        double waTop = wa.Top / scaleY;
        double waRight = wa.Right / scaleX;
        double waBottom = wa.Bottom / scaleY;

        double left = cursorX - ActualWidth + 16;
        double top = cursorY - ActualHeight + 4;

        if (left < waLeft) left = waLeft + 4;
        if (left + ActualWidth > waRight) left = waRight - ActualWidth - 4;
        if (top < waTop) top = waTop + 4;
        if (top + ActualHeight > waBottom) top = waBottom - ActualHeight - 2;

        Left = left;
        Top = top;
    }

    private void SafeClose()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    private void Window_Deactivated(object? sender, EventArgs e) => SafeClose();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            SafeClose();
        }
    }

    private void ShowBar_Click(object sender, RoutedEventArgs e)
    {
        SafeClose();
        _onShowBar();
    }

    private void ToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        SafeClose();
        _onToggleTheme();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        SafeClose();
        _onOpenSettings();
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        SafeClose();
        _onExit();
    }
}
