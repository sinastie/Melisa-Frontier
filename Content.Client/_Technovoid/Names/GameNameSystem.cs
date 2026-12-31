using System.Linq;
using Content.Client.Lobby;
using Content.Shared._Technovoid.Names;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.Names;

public sealed partial class GameNameSystem : SharedGameNameSystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<GameNamesEvent>(OnNames);
    }

    private void OnNames(GameNamesEvent args)
    {
        var before = GetNames().Where(n => n.Kind is GameNameKind.Planet or GameNameKind.Star).ToList();
        Apply(args.Changes);

        foreach (var info in before)
        {
            if (TryGetName(info.Kind, info.Id, out var now) && now.Current != info.Current)
                RenameSystems(info.Current, now.Current);
        }

        _ui.GetUIController<LobbyUIController>().RefreshRoleNames();
    }
}
