using System.Numerics;
using CoastRider.Rendering;
using Raylib_cs;

namespace CoastRider.Vehicles;

public enum Stunt { None, SideSit, NoHands, Standing, Superman }

/// <summary>Key joints of the rider in bike-local (x right, y up, f forward) space.</summary>
public struct RiderPose
{
    public Vector3 Hip, Chest, Head, HandL, HandR, FootL, FootR, KneeHintL, KneeHintR;

    public static RiderPose Lerp(in RiderPose a, in RiderPose b, float t) => new()
    {
        Hip = Vector3.Lerp(a.Hip, b.Hip, t), Chest = Vector3.Lerp(a.Chest, b.Chest, t),
        Head = Vector3.Lerp(a.Head, b.Head, t), HandL = Vector3.Lerp(a.HandL, b.HandL, t),
        HandR = Vector3.Lerp(a.HandR, b.HandR, t), FootL = Vector3.Lerp(a.FootL, b.FootL, t),
        FootR = Vector3.Lerp(a.FootR, b.FootR, t), KneeHintL = Vector3.Lerp(a.KneeHintL, b.KneeHintL, t),
        KneeHintR = Vector3.Lerp(a.KneeHintR, b.KneeHintR, t),
    };

    // NOTE: vectors here are (x, y, f); they are converted to model space when drawn.
    public static RiderPose For(BikeSpec b, Stunt stunt)
    {
        float grip = b.BarHalfWidth, seat = b.SeatY, sf = b.SeatF;
        var hip = new Vector3(0, seat + 0.10f, sf);
        var chest = hip + new Vector3(0, MathF.Cos(b.RiderLean) * 0.46f, MathF.Sin(b.RiderLean) * 0.46f);
        var p = new RiderPose
        {
            Hip = hip, Chest = chest,
            Head = chest + new Vector3(0, 0.29f, 0.05f + MathF.Max(0, b.RiderLean) * 0.1f),
            HandL = new(-grip, b.BarY + 0.02f, b.BarF - 0.05f), HandR = new(grip, b.BarY + 0.02f, b.BarF - 0.05f),
            FootL = new(-0.19f, b.PegY, b.PegF), FootR = new(0.19f, b.PegY, b.PegF),
            KneeHintL = new(-0.25f, 0.6f, 1), KneeHintR = new(0.25f, 0.6f, 1),
        };
        switch (stunt)
        {
            case Stunt.SideSit:   // both legs out to the sea side, one hand on the bar, one on the seat
                p.Hip = new(0.09f, seat + 0.09f, sf);
                p.Chest = p.Hip + new Vector3(-0.04f, 0.45f, 0.08f);
                p.Head = p.Chest + new Vector3(0.03f, 0.29f, 0.03f);
                p.FootL = new(0.66f, seat - 0.42f, sf + 0.20f);
                p.FootR = new(0.66f, seat - 0.42f, sf - 0.14f);
                p.KneeHintL = p.KneeHintR = new(1, 0.6f, 0);
                p.HandR = new(0.14f, seat + 0.02f, sf - 0.34f);
                break;
            case Stunt.NoHands:
                p.Chest = hip + new Vector3(0, 0.47f, -0.05f);
                p.Head = p.Chest + new Vector3(0, 0.30f, 0.01f);
                p.HandL = p.Chest + new Vector3(-0.68f, 0.04f, 0.02f);
                p.HandR = p.Chest + new Vector3(0.68f, 0.04f, 0.02f);
                break;
            case Stunt.Standing:
                p.FootL = new(-0.14f, seat + 0.02f, sf + 0.14f);
                p.FootR = new(0.14f, seat + 0.02f, sf - 0.12f);
                p.Hip = new(0, seat + 0.80f, sf - 0.02f);
                p.Chest = p.Hip + new Vector3(0, 0.47f, 0.05f);
                p.Head = p.Chest + new Vector3(0, 0.30f, 0.02f);
                p.HandL = p.Chest + new Vector3(-0.64f, 0.12f, 0);
                p.HandR = p.Chest + new Vector3(0.64f, 0.12f, 0);
                break;
            case Stunt.Superman:   // stretched flat behind the bike, holding only the bars
                p.Chest = new(0, b.BarY + 0.17f, b.BarF - 0.52f);
                p.Head = p.Chest + new Vector3(0, 0.17f, 0.24f);
                p.Hip = p.Chest + new Vector3(0, 0.03f, -0.48f);
                p.FootL = p.Hip + new Vector3(-0.19f, 0.13f, -0.80f);
                p.FootR = p.Hip + new Vector3(0.19f, 0.13f, -0.80f);
                p.KneeHintL = p.KneeHintR = new(0, -1, 0);
                break;
        }
        return p;
    }
}

public static class RiderModel
{
    private static Vector3 M(Vector3 xyf) => BikeModel.P(xyf.X, xyf.Y, xyf.Z);

    /// <summary>Two-bone IK: find the elbow/knee between a and b, bending towards hint.</summary>
    private static Vector3 Joint(Vector3 a, Vector3 b, float l1, float l2, Vector3 hint)
    {
        var d = b - a;
        float len = d.Length();
        if (len < 0.01f) return a;
        var dir = d / len;
        if (len >= l1 + l2) return a + d * (l1 / (l1 + l2));
        float along = (l1 * l1 - l2 * l2 + len * len) / (2 * len);
        float h = MathF.Sqrt(MathF.Max(0, l1 * l1 - along * along));
        var side = hint - dir * Vector3.Dot(hint, dir);
        side = side.LengthSquared() < 1e-6f ? Vector3.UnitY : Vector3.Normalize(side);
        return a + dir * along + side * h;
    }

    /// <param name="firstPerson">Hide head and torso so the camera sees past them.</param>
    /// <param name="handRig">Steering rig: moves the hands with the handlebar (see BikeModel.SteerMatrix).</param>
    public static void Draw(in RiderPose p, Color jacket, Color helmet, bool firstPerson = false, Matrix4x4? handRig = null)
    {
        var pants = new Color(44, 50, 74, 255);
        var skin = new Color(196, 140, 108, 255);
        var glove = new Color(30, 30, 34, 255);
        var boot = new Color(34, 28, 28, 255);
        var hip = M(p.Hip);
        var chest = M(p.Chest);
        var up = Vector3.Normalize(chest - hip);

        for (int s = -1; s <= 1; s += 2)
        {
            var hand = M(s < 0 ? p.HandL : p.HandR);
            if (handRig.HasValue) hand = Vector3.Transform(hand, handRig.Value);
            var foot = M(s < 0 ? p.FootL : p.FootR);
            var hint = M(s < 0 ? p.KneeHintL : p.KneeHintR);
            var hipJ = hip + new Vector3(s * 0.11f, 0, 0);
            var shoulder = chest + new Vector3(s * 0.20f, 0, 0) + up * 0.04f;
            var knee = Joint(hipJ, foot, 0.45f, 0.45f, hint);
            var elbow = Joint(shoulder, hand, 0.34f, 0.34f, new Vector3(s * 1.0f, -0.7f, 0.2f));

            Gfx.Rod(hipJ, knee, 0.085f, pants);
            Gfx.Ball(knee, 0.082f, pants);
            Gfx.Rod(knee, foot, 0.066f, pants);
            Gfx.Box(foot + new Vector3(0, 0, -0.06f), new Vector3(0.12f, 0.11f, 0.24f), boot);

            if (!firstPerson) Gfx.Ball(shoulder, 0.085f, jacket);
            var upperStart = firstPerson ? Vector3.Lerp(shoulder, elbow, 0.55f) : shoulder;
            Gfx.Rod(upperStart, elbow, 0.064f, jacket);
            Gfx.Ball(elbow, 0.062f, jacket);
            Gfx.Rod(elbow, hand, 0.050f, jacket);
            Gfx.Ball(hand, 0.055f, glove);
        }

        if (firstPerson) return;
        Gfx.Ball(hip, new Vector3(0.17f, 0.12f, 0.14f), pants);
        Gfx.SculptedBetween(hip, chest, 0.17f, 0.13f, jacket, 0.4f);
        Gfx.Ball(chest, new Vector3(0.21f, 0.16f, 0.15f), jacket);
        Gfx.Ball(Vector3.Lerp(hip, chest, 0.5f), new Vector3(0.175f, 0.06f, 0.155f), new Color(240, 240, 240, 255));
        var head = M(p.Head);
        Gfx.Rod(chest, head, 0.055f, skin);
        Gfx.Sculpted(head, new Vector3(0.31f, 0.32f, 0.33f), 0, 0, 0, helmet, 0.55f);
        Gfx.Box(head + new Vector3(0, 0.01f, -0.135f), new Vector3(0.21f, 0.075f, 0.05f), new Color(36, 40, 60, 255));
        Gfx.Box(head + new Vector3(0, 0.152f, 0), new Vector3(0.045f, 0.012f, 0.2f), Color.RayWhite);
    }
}
