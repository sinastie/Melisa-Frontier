using Content.Client._Technovoid.Sections;
using Content.Client.Administration.Managers;
using Content.Shared._Technovoid.Lore;
using Content.Shared._Technovoid.Sections;

namespace Content.Client.Lobby;

public sealed partial class LobbyState
{
    [Dependency] private IClientAdminManager _admin = default!;

    private PlayerSectionsSystem _sections = default!;

    private void InitializeSections()
    {
        _sections = _entityManager.System<PlayerSectionsSystem>();
        _sections.OnChanged += UpdateSectionButtons;
        _admin.AdminStatusUpdated += UpdateSectionButtons;
        UpdateSectionButtons();
    }

    private void ShutdownSections()
    {
        _sections.OnChanged -= UpdateSectionButtons;
        _admin.AdminStatusUpdated -= UpdateSectionButtons;
    }

    private void UpdateSectionButtons()
    {
        if (Lobby == null)
            return;

        Lobby.WorldButton.Visible = _sections.CanSee(PlayerSections.Of(LoreBlockKind.World));
        Lobby.FactionsButton.Visible = _sections.CanSee(PlayerSections.Of(LoreBlockKind.Faction));
        Lobby.RoadmapButton.Visible = _sections.CanSeeRoadmap();
        Lobby.ChangesButton.Visible = _sections.CanSeeChanges();
    }
}
