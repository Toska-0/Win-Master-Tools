using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Win11Master;

public enum OsdPosition
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
    Custom
}

public sealed class MonitorSettings
{
    public bool ShowFps { get; set; } = true;
    public bool ShowFrametime { get; set; } = true;
    public bool ShowGpuTemp { get; set; } = true;
    public bool ShowGpuLoad { get; set; } = true;
    public bool ShowGpuClock { get; set; } = true;
    public bool ShowGpuVram { get; set; } = true;
    public bool ShowCpuTemp { get; set; } = true;
    public bool ShowCpuLoad { get; set; } = true;
    public bool ShowCpuClock { get; set; } = false;
    public bool ShowRam { get; set; } = true;
    public bool ShowTime { get; set; } = false;

    public OsdPosition Position { get; set; } = OsdPosition.TopLeft;
    public int CustomX { get; set; } = 20;
    public int CustomY { get; set; } = 20;
    public int FontSize { get; set; } = 12;
    public string TextColorName { get; set; } = "Lime";
    public int BackgroundOpacity { get; set; } = 165; // 0..255
    public int RefreshMs { get; set; } = 500;
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(MonitorSettings))]
internal partial class MonitorJsonContext : JsonSerializerContext
{
}

public static class MonitorConfig
{
    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "monitor_settings.json");
    public static MonitorSettings Current { get; private set; } = new();

    public static void Load()
    {
        if (File.Exists(FilePath))
        {
            try
            {
                string json = File.ReadAllText(FilePath, Encoding.UTF8);
                Current = JsonSerializer.Deserialize(json, MonitorJsonContext.Default.MonitorSettings) ?? new();
            }
            catch
            {
                Current = new();
            }
        }
    }

    public static void Save()
    {
        try
        {
            string json = JsonSerializer.Serialize(Current, MonitorJsonContext.Default.MonitorSettings);
            File.WriteAllText(FilePath, json, Encoding.UTF8);
        }
        catch { }
    }
}
