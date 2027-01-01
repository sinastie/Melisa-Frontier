using System.Numerics;
using Content.Server.Physics.Controllers;
using Content.Server.Popups;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Technovoid.RescueCar;
using Content.Shared.Audio;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.RescueCar;

public sealed partial class RescueCarDriveSystem : VirtualController
{
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedMapSystem _maps = default!;

    private const float LeaveSpeed = 5f;
    private const float FarSpeed = 7f;
    private const float NearSpeed = 2.5f;
    private const float Standoff = 4f;
    private const float Rest = 0.05f;
    private static readonly TimeSpan LeaveTime = TimeSpan.FromSeconds(0.9);
    private static readonly TimeSpan DockTime = TimeSpan.FromSeconds(20);

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(MoverController));
        base.Initialize();
        SubscribeLocalEvent<RescueCarComponent, TileFrictionEvent>(OnFriction);
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);
        var query = EntityQueryEnumerator<RescueCarComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var car, out var body, out var xform))
        {
            Drive((uid, car), body, xform, frameTime);
        }
    }

    public bool IsDocked(RescueCarComponent car)
    {
        return TryComp(car.Port, out DockingComponent? port) && port.Docked;
    }

    public void ToggleDock(Entity<RescueCarComponent> ent)
    {
        var car = ent.Comp;
        if (car.Port is not { } port || !TryComp(port, out DockingComponent? ours))
            return;

        if (ours.Docked)
        {
            if (!_docking.CanShuttleUndock(ent))
            {
                Say(car, "rescue-car-dock-locked");
                return;
            }

            _docking.Undock((port, ours));
            car.LeaveEnd = _timing.CurTime + LeaveTime;
            return;
        }

        if (car.Target != null || car.Auto)
        {
            var docking = car.Target != null || car.Berthing;
            Halt(car);
            Say(car, docking ? "rescue-car-dock-cancel" : "rescue-car-nav-stop");
            return;
        }

        if (FindPort(ent, (port, ours)) is not { } target)
        {
            Say(car, "rescue-car-dock-none");
            return;
        }

        car.Held = GetWish(car, out _) != Vector2.Zero;
        StartApproach(car, port, target);
        Say(car, "rescue-car-dock-start");
    }

    private void StartApproach(RescueCarComponent car, EntityUid port, EntityUid target)
    {
        var far = (TransformSystem.GetWorldPosition(port) - TransformSystem.GetWorldPosition(target)).Length();
        car.Target = target;
        car.GiveUp = _timing.CurTime + DockTime + TimeSpan.FromSeconds(far / FarSpeed);
    }

    private void Drive(Entity<RescueCarComponent> ent, PhysicsComponent body, TransformComponent xform, float frameTime)
    {
        var car = ent.Comp;
        if (TerminatingOrDeleted(car.Driver))
            car.Driver = null;

        var jump = CompOrNull<FTLComponent>(ent);
        var gone = jump is { State: FTLState.Travelling or FTLState.Arriving };
        if (body.BodyType != BodyType.Dynamic || gone || IsDocked(car) || HasComp<PreventPilotComponent>(ent))
        {
            Halt(car);
            SetThrust(ent, gone);
            return;
        }

        var rotation = TransformSystem.GetWorldRotation(xform);
        var wish = GetWish(car, out var boost);
        var goal = wish * (boost ? car.Boost : car.Speed);
        Angle? nose = wish == Vector2.Zero ? null : GetNose(wish);
        var busy = wish != Vector2.Zero;
        if (!busy)
            car.Held = false;
        else if (!car.Held)
            Halt(car);

        if (jump is { State: FTLState.Starting })
        {
            goal = Vector2.Zero;
            nose = jump.TargetAngle;
            busy = true;
        }
        else if (car.Target != null)
        {
            if (Approach(ent, body, rotation, out var near, out var side))
            {
                goal = near;
                nose = side;
                busy = true;
            }
            else if (IsDocked(car))
            {
                SetThrust(ent, false);
                return;
            }
        }
        else if (_timing.CurTime < car.LeaveEnd)
        {
            goal = rotation.RotateVec(Vector2.UnitY) * LeaveSpeed;
            nose = null;
            busy = true;
        }
        else if (car.Auto && Steer(ent, body, xform, rotation, out var way))
        {
            goal = way;
            nose = GetNose(way);
            busy = true;
        }

        SetThrust(ent, busy);
        if (!busy && body.LinearVelocity.Length() < Rest && MathF.Abs(body.AngularVelocity) < Rest)
        {
            if (body.LinearVelocity != Vector2.Zero)
                PhysicsSystem.SetLinearVelocity(ent, Vector2.Zero, body: body);
            if (body.AngularVelocity != 0f)
                PhysicsSystem.SetAngularVelocity(ent, 0f, body: body);

            return;
        }

        var gap = nose is { } want ? Angle.ShortestDistance(rotation, want).Theta : 0.0;
        var grip = car.Target != null ? 3.2f : car.Auto ? AutoGrip : 0.35f + 0.65f * MathF.Max(0f, (float) Math.Cos(gap));
        var velocity = Vector2.Lerp(body.LinearVelocity, goal, MathF.Min(1f, frameTime * car.Pull * grip));
        var spin = (float) Math.Clamp(gap * 6.0, -car.Turn, car.Turn);
        var turn = MathHelper.Lerp(body.AngularVelocity, spin, MathF.Min(1f, frameTime * 12f));
        PhysicsSystem.SetLinearVelocity(ent, velocity, body: body);
        PhysicsSystem.SetAngularVelocity(ent, turn, body: body);
    }

    private bool Approach(Entity<RescueCarComponent> ent, PhysicsComponent body, Angle rotation, out Vector2 goal, out Angle nose)
    {
        goal = Vector2.Zero;
        nose = rotation;
        var car = ent.Comp;
        if (car.Port is not { } port
            || car.Target is not { } target
            || _timing.CurTime > car.GiveUp
            || !TryComp(port, out DockingComponent? ours)
            || !TryComp(target, out DockingComponent? theirs)
            || !IsFree(ent, ours, (target, theirs), Transform(target)))
        {
            car.Target = null;
            Say(car, "rescue-car-dock-fail");
            return false;
        }

        var (there, side) = TransformSystem.GetWorldPositionRotation(target);
        var outward = side.ToWorldVec();
        var off = TransformSystem.GetWorldPosition(port) - there;
        var ahead = Vector2.Dot(off, outward);
        var drift = (off - outward * ahead).Length();
        nose = side + Angle.FromDegrees(180) - Transform(port).LocalRotation;
        var skew = Math.Abs(Angle.ShortestDistance(rotation, nose).Theta);

        if (drift < 0.12f && ahead < 1.2f && skew < 0.03)
        {
            car.Target = null;
            if (!_docking.CanDock((port, ours), (target, theirs)))
            {
                Say(car, "rescue-car-dock-fail");
                return false;
            }

            _docking.Dock((port, ours), (target, theirs));
            AlignView(ent);
            return false;
        }

        var lined = drift < 0.4f && skew < 0.12 && ahead < Standoff + 1f;
        var middle = body.LocalCenter;
        var pose = there + outward * (lined ? 1f : Standoff) - nose.RotateVec(Transform(port).LocalPosition - middle);
        goal = (pose - TransformSystem.GetWorldPosition(ent) - rotation.RotateVec(middle)) * 2f;
        var top = lined ? NearSpeed : Math.Clamp(goal.Length() / 4f, FarSpeed, car.Speed);
        if (goal.Length() > top)
            goal = goal.Normalized() * top;

        if (Transform(target).GridUid is { } grid && TryComp(grid, out PhysicsComponent? other))
            goal += other.LinearVelocity;

        return true;
    }

    private EntityUid? FindPort(Entity<RescueCarComponent> ent, Entity<DockingComponent> port)
    {
        EntityUid? best = null;
        var range = ent.Comp.DockRange;
        var map = Transform(ent).MapID;
        var here = TransformSystem.GetWorldPosition(port);
        var query = EntityQueryEnumerator<DockingComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var dock, out var xform))
        {
            if (xform.MapID != map || xform.GridUid == ent.Owner)
                continue;

            var (there, side) = TransformSystem.GetWorldPositionRotation(xform);
            var off = here - there;
            if (off.Length() >= range
                || Vector2.Dot(off, side.ToWorldVec()) < 0.5f
                || !IsFree(ent, port.Comp, (uid, dock), xform))
            {
                continue;
            }

            best = uid;
            range = off.Length();
        }

        return best;
    }

    private bool IsFree(EntityUid car, DockingComponent ours, Entity<DockingComponent> theirs, TransformComponent xform)
    {
        return !theirs.Comp.Docked
               && xform.Anchored
               && (ours.DockType & theirs.Comp.DockType) != DockType.None
               && _docking.CanShuttleDock(car, ours)
               && _docking.CanShuttleDock(xform.GridUid, theirs.Comp);
    }

    private Vector2 GetWish(RescueCarComponent car, out bool boost)
    {
        boost = false;
        if (car.Driver is not { } user
            || !TryComp(user, out RescueCarDriverComponent? driver)
            || !TryComp(user, out InputMoverComponent? mover)
            || _mobs.IsIncapacitated(user))
        {
            return Vector2.Zero;
        }

        var held = SharedMoverController.GetNormalizedMovement(mover.HeldMoveButtons);
        var side = new Vector2(
            Step(held, MoveButtons.Right) - Step(held, MoveButtons.Left),
            Step(held, MoveButtons.Up) - Step(held, MoveButtons.Down));
        if (side == Vector2.Zero)
            return Vector2.Zero;

        boost = (held & MoveButtons.Walk) != 0;
        return driver.View.RotateVec(side.Normalized());
    }

    private static int Step(MoveButtons held, MoveButtons button)
    {
        return (held & button) != 0 ? 1 : 0;
    }

    private void AlignView(Entity<RescueCarComponent> ent)
    {
        if (ent.Comp.Driver is not { } user || !TryComp(user, out RescueCarDriverComponent? driver))
            return;

        var turn = TransformSystem.GetWorldRotation(ent);
        driver.View = turn + (driver.View - turn).RoundToCardinalAngle();
        Dirty(user, driver);
    }

    private void SetThrust(Entity<RescueCarComponent> ent, bool value)
    {
        if (ent.Comp.Thrust == value)
            return;

        ent.Comp.Thrust = value;
        Dirty(ent);
        if (ent.Comp.Body is { } body)
            _ambient.SetAmbience(body, value);
    }

    private void Say(RescueCarComponent car, string line)
    {
        if (car.Driver is { } user)
            _popup.PopupEntity(Loc.GetString(line), user, user);
    }

    private void OnFriction(Entity<RescueCarComponent> ent, ref TileFrictionEvent args)
    {
        if (!IsDocked(ent.Comp))
            args.Modifier = 0f;
    }
}
