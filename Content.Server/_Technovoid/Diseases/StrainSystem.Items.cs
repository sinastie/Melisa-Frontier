using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Objectives.Components.Targets;
using Content.Server.Stunnable;
using Content.Shared._Technovoid.Diseases;
using Content.Shared._Technovoid.Economy;
using Content.Shared.Access.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Database;
using Content.Shared.Explosion.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Item;
using Content.Shared.Materials;
using Content.Shared.Mobs.Components;
using Content.Shared.Nuke;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Radio.Components;
using Content.Shared.Storage;
using Content.Shared.Stunnable;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    [Dependency] private PricingSystem _prices = default!;
    [Dependency] private PuddleSystem _puddles = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private StunSystem _stuns = default!;

    private static readonly ProtoId<MaterialPrototype> Steel = "Steel";
    private static readonly ProtoId<ReagentPrototype> Blood = "Blood";
    private static readonly EntProtoId[] Fakes =
    [
        "TrashBananaPeel",
        "PlushieLizard",
        "RubberChicken",
        "BeachBall",
        "BikeHorn",
        "FoodBurgerPlain",
        "Beaker",
        "DrinkBeerBottleFull",
        "ToyRubberDuck",
        "FoodPizzaMargheritaSlice",
    ];

    private const string SwapBox = "technovoid_changeling";
    private const float BloodShare = 5f;
    private const float MeltWorth = 1500f;
    private const float SwapWorth = 400f;
    private const float SwapChance = 0.2f;
    private const float PullRange = 3f;
    private const float PullSpeed = 3.5f;
    private const float SnatchRange = 1.7f;
    private const float SnatchChance = 0.05f;
    private static readonly TimeSpan MeltTime = TimeSpan.FromMinutes(5);

    private readonly HashSet<Entity<ItemComponent>> _items = new();
    private readonly HashSet<EntityUid> _soaking = new();

    private bool IsPrey(EntityUid uid, EntityUid ship, float worth)
    {
        var xform = Transform(uid);
        return xform.ParentUid == ship
               && !xform.Anchored
               && !HasComp<TechnovoidChangelingComponent>(uid)
               && !HasComp<MobStateComponent>(uid)
               && !HasComp<OrganComponent>(uid)
               && !HasComp<BodyPartComponent>(uid)
               && !HasComp<IdCardComponent>(uid)
               && !HasComp<PdaComponent>(uid)
               && !HasComp<EnergyCellComponent>(uid)
               && !HasComp<EncryptionKeyComponent>(uid)
               && !HasComp<GunComponent>(uid)
               && !HasComp<ExplosiveComponent>(uid)
               && !HasComp<NukeDiskComponent>(uid)
               && !HasComp<StealTargetComponent>(uid)
               && !(TryComp<StorageComponent>(uid, out var bag) && bag.Container.ContainedEntities.Count > 0)
               && !(TryComp<PaperComponent>(uid, out var paper) && paper.Content.Length > 0)
               && _prices.GetPrice(uid) <= worth;
    }

    private void Melt(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, TimeSpan now)
    {
        _soaking.Clear();
        foreach (var (spot, cell) in colony.Cells)
        {
            if (!cell.Ripe || cell.Wall)
                continue;

            _items.Clear();
            _lookup.GetEntitiesInRange(_map.GridTileToLocal(ent, grid, spot), 0.45f, _items, LookupFlags.Uncontained);
            foreach (var item in _items)
            {
                if (colony.Soaked.ContainsKey(item) && Transform(item).ParentUid == ent.Owner || IsPrey(item, ent, MeltWorth))
                    _soaking.Add(item);
            }
        }

        foreach (var item in colony.Soaked.Keys.ToArray())
        {
            if (!_soaking.Contains(item))
                colony.Soaked.Remove(item);
        }

        foreach (var item in _soaking)
        {
            if (!colony.Soaked.TryGetValue(item, out var since))
            {
                if (colony.Melted + colony.Soaked.Count >= _cfg.GetCVar(DiseaseCVars.StrainsItems))
                    continue;

                colony.Soaked[item] = now;
                _popup.PopupEntity(Loc.GetString("technovoid-strain-blood-soaks", ("item", item)), item, PopupType.SmallCaution);
                continue;
            }

            if (now - since < MeltTime)
                continue;

            colony.Soaked.Remove(item);
            colony.Melted++;
            _log.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(item)} melted on {ToPrettyString(ent)}");
            _puddles.TrySpillAt(Transform(item).Coordinates, new Solution(Blood, BloodShare), out _);
            QueueDel(item);
        }
    }

    private void Swap(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid)
    {
        colony.Swapped.RemoveWhere(fake => TerminatingOrDeleted(fake));
        if (!_random.Prob(SwapChance) || colony.Swapped.Count >= _cfg.GetCVar(DiseaseCVars.StrainsItems))
            return;

        var found = new List<EntityUid>();
        foreach (var (spot, cell) in colony.Cells)
        {
            if (!cell.Ripe)
                continue;

            _items.Clear();
            _lookup.GetEntitiesInRange(_map.GridTileToLocal(ent, grid, spot), 0.5f, _items, LookupFlags.Uncontained);
            found.AddRange(_items.Where(item => IsPrey(item, ent, SwapWorth)).Select(item => item.Owner));
        }

        if (found.Count == 0)
            return;

        var taken = _random.Pick(found);
        var put = Spawn(_random.Pick(Fakes), Transform(taken).Coordinates);
        EnsureComp<TechnovoidChangelingComponent>(put);
        if (_containers.Insert(taken, _containers.EnsureContainer<Container>(put, SwapBox)))
            colony.Swapped.Add(put);
        else
            QueueDel(put);
    }

    private void Unswap(EntityUid fake)
    {
        if (TerminatingOrDeleted(fake) || !_containers.TryGetContainer(fake, SwapBox, out var box) || box.ContainedEntities.Count == 0)
            return;

        var real = box.ContainedEntities[0];
        _containers.TryGetContainingContainer((fake, null, null), out var holder);
        _containers.Remove(real, box, force: true);
        if (holder != null && _containers.Remove(fake, holder, force: true))
            _containers.Insert(real, holder);

        QueueDel(fake);
    }

    private void OnChangelingGone(Entity<TechnovoidChangelingComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TerminatingOrDeleted(Transform(ent).ParentUid) || !_containers.TryGetContainer(ent, SwapBox, out var box))
            return;

        foreach (var real in box.ContainedEntities.ToArray())
            _containers.Remove(real, box, force: true);
    }

    private void OnChangelingPrice(Entity<TechnovoidChangelingComponent> ent, ref PriceCalculationEvent args)
    {
        args.Price = 0;
        args.Handled = true;
    }

    private bool IsIron(EntityUid uid)
    {
        return HasComp<ToolComponent>(uid) || TryComp<PhysicalCompositionComponent>(uid, out var made) && made.MaterialComposition.ContainsKey(Steel);
    }

    private void Pull(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid)
    {
        if (PickRipe(colony) is not { } spot)
            return;

        var coords = _map.GridTileToLocal(ent, grid, spot);
        var center = _transform.ToMapCoordinates(coords).Position;
        _items.Clear();
        _lookup.GetEntitiesInRange(coords, PullRange, _items, LookupFlags.Uncontained);
        foreach (var item in _items)
        {
            var xform = Transform(item);
            if (xform.ParentUid == ent.Owner && !xform.Anchored && IsIron(item) && IsOpen((ent.Owner, grid), spot, _map.TileIndicesFor(ent, grid, xform.Coordinates)))
                Tug(item, center);
        }

        _mobs.Clear();
        _lookup.GetEntitiesInRange(coords, PullRange, _mobs);
        foreach (var mob in _mobs)
        {
            if (!HasComp<SlowedDownComponent>(mob) && _inventory.TryGetSlotEntity(mob, "outerClothing", out var suit) && HasComp<PressureProtectionComponent>(suit))
                _stuns.TrySlowdown(mob, Step * 2, true, 0.7f, 0.7f);

            if ((_transform.GetWorldPosition(mob) - center).Length() > SnatchRange || !_random.Prob(SnatchChance))
                continue;

            var tool = _hands.EnumerateHeld(mob).FirstOrDefault(held => HasComp<ToolComponent>(held) && !HasComp<GunComponent>(held) && !HasComp<UnremoveableComponent>(held));
            if (!tool.IsValid() || !_hands.TryDrop(mob, tool, checkActionBlocker: false))
                continue;

            _popup.PopupEntity(Loc.GetString("technovoid-strain-iron-snatch", ("item", tool)), mob, mob, PopupType.MediumCaution);
            Tug(tool, center);
        }
    }

    private void Tug(EntityUid item, Vector2 to)
    {
        var way = to - _transform.GetWorldPosition(item);
        if (way.Length() > 0.5f)
            _physics.SetLinearVelocity(item, way.Normalized() * PullSpeed);
    }
}
