using Content.Server.Speech;
using Content.Shared._Technovoid.Crit;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Crit;

public sealed partial class CritStrengthSystem
{
    private const string Gap = "...";
    private const int ShortWord = 3;

    private void InitializeSpeech()
    {
        SubscribeLocalEvent<TechnovoidCritComponent, AccentGetEvent>(OnSpeech);
    }

    private void OnSpeech(Entity<TechnovoidCritComponent> ent, ref AccentGetEvent args)
    {
        var weakness = 1f - ent.Comp.Strength / ent.Comp.Limit;
        var lost = _random.Prob(0.2f + 0.25f * weakness);
        if (lost || _random.Prob(0.4f))
        {
            ent.Comp.Emote = PickEmote(ent);
            ent.Comp.EmoteAt = lost ? _timing.CurTime : _timing.CurTime + EmoteDelay;
        }

        var cost = MathF.Min(ent.Comp.SpeechLimit, ent.Comp.SpeechCost + args.Message.Length * ent.Comp.LetterCost);
        args.Message = lost ? string.Empty : Tear(args.Message, weakness);
        Spend(ent, cost);
    }

    private string Tear(string message, float weakness)
    {
        var parts = new List<string>();
        foreach (var word in message.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var roll = _random.NextFloat() - 0.25f * weakness;
            if (roll < 0.1f)
            {
                if (parts.Count == 0 || parts[^1] != Gap)
                    parts.Add(Gap);
                continue;
            }

            if (roll < 0.45f && word.Length > ShortWord)
            {
                parts.Add(word[..(word.Length / 2)] + Gap);
                if (_random.Prob(0.5f))
                    continue;
            }

            parts.Add(word);
        }

        return string.Join(' ', parts).TrimEnd('.', '!', '?') + Gap;
    }

    private CritEmote PickEmote(EntityUid uid)
    {
        if (!TryComp(uid, out DamageableComponent? damage))
            return CritEmote.Cough;

        var roll = _random.NextFloat() * damage.TotalDamage.Float() * 1.2f;
        foreach (var (group, amount) in damage.DamagePerGroup)
        {
            roll -= amount.Float();
            if (roll > 0f)
                continue;

            return group switch
            {
                "Brute" => CritEmote.Blood,
                "Airloss" => CritEmote.Air,
                "Burn" => CritEmote.Pain,
                "Toxin" => CritEmote.Sick,
                _ => CritEmote.Cough,
            };
        }

        return CritEmote.Cough;
    }

    private void Act(Entity<TechnovoidCritComponent> ent, TimeSpan now)
    {
        if (ent.Comp.Emote is not { } emote || now < ent.Comp.EmoteAt)
            return;

        ent.Comp.Emote = null;
        var text = Loc.GetString($"crit-emote-{emote.ToString().ToLowerInvariant()}-{_random.Next(1, Variants + 1)}");
        _chat.TrySendInGameICMessage(ent, text, InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        _chat.TryEmoteWithoutChat(ent, emote is CritEmote.Air or CritEmote.Pain ? GaspSound : CoughSound, true);
    }
}
