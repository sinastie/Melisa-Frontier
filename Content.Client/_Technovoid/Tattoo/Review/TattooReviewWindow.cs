using System.Linq;
using System.Numerics;
using Content.Client._Technovoid.Tattoo.Studio;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Tattoo.Review;

public sealed class TattooReviewWindow : BaseWindow, IWindowPopoutExcluded
{
    private const float Side = 160f;
    private const int Gap = 6;

    private static readonly (TattooVerdict Verdict, LocId Name)[] Verdicts =
    {
        (TattooVerdict.Strip, "tattoo-review-strip"),
        (TattooVerdict.Day, "tattoo-review-day"),
        (TattooVerdict.Week, "tattoo-review-week"),
        (TattooVerdict.Forever, "tattoo-review-forever"),
    };

    private readonly TattooDoll _doll;

    public event Action<TattooVerdict>? OnJudged;

    public TattooReviewWindow(TattooReviewState state)
    {
        var limits = IoCManager.Resolve<IPrototypeManager>().Index(TattooRulesPrototype.Default).Limits;
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(state.Species).WithSex(state.Sex);
        _doll = new TattooDoll(profile.WithCharacterAppearance(profile.Appearance.WithSkinColor(state.Skin)));
        MouseFilter = MouseFilterMode.Stop;
        Resizable = false;
        MinSize = new Vector2(Side * TattooStage.Around.Length, Side);

        var points = 0;
        if (TattooCode.TryRead(state.Ink, limits, out var sheet))
        {
            points = sheet.Faces.Values.Sum(face => face.Count(cell => cell != 0));
            _doll.Show(sheet, TattooBody.Layers);
        }

        var views = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = Gap };
        foreach (var side in TattooStage.Around)
        {
            views.AddChild(new PanelContainer
            {
                PanelOverride = HudPalette.Box(HudPalette.Background, HudPalette.LineDim),
                Children = { new TattooThumb(_doll) { Side = side, SetSize = new Vector2(Side, Side) } },
            });
        }

        var buttons = new WrapContainer { SeparationOverride = Gap, CrossSeparationOverride = Gap, HorizontalExpand = true };
        foreach (var (verdict, name) in Verdicts)
            buttons.AddChild(Act(name, () => OnJudged?.Invoke(verdict)));
        buttons.AddChild(Act("tattoo-review-close", Close));

        AddChild(new PanelContainer
        {
            PanelOverride = StyleBoxHud.Window(),
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    SeparationOverride = Gap + 2,
                    Children =
                    {
                        new HudHeader { Title = Loc.GetString("tattoo-review-title", ("name", state.Name)), Id = "TAT-05" },
                        new Label { Text = Loc.GetString("tattoo-review-points", ("count", points)), StyleClasses = { LobbyHudStyles.Body } },
                        views,
                        buttons,
                    },
                },
            },
        });
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _doll.Dispose();
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        return relativeMousePos.Y < StyleBoxHud.WindowHeader ? DragMode.Move : DragMode.None;
    }

    private static TattooButton Act(LocId name, Action change)
    {
        var button = new TattooButton(Loc.GetString(name)) { MinWidth = 110, MinHeight = 30 };
        button.OnPressed += _ => change();
        return button;
    }
}
