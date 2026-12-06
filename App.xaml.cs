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
    private TrayMenuWindow? _trayMenu;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "Vellum_SingleInstance_Mutex", out bool isNew);
        if (!isNew)
        {
            MessageBox.Show(
                "O Vellum já está aberto.\nProcure o ícone de caneta perto do relógio do Windows (clique na setinha ^ se estiver oculto).",
                "Vellum",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        Forms.Application.EnableVisualStyles();

        _settings = AppSettings.Load();
        ApplyTheme(_settings.IsDarkTheme);

        bool startCollapsed = e.Args.Any(a => string.Equals(a, "--collapsed", StringComparison.OrdinalIgnoreCase));

        _overlay = new OverlayWindow();
        _overlay.Show();

        _toolbar = new ToolbarWindow(
            _overlay,
            _settings,
            ToggleTheme,
            ToggleDiscreetBar,
            OnHideToTray,
            ExitApp,
            startCollapsed)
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
            "Vellum minimizado",
            "O programa continua perto do relógio (clique na setinha ^ se não aparecer). Clique no ícone para reabrir ou sair.",
            Forms.ToolTipIcon.Info);
    }

    private void SetupTrayIcon()
    {
        _appIcon = LoadEmbeddedIcon();

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _appIcon,
            Text = "Vellum (clique para abrir, botão direito para menu)",
            Visible = true
        };

        _trayIcon.MouseUp += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                ShowToolbar();
            else if (args.Button == Forms.MouseButtons.Right)
                Dispatcher.BeginInvoke(ShowTrayMenu);
        };
        _trayIcon.DoubleClick += (_, _) => ShowToolbar();
    }

    private void ShowTrayMenu()
    {
        if (_trayMenu is not null)
        {
            try { _trayMenu.Close(); } catch { }
            _trayMenu = null;
        }

        var menu = new TrayMenuWindow(
            _settings.IsDarkTheme,
            ShowToolbar,
            () =>
            {
                ToggleTheme();
                _toolbar?.RefreshMenuLabels();
            },
            () => _toolbar?.OpenSettings(),
            ExitApp);

        menu.Closed += (_, _) => { if (_trayMenu == menu) _trayMenu = null; };
        _trayMenu = menu;
        menu.Show();
        menu.Activate();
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
