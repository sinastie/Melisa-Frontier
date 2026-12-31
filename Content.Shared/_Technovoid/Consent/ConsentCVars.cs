using Robust.Shared.Configuration;

namespace Content.Shared._Technovoid.Consent;

[CVarDefs]
public sealed class ConsentCVars
{
    public static readonly CVarDef<int> Groups =
        CVarDef.Create("technovoid.erp_consent", 0, CVar.CLIENT | CVar.ARCHIVE | CVar.REPLICATED);
}
