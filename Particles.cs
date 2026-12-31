using System.Numerics;
using CoastRider.Vehicles;
using Raylib_cs;

namespace CoastRider.Rendering;

/// <summary>
/// Pooled tyre spray and braking smoke. Particles live in render space: as the bike moves forward they
/// stream backwards past the camera, so they stay put on the road. Drawn through the instancing queue.
/// Alpha is quantised to a few levels so particles still batch into a handful of draw calls.
/// </summary>
public sealed class Particles
{
    private struct Puff
    {
        public Vector3 Pos, Vel;
        public float Age, Life, Size;
        public bool Smoke;
    }

    private const int Capacity = 240;
    private readonly Puff[] _puffs = new Puff[Capacity];
    private int _next;
    private float _spawnAcc;
    private readonly Random _rng = new(7);

    public int Live { get; private set; }

    /// <summary>Advances all puffs and emits new ones at the rear tyre. Pass paused = true to freeze.</summary>
    public void Update(float dt, PlayerBike player, Matrix4x4 bikeTransform, bool paused)
    {
        if (paused || dt <= 0) return;
        float speed = player.Speed;

        // Move existing puffs: they drift back with the road and rise and spread as they age.
        Live = 0;
        for (int i = 0; i < Capacity; i++)
        {
            ref var p = ref _puffs[i];
            if (p.Life <= 0) continue;
            p.Age += dt;
            if (p.Age >= p.Life) { p.Life = 0; continue; }
            p.Pos += (p.Vel + new Vector3(0, 0.25f, speed)) * dt;   // relative to the camera: road moves toward +Z
            p.Vel *= MathF.Pow(0.2f, dt);
            Live++;
        }

        // Emit: tyre spray above ~12 m/s, braking smoke when the rear is locked up, scaled by speed.
        if (player.Crashed) return;
        float rate = 0;
        if (speed > 12) rate += (speed - 12) * 1.6f * (MathF.Abs(player.LateralSpeed) > 1.5f ? 2.2f : 1f);
        if (player.Braking && speed > 6) rate += 18;
        if (rate <= 0) return;

        _spawnAcc += rate * dt;
        var rear = Vector3.Transform(BikeModel.P(0, 0.06f, -player.Spec.Wheelbase / 2), bikeTransform);
        while (_spawnAcc >= 1)
        {
            _spawnAcc -= 1;
            bool smoke = player.Braking && speed < 40 && _rng.NextDouble() < 0.6;
            ref var p = ref _puffs[_next];
            _next = (_next + 1) % Capacity;
            float jx = (float)(_rng.NextDouble() * 2 - 1) * 0.18f;
            p.Pos = rear + new Vector3(jx, 0, (float)(_rng.NextDouble() - 0.5) * 0.2f);
            p.Vel = new Vector3((float)(_rng.NextDouble() - 0.5) * 1.2f, 0.4f + (float)_rng.NextDouble() * 0.6f, 0);
            p.Age = 0;
            p.Life = smoke ? 1.4f + (float)_rng.NextDouble() * 0.6f : 0.55f + (float)_rng.NextDouble() * 0.35f;
            p.Size = smoke ? 0.22f : 0.09f;
            p.Smoke = smoke;
        }
    }

    /// <summary>Queues every live puff. Call inside a 3D pass; flushed by Gfx.FlushInstances.</summary>
    public void Draw()
    {
        for (int i = 0; i < Capacity; i++)
        {
            ref var p = ref _puffs[i];
            if (p.Life <= 0) continue;
            float t = p.Age / p.Life;
            float grow = 1f + t * (p.Smoke ? 3.5f : 2f);
            float fade = 1f - t;
            // quantised alpha: 4 levels -> few batches
            int a = fade > 0.75f ? 150 : fade > 0.5f ? 110 : fade > 0.25f ? 70 : 30;
            var c = p.Smoke ? new Color(96, 92, 90, a) : new Color(232, 228, 214, a);
            Gfx.InstancedBall(p.Pos, p.Size * grow, c);
        }
    }
}
