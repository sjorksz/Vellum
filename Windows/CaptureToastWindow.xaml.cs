using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CanetaMagica.Helpers;

namespace CanetaMagica.Windows;

public partial class CaptureToastWindow : Window
{
    private Bitmap? _bitmap;
    private readonly string _folder;
    private readonly Action<System.Windows.Media.Imaging.BitmapSource>? _onPasteToCanvas;
    private readonly DispatcherTimer _autoCloseTimer;

    public CaptureToastWindow(
        Bitmap bitmap,
        string folder,
        Action<System.Windows.Media.Imaging.BitmapSource>? onPasteToCanvas = null,
        string? alreadySavedPath = null)
    {
        InitializeComponent();

        _bitmap = bitmap;
        _folder = folder;
        _onPasteToCanvas = onPasteToCanvas;

        if (!string.IsNullOrEmpty(alreadySavedPath))
        {
            TitleText.Text = "Tela capturada e copiada (Ctrl + V)";
            SubtitleText.Text = $"Salvo em: {Path.GetFileName(alreadySavedPath)}";
            BtnSave.Visibility = Visibility.Collapsed;
            BtnOpenFolder.Visibility = Visibility.Visible;
        }

        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 14;
            Top = wa.Bottom - ActualHeight - 14;
        };

        _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _autoCloseTimer.Tick += (_, _) => Close();
        _autoCloseTimer.Start();

        MouseEnter += (_, _) => _autoCloseTimer.Stop();
        MouseLeave += (_, _) => _autoCloseTimer.Start();

        Closed += (_, _) =>
        {
            _autoCloseTimer.Stop();
            _bitmap?.Dispose();
            _bitmap = null;
        };
    }

    private void PasteOnScreen_Click(object sender, RoutedEventArgs e)
    {
        if (_bitmap is null || _onPasteToCanvas is null) return;
        var source = ScreenshotHelper.ToBitmapSource(_bitmap);
        _onPasteToCanvas(source);
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_bitmap is null) return;
        try
        {
            var saved = ScreenshotHelper.SaveToFolder(_bitmap, _folder);
            SubtitleText.Text = $"Salvo em: {Path.GetFileName(saved)}";
            BtnSave.Visibility = Visibility.Collapsed;
            BtnOpenFolder.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Não foi possível salvar o print:\n{ex.Message}", "Caneta Mágica", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        ScreenshotHelper.OpenFolder(_folder);
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
