using Content.Shared._Technovoid.Lighting;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Lighting;

public sealed partial class TechnovoidBeamSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ProtoId<TechnovoidBeamPrototype> Settings = "TechnovoidBeam";

    private const float ScanGap = 0.1f;
    private const float AimDeadZone = 0.1f;

    private readonly Dictionary<EntityUid, BeamMotion> _beams = new();
    private readonly HashSet<EntityUid> _masked = new();
    private readonly List<EntityUid> _released = new();

    private float _scan;
    private Angle? _aim;
    private Angle? _sent;
    private TimeSpan _nextSend;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidGroundLightComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<TechnovoidGroundLightComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<TechnovoidGroundLightComponent, EntGotRemovedFromContainerMessage>(OnRemoved);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var beam = _prototypes.Index(Settings);
        _scan -= frameTime;
        if (_scan <= 0f)
        {
            _scan = ScanGap;
            Scan(beam);
        }

        Angle? own = null;
        foreach (var (uid, motion) in _beams)
        {
            if (!TryComp<PointLightComponent>(uid, out var light) || !light.Enabled || GetCarrier(uid) is not { } carrier)
            {
                _released.Add(uid);
                continue;
            }

            var body = _transform.GetWorldRotation(carrier.Holder);
            var target = body;
            if (_hands.IsHolding(carrier.Holder, carrier.Item) && GetAim(carrier.Holder) is { } aim)
            {
                target = Limit(aim, body, beam.Reach);
                if (carrier.Holder == _player.LocalEntity)
                    own = aim;
            }

            motion.Update(beam, target, _transform.GetWorldPosition(carrier.Holder), frameTime);
            Turn(light, motion.Heading - _transform.GetWorldRotation(uid));
        }

        foreach (var uid in _released)
        {
            _beams.Remove(uid);
            Rest(uid, !_containers.IsEntityInContainer(uid));
        }

        _released.Clear();
        Send(beam, own);
    }

    private void OnStartup(Entity<TechnovoidGroundLightComponent> ent, ref ComponentStartup args)
    {
        Rest(ent, !_containers.IsEntityInContainer(ent));
    }

    private void OnInserted(Entity<TechnovoidGroundLightComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        Rest(ent, false);
    }

    private void OnRemoved(Entity<TechnovoidGroundLightComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        Rest(ent, true);
    }

    private void Rest(EntityUid uid, bool ground)
    {
        if (TryComp<PointLightComponent>(uid, out var light))
            Turn(light, ground && TryComp<TechnovoidGroundLightComponent>(uid, out var lens) ? lens.Turn : Angle.Zero);
    }

    private static void Turn(PointLightComponent light, Angle rotation)
    {
#pragma warning disable RA0002
        light.Rotation = rotation;
#pragma warning restore RA0002
    }

    private void Scan(TechnovoidBeamPrototype beam)
    {
        _masked.RemoveWhere(uid => !HasComp<PointLightComponent>(uid));

        var query = EntityQueryEnumerator<PointLightComponent, ItemComponent>();
        while (query.MoveNext(out var uid, out var light, out _))
        {
            if (light.LightMask is not { } mask || !beam.Replace.Contains(mask))
                continue;

            if (_masked.Add(uid))
                _lights.SetMask(beam.Mask, light);

            if (!light.Enabled || _beams.ContainsKey(uid) || GetCarrier(uid) is null)
                continue;

            var heading = SharedPointLightSystem.GetMaskWorldRotation(light, _transform.GetWorldRotation(uid));
            _beams.Add(uid, new BeamMotion(heading, uid.Id % 100));
        }
    }

    private (EntityUid Holder, EntityUid Item)? GetCarrier(EntityUid light)
    {
        var item = light;
        while (_containers.TryGetContainingContainer((item, null, null), out var container))
        {
            if (HasComp<MobStateComponent>(container.Owner))
                return (container.Owner, item);

            item = container.Owner;
        }

        return null;
    }

    private Angle? GetAim(EntityUid holder)
    {
        if (holder != _player.LocalEntity)
            return CompOrNull<TechnovoidBeamAimComponent>(holder)?.Aim;

        var cursor = _input.MouseScreenPosition;
        if (!cursor.IsValid || _ui.CurrentlyHovered is not IViewportControl)
            return _aim;

        var spot = _eye.PixelToMap(cursor);
        var from = _transform.GetMapCoordinates(holder);
        var offset = spot.Position - from.Position;
        if (spot.MapId == from.MapId && offset.Length() >= AimDeadZone)
            _aim = offset.ToWorldAngle();

        return _aim;
    }

    private static Angle Limit(Angle aim, Angle body, float degrees)
    {
        var limit = MathHelper.DegreesToRadians(degrees);
        return new Angle(body.Theta + Math.Clamp(Angle.ShortestDistance(body, aim).Theta, -limit, limit));
    }

    private void Send(TechnovoidBeamPrototype beam, Angle? own)
    {
        if (own is not { } aim)
        {
            _sent = null;
            return;
        }

        if (_sent is { } last &&
            (_timing.RealTime < _nextSend || Math.Abs(Angle.ShortestDistance(last, aim).Degrees) < beam.SendStep))
            return;

        _sent = aim;
        _nextSend = _timing.RealTime + beam.SendGap;
        RaiseNetworkEvent(new TechnovoidBeamAimEvent(aim));
    }
}
