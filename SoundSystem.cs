using CoastRider.Vehicles;
using Raylib_cs;

namespace CoastRider.Audio;

/// <summary>Fully synthesised audio (no asset files): engine, horn, whoosh, crash, unlock chime.</summary>
public sealed unsafe class SoundSystem : IDisposable
{
    private const int Rate = 44100, Block = 2048;
    private readonly bool _ok;
    private AudioStream _engine;
    private Sound _horn, _whoosh, _crash, _chime;
    private readonly short[] _buffer = new short[Block];
    private double _phase, _wind;
    private float _hz = 30, _vol;
    private readonly Random _r = new(7);

    public SoundSystem()
    {
        Raylib.InitAudioDevice();
        _ok = Raylib.IsAudioDeviceReady();
        if (!_ok) { Console.WriteLine("No audio device - running silent."); return; }
        Raylib.SetAudioStreamBufferSizeDefault(Block);
        _engine = Raylib.LoadAudioStream(Rate, 16, 1);
        Raylib.PlayAudioStream(_engine);

        _horn = Make(0.55f, (t, d) => (MathF.Sign(MathF.Sin(MathF.Tau * 415 * t)) + MathF.Sign(MathF.Sin(MathF.Tau * 523 * t)))
                                      * 0.16f * MathF.Min(1, MathF.Min(t, d - t) * 60));
        float lp = 0;
        _whoosh = Make(0.35f, (t, d) => { lp += ((float)_r.NextDouble() * 2 - 1 - lp) * 0.12f; return lp * MathF.Sin(MathF.PI * t / d) * 0.9f; });
        _crash = Make(0.9f, (t, d) => (((float)_r.NextDouble() * 2 - 1) * 0.55f + MathF.Sin(MathF.Tau * 70 * t) * 0.35f) * MathF.Exp(-4 * t));
        _chime = Make(0.8f, (t, d) =>
        {
            float f = t < 0.15f ? 523 : t < 0.3f ? 659 : t < 0.45f ? 784 : 1047;
            return MathF.Sin(MathF.Tau * f * t) * 0.3f * MathF.Min(1, (d - t) * 3);
        });
    }

    private static Sound Make(float seconds, Func<float, float, float> f)
    {
        int n = (int)(seconds * Rate);
        var data = new short[n];
        for (int i = 0; i < n; i++) data[i] = (short)(Math.Clamp(f(i / (float)Rate, seconds), -1, 1) * 32000);
        fixed (short* p = data)
        {
            var wave = new Wave { SampleCount = (uint)n, SampleRate = Rate, SampleSize = 16, Channels = 1, Data = p };
            return Raylib.LoadSoundFromWave(wave);   // copies the samples
        }
    }

    public void Horn() { if (_ok && !Raylib.IsSoundPlaying(_horn)) Raylib.PlaySound(_horn); }
    public void Whoosh() { if (_ok) Raylib.PlaySound(_whoosh); }
    public void Crash() { if (_ok) Raylib.PlaySound(_crash); }
    public void Chime() { if (_ok) Raylib.PlaySound(_chime); }

    /// <summary>Call every frame. Pitch follows a virtual gearbox built from the bike spec.</summary>
    public void Update(BikeSpec b, float speedKmh, bool throttle, bool muted)
    {
        if (!_ok) return;
        while (Raylib.IsAudioStreamProcessed(_engine))
        {
            float s = Math.Clamp(speedKmh / b.TopSpeedKmh, 0, 1);
            float revs;
            if (b.Gears <= 1) revs = throttle ? 0.35f + s * 0.65f : s * 0.8f;           // CVT
            else
            {
                float g = s * b.Gears;
                int gear = Math.Min((int)g, b.Gears - 1);
                revs = gear == 0 ? g * 0.85f : 0.42f + (g - gear) * 0.55f;
            }
            float targetHz = b.IdleHz + (b.RedlineHz - b.IdleHz) * Math.Clamp(revs, 0, 1);
            float targetVol = muted ? 0 : throttle ? 0.30f : 0.18f;
            for (int i = 0; i < Block; i++)
            {
                _hz += (targetHz - _hz) * 0.0012f;
                _vol += (targetVol - _vol) * 0.001f;
                _phase += _hz / Rate;
                if (_phase >= 64) _phase -= 64;
                float t = (float)(_phase % 1.0);
                float saw = 2 * t - 1;
                float tone = saw * 0.45f + MathF.Sin(MathF.Tau * t * 2) * 0.3f + (t < 0.18f ? 0.35f : -0.08f);
                if (b.Rumble > 0)    // uneven V-twin firing: "potato-potato"
                {
                    float c = (float)(_phase % 2.0);
                    float beat = MathF.Exp(-9 * (c % 1f)) + MathF.Exp(-9 * ((c + 1.28f) % 2f));
                    tone *= 1 - b.Rumble + b.Rumble * MathF.Min(1.6f, beat * 1.7f);
                }
                _wind += ((_r.NextDouble() * 2 - 1) - _wind) * 0.08;
                float wind = muted ? 0 : (float)_wind * s * speedKmh / 500f;
                _buffer[i] = (short)(Math.Clamp(tone * _vol + wind, -1, 1) * 30000);
            }
            fixed (short* p = _buffer) Raylib.UpdateAudioStream(_engine, p, Block);
        }
    }

    public void Dispose()
    {
        if (_ok)
        {
            Raylib.UnloadAudioStream(_engine);
            Raylib.UnloadSound(_horn);
            Raylib.UnloadSound(_whoosh);
            Raylib.UnloadSound(_crash);
            Raylib.UnloadSound(_chime);
        }
        Raylib.CloseAudioDevice();
    }
}
