using System.Text.Json;
using CoastRider.Settings;
using CoastRider.Traffic;
using CoastRider.Vehicles;

namespace CoastRider.Core;

public sealed class SaveData
{
    public long BestPoints { get; set; }
    public int SelectedBike { get; set; }
    public double LongestRunKm { get; set; }

    private static string FilePath => Path.Combine(GraphicsSettings.DataDirectory, "progress.json");

    public static SaveData Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<SaveData>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) { Console.WriteLine($"Progress load failed: {e.Message}"); }
        return new SaveData();
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception e) { Console.WriteLine($"Progress save failed: {e.Message}"); }
    }
}

public sealed record Popup(string Text, Raylib_cs.Color Color)
{
    public float Age;
}

/// <summary>All point rules live here - tune the numbers to taste.</summary>
public sealed class ScoreSystem
{
    public const float CrashPenalty = 0.15f;       // fraction of current points lost in a crash
    public const float ComboWindow = 4f;

    private double _points;
    public long Points => (long)_points;
    public int Combo { get; private set; }
    public float ComboTimer { get; private set; }
    public int NearMisses { get; private set; }
    public readonly List<Popup> Popups = new();

    /// <summary>Live "+N/s" activity line, rebuilt every frame.</summary>
    public string Activity = "";
    private float _burst;            // points banked by the current continuous activity
    private string _burstName = "";

    public float Multiplier => 1 + MathF.Min(Combo, 20) * 0.15f;

    public readonly SaveData Save;
    public bool TestMode;            // test rides never change best points / unlocks
    public event Action<BikeSpec>? Unlocked;
    public event Action? NearMiss;

    public ScoreSystem(SaveData save) => Save = save;

    public bool IsUnlocked(BikeSpec b) => Save.BestPoints >= b.UnlockPoints;

    public void Reset() { _points = 0; Combo = 0; ComboTimer = 0; NearMisses = 0; _burst = 0; Popups.Clear(); }

    private void Add(double amount)
    {
        _points += amount;
        if (TestMode || Points <= Save.BestPoints) return;
        long before = Save.BestPoints;
        Save.BestPoints = Points;
        foreach (var b in BikeCatalog.All)
            if (b.UnlockPoints > before && b.UnlockPoints <= Save.BestPoints)
            {
                Unlocked?.Invoke(b);
                Save.Save();
            }
    }

    public void Popup(string text, Raylib_cs.Color color)
    {
        Popups.Add(new Popup(text, color));
        if (Popups.Count > 6) Popups.RemoveAt(0);
    }

    public void Crash()
    {
        double lost = _points * CrashPenalty;
        _points -= lost;
        Combo = 0; ComboTimer = 0; _burst = 0;
        Popup($"CRASH!  -{(long)lost:N0}", Raylib_cs.Color.Red);
        Save.Save();
    }

    public void Update(float dt, PlayerBike p, TrafficSystem traffic)
    {
        foreach (var pop in Popups) pop.Age += dt;
        Popups.RemoveAll(x => x.Age > 1.8f);
        if (ComboTimer > 0 && (ComboTimer -= dt) <= 0) Combo = 0;
        Activity = "";
        if (p.Crashed) return;

        float speedFactor = 0.6f + p.SpeedKmh / 100f;
        var names = new List<string>();
        float rate = 0;
        if (p.Wheelie && p.Pitch > 12 * PlayerBike.Deg)
        {
            bool high = p.Pitch > 46 * PlayerBike.Deg;
            rate += high ? 420 : 220;
            names.Add(high ? "HIGH WHEELIE" : "WHEELIE");
        }
        if (p.Stoppie && p.Pitch < -8 * PlayerBike.Deg) { rate += 450; names.Add("STOPPIE"); }
        if (p.Stunt != Stunt.None && p.SpeedKmh > 20)
        {
            (float r, string n) = p.Stunt switch
            {
                Stunt.SideSit => (130f, "SIDE SIT"),
                Stunt.NoHands => (200f, "NO HANDS"),
                Stunt.Standing => (300f, "SEAT STAND"),
                _ => (450f, "SUPERMAN"),
            };
            rate += r;
            names.Add(n);
        }
        if (names.Count > 1) rate *= 1.5f;   // stacked stunts

        bool close = false;
        foreach (var v in traffic.Vehicles)
        {
            double rel = v.S - p.S;
            float gap = MathF.Abs(v.X - p.X) - v.Width / 2 - p.HalfWidth;
            double reach = (v.Length / 2) + p.HalfLength;
            if (p.SpeedKmh > 30 && Math.Abs(rel) < reach + 1 && gap is > 0 and < 1.3f) close = true;

            // overtake: the vehicle crossed from in front of us to behind us
            if (v.PrevRel > 0 && rel <= 0 && v.PassCooldown <= 0)
            {
                float relSpeed = p.Speed - v.Speed;
                if (gap is > -0.1f and < 1.5f && relSpeed > 3 && p.Invulnerable <= 0)
                {
                    float closeness = 1 - Math.Clamp(gap / 1.5f, 0, 1);
                    Combo++;
                    ComboTimer = ComboWindow;
                    NearMisses++;
                    double bonus = (150 + closeness * 700 + relSpeed * 18) * speedFactor * Multiplier;
                    Add(bonus);
                    var (label, color) = gap < 0.45f ? ("INSANE CLOSE PASS", Raylib_cs.Color.Orange)
                        : p.SpeedKmh > 140 ? ("ZOOM BY", Raylib_cs.Color.SkyBlue)
                        : ("NEAR MISS", Raylib_cs.Color.Gold);
                    Popup($"{label}  +{(long)bonus:N0}" + (Combo > 1 ? $"  x{Combo}" : ""), color);
                    NearMiss?.Invoke();
                }
                v.PassCooldown = 1.5f;
            }
            v.PrevRel = rel;
        }
        if (close) { rate += 140; names.Add("TAILING CLOSE"); }
        if (p.SpeedKmh > 130) { rate += (p.SpeedKmh - 130) * 0.8f; names.Add("HIGH SPEED"); }

        if (rate > 0)
        {
            float gain = rate * speedFactor * Multiplier;
            Add(gain * dt);
            _burst += gain * dt;
            _burstName = string.Join(" + ", names);
            Activity = $"{_burstName}  +{(long)_burst:N0}";
        }
        else if (_burst > 0)
        {
            if (_burst > 100) Popup($"{_burstName}  +{(long)_burst:N0}", Raylib_cs.Color.Lime);
            _burst = 0;
        }
        // a trickle for simply covering ground
        Add(p.Speed * dt * 1.5);
    }
}
