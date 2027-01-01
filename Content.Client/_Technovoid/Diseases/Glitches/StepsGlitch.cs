namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class StepsGlitch : Glitch
{
    private readonly GlitchBody _body;

    public StepsGlitch(GlitchSystem host, EntityUid player, GlitchBody body) : base(host, player)
    {
        _body = Keep(body);
    }

    protected override bool Run(float frameTime)
    {
        return Host.Walk(Player, _body, frameTime) && Host.Distance(Player, _body) > 1.4f;
    }
}
