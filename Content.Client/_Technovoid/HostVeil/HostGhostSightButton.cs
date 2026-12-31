using Content.Client.Administration.Managers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.HostVeil;

public sealed partial class HostGhostSightButton : Button
{
    [Dependency] private IClientAdminManager _admins = default!;
    [Dependency] private IEntityManager _entities = default!;

    private HostGhostSightSystem Sight => _entities.System<HostGhostSightSystem>();

    public HostGhostSightButton()
    {
        IoCManager.InjectDependencies(this);
        ToggleMode = true;
        Text = Loc.GetString("host-ghost-sight-button");
        ToolTip = Loc.GetString("host-ghost-sight-hint");
        OnToggled += args => Sight.Show(args.Pressed);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _admins.AdminStatusUpdated += RefreshAccess;
        RefreshAccess();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _admins.AdminStatusUpdated -= RefreshAccess;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Pressed = Sight.Shown;
    }

    private void RefreshAccess()
    {
        Visible = Sight.Allowed;
    }
}
