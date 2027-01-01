using Content.Client.Power;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickPower
{
    private readonly TabContainer _tabs;
    private readonly string[] _titles;
    private readonly CheckBox[] _checks;
    private readonly bool[] _pressed;
    private readonly bool[] _shown;
    private readonly BoxContainer[] _lists;
    private readonly SickRow _row = new();
    private int _turn = -1;

    public SickPower(PowerMonitoringWindow window)
    {
        _tabs = window.FindControl<TabContainer>("MasterTabContainer");
        _checks =
        [
            window.FindControl<CheckBox>("ShowHVCable"),
            window.FindControl<CheckBox>("ShowMVCable"),
            window.FindControl<CheckBox>("ShowLVCable"),
        ];
        _lists =
        [
            window.FindControl<BoxContainer>("SourcesList"),
            window.FindControl<BoxContainer>("SMESList"),
            window.FindControl<BoxContainer>("SubstationList"),
            window.FindControl<BoxContainer>("ApcList"),
        ];
        _pressed = new bool[_checks.Length];
        _shown = new bool[_checks.Length];
        _titles = new string[_tabs.ChildCount];
        for (var i = 0; i < _titles.Length; i++)
            _titles[i] = _tabs.GetActualTabTitle(i);

        for (var i = 0; i < _checks.Length; i++)
            _pressed[i] = _shown[i] = _checks[i].Pressed;
    }

    public void Spoil(in ScreenSickness sick)
    {
        _row.Show(sick, _lists[_tabs.CurrentTab], _tabs.CurrentTab == 0);
        Click(sick);
        var turn = sick.Beat >> 4;
        if (turn == _turn)
            return;

        _turn = turn;
        if (sick.Look == StrainLook.Wires && sick.Force > 0.2f && BlightNoise.Hash(turn, 2, 70) < 0.3f + sick.Force * 0.5f)
            _tabs.CurrentTab = BlightNoise.Pick(_titles.Length, turn, 1, 70);

        if (sick.Look == StrainLook.Swap)
            Shift(sick.Force > 0.5f ? turn / 2 % _titles.Length : 0);
    }

    public void Heal()
    {
        _row.Orphan();
        Shift(0);
        for (var i = 0; i < _checks.Length; i++)
        {
            Notice(i);
            _checks[i].Pressed = _shown[i] = _pressed[i];
        }
    }

    private void Click(in ScreenSickness sick)
    {
        for (var i = 0; i < _checks.Length; i++)
        {
            Notice(i);
            var off = sick.Look == StrainLook.Wires && BlightNoise.Hash(sick.Beat >> 3, i, 71) < sick.Force * 0.5f
                || sick is { Look: StrainLook.Helm, Taken: true } && i == 1 && sick.Pulse(20, 10);
            _shown[i] = off ? !_pressed[i] : _pressed[i];
            _checks[i].Pressed = _shown[i];
        }
    }

    private void Notice(int i)
    {
        if (_checks[i].Pressed != _shown[i])
            _pressed[i] = !_pressed[i];
    }

    private void Shift(int by)
    {
        for (var i = 0; i < _titles.Length; i++)
            _tabs.SetTabTitle(i, _titles[(i + by) % _titles.Length]);
    }
}
