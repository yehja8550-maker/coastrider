using CoastRider.Rendering;
using CoastRider.Settings;
using CoastRider.Vehicles;
using CoastRider.World;
using Raylib_cs;

namespace CoastRider.Traffic;

public enum Maneuver { Cruise, Signaling, Shifting }

public sealed class Vehicle
{
    public double S;
    public float X, TargetX, Speed, CruiseSpeed;
    public bool IsBike;
    public CarKind Kind;
    public BikeSpec? Bike;
    public Color Color, Helmet;
    public float Width, Length;
    public Maneuver State;
    public float Timer;              // time left in the current state
    public float ShiftSpeed;         // lateral m/s for the pending manoeuvre
    public int Signal;               // -1 left, +1 right
    public float Blink, Spin, Lean;
    public bool Braking;
    public double PrevRel;           // for near-miss detection
    public float ProximityCooldown, PassCooldown;
    public bool Straddling => MathF.Abs(X - Highway.LaneCenter(Highway.LaneAt(X))) > Highway.LaneWidth * 0.33f;
}

/// <summary>
/// Chaotic but readable traffic: every sideways move (lane change, swerve, drifting onto a lane line)
/// is announced by a blinking indicator before the vehicle starts moving.
/// </summary>
public sealed class TrafficSystem
{
    public readonly List<Vehicle> Vehicles = new();
    private readonly Random _r = new();

    private static readonly Color[] Paints =
    {
        new(222, 50, 50, 255), new(40, 110, 214, 255), new(240, 240, 236, 255), new(40, 42, 50, 255),
        new(250, 190, 30, 255), new(40, 160, 120, 255), new(176, 180, 192, 255), new(140, 70, 190, 255),
        new(240, 120, 60, 255), new(90, 180, 220, 255),
    };

    private float Rand(float a, float b) => a + (float)_r.NextDouble() * (b - a);

    private static double Ahead(int viewDistance) => Math.Clamp(viewDistance, 350, 750);
    private const double Behind = 130;

    public int TargetCount(GraphicsSettings g)
    {
        double perKm = g.TrafficDensity switch { Quality.Low => 45, Quality.Medium => 80, _ => 125 };
        return (int)(perKm * (Ahead(g.ViewDistance) + Behind) / 1000);
    }

    public void Reset(double playerS, GraphicsSettings g)
    {
        Vehicles.Clear();
        int n = TargetCount(g);
        for (int i = 0; i < n * 4 && Vehicles.Count < n; i++)
            TrySpawn(playerS, playerS + Rand(22, (float)Ahead(g.ViewDistance)));
    }

    private bool TrySpawn(double playerS, double s)
    {
        var v = new Vehicle();
        v.IsBike = _r.NextDouble() < 0.22;
        if (v.IsBike)
        {
            v.Bike = BikeCatalog.All[_r.Next(BikeCatalog.All.Count)];
            v.Width = 0.75f;
            v.Length = v.Bike.Wheelbase + v.Bike.WheelRadius * 2;
            v.Helmet = Paints[_r.Next(Paints.Length)];
        }
        else
        {
            double roll = _r.NextDouble();
            v.Kind = roll < 0.30 ? CarKind.Sedan : roll < 0.52 ? CarKind.Hatchback : roll < 0.71 ? CarKind.Suv
                   : roll < 0.83 ? CarKind.Pickup : roll < 0.94 ? CarKind.Van : CarKind.Bus;
            (v.Width, v.Length) = CarModel.Size(v.Kind);
        }
        v.Color = Paints[_r.Next(Paints.Length)];
        v.CruiseSpeed = v.Speed = (v.IsBike ? Rand(42, 90) : v.Kind == CarKind.Bus ? Rand(30, 45) : Rand(32, 70)) / 3.6f;
        v.X = v.TargetX = Highway.LaneCenter(_r.Next(Highway.LaneCount));
        if (_r.NextDouble() < 0.07) v.X = v.TargetX = v.X + (v.X < 0 ? 1 : -1) * Highway.LaneWidth / 2;  // already on a line
        v.S = s;
        v.PrevRel = s - playerS;
        v.Timer = Rand(0.5f, 6);
        foreach (var o in Vehicles)
            if (Math.Abs(o.S - s) < (o.Length + v.Length) / 2 + 9 && MathF.Abs(o.X - v.X) < 3f) return false;
        Vehicles.Add(v);
        return true;
    }

    private bool CorridorFree(Vehicle v, float targetX)
    {
        float lo = MathF.Min(v.X, targetX) - v.Width / 2, hi = MathF.Max(v.X, targetX) + v.Width / 2;
        foreach (var o in Vehicles)
        {
            if (o == v) continue;
            double d = o.S - v.S;
            // leave extra room for whoever is closing in (from behind or ahead)
            double rear = 3 + Math.Max(0, o.Speed - v.Speed) * 2.5, front = 6 + Math.Max(0, v.Speed - o.Speed) * 2.5;
            // consider where the other vehicle is AND where it has signalled it is going
            float oLo = MathF.Min(o.X, o.TargetX) - o.Width / 2, oHi = MathF.Max(o.X, o.TargetX) + o.Width / 2;
            if (d > -(v.Length + o.Length) / 2 - rear && d < (v.Length + o.Length) / 2 + front
                && oHi > lo && oLo < hi && (MathF.Abs(o.X - v.X) > 0.5f || o.State != Maneuver.Cruise)) return false;
        }
        return true;
    }

    private void PlanManeuver(Vehicle v)
    {
        double roll = _r.NextDouble();
        int lane = Highway.LaneAt(v.X);
        int dir = lane == 0 ? 1 : lane == Highway.LaneCount - 1 ? -1 : _r.Next(2) * 2 - 1;
        float target;
        if (v.Straddling) target = Highway.LaneCenter(Highway.LaneAt(v.X + dir * 0.5f));
        else if (roll < 0.25)                       // drift onto the line and ride it
            target = Highway.LaneCenter(lane) + dir * Highway.LaneWidth / 2;
        else if (roll < 0.33 && lane + 2 * dir is >= 0 and < Highway.LaneCount)
            target = Highway.LaneCenter(lane + 2 * dir); // wild two-lane dive
        else target = Highway.LaneCenter(Math.Clamp(lane + dir, 0, Highway.LaneCount - 1));

        if (MathF.Abs(target - v.X) < 0.5f || !CorridorFree(v, target)) { v.Timer = Rand(0.5f, 2); return; }
        bool swerve = _r.NextDouble() < 0.3;
        v.TargetX = target;
        v.ShiftSpeed = swerve ? Rand(3.4f, 5f) : Rand(1.1f, 2.2f);
        v.Signal = target < v.X ? -1 : 1;
        v.State = Maneuver.Signaling;
        v.Timer = swerve ? Rand(0.65f, 0.95f) : Rand(1.0f, 1.8f);
        v.Blink = 0;
    }

    public void Update(float dt, double playerS, float playerX, GraphicsSettings g)
    {
        foreach (var v in Vehicles)
        {
            v.Timer -= dt;
            v.ProximityCooldown = MathF.Max(0, v.ProximityCooldown - dt);
            v.PassCooldown = MathF.Max(0, v.PassCooldown - dt);
            float move = 0;
            switch (v.State)
            {
                case Maneuver.Cruise:
                    if (v.Timer <= 0) PlanManeuver(v);
                    break;
                case Maneuver.Signaling:
                    v.Blink += dt;
                    if (v.Timer <= 0)
                    {
                        // don't deliberately sideswipe a rider who is already alongside
                        bool riderThere = Math.Abs(playerS - v.S) < v.Length / 2 + 1.5
                            && playerX > MathF.Min(v.X, v.TargetX) - 1.5f && playerX < MathF.Max(v.X, v.TargetX) + 1.5f;
                        if (!riderThere && CorridorFree(v, v.TargetX)) v.State = Maneuver.Shifting;
                        else { v.State = Maneuver.Cruise; v.Signal = 0; v.TargetX = v.X; v.Timer = Rand(0.4f, 1.5f); }
                    }
                    break;
                case Maneuver.Shifting:
                    v.Blink += dt;
                    float step = v.ShiftSpeed * dt;
                    move = Math.Clamp(v.TargetX - v.X, -step, step);
                    v.X += move;
                    if (MathF.Abs(v.TargetX - v.X) < 0.02f)
                    {
                        v.State = Maneuver.Cruise;
                        v.Signal = 0;
                        v.Timer = v.Straddling ? Rand(2, 5.5f) : Rand(1.2f, 7);
                    }
                    break;
            }
            v.Lean += ((move / MathF.Max(dt, 1e-4f)) * (v.IsBike ? 0.09f : 0.008f) - v.Lean) * MathF.Min(1, dt * 7);

            // car following (includes the player, so nobody drives through a stopped bike)
            float want = v.CruiseSpeed;
            double bestGap = 1e9;
            float leadSpeed = 0;
            foreach (var o in Vehicles)
            {
                if (o == v) continue;
                double d = o.S - v.S;
                if (d <= 0 || MathF.Abs(o.X - v.X) > (o.Width + v.Width) / 2 + 0.25f) continue;
                double gap = d - (o.Length + v.Length) / 2;
                if (gap < bestGap) { bestGap = gap; leadSpeed = o.Speed; }
            }
            double pd = playerS - v.S;
            if (pd > 0 && MathF.Abs(playerX - v.X) < v.Width / 2 + 0.5f && pd - v.Length / 2 - 1 < bestGap)
            {
                bestGap = pd - v.Length / 2 - 1;
                leadSpeed = 0;
            }
            if (bestGap < 1.5 && leadSpeed < v.Speed) v.Speed = leadSpeed * 0.9f;   // emergency stop, never drive through
            if (bestGap < v.Speed * 0.9 + 5) want = MathF.Min(want, bestGap < 3 ? leadSpeed * 0.7f : leadSpeed);
            v.Braking = want < v.Speed - 1;
            float rate = want < v.Speed ? 9 : 3;
            v.Speed += Math.Clamp(want - v.Speed, -rate * dt, rate * dt);
            v.S += v.Speed * dt;
            v.Spin = (v.Spin + v.Speed / 0.33f * dt) % (MathF.Tau * 100);
        }

        // stream: drop what left the window, refill ahead (or behind when the rider is slow)
        double ahead = Ahead(g.ViewDistance);
        Vehicles.RemoveAll(v => v.S - playerS < -Behind - 20 || v.S - playerS > ahead + 80);
        int target = TargetCount(g);
        if (Vehicles.Count > target)
        {
            int idx = Vehicles.FindIndex(v => v.S - playerS > ahead * 0.8 || v.S - playerS < -60);
            if (idx >= 0) Vehicles.RemoveAt(idx);
        }
        for (int i = 0; i < 3 && Vehicles.Count < target; i++)
        {
            bool fromBehind = _r.NextDouble() < 0.12;
            double s = fromBehind ? playerS - Rand(70, (float)Behind) : playerS + Rand((float)ahead * 0.45f, (float)ahead);
            TrySpawn(playerS, s);
        }
    }

    /// <summary>Clears a safety bubble (used after a crash).</summary>
    public void ClearAround(double s) => Vehicles.RemoveAll(v => v.S - s > -35 && v.S - s < 30);

    public void Draw(double playerS, int viewDistance, bool shadowPass)
    {
        foreach (var v in Vehicles)
        {
            float rel = (float)(v.S - playerS);
            if (rel < -30 || rel > viewDistance) continue;
            if (shadowPass && (rel > 75 || rel < -20)) continue;
            bool detail = rel < 260;
            bool blinkOn = v.Signal != 0 && (v.Blink % 0.4f) < 0.24f;
            var place = Highway.Place(v.X, v.S);
            if (v.IsBike)
            {
                Gfx.Push(System.Numerics.Matrix4x4.CreateRotationZ(-v.Lean) * place);
                BikeModel.Draw(v.Bike!, v.Color, v.Spin, 0, v.Braking, rel < 90);
                if (rel < 200) RiderModel.Draw(RiderPose.For(v.Bike!, Stunt.None), v.Color, v.Helmet);
                for (int s = -1; s <= 1; s += 2)
                {
                    bool on = v.Signal == s && blinkOn;
                    if (!on && !detail) continue;
                    Gfx.Box(new(s * 0.27f, 0.72f, v.Length / 2 - 0.2f), new(on ? 0.15f : 0.06f, on ? 0.12f : 0.05f, 0.06f),
                        on ? new Color(255, 176, 20, 255) : new Color(150, 92, 30, 255), on ? 1 : 0);
                }
            }
            else
            {
                Gfx.Push(System.Numerics.Matrix4x4.CreateRotationY(-v.Lean) * place);
                CarModel.Draw(v.Kind, v.Color, v.Signal, blinkOn, v.Braking, v.Spin, detail);
            }
            Gfx.Pop();
        }
    }
}
