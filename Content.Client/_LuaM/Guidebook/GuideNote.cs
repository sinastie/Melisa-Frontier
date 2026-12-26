/* LuaCorp - AGPLv3. See AGPLv3.txt. */
using System.Diagnostics.CodeAnalysis;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Guidebook.Richtext;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._LuaM.Guidebook;

/// <summary>A short, semantic callout; the text remains readable without relying on colour.</summary>
public sealed class GuideNote : PanelContainer, IDocumentTag
{
    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!args.TryGetValue("Text", out var text)) return false;
        text = text.Replace("&quot;", "\"").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
        var accent = args.GetValueOrDefault("Tone") == "warning" ? HudPalette.Caution : HudPalette.Advisory;
        HorizontalExpand = true; Margin = new Thickness(0, 4, 0, 14);
        PanelOverride = new StyleBoxFlat { BackgroundColor = StyleBoxLamp.Mix(accent, HudPalette.Panel, 0.08f), BorderColor = StyleBoxLamp.Mix(accent, HudPalette.Border, 0.55f),
            BorderThickness = new Thickness(1), ContentMarginLeftOverride = 14, ContentMarginRightOverride = 12,
            ContentMarginTopOverride = 10, ContentMarginBottomOverride = 10 };
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(FormattedMessage.FromMarkupPermissive(text)); AddChild(label);
        control = this; return true;
    }
}
