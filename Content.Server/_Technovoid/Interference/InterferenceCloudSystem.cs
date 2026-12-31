using System.Numerics;
using Content.Server._Technovoid.Lighting;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Systems;
using Content.Shared._Lua.AmbientSpaceEffects;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.Nebula;
using Content.Shared._LuaM.Shuttles;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Light.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Shuttles.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Interference;

public sealed partial class InterferenceCloudSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId CloudProto = "LuaMInterferenceCloud";
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ChaseTime = TimeSpan.FromSeconds(80);
    private static readonly SoundSpecifier CoverSound = new SoundPathSpecifier("/Audio/_LuaM/Effects/grid_failing.ogg");
    private static readonly SoundSpecifier ReleaseSound = new SoundPathSpecifier("/Audio/_LuaM/Effects/grid_up.ogg");

    private const int CloudColor = 5;
    private const int MaxClouds = 3;
    private const float SpawnDistance = 260f;
    private const float LandmarkClearance = 350f;
    private const float CatchUpSpeed = 12f;
    private const float MaxSpeed = 45f;
    private const float CatchDistance = 6f;
    private const float ClingRate = 4f;
    private const float DriftSpeed = 6f;
    private const float FadeInPerSecond = 0.1f;
    private const float FadeOutPerSecond = 0.05f;
    private const float OpacityStep = 0.05f;
    private const float LampChance = 0.07f;

    private readonly HashSet<EntityUid> _crewed = new();
    private readonly List<EntityUid> _ships = new();
    private TimeSpan _nextStep;
    private TimeSpan? _nextCloud;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var clouds = 0;
        var query = EntityQueryEnumerator<InterferenceCloudComponent, AmbientSpaceFieldComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var cloud, out var field, out var xform))
        {
            clouds++;
            Move((uid, cloud), xform, now, frameTime);
            Fade((uid, cloud), field, frameTime);
        }

        if (now < _nextStep)
            return;

        _nextStep = now + Step;
        Drain(now);

        if (!_cfg.GetCVar(LuaMCVars.InterferenceClouds))
        {
            _nextCloud = null;
            return;
        }

        if (_nextCloud is not { } next || next > now + CloudInterval(true))
        {
            _nextCloud = now + CloudInterval(false);
            return;
        }

        if (now < next)
            return;

        _nextCloud = now + CloudInterval(false);
        if (clouds < MaxClouds && PickShip(now) is { } ship)
            TrySend(ship);
    }

    public bool TrySend(EntityUid ship)
    {
        if (!TryComp<MapGridComponent>(ship, out var grid) || Transform(ship).MapUid is not { } map || HasCloud(ship))
            return false;

        EnsureComp<InterferenceTargetComponent>(ship).NextAllowed = _timing.CurTime + TimeSpan.FromMinutes(_cfg.GetCVar(LuaMCVars.InterferenceCooldown));

        var seed = _random.Next(1, int.MaxValue);
        while (AmbientSpacePalette.ColorIndexFromSeed(seed) != CloudColor)
        {
            seed = _random.Next(1, int.MaxValue);
        }

        var center = Center(ship, grid);
        var direction = _random.NextAngle().ToVec();
        var uid = Spawn(CloudProto, new EntityCoordinates(map, center + direction * SpawnDistance));
        var field = Comp<AmbientSpaceFieldComponent>(uid);
        field.Seed = seed;
        field.Radius = Math.Clamp(MathF.Round(grid.LocalAABB.Size.Length() + 40f), 70f, 220f);
        field.Form = NebulaForm.Cumulus;
        field.Opacity = 0f;
        Dirty(uid, field);

        var cloud = Comp<InterferenceCloudComponent>(uid);
        cloud.Ship = ship;
        cloud.Core = NebulaForm.Get(field.Seed, field.Radius, field.Shape).Center;
        cloud.NextStage = _timing.CurTime + ChaseTime;
        cloud.Drift = direction * DriftSpeed;
        return true;
    }

    private void Move(Entity<InterferenceCloudComponent> ent, TransformComponent xform, TimeSpan now, float frameTime)
    {
        var cloud = ent.Comp;
        var position = _transform.GetWorldPosition(xform);
        if (cloud.Stage == InterferenceStage.Leaving)
        {
            _transform.SetWorldPosition((ent.Owner, xform), position + cloud.Drift * frameTime);
            return;
        }

        if (!TryComp<MapGridComponent>(cloud.Ship, out var grid)
            || TerminatingOrDeleted(cloud.Ship)
            || Transform(cloud.Ship).MapUid != xform.MapUid
            || now >= cloud.NextStage)
        {
            Leave(ent);
            return;
        }

        var goal = Center(cloud.Ship, grid) - cloud.Core;
        var delta = goal - position;
        var distance = delta.Length();
        if (cloud.Stage == InterferenceStage.Clinging)
        {
            _transform.SetWorldPosition((ent.Owner, xform), position + delta * (1f - MathF.Exp(-ClingRate * frameTime)));
            return;
        }

        var shipSpeed = TryComp<PhysicsComponent>(cloud.Ship, out var body) ? body.LinearVelocity.Length() : 0f;
        var step = MathF.Min(shipSpeed + CatchUpSpeed, MaxSpeed) * frameTime;
        if (distance > MathF.Max(step, CatchDistance))
        {
            _transform.SetWorldPosition((ent.Owner, xform), position + delta / distance * step);
            return;
        }

        Cover(ent, now);
    }

    private void Fade(Entity<InterferenceCloudComponent> ent, AmbientSpaceFieldComponent field, float frameTime)
    {
        var cloud = ent.Comp;
        cloud.Opacity = cloud.Stage == InterferenceStage.Leaving
            ? cloud.Opacity - FadeOutPerSecond * frameTime
            : MathF.Min(1f, cloud.Opacity + FadeInPerSecond * frameTime);

        if (cloud.Opacity <= 0f)
        {
            QueueDel(ent);
            return;
        }

        var shown = MathF.Round(cloud.Opacity / OpacityStep) * OpacityStep;
        if (MathHelper.CloseTo(shown, field.Opacity))
            return;

        field.Opacity = shown;
        Dirty(ent.Owner, field);
    }

    private void Cover(Entity<InterferenceCloudComponent> ent, TimeSpan now)
    {
        var from = _cfg.GetCVar(LuaMCVars.InterferenceStayMin);
        var stay = MathF.Max(5f, _random.NextFloat(from, MathF.Max(from, _cfg.GetCVar(LuaMCVars.InterferenceStayMax))) * 60f);
        ent.Comp.Stage = InterferenceStage.Clinging;
        ent.Comp.NextStage = now + TimeSpan.FromSeconds(stay);

        var target = EnsureComp<InterferenceTargetComponent>(ent.Comp.Ship);
        target.Covered = true;
        target.DrainPerSecond = Math.Clamp(_cfg.GetCVar(LuaMCVars.InterferenceDrain), 0f, 1f) / stay;
        Tell(ent.Comp.Ship, "luam-interference-covered", CoverSound);
    }

    private void Leave(Entity<InterferenceCloudComponent> ent)
    {
        var covered = ent.Comp.Stage == InterferenceStage.Clinging;
        ent.Comp.Stage = InterferenceStage.Leaving;
        if (!covered || !TryComp<InterferenceTargetComponent>(ent.Comp.Ship, out var target))
            return;

        target.Covered = false;
        target.DrainPerSecond = 0f;
        Tell(ent.Comp.Ship, "luam-interference-released", ReleaseSound);
    }

    private void Drain(TimeSpan now)
    {
        var any = false;
        var targets = EntityQueryEnumerator<InterferenceTargetComponent>();
        while (targets.MoveNext(out var target))
        {
            any |= target.Covered;
        }

        if (!any)
            return;

        var floor = Math.Clamp(_cfg.GetCVar(LuaMCVars.InterferenceFloor), 0f, 1f);
        var batteries = EntityQueryEnumerator<PowerNetworkBatteryComponent, BatteryComponent, TransformComponent>();
        while (batteries.MoveNext(out var uid, out _, out var battery, out var xform))
        {
            if (!TryGetCovered(xform, out var target))
                continue;

            var spare = battery.CurrentCharge - battery.MaxCharge * floor;
            if (spare > 0f)
                _battery.UseCharge(uid, MathF.Min(spare, battery.MaxCharge * target.DrainPerSecond), battery);
        }

        var lamps = EntityQueryEnumerator<PoweredLightComponent, TransformComponent>();
        while (lamps.MoveNext(out var uid, out _, out var xform))
        {
            if (!TryGetCovered(xform, out _) || HasComp<BlinkingPoweredLightComponent>(uid) || !_random.Prob(LampChance))
                continue;

            var blinking = AddComp<BlinkingPoweredLightComponent>(uid);
            blinking.StopBlinkingTime = now + TimeSpan.FromSeconds(_random.NextFloat(1f, 4f));
            Dirty(uid, blinking);
        }
    }

    private bool TryGetCovered(TransformComponent xform, out InterferenceTargetComponent target)
    {
        target = default!;
        if (xform.GridUid is not { } grid || !TryComp<InterferenceTargetComponent>(grid, out var found) || !found.Covered)
            return false;

        target = found;
        return true;
    }

    private EntityUid? PickShip(TimeSpan now)
    {
        _crewed.Clear();
        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (players.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid is { } grid)
                _crewed.Add(grid);
        }

        _ships.Clear();
        foreach (var ship in _crewed)
        {
            if (CanTarget(ship, now))
                _ships.Add(ship);
        }

        return _ships.Count == 0 ? null : _random.Pick(_ships);
    }

    private bool CanTarget(EntityUid ship, TimeSpan now)
    {
        if (!HasComp<ShuttleDeedComponent>(ship)
            || !TryComp<MapGridComponent>(ship, out var grid)
            || HasComp<SectorLandmarkComponent>(ship)
            || HasComp<SteadyLightComponent>(ship)
            || HasComp<FTLComponent>(ship)
            || TryComp<InterferenceTargetComponent>(ship, out var target) && (target.Covered || now < target.NextAllowed))
            return false;

        var xform = Transform(ship);
        if (xform.MapUid is not { } map || HasComp<MapGridComponent>(map))
            return false;

        foreach (var dock in _docking.GetDocks(ship))
        {
            if (dock.Comp.DockedWith is { } other
                && Transform(other).GridUid is { } otherGrid
                && !HasComp<ShuttleDeedComponent>(otherGrid))
                return false;
        }

        return !NearLandmark(xform.MapID, Center(ship, grid));
    }

    private bool NearLandmark(MapId map, Vector2 position)
    {
        var query = EntityQueryEnumerator<SectorLandmarkComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var grid, out var xform))
        {
            if (xform.MapID != map)
                continue;

            var reach = LandmarkClearance + grid.LocalAABB.Size.Length() * 0.5f;
            if (Vector2.DistanceSquared(Center(uid, grid), position) < reach * reach)
                return true;
        }

        return false;
    }

    private bool HasCloud(EntityUid ship)
    {
        var query = EntityQueryEnumerator<InterferenceCloudComponent>();
        while (query.MoveNext(out var cloud))
        {
            if (cloud.Ship == ship && cloud.Stage != InterferenceStage.Leaving)
                return true;
        }

        return false;
    }

    private Vector2 Center(EntityUid uid, MapGridComponent grid)
    {
        return Vector2.Transform(grid.LocalAABB.Center, _transform.GetWorldMatrix(uid));
    }

    private void Tell(EntityUid ship, LocId message, SoundSpecifier sound)
    {
        if (TerminatingOrDeleted(ship))
            return;

        var crew = Filter.Empty().AddInGrid(ship, EntityManager);
        _audio.PlayGlobal(sound, crew, true, AudioParams.Default.WithVolume(-6f));
        foreach (var session in crew.Recipients)
        {
            if (session.AttachedEntity is { } player)
                _popup.PopupEntity(Loc.GetString(message), player, player, PopupType.Medium);
        }
    }

    private TimeSpan CloudInterval(bool longest)
    {
        var from = _cfg.GetCVar(LuaMCVars.InterferenceIntervalMin);
        var to = MathF.Max(from, _cfg.GetCVar(LuaMCVars.InterferenceIntervalMax));
        return TimeSpan.FromMinutes(longest ? to : _random.NextFloat(from, to));
    }
}
