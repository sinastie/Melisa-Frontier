namespace Content.Server._Technovoid.Consent;

[RegisterComponent]
public sealed partial class TechnovoidOpenConsentComponent : Component
{
    public readonly HashSet<EntityUid> Partners = new();
}
