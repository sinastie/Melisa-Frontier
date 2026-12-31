using System.Linq;
using System.Numerics;
using Content.Client._LuaM.RpPanel;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Toys;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Toys;

public sealed partial class ToyModesBar : BoxContainer
{
    [Dependency] private IEntityManager _entities = default!;

    private const float FrameSize = 40f;
    private const float IconSize = 32f;
    private const float SmallIconSize = 28f;

    private readonly ToySystem _toys;
    private readonly bool _small;
    private readonly List<Row> _rows = new();
    private List<ToyControls> _shown = new();

    public EntityUid User { get; set; }

    public ToyModesBar(bool small)
    {
        IoCManager.InjectDependencies(this);
        _toys = _entities.System<ToySystem>();
        _small = small;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
    }

    public static void AddTo(GridContainer grid, EntityUid user)
    {
        if (grid.Parent is not { } body)
            return;

        grid.Orphan();
        var section = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        section.AddChild(new ToyModesBar(false) { User = user, HorizontalExpand = true, Margin = new Thickness(2, 6, 2, 0) });
        section.AddChild(grid);
        body.AddChild(section);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var controls = _toys.GetControls(User);
        if (!controls.SequenceEqual(_shown))
        {
            _shown = controls;
            Rebuild();
        }

        foreach (var row in _rows)
        {
            if (!_entities.TryGetComponent(row.Toy, out TechnovoidVibratorComponent? vibro))
                continue;

            for (var i = 0; i < row.Buttons.Count; i++)
                row.Buttons[i].Pressed = i > 0 && i == vibro.Mode;

            row.Buttons[0].Disabled = vibro.Mode == 0;
            if (row.Now is { } now)
                now.Text = Loc.GetString("toy-panel-now", ("mode", GetName(vibro, vibro.Mode).ToLowerInvariant()));
        }
    }

    private void Rebuild()
    {
        RemoveAllChildren();
        _rows.Clear();
        foreach (var control in _shown)
        {
            if (_entities.TryGetComponent(control.Toy, out TechnovoidVibratorComponent? vibro))
                AddRow(control, vibro);
        }
    }

    private void AddRow(ToyControls control, TechnovoidVibratorComponent vibro)
    {
        var modes = new BoxContainer { SeparationOverride = 4, HorizontalExpand = !_small };
        var buttons = new List<Button>();
        for (var i = 0; i <= vibro.Modes.Count; i++)
        {
            var mode = i;
            var button = new Button
            {
                ToggleMode = true,
                HorizontalExpand = !_small,
                Text = i == 0 ? Loc.GetString("toy-panel-stop") : GetName(vibro, i),
                StyleClasses = { i == 0 ? DeadSpaceAHelpStyles.ProfileControlDanger : RpPanelStyles.ButtonErp },
            };
            button.OnPressed += _ => _toys.SetMode(control.Held, mode);
            buttons.Add(button);
            modes.AddChild(button);
        }

        var icon = new TextureRect
        {
            Texture = _toys.GetIcon(control.Held),
            SetSize = new Vector2(_small ? SmallIconSize : IconSize),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };

        if (_small)
        {
            var line = new BoxContainer { SeparationOverride = 4, HorizontalAlignment = HAlignment.Center };
            line.AddChild(icon);
            line.AddChild(modes);
            AddChild(line);
            _rows.Add(new Row(control.Toy, buttons, null));
            return;
        }

        var frame = new PanelContainer
        {
            SetSize = new Vector2(FrameSize),
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { RpPanelStyles.IconErp },
        };
        frame.AddChild(icon);

        var name = _entities.GetComponent<MetaDataComponent>(control.Toy).EntityName;
        var now = new Label { StyleClasses = { RpPanelStyles.Muted } };
        var text = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        };
        text.AddChild(new Label
        {
            Text = Loc.GetString(control.Held == control.Toy ? "toy-panel-held" : "toy-panel-remote", ("toy", name)),
            StyleClasses = { RpPanelStyles.Text },
            ClipText = true,
        });
        text.AddChild(now);

        var head = new BoxContainer { SeparationOverride = 8 };
        head.AddChild(frame);
        head.AddChild(text);

        var content = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(8) };
        content.AddChild(head);
        content.AddChild(modes);

        var panel = new PanelContainer { HorizontalExpand = true, StyleClasses = { RpPanelStyles.SectionErp } };
        panel.AddChild(content);
        AddChild(panel);
        _rows.Add(new Row(control.Toy, buttons, now));
    }

    private static string GetName(TechnovoidVibratorComponent vibro, int mode)
    {
        return Loc.GetString(mode == 0 ? "toy-mode-off" : vibro.Modes[mode - 1].Name.Id);
    }

    private sealed record Row(EntityUid Toy, List<Button> Buttons, Label? Now);
}
