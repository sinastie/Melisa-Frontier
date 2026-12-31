using Content.Shared.Armor;
using Content.Shared.Clothing;
using Content.Shared.Explosion.Components;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Stunnable;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidOutfitSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidOutfitComponent, MapInitEvent>(OnMapInit, after: [typeof(LoadoutSystem)]);
        SubscribeLocalEvent<TechnovoidOutfitComponent, SeeIdentityAttemptEvent>(OnSeeIdentity, after: [typeof(InventorySystem)]);
    }

    private void OnMapInit(Entity<TechnovoidOutfitComponent> ent, ref MapInitEvent args)
    {
        foreach (var (slot, choices) in ent.Comp.Slots)
        {
            if (choices.Count == 0 || _inventory.TryGetSlotEntity(ent, slot, out _) ||
                ent.Comp.Chances.TryGetValue(slot, out var chance) && !_random.Prob(chance))
                continue;

            var item = Spawn(_random.Pick(choices), Transform(ent).Coordinates);
            if (ent.Comp.Costume.Contains(slot))
                Stitch(item);

            if (!_inventory.TryEquip(ent, item, slot, true, true))
                Del(item);
        }
    }

    private void OnSeeIdentity(Entity<TechnovoidOutfitComponent> ent, ref SeeIdentityAttemptEvent args)
    {
        args.Uncancel();
    }

    private void Stitch(EntityUid item)
    {
        EnsureComp<UnremoveableComponent>(item);
        RemComp<ArmorComponent>(item);
        RemComp<ClothingSpeedModifierComponent>(item);
        RemComp<ExplosionResistanceComponent>(item);
        RemComp<StaminaDamageResistanceComponent>(item);
    }
}
