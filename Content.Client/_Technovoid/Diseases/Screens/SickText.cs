using Content.Client.Power;
using Content.Client.Shuttles.UI;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickText
{
    private const string WindowTitle = "WindowTitle";
    private const string Hints = "HintsLabel";
    private const string Output = "TotalSources";

    private static readonly Color Bloody = Color.FromHex("#B5473F");
    private static readonly Dictionary<char, string> Alike = new()
    {
        { '0', "8O" }, { '1', "l7" }, { '2', "Z" }, { '3', "8" }, { '5', "S6" }, { '6', "8b" }, { '7', "1" }, { '8', "0B" }, { '9', "q" },
        { 'о', "0" }, { 'е', "з" }, { 'и', "н" }, { 'н', "и" }, { 'а', "д" }, { 'с', "о" }, { 'т', "г" }, { 'к', "х" }, { 'в', "8" },
        { 'л', "п" }, { 'п', "л" }, { 'м', "ш" }, { 'э', "з" }, { 'я', "а" }, { 'д', "л" }, { 'у', "ч" }, { 'ы', "ь" }, { 'ь', "ъ" },
        { 'o', "0" }, { 'e', "c" }, { 'i', "l" }, { 'n', "h" }, { 'a', "d" }, { 's', "5" }, { 't', "f" }, { 'u', "v" }, { 'g', "9" },
    };

    private readonly Dictionary<Label, Note> _notes = new();
    private readonly List<Label> _gone = new();
    private readonly string _footer = Loc.GetString("power-monitoring-window-flavor-left");
    private readonly string _sources = Loc.GetString("power-monitoring-window-total-sources");
    private readonly string _batteries = Loc.GetString("power-monitoring-window-total-battery-usage");
    private readonly string _watt = Loc.GetString("technovoid-screen-watt");
    private readonly string _kilowatt = Loc.GetString("technovoid-screen-kilowatt");
    private readonly string _milliliter = Loc.GetString("technovoid-screen-milliliter");
    private readonly string _liter = Loc.GetString("technovoid-screen-liter");
    private readonly string _pies = Loc.GetString("technovoid-screen-pies");
    private readonly string _inhale = Loc.GetString("technovoid-screen-inhale");
    private readonly string _exhale = Loc.GetString("technovoid-screen-exhale");
    private readonly string _stranger = Loc.GetString("technovoid-screen-stranger");
    private readonly string[] _junk =
    [
        Loc.GetString("technovoid-screen-junk-1"),
        Loc.GetString("technovoid-screen-junk-2"),
        Loc.GetString("technovoid-screen-junk-3"),
        Loc.GetString("technovoid-screen-junk-4"),
    ];
    private readonly string[] _orders =
    [
        Loc.GetString("technovoid-screen-order-1"),
        Loc.GetString("technovoid-screen-order-2"),
        Loc.GetString("technovoid-screen-order-3"),
        Loc.GetString("technovoid-screen-order-4"),
    ];

    private int _pass;
    private int _count;

    public void Spoil(Control root, in ScreenSickness sick)
    {
        _pass++;
        foreach (var child in root.Children)
            Visit(child, sick);

        _gone.Clear();
        foreach (var (label, note) in _notes)
        {
            if (note.Pass != _pass)
                _gone.Add(label);
        }

        foreach (var label in _gone)
        {
            Restore(label, _notes[label]);
            _notes.Remove(label);
        }
    }

    public void Heal()
    {
        foreach (var (label, note) in _notes)
            Restore(label, note);

        _notes.Clear();
    }

    private static void Restore(Label label, Note note)
    {
        if (label.Disposed)
            return;

        if (label.Text == note.Fake)
            label.Text = note.Real;

        if (note.Painted && label.FontColorOverride == note.FakeColor)
            label.FontColorOverride = note.RealColor;
    }

    private void Visit(Control control, in ScreenSickness sick)
    {
        if (!control.Visible || control is NavScreen or SickVeil or SickRow)
            return;

        if (control is PowerMonitoringWindowBaseEntry entry)
            Touch(entry.Button.NameLocalized, sick, true);

        if (control is Label label)
            Touch(label, sick, false);

        foreach (var child in control.Children)
            Visit(child, sick);
    }

    private void Touch(Label label, in ScreenSickness sick, bool thing)
    {
        if (!_notes.TryGetValue(label, out var note))
        {
            note = new Note { Seed = ++_count };
            _notes.Add(label, note);
        }

        if (note.Pass == _pass)
            return;

        note.Pass = _pass;
        var changed = label.Text != note.Fake;
        if (changed)
            note.Real = label.Text;

        if (changed || note.Beat != sick.Beat)
        {
            note.Beat = sick.Beat;
            note.Fake = string.IsNullOrEmpty(note.Real) ? note.Real : Twist(label, note.Real, note.Seed, sick, thing);
            if (label.Text != note.Fake)
                label.Text = note.Fake;
        }

        Paint(label, note, sick);
    }

    private static void Paint(Label label, Note note, in ScreenSickness sick)
    {
        if (!note.Painted && (sick.Look != StrainLook.Blood || BlightNoise.Hash(note.Seed, 3, 64) > sick.Force))
            return;

        if (!note.Painted || label.FontColorOverride != note.FakeColor)
            note.RealColor = label.FontColorOverride;

        note.Painted = true;
        note.FakeColor = Color.InterpolateBetween(note.RealColor ?? Color.White, Bloody, Math.Clamp(sick.Force * 1.1f, 0f, 1f));
        label.FontColorOverride = note.FakeColor;
    }

    private string Twist(Label label, string text, int seed, in ScreenSickness sick, bool thing)
    {
        var force = sick.Force;
        var beat = sick.Beat;
        switch (sick.Look)
        {
            case StrainLook.Rust:
                return Digits(text, seed, beat >> 3, force * 0.3f, true);
            case StrainLook.Noise:
                return Garble(Digits(text, seed, beat >> 1, force * 0.6f, false), seed + (beat >> 2) * 9, force * 0.05f);
            case StrainLook.Acid:
                return Garble(text, seed + (beat >> 2) * 9, force * 0.04f);
            case StrainLook.Mycelium:
                return Garble(text, seed + (beat >> 2) * 9, force * 0.03f);
            case StrainLook.Glass:
                return Garble(text, seed, force * 0.03f);
            case StrainLook.Helm when force > 0.3f && (text == _footer || label.Name == Hints):
                return Type(beat);
            case StrainLook.Gills when force > 0.5f && text == _footer:
                return MathF.Sin(beat * 0.24f) > 0f ? _inhale : _exhale;
            case StrainLook.Blood:
                if (force > 0.6f && text.EndsWith(_kilowatt))
                    return string.Concat(text.Substring(0, text.Length - _kilowatt.Length), _liter);
                if (force > 0.3f && text.EndsWith(_watt))
                    return string.Concat(text.Substring(0, text.Length - _watt.Length), _milliliter);
                return text;
            case StrainLook.Mirage when label.Name == Output:
                return Loc.GetString("power-monitoring-window-value", ("value", (55f + BlightNoise.Hash(beat >> 5, 1, 67) * 340f * force) * 1000f));
            case StrainLook.Swap:
                return Rename(label, text, seed, beat >> 5, force, thing);
            default:
                return text;
        }
    }

    private string Rename(Label label, string text, int seed, int turn, float force, bool thing)
    {
        if (thing)
            return BlightNoise.Hash(seed, turn, 65) < force * 1.1f ? _junk[BlightNoise.Pick(_junk.Length, seed, turn, 66)] : text;

        if (force > 0.7f && label.Name == WindowTitle)
            return _pies;

        if (force <= 0.35f || turn % 2 == 0)
            return text;

        return text == _sources ? _batteries : text == _batteries ? _sources : text;
    }

    private string Type(int beat)
    {
        var order = _orders[beat / 34 % _orders.Length];
        var typed = Math.Min(order.Length, (int) (beat % 34 * 0.9f));
        return string.Concat(_stranger, order.Substring(0, typed), beat % 4 < 2 ? "_" : string.Empty);
    }

    private static string Digits(string text, int seed, int turn, float chance, bool blank)
    {
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is < '0' or > '9' || BlightNoise.Hash(i, seed, turn) >= chance)
                continue;

            chars[i] = blank ? ' ' : (char) ('0' + BlightNoise.Pick(10, i, seed, turn + 77));
        }

        return new string(chars);
    }

    private static string Garble(string text, int seed, float chance)
    {
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (BlightNoise.Hash(i, seed, chars.Length) < chance && Alike.TryGetValue(char.ToLowerInvariant(chars[i]), out var alike))
                chars[i] = alike[BlightNoise.Pick(alike.Length, i, seed, 7)];
        }

        return new string(chars);
    }

    private sealed class Note
    {
        public string? Real;
        public string? Fake;
        public Color? RealColor;
        public Color? FakeColor;
        public bool Painted;
        public int Seed;
        public int Pass;
        public int Beat = -1;
    }
}
