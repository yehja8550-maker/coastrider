using Raylib_cs;

namespace CoastRider.Vehicles;

public enum BikeStyle { ClassicScooter, Commuter, ModernScooter, Sport, Cruiser, Superbike }

/// <summary>
/// Everything that makes a bike different. REFINE STATS AND MODELS HERE.
/// Model units are metres; "F" = forward from the middle of the wheelbase, "Y" = up from the road.
/// </summary>
public sealed record BikeSpec
{
    public required string Name { get; init; }
    public required string Engine { get; init; }
    public required int UnlockPoints { get; init; }
    public required BikeStyle Style { get; init; }

    // Performance
    public required float TopSpeedKmh { get; init; }
    public required float Acceleration { get; init; }   // m/s² from standstill
    public required float Braking { get; init; }        // m/s²
    public required float Steering { get; init; }       // max lateral m/s
    public required float Response { get; init; }       // how quickly it changes direction (1/s)
    public required float MaxLeanDeg { get; init; }
    public float WheelieEase { get; init; } = 1f;       // higher = front lifts/climbs faster

    // Engine sound
    public required float IdleHz { get; init; }
    public required float RedlineHz { get; init; }
    public required int Gears { get; init; }            // 1 = CVT (automatic scooter)
    public float Rumble { get; init; }                  // 0..1, lumpy V-twin character

    // Proportions
    public required float Wheelbase { get; init; }
    public required float WheelRadius { get; init; }
    public required float TireWidth { get; init; }
    public required float SeatY { get; init; }
    public required float SeatF { get; init; }
    public required float BarY { get; init; }
    public required float BarF { get; init; }
    public required float BarHalfWidth { get; init; }
    public required float PegY { get; init; }
    public required float PegF { get; init; }
    public required float RiderLean { get; init; }      // torso lean in radians (+ = forward)

    public required Color Body { get; init; }
    public required Color Trim { get; init; }
}

public static class BikeCatalog
{
    public static readonly IReadOnlyList<BikeSpec> All = new[]
    {
        new BikeSpec
        {
            Name = "Vespa PX 150", Engine = "150cc 2-stroke", UnlockPoints = 0, Style = BikeStyle.ClassicScooter,
            TopSpeedKmh = 95, Acceleration = 4.2f, Braking = 9, Steering = 4.6f, Response = 6.0f, MaxLeanDeg = 28,
            IdleHz = 34, RedlineHz = 128, Gears = 4, WheelieEase = 0.9f,
            Wheelbase = 1.28f, WheelRadius = 0.23f, TireWidth = 0.11f, SeatY = 0.80f, SeatF = -0.28f,
            BarY = 1.06f, BarF = 0.36f, BarHalfWidth = 0.34f, PegY = 0.34f, PegF = 0.20f, RiderLean = 0.06f,
            Body = new Color(140, 214, 196, 255), Trim = new Color(236, 232, 218, 255),
        },
        new BikeSpec
        {
            Name = "Halawa Alicanto 150cc", Engine = "150cc single", UnlockPoints = 25_000, Style = BikeStyle.Commuter,
            TopSpeedKmh = 115, Acceleration = 5.0f, Braking = 9.5f, Steering = 5.2f, Response = 7.0f, MaxLeanDeg = 34,
            IdleHz = 32, RedlineHz = 140, Gears = 5,
            Wheelbase = 1.32f, WheelRadius = 0.30f, TireWidth = 0.11f, SeatY = 0.82f, SeatF = -0.22f,
            BarY = 1.06f, BarF = 0.34f, BarHalfWidth = 0.36f, PegY = 0.38f, PegF = 0.02f, RiderLean = 0.16f,
            Body = new Color(196, 36, 48, 255), Trim = new Color(30, 30, 36, 255),
        },
        new BikeSpec
        {
            Name = "Champ CM100 100cc", Engine = "100cc single", UnlockPoints = 50_000, Style = BikeStyle.Commuter,
            TopSpeedKmh = 105, Acceleration = 4.8f, Braking = 9, Steering = 7.0f, Response = 9.5f, MaxLeanDeg = 36,
            IdleHz = 40, RedlineHz = 172, Gears = 4, WheelieEase = 1.25f,
            Wheelbase = 1.21f, WheelRadius = 0.28f, TireWidth = 0.08f, SeatY = 0.77f, SeatF = -0.20f,
            BarY = 1.00f, BarF = 0.30f, BarHalfWidth = 0.33f, PegY = 0.34f, PegF = 0.02f, RiderLean = 0.10f,
            Body = new Color(36, 66, 150, 255), Trim = new Color(200, 204, 214, 255),
        },
        new BikeSpec
        {
            Name = "Scooter 150cc", Engine = "150cc CVT", UnlockPoints = 75_000, Style = BikeStyle.ModernScooter,
            TopSpeedKmh = 118, Acceleration = 5.8f, Braking = 10, Steering = 7.6f, Response = 10f, MaxLeanDeg = 32,
            IdleHz = 46, RedlineHz = 118, Gears = 1,
            Wheelbase = 1.34f, WheelRadius = 0.25f, TireWidth = 0.13f, SeatY = 0.82f, SeatF = -0.25f,
            BarY = 1.10f, BarF = 0.38f, BarHalfWidth = 0.35f, PegY = 0.34f, PegF = 0.24f, RiderLean = 0.04f,
            Body = new Color(245, 150, 30, 255), Trim = new Color(40, 42, 52, 255),
        },
        new BikeSpec
        {
            Name = "Yamaha YZF-R15 155cc", Engine = "155cc VVA single", UnlockPoints = 125_000, Style = BikeStyle.Sport,
            TopSpeedKmh = 145, Acceleration = 6.8f, Braking = 11.5f, Steering = 7.4f, Response = 9.5f, MaxLeanDeg = 46,
            IdleHz = 42, RedlineHz = 215, Gears = 6,
            Wheelbase = 1.33f, WheelRadius = 0.31f, TireWidth = 0.14f, SeatY = 0.81f, SeatF = -0.24f,
            BarY = 0.93f, BarF = 0.36f, BarHalfWidth = 0.29f, PegY = 0.40f, PegF = -0.18f, RiderLean = 0.62f,
            Body = new Color(20, 70, 200, 255), Trim = new Color(210, 240, 70, 255),
        },
        new BikeSpec
        {
            Name = "Harley-Davidson Fat Boy 114", Engine = "1868cc V-twin", UnlockPoints = 250_000, Style = BikeStyle.Cruiser,
            TopSpeedKmh = 250, Acceleration = 8.0f, Braking = 9.5f, Steering = 3.8f, Response = 3.6f, MaxLeanDeg = 30,
            IdleHz = 18, RedlineHz = 80, Gears = 6, Rumble = 0.85f, WheelieEase = 0.65f,
            Wheelbase = 1.67f, WheelRadius = 0.34f, TireWidth = 0.24f, SeatY = 0.66f, SeatF = -0.28f,
            BarY = 1.10f, BarF = 0.28f, BarHalfWidth = 0.46f, PegY = 0.34f, PegF = 0.52f, RiderLean = -0.08f,
            Body = new Color(24, 24, 30, 255), Trim = new Color(214, 218, 226, 255),
        },
        new BikeSpec
        {
            Name = "Kawasaki Ninja ZX-10R", Engine = "998cc inline-four", UnlockPoints = 500_000, Style = BikeStyle.Superbike,
            TopSpeedKmh = 299, Acceleration = 12.5f, Braking = 14, Steering = 7.9f, Response = 9f, MaxLeanDeg = 52,
            IdleHz = 44, RedlineHz = 300, Gears = 6, WheelieEase = 1.2f,
            Wheelbase = 1.45f, WheelRadius = 0.32f, TireWidth = 0.19f, SeatY = 0.83f, SeatF = -0.28f,
            BarY = 0.92f, BarF = 0.40f, BarHalfWidth = 0.30f, PegY = 0.43f, PegF = -0.24f, RiderLean = 0.72f,
            Body = new Color(96, 210, 40, 255), Trim = new Color(24, 26, 30, 255),
        },
        new BikeSpec
        {
            Name = "BMW M 1000 RR", Engine = "999cc inline-four", UnlockPoints = 1_250_000, Style = BikeStyle.Superbike,
            TopSpeedKmh = 314, Acceleration = 13.6f, Braking = 15.5f, Steering = 8.6f, Response = 9.8f, MaxLeanDeg = 55,
            IdleHz = 48, RedlineHz = 325, Gears = 6, WheelieEase = 1.15f,
            Wheelbase = 1.46f, WheelRadius = 0.32f, TireWidth = 0.20f, SeatY = 0.84f, SeatF = -0.30f,
            BarY = 0.91f, BarF = 0.41f, BarHalfWidth = 0.30f, PegY = 0.45f, PegF = -0.26f, RiderLean = 0.76f,
            Body = new Color(244, 246, 250, 255), Trim = new Color(20, 80, 200, 255),
        },
    };
}
