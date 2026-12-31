using Content.Client.Administration.Managers;
using Content.Client.Ghost;
using Content.Shared._Technovoid.HostVeil;
using Content.Shared.Administration;
using Robust.Shared.Player;

namespace Content.Client._Technovoid.HostVeil;

public sealed partial class HostGhostSightSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admins = default!;
    [Dependency] private GhostSystem _ghosts = default!;

    private bool _inBody;

    public bool Allowed => _admins.HasFlag(AdminFlags.Host);

    public bool Shown => _ghosts.GhostVisibility && (_inBody || _ghosts.IsGhost);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnAttached);
    }

    public void Show(bool shown)
    {
        _inBody = shown;
        _ghosts.ToggleGhostVisibility(shown);
        RaiseNetworkEvent(new HostGhostSightEvent(shown));
    }

    private void OnAttached(LocalPlayerAttachedEvent args)
    {
        if (_inBody)
            _ghosts.ToggleGhostVisibility(true);
    }
}
