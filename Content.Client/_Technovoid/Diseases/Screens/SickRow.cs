using Content.Client.Power;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickRow : Control
{
    private readonly PowerMonitoringButton _line = new() { MouseFilter = MouseFilterMode.Ignore };

    public SickRow()
    {
        Margin = new Thickness(8f, 4f, 18f, 0f);
        HorizontalExpand = true;
        Visible = false;
        _line.StyleClasses.Add("OpenLeft");
        _line.TextureRect.SetWidth = 8f;
        AddChild(_line);
    }

    public void Show(in ScreenSickness sick)
    {
        var turn = sick.Beat >> 5;
        switch (sick.Look)
        {
            case StrainLook.Moth:
            case StrainLook.Swap:
                Visible = false;
                return;
            case StrainLook.Mirage:
                Visible = BlightNoise.Hash(turn, 2, 67) < sick.Force * 0.8f;
                Fill(Loc.GetString("technovoid-screen-phantom"), Watts(200000f + BlightNoise.Hash(turn, 3, 67) * 600000f));
                return;
            case StrainLook.Brood when sick.Force > 0.3f:
                Visible = true;
                Fill(Loc.GetString("technovoid-screen-bodies", ("count", (int) MathF.Ceiling(sick.Force * 14f))), Loc.GetString("technovoid-screen-warm"));
                return;
        }

        Visible = sick.Force > 0.25f;
        var load = sick.Look switch
        {
            StrainLook.Leech => sick.Drain,
            StrainLook.Noise => BlightNoise.Hash(sick.Beat >> 1, 1, 1) * 9000f,
            _ => 900f + sick.Force * 5200f,
        };
        Fill(Loc.GetString("technovoid-screen-nameless"), Watts(load));
    }

    private static string Watts(float value)
    {
        return Loc.GetString("power-monitoring-window-button-value", ("value", MathF.Round(value).ToString("N0")));
    }

    private void Fill(string what, string value)
    {
        _line.NameLocalized.Text = what;
        _line.PowerValue.Text = value;
    }
}
