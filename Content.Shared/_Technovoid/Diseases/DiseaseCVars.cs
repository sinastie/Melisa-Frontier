using Robust.Shared.Configuration;

namespace Content.Shared._Technovoid.Diseases;

[CVarDefs]
public sealed class DiseaseCVars
{
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("technovoid.diseases", true, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> Adult =
        CVarDef.Create("technovoid.diseases_adult", true, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> Dark =
        CVarDef.Create("technovoid.diseases_dark", true, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> DarkConsent =
        CVarDef.Create("technovoid.diseases_dark_consent", false, CVar.CLIENT | CVar.ARCHIVE | CVar.REPLICATED);

    public static readonly CVarDef<float> Every =
        CVarDef.Create("technovoid.diseases_every", 45f, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> Strains =
        CVarDef.Create("technovoid.strains", true, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> StrainsEvery =
        CVarDef.Create("technovoid.strains_every", 90f, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<int> StrainsAtOnce =
        CVarDef.Create("technovoid.strains_at_once", 2, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> StrainsShare =
        CVarDef.Create("technovoid.strains_share", 0.3f, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> StrainsSpeed =
        CVarDef.Create("technovoid.strains_speed", 1f, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<int> StrainsHoles =
        CVarDef.Create("technovoid.strains_holes", 6, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> StrainsDocking =
        CVarDef.Create("technovoid.strains_docking", false, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> StrainsHelm =
        CVarDef.Create("technovoid.strains_helm", true, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> StrainsHelmRam =
        CVarDef.Create("technovoid.strains_helm_ram", true, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> StrainsHelmSpeed =
        CVarDef.Create("technovoid.strains_helm_speed", 30f, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> StrainsDrain =
        CVarDef.Create("technovoid.strains_drain", 0.4f, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<int> StrainsItems =
        CVarDef.Create("technovoid.strains_items", 12, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<int> StrainsBrood =
        CVarDef.Create("technovoid.strains_brood", 8, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> StrainsConsoles =
        CVarDef.Create("technovoid.strains_consoles", true, CVar.SERVERONLY | CVar.ARCHIVE);
}
