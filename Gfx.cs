using System.Numerics;
using Raylib_cs;

namespace CoastRider.Rendering;

/// <summary>
/// Tiny immediate-mode primitive renderer built on lit unit meshes.
/// Every model in the game (bikes, riders, cars, buildings) is composed from these calls,
/// with a transform stack so a whole model can be leaned / pitched / placed at once.
/// </summary>
public static unsafe class Gfx
{
    private static Mesh _cube, _cyl, _sphere, _lowSphere;
    private static Material _lit, _depth;
    public static Shader Lit;
    private static Shader _depthShader;
    private static int _locEmissive, _locMode;
    private static readonly Stack<Matrix4x4> Parents = new();
    private static Matrix4x4 _parent = Matrix4x4.Identity;
    public static bool DepthPass;
    public static int DrawCalls;

    public static void Init()
    {
        _cube = Raylib.GenMeshCube(1, 1, 1);
        _cyl = Raylib.GenMeshCylinder(1, 1, 12);
        _sphere = Raylib.GenMeshSphere(1, 14, 18);
        _lowSphere = Raylib.GenMeshSphere(1, 7, 9);
        Lit = Raylib.LoadShaderFromMemory(Shaders.LitVs, Shaders.LitFs);
        _depthShader = Raylib.LoadShaderFromMemory(Shaders.LitVs, Shaders.DepthFs);
        _locEmissive = Raylib.GetShaderLocation(Lit, "emissive");
        _locMode = Raylib.GetShaderLocation(Lit, "mode");
        _lit = Raylib.LoadMaterialDefault();
        _lit.Shader = Lit;
        _depth = Raylib.LoadMaterialDefault();
        _depth.Shader = _depthShader;
    }

    public static void Push(Matrix4x4 local)
    {
        Parents.Push(_parent);
        _parent = local * _parent;
    }

    public static void Pop() => _parent = Parents.Pop();

    public static Vector3 ToWorld(Vector3 local) => Vector3.Transform(local, _parent);

    private static void Draw(Mesh mesh, Matrix4x4 m, Color color, float emissive, int mode = 0)
    {
        DrawCalls++;
        // System.Numerics is row-vector; raylib expects the transpose.
        var world = Matrix4x4.Transpose(m * _parent);
        if (DepthPass)
        {
            Raylib.DrawMesh(mesh, _depth, world);
            return;
        }
        _lit.Maps[(int)MaterialMapIndex.Albedo].Color = color;
        Raylib.SetShaderValue(Lit, _locEmissive, emissive, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(Lit, _locMode, mode, ShaderUniformDataType.Int);
        Raylib.DrawMesh(mesh, _lit, world);
    }

    public static void Box(Vector3 center, Vector3 size, Color c, float emissive = 0)
        => Draw(_cube, Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(center), c, emissive);

    /// <summary>Box rotated about its own centre: yaw (Y), pitch (X), roll (Z) in radians.</summary>
    public static void Box(Vector3 center, Vector3 size, float yaw, float pitch, float roll, Color c, float emissive = 0)
        => Draw(_cube, Matrix4x4.CreateScale(size) * Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, roll)
                       * Matrix4x4.CreateTranslation(center), c, emissive);

    public static void Water(Vector3 center, Vector3 size, Color c)
        => Draw(_cube, Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(center), c, 0, 1);

    public static void SkyDome(Vector3 center, float radius)
    {
        Rlgl.DisableBackfaceCulling();
        Rlgl.DisableDepthMask();
        Draw(_sphere, Matrix4x4.CreateScale(radius) * Matrix4x4.CreateTranslation(center), Color.White, 0, 2);
        Rlgl.EnableDepthMask();
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>Cylinder from point a to point b.</summary>
    public static void Rod(Vector3 a, Vector3 b, float radius, Color c, float emissive = 0)
    {
        var d = b - a;
        float len = d.Length();
        if (len < 0.001f) return;
        var dir = d / len;
        var axis = Vector3.Cross(Vector3.UnitY, dir);
        float al = axis.Length();
        var rot = al < 0.0001f
            ? (dir.Y > 0 ? Matrix4x4.Identity : Matrix4x4.CreateRotationX(MathF.PI))
            : Matrix4x4.CreateFromAxisAngle(axis / al, MathF.Acos(Math.Clamp(dir.Y, -1, 1)));
        Draw(_cyl, Matrix4x4.CreateScale(radius, len, radius) * rot * Matrix4x4.CreateTranslation(a), c, emissive);
    }

    public static void Ball(Vector3 center, Vector3 radii, Color c, float emissive = 0)
        => Draw(MathF.Max(radii.X, radii.Y) < 0.12f ? _lowSphere : _sphere,
            Matrix4x4.CreateScale(radii) * Matrix4x4.CreateTranslation(center), c, emissive);

    public static void Ball(Vector3 center, float r, Color c, float emissive = 0) => Ball(center, new Vector3(r), c, emissive);

    /// <summary>A wheel whose axle runs along local X.</summary>
    public static void Wheel(Vector3 c, float radius, float width, float spin, Color rim, bool solid = false)
    {
        var half = new Vector3(width / 2, 0, 0);
        Rod(c - half, c + half, radius, new Color(24, 24, 28, 255));
        Rod(c - half * 1.08f, c + half * 1.08f, radius * 0.66f, solid ? rim : new Color(48, 50, 56, 255));
        for (int i = 0; i < 3; i++)
        {
            float a = spin + i * MathF.PI / 3;
            var o = new Vector3(0, MathF.Sin(a), MathF.Cos(a)) * radius * 0.62f;
            Rod(c - o + half * 1.15f, c + o + half * 1.15f, 0.018f, rim);
            Rod(c - o - half * 1.15f, c + o - half * 1.15f, 0.018f, rim);
        }
        Rod(c - half * 1.25f, c + half * 1.25f, radius * 0.16f, rim);
    }
}
