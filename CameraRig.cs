using System.Numerics;
using CoastRider.Vehicles;
using CoastRider.World;
using Raylib_cs;

namespace CoastRider.Cameras;

public enum ViewMode { FirstPerson, CloseChase, FarChase }

/// <summary>Three view modes with blended transitions. Tweak offsets and FOVs here.</summary>
public sealed class CameraRig
{
    public ViewMode Mode = ViewMode.CloseChase;
    public Camera3D Camera = new(new Vector3(0, 2, 4), Vector3.Zero, Vector3.UnitY, 65, CameraProjection.Perspective);

    // blend weights for the three modes (always sum to ~1)
    private Vector3 _w = new(0, 1, 0);
    private float _x, _y, _wreck, _fov = 65;
    private bool _init;

    public bool HideHead => _w.X > 0.6f;

    public void Cycle() => Mode = (ViewMode)(((int)Mode + 1) % 3);

    public void Snap() => _init = false;

    public void Update(float dt, PlayerBike p, bool smoothing, float time)
    {
        var target = Mode switch
        {
            ViewMode.FirstPerson => Vector3.UnitX,
            ViewMode.CloseChase => Vector3.UnitY,
            _ => Vector3.UnitZ,
        };
        float k = 1 - MathF.Exp(-7 * dt);       // mode changes always glide
        _w = _init ? Vector3.Lerp(_w, target, k) : target;
        float follow = !smoothing || !_init ? 1 : 1 - MathF.Exp(-9 * dt);
        _x += (p.X - _x) * follow;
        _y += (p.Pitch - _y) * follow;
        float speed01 = Math.Clamp(p.SpeedKmh / 300f, 0, 1);

        var at = Highway.ToRender(_x, p.S);

        // chase cameras
        var closePos = at + new Vector3(0, 1.95f + MathF.Max(0, _y) * 0.5f, 3.7f + speed01 * 0.4f);
        var closeAim = at + new Vector3(0, 0.82f, -5);
        var farPos = at + new Vector3(-(_x) * 0.25f, 5.4f, 11.5f + speed01);
        var farAim = at + new Vector3(-(_x) * 0.1f, 0.4f, -13);

        // helmet camera: follows the rider's head through every pose, lean and wheelie
        var bike = p.Transform();
        var head = p.Pose.Head;
        var eye = Vector3.Transform(BikeModel.P(head.X, head.Y + 0.10f, head.Z - 0.12f), bike);
        var fpAim = eye + new Vector3(0, -0.21f + MathF.Sin(p.Pitch) * 0.35f, -1) * 10;

        // pull up and back to watch a wipeout
        _wreck += ((p.Crashed ? 1 : 0) - _wreck) * (1 - MathF.Exp(-4 * dt));
        closePos += new Vector3(0, 3.2f, 2.5f) * _wreck;
        eye = Vector3.Lerp(eye, at + new Vector3(0, 3.5f, 4), _wreck);
        fpAim = Vector3.Lerp(fpAim, closeAim, _wreck);

        var pos = eye * _w.X + closePos * _w.Y + farPos * _w.Z;
        var aim = fpAim * _w.X + closeAim * _w.Y + farAim * _w.Z;

        float fov = _w.X * (76 + speed01 * 26) + _w.Y * (62 + speed01 * 22) + _w.Z * (58 + speed01 * 14);
        _fov += (fov - _fov) * (_init && smoothing ? 1 - MathF.Exp(-6 * dt) : 1);

        float roll = p.Lean * (0.55f * _w.X + 0.16f * _w.Y + 0.05f * _w.Z);
        if (p.Crashed) roll *= 0.3f;
        float shake = p.SpeedKmh > 120 ? (p.SpeedKmh - 120) / 200f * 0.012f : 0;
        pos += new Vector3(MathF.Sin(time * 47) * shake, MathF.Sin(time * 61) * shake, 0);

        Camera.Position = pos;
        Camera.Target = aim;
        Camera.Up = new Vector3(MathF.Sin(roll), MathF.Cos(roll), 0);
        Camera.FovY = _fov;
        _init = true;
    }
}
