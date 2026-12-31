using System.Numerics;
using Content.Client._CE.ZLevels.Core;
using Content.Client._Mono.Movement.Systems;
using Content.Client.Actions;
using Content.Shared._Technovoid.HoverDome;
using Content.Shared.Actions;
using Content.Shared.Input;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Containers;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._Technovoid.HoverDome;

public sealed partial class HoverDomeLookSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private const float Pixel = 1f / 32f;
    private const float BobRate = 2.2f;
    private const float BobSize = 1.2f;
    private const float PilotRise = 4f;
    private const float PatientDrop = -18f;
    private const float HitTime = 0.42f;
    private const float SolidGlass = 0.8f;
    private const float FastShare = 1.15f;
    private const float CrowdRange = 1.8f;
    private const float DiscBack = 0.35f;
    private const float GlassHalf = 0.75f;
    public const float GlassLow = -0.6875f;
    private static readonly TimeSpan TraceGap = TimeSpan.FromSeconds(1.0 / 60);
    private static readonly EntProtoId GlassId = "TechnovoidHoverDomeGlass";

    private readonly HoverDomeTrailOverlay _trail = new();
    private readonly HashSet<Entity<HoverDomeComponent>> _domes = new();
    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(CEClientZLevelsPostAnimSystem));
        SubscribeLocalEvent<HoverDomeComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<HoverDomeRiderComponent, ComponentShutdown>(OnLeave);
        SubscribeNetworkEvent<HoverDomeHitEvent>(OnHit);
        _overlays.AddOverlay(_trail);

        CommandBinds.Builder
            .BindBefore(
                ContentKeyFunctions.ToggleFocus,
                new PointerInputCmdHandler(OnDashKey, outsidePrediction: true),
                typeof(FocusToggleSystem))
            .Register<HoverDomeLookSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_trail);
        CommandBinds.Unregister<HoverDomeLookSystem>();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var bob = MathF.Round(MathF.Sin((float) (_timing.RealTime.TotalSeconds % 3600) * BobRate) * BobSize) * Pixel;
        var domes = EntityQueryEnumerator<HoverDomeComponent, SpriteComponent, TransformComponent>();
        while (domes.MoveNext(out var uid, out var dome, out var sprite, out var xform))
        {
            if (xform.MapID != MapId.Nullspace)
                UpdateDome((uid, dome), sprite, xform, bob, frameTime);
        }

        var riders = EntityQueryEnumerator<HoverDomeRiderComponent, SpriteComponent>();
        while (riders.MoveNext(out var uid, out var rider, out var sprite))
        {
            if (!TryComp(rider.Dome, out HoverDomeComponent? dome) || !TryComp(rider.Dome, out HoverDomeLookComponent? look))
                continue;

            UpdateSeat((uid, sprite), bob + GetSeat(rider, dome) * Pixel, GetDepth(look.High, rider.Patient));
            sprite.RenderOrder = GetOrder(look.High, rider.Patient);
            if (!rider.Patient)
                SetLow(look, look.High ? GlassLow : _sprite.GetLocalBounds((uid, sprite)).Bottom + sprite.Offset.Y - bob - Pixel);
        }
    }

    private static float GetSeat(HoverDomeRiderComponent rider, HoverDomeComponent dome)
    {
        if (rider.Patient)
            return PatientDrop;

        return dome.Patient == null ? 0f : PilotRise;
    }

    private static int GetDepth(bool high, bool patient)
    {
        return (int) (high ? DrawDepth.Overdoors : patient ? DrawDepth.BelowMobs : DrawDepth.Mobs);
    }

    private static uint GetOrder(bool high, bool patient)
    {
        return patient ? uint.MaxValue - 2 : high ? uint.MaxValue - 1 : 0;
    }

    private void SetLow(HoverDomeLookComponent look, float low)
    {
        low = MathF.Min(low, GlassLow);
        if (look.Low == low)
            return;

        look.Low = low;
        _sprite.LayerSetOffset(look.Glass, "anchor", new Vector2(0f, low + GlassHalf));
    }

    private void Raise(Entity<SpriteComponent> disc, HoverDomeLookComponent look, bool high)
    {
        look.High = high;
        var depth = (int) (high ? DrawDepth.Overdoors : DrawDepth.BelowMobs);
        if (disc.Comp.DrawDepth != depth)
            _sprite.SetDrawDepth(disc.AsNullable(), depth);

        if (!TryComp(look.Glass, out SpriteComponent? glass))
            return;

        depth = GetDepth(high, false);
        if (glass.DrawDepth != depth)
            _sprite.SetDrawDepth((look.Glass, glass), depth);

        glass.RenderOrder = high ? uint.MaxValue : 0;
    }

    private bool IsCrowded(EntityUid dome, TransformComponent xform)
    {
        _domes.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, CrowdRange, _domes, LookupFlags.Uncontained);
        foreach (var other in _domes)
        {
            if (other.Owner != dome)
                return true;
        }

        _mobs.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, CrowdRange, _mobs, LookupFlags.Uncontained);
        var centre = _transform.GetWorldPosition(xform);
        foreach (var mob in _mobs)
        {
            if (_eye.CurrentEye.Rotation.RotateVec(_transform.GetWorldPosition(mob) - centre).Y < DiscBack)
                return true;
        }

        return false;
    }

    private void UpdateDome(Entity<HoverDomeComponent> ent, SpriteComponent sprite, TransformComponent xform, float bob, float frameTime)
    {
        if (!TryComp(ent, out HoverDomeLookComponent? look))
        {
            look = AddComp<HoverDomeLookComponent>(ent);
            look.Glass = Spawn(GlassId, new EntityCoordinates(ent, Vector2.Zero));
            Paint(ent, look);
        }

        var lift = new Vector2(0f, bob);
        if (sprite.Offset != lift)
        {
            _sprite.SetOffset((ent.Owner, sprite), lift);
            _sprite.LayerSetOffset((ent.Owner, sprite), "shadow", new Vector2(0f, -bob - Pixel));
            _sprite.SetOffset(look.Glass, lift);
        }

        _sprite.SetVisible(look.Glass, !_containers.IsEntityInContainer(ent));
        Raise((ent, sprite), look, !IsCrowded(ent, xform));
        if (ent.Comp.Pilot == null)
            SetLow(look, GlassLow);

        if (look.Hit > 0f && (look.Hit -= frameTime) <= 0f)
            _sprite.LayerSetVisible(look.Glass, "hit", false);

        if (ent.Comp.Pilot == null
            || _timing.RealTime < look.NextTrace
            || !TryComp(ent, out PhysicsComponent? body)
            || body.LinearVelocity.Length() < ent.Comp.Speed * FastShare)
        {
            return;
        }

        look.NextTrace = _timing.RealTime + TraceGap;
        _trail.Add(new HoverDomeTrace(xform.Coordinates, GetTint(ent.Comp), _timing.RealTime));
    }

    private void UpdateSeat(Entity<SpriteComponent> rider, float lift, int depth)
    {
        if (!TryComp(rider, out HoverDomeSeatComponent? seat))
        {
            seat = AddComp<HoverDomeSeatComponent>(rider);
            seat.Depth = rider.Comp.DrawDepth;
            seat.DepthWritten = seat.Depth;
        }

        if (rider.Comp.DrawDepth != seat.DepthWritten)
            seat.Depth = rider.Comp.DrawDepth;

        seat.DepthWritten = depth;
        if (rider.Comp.DrawDepth != depth)
            _sprite.SetDrawDepth(rider.AsNullable(), depth);

        if (rider.Comp.Offset != seat.Written)
            seat.Clean = rider.Comp.Offset;

        seat.Written = seat.Clean + new Vector2(0f, lift);
        if (rider.Comp.Offset != seat.Written)
            _sprite.SetOffset(rider.AsNullable(), seat.Written);
    }

    private static Color GetTint(HoverDomeComponent dome)
    {
        return HoverDomeLimits.Tints[Math.Clamp(dome.Tint, 0, HoverDomeLimits.Tints.Length - 1)];
    }

    private void Paint(Entity<HoverDomeComponent> ent, HoverDomeLookComponent look)
    {
        var tint = GetTint(ent.Comp);
        var solid = ent.Comp.Density / SolidGlass;
        var glass = tint.WithAlpha(MathF.Min(1f, solid));
        _sprite.LayerSetColor(ent.Owner, "under", tint);
        _sprite.LayerSetColor(ent.Owner, "glow", tint);
        _sprite.LayerSetColor(ent.Owner, "back", glass);
        _sprite.LayerSetColor(look.Glass, "dome", glass);
        _sprite.LayerSetColor(look.Glass, "thick", tint.WithAlpha(Math.Clamp(solid - 1f, 0f, 1f)));
        _sprite.LayerSetVisible(look.Glass, "thick", solid > 1f);
        _sprite.LayerSetVisible(look.Glass, "gloss", ent.Comp.Gloss);
        _sprite.LayerSetColor(look.Glass, "hit", tint);
    }

    private void OnState(Entity<HoverDomeComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (TryComp(ent, out HoverDomeLookComponent? look))
            Paint(ent, look);

        if (_ui.TryGetOpenUi<HoverDomeBoundUserInterface>(ent.Owner, HoverDomeUiKey.Key, out var panel))
            panel.Refresh();
    }

    private void OnLeave(Entity<HoverDomeRiderComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent)
            || !TryComp(ent, out HoverDomeSeatComponent? seat)
            || !TryComp(ent, out SpriteComponent? sprite))
        {
            return;
        }

        if (sprite.Offset == seat.Written)
            _sprite.SetOffset((ent.Owner, sprite), seat.Clean);
        if (sprite.DrawDepth == seat.DepthWritten)
            _sprite.SetDrawDepth((ent.Owner, sprite), seat.Depth);

        sprite.RenderOrder = 0;

        RemCompDeferred<HoverDomeSeatComponent>(ent);
    }

    private void OnHit(HoverDomeHitEvent args)
    {
        if (!TryGetEntity(args.Dome, out var dome) || !TryComp(dome, out HoverDomeLookComponent? look))
            return;

        var side = _eye.CurrentEye.Rotation.RotateVec(args.Side);
        var state = MathF.Abs(side.X) > MathF.Abs(side.Y)
            ? side.X > 0f ? "hit-e" : "hit-w"
            : side.Y > 0f ? "hit-n" : "hit-s";
        look.Hit = HitTime;
        _sprite.LayerSetRsiState(look.Glass, "hit", state);
        _sprite.LayerSetAnimationTime(look.Glass, "hit", 0f);
        _sprite.LayerSetVisible(look.Glass, "hit", true);
    }

    private bool OnDashKey(ICommonSession? session, EntityCoordinates coordinates, EntityUid target)
    {
        if (_players.LocalEntity is not { } user || !TryComp(user, out HoverDomeRiderComponent? rider) || rider.Patient)
            return false;

        foreach (var (id, action) in _actions.GetClientActions())
        {
            if (action is not InstantActionComponent { Event: HoverDomeDashEvent })
                continue;

            _actions.TriggerAction(id, action);
            break;
        }

        return true;
    }
}
