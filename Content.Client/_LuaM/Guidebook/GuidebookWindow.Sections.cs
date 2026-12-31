using Content.Client._Technovoid.Sections;
using Content.Shared._Technovoid.Sections;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

namespace Content.Client.Guidebook.Controls;

public sealed partial class GuidebookWindow
{
    [Dependency] private IEntityManager _sectionEntities = default!;

    private readonly HashSet<ProtoId<GuideEntryPrototype>> _hiddenGuides = new();
    private readonly PlayerSectionToggles _sectionToggle = new() { VerticalAlignment = VAlignment.Center };

    private void InitializeSections()
    {
        _sectionToggle.OnChanged += UpdateSectionNames;
        ReturnContainer.AddChild(_sectionToggle);
        _sectionToggle.SetPositionFirst();
    }

    private void CollectHiddenGuides()
    {
        _hiddenGuides.Clear();
        var pending = new Stack<ProtoId<GuideEntryPrototype>>();
        foreach (var id in _entries.Keys)
        {
            if (!PlayerSectionsSystem.CanSeeGuide(id))
                pending.Push(id);
        }

        while (pending.TryPop(out var id))
        {
            if (!_hiddenGuides.Add(id) || !_prototypes.TryIndex(id, out var guide))
                continue;

            foreach (var child in guide.Children)
            {
                pending.Push(child);
            }
        }
    }

    private void ShowSectionToggle(GuideEntry entry)
    {
        if (entry.RuleEntry || entry.Id == "ColossusHome")
            _sectionToggle.SetSections();
        else
            _sectionToggle.SetSections((PlayerSections.OfGuide(entry.Id), Loc.GetString("player-sections-guide")));
    }

    private void UpdateSectionNames()
    {
        foreach (var item in Tree.Items)
        {
            if (item.Metadata is not GuideEntry entry)
                continue;

            item.Visible = PlayerSectionsSystem.CanSeeGuide(entry.Id);
            item.Label.Text = GetSectionName(entry);
        }
    }

    private string GetSectionName(GuideEntry entry)
    {
        var name = Loc.GetString(entry.Name);
        return _sectionEntities.SystemOrNull<PlayerSectionsSystem>()?.IsShown(PlayerSections.OfGuide(entry.Id)) == false
            ? Loc.GetString("player-sections-hidden", ("name", name))
            : name;
    }
}
