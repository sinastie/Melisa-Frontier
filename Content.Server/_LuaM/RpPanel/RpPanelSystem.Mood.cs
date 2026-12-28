using System.Linq;
using Content.Shared._LuaM.RpPanel;
using Robust.Shared.Random;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private RpToneSystem _tones = default!;

    private const int MaxRecent = 12;
    private const int LineVariants = 3;
    private const int ShiftVariants = 2;
    private const float LeadChance = 0.55f;
    private const float TailChance = 0.85f;
    private const float MatchedTailChance = 0.35f;

    private static readonly TimeSpan SceneTime = TimeSpan.FromMinutes(10);

    private string PickText(IEnumerable<string> source, EntityUid user, RpErpFeel? feel = null)
    {
        var texts = source.ToList();
        var recent = CompOrNull<RpPanelOwnerComponent>(user)?.Recent;
        var weights = texts.Select(text => feel == null ? 1f : RpToneSystem.Weigh(_tones.Read(text), feel.Value)).ToList();
        if (weights.Sum() <= 0f)
            weights = texts.Select(_ => 1f).ToList();

        for (var i = 0; i < texts.Count; i++)
        {
            var age = recent?.IndexOf(texts[i]) ?? -1;
            if (age >= 0)
                weights[i] *= 0.001f + 0.02f * age;
        }

        var roll = _random.NextFloat() * weights.Sum();
        var picked = texts[Math.Max(0, weights.FindIndex(weight => (roll -= weight) < 0f))];
        if (recent == null)
            return picked;

        recent.Remove(picked);
        recent.Insert(0, picked);
        if (recent.Count > MaxRecent)
            recent.RemoveAt(MaxRecent);

        return picked;
    }

    private string PickLine(string key, EntityUid user, int variants = LineVariants)
    {
        return PickText(Enumerable.Range(1, variants).Select(i => Loc.GetString($"{key}-{i}")), user);
    }

    private string PickWord(string key, EntityUid user)
    {
        return PickText(Loc.GetString(key).Split('|'), user);
    }

    private string Dress(string text, Entity<RpPanelOwnerComponent> user, bool self, RpErpFeel feel)
    {
        var now = _timing.CurTime;
        var before = user.Comp.LastErp + SceneTime > now ? user.Comp.LastMood : null;
        user.Comp.LastMood = feel.Mood;
        user.Comp.LastErp = now;

        var mood = Slug(feel.Mood);
        if (before is { } last && last != feel.Mood)
            return $"{PickLine($"rp-erp-shift-{Slug(last)}-{mood}", user, ShiftVariants)} {text}";

        var forced = feel is { Mood: RpErpMood.Rough, Role: RpErpRole.Sub };
        if (!forced && _tones.TakesLead(text) && _random.Prob(LeadChance))
            return $"{PickWord($"rp-erp-lead-{mood}-{Slug(feel.Level)}", user)} {text}";

        var matched = RpToneSystem.Suits(_tones.Read(text), feel.Mood);
        if (!_random.Prob(matched ? MatchedTailChance : TailChance))
            return text;

        if (!_tones.TakesTail(text))
            return matched ? text : $"{PickWord($"rp-erp-manner-{mood}", user)} {text}";

        var tail = PickLine($"{(self ? "rp-erp-self-tail" : "rp-erp-tail")}-{Slug(feel.Role)}-{mood}-{Slug(feel.Level)}", user);
        return $"{text.TrimEnd().TrimEnd('.', '!')}, {tail}";
    }

    private static string Slug(Enum value)
    {
        return value.ToString().ToLowerInvariant();
    }
}
