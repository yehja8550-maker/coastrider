using System.Numerics;
using Raylib_cs;

namespace CoastRider.Rendering;

/// <summary>
/// Sculpted surfaces: superellipsoids with analytic smooth normals. A roundness of 1 is an ellipsoid,
/// smaller values square off into soft-cornered boxes (0.3 = bodywork, 0.5 = cushions and tanks).
/// Meshes are unit-radius, built once per (tessellation level, roundness) and reused for every bike and rider.
/// </summary>
public static class Sculpt
{
    /// <summary>Tessellation levels: 0 = finest (close to the camera), 2 = coarsest (far away).</summary>
    public static (int Rings, int Segments) Level(int lod) => lod switch
    {
        0 => (26, 36),
        1 => (14, 20),
        _ => (8, 12),
    };

    private static readonly Dictionary<(int Lod, int Round), Mesh> Cache = new();

    public static Mesh Get(int lod, float roundness)
    {
        int round = (int)MathF.Round(roundness * 100);
        var key = (lod, round);
        if (!Cache.TryGetValue(key, out var mesh))
        {
            var (rings, segs) = Level(lod);
            mesh = Build(rings, segs, round / 100f);
            Cache[key] = mesh;
        }
        return mesh;
    }

    /// <summary>Signed power keeps the sign of the base: the usual superellipsoid building block.</summary>
    private static float SignPow(float v, float e) => MathF.Sign(v) * MathF.Pow(MathF.Abs(v), e);

    private static unsafe Mesh Build(int rings, int segs, float e)
    {
        // With equal exponents the surface is the Lame surface |x|^p + |y|^p + |z|^p = 1, p = 2/e.
        // The gradient of that implicit form is an exact outward normal, so shading stays smooth.
        float p = 2f / e;
        int vertCount = (rings + 1) * (segs + 1);
        var pos = new Vector3[vertCount];
        var nrm = new Vector3[vertCount];
        var uv = new Vector2[vertCount];

        int vi = 0;
        for (int i = 0; i <= rings; i++)
        {
            float th = -MathF.PI / 2 + MathF.PI * i / rings;        // latitude, pole to pole along Y
            float ct = MathF.Cos(th), st = MathF.Sin(th);
            for (int j = 0; j <= segs; j++)
            {
                float ph = -MathF.PI + MathF.Tau * j / segs;        // longitude around Y
                float cp = MathF.Cos(ph), sp = MathF.Sin(ph);
                float x = SignPow(ct, e) * SignPow(cp, e);
                float y = SignPow(st, e);
                float z = SignPow(ct, e) * SignPow(sp, e);
                pos[vi] = new Vector3(x, y, z);
                nrm[vi] = Vector3.Normalize(new Vector3(SignPow(x, p - 1), SignPow(y, p - 1), SignPow(z, p - 1)));
                uv[vi] = new Vector2((float)j / segs, (float)i / rings);
                vi++;
            }
        }

        var tris = new List<ushort>(rings * segs * 6);
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < segs; j++)
            {
                int a = i * (segs + 1) + j, b = a + 1, c = a + (segs + 1), d = c + 1;
                AddTriangle(tris, pos, nrm, a, c, b);
                AddTriangle(tris, pos, nrm, b, c, d);
            }

        var mesh = new Mesh(vertCount, tris.Count / 3);
        mesh.Vertices = Raylib.New<float>((uint)vertCount * 3);
        mesh.Normals = Raylib.New<float>((uint)vertCount * 3);
        mesh.TexCoords = Raylib.New<float>((uint)vertCount * 2);
        mesh.Indices = Raylib.New<ushort>((uint)tris.Count);
        for (int k = 0; k < vertCount; k++)
        {
            mesh.Vertices[k * 3] = pos[k].X; mesh.Vertices[k * 3 + 1] = pos[k].Y; mesh.Vertices[k * 3 + 2] = pos[k].Z;
            mesh.Normals[k * 3] = nrm[k].X; mesh.Normals[k * 3 + 1] = nrm[k].Y; mesh.Normals[k * 3 + 2] = nrm[k].Z;
            mesh.TexCoords[k * 2] = uv[k].X; mesh.TexCoords[k * 2 + 1] = uv[k].Y;
        }
        for (int k = 0; k < tris.Count; k++) mesh.Indices[k] = tris[k];
        Raylib.UploadMesh(ref mesh, false);
        return mesh;
    }

    /// <summary>Adds a triangle wound counter-clockwise as seen from outside (raylib culls back faces).</summary>
    private static void AddTriangle(List<ushort> tris, Vector3[] pos, Vector3[] nrm, int a, int b, int c)
    {
        var cross = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
        if (Vector3.Dot(cross, nrm[a] + nrm[b] + nrm[c]) < 0) (b, c) = (c, b);
        tris.Add((ushort)a); tris.Add((ushort)b); tris.Add((ushort)c);
    }
}
