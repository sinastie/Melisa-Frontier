using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Diseases;

public sealed class AmpouleTile : ContainerButton
{
    public const int Side = 46;
    public static readonly ResPath Sheet = new("/Textures/_Technovoid/Objects/Medical/ampoules.rsi");
    private bool _lit;

    public readonly string Pick;
    public readonly bool Strain;

    public AmpouleTile(string pick, bool strain, string key, string hint, AmpouleLook? look = null)
    {
        Pick = pick;
        Strain = strain;
        ToolTip = hint;
        SetSize = new Vector2(Side, 74);
        AddChild(look is { } own ? Picture(own, 1) : Picture(key, 1));
        DrawModeChanged();
    }

    public static Control Picture(AmpouleLook look, int scale)
    {
        var stack = new Control { MouseFilter = MouseFilterMode.Ignore };
        for (var coat = 0; coat < AmpouleLook.Coats.Length; coat++)
        {
            var picture = Picture(look.State(coat), scale);
            picture.Modulate = look.Paint(coat);
            stack.AddChild(picture);
        }

        return stack;
    }

    public static Control Picture(string key, int scale)
    {
        var picture = new AnimatedTextureRect
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };
        picture.DisplayRect.TextureScale = new Vector2(scale, scale);
        picture.SetFromSpriteSpecifier(new SpriteSpecifier.Rsi(Sheet, key));
        return picture;
    }

    public void Light(bool lit)
    {
        if (_lit == lit)
            return;

        _lit = lit;
        DrawModeChanged();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        var hover = DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed;
        StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = _lit ? HudPalette.FgFaint : hover ? HudPalette.PanelHover : HudPalette.Void,
            BorderColor = _lit ? HudPalette.Fg : hover ? HudPalette.FgDim : HudPalette.LineDim,
            BorderThickness = new Thickness(1),
        };
    }
}
