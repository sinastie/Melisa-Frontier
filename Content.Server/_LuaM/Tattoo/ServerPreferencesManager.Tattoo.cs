using System.Threading.Tasks;
using Content.Server._Technovoid.Tattoo;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.Preferences.Managers
{
    public sealed partial class ServerPreferencesManager
    {
        private async Task<PlayerPreferences> WithTattoos(NetUserId userId, PlayerPreferences prefs)
        {
            var inks = await _entityManager.System<TattooVaultSystem>().Load(userId);
            if (inks.Count == 0)
                return prefs;

            var profiles = new Dictionary<int, ICharacterProfile>(prefs.Characters);
            foreach (var (slot, ink) in inks)
            {
                if (profiles.TryGetValue(slot, out var profile) && profile is HumanoidCharacterProfile humanoid)
                    profiles[slot] = Inked(humanoid, ink);
            }
            return new PlayerPreferences(profiles, prefs.SelectedCharacterIndex, prefs.AdminOOCColor);
        }

        private HumanoidCharacterProfile KeepTattoo(ICommonSession session, PlayerPreferences prefs, int slot, HumanoidCharacterProfile profile)
        {
            var old = TattooIn(prefs, slot);
            return profile.Appearance.Tattoo == old || _entityManager.System<TattooSystem>().Allowed(session) ? profile : Inked(profile, old);
        }

        private Task SaveTattoo(NetUserId userId, PlayerPreferences old, int slot, ICharacterProfile? profile)
        {
            var ink = (profile as HumanoidCharacterProfile)?.Appearance.Tattoo ?? string.Empty;
            return ink == TattooIn(old, slot) ? Task.CompletedTask : _entityManager.System<TattooVaultSystem>().Save(userId, slot, ink);
        }

        private static string TattooIn(PlayerPreferences prefs, int slot)
        {
            return prefs.Characters.TryGetValue(slot, out var profile) && profile is HumanoidCharacterProfile humanoid ? humanoid.Appearance.Tattoo : string.Empty;
        }

        private static HumanoidCharacterProfile Inked(HumanoidCharacterProfile profile, string ink)
        {
            return profile.WithCharacterAppearance(profile.Appearance.WithTattoo(ink));
        }
    }
}
