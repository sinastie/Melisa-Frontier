using Robust.Shared.Configuration;

namespace Content.Shared._Technovoid.Tattoo;

[CVarDefs]
public sealed class TattooCVars
{
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("luam.tattoo_enabled", true, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE);

    public static readonly CVarDef<float> Hours =
        CVarDef.Create("luam.tattoo_hours", 3f, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE);

    public static readonly CVarDef<float> ReportMinutes =
        CVarDef.Create("luam.tattoo_report_minutes", 5f, CVar.SERVERONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> Volume =
        CVarDef.Create("luam.tattoo_volume", 0.55f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> Muted =
        CVarDef.Create("luam.tattoo_muted", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
