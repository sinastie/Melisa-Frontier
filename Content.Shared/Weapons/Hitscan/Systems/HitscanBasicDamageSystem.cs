using Content.Shared._Technovoid.HitLocation; // LuaM
using Content.Shared.Damage;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;

namespace Content.Shared.Weapons.Hitscan.Systems;

public sealed partial class HitscanBasicDamageSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private HitLocationSystem _hitLocation = default!; // LuaM
    [Dependency] private SharedTransformSystem _transform = default!; // LuaM

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HitscanBasicDamageComponent, HitscanRaycastFiredEvent>(OnHitscanHit, after: [ typeof(HitscanReflectSystem) ]);
    }

    private void OnHitscanHit(Entity<HitscanBasicDamageComponent> ent, ref HitscanRaycastFiredEvent args)
    {
        if (args.Canceled) // Mono
            return;

        var dmg = ent.Comp.Damage * _damage.UniversalHitscanDamageModifier;

        foreach (var hitEntity in args.HitEntities) // Mono edit
        {
            _hitLocation.Shoot(hitEntity, args.Shooter, _transform.ToMapCoordinates(args.FromCoordinates), args.ShotDirection); // LuaM
            var damageDealt = _damage.TryChangeDamage(hitEntity,
                dmg,
                origin: args.Gun,
                tool: ent.Owner, // Mono - we need this
                armorPenetration: ent.Comp.ArmorPenetration,
                ignoreResistances: ent.Comp.IgnoreResistances); // Mono - AP
            _hitLocation.Clear(); // LuaM

            if (damageDealt == null)
                continue;

            var damageEvent = new HitscanDamageDealtEvent
            {
                Target = hitEntity, // Mono
                DamageDealt = damageDealt,
            };

            RaiseLocalEvent(ent, ref damageEvent);
        }
    }
}
