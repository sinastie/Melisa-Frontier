using System.Numerics;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class DoubleGlitch : Glitch
{
    private const float Touch = 1.5f;
    private const float Shortest = 25f;
    private const float Longest = 50f;
    private const float Stray = 10f;

    private readonly GlitchBody _body;
    private bool _arrived;
    private Vector2 _last;

    public DoubleGlitch(GlitchSystem host, EntityUid player, GlitchBody body) : base(host, player)
    {
        _body = Keep(body);
    }

    protected override bool Run(float frameTime)
    {
        var distance = Host.Distance(Player, _body);
        if (_arrived && (distance < Touch || distance > Stray) || Age > Longest || Age > Shortest && !Host.IsSeen(_body))
            return false;

        var here = Host.Here(Player, _body.Grid);
        if (!_arrived)
        {
            _last = here;
            _arrived = !Host.Walk(Player, _body, frameTime);
            return true;
        }

        var step = _last - here;
        _last = here;
        if (step.Length() is < 0.001f or > 1f)
        {
            Host.FacePlayer(Player, _body);
            return true;
        }

        _body.Speed = step.Length() / MathF.Max(frameTime, 0.001f);
        Host.Shift(Player, _body, step);
        return true;
    }
}
