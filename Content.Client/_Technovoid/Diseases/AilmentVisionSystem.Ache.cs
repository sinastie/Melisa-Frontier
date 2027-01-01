using Content.Shared._Technovoid.Diseases;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class AilmentVisionSystem
{
    private const float StabFade = 2.6f;
    private const float RunPace = 3f;

    private float _phase;
    private float _strain;
    private float _nextStab;
    private float _side = 1f;

    public float Pain { get; private set; }
    public float Beat { get; private set; }
    public float Stab { get; private set; }
    public float Twin { get; private set; }
    public float Side => _side;

    private void UpdateAche(EntityUid player, float frameTime)
    {
        UpdatePain(player, frameTime);
        var twin = Power(DiseaseVision.Twin);
        Twin = twin * (0.45f + 0.55f * Wave(0.21f, 2f)) + Stab * 0.5f;
    }

    private void UpdatePain(EntityUid player, float frameTime)
    {
        Stab = MathF.Max(0f, Stab - frameTime / StabFade);
        var power = Power(DiseaseVision.Ache);
        if (power <= 0f)
        {
            Pain = 0f;
            Beat = 0f;
            _strain = 0f;
            _nextStab = _random.NextFloat(6f, 18f);
            return;
        }

        var effort = Math.Clamp((CompOrNull<PhysicsComponent>(player)?.LinearVelocity.Length() ?? 0f) / RunPace - 0.5f, 0f, 1f);
        _strain += (effort - _strain) * MathF.Min(1f, frameTime * 0.5f);
        Pain = MathF.Min(1.3f, power * (0.55f + 0.3f * Wave(0.11f, 0f) + 0.15f * Wave(0.037f, 1f) + 0.35f * _strain));

        _phase += frameTime * (1.1f + 0.35f * power + 0.5f * _strain);
        if (_phase >= 1f)
        {
            _phase -= 1f;
            if (Pain > 0.55f)
                _audio.PlayGlobal(_glitches.Tuning.Heartbeat, player, _glitches.Tuning.Heartbeat.Params.AddVolume(-10f + 8f * MathF.Min(1f, Pain)));
        }

        Beat = Thump(_phase, 0f) + 0.55f * Thump(_phase, 0.27f);

        _nextStab -= frameTime;
        if (_nextStab > 0f)
            return;

        _nextStab = _random.NextFloat(22f, 65f) / MathF.Max(0.5f, power);
        _side = _random.Prob(0.5f) ? 1f : -1f;
        Stab = MathF.Min(1f, 0.5f + power * 0.5f);
        _audio.PlayGlobal(_glitches.Tuning.Ringing, player, _glitches.Tuning.Ringing.Params.AddVolume(-6f + 6f * Stab));
    }

    private float Wave(float speed, float shift)
    {
        return MathF.Sin(Clock * speed * MathF.Tau + shift) * 0.5f + 0.5f;
    }

    private static float Thump(float phase, float at)
    {
        var since = phase - at;
        if (since < 0f)
            return 0f;

        return since < 0.06f ? since / 0.06f : MathF.Exp(-(since - 0.06f) * 9f);
    }
}
