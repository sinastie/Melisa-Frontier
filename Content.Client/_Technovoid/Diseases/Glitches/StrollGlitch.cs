using System.Numerics;
using Robust.Shared.Audio;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class StrollGlitch : Glitch
{
    private const float Longest = 80f;
    private const float Touch = 0.7f;

    private readonly GlitchBody _body;
    private readonly SoundSpecifier? _cry;
    private List<Vector2>? _exit;
    private string? _line;
    private float _rest;
    private float _nextCry;

    public StrollGlitch(GlitchSystem host, EntityUid player, GlitchBody body, List<Vector2> exit, float rest, string? line = null, SoundSpecifier? cry = null)
        : base(host, player)
    {
        _body = Keep(body);
        _exit = exit;
        _rest = rest;
        _line = line;
        _cry = cry;
        _nextCry = host.Random.NextFloat(1f, 5f);
    }

    protected override bool Run(float frameTime)
    {
        if (Age > Longest)
            return false;

        Cry(frameTime);
        if (Host.Walk(Player, _body, frameTime))
            return true;

        if (Host.Distance(Player, _body) < Touch)
            return false;

        if (_rest > 0f)
        {
            _rest -= frameTime;
            Host.FacePlayer(Player, _body);
            if (_line is not { } line)
                return true;

            _line = null;
            Host.Say(_body, line);
            return true;
        }

        if (_exit is { } exit)
        {
            _body.Route = exit;
            _exit = null;
            return true;
        }

        if (!Host.IsSeen(_body))
            return false;

        _rest = 1.2f;
        _exit = Host.Leave(Player, _body);
        return true;
    }

    private void Cry(float frameTime)
    {
        if (_cry == null)
            return;

        _nextCry -= frameTime;
        if (_nextCry > 0f)
            return;

        _nextCry = Host.Random.NextFloat(4f, 11f);
        Host.PlayAt(Player, _cry, _body.Grid, _body.Spot);
    }
}
