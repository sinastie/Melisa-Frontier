using Content.Shared.Cuffs.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;

namespace Content.Shared._Technovoid.Toys;

public abstract partial class SharedToySystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;

    public const string PanelCategory = "TechnovoidToys";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidToyCuffsComponent, BeforeRangedInteractEvent>(OnCuffs);
    }

    public IEnumerable<Entity<TechnovoidToyComponent>> GetHeld(EntityUid user)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (TryComp(held, out TechnovoidToyComponent? toy))
                yield return (held, toy);
        }
    }

    public bool TryGetHeld(EntityUid user, string action, out Entity<TechnovoidToyComponent> found)
    {
        foreach (var toy in GetHeld(user))
        {
            if (!toy.Comp.Actions.Contains(action))
                continue;

            found = toy;
            return true;
        }

        found = default;
        return false;
    }

    private void OnCuffs(Entity<TechnovoidToyCuffsComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<CuffableComponent>(target))
            return;

        args.Handled = true;
        UseCuffs(ent, args.User, target);
    }

    protected virtual void UseCuffs(EntityUid cuffs, EntityUid user, EntityUid target)
    {
    }
}
