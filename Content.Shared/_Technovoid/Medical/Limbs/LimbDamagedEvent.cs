using Content.Shared._Shitmed.Targeting;
using Content.Shared.Damage;

namespace Content.Shared._Technovoid.Medical.Limbs;

[ByRefEvent]
public readonly record struct LimbDamagedEvent(TargetBodyPart Part, DamageSpecifier Damage);
