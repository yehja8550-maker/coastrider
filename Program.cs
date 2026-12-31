using CoastRider.Core;
using Raylib_cs;

// Optional developer flag:  dotnet run -- --km 120   (start 120 km down the highway)
Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.Msaa4xHint);
Raylib.InitWindow(1280, 720, "Coast Rider - One-Way Highway");
Raylib.SetWindowMinSize(960, 540);
Raylib.SetExitKey(KeyboardKey.Null);   // Esc opens the pause menu instead of quitting

using (var game = new Game())
{
    int km = Array.IndexOf(args, "--km");
    if (km >= 0 && km + 1 < args.Length && double.TryParse(args[km + 1], out var start))
    {
        game.Player.S = start * 1000;
        game.Traffic.Reset(game.Player.S, game.Graphics);
    }

    while (!Raylib.WindowShouldClose() && !game.Quit)
    {
        game.Update(Raylib.GetFrameTime());
        game.Draw();
    }
}

Raylib.CloseWindow();
