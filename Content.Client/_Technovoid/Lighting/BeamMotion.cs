using System.Numerics;
using Content.Shared._Technovoid.Lighting;

namespace Content.Client._Technovoid.Lighting;

public sealed class BeamMotion(Angle heading, float phase)
{
    private const float Step = 1f / 120f;
    private const float LongestFrame = 0.5f;
    private const float TeleportSpeed = 20f;
    private const float PaceFollow = 6f;

    private float _heading = (float) heading.Reduced().Theta;
    private float _spin;
    private float _pace;
    private float _stride = phase;
    private float _clock = phase;
    private Vector2? _last;

    public Angle Heading => new(_heading);

    public void Update(TechnovoidBeamPrototype beam, Angle target, Vector2 position, float delta)
    {
        if (delta <= 0f)
            return;

        delta = MathF.Min(delta, LongestFrame);
        _clock += delta;
        Walk(beam, position, delta);

        var goal = (float) target.Theta + MathHelper.DegreesToRadians(Sway(beam) + Tremor(beam));
        var damping = 2f * beam.Damping * MathF.Sqrt(beam.Stiffness);
        var limit = MathHelper.DegreesToRadians(beam.MaxTurn);
        for (var left = delta; left > 0f; left -= Step)
        {
            var step = MathF.Min(Step, left);
            _spin += (beam.Stiffness * Wrap(goal - _heading) - damping * _spin) * step;
            _spin = Math.Clamp(_spin, -limit, limit);
            _heading = Wrap(_heading + _spin * step);
        }
    }

    private void Walk(TechnovoidBeamPrototype beam, Vector2 position, float delta)
    {
        if (_last is { } last)
        {
            var speed = (position - last).Length() / delta;
            if (speed < TeleportSpeed)
                _pace += (speed - _pace) * (1f - MathF.Exp(-delta * PaceFollow));
        }

        _last = position;
        _stride += (beam.StepRate + beam.StepRatePerSpeed * _pace) * delta * MathF.Tau;
    }

    private float Sway(TechnovoidBeamPrototype beam)
    {
        var swing = MathF.Min(beam.SwayPerSpeed * _pace, beam.SwayLimit);
        return swing * (MathF.Sin(_stride) + 0.3f * MathF.Sin(2.17f * _stride) + 0.2f * MathF.Sin(0.61f * _stride));
    }

    private float Tremor(TechnovoidBeamPrototype beam)
    {
        return beam.Tremor * (0.6f * MathF.Sin(4.3f * _clock) + 0.3f * MathF.Sin(7.9f * _clock) + 0.1f * MathF.Sin(17.3f * _clock));
    }

    private static float Wrap(float angle)
    {
        return angle - MathF.Tau * MathF.Round(angle / MathF.Tau);
    }
}
