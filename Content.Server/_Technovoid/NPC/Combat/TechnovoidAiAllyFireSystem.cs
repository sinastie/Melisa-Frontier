using System.Linq;
using Content.Shared.Damage;
using Content.Shared.NPC.Systems;
using Content.Shared.Projectiles;
using Robust.Shared.Physics.Events;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiAllyFireSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _factions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidAiCombatComponent, BeforeDamageChangedEvent>(OnBeforeDamage);
        SubscribeLocalEvent<TechnovoidAiCombatComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnBeforeDamage(Entity<TechnovoidAiCombatComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!args.Cancelled && args.Origin is { } origin && Allies(ent, origin) && args.Damage.AnyPositive())
            args.Cancelled = true;
    }

    private void OnPreventCollide(Entity<TechnovoidAiCombatComponent> ent, ref PreventCollideEvent args)
    {
        if (!args.Cancelled && TryComp<ProjectileComponent>(args.OtherEntity, out var projectile) &&
            projectile.Shooter is { } shooter && Allies(ent, shooter))
            args.Cancelled = true;
    }

    private bool Allies(EntityUid target, EntityUid shooter)
    {
        return target != shooter && HasComp<TechnovoidAiCombatComponent>(shooter) && _factions.IsEntityFriendly(target, shooter) &&
            !_factions.GetHostiles(shooter).Contains(target);
    }
}
