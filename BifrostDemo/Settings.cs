using System.Text.Json;

namespace BifrostDemo;

/// <summary>
/// Per-user persistent settings for the demo. Stored as JSON under
/// %APPDATA%\BifrostDemo\settings.json. Failures are silent — a corrupt
/// or missing file falls back to defaults.
/// </summary>
internal sealed class Settings
{
    public string? GaiaCachePath { get; set; }

    private static string SettingsPath
    {
        get
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "BifrostDemo");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.json");
        }
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath));
                if (s is not null) return s;
            }
        }
        catch { /* ignored */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(
                SettingsPath,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* ignored */ }
    }
}
