using System.Linq;
using System.Numerics;
using Content.Shared.Buckle.Components;
using Content.Shared.Climbing.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;
using Content.Shared.Placeable;
using Content.Shared.Standing;
using Content.Shared.Tag;
using Content.Shared.Toilet.Components;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._LuaM.RpPanel;

public sealed partial class RpStateSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TagSystem _tags = default!;

    private const float NearRange = 1f;
    private const float OnBedRange = 0.7f;
    private const float OnTableRange = 0.8f;
    private const float ClickRange = 0.3f;
    private const float ArousedLevel = 30f;
    private const float EdgeLevel = 60f;
    private const RpState Poses = RpState.Standing | RpState.Sitting | RpState.Lying | RpState.OnFloor |
                                  RpState.OnBed | RpState.OnTable | RpState.Carried;

    private static readonly string[] MouthSlots = { "mask", "head", "balaclava" };
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    private readonly HashSet<EntityUid> _near = new();

    public RpScene GetScene(EntityUid user, EntityUid target)
    {
        var state = GetState(user);
        return new RpScene(state, user == target ? state : GetState(target));
    }

    public RpState GetState(EntityUid uid)
    {
        return GetClothes(uid) | GetPose(uid) | GetArousal(uid);
    }

    public RpState GetSpotState(EntityUid spot)
    {
        if (TryComp<StrapComponent>(spot, out var strap) && strap.Enabled &&
            strap.Position != StrapPosition.None &&
            !HasComp<VehicleComponent>(spot) && !HasComp<ToiletComponent>(spot))
            return strap.Position == StrapPosition.Down ? RpState.OnBed : RpState.Sitting;

        if (IsTable(spot))
            return RpState.OnTable;

        return IsWall(spot) ? RpState.NearWall : RpState.None;
    }

    public EntityUid? FindSpot(EntityCoordinates point)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(point, ClickRange, _near, LookupFlags.Uncontained);
        return GetSpots(_transform.ToMapCoordinates(point).Position).Select(spot => (EntityUid?) spot.Spot).FirstOrDefault();
    }

    public Dictionary<RpState, EntityUid> GetSpots(EntityUid user)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(user, NearRange, _near, LookupFlags.Uncontained);
        return GetSpots(_transform.GetWorldPosition(user))
            .GroupBy(spot => spot.State)
            .ToDictionary(group => group.Key, group => group.First().Spot);
    }

    private List<(RpState State, EntityUid Spot)> GetSpots(Vector2 position)
    {
        return _near
            .Select(spot => (State: GetSpotState(spot), Spot: spot))
            .Where(spot => spot.State is not (RpState.None or RpState.NearWall))
            .OrderBy(spot => Vector2.Distance(position, _transform.GetWorldPosition(spot.Spot)))
            .ToList();
    }

    public bool TryGetSpotScene(EntityUid user, EntityUid spot, RpInteraction interaction, out RpScene scene)
    {
        scene = default;
        var place = GetSpotState(spot);
        var state = GetState(user);
        if (place == RpState.None || state.HasFlag(RpState.Carried) || interaction.UserRule?.Uses(place) != true)
            return false;

        foreach (var pose in GetSpotPoses(place, state.HasFlag(RpState.OnFloor) || state.HasFlag(RpState.OnTable | RpState.Lying)))
        {
            var there = state & ~Poses | pose;
            scene = new RpScene(there, there);
            if (interaction.FitsScene(scene))
                return true;
        }

        return false;
    }

    private static RpState[] GetSpotPoses(RpState place, bool down)
    {
        switch (place)
        {
            case RpState.OnBed:
                return new[] { RpState.OnBed | RpState.NearBed | RpState.Lying };
            case RpState.Sitting:
                return new[] { RpState.Sitting };
            case RpState.OnTable:
                var lying = RpState.OnTable | RpState.NearTable | RpState.Lying;
                return down ? new[] { lying } : new[] { RpState.OnTable | RpState.NearTable | RpState.Standing, lying };
            default:
                return new[] { RpState.NearWall | (down ? RpState.Lying | RpState.OnFloor : RpState.Standing) };
        }
    }

    private bool IsTable(EntityUid uid)
    {
        return HasComp<ClimbableComponent>(uid) && TryComp<PlaceableSurfaceComponent>(uid, out var table) && table.IsPlaceable;
    }

    private bool IsWall(EntityUid uid)
    {
        return _tags.HasTag(uid, WallTag) || _tags.HasTag(uid, WindowTag);
    }

    private RpState GetClothes(EntityUid uid)
    {
        var state = RpState.None;
        var bra = Wears(uid, "bra");
        var pants = Wears(uid, "pants");

        if (Wears(uid, "outerClothing") || Wears(uid, "jumpsuit"))
        {
            state |= RpState.Dressed;
        }
        else
        {
            state |= RpState.Undressed;
            state |= bra || pants ? RpState.Underwear : RpState.Naked;

            if (!bra)
                state |= RpState.BareTop;

            if (!pants)
                state |= RpState.BareBottom;
        }

        if (!Wears(uid, "gloves"))
            state |= RpState.BareHands;

        if (!Wears(uid, "shoes"))
            state |= Wears(uid, "socks") ? RpState.Stockings : RpState.Barefoot;

        if (!MouthSlots.Any(slot => _inventory.TryGetSlotEntity(uid, slot, out var item) && CoversMouth(item.Value)))
            state |= RpState.FreeMouth;

        return state;
    }

    private RpState GetPose(EntityUid uid)
    {
        var xform = Transform(uid);
        if (HasComp<HumanoidAppearanceComponent>(xform.ParentUid))
            return RpState.Carried;

        var state = RpState.None;
        var strap = CompOrNull<StrapComponent>(CompOrNull<BuckleComponent>(uid)?.BuckledTo);
        var onBed = strap?.Position == StrapPosition.Down;
        var lying = onBed || strap == null && _standing.IsDown(uid);
        var climbing = CompOrNull<ClimbingComponent>(uid)?.IsClimbing == true;
        var onTable = false;
        var position = _transform.GetWorldPosition(xform);

        _near.Clear();
        _lookup.GetEntitiesInRange(uid, NearRange, _near, LookupFlags.Uncontained);
        foreach (var other in _near)
        {
            if (other == uid)
                continue;

            var distance = Vector2.Distance(position, _transform.GetWorldPosition(other));
            if (TryComp<StrapComponent>(other, out var bed) && bed.Position == StrapPosition.Down)
            {
                state |= RpState.NearBed;
                onBed |= lying && distance <= OnBedRange;
            }

            if (IsTable(other))
            {
                state |= RpState.NearTable;
                onTable |= climbing && distance <= OnTableRange;
            }

            if (IsWall(other))
                state |= RpState.NearWall;
        }

        if (onBed)
            state |= RpState.OnBed;

        if (onTable)
            state |= RpState.OnTable;

        if (lying)
            state |= onBed || onTable ? RpState.Lying : RpState.Lying | RpState.OnFloor;
        else
            state |= strap != null ? RpState.Sitting : RpState.Standing;

        return state;
    }

    private RpState GetArousal(EntityUid uid)
    {
        if (!TryComp<RpArousalComponent>(uid, out var arousal))
            return RpState.None;

        return arousal.GetValue(_timing.CurTime) switch
        {
            >= EdgeLevel => RpState.Aroused | RpState.Edge,
            >= ArousedLevel => RpState.Aroused,
            _ => RpState.None,
        };
    }

    private bool Wears(EntityUid uid, string slot)
    {
        return _inventory.TryGetSlotEntity(uid, slot, out _);
    }

    private bool CoversMouth(EntityUid item)
    {
        if (TryComp<MaskComponent>(item, out var mask))
            return !mask.IsToggled;

        return TryComp<IdentityBlockerComponent>(item, out var blocker)
               && blocker.Enabled
               && blocker.Coverage.HasFlag(IdentityBlockerCoverage.MOUTH);
    }
}
