using System.Numerics;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class FrayGlitch : Glitch
{
    private const float Longest = 90f;
    private const float Touch = 1.3f;
    private const float BlowTime = 0.18f;

    private readonly GlitchBody _brawler;
    private readonly GlitchBody _victim;
    private readonly string _line;
    private int _blows;
    private float _rest = 0.5f;
    private float _blow;
    private bool _met;
    private bool _gone;

    public FrayGlitch(GlitchSystem host, EntityUid player, GlitchBody brawler, GlitchBody victim, string line) : base(host, player)
    {
        _brawler = Keep(brawler);
        _victim = Keep(victim);
        _line = line;
        _blows = host.Random.Next(4, 8);
    }

    protected override bool Run(float frameTime)
    {
        if (Age > Longest)
            return false;

        if (!_met)
        {
            var coming = Host.Walk(Player, _brawler, frameTime);
            if (Host.Walk(Player, _victim, frameTime) || coming)
                return true;

            _met = true;
            Host.Face(_brawler, _victim.Spot);
            Host.Face(_victim, _brawler.Spot);
            Host.Say(_brawler, _line);
            return true;
        }

        if (_blow > 0f)
        {
            _blow -= frameTime;
            Host.Lunge(_brawler, _victim, Math.Clamp(_blow / BlowTime, 0f, 1f));
        }

        _rest -= frameTime;
        if (_blows > 0)
        {
            if (_rest > 0f)
                return true;

            _blows--;
            _blow = BlowTime;
            _rest = Host.Random.NextFloat(0.5f, 0.95f);
            Host.PlayAt(Player, Host.Tuning.Punch, _victim.Grid, _victim.Spot);
            if (_blows > 0)
                return true;

            _rest = 1.8f;
            Host.Topple(_victim);
            Host.PlayAt(Player, Host.Tuning.Scream, _victim.Grid, _victim.Spot);
            Host.PlayAt(Player, Host.Tuning.Fall, _victim.Grid, _victim.Spot);
            return true;
        }

        if (_rest > 0f)
        {
            if (_rest < 1.2f)
                Host.FacePlayer(Player, _brawler);

            return true;
        }

        if (Host.Walk(Player, _brawler, frameTime))
            return true;

        if (!_gone && Host.IsSeen(_brawler))
        {
            _brawler.Route = Host.Leave(Player, _brawler) ?? new List<Vector2>();
            _brawler.Speed = 4.5f;
            _rest = _brawler.Route.Count > 0 ? 0f : 1.5f;
            return true;
        }

        if (!_gone)
        {
            _gone = true;
            Host.Hide(_brawler);
        }

        return Host.IsSeen(_victim) && Host.Distance(Player, _victim) > Touch;
    }
}
