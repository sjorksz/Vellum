using System.IO;
using System.Text.Json;

namespace CanetaMagica.Models;

public sealed class AppSettings
{
    public bool IsDarkTheme { get; set; } = false;
    public bool DiscreetBar { get; set; } = false;
    public bool AutoSaveFullScreenshot { get; set; } = true;
    public bool AllMonitors { get; set; } = false;
    public bool StartWithWindows { get; set; } = false;
    public ToolbarDirection ToolbarDirection { get; set; } = ToolbarDirection.Down;
    public double? ToolbarLeft { get; set; }
    public double? ToolbarTop { get; set; }
    public double? CircleLeft { get; set; }
    public double? CircleTop { get; set; }
    public int SelectedQuickSlot { get; set; } = 0;
    public string ScreenshotFolder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Vellum");

    public string[] QuickColorHexes { get; set; } = [.. DefaultQuickColors];

    private static readonly string[] DefaultQuickColors = ["#18181B", "#FFFFFF", "#38B6FF", "#FFDE3B"];
    private static readonly string[] OldDefaultQuickColors = ["#38B6FF", "#FFDE3B", "#FF2E88", "#18181B"];

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Vellum", "settings.json");

    private static string LegacySettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CanetaMagica", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            string? pathToRead = File.Exists(SettingsPath)
                ? SettingsPath
                : (File.Exists(LegacySettingsPath) ? LegacySettingsPath : null);

            if (pathToRead is not null)
            {
                var json = File.ReadAllText(pathToRead);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null)
                {
                    // Lista inválida ou ainda no padrão antigo (nunca personalizada): usa o padrão novo
                    if (loaded.QuickColorHexes is null || loaded.QuickColorHexes.Length != 4
                        || loaded.QuickColorHexes.SequenceEqual(OldDefaultQuickColors, StringComparer.OrdinalIgnoreCase))
                        loaded.QuickColorHexes = [.. DefaultQuickColors];

                    if (pathToRead == LegacySettingsPath)
                        loaded.Save();
                    return loaded;
                }
            }
        }
        catch
        {
            // Se falhar leitura, volta para o padrão limpo.
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Ignora falha pontual de disco.
        }
    }
}
