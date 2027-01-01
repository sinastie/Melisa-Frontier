using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Chat;
using Content.Shared.Popups;
using Content.Shared.Radio;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class AilmentVisionSystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private const int People = 8;
    private const int RadioLines = 14;
    private const int TalkLines = 16;
    private const int WhisperLines = 10;
    private const int AlarmLines = 8;
    private const int GaugeLines = 6;
    private const int DreamLines = 10;
    private static readonly ProtoId<RadioChannelPrototype> Channel = "Common";

    private readonly Dictionary<DiseaseVision, TimeSpan> _nextVoice = new();

    private void UpdateVoices(EntityUid player)
    {
        if (Due(DiseaseVision.Radio, 22f, 55f))
        {
            if (_random.Prob(0.5f) && _glitches.Acquaintance() is { } known)
                SayRadio($"technovoid-vision-talk-{_random.Next(1, TalkLines + 1)}", known);
            else if (_random.Prob(0.5f))
                SayRadio($"technovoid-vision-radio-{_random.Next(1, RadioLines + 1)}", Loc.GetString($"technovoid-vision-person-{_random.Next(1, People + 1)}"));
            else
                Whisper(player);
        }

        if (Due(DiseaseVision.Gauge, 25f, 60f))
        {
            if (_random.Prob(0.4f))
                SayRadio($"technovoid-vision-alarm-{_random.Next(1, AlarmLines + 1)}", Loc.GetString("technovoid-vision-system"));
            else
                _popup.PopupEntity(Loc.GetString($"technovoid-vision-gauge-{_random.Next(1, GaugeLines + 1)}", ("value", _random.Next(3, 40))), player, player, PopupType.MediumCaution);
        }

        if (Due(DiseaseVision.Dreams, 18f, 45f))
            _popup.PopupEntity(Loc.GetString($"technovoid-vision-dream-{_random.Next(1, DreamLines + 1)}"), player, player, PopupType.Medium);
    }

    private bool Due(DiseaseVision vision, float least, float most)
    {
        var power = Power(vision);
        if (power <= 0f)
        {
            _nextVoice.Remove(vision);
            return false;
        }

        var now = _timing.RealTime;
        var known = _nextVoice.TryGetValue(vision, out var next);
        if (known && now < next)
            return false;

        _nextVoice[vision] = now + TimeSpan.FromSeconds(_random.NextFloat(least, most) / MathF.Max(0.4f, power));
        return known;
    }

    private void SayRadio(string line, string speaker)
    {
        var channel = _prototypes.Index(Channel);
        var text = Loc.GetString(line);
        var verb = text[^1] switch
        {
            '?' => "chat-speech-verb-question",
            '!' => "chat-speech-verb-exclamation",
            _ => "chat-speech-verb-default",
        };
        var wrapped = Loc.GetString("chat-radio-message-wrap",
            ("color", channel.Color),
            ("languageColor", channel.Color),
            ("fontType", "Default"),
            ("fontSize", 12),
            ("verb", Loc.GetString(verb)),
            ("channel", $"\\[{channel.LocalizedName}\\]"),
            ("name", FormattedMessage.EscapeText(speaker)),
            ("message", FormattedMessage.EscapeText(text)),
            ("language", ""));
        _ui.GetUIController<ChatUIController>().ProcessChatMessage(new ChatMessage(ChatChannel.Radio, text, wrapped, NetEntity.Invalid, null), false);
    }

    private void Whisper(EntityUid player)
    {
        var text = Loc.GetString($"technovoid-vision-whisper-{_random.Next(1, WhisperLines + 1)}", ("name", FormattedMessage.EscapeText(Name(player))));
        var wrapped = Loc.GetString("technovoid-vision-whisper-wrap", ("text", text));
        _ui.GetUIController<ChatUIController>().ProcessChatMessage(new ChatMessage(ChatChannel.Whisper, text, wrapped, NetEntity.Invalid, null), false);
    }
}
