using System.Drawing;
using System.Threading;
using System.Windows;
using CanetaMagica.Models;
using CanetaMagica.Windows;
using Forms = System.Windows.Forms;

namespace CanetaMagica;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private AppSettings _settings = new();
    private OverlayWindow? _overlay;
    private ToolbarWindow? _toolbar;
    private Forms.NotifyIcon? _trayIcon;
    private Icon? _appIcon;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "CanetaMagica_SingleInstance_Mutex", out bool isNew);
        if (!isNew)
        {
            MessageBox.Show(
                "A Caneta Mágica já está aberta.\nProcure o ícone de caneta azul perto do relógio do Windows (clique na setinha ^ se estiver oculto).",
                "Caneta Mágica",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        Forms.Application.EnableVisualStyles();

        _settings = AppSettings.Load();
        ApplyTheme(_settings.IsDarkTheme);

        _overlay = new OverlayWindow();
        _overlay.Show();

        _toolbar = new ToolbarWindow(
            _overlay,
            _settings,
            ToggleTheme,
            ToggleDiscreetBar,
            OnHideToTray,
            ExitApp)
        {
            Owner = _overlay
        };
        _toolbar.Show();

        SetupTrayIcon();
    }

    private void ApplyTheme(bool isDark)
    {
        var uri = new Uri(isDark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml", UriKind.Relative);
        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
    }

    private void ToggleTheme()
    {
        _settings.IsDarkTheme = !_settings.IsDarkTheme;
        _settings.Save();
        ApplyTheme(_settings.IsDarkTheme);
    }

    private void ToggleDiscreetBar()
    {
        _settings.DiscreetBar = !_settings.DiscreetBar;
        _settings.Save();
    }

    private void OnHideToTray()
    {
        _trayIcon?.ShowBalloonTip(
            3500,
            "Caneta Mágica minimizada",
            "O programa continua perto do relógio (clique na setinha ^ se não aparecer). Clique no ícone para reabrir ou sair.",
            Forms.ToolTipIcon.Info);
    }

    private void SetupTrayIcon()
    {
        _appIcon = LoadEmbeddedIcon();

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Mostrar barra", null, (_, _) => ShowToolbar());
        menu.Items.Add("Alternar tema claro/escuro", null, (_, _) =>
        {
            ToggleTheme();
            _toolbar?.RefreshMenuLabels();
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair da Caneta Mágica", null, (_, _) => ExitApp());

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _appIcon,
            Text = "Caneta Mágica (clique para abrir, botão direito para sair)",
            Visible = true,
            ContextMenuStrip = menu
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                ShowToolbar();
        };
        _trayIcon.DoubleClick += (_, _) => ShowToolbar();
    }

    private void ShowToolbar()
    {
        if (_toolbar is null) return;
        _toolbar.Show();
        _toolbar.Activate();
    }

    private void ExitApp()
    {
        DisposeTrayIcon();
        _toolbar?.Close();
        _overlay?.Close();
        Shutdown();
    }

    private void DisposeTrayIcon()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        _appIcon?.Dispose();
        _appIcon = null;
    }

    private static Icon LoadEmbeddedIcon()
    {
        try
        {
            var streamInfo = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (streamInfo?.Stream is not null)
                return new Icon(streamInfo.Stream);
        }
        catch
        {
            // Fallback seguro caso o recurso não abra
        }
        return SystemIcons.Application;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DisposeTrayIcon();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
