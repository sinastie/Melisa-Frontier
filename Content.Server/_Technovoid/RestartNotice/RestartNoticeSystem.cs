using Content.Server._LuaM.Announcements;
using Content.Server.Chat.Managers;
using Content.Shared._LuaM.Announcements;
using Content.Shared._Technovoid.RestartNotice;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.RestartNotice;

public sealed partial class RestartNoticeSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private ScreenAnnouncementSystem _screen = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private static readonly SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Announcements/announce.ogg");
    private static readonly int[] Reminders = { 1, 5 };

    private TimeSpan? _restartAt;
    private int _announced;

    public TimeSpan? Left => _restartAt - _timing.RealTime;

    public override void Initialize()
    {
        base.Initialize();
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (Left is not { } left)
            return;

        foreach (var minutes in Reminders)
        {
            if (left.TotalMinutes > minutes || _announced <= minutes)
                continue;

            _announced = minutes;
            Announce(minutes == 1 ? "restart-notice-last" : "restart-notice-soon", ScreenAnnouncementStyle.SystemRed);
        }
    }

    public void Schedule(TimeSpan left)
    {
        var started = _restartAt == null;
        _restartAt = _timing.RealTime + left;
        RaiseNetworkEvent(new RestartNoticeEvent(left));

        if (!started)
            return;

        _announced = GetMinutes();
        Announce("restart-notice-start", ScreenAnnouncementStyle.System);
    }

    public void Cancel()
    {
        if (_restartAt == null)
            return;

        _restartAt = null;
        RaiseNetworkEvent(new RestartNoticeEvent(null));
        Announce("restart-notice-cancel", ScreenAnnouncementStyle.System);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.InGame)
            return;

        RaiseNetworkEvent(new RestartNoticeEvent(Left), args.Session);
        if (_restartAt != null)
            _chat.DispatchServerMessage(args.Session, Loc.GetString("restart-notice-soon", ("minutes", GetMinutes())));
    }

    private void Announce(LocId text, ScreenAnnouncementStyle style)
    {
        var message = Loc.GetString(text, ("minutes", GetMinutes()));
        _chat.DispatchServerAnnouncement(message, Color.Gold);
        _screen.Send(Loc.GetString("restart-notice-title"), message, style, null);
        _audio.PlayGlobal(Sound, Filter.Broadcast(), true);
    }

    private int GetMinutes()
    {
        return Left is { } left ? Math.Max(1, (int) Math.Ceiling(left.TotalMinutes)) : 0;
    }
}
