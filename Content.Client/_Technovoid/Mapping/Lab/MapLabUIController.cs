using Content.Client.Administration.Managers;
using Content.Client.UserInterface.Systems.Gameplay;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared.Administration;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Mapping.Lab;

[UsedImplicitly]
public sealed partial class MapLabUIController : UIController
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private GameplayStateLoadController _gameplay = default!;
    [UISystemDependency] private readonly MapLabSystem _lab = default!;

    public override void Initialize()
    {
        base.Initialize();
        _gameplay.OnScreenLoad += Load;
        _admin.AdminStatusUpdated += Refresh;
    }

    private void Load()
    {
        if (UIManager.GetActiveUIWidgetOrNull<GameTopMenuBar>()?.MapLabButton is not { } button)
            return;

        button.BoundKey = "LuaMMapLab";
        button.ToggleMode = false;
        button.OnPressed += Toggle;
        Refresh();
    }

    private void Refresh()
    {
        if (UIManager.GetActiveUIWidgetOrNull<GameTopMenuBar>()?.MapLabButton is { } button)
            button.Visible = _admin.HasFlag(AdminFlags.Mapping);
    }

    private void Toggle(BaseButton.ButtonEventArgs args)
    {
        _lab.ToggleStart();
    }
}
