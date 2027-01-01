using Content.Shared.Interaction.Events;
using Content.Shared.UserInterface;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;

namespace Content.Shared._Technovoid.Weapons;

public sealed partial class WieldFirstSystem : EntitySystem
{
    [Dependency] private SharedWieldableSystem _wieldable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WieldFirstComponent, UseInHandEvent>(OnUse, before: [typeof(ActivatableUISystem)]);
    }

    private void OnUse(Entity<WieldFirstComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<WieldableComponent>(ent, out var wieldable) || wieldable.Wielded)
            return;

        args.Handled = _wieldable.TryWield(ent, wieldable, args.User);
    }
}
