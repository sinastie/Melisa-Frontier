using System.Linq;
using Content.Client._Technovoid.Sections;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared._Technovoid.RulesEditor;
using Content.Shared.Guidebook;
using JetBrains.Annotations;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.RulesEditor;

[UsedImplicitly]
public sealed partial class RulesTextUIController : UIController, IOnSystemChanged<PlayerSectionsSystem>
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IResourceManager _resources = default!;

    private Dictionary<string, string> _texts = new();
    private RulesWindow? _window;

    public event Action? OnChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RulesTextsEvent>(OnTexts);
    }

    public void OnSystemLoaded(PlayerSectionsSystem system)
    {
        system.OnChanged += RaiseChanged;
    }

    public void OnSystemUnloaded(PlayerSectionsSystem system)
    {
        system.OnChanged -= RaiseChanged;
    }

    public void OpenWindow()
    {
        if (_window == null || _window.Disposed)
            _window = UIManager.CreateWindow<RulesWindow>();

        if (_window.IsOpen)
            _window.MoveToFront();
        else
            _window.OpenCentered();
    }

    public List<GuideEntryPrototype> GetEntries()
    {
        var core = UIManager.GetUIController<InfoUIController>().GetCoreRuleEntry();
        var entries = new List<GuideEntryPrototype> { core };
        foreach (var id in core.Children)
        {
            if (CanOpen(id))
                entries.Add(_prototype.Index(id));
        }

        return entries;
    }

    public bool CanOpen(string id)
    {
        return _prototype.HasIndex<GuideEntryPrototype>(id) && PlayerSectionsSystem.CanSeeGuide(id);
    }

    public bool IsEdited(string id)
    {
        return _texts.ContainsKey(id);
    }

    public string GetText(GuideEntry entry)
    {
        return _texts.TryGetValue(entry.Id, out var text)
            ? text
            : ReadFile(entry).Replace("\r", "").Replace("<Document>", "").Replace("</Document>", "").Trim();
    }

    public string GetMarkup(ProtoId<GuideEntryPrototype> id)
    {
        var entry = _prototype.Index(id);
        var markup = _texts.TryGetValue(entry.Id, out var text) ? RulesMarkup.ToDocument(text) : ReadFile(entry);
        foreach (var child in entry.Children)
        {
            if (PlayerSectionsSystem.CanSeeGuide(child))
                continue;

            var link = $"link=\"{child.Id}\"";
            markup = string.Join("\n", markup.Split('\n').Where(l => !l.TrimStart().StartsWith("-", StringComparison.Ordinal) || !l.Contains(link)));
        }

        return markup;
    }

    public void Save(string id, string? text)
    {
        EntityManager.EntityNetManager.SendSystemNetworkMessage(new RulesTextSaveEvent(id, text));
    }

    private string ReadFile(GuideEntry entry)
    {
        using var file = _resources.ContentFileReadText(entry.Text);
        return file.ReadToEnd();
    }

    private void OnTexts(RulesTextsEvent args, EntitySessionEventArgs session)
    {
        _texts = args.Texts;
        RaiseChanged();
    }

    private void RaiseChanged()
    {
        OnChanged?.Invoke();
    }
}
