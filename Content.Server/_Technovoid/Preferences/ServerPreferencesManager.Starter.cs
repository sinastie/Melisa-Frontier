using System.Text.Json;
using Content.Shared.Preferences;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Server.Preferences.Managers
{
    public sealed partial class ServerPreferencesManager
    {
        [Dependency] private IResourceManager _resources = default!;

        private static readonly TimeSpan StarterPause = TimeSpan.FromDays(1);
        private static readonly ResPath StarterPath = new("/starter_grants.json");

        private Dictionary<Guid, DateTime>? _starterGrants;

        private int TakeStarterBalance(NetUserId userId)
        {
            var grants = _starterGrants ??= LoadStarterGrants();
            var now = DateTime.UtcNow;
            if (grants.TryGetValue(userId.UserId, out var last) && now - last < StarterPause)
                return 0;

            grants[userId.UserId] = now;
            _resources.UserData.WriteAllText(StarterPath, JsonSerializer.Serialize(grants));
            return HumanoidCharacterProfile.DefaultBalance;
        }

        private Dictionary<Guid, DateTime> LoadStarterGrants()
        {
            if (!_resources.UserData.TryReadAllText(StarterPath, out var json))
                return new();

            try
            {
                return JsonSerializer.Deserialize<Dictionary<Guid, DateTime>>(json) ?? new();
            }
            catch (JsonException e)
            {
                _sawmill.Error($"Не удалось прочитать {StarterPath}: {e.Message}");
                return new();
            }
        }
    }
}
