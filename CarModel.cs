using System.Numerics;
using CoastRider.Rendering;
using Raylib_cs;

namespace CoastRider.Vehicles;

public enum CarKind { Sedan, Hatchback, Suv, Pickup, Van, Bus }

public static class CarModel
{
    public static (float Width, float Length) Size(CarKind k) => k switch
    {
        CarKind.Hatchback => (1.75f, 3.8f),
        CarKind.Suv => (2.0f, 4.7f),
        CarKind.Pickup => (2.0f, 5.2f),
        CarKind.Van => (2.05f, 5.0f),
        CarKind.Bus => (2.5f, 10.5f),
        _ => (1.85f, 4.5f),
    };

    private static readonly Color Glass = new(46, 66, 92, 255);
    private static readonly Color Dark = new(34, 34, 40, 255);

    /// <param name="signal">-1 = left indicator, +1 = right, 0 = none.</param>
    public static void Draw(CarKind kind, Color body, int signal, bool blinkOn, bool braking, float spin, bool detail)
    {
        var (w, l) = Size(kind);
        float hl = l / 2, hw = w / 2;
        float wr = kind == CarKind.Bus ? 0.48f : kind is CarKind.Suv or CarKind.Pickup ? 0.40f : 0.33f;
        void B(float x, float y, float f, float sx, float sy, float sz, Color c, float glow = 0)
            => Gfx.Box(new Vector3(x, y, -f), new Vector3(sx, sy, sz), c, glow);

        for (int sx = -1; sx <= 1; sx += 2)
            for (int sf = -1; sf <= 1; sf += 2)
            {
                var c = new Vector3(sx * (hw - 0.13f), wr, -sf * (hl - wr - 0.35f));
                if (detail) Gfx.Wheel(c, wr, 0.26f, spin, new Color(190, 192, 200, 255), true);
                else B(c.X, c.Y, -c.Z, 0.26f, wr * 1.8f, wr * 1.8f, Dark);
            }

        float bottom = wr * 0.75f;
        switch (kind)
        {
            case CarKind.Bus:
                B(0, 1.75f, 0, w, 2.6f, l, body);
                B(0, 2.1f, -0.3f, w + 0.04f, 0.9f, l - 1.6f, Glass);
                B(0, 2.0f, hl, w * 0.92f, 1.3f, 0.06f, Glass);
                B(0, 1.25f, 0, w + 0.05f, 0.16f, l + 0.02f, Color.RayWhite);
                B(0, 3.12f, 0, w * 0.8f, 0.18f, l * 0.5f, Color.LightGray);
                break;
            case CarKind.Van:
                B(0, bottom + 0.8f, -0.45f, w, 1.6f, l - 0.9f, body);
                B(0, bottom + 0.45f, hl - 0.45f, w, 0.9f, 0.9f, body);
                B(0, bottom + 1.2f, hl - 0.87f, w * 0.9f, 0.6f, 0.1f, Glass);
                B(0, bottom + 1.2f, 0.9f, w + 0.03f, 0.55f, 1.0f, Glass);
                break;
            case CarKind.Pickup:
                B(0, bottom + 0.35f, 0, w, 0.7f, l, body);
                B(0, bottom + 1.05f, 0.45f, w * 0.94f, 0.72f, 1.8f, body);
                B(0, bottom + 1.1f, 0.45f, w * 0.96f, 0.48f, 1.55f, Glass);
                B(0, bottom + 0.72f, -1.55f, w * 0.82f, 0.06f, 1.9f, Dark);
                for (int s = -1; s <= 1; s += 2) B(s * (hw - 0.08f), bottom + 0.82f, -1.55f, 0.14f, 0.3f, 2.0f, body);
                B(0, bottom + 0.82f, -hl + 0.08f, w, 0.3f, 0.14f, body);
                break;
            default:
                float cabLen = kind == CarKind.Sedan ? l * 0.46f : kind == CarKind.Suv ? l * 0.62f : l * 0.56f;
                float cabF = kind == CarKind.Sedan ? -0.2f : kind == CarKind.Suv ? -0.45f : -0.4f;
                float ch = kind == CarKind.Suv ? 0.7f : 0.56f;
                B(0, bottom + 0.34f, 0, w, 0.62f, l, body);
                B(0, bottom + 0.62f + ch / 2, cabF, w * 0.86f, ch, cabLen * 0.86f, body);
                B(0, bottom + 0.62f + ch * 0.46f, cabF, w * 0.88f, ch * 0.62f, cabLen * 0.82f, Glass);
                B(0, bottom + 0.62f + ch * 0.44f, cabF, w * 0.80f, ch * 0.64f, cabLen, Glass);
                B(0, bottom + 0.62f + ch + 0.02f, cabF, w * 0.88f, 0.07f, cabLen * 0.82f, body);
                if (detail) B(0, bottom + 0.64f, cabF, w * 0.89f, 0.05f, 0.08f, body);
                break;
        }

        // bumpers, lamps, plate
        B(0, bottom + 0.12f, hl, w * 0.98f, 0.2f, 0.12f, Dark);
        B(0, bottom + 0.12f, -hl, w * 0.98f, 0.2f, 0.12f, Dark);
        float ly = bottom + 0.45f;
        var tail = braking ? new Color(255, 36, 36, 255) : new Color(168, 24, 30, 255);
        for (int s = -1; s <= 1; s += 2)
        {
            B(s * (hw - 0.34f), ly, -hl - 0.02f, 0.34f, 0.15f, 0.05f, tail, braking ? 1 : 0.55f);
            B(s * (hw - 0.34f), ly, hl + 0.02f, 0.34f, 0.13f, 0.05f, new Color(255, 244, 210, 255), 0.6f);
        }
        B(0, ly - 0.05f, -hl - 0.03f, 0.5f, 0.14f, 0.03f, new Color(236, 236, 228, 255));

        // turn indicators: amber, big and bright so they can be read from far away
        if (detail)
            for (int s = -1; s <= 1; s += 2)
            {
                bool on = signal == s && blinkOn;
                var amber = on ? new Color(255, 176, 20, 255) : new Color(150, 92, 30, 255);
                float glow = on ? 1 : 0;
                float size = on ? 1.25f : 1f;
                B(s * (hw - 0.07f), ly, -hl - 0.05f, 0.18f * size, 0.2f * size, 0.08f, amber, glow);
                B(s * (hw - 0.07f), ly, hl + 0.05f, 0.18f * size, 0.18f * size, 0.08f, amber, glow);
                B(s * (hw + 0.08f), ly + 0.34f, hl * 0.3f, 0.18f, 0.11f, 0.16f, amber, glow);   // mirror repeater
                if (on) B(s * (hw - 0.2f), kind == CarKind.Bus ? 3.3f : ly + 1.15f, -hl * 0.5f, 0.16f, 0.1f, 0.3f, amber, 1);
            }
    }
}
