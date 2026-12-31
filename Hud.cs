using CoastRider.Cameras;
using CoastRider.Core;
using CoastRider.Vehicles;
using Raylib_cs;

namespace CoastRider.UI;

public static class Hud
{
    public static void Draw(Game g)
    {
        var p = g.Player;
        var score = g.Score;
        float w = Ui.Width;

        // points
        Ui.Box(16, 16, 320, 134, Ui.Panel);
        Ui.Text("POINTS", 30, 24, 14, Ui.Dim);
        Ui.Text($"{score.Points:N0}", 30, 40, 40, Color.RayWhite);
        Ui.Text($"BEST {score.Save.BestPoints:N0}", 30, 84, 18, Ui.Accent);
        var next = BikeCatalog.All.FirstOrDefault(b => !score.IsUnlocked(b));
        if (next != null)
        {
            float prev = BikeCatalog.All.Where(score.IsUnlocked).Max(b => b.UnlockPoints);
            float t = Math.Clamp((score.Save.BestPoints - prev) / (next.UnlockPoints - prev), 0, 1);
            Ui.Box(30, 108, 272, 7, new Color(50, 58, 90, 255));
            if (t > 0.01f) Ui.Box(30, 108, 272 * t, 7, Ui.Accent);
            Ui.Text($"Next: {next.Name} @ {next.UnlockPoints:N0}", 30, 124, 14, Color.RayWhite);
        }
        else Ui.Text("All 8 bikes unlocked!", 30, 124, 14, Color.Gold);
        if (score.TestMode) Ui.Text("TEST MODE - best/unlocks frozen (F9)", 22, 156, 16, Color.Magenta);

        // distance
        Ui.Box(w / 2 - 110, 16, 220, 62, Ui.Panel);
        Ui.Center($"{p.S / 1000.0:0.000} km", w / 2, 24, 30, Color.RayWhite);
        Ui.Center($"Coast Highway  |  marker {(long)(p.S / 1000)}", w / 2, 57, 12, Ui.Dim);

        // camera + menu buttons
        string[] cams = { "1st", "Close", "Far" };
        for (int i = 0; i < 3; i++)
            if (Ui.Button(cams[i], w - 250 + i * 78, 16, 74, 30, g.Cameras.Mode == (ViewMode)i, size: 16))
                g.Cameras.Mode = (ViewMode)i;
        if (Ui.Button("Garage [G]", w - 250, 52, 113, 30, size: 16)) g.OpenMenu(MenuScreen.Garage);
        if (Ui.Button("Settings [O]", w - 133, 52, 117, 30, size: 16)) g.OpenMenu(MenuScreen.Settings);
        Ui.Right($"{Raylib.GetFPS()} FPS", w - 18, 90, 14, Ui.Dim);

        // speed
        float sx = w - 250, sy = 720 - 138;
        Ui.Box(sx, sy, 234, 122, Ui.Panel);
        Ui.Right($"{p.SpeedKmh:0}", sx + 160, sy + 10, 62, Color.RayWhite);
        Ui.Text("km/h", sx + 170, sy + 46, 20, Ui.Dim);
        Ui.Text(p.Spec.Name, sx + 14, sy + 76, 16, Ui.Accent);
        Ui.Box(sx + 14, sy + 100, 206, 8, new Color(50, 58, 90, 255));
        float s01 = Math.Clamp(p.SpeedKmh / p.Spec.TopSpeedKmh, 0, 1);
        if (s01 > 0.02f) Ui.Box(sx + 14, sy + 100, 206 * s01, 8, s01 > 0.9f ? Color.Red : Color.SkyBlue);

        // stunt strip
        string[] stunts = { "1 Side Sit", "2 No Hands", "3 Stand", "4 Superman" };
        for (int i = 0; i < 4; i++)
        {
            float x = 16 + i * 112;
            if (Ui.Button(stunts[i], x, 672, 108, 32, p.Stunt == (Stunt)(i + 1), size: 16)) p.ToggleStunt((Stunt)(i + 1));
        }
        Ui.Text("W/S throttle/brake  A/D lean  SPACE wheelie  SPACE+S stoppie  H horn  C camera  P pause  R restart", 16, 652, 12, Color.RayWhite);

        // balance meter while on one wheel
        if (p.Wheelie || p.Stoppie)
        {
            float deg = MathF.Abs(p.Pitch) / PlayerBike.Deg;
            float bx = w / 2 - 130, by = 600;
            Ui.Box(bx - 8, by - 26, 276, 50, Ui.Panel);
            Ui.Text(p.Wheelie ? $"WHEELIE {deg:0}°  (W = higher, over 66 = loop out)" : $"STOPPIE {deg:0}°", bx, by - 20, 12, Color.RayWhite);
            Ui.Box(bx, by, 260, 12, new Color(50, 58, 90, 255));
            Raylib.DrawRectangle((int)(bx + 260 * 46 / 70f), (int)by, (int)(260 * 20 / 70f), 12,
                p.Wheelie ? new Color(255, 190, 40, 170) : new Color(0, 0, 0, 0));
            Raylib.DrawRectangle((int)(bx + 260 * Math.Clamp(deg / 70f, 0, 1)) - 3, (int)by - 3, 6, 18, Color.White);
        }

        // live activity, combo, popups
        if (score.Activity.Length > 0) Ui.Center(score.Activity, w / 2, 100, 24, Color.Lime);
        if (score.Combo > 1) Ui.Center($"COMBO x{score.Combo}  ({score.Multiplier:0.00}x points)", w / 2, 130, 18, Color.Gold);
        float y = 170;
        foreach (var pop in score.Popups)
        {
            var c = pop.Color;
            c.A = (byte)(255 * Math.Clamp(2.2f - pop.Age * 1.25f, 0, 1));
            Ui.Center(pop.Text, w / 2, y - pop.Age * 14, 22, c);
            y += 26;
        }

        if (g.HornTimer > 0)
        {
            Ui.Center("BEEP BEEP!", w / 2 + 170, 430 - (0.6f - g.HornTimer) * 40, 30, Color.Yellow);
            for (int i = 0; i < 3; i++)
            {
                float r = 24 + (0.6f - g.HornTimer) * 160 + i * 16;
                Raylib.DrawRing(new System.Numerics.Vector2(w / 2 + 170, 446), r, r + 3, -35, 35, 12, new Color(255, 230, 80, (int)(g.HornTimer * 400)));
                Raylib.DrawRing(new System.Numerics.Vector2(w / 2 + 170, 446), r, r + 3, 145, 215, 12, new Color(255, 230, 80, (int)(g.HornTimer * 400)));
            }
        }
        if (p.Crashed) Ui.Center("WIPEOUT!  Getting you back on the road...", w / 2, 340, 30, Color.RayWhite);
        else if (p.Speed < 0.5f) Ui.Center("Hold W to ride", w / 2, 240, 30, Color.RayWhite);
    }
}
