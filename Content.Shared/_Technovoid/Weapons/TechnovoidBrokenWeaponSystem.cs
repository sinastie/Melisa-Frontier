using Content.Shared.Examine;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._Technovoid.Weapons;

public sealed class TechnovoidBrokenWeaponSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidBrokenWeaponComponent, AttemptShootEvent>(OnShoot);
        SubscribeLocalEvent<TechnovoidBrokenWeaponComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<TechnovoidBrokenWeaponComponent, RefreshNameModifiersEvent>(OnRefreshName);
    }

    private void OnShoot(Entity<TechnovoidBrokenWeaponComponent> ent, ref AttemptShootEvent args)
    {
        args.Cancelled = true;
        args.Message = Loc.GetString("technovoid-broken-weapon-shoot");
    }

    private void OnExamined(Entity<TechnovoidBrokenWeaponComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("technovoid-broken-weapon-examine"));
    }

    private void OnRefreshName(Entity<TechnovoidBrokenWeaponComponent> ent, ref RefreshNameModifiersEvent args)
    {
        args.AddModifier("technovoid-broken-weapon-name");
    }
}
