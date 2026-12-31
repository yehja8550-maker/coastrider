using System.Numerics;
using Raylib_cs;

namespace CoastRider.Rendering;

/// <summary>
/// Tiny immediate-mode primitive renderer built on lit unit meshes.
/// Every model in the game (bikes, riders, cars, buildings) is composed from these calls,
/// with a transform stack so a whole model can be leaned / pitched / placed at once.
///
/// Three things happen under the hood:
///  - Tessellation: spheres, cylinders and sculpted surfaces pick a level of detail from their on-screen size.
///  - Instancing: the *Instanced* calls queue transforms and draw each (mesh, colour, mode) batch in one
///    DrawMeshInstanced call. Renderer flushes the queue at the end of every pass.
///  - Shadows: a DepthPass draws the same geometry into the shadow map.
/// </summary>
public static unsafe class Gfx
{
    private static Mesh _cube;
    private static readonly Mesh[] Spheres = new Mesh[3];   // LOD tiers, finest first
    private static readonly Mesh[] Cylinders = new Mesh[3];
    private static Material _lit, _depth;
    public static Shader Lit;
    private static Shader _depthShader;
    private static int _locEmissive, _locMode, _locInstanced, _locInstancedDepth;
    private static readonly Stack<Matrix4x4> Parents = new();
    private static Matrix4x4 _parent = Matrix4x4.Identity;
    public static bool DepthPass;
    public static int DrawCalls, InstancedDraws, InstancedObjects;

    /// <summary>Camera position in render space. Set by the renderer; drives level-of-detail choices.</summary>
    public static Vector3 ViewPos;

    private sealed class Batch
    {
        public Mesh Mesh;
        public Color Color;
        public float Emissive;
        public int Mode;
        public bool Depth;
        public readonly List<Matrix4x4> Transforms = new();
    }

    private static readonly Dictionary<(nint Mesh, uint Color, float Emissive, int Mode, bool Depth), Batch> Batches = new();

    public static void Init()
    {
        _cube = Raylib.GenMeshCube(1, 1, 1);
        Spheres[0] = Raylib.GenMeshSphere(1, 22, 28);
        Spheres[1] = Raylib.GenMeshSphere(1, 12, 16);
        Spheres[2] = Raylib.GenMeshSphere(1, 6, 8);
        Cylinders[0] = Raylib.GenMeshCylinder(1, 1, 20);
        Cylinders[1] = Raylib.GenMeshCylinder(1, 1, 12);
        Cylinders[2] = Raylib.GenMeshCylinder(1, 1, 6);
        Lit = Raylib.LoadShaderFromMemory(Shaders.LitVs, Shaders.LitFs);
        _depthShader = Raylib.LoadShaderFromMemory(Shaders.LitVs, Shaders.DepthFs);
        _locEmissive = Raylib.GetShaderLocation(Lit, "emissive");
        _locMode = Raylib.GetShaderLocation(Lit, "mode");
        _locInstanced = Raylib.GetShaderLocation(Lit, "instanced");
        _locInstancedDepth = Raylib.GetShaderLocation(_depthShader, "instanced");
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

    // ------------------------------------------------------------------ tessellation (level of detail)

    /// <summary>Chooses a tier from radius / distance: 0 = finest, 2 = coarsest. worldCenter is in render space.</summary>
    private static int Tier(Vector3 worldCenter, float radius)
    {
        float d = MathF.Max(Vector3.Distance(worldCenter, ViewPos), 0.5f);
        float ratio = radius / d;
        return ratio > 0.03f ? 0 : ratio > 0.01f ? 1 : 2;
    }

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

    // ------------------------------------------------------------------ instancing

    private static uint Pack(Color c) => (uint)(c.R | c.G << 8 | c.B << 16 | c.A << 24);

    /// <summary>Queues one instance. Instances with the same mesh, colour, emissive and mode share one draw call.</summary>
    public static void QueueMesh(Mesh mesh, Matrix4x4 m, Color color, float emissive = 0, int mode = 0)
    {
        var world = Matrix4x4.Transpose(m * _parent);
        var key = ((nint)mesh.Vertices, Pack(color), emissive, mode, DepthPass);
        if (!Batches.TryGetValue(key, out var batch))
        {
            batch = new Batch { Mesh = mesh, Color = color, Emissive = emissive, Mode = mode, Depth = DepthPass };
            Batches[key] = batch;
        }
        batch.Transforms.Add(world);
    }

    /// <summary>Draws every queued batch. Call before leaving a 3D pass (inside BeginMode3D).</summary>
    public static void FlushInstances()
    {
        foreach (var batch in Batches.Values)
        {
            if (batch.Transforms.Count == 0) continue;
            var material = batch.Depth ? _depth : _lit;
            var shader = batch.Depth ? _depthShader : Lit;
            int locInstanced = batch.Depth ? _locInstancedDepth : _locInstanced;
            if (!batch.Depth)
            {
                _lit.Maps[(int)MaterialMapIndex.Albedo].Color = batch.Color;
                Raylib.SetShaderValue(Lit, _locEmissive, batch.Emissive, ShaderUniformDataType.Float);
                Raylib.SetShaderValue(Lit, _locMode, batch.Mode, ShaderUniformDataType.Int);
            }
            var transforms = batch.Transforms.ToArray();
            Raylib.SetShaderValue(shader, locInstanced, 1, ShaderUniformDataType.Int);
            Raylib.DrawMeshInstanced(batch.Mesh, material, transforms, transforms.Length);
            Raylib.SetShaderValue(shader, locInstanced, 0, ShaderUniformDataType.Int);
            InstancedDraws++;
            InstancedObjects += transforms.Length;
            batch.Transforms.Clear();
        }
    }

    /// <summary>Box that is drawn through the instancing queue (use for repeated geometry such as road markings and leaves).</summary>
    public static void InstancedBox(Vector3 center, Vector3 size, float yaw, float pitch, float roll, Color c, float emissive = 0)
        => QueueMesh(_cube, Matrix4x4.CreateScale(size) * Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, roll)
                            * Matrix4x4.CreateTranslation(center), c, emissive, 0);

    /// <summary>Small sphere through the instancing queue (particles). Uses the coarsest tessellation.</summary>
    public static void InstancedBall(Vector3 center, float r, Color c, float emissive = 0)
        => QueueMesh(Spheres[2], Matrix4x4.CreateScale(r) * Matrix4x4.CreateTranslation(center), c, emissive, 0);

    // ------------------------------------------------------------------ primitives

    public static void Box(Vector3 center, Vector3 size, Color c, float emissive = 0)
        => Draw(_cube, Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(center), c, emissive);

    /// <summary>Box rotated about its own centre: yaw (Y), pitch (X), roll (Z) in radians.</summary>
    public static void Box(Vector3 center, Vector3 size, float yaw, float pitch, float roll, Color c, float emissive = 0)
        => Draw(_cube, Matrix4x4.CreateScale(size) * Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, roll)
                       * Matrix4x4.CreateTranslation(center), c, emissive);

    /// <summary>Sculpted box: a rounded superellipsoid filling the same extents a Box would.</summary>
    public static void Sculpted(Vector3 center, Vector3 size, float yaw, float pitch, float roll, Color c,
        float roundness = 0.32f, float emissive = 0)
    {
        int tier = Tier(Vector3.Transform(center, _parent), MathF.Max(size.X, MathF.Max(size.Y, size.Z)) * 0.5f);
        Draw(Sculpt.Get(tier, roundness), Matrix4x4.CreateScale(size * 0.5f)
             * Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, roll) * Matrix4x4.CreateTranslation(center), c, emissive);
    }

    /// <summary>Sculpted limb or torso running from a to b, with half-widths rx (across) and rz (depth).</summary>
    public static void SculptedBetween(Vector3 a, Vector3 b, float rx, float rz, Color c, float roundness = 0.3f)
    {
        var d = b - a;
        float len = d.Length();
        if (len < 0.001f) return;
        var center = (a + b) * 0.5f;
        int tier = Tier(Vector3.Transform(center, _parent), MathF.Max(rx, len * 0.5f));
        Draw(Sculpt.Get(tier, roundness), Matrix4x4.CreateScale(rx, len * 0.5f, rz) * AlignY(d / len)
             * Matrix4x4.CreateTranslation(center), c, 0);
    }

    /// <summary>Soft contact shadow: a flat blended disc on the road, drawn in the colour's alpha. Skipped in the shadow pass.</summary>
    public static void Blob(Vector3 center, Vector3 radii, float alpha)
    {
        if (DepthPass) return;
        Rlgl.EnableColorBlend();
        Draw(Cylinders[1], Matrix4x4.CreateScale(radii) * Matrix4x4.CreateTranslation(center),
             new Color(0, 0, 0, (int)(Math.Clamp(alpha, 0, 1) * 255)), 0, 3);
        Rlgl.DisableColorBlend();
    }

    public static void Water(Vector3 center, Vector3 size, Color c)
        => Draw(_cube, Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(center), c, 0, 1);

    public static void SkyDome(Vector3 center, float radius)
    {
        Rlgl.DisableBackfaceCulling();
        Rlgl.DisableDepthMask();
        Draw(Spheres[0], Matrix4x4.CreateScale(radius) * Matrix4x4.CreateTranslation(center), Color.White, 0, 2);
        Rlgl.EnableDepthMask();
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>Rotation that turns the local +Y axis onto dir.</summary>
    private static Matrix4x4 AlignY(Vector3 dir)
    {
        var axis = Vector3.Cross(Vector3.UnitY, dir);
        float al = axis.Length();
        return al < 0.0001f
            ? (dir.Y > 0 ? Matrix4x4.Identity : Matrix4x4.CreateRotationX(MathF.PI))
            : Matrix4x4.CreateFromAxisAngle(axis / al, MathF.Acos(Math.Clamp(dir.Y, -1, 1)));
    }

    /// <summary>Cylinder from point a to point b.</summary>
    public static void Rod(Vector3 a, Vector3 b, float radius, Color c, float emissive = 0)
    {
        var d = b - a;
        float len = d.Length();
        if (len < 0.001f) return;
        int tier = Tier(Vector3.Transform((a + b) * 0.5f, _parent), MathF.Max(radius, len * 0.5f));
        Draw(Cylinders[tier], Matrix4x4.CreateScale(radius, len, radius) * AlignY(d / len) * Matrix4x4.CreateTranslation(a), c, emissive);
    }

    public static void Ball(Vector3 center, Vector3 radii, Color c, float emissive = 0)
    {
        int tier = Tier(Vector3.Transform(center, _parent), MathF.Max(radii.X, MathF.Max(radii.Y, radii.Z)));
        Draw(Spheres[tier], Matrix4x4.CreateScale(radii) * Matrix4x4.CreateTranslation(center), c, emissive);
    }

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
