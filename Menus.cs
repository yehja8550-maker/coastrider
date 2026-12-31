using CoastRider.Core;
using CoastRider.Settings;
using CoastRider.Vehicles;
using Raylib_cs;

namespace CoastRider.UI;

public enum MenuScreen { None, Pause, Settings, Garage }

public static class Menus
{
    private static string _status = "";

    public static void Draw(Game g)
    {
        switch (g.Menu)
        {
            case MenuScreen.Pause: Pause(g); break;
            case MenuScreen.Settings: Settings(g); break;
            case MenuScreen.Garage: Garage(g); break;
        }
    }

    private static void Pause(Game g)
    {
        float cx = Ui.Width / 2;
        Ui.Box(cx - 170, 180, 340, 330, Ui.Panel);
        Ui.Center("PAUSED", cx, 200, 36, Color.RayWhite);
        if (Ui.Button("Resume [P]", cx - 130, 256, 260, 40)) g.CloseMenu();
        if (Ui.Button("Garage [G]", cx - 130, 304, 260, 40)) g.OpenMenu(MenuScreen.Garage);
        if (Ui.Button("Graphics Settings [O]", cx - 130, 352, 260, 40)) g.OpenMenu(MenuScreen.Settings);
        if (Ui.Button("Restart run [R]", cx - 130, 400, 260, 40)) { g.Restart(); g.CloseMenu(); }
        if (Ui.Button("Quit", cx - 130, 448, 260, 40)) g.Quit = true;
    }

    private static void Settings(Game g)
    {
        // Drawn on the left so the change is visible live on the right.
        var s = g.Graphics;
        Ui.Box(24, 70, 560, 560, Ui.Panel);
        Ui.Text("GRAPHICS SETTINGS", 46, 88, 28, Color.RayWhite);
        float y = 138;

        void Row<T>(string label, string[] names, T[] values, T current, Action<T> set) where T : struct
        {
            Ui.Text(label, 46, y + 8, 18, Ui.Dim);
            float w = 310f / names.Length;
            for (int i = 0; i < names.Length; i++)
                if (Ui.Button(names[i], 250 + i * w, y, w - 6, 34, current.Equals(values[i]), size: 16)) set(values[i]);
            y += 48;
        }

        Quality[] q = { Quality.Low, Quality.Medium, Quality.High };
        string[] qn = { "Low", "Medium", "High" };
        bool[] onOff = { false, true };
        string[] oo = { "Off", "On" };

        Row("Sharpness", qn, q, s.Sharpness, v => s.Sharpness = v);

        Ui.Text("View Distance", 46, y + 8, 18, Ui.Dim);
        if (Ui.Button("-", 250, y, 34, 34)) s.ViewDistance -= 100;
        if (Ui.Button("+", 520, y, 34, 34)) s.ViewDistance += 100;
        const float tx = 296, tw = 140;
        float t = (s.ViewDistance - GraphicsSettings.MinView) / (float)(GraphicsSettings.MaxView - GraphicsSettings.MinView);
        Ui.Box(tx, y + 13, tw, 8, new Color(50, 58, 90, 255));
        Raylib.DrawCircle((int)(tx + tw * t), (int)y + 17, 10, Ui.Accent);
        if (Raylib.IsMouseButtonDown(MouseButton.Left) && Ui.Hover(tx - 8, y, tw + 16, 34))
            s.ViewDistance = (int)MathF.Round((GraphicsSettings.MinView
                + Math.Clamp((Ui.Mouse.X - tx) / tw, 0, 1) * (GraphicsSettings.MaxView - GraphicsSettings.MinView)) / 50) * 50;
        s.ViewDistance = Math.Clamp(s.ViewDistance, GraphicsSettings.MinView, GraphicsSettings.MaxView);
        Ui.Text($"{s.ViewDistance} m", 446, y + 8, 18, Color.RayWhite);
        y += 48;

        Row("Shadows", new[] { "Off", "Low", "High" }, new[] { ShadowQuality.Off, ShadowQuality.Low, ShadowQuality.High }, s.Shadows, v => s.Shadows = v);
        Row("Traffic Density", qn, q, s.TrafficDensity, v => s.TrafficDensity = v);
        Row("Glow", oo, onOff, s.Glow, v => s.Glow = v);
        Row("Smoothing", oo, onOff, s.Smoothing, v => s.Smoothing = v);
        Row("Effects", qn, q, s.Effects, v => s.Effects = v);
        Row("Frame Rate Cap", new[] { "30", "60", "Unlimited" }, new[] { FpsCap.Fps30, FpsCap.Fps60, FpsCap.Unlimited }, s.FrameCap,
            v => { s.FrameCap = v; g.ApplyFrameCap(); });

        if (Ui.Button("Save", 46, 522, 120, 38)) _status = s.Save() ? "Saved." : "Save failed (see console).";
        if (Ui.Button("Load", 174, 522, 120, 38)) { g.Graphics = GraphicsSettings.Load(); g.ApplyFrameCap(); _status = "Loaded."; }
        if (Ui.Button("Defaults", 302, 522, 120, 38)) { g.Graphics = new GraphicsSettings(); g.ApplyFrameCap(); _status = "Defaults restored (not saved)."; }
        if (Ui.Button("Close [O]", 430, 522, 130, 38)) g.CloseMenu();
        Ui.Text(_status, 46, 572, 16, Color.Lime);
        Ui.Text(GraphicsSettings.FilePath, 46, 600, 10, Ui.Dim);
    }

    private static void Garage(Game g)
    {
        float cx = Ui.Width / 2;
        float left = cx - 500;
        Ui.Box(left, 24, 1000, 672, Ui.Panel);
        Ui.Text("GARAGE", left + 24, 40, 32, Color.RayWhite);
        Ui.Text($"Best points: {g.Score.Save.BestPoints:N0}", left + 190, 50, 18, Ui.Accent);
        if (Ui.Button(g.Score.TestMode ? "Test Mode: ON [F9]" : "Test Mode: OFF [F9]", left + 610, 40, 220, 36, g.Score.TestMode, size: 16))
            g.ToggleTestMode();
        if (Ui.Button("Close [G]", left + 846, 40, 130, 36, size: 16)) g.CloseMenu();

        for (int i = 0; i < BikeCatalog.All.Count; i++)
        {
            var b = BikeCatalog.All[i];
            float x = left + 24 + (i % 2) * 482, y = 92 + (i / 2) * 144;
            bool unlocked = g.Score.IsUnlocked(b);
            bool current = g.Player.Spec == b;
            Ui.Box(x, y, 470, 134, current ? new Color(80, 60, 70, 240) : new Color(28, 34, 60, 240));
            Raylib.DrawRectangle((int)x + 14, (int)y + 14, 14, 40, b.Body);
            Raylib.DrawRectangle((int)x + 14, (int)y + 54, 14, 12, b.Trim);
            Ui.Text($"{i + 1}. {b.Name}", x + 40, y + 12, 20, unlocked ? Color.RayWhite : Ui.Dim);
            Ui.Text(b.Engine + (unlocked ? "" : $"  -  LOCKED: {b.UnlockPoints:N0} pts"), x + 40, y + 38, 14, unlocked ? Ui.Dim : Color.Orange);

            void Bar(string label, float v, float by)
            {
                Ui.Text(label, x + 40, by - 3, 12, Ui.Dim);
                Raylib.DrawRectangle((int)x + 120, (int)by, 180, 7, new Color(50, 58, 90, 255));
                Raylib.DrawRectangle((int)x + 120, (int)by, (int)(180 * Math.Clamp(v, 0.06f, 1)), 7, Color.SkyBlue);
            }
            Bar($"{b.TopSpeedKmh:0} km/h", b.TopSpeedKmh / 320, y + 66);
            Bar("Accel", b.Acceleration / 14, y + 82);
            Bar("Brakes", b.Braking / 16, y + 98);
            Bar("Handling", (b.Steering * b.Response - 20) / 76, y + 114);
            Ui.Text($"lean {b.MaxLeanDeg:0}°", x + 320, y + 64, 14, Ui.Dim);

            bool can = unlocked || g.Score.TestMode;
            if (Ui.Button(current ? "RIDING" : can ? (unlocked ? "Ride" : "Test ride") : "Locked",
                    x + 346, y + 88, 110, 34, current, can, 16))
            {
                g.SelectBike(i);
                g.CloseMenu();
            }
        }
    }
}
