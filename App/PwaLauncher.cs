using System.Diagnostics;
using System.IO;

namespace EdgeMusicBar;

public static class PwaLauncher
{
    public static void Launch(string app)
    {
        string[] keywords = app switch
        {
            "spotify" => new[] { "spotify" },
            "ytmusic" => new[] { "youtube music", "yt music" },
            "apple" => new[] { "apple music" },
            _ => Array.Empty<string>()
        };

        string fallbackUrl = app switch
        {
            "spotify" => "https://open.spotify.com/",
            "ytmusic" => "https://music.youtube.com/",
            "apple" => "https://music.apple.com/",
            _ => ""
        };

        try
        {
            string chromeAppsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Start Menu\Programs\Chrome Apps");

            if (Directory.Exists(chromeAppsDir))
            {
                foreach (var lnk in Directory.GetFiles(chromeAppsDir, "*.lnk"))
                {
                    var name = Path.GetFileNameWithoutExtension(lnk).ToLowerInvariant();
                    if (keywords.Any(k => name.Contains(k)))
                    {
                        Process.Start(new ProcessStartInfo(lnk) { UseShellExecute = true });
                        return;
                    }
                }
            }
        }
        catch { }

        // Fallback: open in Chrome --app mode
        if (!string.IsNullOrEmpty(fallbackUrl))
        {
            try
            {
                Process.Start(new ProcessStartInfo("chrome.exe", $"--app={fallbackUrl}")
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo(fallbackUrl) { UseShellExecute = true });
                }
                catch { }
            }
        }
    }
}