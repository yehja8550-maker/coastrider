using System.Numerics;
using Raylib_cs;

namespace CoastRider.UI;

/// <summary>Minimal immediate-mode widgets in a 720p-tall virtual coordinate space.</summary>
public static class Ui
{
    public static float Scale => Raylib.GetScreenHeight() / 720f;
    public static float Width => Raylib.GetScreenWidth() / Scale;
    public const float Height = 720;

    public static readonly Color Panel = new(14, 18, 34, 205);
    public static readonly Color Accent = new(255, 150, 60, 255);
    public static readonly Color Dim = new(160, 172, 200, 255);

    public static Vector2 Mouse => Raylib.GetMousePosition() / Scale;

    public static Camera2D Camera => new() { Zoom = Scale };

    public static void Box(float x, float y, float w, float h, Color c)
        => Raylib.DrawRectangleRounded(new Rectangle(x, y, w, h), MathF.Min(1, 16 / MathF.Max(1, MathF.Min(w, h))), 6, c);

    public static void Text(string s, float x, float y, int size, Color c)
    {
        Raylib.DrawText(s, (int)x + 2, (int)y + 2, size, new Color(0, 0, 0, c.A * 2 / 3));
        Raylib.DrawText(s, (int)x, (int)y, size, c);
    }

    public static void Center(string s, float cx, float y, int size, Color c)
        => Text(s, cx - Raylib.MeasureText(s, size) / 2f, y, size, c);

    public static void Right(string s, float rx, float y, int size, Color c)
        => Text(s, rx - Raylib.MeasureText(s, size), y, size, c);

    public static bool Hover(float x, float y, float w, float h)
        => Raylib.CheckCollisionPointRec(Mouse, new Rectangle(x, y, w, h));

    public static bool Button(string label, float x, float y, float w, float h, bool active = false, bool enabled = true, int size = 20)
    {
        bool hover = enabled && Hover(x, y, w, h);
        Box(x, y, w, h, active ? Accent : hover ? new Color(70, 82, 130, 240) : new Color(36, 44, 74, 225));
        Center(label, x + w / 2, y + (h - size) / 2 + 1, size, enabled ? Color.RayWhite : new Color(120, 126, 146, 255));
        return hover && Raylib.IsMouseButtonPressed(MouseButton.Left);
    }
}
