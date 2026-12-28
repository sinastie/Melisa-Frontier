using System.Linq;
using System.Text;

namespace Content.Shared._LuaM.RpPanel;

[Flags]
public enum RpTone : ushort
{
    None = 0,
    Slow = 1 << 0,
    Tender = 1 << 1,
    Playful = 1 << 2,
    Passionate = 1 << 3,
    Rough = 1 << 4,
    Lead = 1 << 5,
    Yield = 1 << 6,
    Calm = 1 << 7,
    Hot = 1 << 8,
    Moods = Tender | Playful | Passionate | Rough,
}

public sealed partial class RpToneSystem : EntitySystem
{
    private const int MaxTailedLength = 100;

    private readonly Dictionary<RpTone, string[]> _words = new();
    private string[] _breaks = Array.Empty<string>();
    private string[] _touches = Array.Empty<string>();

    public override void Initialize()
    {
        base.Initialize();

        foreach (var tone in Enum.GetValues<RpTone>())
        {
            if (tone is not (RpTone.None or RpTone.Moods))
                _words[tone] = GetWords($"rp-tone-{tone.ToString().ToLowerInvariant()}");
        }

        _breaks = GetWords("rp-tone-breaks");
        _touches = GetWords("rp-tone-touches");
    }

    public RpTone Read(string text)
    {
        var line = Simplify(text);
        var tone = RpTone.None;
        foreach (var (part, words) in _words)
        {
            if (words.Any(word => line.Contains(word)))
                tone |= part;
        }

        return tone.HasFlag(RpTone.Slow) && (tone & RpTone.Moods) == RpTone.None
            ? tone | RpTone.Tender | RpTone.Playful
            : tone;
    }

    public bool TakesTail(string text)
    {
        if (text.Length > MaxTailedLength || text.Count(c => c == ',') > 1 || text.IndexOfAny(new[] { '"', '«', ':', ';', '?' }) >= 0)
            return false;

        var line = Simplify(text);
        return !_breaks.Any(word => line.Contains(word));
    }

    public bool TakesLead(string text)
    {
        var line = Simplify(text);
        return (Read(text) & (RpTone.Moods | RpTone.Calm)) == RpTone.None
               && _touches.Any(word => line.StartsWith(string.Concat(word, " "), StringComparison.Ordinal));
    }

    public static float Weigh(RpTone tone, RpErpFeel feel)
    {
        var weight = WeighMood(tone, feel.Mood);

        if (tone.HasFlag(RpTone.Lead) && !tone.HasFlag(RpTone.Yield))
            weight *= feel.Role switch { RpErpRole.Sub => 0.1f, RpErpRole.Dom => 2f, _ => 1f };
        else if (tone.HasFlag(RpTone.Yield) && !tone.HasFlag(RpTone.Lead))
            weight *= feel.Role switch { RpErpRole.Sub => 3f, RpErpRole.Dom => 0.1f, _ => 1f };

        if (tone.HasFlag(RpTone.Hot))
            weight *= feel.Level switch { RpErpLevel.Low => 0.15f, RpErpLevel.High => 1.5f, _ => 1f };
        else if (tone.HasFlag(RpTone.Calm))
            weight *= feel.Level switch { RpErpLevel.Low => 1.5f, RpErpLevel.High => 0.25f, _ => 1f };

        return weight;
    }

    public static bool Suits(RpTone tone, RpErpMood mood)
    {
        return tone.HasFlag((RpTone) ((int) RpTone.Tender << (int) mood));
    }

    private static float WeighMood(RpTone tone, RpErpMood mood)
    {
        if ((tone & RpTone.Moods) == RpTone.None)
            return 2f;

        if (Suits(tone, mood))
            return 6f;

        return !tone.HasFlag(RpTone.Slow) && Suits(tone, (RpErpMood) ((int) mood ^ 1)) ? 1f : 0f;
    }

    private string[] GetWords(string key)
    {
        return Loc.GetString(key).Split('|').Select(word => string.Concat(" ", word)).ToArray();
    }

    private static string Simplify(string text)
    {
        var line = new StringBuilder(" ");
        foreach (var letter in text.ToLowerInvariant())
        {
            if (char.IsLetter(letter))
                line.Append(letter);
            else if (line[^1] != ' ')
                line.Append(' ');
        }

        return line.ToString();
    }
}
