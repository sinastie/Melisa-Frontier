using System.Linq;
using System.Text.Json;
using Content.Server.Administration.Managers;
using Content.Shared._Technovoid.Sections;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Sections;

public sealed partial class PlayerSectionsSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IResourceManager _resources = default!;

    private const int MaxKeyLength = 100;
    private static readonly ResPath FilePath = new("/player_sections.json");

    private HashSet<string> _hidden = new();

    public event Action? OnChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PlayerSectionSetEvent>(OnSet);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        Load();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    public bool IsShown(string key)
    {
        return !_hidden.Contains(key);
    }

    public bool CanSee(ICommonSession session, string key)
    {
        return IsShown(key) || _admin.HasAdminFlag(session, AdminFlags.Admin);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            RaiseNetworkEvent(new PlayerSectionsEvent(_hidden.ToList()), args.Session);
    }

    private void OnSet(PlayerSectionSetEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Host) || args.Key.Length is 0 or > MaxKeyLength)
            return;

        if (!(args.Shown ? _hidden.Remove(args.Key) : _hidden.Add(args.Key)))
            return;

        _resources.UserData.WriteAllText(FilePath, JsonSerializer.Serialize(_hidden));
        RaiseNetworkEvent(new PlayerSectionsEvent(_hidden.ToList()));
        OnChanged?.Invoke();
    }

    private void Load()
    {
        if (!_resources.UserData.TryReadAllText(FilePath, out var json))
            return;

        try
        {
            _hidden = JsonSerializer.Deserialize<HashSet<string>>(json) ?? new HashSet<string>();
        }
        catch (JsonException e)
        {
            Log.Error($"Не удалось прочитать {FilePath}: {e.Message}");
        }
    }
}
