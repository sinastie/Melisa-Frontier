using System.Linq;
using System.Numerics;
using Content.Server._NF.Shuttles.Components;
using Content.Server.Physics.Controllers;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    [Dependency] private MoverController _movers = default!;

    private const float OpenSpace = 250f;
    private const float HuntRange = 1200f;
    private const float PreySize = 5f;
    private const float RamFrom = 0.35f;
    private const float RamSpeed = 16f;
    private const float RamGain = 4f;
    private const float DriftSpeed = 9f;
    private const float JerkSeconds = 1.8f;
    private const float SpinSpeed = 1.8f;
    private const float TurnSpeed = 1.2f;
    private const float FullPush = 4f;
    private static readonly TimeSpan BackTime = TimeSpan.FromSeconds(5);

    private List<Entity<MapGridComponent>> _around = new();

    private void Steer(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, TimeSpan now)
    {
        if (colony.Helm != null || !_cfg.GetCVar(DiseaseCVars.StrainsHelm))
            return;

        if (colony.NextDeed == TimeSpan.Zero)
            colony.NextDeed = now + TimeSpan.FromSeconds(_random.NextFloat(20f, 90f));

        if (now < colony.NextDeed)
            return;

        var query = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ent.Owner || !Holds(ent, colony, grid, uid))
                continue;

            var force = GetForce(colony);
            var helm = EnsureComp<TechnovoidPossessedHelmComponent>(uid);
            helm.Started = now;
            helm.Hits = colony.Rams;
            helm.Spin = _random.Prob(0.5f) ? 1f : -1f;
            helm.Course = _random.NextAngle().ToVec();
            helm.Move = PickMove(ent, helm, force);
            colony.Helm = uid;
            colony.HelmUntil = now + GetMoveTime(helm.Move);
            colony.NextDeed = colony.HelmUntil + TimeSpan.FromMinutes(MathHelper.Lerp(4f, 1.5f, force) * _random.NextFloat(0.7f, 1.3f));
            _movers.AddPilot(ent, uid);
            if (helm.Move == HelmMove.Drift)
                return;

            EnsureComp<TechnovoidTakenShuttleComponent>(ent);
            _popup.PopupEntity(Loc.GetString("technovoid-strain-helm-takes"), uid);
            if (helm.Move == HelmMove.Ram)
                TellCrew(ent, "technovoid-strain-helm-ram", PopupType.LargeCaution);

            return;
        }
    }

    private HelmMove PickMove(EntityUid ship, TechnovoidPossessedHelmComponent helm, float force)
    {
        if (force >= RamFrom && _cfg.GetCVar(DiseaseCVars.StrainsHelmRam) && FindPrey(ship) is { } prey)
        {
            helm.Prey = prey;
            if (_random.Prob(0.4f + force * 0.5f))
                return HelmMove.Ram;

            if (_random.Prob(0.5f))
                return HelmMove.Drift;
        }

        return _random.Prob(0.5f) ? HelmMove.Spin : _random.Prob(0.6f) ? HelmMove.Jerk : HelmMove.Away;
    }

    private static TimeSpan GetMoveTime(HelmMove move)
    {
        return TimeSpan.FromSeconds(move switch
        {
            HelmMove.Ram => 50f,
            HelmMove.Drift => 40f,
            HelmMove.Away => 20f,
            _ => 14f,
        });
    }

    private EntityUid? FindPrey(EntityUid ship)
    {
        var from = Locate(ship);
        _around.Clear();
        _map.FindGridsIntersecting(Transform(ship).MapID, Box2.CenteredAround(from.At, new Vector2(HuntRange * 2f)), ref _around, includeMap: false);
        var precious = _around.Where(other => other.Owner != ship && IsPrecious(other)).Select(other => Locate(other)).ToList();
        EntityUid? best = null;
        var nearest = HuntRange;
        foreach (var other in _around)
        {
            if (other.Owner == ship || IsPrecious(other) || HasComp<ForceAnchorComponent>(other))
                continue;

            var to = Locate(other);
            var far = Vector2.Distance(from.At, to.At);
            if (to.Size < PreySize || far >= nearest || precious.Any(thing => GetGap(thing.At, from.At, to.At) < OpenSpace + thing.Size * 0.5f))
                continue;

            best = other;
            nearest = far;
        }

        return best;
    }

    private (Vector2 At, float Size) Locate(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var map))
            return (_transform.GetWorldPosition(grid), 0f);

        var box = map.LocalAABB;
        return (Vector2.Transform(box.Center, _transform.GetWorldMatrix(grid)), MathF.Max(box.Width, box.Height));
    }

    private bool IsPrecious(EntityUid grid)
    {
        return IsBase(grid) || HasComp<ShuttleDeedComponent>(grid) || HasComp<GridGodModeComponent>(grid) || _crewed.Contains(grid);
    }

    private static float GetGap(Vector2 point, Vector2 from, Vector2 to)
    {
        var way = to - from;
        var length = way.LengthSquared();
        var part = length > 0f ? Math.Clamp(Vector2.Dot(point - from, way) / length, 0f, 1f) : 0f;
        return Vector2.Distance(point, from + way * part);
    }

    private void LetGo(EntityUid ship, StrainColony colony)
    {
        if (colony.Helm is not { } helm)
            return;

        colony.Helm = null;
        if (TryComp<TechnovoidPossessedHelmComponent>(helm, out var possessed))
            colony.Rams = possessed.Hits;

        RemComp<TechnovoidPossessedHelmComponent>(helm);
        RemComp<TechnovoidTakenShuttleComponent>(ship);
    }

    private bool Holds(EntityUid ship, StrainColony colony, MapGridComponent grid, EntityUid helm)
    {
        return CanSteer(ship, helm)
               && (colony.Forced || _crewed.Contains(ship))
               && Touches(colony, _map.TileIndicesFor(ship, grid, Transform(helm).Coordinates), Reach);
    }

    private bool CanSteer(EntityUid ship, EntityUid helm)
    {
        return !TerminatingOrDeleted(helm)
               && Transform(helm).GridUid == ship
               && _receivers.IsPowered(helm)
               && !HasComp<FTLComponent>(ship)
               && !HasComp<PreventPilotComponent>(ship)
               && !HasComp<MapGridComponent>(Transform(ship).MapUid)
               && _docking.GetDocks(ship).All(dock => dock.Comp.DockedWith == null)
               && IsFarOut(ship);
    }

    private bool IsFarOut(EntityUid ship)
    {
        _around.Clear();
        _map.FindGridsIntersecting(Transform(ship).MapID, Box2.CenteredAround(_transform.GetWorldPosition(ship), new Vector2(OpenSpace * 2f)), ref _around, includeMap: false);
        return _around.All(other => other.Owner == ship || !IsPrecious(other));
    }

    private void OnSteer(Entity<TechnovoidPossessedHelmComponent> ent, ref GetShuttleInputsEvent args)
    {
        args.GotInput = true;
        if (!TryComp<ShuttleComponent>(args.ShuttleUid, out var shuttle) || !TryComp<PhysicsComponent>(args.ShuttleUid, out var body))
            return;

        var top = MathF.Min(_cfg.GetCVar(DiseaseCVars.StrainsHelmSpeed), RamSpeed + RamGain * ent.Comp.Hits);
        var turn = _transform.GetWorldRotation(args.ShuttleUid);
        var strong = GetStrongSide(shuttle);
        args.SetMaxVelocity = top;
        switch (ent.Comp.Move)
        {
            case HelmMove.Spin:
                args.Input = new ShuttleInput(strong * 0.5f, Twist(ent.Comp.Spin * SpinSpeed, shuttle, body), 0f);
                return;
            case HelmMove.Jerk:
                var beat = (int) ((_timing.CurTime - ent.Comp.Started).TotalSeconds / JerkSeconds);
                var side = beat % 2 == 0 ? 1f : -1f;
                args.Input = new ShuttleInput(strong * side, Twist(beat % 3 == 0 ? ent.Comp.Spin * side * TurnSpeed : 0f, shuttle, body), 0f);
                return;
        }

        var speed = ent.Comp.Move == HelmMove.Ram ? top : MathF.Min(top, DriftSpeed);
        args.SetMaxVelocity = speed;
        var course = GetCourse(ent, args.ShuttleUid) * speed;
        var push = (-turn).RotateVec(course - body.LinearVelocity);
        var strafe = push.Length() > FullPush ? push.Normalized() : push / FullPush;
        if (ent.Comp.Move == HelmMove.Drift)
        {
            args.Input = new ShuttleInput(strafe * 0.5f, 0f, 0f);
            return;
        }

        var off = (float) Angle.ShortestDistance(turn, course.ToAngle() - strong.ToAngle()).Theta;
        args.Input = new ShuttleInput(strafe, Twist(Math.Clamp(off * 1.5f, -TurnSpeed, TurnSpeed), shuttle, body), 0f);
    }

    private Vector2 GetCourse(Entity<TechnovoidPossessedHelmComponent> ent, EntityUid ship)
    {
        if (ent.Comp.Move == HelmMove.Away || ent.Comp.Prey is not { } prey || TerminatingOrDeleted(prey) || Transform(prey).MapID != Transform(ship).MapID)
            return ent.Comp.Course;

        var way = Locate(prey).At - Locate(ship).At;
        if (way.LengthSquared() > 1f)
            ent.Comp.Course = way.Normalized();

        return _timing.CurTime < ent.Comp.BackUntil ? -ent.Comp.Course : ent.Comp.Course;
    }

    private float Twist(float want, ShuttleComponent shuttle, PhysicsComponent body)
    {
        var grip = MathF.Max(_movers.GetAngularAcceleration(shuttle, body) * 0.25f, 0.05f);
        return -Math.Clamp((want - body.AngularVelocity) / grip, -1f, 1f);
    }

    private static Vector2 GetStrongSide(ShuttleComponent shuttle)
    {
        var best = 2;
        for (var i = 0; i < shuttle.LinearThrust.Length; i++)
        {
            if (shuttle.LinearThrust[i] > shuttle.LinearThrust[best])
                best = i;
        }

        return best switch
        {
            0 => new Vector2(0f, -1f),
            1 => new Vector2(1f, 0f),
            2 => new Vector2(0f, 1f),
            _ => new Vector2(-1f, 0f),
        };
    }

    private void OnRammed(Entity<TechnovoidPossessedHelmComponent> ent, ref PilotedShuttleRelayedEvent<StartCollideEvent> args)
    {
        if (ent.Comp.Move != HelmMove.Ram || _timing.CurTime < ent.Comp.BackUntil || !HasComp<MapGridComponent>(args.Args.OtherEntity))
            return;

        ent.Comp.BackUntil = _timing.CurTime + BackTime;
        ent.Comp.Hits++;
    }
}
