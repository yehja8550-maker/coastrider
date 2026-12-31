# Coast Rider - one-way highway arcade riding (C# / .NET 8 / Raylib-cs)

## Setup
You need the .NET 8 SDK. "8.0.13" is the .NET *runtime* version; SDK 8.0.406 ships with it
(any 8.0.x SDK works). Check with `dotnet --info`.

### Option A - use the downloaded project
    cd CoastRider
    dotnet restore
    dotnet run -c Release

### Option B - create it from scratch
    dotnet new console -n CoastRider -f net8.0
    cd CoastRider
    dotnet add package Raylib-cs --version 7.0.2

Then copy every file and folder from this project over the new one (replace `Program.cs`
and `CoastRider.csproj` - the latter enables `AllowUnsafeBlocks`), and:

    dotnet run -c Release

Developer flag (start far down the road): `dotnet run -c Release -- --km 120`

Needs an OpenGL 3.3 GPU. Raylib-cs bundles the native raylib library for Windows, Linux and macOS.

## Controls
| Key | Action |
|---|---|
| W / S | Accelerate / brake |
| A / D | Steer and lean across 5 lanes |
| Space | Wheelie (add W to climb higher for more points; over 66 degrees you loop out) |
| Space + S | Stoppie |
| 1 2 3 4 (top row) | Side sit, No hands, Seat stand, Superman (press again to stop; needs 20 km/h) |
| H | Horn |
| C, or F2 / F3 / F4 | Cycle camera, or 1st person / close chase / far chase |
| G | Garage |
| O or F1 | Graphics settings |
| P or Esc | Pause |
| R | Restart run |
| F9 | Test mode: ride any bike; best points and unlocks are frozen |

## Scoring and unlocks
- Points come from wheelies, stoppies, the four stunts (stacked stunts x1.5), tailing close,
  high speed, near-miss overtakes (chained into a combo) and a small amount for distance.
- Unlocks use your highest points reached and are permanent.
- A crash costs 15% of current points and ends the combo.

| Bike | Points |
|---|---|
| Vespa PX 150 | 0 |
| Halawa Alicanto 150cc | 25,000 |
| Champ CM100 100cc | 50,000 |
| Scooter 150cc | 75,000 |
| Yamaha YZF-R15 155cc | 125,000 |
| Harley-Davidson Fat Boy 114 | 250,000 |
| Kawasaki Ninja ZX-10R | 500,000 |
| BMW M 1000 RR | 1,250,000 |

Bike figures are arcade tuning values, not manufacturer data. Bikes are stylised models built
from primitives, not licensed likenesses.

## Saves
`settings.json` (Save / Load buttons) and `progress.json` are stored in your local application
data folder: `%LOCALAPPDATA%\CoastRider` on Windows, `~/.local/share/CoastRider` on Linux.

## Where to refine things
| What | File |
|---|---|
| Bike stats, proportions, colours, engine pitch | `Vehicles/BikeCatalog.cs` |
| Bike shapes (swap in .glb models here) | `Vehicles/BikeModel.cs` |
| Rider poses | `Vehicles/RiderModel.cs` (`RiderPose.For`) |
| Riding physics, wheelie balance | `Vehicles/PlayerBike.cs` |
| Traffic behaviour and density | `Traffic/TrafficAI.cs` |
| Point values | `Core/ScoreSystem.cs` |
| Road width, bends | `World/Highway.cs` |
| Buildings, coast, props | `World/Scenery.cs` |
| Camera offsets and FOV | `Cameras/CameraRig.cs` |
| Lighting, water, sky, bloom | `Rendering/Shaders.cs` |

## How long distances stay precise
The rider's position along the road is a `double`. Everything is drawn relative to the rider
(floating origin), so the GPU only ever sees small numbers. The road is streamed in 100 m chunks
generated from their index, so memory stays flat; the highway has no end.
