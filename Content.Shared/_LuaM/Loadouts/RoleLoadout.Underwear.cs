using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences.Loadouts;

public sealed partial class RoleLoadout
{
    public static readonly ProtoId<LoadoutGroupPrototype>[] Underwear = { "MelisaBra", "MelisaPants", "MelisaSocks" };

    private static IEnumerable<Loadout> KeptUnderwear(HumanoidCharacterProfile profile, ProtoId<LoadoutGroupPrototype> group)
    {
        if (!Underwear.Contains(group))
            return Array.Empty<Loadout>();

        foreach (var other in profile.Loadouts.Values)
        {
            if (other.SelectedLoadouts.TryGetValue(group, out var worn) && worn.Count > 0)
                return worn;
        }

        return Array.Empty<Loadout>();
    }
}
