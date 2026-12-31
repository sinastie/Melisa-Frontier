using Content.Server.DoAfter;
using Content.Server.Popups;
using Content.Shared._Technovoid.Wardrobe;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.Wardrobe;

public sealed partial class DecorParcelSystem : EntitySystem
{
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidDecorParcelComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<TechnovoidDecorParcelComponent, DecorPlaceDoAfterEvent>(OnPlace);
        SubscribeLocalEvent<TechnovoidDecorParcelComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<TechnovoidDecorParcelComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Item is { } item)
            args.PushMarkup(Loc.GetString("wardrobe-parcel-inside", ("item", _prototypes.Index(item).Name), ("count", ent.Comp.Left)));
    }

    private void OnInteract(Entity<TechnovoidDecorParcelComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || ent.Comp.Item is not { } item)
            return;

        args.Handled = true;
        if (!TryGetSpot(item, args.ClickLocation, out _))
        {
            _popup.PopupEntity(Loc.GetString("wardrobe-parcel-blocked"), args.User, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(
            new DoAfterArgs(EntityManager, args.User, ent.Comp.Time, new DecorPlaceDoAfterEvent(GetNetCoordinates(args.ClickLocation)), ent, used: ent)
            {
                NeedHand = true,
                BreakOnMove = true,
                BreakOnDamage = true,
            });
    }

    private void OnPlace(Entity<TechnovoidDecorParcelComponent> ent, ref DecorPlaceDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || ent.Comp.Left <= 0 || ent.Comp.Item is not { } item)
            return;

        args.Handled = true;
        if (!TryGetSpot(item, GetCoordinates(args.Spot), out var spot))
        {
            _popup.PopupEntity(Loc.GetString("wardrobe-parcel-blocked"), args.User, args.User);
            return;
        }

        var facing = _transform.GetWorldRotation(args.User) - _transform.GetWorldRotation(spot.EntityId);
        var decor = SpawnAttachedTo(item, spot, rotation: facing.GetCardinalDir().GetOpposite().ToAngle());
        EnsureComp<TechnovoidWardrobeGiftComponent>(decor);
        _audio.PlayPvs(ent.Comp.Sound, decor);

        ent.Comp.Left--;
        Dirty(ent);
        if (ent.Comp.Left <= 0)
            QueueDel(ent);
    }

    private bool TryGetSpot(EntProtoId item, EntityCoordinates click, out EntityCoordinates spot)
    {
        spot = default;
        if (!_turf.TryGetTileRef(click, out var tile)
            || tile.Value.Tile.IsEmpty
            || !TryComp(tile.Value.GridUid, out MapGridComponent? grid)
            || IsSolid(item) && _turf.IsTileBlocked(tile.Value, CollisionGroup.FullTileMask))
        {
            return false;
        }

        spot = _maps.GridTileToLocal(tile.Value.GridUid, grid, tile.Value.GridIndices);
        return true;
    }

    private bool IsSolid(EntProtoId item)
    {
        var prototype = _prototypes.Index(item);
        if (!prototype.TryGetComponent(out PhysicsComponent? body, _factory)
            || !body.CanCollide
            || !prototype.TryGetComponent(out FixturesComponent? fixtures, _factory))
        {
            return false;
        }

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard)
                return true;
        }

        return false;
    }
}
