using System.Numerics;
using CoastRider.Rendering;
using Raylib_cs;

namespace CoastRider.World;

/// <summary>
/// Heightmap beach and dunes on the sea side. The height is evaluated on the GPU (Shaders.LitVs, mode 4)
/// over a flat grid, so one instanced draw covers the whole shoreline. Each tile is 12 m of road, and it is
/// sheared to follow the bends exactly the way the road itself is placed.
/// </summary>
public static unsafe class Terrain
{
    public const float TileLength = 12;
    private const float X0 = 11.5f, X1 = 36f;     // lateral extent: from the promenade out past the surf
    private const int Columns = 25, Rows = 6;
    public static readonly Color Sand = new(226, 196, 140, 255);

    private static Mesh _tile;
    private static bool _built;

    private static void Build()
    {
        // Local frame: x = lateral road metres (unrotated), z = -t metres along the road (render forward is -Z).
        int verts = (Columns + 1) * (Rows + 1);
        _tile = new Mesh(verts, Columns * Rows * 2);
        _tile.Vertices = Raylib.New<float>((uint)verts * 3);
        _tile.Normals = Raylib.New<float>((uint)verts * 3);
        _tile.TexCoords = Raylib.New<float>((uint)verts * 2);
        _tile.Indices = Raylib.New<ushort>((uint)_tile.TriangleCount * 3);
        int v = 0;
        for (int r = 0; r <= Rows; r++)
            for (int c = 0; c <= Columns; c++, v++)
            {
                _tile.Vertices[v * 3] = X0 + (X1 - X0) * c / Columns;
                _tile.Vertices[v * 3 + 1] = 0;
                _tile.Vertices[v * 3 + 2] = -TileLength * r / Rows;
                _tile.Normals[v * 3] = 0; _tile.Normals[v * 3 + 1] = 1; _tile.Normals[v * 3 + 2] = 0;
                _tile.TexCoords[v * 2] = (float)c / Columns;
                _tile.TexCoords[v * 2 + 1] = (float)r / Rows;
            }
        int k = 0;
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Columns; c++)
            {
                int a = r * (Columns + 1) + c, b = a + 1, cc = a + (Columns + 1), d = cc + 1;
                // counter-clockwise seen from above (raylib culls back faces)
                _tile.Indices[k++] = (ushort)a; _tile.Indices[k++] = (ushort)b; _tile.Indices[k++] = (ushort)cc;
                _tile.Indices[k++] = (ushort)b; _tile.Indices[k++] = (ushort)d; _tile.Indices[k++] = (ushort)cc;
            }
        Raylib.UploadMesh(ref _tile, false);
    }

    /// <summary>Draws the shoreline for the road between the player and the view distance. Not drawn into shadows.</summary>
    public static void Draw(double playerS, int viewDistance)
    {
        if (!_built) { Build(); _built = true; }
        double start = Math.Floor((playerS - 40) / TileLength) * TileLength;
        for (double s = start; s < playerS + viewDistance; s += TileLength)
            // same placement as the road and scenery, so the shoreline follows every bend exactly
            Gfx.QueueMesh(_tile, Highway.Place(0, s), Sand, 0, 4);
    }
}
