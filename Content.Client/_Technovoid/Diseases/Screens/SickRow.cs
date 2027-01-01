using System.Linq;
using Content.Client.Power;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Power;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickRow : PowerMonitoringWindowEntry
{
    private static readonly Color Odd = Color.FromHex("#E0C27A");
    private static readonly Color Silhouette = Color.FromHex("#7A6535");

    public SickRow() : base(new PowerMonitoringConsoleEntry(NetEntity.Invalid, PowerMonitoringConsoleGroup.Generator))
    {
        Visible = false;
    }

    public static void Lift(Control list)
    {
        foreach (var row in list.Children.OfType<SickRow>().ToArray())
            list.RemoveChild(row);
    }

    public void Show(in ScreenSickness sick, Control list, bool sources)
    {
        var turn = sick.Beat >> 5;
        var like = list.Children.OfType<PowerMonitoringWindowEntry>().FirstOrDefault(entry => entry is not SickRow);
        switch (sick.Look)
        {
            case StrainLook.Moth:
            case StrainLook.Swap:
                Visible = false;
                return;
            case StrainLook.Mirage:
                Visible = (sources || like != null) && BlightNoise.Hash(turn, 2, 67) < sick.Force * 0.8f;
                if (Visible)
                    Copy(list, like, Loc.GetString("technovoid-screen-phantom"), Watts(20000f + BlightNoise.Hash(turn, 3, 67) * 600000f));
                return;
            case StrainLook.Brood when sick.Force > 0.3f:
                Visible = true;
                Fill(list, like, Loc.GetString("technovoid-screen-bodies", ("count", (int) MathF.Ceiling(sick.Force * 14f))), Loc.GetString("technovoid-screen-warm"));
                return;
        }

        Visible = sick.Force > 0.25f;
        if (!Visible)
            return;

        var load = sick.Look switch
        {
            StrainLook.Leech => sick.Drain,
            StrainLook.Noise => BlightNoise.Hash(sick.Beat >> 1, 1, 1) * 9000f,
            _ => 900f + sick.Force * 5200f,
        };
        Fill(list, like, Loc.GetString("technovoid-screen-nameless"), Watts(load));
    }

    private static string Watts(float value)
    {
        return Loc.GetString("power-monitoring-window-button-value", ("value", MathF.Round(value).ToString("N0")));
    }

    private void Copy(Control list, PowerMonitoringWindowEntry? like, string what, string value)
    {
        Put(list, 1);
        Dress(like, Color.White, null, like?.Button.NameLocalized.Text ?? what, value);
        Button.BatteryLevel.Visible = Button.BatteryPercentage.Visible = like is { Button.BatteryLevel.Visible: true };
        if (like == null)
            return;

        Button.BatteryLevel.Value = like.Button.BatteryLevel.Value;
        Button.BatteryLevel.ForegroundStyleBoxOverride = like.Button.BatteryLevel.ForegroundStyleBoxOverride;
        Button.BatteryPercentage.Text = like.Button.BatteryPercentage.Text;
    }

    private void Fill(Control list, PowerMonitoringWindowEntry? like, string what, string value)
    {
        Put(list, int.MaxValue);
        Dress(like, Silhouette, Odd, what, value);
        Button.BatteryLevel.Visible = Button.BatteryPercentage.Visible = false;
    }

    private void Dress(PowerMonitoringWindowEntry? like, Color tint, Color? ink, string what, string value)
    {
        Button.TextureRect.Texture = like?.Button.TextureRect.Texture;
        Button.TextureRect.Modulate = tint;
        Button.NameLocalized.FontColorOverride = ink;
        Button.PowerValue.FontColorOverride = ink;
        Button.NameLocalized.Text = what;
        Button.PowerValue.Text = value;
    }

    private void Put(Control list, int at)
    {
        if (Parent != list)
        {
            Orphan();
            list.AddChild(this);
        }

        at = Math.Min(at, list.ChildCount - 1);
        if (GetPositionInParent() != at)
            SetPositionInParent(at);
    }
}
