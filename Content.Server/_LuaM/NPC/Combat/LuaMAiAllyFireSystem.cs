using Content.Shared.Damage;
using Content.Shared.NPC.Systems;
using Content.Shared.Projectiles;
using Robust.Shared.Physics.Events;

namespace Content.Server._LuaM.NPC.Combat;

public sealed partial class LuaMAiAllyFireSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _factions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LuaMAiCombatComponent, BeforeDamageChangedEvent>(OnBeforeDamage);
        SubscribeLocalEvent<LuaMAiCombatComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnBeforeDamage(Entity<LuaMAiCombatComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!args.Cancelled && args.Origin is { } origin && Allies(ent, origin) && args.Damage.AnyPositive())
            args.Cancelled = true;
    }

    private void OnPreventCollide(Entity<LuaMAiCombatComponent> ent, ref PreventCollideEvent args)
    {
        if (!args.Cancelled && TryComp<ProjectileComponent>(args.OtherEntity, out var projectile) &&
            projectile.Shooter is { } shooter && Allies(ent, shooter))
            args.Cancelled = true;
    }

    private bool Allies(EntityUid target, EntityUid shooter)
    {
        return target != shooter && HasComp<LuaMAiCombatComponent>(shooter) && _factions.IsEntityFriendly(target, shooter);
    }
}
