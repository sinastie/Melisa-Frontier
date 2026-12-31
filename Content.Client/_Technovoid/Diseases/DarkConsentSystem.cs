using Content.Shared._LuaM.CCVar;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Verbs;
using Robust.Client.Player;
using Robust.Shared.Configuration;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class DarkConsentSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;

    private const string HeartIcon = "/Textures/_LuaM/Interface/RpPanel/heart_icon.png";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnVerbs);
    }

    private void OnVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.User != args.Target || args.User != _player.LocalEntity || !_cfg.GetCVar(LuaMCVars.RpErpEnabled))
            return;

        var allowed = _cfg.GetCVar(DiseaseCVars.DarkConsent);
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(allowed ? "technovoid-dark-consent-off" : "technovoid-dark-consent-on"),
            Message = Loc.GetString("technovoid-dark-consent-hint"),
            Category = new VerbCategory("rp-panel-verb-category-intimacy", HeartIcon),
            ClientExclusive = true,
            Act = () =>
            {
                _cfg.SetCVar(DiseaseCVars.DarkConsent, !allowed);
                _cfg.SaveToFile();
            },
        });
    }
}
