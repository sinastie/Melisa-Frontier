using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Content.Server.EUI;
using Content.Server.Popups;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Administration;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Tattoo;

public sealed partial class TattooSystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private BwoinkSystem _ahelp = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly SpriteSpecifier Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/_LuaM/Interface/tattoo.png"));

    private readonly Dictionary<NetUserId, TimeSpan> _reported = new();

    public bool CanReview(ICommonSession session) => _admins.HasAdminFlag(session, AdminFlags.Ban);

    private void OnVerbs(Entity<TattooComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!TryComp<ActorComponent>(args.User, out var actor) || !_minds.TryGetMind(ent, out _, out var mind) ||
            (mind.UserId ?? mind.OriginalOwnerUserId) is not { } owner)
            return;

        var target = ent.Owner;
        var session = actor.PlayerSession;
        if (session.UserId != owner)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("tattoo-report-verb"),
                Icon = Icon,
                Act = () => Report(session, target, owner),
            });
        }
        if (!CanReview(session))
            return;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("tattoo-review-verb"),
            Category = VerbCategory.Admin,
            Icon = Icon,
            Act = () => Review(session, target, owner),
        });
    }

    private void Report(ICommonSession from, EntityUid target, NetUserId owner)
    {
        if (from.AttachedEntity is not { } user || Deleted(target))
            return;
        if (_reported.TryGetValue(from.UserId, out var last) && _timing.RealTime - last < TimeSpan.FromMinutes(_cfg.GetCVar(TattooCVars.ReportMinutes)))
        {
            _popup.PopupEntity(Loc.GetString("tattoo-report-soon"), user, user);
            return;
        }
        _reported[from.UserId] = _timing.RealTime;
        _ahelp.ReportTattoo(from,
            Loc.GetString("tattoo-report", ("name", Identity.Name(target, EntityManager, user))),
            Loc.GetString("tattoo-report-details", ("name", Name(target)), ("ckey", Ckey(owner))));
        _popup.PopupEntity(Loc.GetString("tattoo-report-sent"), user, user);
    }

    private void Review(ICommonSession admin, EntityUid target, NetUserId owner)
    {
        if (!TryComp<HumanoidAppearanceComponent>(target, out var body))
            return;
        _eui.OpenEui(new TattooReviewEui(owner, new TattooReviewState(Name(target), body.Species, body.Sex, body.SkinColor, GetInk(target))), admin);
    }

    public async void Judge(NetUserId owner, TattooVerdict verdict, string author)
    {
        if (verdict == TattooVerdict.Strip)
        {
            await Strip(owner, Ckey(owner), author);
            return;
        }
        TimeSpan? length = verdict switch
        {
            TattooVerdict.Day => TimeSpan.FromDays(1),
            TattooVerdict.Week => TimeSpan.FromDays(7),
            _ => null,
        };
        await Close(owner, Ckey(owner), length, author);
    }

    private string Ckey(NetUserId user)
    {
        return _players.TryGetPlayerData(user, out var data) ? data.UserName : user.ToString();
    }
}
