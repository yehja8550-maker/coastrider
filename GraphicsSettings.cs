using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoastRider.Settings;

public enum Quality { Low, Medium, High }
public enum ShadowQuality { Off, Low, High }
public enum FpsCap { Fps30, Fps60, Unlimited }

public sealed class GraphicsSettings
{
    public Quality Sharpness { get; set; } = Quality.Medium;
    /// <summary>Metres. Drives fog, far clip plane and how many highway chunks are drawn.</summary>
    public int ViewDistance { get; set; } = 600;
    public ShadowQuality Shadows { get; set; } = ShadowQuality.Low;
    public Quality TrafficDensity { get; set; } = Quality.Medium;
    public bool Glow { get; set; } = true;
    /// <summary>Particles, light shafts, height haze and speed blur. Low = cheapest.</summary>
    public Quality Effects { get; set; } = Quality.Medium;
    public bool Smoothing { get; set; } = true;
    public FpsCap FrameCap { get; set; } = FpsCap.Fps60;

    public const int MinView = 200, MaxView = 1200;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DataDirectory
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.Create), "CoastRider");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string FilePath => Path.Combine(DataDirectory, "settings.json");

    public static GraphicsSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<GraphicsSettings>(File.ReadAllText(FilePath), Json) ?? new();
                s.ViewDistance = Math.Clamp(s.ViewDistance, MinView, MaxView);
                return s;
            }
        }
        catch (Exception e) { Console.WriteLine($"Settings load failed: {e.Message}"); }
        return new GraphicsSettings();
    }

    public bool Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json)); return true; }
        catch (Exception e) { Console.WriteLine($"Settings save failed: {e.Message}"); return false; }
    }
}
