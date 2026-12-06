using System.IO;
using Microsoft.Win32;

namespace CanetaMagica.Helpers;

internal static class StartupHelper
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "Vellum";
    private const string LegacyValueName = "CanetaMagica";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(AppValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null) return false;

            if (enabled)
            {
                string? exePath = ResolveExecutablePath();
                if (string.IsNullOrWhiteSpace(exePath)) return false;
                key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
                key.SetValue(AppValueName, $"\"{exePath}\" --collapsed");
            }
            else
            {
                key.DeleteValue(AppValueName, throwOnMissingValue: false);
                key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? ResolveExecutablePath()
    {
        string candidate = Path.Combine(AppContext.BaseDirectory, "Vellum.exe");
        if (File.Exists(candidate))
            return candidate;
        return Environment.ProcessPath;
    }
}
