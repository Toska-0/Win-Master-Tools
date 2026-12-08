using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Win11Master;

public enum AppTheme
{
    Cyan,
    Emerald,
    Amber,
    Purple,
    Crimson,
    Monochrome
}

public enum NavigationMode
{
    Arrows,
    Numbers
}

public enum UiDesignMode
{
    Console,
    Desktop
}

public sealed class MasterSettings
{
    public string Language { get; set; } = "ru";
    public UiDesignMode UiDesign { get; set; } = UiDesignMode.Console;
    public AppTheme Theme { get; set; } = AppTheme.Cyan;
    public NavigationMode Navigation { get; set; } = NavigationMode.Arrows;
    public bool ShowKeyHints { get; set; } = true;
    public bool AutoCheckAppUpdates { get; set; } = true;
    public Dictionary<string, string> VirusFeedEtags { get; set; } = new();
    public DateTime? LastVirusDbUpdateUtc { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(MasterSettings))]
internal partial class MasterJsonContext : JsonSerializerContext
{
}

public static class AppConfig
{
    public const string CurrentVersion = "1.6.5";
    public const string GitHubOwner = "Toska-0";
    public const string GitHubRepo = "Win-Master-Tools";
    public const string AppDisplayName = "Win Master Tools";

    private static string SettingsPath => Path.Combine(AppContext.BaseDirectory, "master_settings.json");

    public static MasterSettings Current { get; private set; } = new();

    public static void Load()
    {
        if (File.Exists(SettingsPath))
        {
            try
            {
                string json = File.ReadAllText(SettingsPath, Encoding.UTF8);
                Current = JsonSerializer.Deserialize(json, MasterJsonContext.Default.MasterSettings) ?? new();
            }
            catch
            {
                Current = new();
            }
        }
        L.SetLanguage(Current.Language);
    }

    public static void Save()
    {
        try
        {
            Current.Language = L.Lang;
            string json = JsonSerializer.Serialize(Current, MasterJsonContext.Default.MasterSettings);
            File.WriteAllText(SettingsPath, json, Encoding.UTF8);
        }
        catch { }
    }
}

public static class L
{
    public static string Lang { get; private set; } = "ru";

    public static bool IsEnglish => Lang.Equals("en", StringComparison.OrdinalIgnoreCase);

    public static void SetLanguage(string lang)
    {
        Lang = lang.Equals("en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
    }

    public static void Toggle()
    {
        Lang = IsEnglish ? "ru" : "en";
        AppConfig.Save();
    }

    public static string T(string ru, string en) => IsEnglish ? en : ru;
}
