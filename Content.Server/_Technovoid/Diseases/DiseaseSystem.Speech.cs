using System.Linq;
using System.Text;
using Content.Server.Chat.Systems;
using Content.Server.Speech;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class DiseaseSystem
{
    private const int MaxEchoWords = 3;
    private const float HearRange = 6f;
    private bool _echoing;

    private void InitializeSpeech()
    {
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, AccentGetEvent>(OnAccent);
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, DamageModifyEvent>(OnDamage);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
    }

    private void OnAccent(Entity<TechnovoidDiseaseCarrierComponent> ent, ref AccentGetEvent args)
    {
        if (_echoing)
            return;

        foreach (var disease in ent.Comp.Diseases)
        {
            foreach (var symptom in disease.Symptoms)
            {
                if (symptom is not SpeechSymptom speech || disease.Stage == DiseaseStage.Hidden || !symptom.IsActive(disease.Stage))
                    continue;

                args.Message = speech.Speech switch
                {
                    DiseaseSpeech.Echo => Repeat(args.Message, ent.Comp.Heard, disease.Force),
                    DiseaseSpeech.Whisper => Hush(args.Message, disease.Force),
                    _ => Falter(args.Message, disease.Force),
                };
            }
        }
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (_echoing || !TryComp(args.Source, out TransformComponent? xform))
            return;

        if (TryComp<TechnovoidDiseaseCarrierComponent>(args.Source, out var speaker))
        {
            foreach (var disease in speaker.Diseases.ToArray())
            {
                if (disease.Proto.ByVoice)
                    Exhale(args.Source, disease, args.IsWhisper ? BreathRange : VoiceRange, VoiceChance);
            }
        }

        _near.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, HearRange, _near);
        foreach (var ent in _near.ToArray())
        {
            if (ent.Owner == args.Source || ent.Comp.Diseases.Count == 0)
                continue;

            foreach (var disease in ent.Comp.Diseases)
            {
                if (!disease.Symptoms.Any(symptom => symptom is SpeechSymptom { Speech: DiseaseSpeech.Echo } && symptom.IsActive(disease.Stage)))
                    continue;

                ent.Comp.Heard = args.Message;
                if (disease.Stage == DiseaseStage.Hidden || !_random.Prob(0.25f * disease.Force))
                    continue;

                _echoing = true;
                try
                {
                    _chat.TrySendInGameICMessage(ent, Tail(args.Message), InGameICChatType.Whisper, false, checkRadioPrefix: false);
                }
                finally
                {
                    _echoing = false;
                }
            }
        }
    }

    private void OnDamage(Entity<TechnovoidDiseaseCarrierComponent> ent, ref DamageModifyEvent args)
    {
        foreach (var disease in ent.Comp.Diseases)
        {
            foreach (var symptom in disease.Symptoms)
            {
                if (symptom is BrittleSymptom brittle && disease.Stage != DiseaseStage.Hidden && symptom.IsActive(disease.Stage))
                    args.Damage = DamageSpecifier.ApplyModifierSet(args.Damage, brittle.Modifiers);
            }
        }
    }

    private static string Tail(string message)
    {
        var words = message.Trim(' ', '.', '!', '?', ',').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Skip(Math.Max(0, words.Length - MaxEchoWords))) + "...";
    }

    private string Repeat(string message, string? heard, float force)
    {
        if (force >= 1f && heard != null && _random.Prob(0.35f))
            return heard;

        var words = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var result = new List<string>(words.Length + 4);
        foreach (var word in words)
        {
            result.Add(word);
            if (_random.Prob(0.18f * force))
                result.Add(word.TrimEnd('.', ',', '!', '?').ToLowerInvariant());
        }

        return string.Join(' ', result);
    }

    private string Hush(string message, float force)
    {
        return Salt(message.TrimEnd('!'), "technovoid-speech-hoarse", 3, 0.16f * force);
    }

    private string Falter(string message, float force)
    {
        return Salt(message, "technovoid-speech-sigh", 4, 0.14f * force);
    }

    private string Salt(string message, string key, int count, float chance)
    {
        var words = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var text = new StringBuilder();
        for (var i = 0; i < words.Length; i++)
        {
            if (i > 0)
                text.Append(' ');

            text.Append(words[i]);
            if (i < words.Length - 1 && _random.Prob(Math.Clamp(chance, 0f, 1f)))
                text.Append(' ').Append(Loc.GetString($"{key}-{_random.Next(1, count + 1)}"));
        }

        return text.ToString();
    }
}
