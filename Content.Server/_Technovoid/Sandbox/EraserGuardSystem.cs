using System.Numerics;
using Content.Shared._Technovoid.Sandbox;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Sandbox;

public sealed partial class EraserGuardSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly SoundSpecifier EraseSound = new SoundPathSpecifier("/Audio/Effects/teleport_departure.ogg");

    private readonly Dictionary<NetUserId, (EntityUid Target, TimeSpan Until)> _armed = new();

    public bool Allow(MsgPlacement message)
    {
        if (message.PlaceType != PlacementManagerMessage.RequestEntRemove ||
            !TryGetEntity(message.EntityUid, out var found) ||
            found is not { } target ||
            !HoldsPlayer(target))
            return true;

        var user = _players.GetSessionByChannel(message.MsgChannel);
        if (_armed.Remove(user.UserId, out var armed) && armed.Target == target && _timing.CurTime <= armed.Until)
        {
            var spot = _transform.GetMoverCoordinates(target);
            RaiseNetworkEvent(new EraserFxEvent(GetNetCoordinates(spot), true), Filter.Pvs(spot, entityMan: EntityManager));
            _audio.PlayPvs(EraseSound, spot);
            return true;
        }

        _armed[user.UserId] = (target, _timing.CurTime + TimeSpan.FromSeconds(EraserFxEvent.Window));
        RaiseNetworkEvent(new EraserFxEvent(GetNetCoordinates(new EntityCoordinates(target, Vector2.Zero)), false), user);
        var text = user.AttachedEntity == target
            ? Loc.GetString("eraser-guard-self")
            : Loc.GetString("eraser-guard-other", ("name", Name(target)));
        _popup.PopupEntity(text, target, user, PopupType.MediumCaution);
        return false;
    }

    private bool HoldsPlayer(EntityUid target)
    {
        if (TryComp<MindContainerComponent>(target, out var mind) && mind.HasMind)
            return true;

        var query = AllEntityQuery<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (uid == target || _transform.ContainsEntity(target, (uid, xform)))
                return true;
        }

        return false;
    }
}
