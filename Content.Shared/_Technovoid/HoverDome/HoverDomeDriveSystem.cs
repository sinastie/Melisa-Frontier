using System.Numerics;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Access.Components;
using Content.Shared.CCVar;
using Content.Shared.Movement.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._Technovoid.HoverDome;

public sealed partial class HoverDomeDriveSystem : VirtualController
{
    [Dependency] private EventUplinkSystem _uplinks = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMoverController _mover = default!;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(SharedMoverController));
        base.Initialize();
        SubscribeLocalEvent<HoverDomeComponent, MapInitEvent>(OnMapInit, after: [typeof(MovementSpeedModifierSystem)]);
        SubscribeLocalEvent<HoverDomeComponent, GetAdditionalAccessEvent>(OnAccess);
        SubscribeLocalEvent<HoverDomeComponent, RefreshWeightlessModifiersEvent>(OnRefresh);
        SubscribeLocalEvent<HoverDomeComponent, HoverDomeDashEvent>(OnDash);
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);
        var query = EntityQueryEnumerator<HoverDomeComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var dome, out var body))
        {
            if (dome.DashEnd == TimeSpan.Zero
                || _net.IsClient && (!prediction || dome.Pilot != _players.LocalEntity || !body.Predict))
            {
                continue;
            }

            var velocity = dome.DashVelocity;
            if (_timing.CurTime >= dome.DashEnd)
            {
                velocity = velocity.Normalized() * dome.Speed;
                dome.DashEnd = TimeSpan.Zero;
                Dirty(uid, dome);
            }

            PhysicsSystem.SetLinearVelocity(uid, velocity, body: body);
        }
    }

    public bool IsAllowed(Entity<HoverDomeComponent> dome, EntityUid user)
    {
        return _uplinks.IsAllowed(user, dome.Comp.Role);
    }

    public bool IsPilot(EntityUid user, EntityUid dome)
    {
        return TryComp(dome, out HoverDomeComponent? comp) && comp.Pilot == user;
    }

    public void Refresh(Entity<HoverDomeComponent> ent)
    {
        var top = Math.Min(ent.Comp.Speed * ent.Comp.Boost, HoverDomeLimits.TopSpeed);
        _speed.ChangeBaseSpeed(ent, top, ent.Comp.Speed, GetAcceleration(ent.Comp));
        _speed.RefreshWeightlessModifiers(ent);
    }

    private static float GetAcceleration(HoverDomeComponent dome)
    {
        return 24f - 21f * dome.Softness;
    }

    private void OnMapInit(Entity<HoverDomeComponent> ent, ref MapInitEvent args)
    {
        Refresh(ent);
    }

    private void OnAccess(Entity<HoverDomeComponent> ent, ref GetAdditionalAccessEvent args)
    {
        if (ent.Comp.Pilot is { } pilot)
            args.Entities.Add(pilot);
    }

    private void OnRefresh(Entity<HoverDomeComponent> ent, ref RefreshWeightlessModifiersEvent args)
    {
        var friction = (11f - 9.6f * ent.Comp.Softness) / Math.Max(_config.GetCVar(CCVars.AirFriction), 0.01f);
        args.WeightlessModifier = 1f;
        args.WeightlessAcceleration = GetAcceleration(ent.Comp);
        args.WeightlessFriction = friction * 0.6f;
        args.WeightlessFrictionNoInput = friction;
    }

    private void OnDash(Entity<HoverDomeComponent> ent, ref HoverDomeDashEvent args)
    {
        if (args.Handled || args.Performer != ent.Comp.Pilot)
            return;

        args.Handled = true;
        var side = _mover.GetWishDir(ent.Owner);
        if (side == Vector2.Zero)
            side = TransformSystem.GetWorldRotation(ent).ToWorldVec();

        ent.Comp.DashVelocity = side.Normalized() * HoverDomeLimits.TopSpeed;
        ent.Comp.DashEnd = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.Dash / HoverDomeLimits.TopSpeed);
        Dirty(ent);
        _audio.PlayPredicted(ent.Comp.DashSound, ent, args.Performer);
    }
}
