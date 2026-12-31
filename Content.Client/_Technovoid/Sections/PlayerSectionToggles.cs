using Content.Client.Administration.Managers;
using Content.Shared.Administration;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Sections;

public sealed partial class PlayerSectionToggles : BoxContainer
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IEntityManager _entities = default!;

    private readonly Label _caption = new() { VerticalAlignment = VAlignment.Center, Visible = false };
    private readonly WrapContainer _row = new() { HorizontalExpand = true, SeparationOverride = 4, CrossSeparationOverride = 4 };
    private readonly List<(string Key, string Label, Button Button)> _toggles = new();
    private PlayerSectionsSystem? _sections;

    public string? ButtonClass { get; set; }

    public event Action? OnChanged;

    public PlayerSectionToggles()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 8;
        Visible = false;
        _caption.Text = Loc.GetString("player-sections-caption");
        AddChild(_caption);
        AddChild(_row);
    }

    public void SetSections(params (string Key, string Label)[] sections)
    {
        _toggles.Clear();
        _row.RemoveAllChildren();
        _caption.Visible = sections.Length > 1;

        foreach (var (key, label) in sections)
        {
            var button = new Button { ToggleMode = true, ToolTip = Loc.GetString("player-sections-tooltip") };
            if (ButtonClass != null)
                button.AddStyleClass(ButtonClass);

            button.OnPressed += _ => _sections?.Set(key, button.Pressed);
            _toggles.Add((key, label, button));
            _row.AddChild(button);
        }

        Refresh();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _admin.AdminStatusUpdated += OnUpdated;
        _sections = _entities.SystemOrNull<PlayerSectionsSystem>();
        if (_sections != null)
            _sections.OnChanged += OnUpdated;

        OnUpdated();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _admin.AdminStatusUpdated -= OnUpdated;
        if (_sections != null)
            _sections.OnChanged -= OnUpdated;
    }

    private void OnUpdated()
    {
        Refresh();
        OnChanged?.Invoke();
    }

    private void Refresh()
    {
        Visible = _toggles.Count > 0 && _sections != null && _admin.HasFlag(AdminFlags.Host);
        if (_sections == null)
            return;

        foreach (var (key, label, button) in _toggles)
        {
            var shown = _sections.IsShown(key);
            button.Pressed = shown;
            button.Text = Loc.GetString(shown ? "player-sections-on" : "player-sections-off", ("name", label));
        }
    }
}
