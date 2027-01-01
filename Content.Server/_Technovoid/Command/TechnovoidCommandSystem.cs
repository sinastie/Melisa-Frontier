using System.Linq;
using System.Numerics;
using Content.Server._Technovoid.NPC.Combat;
using Content.Server.Popups;
using Content.Shared._Technovoid.Command;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Damage;
using Content.Shared.Ghost;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Command;

public sealed partial class TechnovoidCommandSystem : EntitySystem
{
    [Dependency] private TechnovoidCommandedSystem _commanded = default!;
    [Dependency] private TechnovoidAiNavigationSystem _navigation = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedEyeSystem _eyes = default!;
    [Dependency] private SharedContentEyeSystem _zoom = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public static readonly EntProtoId EyeProto = "TechnovoidCommandEye";
    private const float View = 26f;
    private const int ReportLimit = 300;
    private const int UnitLimit = 200;
    private static readonly Vector2 ZoomOut = new(2f, 2f);
    private static readonly TimeSpan ReportInterval = TimeSpan.FromSeconds(0.25);

    private readonly HashSet<Entity<MobStateComponent>> _near = new();
    private TimeSpan _nextReport;
    private int _steps;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidCommandRemoteComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<TechnovoidCommandRemoteComponent, GotUnequippedHandEvent>(OnDropped);
        SubscribeLocalEvent<TechnovoidCommanderComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<TechnovoidCommanderComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<TechnovoidCommanderComponent, ComponentShutdown>(OnShutdown);
        SubscribeNetworkEvent<CommandOrderEvent>(OnOrder);
        SubscribeNetworkEvent<CommandModeEvent>(OnMode);
        SubscribeNetworkEvent<CommandFreeEvent>(OnFree);
        SubscribeNetworkEvent<CommandLookEvent>(OnLook);
        SubscribeNetworkEvent<CommandLeaveEvent>(OnLeave);
    }

    public bool Allowed(EntityUid user)
    {
        return HasComp<UplinkMasterComponent>(user) || TryComp<EventRoleComponent>(user, out var role) &&
            (role.Uplinks.Contains(EventUplink.Guide) || role.Uplinks.Contains(EventUplink.Keeper));
    }

    public bool Toggle(EntityUid user, EntityUid? remote)
    {
        if (RemComp<TechnovoidCommanderComponent>(user))
            return true;

        if (!Allowed(user) || !TryComp<EyeComponent>(user, out var eye) || HasComp<RelayInputMoverComponent>(user))
            return false;

        var commander = AddComp<TechnovoidCommanderComponent>(user);
        commander.Remote = remote;
        commander.Fov = eye.DrawFov;
        var spot = Spawn(EyeProto, _transform.GetMoverCoordinates(user));
        commander.Eye = spot;
        Dirty(user, commander);
        _eyes.SetDrawFov(user, false, eye);
        _eyes.SetTarget(user, spot, eye);
        _mover.SetRelay(user, spot);
        if (TryComp<ContentEyeComponent>(user, out var content))
        {
            commander.MaxZoom = content.MaxZoom;
            _zoom.SetMaxZoom(user, Vector2.Max(content.MaxZoom, ZoomOut), content);
        }

        _nextReport = TimeSpan.Zero;
        return true;
    }

    private void OnUse(Entity<TechnovoidCommandRemoteComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!Toggle(args.User, ent))
            _popup.PopupEntity(Loc.GetString("mobcommand-denied"), args.User, args.User);
    }

    private void OnDropped(Entity<TechnovoidCommandRemoteComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (TryComp<TechnovoidCommanderComponent>(args.User, out var commander) && commander.Remote == ent.Owner)
            RemCompDeferred<TechnovoidCommanderComponent>(args.User);
    }

    private void OnDetached(Entity<TechnovoidCommanderComponent> ent, ref PlayerDetachedEvent args)
    {
        RemCompDeferred<TechnovoidCommanderComponent>(ent);
    }

    private void OnMobState(Entity<TechnovoidCommanderComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            RemCompDeferred<TechnovoidCommanderComponent>(ent);
    }

    private void OnShutdown(Entity<TechnovoidCommanderComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
        {
            RemComp<RelayInputMoverComponent>(ent);
            _eyes.SetTarget(ent, null);
            _eyes.SetDrawFov(ent, ent.Comp.Fov);
            if (TryComp<ContentEyeComponent>(ent, out var content))
            {
                _zoom.SetMaxZoom(ent, ent.Comp.MaxZoom, content);
                _zoom.ResetZoom(ent, content);
            }
        }

        QueueDel(ent.Comp.Eye);
    }

    private void OnLeave(CommandLeaveEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user)
            RemComp<TechnovoidCommanderComponent>(user);
    }

    private void OnLook(CommandLookEvent msg, EntitySessionEventArgs args)
    {
        if (!TryLens(args, out var lens))
            return;

        var sum = Vector2.Zero;
        var count = 0;
        foreach (var uid in Known(msg.Units, lens))
        {
            sum += _transform.GetWorldPosition(uid);
            count++;
        }

        if (count > 0)
            _transform.SetMapCoordinates(lens, new MapCoordinates(sum / count, Transform(lens).MapID));
    }

    private void OnMode(CommandModeEvent msg, EntitySessionEventArgs args)
    {
        if (!TryLens(args, out var lens))
            return;

        foreach (var uid in Known(msg.Units, lens))
        {
            if (_commanded.Take(uid) is not { } commanded)
                continue;

            commanded.Fire = msg.Fire ?? commanded.Fire;
            commanded.Pace = msg.Pace ?? commanded.Pace;
        }

        _nextReport = TimeSpan.Zero;
    }

    private void OnFree(CommandFreeEvent msg, EntitySessionEventArgs args)
    {
        if (!TryLens(args, out var lens))
            return;

        foreach (var uid in Known(msg.Units, lens))
        {
            _commanded.Free(uid);
        }

        _nextReport = TimeSpan.Zero;
    }

    private void OnOrder(CommandOrderEvent msg, EntitySessionEventArgs args)
    {
        if (!TryLens(args, out var lens))
            return;

        var target = TryGetEntity(msg.Target, out var wanted) ? wanted : null;
        Order(Known(msg.Units, lens), msg.Order, msg.Form, Place(msg.Place, lens), Place(msg.End, lens), target, Known(msg.Against, lens), msg.Queue);
        _nextReport = TimeSpan.Zero;
    }

    private bool TryLens(EntitySessionEventArgs args, out EntityUid lens)
    {
        lens = default;
        if (args.SenderSession.AttachedEntity is not { } user || !TryComp<TechnovoidCommanderComponent>(user, out var commander) ||
            commander.Eye is not { } eye || TerminatingOrDeleted(eye) || !Allowed(user))
            return false;

        lens = eye;
        return true;
    }

    private List<EntityUid> Known(List<NetEntity> units, EntityUid lens)
    {
        var map = Transform(lens).MapID;
        var known = new List<EntityUid>();
        foreach (var unit in units.Distinct().Take(UnitLimit))
        {
            if (TryGetEntity(unit, out var uid) && !TerminatingOrDeleted(uid) && Transform(uid.Value).MapID == map)
                known.Add(uid.Value);
        }

        return known;
    }

    private EntityCoordinates? Place(NetCoordinates? spot, EntityUid lens)
    {
        if (spot is not { } net)
            return null;

        var coordinates = GetCoordinates(net);
        return coordinates.IsValid(EntityManager) && _transform.GetMap(coordinates) == Transform(lens).MapUid ? coordinates : null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextReport)
            return;

        _nextReport = _timing.CurTime + ReportInterval;
        var query = EntityQueryEnumerator<TechnovoidCommanderComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var commander, out var actor))
        {
            if (commander.Eye is not { } eye || TerminatingOrDeleted(eye) || commander.Remote is { } remote && TerminatingOrDeleted(remote) || !Allowed(uid))
            {
                RemCompDeferred<TechnovoidCommanderComponent>(uid);
                continue;
            }

            RaiseNetworkEvent(Report(eye), actor.PlayerSession);
        }
    }

    public CommandStateEvent Report(EntityUid eye)
    {
        var units = new List<CommandUnit>();
        var steps = new Dictionary<int, CommandStep>();
        var at = _transform.GetMapCoordinates(eye);
        var query = EntityQueryEnumerator<TechnovoidCommandedComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var commanded, out var xform))
        {
            if (xform.MapID == at.MapId && units.Count < ReportLimit && _mobs.IsAlive(uid))
                units.Add(Describe(uid, commanded, steps));
        }

        _near.Clear();
        _lookup.GetEntitiesInRange(at, View, _near);
        foreach (var mob in _near)
        {
            if (units.Count >= ReportLimit)
                break;

            if (_mobs.IsAlive(mob, mob.Comp) && !HasComp<GhostComponent>(mob) && !HasComp<TechnovoidCommandedComponent>(mob))
                units.Add(Describe(mob, null, steps));
        }

        return new CommandStateEvent(units, steps.Values.ToList());
    }

    private CommandUnit Describe(EntityUid uid, TechnovoidCommandedComponent? commanded, Dictionary<int, CommandStep> steps)
    {
        var played = HasComp<ActorComponent>(uid) || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind;
        var kind = played ? CommandKind.Player : _commanded.Commandable(uid) ? CommandKind.Unit : CommandKind.Other;
        var unit = new CommandUnit(GetNetEntity(uid), MetaData(uid).EntityPrototype?.ID ?? string.Empty, kind)
        {
            Health = Health(uid),
        };
        if (commanded == null)
            return unit;

        unit.Ordered = true;
        unit.Fire = commanded.Fire;
        unit.Pace = commanded.Pace;
        unit.Foe = GetNetEntity(commanded.Foe);
        foreach (var task in commanded.Queue)
        {
            unit.Tasks.Add(new CommandTask(task.Step.Id, GetNetCoordinates(task.Spot)));
            if (steps.ContainsKey(task.Step.Id))
                continue;

            var step = new CommandStep(task.Step.Id, task.Step.Order) { Target = GetNetEntity(task.Step.Target) };
            foreach (var point in task.Step.Points)
            {
                if (point.IsValid(EntityManager))
                    step.Points.Add(GetNetCoordinates(point));
            }

            steps.Add(step.Id, step);
        }

        return unit;
    }

    private byte Health(EntityUid uid)
    {
        if (!TryComp<DamageableComponent>(uid, out var damage) || !_thresholds.TryGetIncapPercentage(uid, damage.TotalDamage, out var share))
            return 100;

        return (byte) Math.Clamp(100f - share.Value.Float() * 100f, 1f, 100f);
    }
}
