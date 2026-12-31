using System.Numerics;
using CoastRider.Audio;
using CoastRider.Cameras;
using CoastRider.Rendering;
using CoastRider.Settings;
using CoastRider.Traffic;
using CoastRider.UI;
using CoastRider.Vehicles;
using CoastRider.World;
using Raylib_cs;

namespace CoastRider.Core;

public sealed class Game : IDisposable
{
    public GraphicsSettings Graphics;
    public readonly PlayerBike Player = new();
    public readonly ScoreSystem Score;
    public readonly CameraRig Cameras = new();
    public readonly TrafficSystem Traffic = new();
    public MenuScreen Menu;
    public float HornTimer;
    public bool Quit;

    private const float RollingStart = 13;   // m/s: start moving so traffic is there to weave through
    private readonly Scenery _scenery = new();
    private readonly Renderer _renderer;
    private readonly Particles _particles = new();
    private readonly SoundSystem _audio;
    private float _time, _saveTimer;
    private Quality _lastDensity;
    private bool _riddenBikeLocked;

    public Game()
    {
        Graphics = GraphicsSettings.Load();
        Gfx.Init();
        _renderer = new Renderer();
        _audio = new SoundSystem();
        Score = new ScoreSystem(SaveData.Load());
        Score.NearMiss += _audio.Whoosh;
        Score.Unlocked += b =>
        {
            _audio.Chime();
            Score.Popup($"UNLOCKED: {b.Name}!  Press G", Color.Magenta);
        };
        int saved = Math.Clamp(Score.Save.SelectedBike, 0, BikeCatalog.All.Count - 1);
        Player.SetBike(BikeCatalog.All[Score.IsUnlocked(BikeCatalog.All[saved]) ? saved : 0]);
        Player.Speed = RollingStart;
        ApplyFrameCap();
        _lastDensity = Graphics.TrafficDensity;
        Traffic.Reset(Player.S, Graphics);
    }

    public void ApplyFrameCap()
        => Raylib.SetTargetFPS(Graphics.FrameCap switch { FpsCap.Fps30 => 30, FpsCap.Fps60 => 60, _ => 0 });

    public void OpenMenu(MenuScreen m) => Menu = m;
    public void CloseMenu() => Menu = MenuScreen.None;
    private void Toggle(MenuScreen m) => Menu = Menu == m ? MenuScreen.None : m;

    public void SelectBike(int index)
    {
        var b = BikeCatalog.All[index];
        if (!Score.IsUnlocked(b) && !Score.TestMode) return;
        Player.SetBike(b);
        _riddenBikeLocked = !Score.IsUnlocked(b);
        if (!_riddenBikeLocked) { Score.Save.SelectedBike = index; Score.Save.Save(); }
    }

    public void ToggleTestMode()
    {
        Score.TestMode = !Score.TestMode;
        // leaving test mode: drop the run so test points can't be banked, and get off locked bikes
        if (!Score.TestMode)
        {
            Score.Reset();
            if (_riddenBikeLocked || !Score.IsUnlocked(Player.Spec)) { Player.SetBike(BikeCatalog.All[0]); _riddenBikeLocked = false; }
        }
    }

    public void Restart()
    {
        Score.Save.Save();
        Score.Reset();
        Player.S = 0;
        Player.X = Highway.LaneCenter(2);
        Player.Recover();
        Player.Speed = RollingStart;
        Cameras.Snap();
        Traffic.Reset(Player.S, Graphics);
    }

    public void Update(float dt)
    {
        dt = MathF.Min(dt, 0.1f);   // a stall (window drag) must not teleport anything
        HandleHotkeys();

        bool paused = Menu != MenuScreen.None;
        if (_lastDensity != Graphics.TrafficDensity)
        {
            _lastDensity = Graphics.TrafficDensity;
            Traffic.Reset(Player.S, Graphics);
        }

        var input = new RideInput
        {
            Throttle = Raylib.IsKeyDown(KeyboardKey.W),
            Brake = Raylib.IsKeyDown(KeyboardKey.S),
            Left = Raylib.IsKeyDown(KeyboardKey.A),
            Right = Raylib.IsKeyDown(KeyboardKey.D),
            Space = Raylib.IsKeyDown(KeyboardKey.Space),
        };

        if (!paused)
        {
            _time += dt;
            HornTimer = MathF.Max(0, HornTimer - dt);
            // sub-step so physics and collisions behave the same at 30 FPS and uncapped
            int steps = Math.Max(1, (int)MathF.Ceiling(dt * 120));
            float h = dt / steps;
            for (int i = 0; i < steps; i++) Step(h, input);

            if ((_saveTimer += dt) > 15)
            {
                _saveTimer = 0;
                Score.Save.LongestRunKm = Math.Max(Score.Save.LongestRunKm, Player.S / 1000);
                Score.Save.Save();
            }
        }

        Highway.Origin = Player.S;   // floating origin
        _scenery.Stream(Player.S, Graphics.ViewDistance);
        Cameras.Update(dt, Player, Graphics.Smoothing, _time);
        _audio.Update(Player.Spec, Player.SpeedKmh, input.Throttle && !paused, paused || Player.Crashed);
        _particles.Update(dt, Player, Player.Transform(), paused);
    }

    private void Step(float dt, RideInput input)
    {
        bool wasCrashed = Player.Crashed;
        Highway.Origin = Player.S;
        Player.Update(dt, input, Graphics.Smoothing);
        Traffic.Update(dt, Player.S, Player.X, Graphics);
        if (!Player.Crashed) Collide();
        else StopWreckAtVehicles();
        if (Player.Crashed && !wasCrashed)
        {
            Score.Crash();
            _audio.Crash();
        }
        Score.Update(dt, Player, Traffic);
        if (Player.ReadyToRecover)
        {
            Traffic.ClearAround(Player.S);
            Player.Recover();
        }
    }

    private void Collide()
    {
        foreach (var v in Traffic.Vehicles)
        {
            double ds = v.S - Player.S;
            float dx = v.X - Player.X;
            float overlapX = (v.Width / 2 + Player.HalfWidth) - MathF.Abs(dx);
            double overlapS = (v.Length / 2 + Player.HalfLength - 0.15) - Math.Abs(ds);
            if (overlapX <= 0 || overlapS <= 0) continue;

            if (Player.Invulnerable > 0) continue;
            float closing = MathF.Abs(Player.Speed - v.Speed);
            bool sideTouch = overlapX < 0.3f && overlapS > 0.5;
            bool gentle = sideTouch ? MathF.Abs(Player.LateralSpeed) < 4.5f : closing < 4;
            if (!gentle) { Player.Crash(); return; }

            // light bump: push apart and lose some speed
            if (sideTouch)
            {
                Player.X -= MathF.Sign(dx) * (overlapX + 0.05f);
                Player.LateralSpeed = -MathF.Sign(dx) * 1.5f;
                Player.Speed *= 0.995f;
            }
            else if (ds > 0)
            {
                Player.S -= overlapS;
                Player.Speed = MathF.Min(Player.Speed, v.Speed * 0.9f);
            }
            else v.Speed = MathF.Min(v.Speed, Player.Speed * 0.9f);
        }
    }

    /// <summary>A sliding wreck must not pass through the vehicle it hit.</summary>
    private void StopWreckAtVehicles()
    {
        foreach (var v in Traffic.Vehicles)
        {
            double ds = v.S - Player.S;
            if (ds > 0 && ds < v.Length / 2 + 2.5 && MathF.Abs(v.X - Player.X) < v.Width / 2 + 0.6f)
                Player.Speed = MathF.Min(Player.Speed, v.Speed * 0.5f);
        }
    }

    private void HandleHotkeys()
    {
        bool Pressed(KeyboardKey k) => Raylib.IsKeyPressed(k);

        if (Pressed(KeyboardKey.Escape)) Menu = Menu == MenuScreen.None ? MenuScreen.Pause : MenuScreen.None;
        if (Pressed(KeyboardKey.P)) Toggle(MenuScreen.Pause);
        if (Pressed(KeyboardKey.G)) Toggle(MenuScreen.Garage);
        if (Pressed(KeyboardKey.O) || Pressed(KeyboardKey.F1)) Toggle(MenuScreen.Settings);
        if (Pressed(KeyboardKey.C)) Cameras.Cycle();
        if (Pressed(KeyboardKey.F2)) Cameras.Mode = ViewMode.FirstPerson;
        if (Pressed(KeyboardKey.F3)) Cameras.Mode = ViewMode.CloseChase;
        if (Pressed(KeyboardKey.F4)) Cameras.Mode = ViewMode.FarChase;
        if (Pressed(KeyboardKey.F9)) ToggleTestMode();
        if (Pressed(KeyboardKey.R)) { Restart(); CloseMenu(); }

        if (Menu != MenuScreen.None) return;
        // top-row number keys only (not the numpad)
        if (Pressed(KeyboardKey.One)) Player.ToggleStunt(Stunt.SideSit);
        if (Pressed(KeyboardKey.Two)) Player.ToggleStunt(Stunt.NoHands);
        if (Pressed(KeyboardKey.Three)) Player.ToggleStunt(Stunt.Standing);
        if (Pressed(KeyboardKey.Four)) Player.ToggleStunt(Stunt.Superman);
        if (Pressed(KeyboardKey.H))
        {
            _audio.Horn();
            HornTimer = 0.6f;
        }
    }

    public void Draw()
    {
        double s = Player.S;
        int view = Graphics.ViewDistance;
        float scroll = (float)(s % 1000.0);

        Raylib.BeginDrawing();
        // speed fraction of the bike's own top speed drives the motion blur (0 when parked, 1 at top speed)
        float topMs = Player.Spec.TopSpeedKmh / 3.6f;
        float blur = topMs > 0 ? Player.Speed / topMs : 0f;
        _renderer.Render(Graphics, Cameras.Camera, _time, scroll, blur,
            drawShadowCasters: () =>
            {
                _scenery.DrawProps(s, view, _time, true);
                Traffic.Draw(s, view, true);
                DrawPlayer(false);
            },
            drawWorld: () =>
            {
                _scenery.DrawGround(s, view, _time);
                Terrain.Draw(s, view);
                _particles.Draw();
                _scenery.DrawProps(s, view, _time, false);
                Traffic.Draw(s, view, false);
                DrawPlayer(Cameras.HideHead);
            });

        Raylib.BeginMode2D(Ui.Camera);
        if (Menu is MenuScreen.None or MenuScreen.Pause) Hud.Draw(this);
        Menus.Draw(this);
        Raylib.EndMode2D();
        Raylib.EndDrawing();
    }

    private void DrawPlayer(bool firstPerson)
    {
        // blink while invulnerable after a crash
        if (Player.Invulnerable > 0 && !Player.Crashed && (_time % 0.24f) < 0.09f && !firstPerson) return;
        var spec = Player.Spec;
        var jacket = new Color(232, 74, 60, 255);
        var helmet = new Color(250, 196, 40, 255);

        Gfx.Push(Player.Transform());
        BikeModel.Draw(spec, spec.Body, Player.WheelSpin, Player.LateralSpeed / spec.Steering, Player.Braking);
        if (!Player.Crashed) RiderModel.Draw(Player.Pose, jacket, helmet, firstPerson);
        Gfx.Pop();

        if (Player.Crashed)
        {
            // rider thrown clear, tumbling then sliding to a stop
            float t = MathF.Min(Player.CrashTime, 1.2f);
            float height = MathF.Max(0.15f, 0.9f + 2.2f * t - 3.6f * t * t);
            var pose = RiderPose.For(spec, Stunt.Standing);
            var pivot = BikeModel.P(0, pose.Hip.Y, pose.Hip.Z);
            Gfx.Push(Matrix4x4.CreateTranslation(-pivot)
                     * Matrix4x4.CreateRotationX(t < 0.95f ? -t * 8.3f : -MathF.PI / 2)
                     * Matrix4x4.CreateTranslation(Highway.ToRender(Player.X + 0.9f, Player.S + 1.5 + t * 3, height)));
            RiderModel.Draw(pose, jacket, helmet);
            Gfx.Pop();
        }
    }

    public void Dispose()
    {
        Score.Save.LongestRunKm = Math.Max(Score.Save.LongestRunKm, Player.S / 1000);
        Score.Save.Save();
        _audio.Dispose();
    }
}
