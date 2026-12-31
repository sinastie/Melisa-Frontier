using System.Linq;
using Content.Shared._Technovoid.AdminArrival;
using Content.Shared.Administration;
using Content.Shared.Clothing;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.AdminArrival;

public sealed partial class AdminArrivalSystem
{
    private const string Icons = "/Textures/_LuaM/Interface/AdminArrival/";

    private void InitializeVerbs()
    {
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnVerbs);
    }

    private void OnVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.User != args.Target || !TryComp(args.User, out ActorComponent? actor))
            return;

        var session = actor.PlayerSession;
        AddShifts(args, session);
        if (!_admins.HasAdminFlag(session, AdminFlags.Fun))
            return;

        var ghost = HasComp<GhostComponent>(args.User);
        var arrive = ghost && FindBody(session) != null
            ? new VerbCategory("admin-arrival-summon", Icons + "summon.png")
            : new VerbCategory("admin-arrival-appear", Icons + "appear.png");
        AddLooks(args, arrive, ghost, look => Appear(session, look));
        AddLooks(
            args,
            new VerbCategory("admin-arrival-choose", Icons + "choose.png"),
            true,
            look => _looks[session.UserId] = look,
            true,
            GetLook(session.UserId));
        AddJobs(args, session);

        if (ghost)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("admin-arrival-vanish"),
            Message = Loc.GetString("admin-arrival-vanish-hint"),
            Icon = new SpriteSpecifier.Texture(new ResPath(Icons + "vanish.png")),
            Priority = 21,
            Impact = LogImpact.Medium,
            Act = () => Vanish(session),
        });
    }

    private void AddLooks(
        GetVerbsEvent<Verb> args,
        VerbCategory category,
        bool quiet,
        Action<ProtoId<AdminArrivalPrototype>?> act,
        bool mark = false,
        ProtoId<AdminArrivalPrototype>? current = null)
    {
        foreach (var proto in _prototypes.EnumeratePrototypes<AdminArrivalPrototype>())
        {
            ProtoId<AdminArrivalPrototype> look = proto.ID;
            AddLook(args, category, Loc.GetString(proto.Name), proto.Icon, 100 - proto.Order, mark && current == look, () => act(look));
        }

        if (!quiet)
            return;

        AddLook(
            args,
            category,
            Loc.GetString("admin-arrival-quiet"),
            new SpriteSpecifier.Texture(new ResPath(Icons + "quiet.png")),
            0,
            mark && current == null,
            () => act(null));
    }

    private void AddLook(
        GetVerbsEvent<Verb> args,
        VerbCategory category,
        string name,
        SpriteSpecifier icon,
        int priority,
        bool chosen,
        Action act)
    {
        args.Verbs.Add(new Verb
        {
            Text = chosen ? Loc.GetString("admin-arrival-chosen", ("name", name)) : name,
            Category = category,
            Icon = icon,
            Priority = priority,
            Impact = LogImpact.Medium,
            Act = act,
        });
    }

    private void AddJobs(GetVerbsEvent<Verb> args, ICommonSession session)
    {
        if (!_preferences.TryGetCachedPreferences(session.UserId, out _))
            return;

        var profile = _ticker.GetPlayerProfile(session);
        var category = new VerbCategory("admin-arrival-job", Icons + "job.png") { Columns = 2 };
        foreach (var job in _prototypes.EnumeratePrototypes<JobPrototype>().Where(CanPlay))
        {
            ProtoId<JobPrototype> id = job.ID;
            var ready = profile.Loadouts.ContainsKey(LoadoutSystem.GetJobPrototype(job.ID));
            var priority = (int) profile.JobPriorities.GetValueOrDefault(id, JobPriority.Never) * 2 + (ready ? 1 : 0);
            args.Verbs.Add(new Verb
            {
                Text = job.LocalizedName,
                Message = Loc.GetString(ready ? "admin-arrival-job-ready" : "admin-arrival-job-default"),
                Category = category,
                Icon = _prototypes.Index(job.Icon).Icon,
                Priority = priority,
                Impact = LogImpact.Medium,
                Act = () => AppearAs(session, id, GetLook(session.UserId)),
            });
        }
    }
}
