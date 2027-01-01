namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class GuestGlitch : Glitch
{
    private const float Nearest = 2.3f;
    private const float Farthest = 11f;
    private const float Touch = 1.6f;
    private const float TurnTime = 1.1f;

    private readonly GlitchBody _body;
    private float _turned;

    public GuestGlitch(GlitchSystem host, EntityUid player, GlitchBody body) : base(host, player)
    {
        _body = Keep(body);
    }

    protected override bool Run(float frameTime)
    {
        var distance = Host.Distance(Player, _body);
        if (distance is < Touch or > Farthest)
            return false;

        Host.FacePlayer(Player, _body);
        if (Host.IsFacing(Player, _body))
        {
            _turned = 0f;
            return true;
        }

        _turned += frameTime;
        if (_turned < TurnTime || Host.HasCompany(Player) || !Host.Survey(Player))
            return true;

        _turned = 0f;
        if (Host.PickShown(Player, Nearest, MathF.Max(Nearest + 0.7f, distance - 1.2f)) is { } cell)
            Host.Place(_body, GlitchGround.Middle(cell));

        return true;
    }
}
