using System.Numerics;
using CoastRider.Rendering;
using Raylib_cs;

namespace CoastRider.World;

/// <summary>
/// Streams 100 m chunks of roadside content. A chunk is generated deterministically from its index,
/// so memory stays constant no matter how far you ride and revisiting a distance gives the same town.
/// </summary>
public sealed class Scenery
{
    private enum PropType { Building, Palm, Lamp, Rock, Umbrella, Boat, Bench, Billboard, Gantry, KmSign }

    private readonly record struct Prop(PropType Type, float X, float Offset, float W, float H, float D, Color Color, int Variant);

    private readonly Dictionary<long, List<Prop>> _chunks = new();
    private readonly List<long> _evict = new();
    public int LoadedChunks => _chunks.Count;

    private static readonly Color[] Walls =
    {
        new(232, 214, 190, 255), new(214, 140, 110, 255), new(150, 180, 190, 255), new(236, 236, 228, 255),
        new(230, 186, 100, 255), new(160, 130, 150, 255), new(120, 160, 140, 255),
    };
    private static readonly Color[] Accents =
    {
        new(240, 70, 80, 255), new(40, 170, 200, 255), new(250, 190, 40, 255), new(120, 90, 220, 255), new(60, 180, 100, 255),
    };

    public void Stream(double playerS, int viewDistance)
    {
        long first = (long)Math.Floor((playerS - 100) / Highway.ChunkLength);
        long last = (long)Math.Floor((playerS + viewDistance) / Highway.ChunkLength);
        _evict.Clear();
        foreach (var k in _chunks.Keys)
            if (k < first || k > last) _evict.Add(k);
        foreach (var k in _evict) _chunks.Remove(k);
        for (long i = first; i <= last; i++)
            if (!_chunks.ContainsKey(i)) _chunks[i] = Generate(i);
    }

    private static List<Prop> Generate(long index)
    {
        var r = new Random(unchecked((int)(index * 73856093L) ^ 0x5EED));
        var list = new List<Prop>(48);
        Color Pick(Color[] c) => c[r.Next(c.Length)];
        float Rand(float a, float b) => a + (float)r.NextDouble() * (b - a);

        // City side (left)
        for (float o = 0; o < 100;)
        {
            float d = Rand(10, 20);
            float w = Rand(8, 14);
            float h = r.NextDouble() < 0.12 ? Rand(24, 44) : Rand(5, 17);
            list.Add(new(PropType.Building, -17.5f - w / 2 - Rand(0, 4), o + d / 2, w, h, d - 1.5f, Pick(Walls), r.Next(1000)));
            if (r.NextDouble() < 0.7)
                list.Add(new(PropType.Building, -48 - Rand(0, 30), o + d / 2, Rand(10, 18), Rand(8, 34), d, Pick(Walls), -1));
            o += d;
        }
        for (float o = 6; o < 100; o += 25)
        {
            list.Add(new(PropType.Lamp, -Highway.EdgeLimit - 0.8f, o, 0, 7, 0, Color.White, 1));
            list.Add(new(PropType.Lamp, Highway.EdgeLimit + 0.8f, o + 12.5f, 0, 7, 0, Color.White, -1));
        }
        for (int i = 0; i < 3; i++)
            list.Add(new(r.NextDouble() < 0.6 ? PropType.Palm : PropType.Bench, -13.5f - Rand(0, 1.5f), Rand(0, 100), 0, Rand(4, 6), 0, Pick(Accents), r.Next(100)));
        if (r.NextDouble() < 0.18)
            list.Add(new(PropType.Billboard, -14.5f, Rand(10, 90), 6, 3, 0, Pick(Accents), r.Next(100)));

        // Sea side (right)
        for (int i = 0; i < 4; i++)
            list.Add(new(PropType.Palm, 11.8f + Rand(0, 2.5f), i * 25 + Rand(0, 18), 0, Rand(4.5f, 7), 0, Color.White, r.Next(100)));
        for (int i = 0; i < 7; i++)
            list.Add(new(PropType.Rock, Rand(17.5f, 22), Rand(0, 100), Rand(.6f, 2.2f), Rand(.4f, 1.2f), Rand(.6f, 2), new Color(120, 108, 104, 255), 0));
        if (r.NextDouble() < 0.45)
            for (int i = 0; i < 3; i++)
                list.Add(new(PropType.Umbrella, Rand(13, 16), 30 + i * 7 + Rand(0, 3), 0, 0, 0, Pick(Accents), 0));
        if (r.NextDouble() < 0.35)
            list.Add(new(PropType.Boat, Rand(35, 130), Rand(0, 100), 0, 0, 0, Pick(Accents), r.Next(100)));

        // Overhead gantry every 500 m, kilometre sign every 1 km
        if (index % 5 == 3) list.Add(new(PropType.Gantry, 0, 50, 0, 0, 0, Color.White, 0));
        if (index % 10 == 0 && index > 0) list.Add(new(PropType.KmSign, Highway.EdgeLimit + 0.9f, 0, 0, 0, 0, Color.White, (int)(index / 10)));
        return list;
    }

    // ---------------------------------------------------------------- drawing

    public void DrawGround(double playerS, int viewDistance, float time)
    {
        // One huge sea plane under everything.
        Gfx.Water(new Vector3(0, -2.6f, -viewDistance / 2f), new Vector3(2600, 1, viewDistance + 900), new Color(32, 112, 142, 255));

        double s = Math.Floor((playerS - 40) / 12.0) * 12.0;   // snap so dashes stay fixed to the world
        while (s < playerS + viewDistance)
        {
            bool near = s - playerS < 260;
            double len = near ? 12 : 24;
            Segment(s, len, near, time);
            s += len;
        }
    }

    private static void Slab(double s, double len, float x, float y, float w, float h, Color c, float emissive = 0)
    {
        var a = Highway.ToRender(x, s, y);
        var b = Highway.ToRender(x, s + len, y);
        var d = b - a;
        Gfx.Box((a + b) / 2, new Vector3(w, h, d.Length() + 0.06f), MathF.Atan2(-d.X, -d.Z), 0, 0, c, emissive);
    }

    private static void Segment(double s, double len, bool near, float time)
    {
        long n = (long)(s / 12);
        bool alt = (n & 1) == 0;
        Slab(s, len, 0, -0.25f, Highway.HalfRoad * 2 + 3f, 0.5f, new Color(62, 62, 70, 255));
        // lane markings
        for (int i = 1; i < Highway.LaneCount; i++)
        {
            float x = -Highway.HalfRoad + i * Highway.LaneWidth;
            if (near) Slab(s, 5, x, 0.006f, 0.14f, 0.012f, new Color(232, 232, 226, 255));
            else Slab(s, len * 0.45, x, 0.006f, 0.18f, 0.012f, new Color(200, 200, 196, 255));
        }
        Slab(s, len, -Highway.HalfRoad - 0.15f, 0.008f, 0.2f, 0.014f, new Color(250, 196, 40, 255));
        Slab(s, len, Highway.HalfRoad + 0.15f, 0.008f, 0.2f, 0.014f, new Color(240, 240, 236, 255));
        // city-side guard rail, pavement and ground
        Slab(s, len, -Highway.EdgeLimit - 0.45f, 0.62f, 0.12f, 0.28f, new Color(180, 184, 192, 255));
        Slab(s, len, -14f, -0.2f, 7f, 0.5f, new Color(168, 154, 148, 255));
        Slab(s, len, -133f, -0.35f, 232f, 0.5f, new Color(124, 134, 96, 255));
        // sea-side wall, promenade, beach, surf
        Slab(s, len, Highway.EdgeLimit + 0.4f, 0.18f, 0.5f, 0.55f, alt ? new Color(222, 214, 200, 255) : new Color(196, 184, 172, 255));
        Slab(s, len, 11.8f, -0.55f, 2.4f, 0.5f, new Color(176, 160, 146, 255));
        Slab(s, len, 15.5f, -1.45f, 7f, 0.6f, new Color(232, 200, 142, 255));
        Slab(s, len, 20f, -1.95f, 2.4f, 0.5f, new Color(196, 164, 118, 255));
        float wave = MathF.Sin(time * 1.4f + n % 64 * 0.7f);
        Slab(s, len, 21.6f + wave * 0.7f, -2.04f, 0.7f + wave * 0.25f, 0.12f, new Color(238, 248, 250, 255));
        if (near)
        {
            for (int i = 0; i < 3; i++)
                Gfx.Box(Highway.ToRender(-Highway.EdgeLimit - 0.45f, s + i * 4, 0.3f), new Vector3(0.14f, 0.7f, 0.14f), new Color(110, 112, 120, 255));
            // reflector studs
            Gfx.Box(Highway.ToRender(Highway.EdgeLimit + 0.13f, s, 0.45f), new Vector3(0.05f, 0.1f, 0.22f), new Color(255, 170, 40, 255), 1);
        }
    }

    /// <param name="shadowPass">Only tall things close to the player cast shadows.</param>
    public void DrawProps(double playerS, int viewDistance, float time, bool shadowPass)
    {
        foreach (var (index, props) in _chunks)
        {
            double start = index * Highway.ChunkLength;
            foreach (var p in props)
            {
                double s = start + p.Offset;
                float rel = (float)(s - playerS);
                if (rel < -35 || rel > viewDistance) continue;
                if (shadowPass && (rel > 90 || rel < -20 || p.X > 17 || p.X < -40)) continue;
                bool detail = rel < 220;
                if (!detail && p.Type is PropType.Rock or PropType.Bench or PropType.Umbrella) continue;
                Gfx.Push(Highway.Place(p.X, s));
                DrawProp(p, detail, time);
                Gfx.Pop();
            }
        }
    }

    private static void DrawProp(in Prop p, bool detail, float time)
    {
        switch (p.Type)
        {
            case PropType.Building: DrawBuilding(p, detail); break;
            case PropType.Palm:
            {
                float lean = ((p.Variant % 9) - 4) * 0.1f;
                var top = new Vector3(lean, p.H, 0);
                float baseY = p.X > 13 ? -1.2f : -0.3f;
                Gfx.Rod(new Vector3(0, baseY, 0), new Vector3(lean * .35f, p.H * .55f, 0), 0.17f, new Color(128, 92, 62, 255));
                Gfx.Rod(new Vector3(lean * .35f, p.H * .55f, 0), top, 0.13f, new Color(140, 102, 68, 255));
                int leaves = detail ? 7 : 4;
                for (int i = 0; i < leaves; i++)
                {
                    float a = i * MathF.Tau / leaves + p.Variant;
                    float sway = MathF.Sin(time * 1.6f + p.Variant + i) * 0.1f;
                    var dir = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                    var c = top + dir * 1.0f + new Vector3(0, -0.15f + sway, 0);
                    Gfx.Box(c, new Vector3(0.45f, 0.07f, 2.1f), MathF.Atan2(dir.X, dir.Z), 0.3f, 0, new Color(52, 130, 66, 255));
                }
                Gfx.Ball(top, 0.28f, new Color(110, 80, 40, 255));
                break;
            }
            case PropType.Lamp:
            {
                var metal = new Color(86, 90, 104, 255);
                Gfx.Rod(Vector3.Zero, new Vector3(0, p.H, 0), 0.09f, metal);
                var arm = new Vector3(p.Variant * 1.5f, p.H + 0.25f, 0);
                Gfx.Rod(new Vector3(0, p.H, 0), arm, 0.06f, metal);
                Gfx.Box(arm, new Vector3(0.6f, 0.16f, 0.3f), metal);
                Gfx.Box(arm - new Vector3(0, 0.12f, 0), new Vector3(0.48f, 0.09f, 0.24f), new Color(255, 226, 150, 255), 1);
                break;
            }
            case PropType.Rock:
                Gfx.Ball(new Vector3(0, -1.7f, 0), new Vector3(p.W, p.H, p.D), p.Color);
                break;
            case PropType.Umbrella:
                Gfx.Rod(new Vector3(0, -1.2f, 0), new Vector3(0, 0.55f, 0), 0.05f, Color.White);
                Gfx.Ball(new Vector3(0, 0.55f, 0), new Vector3(1.0f, 0.35f, 1.0f), p.Color);
                Gfx.Ball(new Vector3(0, 0.68f, 0), new Vector3(0.55f, 0.27f, 0.55f), Color.RayWhite);
                Gfx.Box(new Vector3(0.9f, -1.05f, 0), new Vector3(0.7f, 0.1f, 1.7f), Color.RayWhite);
                break;
            case PropType.Boat:
            {
                float bob = MathF.Sin(time * 1.3f + p.Variant) * 0.15f;
                Gfx.Box(new Vector3(0, -1.8f + bob, 0), new Vector3(2.2f, 0.8f, 6), Color.RayWhite);
                Gfx.Box(new Vector3(0, -1.45f + bob, 0), new Vector3(2.3f, 0.15f, 6.1f), p.Color);
                Gfx.Rod(new Vector3(0, -1.4f + bob, 0), new Vector3(0, 5 + bob, 0), 0.07f, Color.LightGray);
                Gfx.Box(new Vector3(0, 2.1f + bob, 0.9f), new Vector3(0.06f, 4.2f, 1.6f), Color.White);
                break;
            }
            case PropType.Bench:
                Gfx.Box(new Vector3(0, 0.45f, 0), new Vector3(0.5f, 0.1f, 1.8f), new Color(150, 100, 60, 255));
                Gfx.Box(new Vector3(-0.25f, 0.75f, 0), new Vector3(0.08f, 0.45f, 1.8f), new Color(150, 100, 60, 255));
                Gfx.Box(new Vector3(0, 0.2f, 0), new Vector3(0.4f, 0.4f, 1.5f), Color.DarkGray);
                break;
            case PropType.Billboard:
                Gfx.Rod(new Vector3(0, 0, 0), new Vector3(0, 4, 0), 0.14f, Color.DarkGray);
                Gfx.Box(new Vector3(0, 5.5f, 0), new Vector3(p.W, p.H, 0.2f), p.Color);
                Gfx.Box(new Vector3(0, 6.0f, 0.13f), new Vector3(p.W * .8f, 0.5f, 0.04f), Color.RayWhite, 1);
                Gfx.Box(new Vector3(-0.8f, 5.0f, 0.13f), new Vector3(p.W * .5f, 0.35f, 0.04f), Color.RayWhite, 1);
                break;
            case PropType.Gantry:
            {
                var steel = new Color(96, 102, 116, 255);
                float x = Highway.EdgeLimit + 0.6f;
                Gfx.Rod(new Vector3(-x, 0, 0), new Vector3(-x, 7, 0), 0.18f, steel);
                Gfx.Rod(new Vector3(x, 0, 0), new Vector3(x, 7, 0), 0.18f, steel);
                Gfx.Box(new Vector3(0, 7, 0), new Vector3(x * 2, 0.4f, 0.4f), steel);
                foreach (var sx in new[] { -5.4f, 3.6f })
                {
                    Gfx.Box(new Vector3(sx, 6.6f, 0.25f), new Vector3(5, 1.6f, 0.1f), new Color(24, 118, 82, 255));
                    Gfx.Box(new Vector3(sx - .4f, 7.0f, 0.32f), new Vector3(3.2f, 0.22f, 0.02f), Color.RayWhite);
                    Gfx.Box(new Vector3(sx + .3f, 6.5f, 0.32f), new Vector3(2.6f, 0.22f, 0.02f), Color.RayWhite);
                    Gfx.Box(new Vector3(sx, 6.0f, 0.32f), new Vector3(0.3f, 0.3f, 0.02f), Color.Gold, 1);
                }
                break;
            }
            case PropType.KmSign:
                Gfx.Rod(Vector3.Zero, new Vector3(0, 2, 0), 0.07f, Color.LightGray);
                Gfx.Box(new Vector3(0, 2.3f, 0), new Vector3(1.3f, 1.0f, 0.1f), new Color(30, 80, 170, 255));
                DrawDigits(p.Variant, new Vector3(0, 2.3f, 0.08f));
                break;
        }
    }

    private static void DrawBuilding(in Prop p, bool detail)
    {
        float w = p.W, h = p.H, d = p.D;
        Gfx.Box(new Vector3(0, h / 2 - 0.2f, 0), new Vector3(w, h, d), p.Color);
        Gfx.Box(new Vector3(0, h - 0.05f, 0), new Vector3(w + 0.4f, 0.35f, d + 0.4f), new Color(122, 96, 92, 255));
        if (p.Variant < 0 || !detail) return;
        var glass = new Color(58, 78, 108, 255);
        var warm = new Color(255, 214, 130, 255);
        float face = w / 2 + 0.03f;   // the face looking at the road
        int floor = 0;
        for (float y = 4.0f; y < h - 1; y += 3f, floor++)
        {
            bool lit = (p.Variant + floor) % 4 == 0;
            Gfx.Box(new Vector3(face, y, 0), new Vector3(0.05f, 1.4f, d * 0.82f), lit ? warm : glass, lit ? 0.75f : 0);
            Gfx.Box(new Vector3(0, y, d / 2 + 0.03f), new Vector3(w * 0.8f, 1.4f, 0.05f), glass);
        }
        for (float z = -d * 0.27f; z <= d * 0.28f; z += d * 0.27f)
            Gfx.Box(new Vector3(face + 0.02f, h / 2 + 1, z), new Vector3(0.05f, h - 3, 0.22f), p.Color);
        // shopfront + awning
        var accent = Accents[p.Variant % Accents.Length];
        Gfx.Box(new Vector3(face, 1.2f, 0), new Vector3(0.06f, 2.2f, d * 0.85f), new Color(40, 44, 60, 255));
        Gfx.Box(new Vector3(face + 0.55f, 2.55f, 0), new Vector3(1.1f, 0.14f, d * 0.9f), 0, 0, -0.18f, accent);
        if (p.Variant % 3 == 0)
            Gfx.Box(new Vector3(face + 0.08f, 3.0f, 0), new Vector3(0.08f, 0.45f, d * 0.5f), accent, 1);
    }

    // Seven-segment digits so km boards show real numbers in 3D without textures.
    private static readonly int[] Seg = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };

    private static void DrawDigits(int value, Vector3 center)
    {
        var text = value.ToString();
        float dw = MathF.Min(0.32f, 1.1f / text.Length);
        float x = center.X - dw * (text.Length - 1) / 2;
        foreach (var ch in text)
        {
            int bits = Seg[ch - '0'];
            float hw = dw * 0.32f;
            void S(int bit, float dx, float dy, float w, float h)
            {
                if ((bits & (1 << bit)) != 0)
                    Gfx.Box(new Vector3(x + dx, center.Y + dy, center.Z), new Vector3(w, h, 0.02f), Color.White, 0.6f);
            }
            S(0, 0, .28f, hw * 2, .07f); S(3, 0, -.28f, hw * 2, .07f); S(6, 0, 0, hw * 2, .07f);
            S(1, hw, .14f, .06f, .28f); S(2, hw, -.14f, .06f, .28f);
            S(5, -hw, .14f, .06f, .28f); S(4, -hw, -.14f, .06f, .28f);
            x += dw;
        }
    }
}
