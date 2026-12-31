using System.Linq;
using Content.Client.Administration.Managers;
using Content.Shared._Technovoid.Lore;
using Content.Shared._LuaM.Roadmap;
using Content.Shared._Technovoid.Sections;
using Content.Shared.Administration;

namespace Content.Client._Technovoid.Sections;

public sealed partial class PlayerSectionsSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admin = default!;

    private HashSet<string> _hidden = new();

    public event Action? OnChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PlayerSectionsEvent>(OnSections);
    }

    public bool IsShown(string key)
    {
        return !_hidden.Contains(key);
    }

    public bool CanSee(string key)
    {
        return IsShown(key) || _admin.HasFlag(AdminFlags.Admin);
    }

    public bool CanSeeLore()
    {
        return Enum.GetValues<LoreBlockKind>().Any(k => CanSee(PlayerSections.Of(k)));
    }

    public bool CanSeeChanges()
    {
        return Enum.GetValues<LoreChangeKind>().Any(k => CanSee(PlayerSections.Of(k))) &&
               (CanSee(PlayerSections.ChangesDone) || CanSee(PlayerSections.ChangesQueue));
    }

    public bool CanSeeRoadmap()
    {
        return Enum.GetValues<RoadmapStage>().Any(s => CanSee(PlayerSections.Of(s)));
    }

    public void Set(string key, bool shown)
    {
        RaiseNetworkEvent(new PlayerSectionSetEvent(key, shown));
    }

    public static bool CanSeeGuide(string id)
    {
        return IoCManager.Resolve<IEntityManager>().SystemOrNull<PlayerSectionsSystem>()?.CanSee(PlayerSections.OfGuide(id)) != false;
    }

    private void OnSections(PlayerSectionsEvent args)
    {
        _hidden = args.Hidden.ToHashSet();
        OnChanged?.Invoke();
    }
}
