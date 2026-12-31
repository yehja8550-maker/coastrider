using System.Numerics;
using CoastRider.Rendering;
using Raylib_cs;

namespace CoastRider.Vehicles;

/// <summary>Procedural bike visuals. Swap any Draw* method for a loaded .glb model if you like.</summary>
public static class BikeModel
{
    /// <summary>Bike-local point: x = right, y = up, f = forward.</summary>
    public static Vector3 P(float x, float y, float f) => new(x, y, -f);

    private static readonly Color Black = new(28, 28, 32, 255);
    private static readonly Color Chrome = new(206, 210, 220, 255);
    private static readonly Color Engine = new(92, 94, 104, 255);
    private static readonly Color Head = new(255, 244, 205, 255);
    private static readonly Color Tail = new(255, 40, 40, 255);

    private static void Box(float x, float y, float f, float w, float h, float l, Color c, float tilt = 0, float glow = 0)
        => Gfx.Box(P(x, y, f), new Vector3(w, h, l), 0, tilt, 0, c, glow);

    /// <summary>Bodywork: a rounded superellipsoid filling the same extents a Box would.</summary>
    private static void Body(float x, float y, float f, float w, float h, float l, Color c, float tilt = 0, float round = 0.3f)
        => Gfx.Sculpted(P(x, y, f), new Vector3(w, h, l), 0, tilt, 0, c, round);

    private static void Mirror(Action<float> draw) { draw(-1); draw(1); }

    /// <summary>
    /// Steering rig: the front wheel, fork and handlebar all turn about the steering axis by the same angle.
    /// Riders use the same matrix for their hands, so grips stay in their hands. Model space.
    /// </summary>
    public static Matrix4x4 SteerMatrix(BikeSpec b, float steer)
    {
        var pivot = P(0, b.WheelRadius, b.Wheelbase / 2);
        return Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateRotationY(-steer * 0.12f) * Matrix4x4.CreateTranslation(pivot);
    }

    public static void Draw(BikeSpec b, Color body, float spin, float steer, bool braking, bool details = true)
    {
        float half = b.Wheelbase / 2, r = b.WheelRadius;
        bool solid = b.Style is BikeStyle.ClassicScooter or BikeStyle.Cruiser;
        var rim = b.Style switch
        {
            BikeStyle.Superbike => b.Name.StartsWith("BMW") ? new Color(40, 40, 46, 255) : Chrome,
            BikeStyle.Sport => b.Trim,
            _ => Chrome,
        };

        // wheels (front wheel follows the handlebars a little)
        Gfx.Wheel(P(0, r, -half), r, b.TireWidth * 1.1f, spin, rim, solid);
        var steerRig = SteerMatrix(b, steer);
        Gfx.Push(steerRig);
        Gfx.Wheel(P(0, r, half), r, b.TireWidth * 0.85f, spin, rim, solid);
        // forks, front fender
        bool scooter = b.Style is BikeStyle.ClassicScooter or BikeStyle.ModernScooter;
        float forkW = b.TireWidth * 0.75f;
        var fork = b.Style == BikeStyle.Superbike || b.Style == BikeStyle.Sport ? new Color(214, 170, 60, 255) : Chrome;
        if (!scooter)
            Mirror(s => Gfx.Rod(P(s * forkW, r, half), P(s * forkW, b.BarY - 0.06f, b.BarF + 0.05f), 0.032f, fork));
        else
            Gfx.Rod(P(forkW, r, half), P(0.04f, b.BarY - 0.2f, b.BarF + 0.1f), 0.04f, Engine);
        float fw = b.Style == BikeStyle.Cruiser ? b.TireWidth * 1.25f : b.TireWidth * 1.3f;
        Body(0, r * 2 + 0.03f, half, fw, 0.05f, r * 1.1f, body);
        Body(0, r * 1.8f, half + r * 0.72f, fw, 0.05f, r * 0.55f, body, -0.55f);
        Body(0, r * 1.8f, half - r * 0.72f, fw, 0.05f, r * 0.55f, body, 0.55f);
        Gfx.Pop();

        // handlebars + grips + mirrors: they are part of the steering rig, so they turn with the front wheel
        Gfx.Push(steerRig);
        var bar = P(0, b.BarY, b.BarF);
        Mirror(s =>
        {
            var grip = P(s * b.BarHalfWidth, b.BarY, b.BarF - 0.04f);
            Gfx.Rod(bar, grip, 0.022f, Chrome);
            Gfx.Rod(P(s * (b.BarHalfWidth - 0.1f), b.BarY, b.BarF - 0.03f), P(s * (b.BarHalfWidth + 0.05f), b.BarY, b.BarF - 0.045f), 0.032f, Black);
            Gfx.Rod(grip, P(s * (b.BarHalfWidth + 0.02f), b.BarY + 0.16f, b.BarF + 0.04f), 0.012f, Black);
            Box(s * (b.BarHalfWidth + 0.03f), b.BarY + 0.18f, b.BarF + 0.04f, 0.11f, 0.065f, 0.035f, b.Style == BikeStyle.ClassicScooter ? Chrome : body);
        });
        Box(0, b.BarY + 0.02f, b.BarF - 0.02f, 0.13f, 0.04f, 0.1f, Black);
        Box(0, b.BarY + 0.045f, b.BarF - 0.02f, 0.09f, 0.012f, 0.06f, new Color(90, 220, 255, 255), 0, 1);
        Gfx.Pop();

        float tailF = -half - 0.08f, tailY;
        switch (b.Style)
        {
            case BikeStyle.ClassicScooter:
            {
                // Vespa: round side cowls, flat floorboard, tall curved leg shield, round headlamp
                Mirror(s => Gfx.Ball(P(s * 0.17f, 0.50f, -0.45f), new Vector3(0.14f, 0.23f, 0.40f), body));
                Body(0, 0.50f, -0.40f, 0.30f, 0.38f, 0.56f, body);
                Body(0, 0.27f, 0.12f, 0.40f, 0.08f, 0.60f, body);
                Box(0, 0.32f, 0.12f, 0.30f, 0.02f, 0.52f, Black);
                Body(0, 0.62f, 0.45f, 0.46f, 0.70f, 0.07f, body, 0.2f);
                Box(0, 0.62f, 0.50f, 0.07f, 0.68f, 0.05f, b.Trim, 0.2f);
                Gfx.Ball(P(0, 1.02f, 0.40f), new Vector3(0.13f, 0.12f, 0.15f), body);
                Gfx.Ball(P(0, 1.02f, 0.53f), 0.07f, Head, 1);
                Body(0, b.SeatY - 0.07f, b.SeatF - 0.02f, 0.25f, 0.11f, 0.66f, new Color(90, 56, 40, 255));
                Box(0, 0.74f, -0.72f, 0.26f, 0.05f, 0.1f, Chrome);
                tailY = 0.58f;
                break;
            }
            case BikeStyle.ModernScooter:
            {
                Body(0, 0.54f, -0.40f, 0.36f, 0.34f, 0.72f, body, 0.08f);
                Box(0, 0.42f, -0.50f, 0.39f, 0.12f, 0.6f, b.Trim);
                Body(0, 0.70f, -0.62f, 0.28f, 0.16f, 0.42f, body, 0.25f);
                Box(0, 0.28f, 0.14f, 0.38f, 0.11f, 0.58f, b.Trim);
                Body(0, 0.68f, 0.48f, 0.40f, 0.62f, 0.14f, body, 0.28f);
                Body(0, 1.00f, 0.42f, 0.30f, 0.18f, 0.2f, body);
                Box(0, 0.99f, 0.53f, 0.20f, 0.07f, 0.03f, Head, 0, 1);
                Box(0, 1.19f, 0.43f, 0.26f, 0.2f, 0.02f, new Color(90, 130, 160, 255), 0.35f);
                Box(0, b.SeatY - 0.07f, b.SeatF, 0.26f, 0.12f, 0.70f, Black);
                tailY = 0.72f;
                break;
            }
            case BikeStyle.Commuter:
            {
                Mirror(s => Gfx.Rod(P(s * 0.09f, r, -half), P(s * 0.07f, 0.45f, -0.05f), 0.03f, Black));
                Box(0, 0.40f, 0.04f, 0.24f, 0.24f, 0.34f, Engine);
                for (int i = 0; i < 4; i++) Box(0, 0.45f + i * 0.04f, 0.17f, 0.22f, 0.014f, 0.18f, Chrome);
                Gfx.Rod(P(0, 0.5f, 0.2f), P(0, b.BarY - 0.12f, b.BarF), 0.04f, Black);
                Body(0, b.SeatY - 0.02f, 0.08f, 0.26f, 0.20f, 0.42f, body, -0.08f);
                Box(0, b.SeatY - 0.02f, 0.08f, 0.27f, 0.04f, 0.36f, b.Trim, -0.08f);
                Box(0, b.SeatY - 0.07f, -0.30f, 0.20f, 0.09f, 0.62f, Black);
                Body(0, b.SeatY - 0.19f, -0.34f, 0.22f, 0.18f, 0.34f, body);
                Body(0, b.SeatY - 0.08f, -0.64f, 0.18f, 0.12f, 0.2f, body, 0.2f);
                Body(0, b.BarY - 0.09f, b.BarF + 0.14f, 0.22f, 0.2f, 0.16f, body);
                Box(0, b.BarY - 0.09f, b.BarF + 0.23f, 0.13f, 0.11f, 0.02f, Head, 0, 1);
                Gfx.Rod(P(0.15f, 0.36f, 0.08f), P(0.16f, 0.36f, -half - 0.02f), 0.042f, Chrome);
                Box(0, b.SeatY - 0.02f, -half - 0.02f, 0.24f, 0.025f, 0.16f, Chrome); // carrier rack
                tailY = b.SeatY - 0.08f;
                break;
            }
            case BikeStyle.Sport:
            case BikeStyle.Superbike:
            {
                float big = b.Style == BikeStyle.Superbike ? 1.12f : 1f;
                Mirror(s => Gfx.Rod(P(s * 0.1f, r, -half), P(s * 0.1f, 0.48f, -0.1f), 0.04f, Black));
                Box(0, 0.45f, 0.02f, 0.28f * big, 0.30f, 0.46f, Engine);
                Mirror(s =>
                {
                    Body(s * 0.155f * big, 0.56f, 0.20f, 0.04f, 0.38f, 0.56f, body, -0.38f);
                    Box(s * 0.17f * big, 0.45f, 0.12f, 0.02f, 0.09f, 0.5f, b.Trim, -0.38f);
                });
                Box(0, 0.30f, 0.12f, 0.24f, 0.10f, 0.46f, b.Trim, -0.1f);
                Body(0, b.SeatY - 0.01f, 0.05f, 0.27f * big, 0.22f, 0.40f, body, -0.12f);
                Box(0, b.SeatY - 0.07f, b.SeatF, 0.21f, 0.08f, 0.40f, Black);
                Body(0, b.SeatY + 0.02f, -0.58f, 0.19f, 0.15f, 0.40f, body, 0.32f);
                Box(0, b.SeatY + 0.08f, -0.70f, 0.20f, 0.03f, 0.2f, b.Trim, 0.32f);
                // nose cone, screen, winglets
                Body(0, b.BarY - 0.10f, b.BarF + 0.16f, 0.30f * big, 0.30f, 0.26f, body, -0.2f);
                Box(0, b.BarY + 0.09f, b.BarF + 0.15f, 0.22f, 0.17f, 0.02f, new Color(50, 70, 96, 255), 0.75f);
                Mirror(s => Box(s * 0.08f, b.BarY - 0.08f, b.BarF + 0.30f, 0.09f, 0.05f, 0.02f, Head, 0, 1));
                if (b.Style == BikeStyle.Superbike)
                {
                    Mirror(s => Box(s * 0.25f, b.BarY - 0.2f, b.BarF + 0.14f, 0.15f, 0.025f, 0.14f, b.Trim));
                    if (b.Name.StartsWith("BMW"))   // M colours
                    {
                        Color[] m = { new(0, 150, 220, 255), new(30, 40, 120, 255), new(220, 30, 40, 255) };
                        for (int i = 0; i < 3; i++)
                            Box(0, b.SeatY + 0.102f, 0.13f - i * 0.07f, 0.29f, 0.012f, 0.05f, m[i], -0.12f);
                    }
                }
                Gfx.Rod(P(0.16f, 0.32f, -0.05f), P(0.19f, 0.52f * big, -half - 0.05f), 0.055f * big, b.Style == BikeStyle.Superbike ? Engine : Black);
                tailY = b.SeatY + 0.07f;
                tailF = -0.80f;
                break;
            }
            default: // Cruiser: big V-twin, teardrop tank, deep fenders, twin pipes
            {
                Mirror(s => Gfx.Rod(P(s * 0.15f, r, -half), P(s * 0.12f, 0.45f, -0.2f), 0.04f, Black));
                Box(0, 0.40f, 0.08f, 0.30f, 0.24f, 0.52f, Chrome);
                Gfx.Rod(P(0, 0.45f, 0.08f), P(0, 0.74f, 0.28f), 0.11f, Engine);
                Gfx.Rod(P(0, 0.45f, 0.08f), P(0, 0.72f, -0.12f), 0.11f, Engine);
                Gfx.Rod(P(0.1f, 0.5f, 0.08f), P(0.22f, 0.5f, 0.08f), 0.13f, Chrome);
                Gfx.Ball(P(0, 0.76f, 0.14f), new Vector3(0.20f, 0.14f, 0.40f), body);
                Box(0, 0.895f, 0.14f, 0.06f, 0.02f, 0.34f, Chrome);
                Body(0, b.SeatY - 0.04f, b.SeatF, 0.34f, 0.09f, 0.52f, new Color(46, 34, 30, 255));
                Body(0, r * 2 + 0.05f, -half, b.TireWidth * 1.15f, 0.08f, 0.45f, body);
                Body(0, r * 1.75f, -half - r * 0.78f, b.TireWidth * 1.15f, 0.07f, 0.3f, body, 0.7f);
                Body(0, r * 1.95f, -half + r * 0.65f, b.TireWidth * 1.1f, 0.07f, 0.3f, body, -0.35f);
                Gfx.Rod(P(0.19f, 0.34f, 0.25f), P(0.21f, 0.30f, -half - 0.22f), 0.055f, Chrome);
                Gfx.Rod(P(0.20f, 0.47f, 0.05f), P(0.23f, 0.43f, -half - 0.18f), 0.055f, Chrome);
                Gfx.Ball(P(0, 0.93f, b.BarF + 0.24f), new Vector3(0.13f, 0.13f, 0.13f), Chrome);
                Gfx.Ball(P(0, 0.93f, b.BarF + 0.34f), 0.085f, Head, 1);
                Mirror(s => Box(s * 0.25f, b.PegY - 0.04f, b.PegF, 0.16f, 0.03f, 0.26f, Chrome));
                tailY = r * 2 + 0.02f;
                tailF = -half - r * 0.9f;
                break;
            }
        }

        // tail light, indicators, number plate, pegs
        Box(0, tailY, tailF, 0.12f, 0.07f, 0.04f, braking ? Tail : new Color(150, 26, 30, 255), 0, braking ? 1 : 0.55f);
        if (!details) return;
        Mirror(s => Box(s * 0.13f, tailY - 0.06f, tailF + 0.02f, 0.05f, 0.04f, 0.04f, new Color(240, 140, 30, 255)));
        Box(0, tailY - 0.16f, tailF - 0.01f, 0.18f, 0.11f, 0.015f, new Color(240, 240, 232, 255));
        if (b.Style != BikeStyle.ClassicScooter && b.Style != BikeStyle.ModernScooter)
            Mirror(s => Gfx.Rod(P(s * 0.08f, b.PegY - 0.05f, b.PegF), P(s * 0.25f, b.PegY - 0.05f, b.PegF), 0.022f, Black));
    }
}
