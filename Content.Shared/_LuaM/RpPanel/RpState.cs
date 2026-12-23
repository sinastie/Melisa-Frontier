using System.Linq;

namespace Content.Shared._LuaM.RpPanel;

[Flags]
public enum RpState
{
    None = 0,
    Dressed = 1 << 0,
    Undressed = 1 << 1,
    Underwear = 1 << 2,
    Naked = 1 << 3,
    BareTop = 1 << 4,
    BareBottom = 1 << 5,
    BareHands = 1 << 6,
    Barefoot = 1 << 7,
    Stockings = 1 << 8,
    FreeMouth = 1 << 9,
    Standing = 1 << 10,
    Sitting = 1 << 11,
    Lying = 1 << 12,
    OnFloor = 1 << 13,
    OnBed = 1 << 14,
    OnTable = 1 << 15,
    Carried = 1 << 16,
    NearWall = 1 << 17,
    NearTable = 1 << 18,
    NearBed = 1 << 19,
    Aroused = 1 << 20,
    Edge = 1 << 21,
}

public readonly record struct RpScene(RpState User, RpState Target);

public sealed class RpStateRule
{
    public const int MaxLength = 200;

    private const char AndSeparator = ',';
    private const char OrSeparator = '|';
    private const char NotPrefix = '!';

    private static readonly RpState[][] Summary =
    {
        new[] { RpState.Carried, RpState.Sitting, RpState.Lying, RpState.Standing },
        new[] { RpState.OnBed, RpState.OnTable, RpState.OnFloor, RpState.NearWall, RpState.NearTable, RpState.NearBed },
        new[] { RpState.Dressed, RpState.Underwear, RpState.Naked },
    };

    private readonly List<List<(RpState State, bool Not)>> _groups = new();

    public static bool TryParse(string? text, out RpStateRule? rule)
    {
        rule = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;

        if (text.Length > MaxLength)
            return false;

        var parsed = new RpStateRule();
        foreach (var group in text.Split(AndSeparator))
        {
            var options = new List<(RpState State, bool Not)>();
            foreach (var option in group.Split(OrSeparator))
            {
                var word = option.Trim();
                var inverted = word.StartsWith(NotPrefix);
                if (inverted)
                    word = word[1..].Trim();

                if (!TryGetState(word, out var state))
                    return false;

                options.Add((state, inverted));
            }

            parsed._groups.Add(options);
        }

        rule = parsed;
        return true;
    }

    public bool Fits(RpState state)
    {
        return _groups.All(group => Fits(group, state));
    }

    public bool Uses(RpState state)
    {
        return _groups.Any(group => group.Contains((state, false)));
    }

    public string Describe(RpState? unmet = null)
    {
        var groups = _groups
            .Where(group => unmet == null || !Fits(group, unmet.Value))
            .Select(group => string.Join($" {Loc.GetString("rp-state-or")} ", group.Select(DescribeOption)));
        return string.Join(", ", groups);
    }

    public static string Summarize(RpState state)
    {
        var names = Summary
            .Select(group => group.FirstOrDefault(option => state.HasFlag(option)))
            .Where(option => option != RpState.None)
            .Select(GetName)
            .ToList();
        if (!state.HasFlag(RpState.FreeMouth))
            names.Add(DescribeOption((RpState.FreeMouth, true)));

        return string.Join(", ", names);
    }

    private static string GetName(RpState state)
    {
        return Loc.GetString(GetKey(state));
    }

    private static string GetKey(RpState state)
    {
        return $"rp-state-{RpPanelCatalogSystem.ToKebabCase(state.ToString())}";
    }

    private static string DescribeOption((RpState State, bool Not) option)
    {
        if (!option.Not)
            return GetName(option.State);

        return Loc.TryGetString($"{GetKey(option.State)}-not", out var name)
            ? name
            : Loc.GetString("rp-state-not", ("state", GetName(option.State)));
    }

    private static bool Fits(List<(RpState State, bool Not)> group, RpState state)
    {
        return group.Any(option => state.HasFlag(option.State) != option.Not);
    }

    private static bool TryGetState(string word, out RpState state)
    {
        state = RpState.None;
        return word.Length > 0
               && word.All(char.IsAsciiLetter)
               && Enum.TryParse(word, true, out state)
               && state != RpState.None;
    }
}
