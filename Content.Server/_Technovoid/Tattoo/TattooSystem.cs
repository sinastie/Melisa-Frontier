using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Players.PlayTimeTracking;
using Content.Server.Preferences.Managers;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Preferences;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._Technovoid.Tattoo;

public sealed partial class TattooSystem : SharedTattooSystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerNetManager _net = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private TattooVaultSystem _vault = default!;

    private static readonly DateTime Forever = DateTime.UnixEpoch.AddYears(200);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<TattooAskEvent>(OnAsk);
        SubscribeLocalEvent<TattooComponent, GetVerbsEvent<Verb>>(OnVerbs);
    }

    private void OnAsk(TattooAskEvent ev, EntitySessionEventArgs args)
    {
        var refusal = Refusal(args.SenderSession, out var until);
        var closed = until < Forever ? until : null;
        RaiseNetworkEvent(new TattooAnswerEvent(refusal, _cfg.GetCVar(TattooCVars.Hours), closed), args.SenderSession);
    }

    public bool Allowed(ICommonSession session) => Refusal(session, out _) == TattooRefusal.None;

    private TattooRefusal Refusal(ICommonSession session, out DateTime? until)
    {
        until = null;
        if (!_cfg.GetCVar(TattooCVars.Enabled))
            return TattooRefusal.Off;
        if (!Seasoned(session))
            return TattooRefusal.Green;
        until = _vault.ClosedUntil(session.UserId);
        return until == null ? TattooRefusal.None : TattooRefusal.Closed;
    }

    private bool Seasoned(ICommonSession session)
    {
        var hours = _cfg.GetCVar(TattooCVars.Hours);
        if (hours <= 0f)
            return true;
        return _playTime.TryGetTrackerTime(session, PlayTimeTrackingShared.TrackerOverall, out var played) && played.Value.TotalHours >= hours;
    }

    public async Task Strip(NetUserId user, string name, string author)
    {
        _log.Add(LogType.AdminCommands, LogImpact.Medium, $"{author} stripped tattoos of {name} ({user})");
        if (_players.TryGetSessionById(user, out var session))
        {
            Bare(session);
            await Forget(session);
            _chat.DispatchServerMessage(session, Loc.GetString("tattoo-stripped"));
        }
        await _vault.Wipe(user);
    }

    public async Task Close(NetUserId user, string name, TimeSpan? length, string author)
    {
        var until = length is { } span ? DateTime.UtcNow + span : Forever;
        _log.Add(LogType.AdminCommands, LogImpact.Medium, $"{author} closed tattoos for {name} ({user}) until {until:u}");
        var closing = _vault.Close(user, until, author);
        await Strip(user, name, author);
        await closing;
    }

    public bool Open(NetUserId user, string name, string author)
    {
        if (!_vault.Open(user))
            return false;
        _log.Add(LogType.AdminCommands, LogImpact.Medium, $"{author} opened tattoos for {name} ({user})");
        if (_players.TryGetSessionById(user, out var session))
            _chat.DispatchServerMessage(session, Loc.GetString("tattoo-opened"));
        return true;
    }

    private void Bare(ICommonSession session)
    {
        if (session.AttachedEntity is { } seen)
            SetInk(seen, string.Empty);
        if (_minds.TryGetMind(session.UserId, out _, out var mind) && mind.OwnedEntity is { } own && own != session.AttachedEntity)
            SetInk(own, string.Empty);
    }

    private async Task Forget(ICommonSession session)
    {
        if (_prefs.GetPreferencesOrNull(session.UserId) is not { } prefs)
            return;
        var selected = prefs.SelectedCharacterIndex;
        foreach (var (slot, profile) in prefs.Characters.OrderBy(pair => pair.Key == selected).ToList())
        {
            if (profile is HumanoidCharacterProfile humanoid && (humanoid.Appearance.Tattoo.Length > 0 || slot == selected))
                await _prefs.SetProfile(session.UserId, slot, humanoid.WithCharacterAppearance(humanoid.Appearance.WithTattoo(string.Empty)));
        }
        if (!session.Channel.IsConnected || _prefs.GetPreferencesOrNull(session.UserId) is not { } bare)
            return;
        _net.ServerSendMessage(new MsgPreferencesAndSettings
        {
            Preferences = bare,
            Settings = new GameSettings { MaxCharacterSlots = _cfg.GetCVar(CCVars.GameMaxCharacterSlots) },
        }, session.Channel);
    }
}
