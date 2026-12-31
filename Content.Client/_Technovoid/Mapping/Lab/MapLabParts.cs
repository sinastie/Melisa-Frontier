using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Mapping.Lab;

namespace Content.Client._Technovoid.Mapping.Lab;

public static class MapLabParts
{
    public static readonly LocId[] Kinds = { "maplab-kind-ship", "maplab-kind-station", "maplab-kind-debris", "maplab-kind-draft" };

    public static string Kind(MapLabKind kind)
    {
        return Loc.GetString(Kinds[Math.Clamp((int) kind, 0, Kinds.Length - 1)]);
    }

    public static string Ago(double seconds)
    {
        var minutes = (int) Math.Round(seconds / 60);
        if (minutes < 1)
            return Loc.GetString("maplab-ago-now");

        if (minutes < 60)
            return Loc.GetString("maplab-ago-minutes", ("count", minutes));

        return minutes < 1440
            ? Loc.GetString("maplab-ago-hours", ("count", (int) Math.Round(minutes / 60f)))
            : Loc.GetString("maplab-ago-days", ("count", (int) Math.Round(minutes / 1440f)));
    }

    public static Color StatusColor(MapLabStatus status)
    {
        return status switch
        {
            MapLabStatus.Saved => HudPalette.Good,
            MapLabStatus.Dirty => HudPalette.Caution,
            MapLabStatus.Never => HudPalette.Bad,
            _ => HudPalette.Offline,
        };
    }

    public static bool Unsaved(MapLabGridInfo grid)
    {
        return grid.Mine && grid.Status is MapLabStatus.Never or MapLabStatus.Dirty;
    }
}
