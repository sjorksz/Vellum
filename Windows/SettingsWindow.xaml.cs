using System.Windows;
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
        TxtFolder.Text = _settings.ScreenshotFolder;

        _initializing = false;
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

    private void ChkAllMonitors_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.AllMonitors = ChkAllMonitors.IsChecked == true;
        _settings.Save();
        _onSettingsChanged();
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
            Description = "Escolha a pasta padrão para salvar os prints da Caneta Mágica",
            SelectedPath = _settings.ScreenshotFolder,
            UseDescriptionForTitle = true
        };
        if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            _settings.ScreenshotFolder = dlg.SelectedPath;
            _settings.Save();
            TxtFolder.Text = _settings.ScreenshotFolder;
            _onSettingsChanged();
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
        ScreenshotHelper.OpenFolder(_settings.ScreenshotFolder);

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
