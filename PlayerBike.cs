using System.Numerics;
using CoastRider.World;

namespace CoastRider.Vehicles;

public struct RideInput
{
    public bool Throttle, Brake, Left, Right, Space;
}

/// <summary>Player physics, wheelie/stoppie balance, stunt poses and crash/recovery.</summary>
public sealed class PlayerBike
{
    public BikeSpec Spec { get; private set; } = BikeCatalog.All[0];
    public double S;                 // metres along the highway (double: stays exact past 100 km)
    public float X = Highway.LaneCenter(2);
    public float Speed;              // m/s, never negative: the road is one-way
    public float LateralSpeed;
    public float Lean;               // radians, + = leaning right
    public float Pitch;              // radians, + = front wheel up, - = rear wheel up
    public float WheelSpin;
    public bool Wheelie, Stoppie, Braking;
    public float WheelieTime, StoppieTime;
    public Stunt Stunt = Stunt.None;
    public float StuntTime;
    public RiderPose Pose = RiderPose.For(BikeCatalog.All[0], Stunt.None);

    public bool Crashed;
    public float CrashTime, Invulnerable;
    public float CrashRoll, CrashSpin;
    private float _crashDir = 1;
    private float _wheelieAngle;

    public const float Deg = MathF.PI / 180;
    public float SpeedKmh => Speed * 3.6f;
    public float HalfWidth => 0.36f;
    public float HalfLength => Spec.Wheelbase / 2 + Spec.WheelRadius;

    public void SetBike(BikeSpec spec)
    {
        Spec = spec;
        Speed = MathF.Min(Speed, spec.TopSpeedKmh / 3.6f);
        Stunt = Stunt.None;
        Wheelie = Stoppie = false;
        Pitch = 0;
        Pose = RiderPose.For(spec, Stunt.None);
    }

    public void ToggleStunt(Stunt s)
    {
        if (Crashed) return;
        var next = Stunt == s ? Stunt.None : s;
        if (next != Stunt.None && SpeedKmh < 20) return;
        // hands-off poses can't be combined with balancing the bike
        if (next is Stunt.NoHands or Stunt.Superman && (Wheelie || Stoppie)) return;
        Stunt = next;
        StuntTime = 0;
    }

    public void Crash()
    {
        if (Crashed || Invulnerable > 0) return;
        Crashed = true;
        CrashTime = 0;
        _crashDir = LateralSpeed >= 0 ? 1 : -1;
        Stunt = Stunt.None;
        Wheelie = Stoppie = false;
    }

    private static float Damp(float a, float b, float rate, float dt) => b + (a - b) * MathF.Exp(-rate * dt);

    public void Update(float dt, RideInput input, bool smoothing)
    {
        Invulnerable = MathF.Max(0, Invulnerable - dt);
        if (Crashed) { UpdateCrash(dt); return; }

        float top = Spec.TopSpeedKmh / 3.6f;
        Braking = input.Brake;

        // ---- stunts that lift a wheel
        bool stoppieInput = input.Space && input.Brake;
        bool handsOn = Stunt is not (Stunt.NoHands or Stunt.Superman);

        if (!Stoppie && stoppieInput && handsOn && Speed > 5f && Pitch < 6 * Deg)
        {
            Stoppie = true; StoppieTime = 0; Wheelie = false;
        }
        if (Stoppie && (!stoppieInput || Speed < 2f || !handsOn)) Stoppie = false;

        if (!Wheelie && input.Space && !input.Brake && handsOn && Speed > 3f && Pitch > -6 * Deg)
        {
            Wheelie = true; WheelieTime = 0; _wheelieAngle = 30 * Deg; Stoppie = false;
        }
        if (Wheelie && (!input.Space || input.Brake || Speed < 2.5f || !handsOn)) Wheelie = false;

        float targetPitch = 0;
        if (Wheelie)
        {
            WheelieTime += dt;
            // Space alone holds a safe balance point; adding W climbs for more points but can loop out.
            if (input.Throttle && WheelieTime > 0.5f) _wheelieAngle += 15 * Deg * Spec.WheelieEase * dt;
            else _wheelieAngle = Damp(_wheelieAngle, 32 * Deg, 1.6f, dt);
            targetPitch = _wheelieAngle + MathF.Sin(WheelieTime * 3.3f) * 2.2f * Deg;
            if (_wheelieAngle > 66 * Deg) { Invulnerable = 0; Crash(); return; }
        }
        else if (Stoppie)
        {
            StoppieTime += dt;
            targetPitch = -MathF.Min(36 * Deg, 14 * Deg + StoppieTime * 30 * Deg);
        }
        Pitch = Damp(Pitch, targetPitch, Wheelie ? 7 * Spec.WheelieEase : 9, dt);

        // ---- longitudinal
        float drag = 0.35f + Speed * Speed * 0.0004f;
        if (input.Brake)
        {
            Speed -= Spec.Braking * (Stoppie ? 0.5f : 1f) * dt;
        }
        else if (input.Throttle)
        {
            float ratio = Speed / top;
            Speed += Spec.Acceleration * MathF.Max(0, 1 - ratio * ratio * ratio) * dt;
        }
        else
        {
            Speed -= drag * (Wheelie ? 0.3f : 1f) * dt;
        }
        Speed = Math.Clamp(Speed, 0, top);

        // ---- lateral: steering, lean
        float steer = (input.Right ? 1 : 0) - (input.Left ? 1 : 0);
        float authority = Stunt switch
        {
            Stunt.NoHands => 0.45f, Stunt.Standing => 0.55f, Stunt.Superman => 0.4f, Stunt.SideSit => 0.75f, _ => 1f,
        };
        if (Wheelie) authority *= 0.6f;
        if (Stoppie) authority *= 0.4f;
        float grip = Math.Clamp(Speed / 9f, 0, 1);   // no sideways sliding when stopped
        float targetLat = steer * Spec.Steering * authority * grip;
        LateralSpeed = Damp(LateralSpeed, targetLat, smoothing ? Spec.Response : Spec.Response * 2.5f, dt);
        X += LateralSpeed * dt;

        float limit = Highway.EdgeLimit - 0.4f;
        if (MathF.Abs(X) > limit)
        {
            X = Math.Clamp(X, -limit, limit);
            if (MathF.Abs(LateralSpeed) > 3.5f && Speed > 22) Speed *= 0.9f;
            LateralSpeed = 0;
            Speed = MathF.Max(0, Speed - Speed * 0.25f * dt);
        }

        float leanTarget = LateralSpeed / Spec.Steering * Spec.MaxLeanDeg * Deg * Math.Clamp(Speed / 14f, 0.2f, 1);
        Lean = Damp(Lean, leanTarget, Spec.Response * 1.2f, dt);

        S += Speed * dt;
        WheelSpin = (WheelSpin + Speed / Spec.WheelRadius * dt) % (MathF.Tau * 100);

        if (Stunt != Stunt.None)
        {
            StuntTime += dt;
            if (SpeedKmh < 12) Stunt = Stunt.None;
        }
        Pose = RiderPose.Lerp(Pose, RiderPose.For(Spec, Stunt), 1 - MathF.Exp(-9 * dt));
    }

    private void UpdateCrash(float dt)
    {
        CrashTime += dt;
        Speed = MathF.Max(0, Speed - 16 * dt);
        S += Speed * dt;
        X = Math.Clamp(X + _crashDir * Speed * 0.04f * dt, -Highway.EdgeLimit + 0.6f, Highway.EdgeLimit - 0.6f);
        CrashRoll = Damp(CrashRoll, _crashDir * 86 * Deg, 7, dt);
        CrashSpin += _crashDir * Speed * 0.12f * dt;
        Pitch = Damp(Pitch, 0, 5, dt);
    }

    public bool ReadyToRecover => Crashed && CrashTime > 2.8f;

    public void Recover()
    {
        Crashed = false;
        Speed = 8;
        LateralSpeed = 0;
        Lean = Pitch = CrashRoll = CrashSpin = 0;
        X = Highway.LaneCenter(Highway.LaneAt(X));
        Invulnerable = 2.5f;
        Pose = RiderPose.For(Spec, Stunt.None);
    }

    /// <summary>Full transform of the bike: pitch about the grounded wheel, lean, heading, position.</summary>
    public Matrix4x4 Transform()
    {
        var pivot = BikeModel.P(0, 0, Pitch >= 0 ? -Spec.Wheelbase / 2 : Spec.Wheelbase / 2);
        float roll = Crashed ? CrashRoll : Lean;
        float yaw = Crashed ? CrashSpin : -LateralSpeed / MathF.Max(12, Speed) * 0.5f;
        return Matrix4x4.CreateTranslation(-pivot)
             * Matrix4x4.CreateRotationX(Pitch)
             * Matrix4x4.CreateTranslation(pivot)
             * Matrix4x4.CreateRotationZ(-roll)
             * Matrix4x4.CreateRotationY(yaw)
             * Highway.Place(X, S);
    }
}
