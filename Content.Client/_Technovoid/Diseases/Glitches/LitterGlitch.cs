namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class LitterGlitch : Glitch
{
    private const float Longest = 240f;
    private const float Touch = 0.9f;
    private const float Forget = 5f;

    private readonly GlitchBody _body;
    private bool _noticed;
    private float _lost;

    public LitterGlitch(GlitchSystem host, EntityUid player, GlitchBody body) : base(host, player)
    {
        _body = Keep(body);
    }

    protected override bool Run(float frameTime)
    {
        if (Host.Distance(Player, _body) < Touch)
            return false;

        if (Host.IsSeen(_body))
        {
            _noticed = true;
            _lost = 0f;
            return true;
        }

        _lost += frameTime;
        return Age < Longest && !(_noticed && _lost > Forget);
    }
}
