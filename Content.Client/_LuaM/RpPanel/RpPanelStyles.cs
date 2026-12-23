using System.Linq;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client._LuaM.RpPanel;

public static class RpPanelStyles
{
    public const string Section = "RpPanelSection";
    public const string List = "RpPanelList";
    public const string IconFrame = "RpPanelIconFrame";
    public const string Accent = "RpPanelAccent";
    public const string AccentDanger = "RpPanelAccentDanger";
    public const string AccentErp = "RpPanelAccentErp";
    public const string Category = "RpPanelCategory";
    public const string Option = "RpPanelOption";
    public const string Text = "RpPanelText";
    public const string Muted = "RpPanelMuted";
    public const string Heading = "RpPanelHeading";
    public const string Toggle = "RpPanelToggle";
    public const string ShellErp = "RpPanelShellErp";
    public const string HeaderErp = "RpPanelHeaderErp";
    public const string TitleErp = "RpPanelTitleErp";
    public const string SectionErp = "RpPanelSectionErp";
    public const string ListErp = "RpPanelListErp";
    public const string CategoryErp = "RpPanelCategoryErp";
    public const string ButtonErp = "RpPanelButtonErp";
    public const string ButtonYes = "RpPanelButtonYes";
    public const string SliderErp = "RpPanelSliderErp";

    public static readonly Color HeaderBg = Color.FromHex("#202631F5");
    public static readonly Color HeaderBorder = Color.FromHex("#5D6A7C");
    public static readonly Color ControlBg = Color.FromHex("#111923F0");
    public static readonly Color ControlBorder = Color.FromHex("#2D4757");
    public static readonly Color HoverBg = Color.FromHex("#162638F4");
    public static readonly Color HoverBorder = Color.FromHex("#1D7E9D");
    public static readonly Color PressedBg = Color.FromHex("#18344AF5");
    public static readonly Color PressedBorder = Color.FromHex("#2EA7D0");
    public static readonly Color DisabledBg = Color.FromHex("#10161FC8");
    public static readonly Color DisabledBorder = Color.FromHex("#293844");
    public static readonly Color InputBg = Color.FromHex("#0D1219F6");
    public static readonly Color TextColor = Color.FromHex("#F1F3F6");
    public static readonly Color TextMuted = Color.FromHex("#9BA6AD");
    public static readonly Color TextPlaceholder = Color.FromHex("#7A8590");
    public static readonly Color AccentColor = Color.FromHex("#4EC6E8");
    public static readonly Color DangerColor = Color.FromHex("#F85149");
    public static readonly Color AllowColor = Color.FromHex("#5FD39A");
    public static readonly Color WaitColor = Color.FromHex("#F2C14E");
    public static readonly Color ErpColor = Color.FromHex("#E255A8");
    public static readonly Color ErpPanelBg = Color.FromHex("#1E1220F0");
    public static readonly Color ErpListBg = Color.FromHex("#130A13F6");
    public static readonly Color ErpBorder = Color.FromHex("#5C2A4E");
    public static readonly Color ErpHeaderBg = Color.FromHex("#2A1528F5");
    public static readonly Color ErpHeaderBorder = Color.FromHex("#8A3F73");
    public static readonly Color ErpHoverBg = Color.FromHex("#3A1838F4");
    public static readonly Color ErpHoverBorder = Color.FromHex("#C2479A");
    public static readonly Color ErpPressedBg = Color.FromHex("#4A1C45F5");

    public static StyleRule[] GetRules(IResourceCache resCache)
    {
        var category = new StyleBoxFlat
        {
            BackgroundColor = HeaderBg,
            BorderColor = HeaderBorder,
            BorderThickness = new Thickness(0, 0, 0, 1),
            ContentMarginTopOverride = 6,
            ContentMarginBottomOverride = 6,
            ContentMarginLeftOverride = 4,
            ContentMarginRightOverride = 8,
        };

        var option = new StyleBoxFlat
        {
            BackgroundColor = ControlBg,
            BorderColor = ControlBorder,
            BorderThickness = new Thickness(1),
            ContentMarginTopOverride = 4,
            ContentMarginBottomOverride = 4,
            ContentMarginLeftOverride = 9,
            ContentMarginRightOverride = 9,
        };

        StyleRule[] rules =
        [
            Element<PanelContainer>().Class(Section)
                .Prop(PanelContainer.StylePropertyPanel, Box(ControlBg, ControlBorder)),
            Element<PanelContainer>().Class(List)
                .Prop(PanelContainer.StylePropertyPanel, Box(InputBg, ControlBorder)),
            Element<PanelContainer>().Class(IconFrame)
                .Prop(PanelContainer.StylePropertyPanel, Box(InputBg, ControlBorder)),
            Element<PanelContainer>().Class(Accent)
                .Prop(PanelContainer.StylePropertyPanel, new StyleBoxFlat { BackgroundColor = AccentColor }),
            Element<PanelContainer>().Class(AccentDanger)
                .Prop(PanelContainer.StylePropertyPanel, new StyleBoxFlat { BackgroundColor = DangerColor }),
            Element<PanelContainer>().Class(AccentErp)
                .Prop(PanelContainer.StylePropertyPanel, new StyleBoxFlat { BackgroundColor = ErpColor }),

            ContainerRule<ContainerButton>(Category, null, category),
            ContainerRule<ContainerButton>(Category, ContainerButton.StylePseudoClassHover,
                new StyleBoxFlat(category) { BackgroundColor = HoverBg, BorderColor = HoverBorder }),
            ContainerRule<ContainerButton>(Category, ContainerButton.StylePseudoClassPressed,
                new StyleBoxFlat(category) { BackgroundColor = PressedBg, BorderColor = PressedBorder }),

            ContainerRule<OptionButton>(Option, null, option),
            ContainerRule<OptionButton>(Option, ContainerButton.StylePseudoClassHover,
                new StyleBoxFlat(option) { BackgroundColor = HoverBg, BorderColor = HoverBorder }),
            ContainerRule<OptionButton>(Option, ContainerButton.StylePseudoClassPressed,
                new StyleBoxFlat(option) { BackgroundColor = PressedBg, BorderColor = PressedBorder }),
            ContainerRule<OptionButton>(Option, ContainerButton.StylePseudoClassDisabled,
                new StyleBoxFlat(option) { BackgroundColor = DisabledBg, BorderColor = DisabledBorder }),

            Element<Label>().Class(Text)
                .Prop(Label.StylePropertyFontColor, TextColor),
            Element<Label>().Class(Muted)
                .Prop(Label.StylePropertyFontColor, TextMuted),
            Element<Label>().Class(Heading)
                .Prop(Label.StylePropertyFont, resCache.NotoStack(variation: "Bold", size: 12))
                .Prop(Label.StylePropertyFontColor, TextColor),

            Element<Button>().Class(Toggle).Pseudo(ContainerButton.StylePseudoClassPressed)
                .Prop(ContainerButton.StylePropertyStyleBox, new StyleBoxFlat(option)
                {
                    BackgroundColor = HoverBorder.WithAlpha(0.55f),
                    BorderColor = AccentColor,
                }),
            Child().Parent(Element<Button>().Class(Toggle).Pseudo(ContainerButton.StylePseudoClassPressed))
                .Child(Element<Label>())
                .Prop(Label.StylePropertyFont, resCache.NotoStack(variation: "Bold"))
                .Prop(Label.StylePropertyFontColor, TextColor),
        ];

        return [.. rules, .. GetErpRules(resCache, category)];
    }

    private static IEnumerable<StyleRule> GetErpRules(IResourceCache resCache, StyleBoxFlat category)
    {
        var shell = HudThemeStyles.WindowFrame(ErpColor);
        shell.SetContentMarginOverride(StyleBox.Margin.All, 10);

        var header = HudThemeStyles.Header(ErpColor, true);
        header.SetContentMarginOverride(StyleBox.Margin.Vertical, 6);

        yield return Element<PanelContainer>().Class(ShellErp).Prop(PanelContainer.StylePropertyPanel, shell);
        yield return Element<PanelContainer>().Class(HeaderErp).Prop(PanelContainer.StylePropertyPanel, header);
        yield return Element<Label>().Class(TitleErp)
            .Prop(Label.StylePropertyFont, LobbyHudStyles.MonoMediumFont(resCache, 12))
            .Prop(Label.StylePropertyFontColor, ErpColor);
        yield return Element<PanelContainer>().Class(SectionErp).Prop(PanelContainer.StylePropertyPanel, Box(ErpPanelBg, ErpBorder));
        yield return Element<PanelContainer>().Class(ListErp).Prop(PanelContainer.StylePropertyPanel, Box(ErpListBg, ErpBorder));

        yield return ContainerRule<ContainerButton>(CategoryErp, null,
            new StyleBoxFlat(category) { BackgroundColor = ErpHeaderBg, BorderColor = ErpHeaderBorder });
        yield return ContainerRule<ContainerButton>(CategoryErp, ContainerButton.StylePseudoClassHover,
            new StyleBoxFlat(category) { BackgroundColor = ErpHoverBg, BorderColor = ErpHoverBorder });
        yield return ContainerRule<ContainerButton>(CategoryErp, ContainerButton.StylePseudoClassPressed,
            new StyleBoxFlat(category) { BackgroundColor = ErpPressedBg, BorderColor = ErpColor });

        var sliderGrabber = new StyleBoxFlat
        {
            BackgroundColor = ErpColor,
            BorderColor = TextColor,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 4,
            ContentMarginRightOverride = 4,
            ContentMarginTopOverride = 8,
            ContentMarginBottomOverride = 8,
        };
        yield return Element<Slider>().Class(SliderErp)
            .Prop(Slider.StylePropertyBackground, Box(ErpListBg, ErpBorder))
            .Prop(Slider.StylePropertyForeground, new StyleBoxFlat
            {
                BackgroundColor = Color.Transparent,
                BorderColor = ErpHeaderBorder,
                BorderThickness = new Thickness(1),
            })
            .Prop(Slider.StylePropertyFill, new StyleBoxFlat { BackgroundColor = ErpColor.WithAlpha(0.75f) })
            .Prop(Slider.StylePropertyGrabber, sliderGrabber);

        foreach (var rule in GetButtonRules(ButtonErp, ErpColor).Concat(GetButtonRules(ButtonYes, AllowColor)))
            yield return rule;
    }

    private static IEnumerable<StyleRule> GetButtonRules(string style, Color color)
    {
        var text = StyleBoxLamp.Mix(color, HudPalette.Text, 0.6f);
        foreach (var (pseudo, box, label) in new (string, StyleBox, Color)[]
                 {
                     (ContainerButton.StylePseudoClassNormal,
                         HudThemeStyles.Lamp(color, StyleBoxLamp.Lit.Off, StyleBoxLamp.Mix(color, HudPalette.Border, 0.4f)), text),
                     (ContainerButton.StylePseudoClassHover, HudThemeStyles.Lamp(color, StyleBoxLamp.Lit.Off, color), color),
                     (ContainerButton.StylePseudoClassPressed, HudThemeStyles.Lamp(color, StyleBoxLamp.Lit.Fill), HudPalette.Void),
                     (ContainerButton.StylePseudoClassDisabled,
                         HudThemeStyles.Lamp(HudPalette.Offline, StyleBoxLamp.Lit.Off, HudPalette.LineDim), HudPalette.Offline),
                 })
        {
            yield return Element<ContainerButton>().Class(ContainerButton.StyleClassButton).Class(style).Pseudo(pseudo)
                .Prop(ContainerButton.StylePropertyStyleBox, box)
                .Prop(Control.StylePropertyModulateSelf, Color.White);

            yield return new StyleRule(new SelectorChild(
                    new SelectorElement(typeof(ContainerButton), new[] { style }, null, new[] { pseudo }),
                    new SelectorElement(typeof(Label), null, null, null)),
                new[] { new StyleProperty(Label.StylePropertyFontColor, label) });
        }
    }

    private static StyleBoxFlat Box(Color background, Color border)
    {
        return new StyleBoxFlat
        {
            BackgroundColor = background,
            BorderColor = border,
            BorderThickness = new Thickness(1),
        };
    }

    private static StyleRule ContainerRule<T>(string styleClass, string? pseudoClass, StyleBox styleBox) where T : ContainerButton
    {
        var selector = Element<T>().Class(styleClass);
        if (pseudoClass != null)
            selector = selector.Pseudo(pseudoClass);

        return selector.Prop(ContainerButton.StylePropertyStyleBox, styleBox);
    }
}
