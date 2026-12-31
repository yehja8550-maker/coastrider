using System.Numerics;
using CoastRider.Settings;
using Raylib_cs;

namespace CoastRider.Rendering;

/// <summary>Owns render targets: shadow map, scene buffer (sharpness) and bloom chain (glow).</summary>
public sealed unsafe class Renderer
{
    public static readonly Vector3 SunDir = Vector3.Normalize(new Vector3(0.45f, 0.72f, -0.3f));
    public static readonly Vector3 FogColor = new(0.96f, 0.70f, 0.56f);

    private RenderTexture2D _scene, _bloomA, _bloomB;
    private RenderTexture2D _shadow;
    private int _shadowSize, _sceneW, _sceneH;
    private readonly Shader _bright, _blur, _composite;

    public Renderer()
    {
        _bright = Raylib.LoadShaderFromMemory(null, Shaders.BrightFs);
        _blur = Raylib.LoadShaderFromMemory(null, Shaders.BlurFs);
        _composite = Raylib.LoadShaderFromMemory(null, Shaders.CompositeFs);
    }

    private static int Loc(Shader s, string n) => Raylib.GetShaderLocation(s, n);
    private static void Set(Shader s, string n, float v) => Raylib.SetShaderValue(s, Loc(s, n), v, ShaderUniformDataType.Float);
    private static void Set(Shader s, string n, int v) => Raylib.SetShaderValue(s, Loc(s, n), v, ShaderUniformDataType.Int);
    private static void Set(Shader s, string n, Vector2 v) => Raylib.SetShaderValue(s, Loc(s, n), v, ShaderUniformDataType.Vec2);
    private static void Set(Shader s, string n, Vector3 v) => Raylib.SetShaderValue(s, Loc(s, n), v, ShaderUniformDataType.Vec3);

    private void EnsureTargets(GraphicsSettings g)
    {
        float scale = g.Sharpness switch { Quality.Low => 0.55f, Quality.Medium => 1f, _ => 1.4f };
        int w = Math.Max(320, (int)(Raylib.GetRenderWidth() * scale));
        int h = Math.Max(180, (int)(Raylib.GetRenderHeight() * scale));
        if (w != _sceneW || h != _sceneH)
        {
            if (_sceneW != 0)
            {
                Raylib.UnloadRenderTexture(_scene);
                Raylib.UnloadRenderTexture(_bloomA);
                Raylib.UnloadRenderTexture(_bloomB);
            }
            _sceneW = w; _sceneH = h;
            _scene = Raylib.LoadRenderTexture(w, h);
            _bloomA = Raylib.LoadRenderTexture(w / 4, h / 4);
            _bloomB = Raylib.LoadRenderTexture(w / 4, h / 4);
            foreach (var t in new[] { _scene.Texture, _bloomA.Texture, _bloomB.Texture })
            {
                Raylib.SetTextureFilter(t, TextureFilter.Bilinear);
                Raylib.SetTextureWrap(t, TextureWrap.Clamp);
            }
        }

        int size = g.Shadows switch { ShadowQuality.Off => 0, ShadowQuality.Low => 1024, _ => 2048 };
        if (size != _shadowSize)
        {
            if (_shadowSize != 0)
            {
                Rlgl.UnloadFramebuffer(_shadow.Id);
                Rlgl.UnloadTexture(_shadow.Depth.Id);
            }
            _shadowSize = size;
            if (size != 0) _shadow = LoadShadowMap(size);
        }
    }

    private static RenderTexture2D LoadShadowMap(int size)
    {
        var t = new RenderTexture2D { Id = Rlgl.LoadFramebuffer() };
        t.Texture.Width = size;
        t.Texture.Height = size;
        Rlgl.EnableFramebuffer(t.Id);
        t.Depth.Id = Rlgl.LoadTextureDepth(size, size, 0);
        t.Depth.Width = size;
        t.Depth.Height = size;
        t.Depth.Mipmaps = 1;
        Rlgl.FramebufferAttach(t.Id, t.Depth.Id, FramebufferAttachType.Depth, FramebufferAttachTextureType.Texture2D, 0);
        if (!(bool)Rlgl.FramebufferComplete(t.Id)) Console.WriteLine("Shadow framebuffer incomplete");
        Rlgl.DisableFramebuffer();
        return t;
    }

    /// <summary>
    /// Renders one frame of 3D into the current back buffer. Call between BeginDrawing/EndDrawing.
    /// blur: 0..1 speed amount, drives the radial speed blur (motion blur).
    /// </summary>
    public void Render(GraphicsSettings g, Camera3D cam, float time, float scroll, float blur,
        Action drawShadowCasters, Action drawWorld)
    {
        EnsureTargets(g);
        var lit = Gfx.Lit;
        Gfx.ViewPos = cam.Position;
        Matrix4x4 lightVP = Matrix4x4.Identity;

        if (_shadowSize != 0)
        {
            var focus = new Vector3(0, 0, -18);
            var light = new Camera3D(focus + SunDir * 90, focus, Vector3.UnitY,
                g.Shadows == ShadowQuality.High ? 72 : 48, CameraProjection.Orthographic);
            Rlgl.SetClipPlanes(1, 220);
            Raylib.BeginTextureMode(_shadow);
            Raylib.ClearBackground(Color.White);
            Raylib.BeginMode3D(light);
            var view = Rlgl.GetMatrixModelview();
            var proj = Rlgl.GetMatrixProjection();
            Gfx.DepthPass = true;
            drawShadowCasters();
            Gfx.FlushInstances();
            Gfx.DepthPass = false;
            Raylib.EndMode3D();
            Raylib.EndTextureMode();
            lightVP = Raymath.MatrixMultiply(view, proj);
        }

        // Effects quality: how many light-shaft samples per pixel, and how thick the height haze is.
        int shaftSteps = g.Effects switch { Quality.Low => 0, Quality.Medium => 6, _ => 12 };
        float haze = g.Effects switch { Quality.Low => 0f, Quality.Medium => 0.0012f, _ => 0.0016f };

        Set(lit, "viewPos", cam.Position);
        Set(lit, "sunDir", SunDir);
        Set(lit, "fogColor", FogColor);
        Set(lit, "fogEnd", (float)g.ViewDistance);
        Set(lit, "fogDensity", haze);
        Set(lit, "volSteps", shaftSteps);
        Set(lit, "time", time % 1000f);
        Set(lit, "scroll", scroll);
        Set(lit, "shadowsOn", _shadowSize != 0 ? 1 : 0);
        if (_shadowSize != 0)
        {
            Raylib.SetShaderValueMatrix(lit, Loc(lit, "lightVP"), lightVP);
            Set(lit, "shadowTexel", 1f / _shadowSize);
            int slot = 10;
            Rlgl.EnableShader(lit.Id);
            Rlgl.ActiveTextureSlot(slot);
            Rlgl.EnableTexture(_shadow.Depth.Id);
            Rlgl.SetUniform(Loc(lit, "shadowMap"), &slot, (int)ShaderUniformDataType.Int, 1);
            Rlgl.ActiveTextureSlot(0);
        }

        Rlgl.SetClipPlanes(0.08, g.ViewDistance + 300);
        Raylib.BeginTextureMode(_scene);
        Raylib.ClearBackground(Color.Black);
        Raylib.BeginMode3D(cam);
        Rlgl.DisableColorBlend();
        Gfx.SkyDome(cam.Position, g.ViewDistance + 150);
        drawWorld();
        Gfx.FlushInstances();
        Raylib.EndMode3D();
        Rlgl.EnableColorBlend();
        Raylib.EndTextureMode();

        if (g.Glow)
        {
            Set(_bright, "texel", new Vector2(1f / _sceneW, 1f / _sceneH));
            Pass(_scene.Texture, _bloomA, _bright);
            for (int i = 1; i <= 2; i++)
            {
                Set(_blur, "dir", new Vector2(i * 1.2f / _bloomA.Texture.Width, 0));
                Pass(_bloomA.Texture, _bloomB, _blur);
                Set(_blur, "dir", new Vector2(0, i * 1.2f / _bloomA.Texture.Height));
                Pass(_bloomB.Texture, _bloomA, _blur);
            }
        }

        // radial speed blur only when the effects setting allows it; the amount follows the bike's speed
        float radial = g.Effects == Quality.Low ? 0f : 0.03f * Math.Clamp(blur, 0, 1) * (g.Effects == Quality.High ? 1f : 0.6f);
        Set(_composite, "texel", new Vector2(1f / _sceneW, 1f / _sceneH));
        Set(_composite, "sharpen", g.Sharpness == Quality.High ? 0.35f : 0f);
        Set(_composite, "glow", g.Glow ? 1.5f : 0f);
        Set(_composite, "radial", radial);
        Raylib.BeginShaderMode(_composite);
        Raylib.SetShaderValueTexture(_composite, Loc(_composite, "bloomTex"), _bloomA.Texture);
        Raylib.DrawTexturePro(_scene.Texture, new Rectangle(0, 0, _sceneW, -_sceneH),
            new Rectangle(0, 0, Raylib.GetScreenWidth(), Raylib.GetScreenHeight()), Vector2.Zero, 0, Color.White);
        Raylib.EndShaderMode();
    }

    private static void Pass(Texture2D src, RenderTexture2D dst, Shader shader)
    {
        Raylib.BeginTextureMode(dst);
        Raylib.BeginShaderMode(shader);
        Raylib.DrawTexturePro(src, new Rectangle(0, 0, src.Width, -src.Height),
            new Rectangle(0, 0, dst.Texture.Width, dst.Texture.Height), Vector2.Zero, 0, Color.White);
        Raylib.EndShaderMode();
        Raylib.EndTextureMode();
    }
}
