using Content.Shared.Body.Part;
using Content.Shared.Damage;

namespace Content.Shared._Technovoid.Gore;

[ByRefEvent]
public record struct LimbHurtEvent(Entity<BodyPartComponent> Part, DamageSpecifier? Delta, bool Severed);
