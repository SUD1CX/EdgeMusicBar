using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace EdgeMusicBar;

public enum DockEdge { Top, Bottom, Left, Right }

public class AppSettings
{
    public DockEdge Edge { get; set; } = DockEdge.Top;
    public double EdgeOffsetRatio { get; set; } = 0.5;
    public int MonitorIndex { get; set; } = 0;
    public int ThemeMode { get; set; } = 0;
    public bool Pinned { get; set; } = false;
    public bool RunOnStartup { get; set; } = false;
    public string ActiveApp { get; set; } = "spotify";
}

public static class SettingsManager
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "EdgeMusicBar");

    private static readonly string FilePath = Path.Combine(Folder, "settings.json");
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string AppName = "EdgeMusicBar";

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch { }
        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static string? GetExePath()
    {
        var p = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(p) && p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return p;
        return Process.GetCurrentProcess().MainModule?.FileName;
    }

    public static bool IsStartupEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            if (key?.GetValue(AppName) == null) return false;

            using var appKey = Registry.CurrentUser.OpenSubKey(ApprovedKey, false);
            if (appKey?.GetValue(AppName) is byte[] bytes && bytes.Length > 0 && bytes[0] == 3)
                return false;

            return true;
        }
        catch { return false; }
    }

    public static bool SetStartup(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (key == null) return false;

            if (enable)
            {
                var exe = GetExePath();
                if (string.IsNullOrEmpty(exe)) return false;
                key.SetValue(AppName, $"\"{exe}\"", RegistryValueKind.String);

                using var appKey = Registry.CurrentUser.CreateSubKey(ApprovedKey, true);
                appKey?.SetValue(AppName, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
            }
            else
            {
                key.DeleteValue(AppName, false);
                using var appKey = Registry.CurrentUser.OpenSubKey(ApprovedKey, true);
                appKey?.DeleteValue(AppName, false);
            }
            return IsStartupEnabled() == enable;
        }
        catch { return false; }
    }
}