using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CanetaMagica.Helpers;
using CanetaMagica.Models;
using Forms = System.Windows.Forms;

namespace CanetaMagica.Windows;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Action _onThemeChanged;
    private readonly Action _onSettingsChanged;
    private bool _initializing = true;

    public SettingsWindow(AppSettings settings, Action onThemeChanged, Action onSettingsChanged)
    {
        InitializeComponent();

        _settings = settings;
        _onThemeChanged = onThemeChanged;
        _onSettingsChanged = onSettingsChanged;

        ChkDarkTheme.IsChecked = _settings.IsDarkTheme;
        ChkDiscreetBar.IsChecked = _settings.DiscreetBar;
        ChkAutoSaveFull.IsChecked = _settings.AutoSaveFullScreenshot;
        ChkAllMonitors.IsChecked = _settings.AllMonitors;
        ChkStartWithWindows.IsChecked = StartupHelper.IsEnabled();
        TxtFolder.Text = _settings.ScreenshotFolder;
        TxtFolder.ToolTip = _settings.ScreenshotFolder;

        DirDown.IsChecked = _settings.ToolbarDirection == ToolbarDirection.Down;
        DirUp.IsChecked = _settings.ToolbarDirection == ToolbarDirection.Up;
        DirLeft.IsChecked = _settings.ToolbarDirection == ToolbarDirection.Left;
        DirRight.IsChecked = _settings.ToolbarDirection == ToolbarDirection.Right;

        _initializing = false;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void ChkDarkTheme_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool wantDark = ChkDarkTheme.IsChecked == true;
        if (_settings.IsDarkTheme != wantDark)
        {
            _onThemeChanged();
            _onSettingsChanged();
        }
    }

    private void ChkDiscreetBar_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.DiscreetBar = ChkDiscreetBar.IsChecked == true;
        _settings.Save();
        _onSettingsChanged();
    }

    private void Direction_Checked(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        if (sender is RadioButton rb && Enum.TryParse<ToolbarDirection>(rb.Tag?.ToString(), out var dir))
        {
            _settings.ToolbarDirection = dir;
            _settings.Save();
            _onSettingsChanged();
        }
    }

    private void ChkAllMonitors_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.AllMonitors = ChkAllMonitors.IsChecked == true;
        _settings.Save();
        _onSettingsChanged();
    }

    private void ChkStartWithWindows_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool wantStart = ChkStartWithWindows.IsChecked == true;
        if (!StartupHelper.SetEnabled(wantStart))
        {
            _initializing = true;
            ChkStartWithWindows.IsChecked = !wantStart;
            _initializing = false;
            MessageBox.Show("Não foi possível atualizar a inicialização com o Windows.", "Vellum", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _settings.StartWithWindows = wantStart;
        _settings.Save();
    }

    private void ChkAutoSaveFull_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.AutoSaveFullScreenshot = ChkAutoSaveFull.IsChecked == true;
        _settings.Save();
        _onSettingsChanged();
    }

    private void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new Forms.FolderBrowserDialog
        {
            Description = "Escolha a pasta padrão para salvar os prints do Vellum",
            SelectedPath = _settings.ScreenshotFolder,
            UseDescriptionForTitle = true
        };
        if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            _settings.ScreenshotFolder = dlg.SelectedPath;
            _settings.Save();
            TxtFolder.Text = _settings.ScreenshotFolder;
            TxtFolder.ToolTip = _settings.ScreenshotFolder;
            _onSettingsChanged();
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
        ScreenshotHelper.OpenFolder(_settings.ScreenshotFolder);

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
