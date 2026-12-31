using System.Linq;
using Content.Client._Technovoid.Tattoo.Canvas;
using Robust.Client.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooTones : IDisposable
{
    private const float Loudest = 1.5f;
    private const float Idle = 0.8f;
    private const float Tune = 126f;
    private const float Sag = 15f;
    private const float SagPerDot = 1.1f;
    private const float RubLow = 0.85f;
    private const float RubSpan = 0.9f;
    private const float RubGain = 2.5f;
    private const float FlashFade = 4f;

    private static readonly Dictionary<TattooNoise, SoundPathSpecifier> Noises = new()
    {
        [TattooNoise.Click] = new SoundPathSpecifier("/Audio/_LuaM/Tattoo/click.ogg"),
        [TattooNoise.Drop] = new SoundPathSpecifier("/Audio/_LuaM/Tattoo/drop.ogg"),
        [TattooNoise.Paper] = new SoundPathSpecifier("/Audio/_LuaM/Tattoo/paper.ogg"),
        [TattooNoise.Wipe] = new SoundPathSpecifier("/Audio/_LuaM/Tattoo/wipe.ogg"),
        [TattooNoise.Spray] = new SoundPathSpecifier("/Audio/_LuaM/Tattoo/spray.ogg"),
    };

    private readonly AudioSystem _audio;
    private readonly TattooLoop _machine;
    private readonly TattooLoop _needle;
    private readonly TattooLoop _cloth;
    private float _flash;

    public float Volume;
    public bool Muted;

    public TattooTones(IEntityManager entities)
    {
        _audio = entities.System<AudioSystem>();
        _machine = new TattooLoop(entities, _audio, "/Audio/_LuaM/Tattoo/machine.ogg");
        _needle = new TattooLoop(entities, _audio, "/Audio/_LuaM/Tattoo/needle.ogg");
        _cloth = new TattooLoop(entities, _audio, "/Audio/_LuaM/Tattoo/cloth.ogg");
    }

    private float Loudness => Muted ? 0f : Volume * Volume * Loudest;

    public float Level => Loudness <= 0f ? 0f : Math.Clamp(new[] { _machine.Share, _needle.Share, _cloth.Share, _flash }.Max(), 0f, 1f);

    public void Update(float seconds, bool on, bool contact, int thickness, float rub)
    {
        var sag = (Tune - Sag - thickness * SagPerDot) / Tune;
        _machine.Update(seconds, on && !contact ? Idle : 0f, 1f, Loudness);
        _needle.Update(seconds, on && contact ? 1f : 0f, sag, Loudness);
        _cloth.Update(seconds, Math.Min(1f, rub * RubGain), RubLow + rub * RubSpan, Loudness);
        _flash = MathF.Max(0f, _flash - seconds * FlashFade);
    }

    public void Play(TattooNoise noise)
    {
        if (Loudness <= 0f)
            return;
        _flash = 0.7f;
        _audio.PlayGlobal(Noises[noise], Filter.Local(), false, AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(Loudness)));
    }

    public void Dispose()
    {
        _machine.Stop();
        _needle.Stop();
        _cloth.Stop();
    }
}

public sealed class TattooLoop(IEntityManager entities, AudioSystem audio, string path)
{
    private const float Speed = 28f;
    private const float Silence = 0.004f;

    private EntityUid? _stream;
    private float _pitch = 1f;

    public float Share { get; private set; }

    public void Update(float seconds, float share, float pitch, float loudness)
    {
        var step = MathF.Min(1f, seconds * Speed);
        Share += (share - Share) * step;
        _pitch += (pitch - _pitch) * step;
        if (Share < Silence && share <= 0f)
        {
            Share = 0f;
            Stop();
            return;
        }
        if (_stream == null || !entities.EntityExists(_stream))
            _stream = audio.PlayGlobal(new SoundPathSpecifier(path), Filter.Local(), false, AudioParams.Default.WithLoop(true).WithVolume(float.NegativeInfinity))?.Entity;
        if (_stream is not { } stream || !entities.TryGetComponent<AudioComponent>(stream, out var sound))
            return;
        audio.SetVolume(stream, SharedAudioSystem.GainToVolume(Share * loudness), sound);
        IAudioSource source = sound;
        source.Pitch = _pitch;
    }

    public void Stop() => _stream = audio.Stop(_stream);
}
