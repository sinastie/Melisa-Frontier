using System.Linq;
using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._LuaM.RpPanel;

public readonly record struct RpWheelStep(Font Font, float Icon, int Lines);

public sealed record RpWheelLabel(RpWheelStep Step, Vector2 Middle, List<string> Lines, bool Cut);

public sealed class RpWheelLayout(RpWheelStep[] steps, float inner, float outer)
{
    public const float IconGap = 3f;

    private const float Padding = 4f;
    private const float LineSpacing = 0.86f;
    private const float LineTop = 3f;
    private const float Flat = 0.0001f;
    private const int ShiftStep = 4;
    private const int ShiftReach = 15;

    private static readonly Vector2[] Shifts = Enumerable.Range(-ShiftReach, ShiftReach * 2 + 1)
        .SelectMany(x => Enumerable.Range(-ShiftReach, ShiftReach * 2 + 1).Select(y => new Vector2(x, y) * ShiftStep))
        .OrderBy(shift => shift.LengthSquared())
        .ToArray();

    public static float LineHeight(Font font)
    {
        return font.GetLineHeight(1f) * LineSpacing;
    }

    public static float TextWidth(Font font, string text, float scale)
    {
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
            width += font.GetCharMetrics(rune, scale)?.Advance ?? 0;

        return width;
    }

    public RpWheelLabel Fit(string name, float from, float to, float tail)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var direction = (from + to) / 2f;
        var middle = new Vector2(MathF.Cos(direction), MathF.Sin(direction)) * (inner + outer) / 2f;

        foreach (var step in steps)
        {
            var widths = words.Select(word => TextWidth(step.Font, word, 1f)).ToArray();
            var space = TextWidth(step.Font, " ", 1f);
            foreach (var shift in Shifts)
            {
                for (var count = 1; count <= Math.Min(step.Lines, words.Length); count++)
                {
                    if (TryWrap(step, words, widths, space, middle + shift, count, from, to, tail) is { } lines)
                        return new RpWheelLabel(step, middle + shift, lines, false);
                }
            }
        }

        return Cut(name, words, middle, from, to);
    }

    private RpWheelLabel Cut(string name, string[] words, Vector2 middle, float from, float to)
    {
        var step = steps[^1];
        var width = Room(middle.X, middle.Y, middle.Y, from, to) * 2f;
        var lines = words.Take(step.Lines).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var length = lines[i].Length;
            while (length > 1 && TextWidth(step.Font, $"{lines[i][..length]}...", 1f) > width)
                length--;

            if (TextWidth(step.Font, lines[i], 1f) > width)
                lines[i] = $"{lines[i][..length]}...";
        }

        return new RpWheelLabel(step, middle, lines.Count == 0 ? new List<string> { name } : lines, true);
    }

    private List<string>? TryWrap(
        RpWheelStep step,
        string[] words,
        float[] widths,
        float space,
        Vector2 middle,
        int count,
        float from,
        float to,
        float tail)
    {
        var line = LineHeight(step.Font);
        var y = middle.Y - (step.Icon + IconGap + line * count + tail) / 2f;
        if (Room(middle.X, y, y + step.Icon, from, to) < step.Icon / 2f)
            return null;

        y += step.Icon + IconGap;
        var lines = new List<string>();
        var next = 0;
        for (var i = 0; i < count; i++)
        {
            var room = Room(middle.X, y + LineTop, y + line, from, to) * 2f;
            var start = next;
            var width = -space;
            while (next < words.Length && width + space + widths[next] <= room)
                width += space + widths[next++];

            if (next == start)
                return null;

            lines.Add(string.Join(' ', words, start, next - start));
            y += line;
        }

        if (next < words.Length)
            return null;

        return tail > 0f && Room(middle.X, y + LineTop, y + tail, from, to) < tail / 2f ? null : lines;
    }

    private float Room(float x, float top, float bottom, float from, float to)
    {
        var far = MathF.Max(MathF.Abs(top), MathF.Abs(bottom));
        var near = top * bottom <= 0f ? 0f : MathF.Min(MathF.Abs(top), MathF.Abs(bottom));
        var rim = outer - Padding;
        var core = inner + Padding;
        if (far >= rim)
            return -1f;

        var right = MathF.Sqrt(rim * rim - far * far);
        var left = -right;
        if (near < core)
        {
            var chord = MathF.Sqrt(core * core - near * near);
            if (x > 0f)
                left = MathF.Max(left, chord);
            else
                right = MathF.Min(right, -chord);
        }

        return Clip(-MathF.Sin(from), MathF.Cos(from), top) &&
               Clip(-MathF.Sin(from), MathF.Cos(from), bottom) &&
               Clip(MathF.Sin(to), -MathF.Cos(to), top) &&
               Clip(MathF.Sin(to), -MathF.Cos(to), bottom)
            ? MathF.Min(x - left, right - x)
            : -1f;

        bool Clip(float normalX, float normalY, float y)
        {
            var need = Padding - normalY * y;
            if (MathF.Abs(normalX) < Flat)
                return need <= 0f;

            if (normalX > 0f)
                left = MathF.Max(left, need / normalX);
            else
                right = MathF.Min(right, need / normalX);

            return true;
        }
    }
}
