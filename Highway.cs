using System.Numerics;

namespace CoastRider.World;

/// <summary>
/// Road geometry + floating origin.
/// Simulation positions are (s, x): s = metres along the one-way highway stored as DOUBLE,
/// x = lateral metres (negative = city side, positive = sea side).
/// Rendering is always relative to <see cref="Origin"/> (the player's s), so the floats sent to the GPU
/// stay small even after thousands of kilometres. The highway itself never ends.
/// </summary>
public static class Highway
{
    public const int LaneCount = 5;
    public const float LaneWidth = 3.6f;
    public const float HalfRoad = LaneCount * LaneWidth / 2f;   // 9 m
    public const float EdgeLimit = HalfRoad + 0.9f;             // barrier / seawall
    public const double ChunkLength = 100;

    public static double Origin;

    public static float LaneCenter(int lane) => -HalfRoad + LaneWidth * (lane + 0.5f);
    public static int LaneAt(float x) => Math.Clamp((int)MathF.Floor((x + HalfRoad) / LaneWidth), 0, LaneCount - 1);

    // Gentle sweeping bends. Tweak amplitudes/wavelengths here.
    private static double Bend(double s) => 48 * Math.Sin(s / 430.0) + 14 * Math.Sin(s / 173.0);
    private static double Slope(double s) => 48 / 430.0 * Math.Cos(s / 430.0) + 14 / 173.0 * Math.Cos(s / 173.0);

    /// <summary>Road-space to camera-relative render space. Forward is -Z.</summary>
    public static Vector3 ToRender(float x, double s, float y = 0)
    {
        double d = s - Origin;
        double off = Bend(s) - Bend(Origin) - Slope(Origin) * d;
        return new Vector3(x + (float)off, y, (float)-d);
    }

    public static float Yaw(double s) => -MathF.Atan((float)(Slope(s) - Slope(Origin)));

    /// <summary>Change of road slope between s and the floating origin: how much the road shears sideways over a metre.</summary>
    public static float SlopeDiff(double s) => (float)(Slope(s) - Slope(Origin));

    /// <summary>Model matrix that places a model (authored facing -Z) on the road.</summary>
    public static Matrix4x4 Place(float x, double s, float y = 0)
        => Matrix4x4.CreateRotationY(Yaw(s)) * Matrix4x4.CreateTranslation(ToRender(x, s, y));
}
